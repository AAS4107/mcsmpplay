namespace McsmpPlay.Core;

public static class AppInfo
{
    public const string ServerName = "MCsmpPLAY";
    public const string ServerAddress = "oyna.mcsmpplay.com.tr";
    /// <summary>Earlier addresses; their entries are removed from the server list.</summary>
    public static readonly string[] OldAddresses = ["MCsmpPLAY.aternos.me"];
    public const int ServerPort = 25565;
    public const string FallbackGameVersion = "1.21.11";

    public static string DataDir
    {
        get
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData,
                Environment.SpecialFolderOption.Create);
            return Path.Combine(root, "mcsmpplay");
        }
    }

    public static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("mcsmpplay-launcher/1.0 (github.com/AAS4107/mcsmpplay)");
        return http;
    }
}
