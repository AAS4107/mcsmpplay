// Downloads the real game, Fabric and mods. It never starts the game.
using CmlLib.Core;
using CmlLib.Core.ModLoaders.FabricMC;
using McsmpPlay.Core;

var http = AppInfo.CreateHttp();
var dir = Directory.CreateTempSubdirectory("mcsmp-it").FullName;
var version = AppInfo.FallbackGameVersion;
try
{
    var (host, port) = await ServerPing.ResolveAsync(http, AppInfo.ServerAddress, AppInfo.ServerPort);
    var status = await ServerPing.QueryAsync(host, port);
    Console.WriteLine($"::notice title=sunucu::{host}:{port} açık={status.Online} sürüm={status.Version}");
    version = status.GameVersion ?? version;

    var skipped = await new ModInstaller(http, dir).SyncAsync(version, ModCatalog.All);
    var mods = Directory.GetFiles(Path.Combine(dir, "mods")).Select(Path.GetFileName).Order();
    Console.WriteLine($"::notice title=modlar {version}::{string.Join(", ", mods)}");
    Console.WriteLine($"::notice title=bulunamayan {version}::{string.Join(", ", skipped)}");

    var path = new MinecraftPath(dir);
    var launcher = new MinecraftLauncher(path);
    var fabric = await new FabricInstaller(http).Install(version, path);
    await launcher.InstallAsync(fabric);
    var java = launcher.GetJavaPath(await launcher.GetVersionAsync(fabric));
    if (java is null || !File.Exists(java)) throw new FileNotFoundException("Java indirilemedi");
    Console.WriteLine($"::notice title=kurulum::{fabric} ve Java hazır");
    return 0;
}
catch (Exception e)
{
    var text = e.ToString();
    Console.WriteLine($"::error title=kurulum::{text[..Math.Min(text.Length, 2500)].Replace("%", "%25").Replace("\r", "").Replace("\n", "%0A")}");
    return 1;
}
finally { Directory.Delete(dir, true); }
