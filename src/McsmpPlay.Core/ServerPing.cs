using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace McsmpPlay.Core;

public sealed record ServerStatus(bool Online, int Players, int MaxPlayers, string Version, string? GameVersion);

public static class ServerPing
{
    public static async Task<ServerStatus> QueryAsync(string host, int port, CancellationToken ct = default)
    {
        var offline = new ServerStatus(false, 0, 0, "Kapalı", null);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(6));
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, timeout.Token);
            var stream = client.GetStream();

            var handshake = new MemoryStream();
            handshake.WriteByte(0);
            WriteVarInt(handshake, -1);
            var name = Encoding.UTF8.GetBytes(host);
            WriteVarInt(handshake, name.Length);
            handshake.Write(name);
            handshake.WriteByte((byte)(port >> 8));
            handshake.WriteByte((byte)port);
            WriteVarInt(handshake, 1);

            var packet = new MemoryStream();
            WriteVarInt(packet, (int)handshake.Length);
            packet.Write(handshake.ToArray());
            packet.Write(new byte[] { 1, 0 });
            await stream.WriteAsync(packet.ToArray(), timeout.Token);

            await ReadVarIntAsync(stream, timeout.Token); // packet length
            await ReadVarIntAsync(stream, timeout.Token); // packet id
            var length = await ReadVarIntAsync(stream, timeout.Token);
            if (length is <= 0 or > 1_000_000) return offline;
            var json = new byte[length];
            await stream.ReadExactlyAsync(json, timeout.Token);
            return Parse(Encoding.UTF8.GetString(json));
        }
        catch (Exception e) when (e is SocketException or IOException or OperationCanceledException
                                      or JsonException or InvalidDataException or KeyNotFoundException
                                      or InvalidOperationException or FormatException)
        {
            ct.ThrowIfCancellationRequested();
            return offline;
        }
    }

    /// <summary>The first address whose server answers as online; null when none does.</summary>
    public static async Task<(string Address, ServerStatus Status)?> FirstOnlineAsync(
        IEnumerable<string> addresses, Func<string, Task<ServerStatus>> query)
    {
        foreach (var address in addresses)
        {
            var status = await query(address);
            if (status.Online) return (address, status);
        }
        return null;
    }

    /// <summary>Follows _minecraft._tcp SRV like the game does (looked up over DNS-over-HTTPS).</summary>
    public static async Task<(string Host, int Port)> ResolveAsync(HttpClient http, string host, int port,
        CancellationToken ct = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            var json = await http.GetStringAsync(
                $"https://dns.google/resolve?name=_minecraft._tcp.{Uri.EscapeDataString(host)}&type=SRV", timeout.Token);
            return ParseSrv(json) ?? (host, port);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException)
        {
            ct.ThrowIfCancellationRequested();
            return (host, port);
        }
    }

    public static (string Host, int Port)? ParseSrv(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("Answer", out var answers)) return null;
        foreach (var answer in answers.EnumerateArray())
        {
            var parts = answer.GetProperty("data").GetString()?.Split(' ');
            if (parts is [_, _, var port, var target] && int.TryParse(port, out var number) && number is > 0 and < 65536)
                return (target.TrimEnd('.'), number);
        }
        return null;
    }

    public static ServerStatus Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var players = doc.RootElement.GetProperty("players");
        var version = doc.RootElement.GetProperty("version").GetProperty("name").GetString() ?? "";
        var online = players.GetProperty("online").GetInt32();
        var max = players.GetProperty("max").GetInt32();
        // Proxies report a range such as "Velocity 1.7.2-1.21.11": the newest (last) one is wanted.
        var match = Regex.Matches(version, @"\b(1\.\d{1,2}(\.\d{1,2})?|2\d\.\d(\.\d)?)\b").LastOrDefault();
        // Aternos answers for stopped servers with a placeholder that says Offline.
        var isUp = !version.Contains("Offline", StringComparison.OrdinalIgnoreCase) && max > 0;
        return new ServerStatus(isUp, online, max, isUp ? version : "Kapalı",
            isUp ? match?.Value : null);
    }

    static void WriteVarInt(Stream s, int value)
    {
        var v = (uint)value;
        while (v >= 0x80) { s.WriteByte((byte)(v | 0x80)); v >>= 7; }
        s.WriteByte((byte)v);
    }

    static async Task<int> ReadVarIntAsync(Stream s, CancellationToken ct)
    {
        var buffer = new byte[1];
        var result = 0;
        for (var shift = 0; shift < 35; shift += 7)
        {
            await s.ReadExactlyAsync(buffer, ct);
            result |= (buffer[0] & 0x7F) << shift;
            if ((buffer[0] & 0x80) == 0) return result;
        }
        throw new InvalidDataException("VarInt çok uzun");
    }
}
