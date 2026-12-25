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
        var installed = new List<InstalledMod>();
        var skipped = new List<string>();
        var seen = new HashSet<string>();
        var queue = new Queue<(string Id, string Kind, bool Dependency)>(
            selected.Select(m => (m.Slug, m.Kind, false)));

        while (queue.Count > 0)
        {
            var (id, kind, dependency) = queue.Dequeue();
            progress?.Report($"Mod: {id}");
            var query = $"game_versions={Uri.EscapeDataString($"[\"{gameVersion}\"]")}";
            if (kind == "mod") query += $"&loaders={Uri.EscapeDataString("[\"fabric\"]")}";

            using var response = await http.GetAsync($"{Api}/project/{Uri.EscapeDataString(id)}/version?{query}", ct);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound) { skipped.Add(id); continue; }
            response.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var versions = doc.RootElement.EnumerateArray().ToList();
            var version = versions.FirstOrDefault(v => v.GetProperty("version_type").GetString() == "release");
            if (version.ValueKind == JsonValueKind.Undefined) version = versions.FirstOrDefault();
            if (version.ValueKind == JsonValueKind.Undefined) { if (!dependency) skipped.Add(id); continue; }

            var projectId = version.GetProperty("project_id").GetString()!;
            if (!seen.Add(projectId)) continue;

            var files = version.GetProperty("files").EnumerateArray().ToList();
            var file = files.FirstOrDefault(f => f.GetProperty("primary").GetBoolean());
            if (file.ValueKind == JsonValueKind.Undefined) file = files[0];

            var name = Path.GetFileName(file.GetProperty("filename").GetString()!);
            var folder = Folder(kind);
            await DownloadAsync(file.GetProperty("url").GetString()!,
                file.GetProperty("hashes").GetProperty("sha512").GetString()!,
                Path.Combine(folder, name), ct);
            installed.Add(new InstalledMod(id, name, kind));

            foreach (var dep in version.GetProperty("dependencies").EnumerateArray())
                if (dep.GetProperty("dependency_type").GetString() == "required"
                    && dep.TryGetProperty("project_id", out var p) && p.GetString() is { } depId
                    && !seen.Contains(depId))
                    queue.Enqueue((depId, "mod", true));
        }

        RemoveStale(installed);
        SecureFile.Write(ManifestPath, installed);
        return skipped;
    }

    string Folder(string kind) => Path.Combine(gameDir, kind == "shader" ? "shaderpacks" : "mods");

    void RemoveStale(List<InstalledMod> current)
    {
        foreach (var old in SecureFile.Read<List<InstalledMod>>(ManifestPath) ?? [])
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
