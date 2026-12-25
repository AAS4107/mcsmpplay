using System.Net;
using System.Security.Cryptography;
using System.Text;
using McsmpPlay.Core;

var failed = 0;
void Check(string name, bool ok) { Console.WriteLine($"{(ok ? "OK  " : "HATA")} {name}"); if (!ok) failed++; }
var dir = Directory.CreateTempSubdirectory("mcsmp").FullName;

using (var client = AppInfo.CreateHttp()) Check("HTTP istemcisi kurulur", client.DefaultRequestHeaders.UserAgent.Count > 0);

// servers.dat
var dat = Path.Combine(dir, "servers.dat");
ServerList.EnsureServer(dat, AppInfo.ServerName, AppInfo.ServerAddress);
ServerList.EnsureServer(dat, AppInfo.ServerName, AppInfo.ServerAddress.ToLowerInvariant());
int Count() => ((ServerList.TagList)ServerList.Read(dat).Find("servers")!.Value).Items.Count;
Check("sunucu bir kez eklenir", Count() == 1);
ServerList.EnsureServer(dat, "Diğer", "example.org");
Check("eski kayıtlar korunur", Count() == 2);
var before = File.ReadAllBytes(dat);
ServerList.Write(dat, ServerList.Read(dat));
Check("NBT oku-yaz aynı", before.SequenceEqual(File.ReadAllBytes(dat)));
File.WriteAllBytes(dat, [10, 0, 0, 9, 0, 7, .. "servers"u8, 0, 0, 0, 0, 0, 0]);
ServerList.EnsureServer(dat, "a", "b");
Check("boş listeye ekleme", Count() == 1);

// status parsing
var up = ServerPing.Parse("""{"version":{"name":"Paper 1.21.4"},"players":{"online":3,"max":20}}""");
Check("açık sunucu sürümü", up is { Online: true, GameVersion: "1.21.4", Players: 3 });
var down = ServerPing.Parse("""{"version":{"name":"● Offline"},"players":{"online":0,"max":0}}""");
Check("kapalı Aternos", down is { Online: false, GameVersion: null });

// mod sync against a fake Modrinth
var payload = Encoding.UTF8.GetBytes("jar");
var hash = Convert.ToHexString(SHA512.HashData(payload)).ToLowerInvariant();
var http = new HttpClient(new Fake(url =>
{
    if (url.StartsWith("https://cdn/")) return payload;
    if (url.Contains("/project/yok/")) return null;
    var id = url.Split("/project/")[1].Split('/')[0];
    var deps = id == "a" ? """[{"dependency_type":"required","project_id":"b"}]""" : "[]";
    return Encoding.UTF8.GetBytes($$"""[{"project_id":"{{id}}","version_type":"release","dependencies":{{deps}},"files":[{"primary":true,"filename":"{{id}}.jar","url":"https://cdn/{{id}}","hashes":{"sha512":"{{hash}}"} }]}]""");
}));
var game = Path.Combine(dir, "game");
var installer = new ModInstaller(http, game);
var skipped = await installer.SyncAsync("1.21.11", [new("a", "A", "", true), new("yok", "Y", "", true)]);
Check("bağımlılık indirilir", File.Exists(Path.Combine(game, "mods", "b.jar")));
Check("uyumsuz mod atlanır", skipped is ["yok"]);
File.WriteAllText(Path.Combine(game, "mods", "elle.jar"), "x");
await installer.SyncAsync("1.21.11", []);
Check("kapatılan mod silinir", !File.Exists(Path.Combine(game, "mods", "a.jar")));
Check("elle eklenen mod kalır", File.Exists(Path.Combine(game, "mods", "elle.jar")));

Directory.Delete(dir, true);
Console.WriteLine(failed == 0 ? "Tüm testler geçti." : $"{failed} test başarısız.");
return failed;

sealed class Fake(Func<string, byte[]?> route) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = route(request.RequestUri!.ToString());
        return Task.FromResult(body is null
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }
}
