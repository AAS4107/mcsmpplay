using System.Security.Cryptography;
using System.Text.Json;

namespace McsmpPlay.Core;

public sealed record ModInfo(string Slug, string Title, string Category, bool Default, string Kind = "mod");

public static class ModCatalog
{
    public static readonly ModInfo[] All =
    [
        new("fabric-api", "Fabric API (gerekli)", "Temel", true),
        new("modmenu", "Mod Menu", "Temel", true),
        new("sodium", "Sodium", "FPS", true),
        new("lithium", "Lithium", "FPS", true),
        new("ferrite-core", "FerriteCore", "FPS", true),
        new("entityculling", "Entity Culling", "FPS", true),
        new("immediatelyfast", "ImmediatelyFast", "FPS", true),
        new("dynamic-fps", "Dynamic FPS", "FPS", true),
        new("iris", "Iris Shaders", "Grafik", true),
        new("continuity", "Continuity (bağlı dokular)", "Görünüm", true),
        new("lambdynamiclights", "Dinamik Işıklar", "Görünüm", true),
        new("sodium-extra", "Sodium Extra", "Görünüm", true),
        new("zoomify", "Zoomify (yakınlaştırma)", "Görünüm", true),
        new("sound-physics-remastered", "Sound Physics Remastered", "Ses", true),
        new("presence-footsteps", "Presence Footsteps", "Ses", true),
        new("replaymod", "Replay Mod", "Kayıt", true),
        new("complementary-reimagined", "Complementary Shader", "Grafik", true, "shader"),
    ];
}

public sealed record InstalledMod(string Slug, string File, string Kind);

/// <summary>Downloads mods from Modrinth and only ever removes files it installed itself.</summary>
public sealed class ModInstaller(HttpClient http, string gameDir)
{
    const string Api = "https://api.modrinth.com/v2";
    string ManifestPath => Path.Combine(gameDir, "mcsmpplay-mods.json");

    public async Task<List<string>> SyncAsync(string gameVersion, IEnumerable<ModInfo> selected,
        IProgress<string>? progress = null, CancellationToken ct = default)
    {
        // Resolve everything first, so that versions pinned by a dependency (e.g. Iris -> Sodium) win.
        var chosen = new Dictionary<string, (JsonElement Version, string Slug, string Kind, bool Pinned)>();
        var skipped = new List<string>();
        var visited = new HashSet<(string, string?)>();
        var queue = new Queue<(string Id, string Kind, bool Dependency, string? VersionId)>(
            selected.Select(m => (m.Slug, m.Kind, false, (string?)null)));

        while (queue.Count > 0)
        {
            var (id, kind, dependency, versionId) = queue.Dequeue();
            if (!visited.Add((id, versionId))) continue;
            progress?.Report($"Mod aranıyor: {id}");

            var found = versionId is null ? null : await PinnedAsync(versionId, gameVersion, ct);
            var pinned = found is not null;
            found ??= await NewestAsync(id, kind, gameVersion, ct);
            if (found is not { } version) { if (!dependency) skipped.Add(id); continue; }

            var projectId = version.GetProperty("project_id").GetString()!;
            if (chosen.TryGetValue(projectId, out var current) && (current.Pinned || !pinned)) continue;
            chosen[projectId] = (version, current.Slug ?? id, kind, pinned);

            foreach (var dep in version.GetProperty("dependencies").EnumerateArray())
                if (dep.GetProperty("dependency_type").GetString() == "required"
                    && dep.TryGetProperty("project_id", out var p) && p.GetString() is { } depId)
                    queue.Enqueue((depId, "mod", true,
                        dep.TryGetProperty("version_id", out var v) ? v.GetString() : null));
        }

        var plan = new List<(InstalledMod Mod, string Url, string Hash)>();
        foreach (var (version, slug, kind, _) in chosen.Values)
        {
            var files = version.GetProperty("files").EnumerateArray().ToList();
            var file = files.FirstOrDefault(f => f.GetProperty("primary").GetBoolean());
            if (file.ValueKind == JsonValueKind.Undefined) file = files[0];
            var name = Path.GetFileName(file.GetProperty("filename").GetString()!);
            plan.Add((new InstalledMod(slug, name, kind), file.GetProperty("url").GetString()!,
                file.GetProperty("hashes").GetProperty("sha512").GetString()!));
        }

        // Record the planned files before downloading: an interrupted run must not leave untracked jars.
        var previous = SecureFile.Read<List<InstalledMod>>(ManifestPath) ?? [];
        var installed = plan.Select(p => p.Mod).ToList();
        SecureFile.Write(ManifestPath, previous.Union(installed).ToList());

        foreach (var (mod, url, hash) in plan)
        {
            progress?.Report($"Mod indiriliyor: {mod.Slug}");
            await DownloadAsync(url, hash, Path.Combine(Folder(mod.Kind), mod.File), ct);
        }

        RemoveStale(previous, installed);
        SecureFile.Write(ManifestPath, installed);
        return skipped;
    }

    async Task<JsonElement?> NewestAsync(string id, string kind, string gameVersion, CancellationToken ct)
    {
        var query = $"game_versions={Uri.EscapeDataString($"[\"{gameVersion}\"]")}";
        if (kind == "mod") query += $"&loaders={Uri.EscapeDataString("[\"fabric\"]")}";
        if (await GetAsync($"{Api}/project/{Uri.EscapeDataString(id)}/version?{query}", ct) is not { } list)
            return null;
        var versions = list.EnumerateArray().ToList();
        if (versions.Count == 0) return null;
        var release = versions.FindIndex(v => v.GetProperty("version_type").GetString() == "release");
        return versions[Math.Max(release, 0)];
    }

    async Task<JsonElement?> PinnedAsync(string versionId, string gameVersion, CancellationToken ct)
    {
        if (await GetAsync($"{Api}/version/{Uri.EscapeDataString(versionId)}", ct) is not { } version)
            return null;
        var fits = version.GetProperty("game_versions").EnumerateArray().Any(v => v.GetString() == gameVersion);
        return fits ? version : null;
    }

    async Task<JsonElement?> GetAsync(string url, CancellationToken ct)
    {
        using var response = await http.GetAsync(url, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return doc.RootElement.Clone();
    }

    string Folder(string kind) => Path.Combine(gameDir, kind == "shader" ? "shaderpacks" : "mods");

    void RemoveStale(List<InstalledMod> previous, List<InstalledMod> current)
    {
        foreach (var old in previous)
            if (!current.Any(c => c.File == old.File && c.Kind == old.Kind))
                File.Delete(Path.Combine(Folder(old.Kind), Path.GetFileName(old.File)));
    }

    async Task DownloadAsync(string url, string sha512, string target, CancellationToken ct)
    {
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Güvensiz indirme adresi");
        if (File.Exists(target) && await HashAsync(target, ct) == sha512) return;

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var tmp = target + ".part";
        using (var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            response.EnsureSuccessStatusCode();
            await using var output = File.Create(tmp);
            await response.Content.CopyToAsync(output, ct);
        }
        if (await HashAsync(tmp, ct) != sha512)
        {
            File.Delete(tmp);
            throw new InvalidDataException($"İndirilen dosya bozuk: {Path.GetFileName(target)}");
        }
        File.Move(tmp, target, true);
    }

    static async Task<string> HashAsync(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA512.HashDataAsync(stream, ct)).ToLowerInvariant();
    }
}
