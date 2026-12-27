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
var proxy = ServerPing.Parse("""{"version":{"name":"Velocity 1.7.2-1.21.11"},"players":{"online":0,"max":20}}""");
Check("vekil sunucuda en yeni sürüm", proxy.GameVersion == "1.21.11");
var down = ServerPing.Parse("""{"version":{"name":"● Offline"},"players":{"online":0,"max":0}}""");
Check("kapalı Aternos", down is { Online: false, GameVersion: null });

var srv = ServerPing.ParseSrv("""{"Answer":[{"data":"0 0 41234 a.aternos.host."}]}""");
Check("SRV kaydı okunur", srv == ("a.aternos.host", 41234));
Check("SRV yoksa boş", ServerPing.ParseSrv("""{"Status":3}""") is null);

// fallback address
string[] both = [AppInfo.ServerAddress, AppInfo.FallbackAddress];
Task<ServerStatus> Fake1(string up2) => Task.FromResult(new ServerStatus(true, 0, 1, up2, null));
var closed = new ServerStatus(false, 0, 0, "Kapalı", null);
var first = await ServerPing.FirstOnlineAsync(both, _ => Fake1("x"));
var second = await ServerPing.FirstOnlineAsync(both, h => h == AppInfo.FallbackAddress ? Fake1("x") : Task.FromResult(closed));
var none = await ServerPing.FirstOnlineAsync(both, _ => Task.FromResult(closed));
Check("ana adres açıksa o seçilir", first?.Address == AppInfo.ServerAddress);
Check("ana adres kapalıysa yedek seçilir", second?.Address == AppInfo.FallbackAddress);
Check("ikisi de kapalıysa bağlantı yok", none is null);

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

// a dependency that pins a version wins over the newest one
var pinned = new HttpClient(new Fake(url =>
{
    if (url.StartsWith("https://cdn/")) return payload;
    string Version(string id, string file, string deps) =>
        $$"""{"project_id":"{{id}}","version_type":"release","game_versions":["1.21.11"],"dependencies":{{deps}},"files":[{"primary":true,"filename":"{{file}}","url":"https://cdn/x","hashes":{"sha512":"{{hash}}"} }]}""";
    if (url.Contains("/version/old")) return Encoding.UTF8.GetBytes(Version("sodium", "sodium-old.jar", "[]"));
    var id = url.Split("/project/")[1].Split('/')[0];
    return Encoding.UTF8.GetBytes("[" + (id == "sodium"
        ? Version("sodium", "sodium-new.jar", "[]")
        : Version("iris", "iris.jar", """[{"dependency_type":"required","project_id":"sodium","version_id":"old"}]""")) + "]");
}));
var game2 = Path.Combine(dir, "game2");
await new ModInstaller(pinned, game2).SyncAsync("1.21.11", [new("sodium", "S", "", true), new("iris", "I", "", true)]);
Check("sabitlenen sürüm seçilir", File.Exists(Path.Combine(game2, "mods", "sodium-old.jar"))
    && !File.Exists(Path.Combine(game2, "mods", "sodium-new.jar")));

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
