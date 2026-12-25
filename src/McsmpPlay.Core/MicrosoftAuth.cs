using System.Net.Http.Json;
using System.Text.Json;

namespace McsmpPlay.Core;

public sealed record GameSession(string Name, string Uuid, string AccessToken);
public sealed record DeviceCode(string UserCode, string VerificationUri, string Code, int Interval, int ExpiresIn);
sealed record StoredLogin(string RefreshToken);

/// <summary>Official Microsoft sign-in (device code). Works the same on every desktop OS.</summary>
public sealed class MicrosoftAuth(HttpClient http, string storePath)
{
    // Minecraft: Java Edition's public title id.
    const string ClientId = "00000000402b5328";
    const string Scope = "service::user.auth.xboxlive.com::MBI_SSL";

    public bool HasSavedLogin => SecureFile.Read<StoredLogin>(storePath) is not null;
    public void SignOut() => File.Delete(storePath);

    public async Task<DeviceCode> BeginAsync(CancellationToken ct = default)
    {
        var json = await FormAsync("https://login.live.com/oauth20_connect.srf", new()
        {
            ["client_id"] = ClientId, ["scope"] = Scope, ["response_type"] = "device_code",
        }, ct);
        return new DeviceCode(Str(json, "user_code"), Str(json, "verification_uri"), Str(json, "device_code"),
            json.GetProperty("interval").GetInt32(), json.GetProperty("expires_in").GetInt32());
    }

    public async Task<GameSession> CompleteAsync(DeviceCode code, CancellationToken ct = default)
    {
        var interval = Math.Max(code.Interval, 2);
        var deadline = DateTime.UtcNow.AddSeconds(code.ExpiresIn);
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromSeconds(interval), ct);
            var json = await FormAsync("https://login.live.com/oauth20_token.srf", new()
            {
                ["client_id"] = ClientId, ["device_code"] = code.Code,
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
            }, ct, allowError: true);

            if (json.TryGetProperty("access_token", out _)) return await FinishAsync(json, ct);
            var error = json.TryGetProperty("error", out var e) ? e.GetString() : null;
            if (error == "slow_down") interval += 5;
            else if (error != "authorization_pending")
                throw new InvalidOperationException($"Microsoft girişi başarısız: {error}");
        }
        throw new TimeoutException("Giriş kodunun süresi doldu.");
    }

    public async Task<GameSession> RefreshAsync(CancellationToken ct = default)
    {
        var saved = SecureFile.Read<StoredLogin>(storePath)
                    ?? throw new InvalidOperationException("Önce Microsoft ile giriş yap.");
        var json = await FormAsync("https://login.live.com/oauth20_token.srf", new()
        {
            ["client_id"] = ClientId, ["scope"] = Scope,
            ["grant_type"] = "refresh_token", ["refresh_token"] = saved.RefreshToken,
        }, ct);
        return await FinishAsync(json, ct);
    }

    async Task<GameSession> FinishAsync(JsonElement oauth, CancellationToken ct)
    {
        SecureFile.Write(storePath, new StoredLogin(Str(oauth, "refresh_token")));

        var user = await JsonAsync("https://user.auth.xboxlive.com/user/authenticate", new
        {
            Properties = new
            {
                AuthMethod = "RPS", SiteName = "user.auth.xboxlive.com",
                RpsTicket = "t=" + Str(oauth, "access_token"),
            },
            RelyingParty = "http://auth.xboxlive.com", TokenType = "JWT",
        }, "Xbox girişi", ct);

        var xsts = await JsonAsync("https://xsts.auth.xboxlive.com/xsts/authorize", new
        {
            Properties = new { SandboxId = "RETAIL", UserTokens = new[] { Str(user, "Token") } },
            RelyingParty = "rp://api.minecraftservices.com/", TokenType = "JWT",
        }, "Xbox yetkisi (hesapta Xbox profili olmalı)", ct);

        var hash = Str(xsts.GetProperty("DisplayClaims").GetProperty("xui")[0], "uhs");
        var minecraft = await JsonAsync("https://api.minecraftservices.com/authentication/login_with_xbox",
            new { identityToken = $"XBL3.0 x={hash};{Str(xsts, "Token")}" }, "Minecraft girişi", ct);
        var token = Str(minecraft, "access_token");

        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.minecraftservices.com/minecraft/profile");
        request.Headers.Authorization = new("Bearer", token);
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            throw new InvalidOperationException("Bu hesapta Minecraft: Java Edition yok.");
        response.EnsureSuccessStatusCode();
        var profile = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        return new GameSession(Str(profile, "name"), Str(profile, "id"), token);
    }

    static string Str(JsonElement e, string name) =>
        e.GetProperty(name).GetString() ?? throw new InvalidDataException($"Eksik alan: {name}");

    async Task<JsonElement> FormAsync(string url, Dictionary<string, string> form, CancellationToken ct,
        bool allowError = false)
    {
        using var response = await http.PostAsync(url, new FormUrlEncodedContent(form), ct);
        if (!allowError && !response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Microsoft girişi başarısız ({(int)response.StatusCode}). Tekrar giriş yap.");
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    async Task<JsonElement> JsonAsync(string url, object body, string step, CancellationToken ct)
    {
        using var content = new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
        request.Headers.Accept.Add(new("application/json"));
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"{step} başarısız ({(int)response.StatusCode}).");
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }
}
