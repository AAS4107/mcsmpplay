using System.Net.Http.Json;
using System.Text.Json;

namespace McsmpPlay.Core;

public sealed record SupabaseConfig(string Url, string AnonKey)
{
    public bool IsValid => Url.StartsWith("https://", StringComparison.Ordinal) && AnonKey.Length > 20;
}

sealed record SupabaseStored(string RefreshToken);

/// <summary>
/// Launcher account. The password goes to Supabase Auth over HTTPS and is stored there as a hash;
/// the launcher never writes it anywhere.
/// </summary>
public sealed class SupabaseAuth(HttpClient http, SupabaseConfig config, string storePath)
{
    public Task<string> SignInAsync(string email, string password, CancellationToken ct = default) =>
        SendAsync("token?grant_type=password", new { email, password }, ct);

    public async Task<string> SignUpAsync(string email, string password, CancellationToken ct = default)
    {
        if (password.Length < 8) throw new InvalidOperationException("Parola en az 8 karakter olmalı.");
        return await SendAsync("signup", new { email, password }, ct);
    }

    public async Task<string?> RestoreAsync(CancellationToken ct = default)
    {
        var saved = SecureFile.Read<SupabaseStored>(storePath);
        if (saved is null) return null;
        try { return await SendAsync("token?grant_type=refresh_token", new { refresh_token = saved.RefreshToken }, ct); }
        catch (InvalidOperationException) { SignOut(); return null; }
    }

    public void SignOut() => File.Delete(storePath);

    async Task<string> SendAsync(string route, object body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{config.Url.TrimEnd('/')}/auth/v1/{route}")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Add("apikey", config.AnonKey);
        using var response = await http.SendAsync(request, ct);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        if (!response.IsSuccessStatusCode)
        {
            var message = new[] { "msg", "error_description", "message" }
                .Select(k => json.TryGetProperty(k, out var v) ? v.GetString() : null)
                .FirstOrDefault(v => v is not null);
            throw new InvalidOperationException(message ?? $"Sunucu hatası ({(int)response.StatusCode})");
        }
        if (!json.TryGetProperty("refresh_token", out var refresh))
            throw new InvalidOperationException("Kayıt alındı. E-postandaki onay bağlantısına tıklayıp giriş yap.");
        SecureFile.Write(storePath, new SupabaseStored(refresh.GetString()!));
        return json.GetProperty("user").GetProperty("email").GetString() ?? "";
    }
}
