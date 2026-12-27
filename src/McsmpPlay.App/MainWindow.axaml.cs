using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CmlLib.Core;
using CmlLib.Core.Auth;
using CmlLib.Core.ModLoaders.FabricMC;
using CmlLib.Core.ProcessBuilder;
using McsmpPlay.Core;

namespace McsmpPlay.App;

public sealed class Settings
{
    public int RamMb { get; set; } = 4096;
    public bool AutoJoin { get; set; } = true;
    public string? Version { get; set; }
    public Dictionary<string, bool> Mods { get; set; } = new();
}

public partial class MainWindow : Window
{
    readonly HttpClient _http = AppInfo.CreateHttp();
    readonly string _gameDir = Path.Combine(AppInfo.DataDir, "game");
    readonly string _settingsPath = Path.Combine(AppInfo.DataDir, "settings.json");
    readonly Settings _settings;
    readonly MicrosoftAuth _microsoft;
    readonly SupabaseAuth? _supabase;
    readonly Dictionary<string, ToggleSwitch> _modBoxes = new();
    string? _launcherUser;
    CancellationTokenSource? _login;
    bool _busy;
    bool _running;

    public MainWindow()
    {
        InitializeComponent();
        _settings = SecureFile.Read<Settings>(_settingsPath) ?? new Settings();
        _microsoft = new MicrosoftAuth(_http, Path.Combine(AppInfo.DataDir, "microsoft.json"));

        var config = SecureFile.Read<SupabaseConfig>(Path.Combine(AppContext.BaseDirectory, "supabase.json"));
        if (config is { Url: not null, AnonKey: not null, IsValid: true })
            _supabase = new SupabaseAuth(_http, config, Path.Combine(AppInfo.DataDir, "launcher.json"));
        LauncherCard.IsVisible = _supabase is not null;

        // Never offer more memory than the computer can spare.
        var totalMb = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024 * 1024);
        RamSlider.Maximum = Math.Clamp((totalMb - 2048) / 512 * 512, 2048, 12288);
        RamSlider.Value = _settings.RamMb;
        RamText.Text = $"Bellek: {(int)RamSlider.Value} MB";
        RamSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property == Slider.ValueProperty) RamText.Text = $"Bellek: {(int)RamSlider.Value} MB";
        };
        AutoJoinBox.IsChecked = _settings.AutoJoin;

        foreach (var mod in ModCatalog.All)
        {
            var box = new ToggleSwitch
            {
                IsChecked = _settings.Mods.GetValueOrDefault(mod.Slug, mod.Default),
                IsEnabled = mod.Slug != "fabric-api",
                OnContent = "Açık",
                OffContent = "Kapalı",
            };
            _modBoxes[mod.Slug] = box;
            var card = new Border { Width = 262, Margin = new Thickness(0, 0, 12, 12), Padding = new Thickness(16, 12) };
            card.Classes.Add("card");
            var title = new TextBlock { Text = mod.Title, FontWeight = FontWeight.Bold, TextTrimming = TextTrimming.CharacterEllipsis };
            var category = new TextBlock { Text = mod.Category, FontSize = 12, Foreground = CategoryBrush(mod.Category) };
            card.Child = new StackPanel { Spacing = 4, Children = { category, title, box } };
            ModPanel.Children.Add(card);
        }

        // Lets the build take screenshots of each page.
        if (int.TryParse(Environment.GetEnvironmentVariable("MCSMP_TAB"), out var tab)) Tabs.SelectedIndex = tab;

        Opened += async (_, _) => await StartAsync();
        Closing += (_, _) => Save();
    }

    static IBrush CategoryBrush(string category) => new SolidColorBrush(Color.Parse(category switch
    {
        "FPS" => "#4AF2A8",
        "Grafik" => "#B78BFF",
        "Görünüm" => "#6FC3FF",
        "Ses" => "#FFC66D",
        "Kayıt" => "#FF8A8A",
        _ => "#8F9BBA",
    }));

    // Each step stands alone: one failure (no internet, damaged file) must not stop the others.
    async Task StartAsync()
    {
        await RunAsync(() =>
        {
            var list = Path.Combine(_gameDir, "servers.dat");
            ServerList.EnsureServer(list, $"{AppInfo.ServerName} (yedek)", AppInfo.FallbackAddress);
            ServerList.EnsureServer(list, AppInfo.ServerName, AppInfo.ServerAddress);
            return Task.CompletedTask;
        });
        await RunAsync(async () =>
        {
            if (_supabase is not null) _launcherUser = await _supabase.RestoreAsync();
            ShowAccount(null);
        });
        await RunAsync(LoadVersionsAsync);
    }

    async Task LoadVersionsAsync()
    {
        var serverTask = FindServerAsync();
        List<string> versions;
        try { versions = (await new FabricInstaller(_http).GetSupportedVersionNames()).ToList(); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            versions = [];
            StatusText.Text = "Sürüm listesi alınamadı. OYNA'ya basınca tekrar denenecek.";
        }

        var status = (await serverTask)?.Status;
        ServerText.Text = status is not null
            ? $"● Açık — {status.Players}/{status.MaxPlayers} oyuncu — {status.Version}"
            : "○ Sunucu kapalı veya uykuda (Aternos'tan başlatılmalı)";

        VersionBox.ItemsSource = versions;
        VersionBox.SelectedItem = new[] { status?.GameVersion, _settings.Version, AppInfo.FallbackGameVersion }
            .FirstOrDefault(v => v is not null && versions.Contains(v)) ?? versions.FirstOrDefault();
    }

    Task<(string Address, ServerStatus Status)?> FindServerAsync() => ServerPing.FirstOnlineAsync(
        [AppInfo.ServerAddress, AppInfo.FallbackAddress], async address =>
        {
            var (host, port) = await ServerPing.ResolveAsync(_http, address, AppInfo.ServerPort);
            return await ServerPing.QueryAsync(host, port);
        });

    async void OnPlay(object? sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        if (_running) throw new InvalidOperationException("Oyun zaten açık.");
        if (_supabase is not null && _launcherUser is null)
        {
            Tabs.SelectedIndex = 3;
            throw new InvalidOperationException("Önce launcher hesabına giriş yap.");
        }
        if (!_microsoft.HasSavedLogin)
        {
            Tabs.SelectedIndex = 3;
            throw new InvalidOperationException("Önce Microsoft ile giriş yap.");
        }
        if (VersionBox.SelectedItem is null) await LoadVersionsAsync();
        if (VersionBox.SelectedItem is not string gameVersion)
            throw new InvalidOperationException("Sürüm listesi alınamadı. İnterneti kontrol edip yeniden aç.");

        Save();
        StatusText.Text = "Hesap doğrulanıyor…";
        var session = await _microsoft.RefreshAsync();
        ShowAccount(session.Name);

        var selected = ModCatalog.All.Where(m => _modBoxes[m.Slug].IsChecked == true).ToList();
        var progress = new Progress<string>(text => StatusText.Text = text);
        var installer = new ModInstaller(_http, _gameDir);
        var skipped = await installer.SyncAsync(gameVersion, selected, progress);
        ConfigureShader();

        var path = new MinecraftPath(_gameDir);
        var launcher = new MinecraftLauncher(path);
        launcher.FileProgressChanged += (_, args) => Dispatcher.UIThread.Post(() =>
        {
            Progress.Value = args.TotalTasks == 0 ? 0 : (double)args.ProgressedTasks / args.TotalTasks;
            StatusText.Text = $"İndiriliyor: {args.ProgressedTasks}/{args.TotalTasks}";
        });

        var fabric = await new FabricInstaller(_http).Install(gameVersion, path);
        await launcher.InstallAsync(fabric);

        var option = new MLaunchOption
        {
            Session = new MSession(session.Name, session.AccessToken, session.Uuid) { UserType = "msa" },
            MaximumRamMb = _settings.RamMb,
            GameLauncherName = "mcsmpplay",
            GameLauncherVersion = "1.0",
        };
        if (_settings.AutoJoin)
        {
            StatusText.Text = "Sunucuya bakılıyor…";
            if (await FindServerAsync() is not { } server)
                throw new InvalidOperationException("Bağlanılamadı. Sunucu kapalı olabilir; Aternos'tan başlatıp tekrar dene.");
            option.ServerIp = server.Address;
            option.ServerPort = AppInfo.ServerPort;
        }

        var process = await launcher.BuildProcessAsync(fabric, option);
        process.EnableRaisingEvents = true;
        process.Exited += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            _running = false;
            WindowState = WindowState.Normal;
            StatusText.Text = process.ExitCode == 0
                ? "Oyun kapandı."
                : $"Oyun hata ile kapandı (kod {process.ExitCode}). Oyun klasöründeki logs/latest.log dosyasına bak.";
        });
        _running = true;
        process.Start();
        WindowState = WindowState.Minimized;
        StatusText.Text = skipped.Count == 0
            ? "Oyun açıldı."
            : $"Oyun açıldı. Bu sürümde bulunamayan modlar: {string.Join(", ", skipped)}";
    });

    // Turns the downloaded shader on once; later choices made in game are kept.
    void ConfigureShader()
    {
        var config = Path.Combine(_gameDir, "config", "iris.properties");
        var packs = Path.Combine(_gameDir, "shaderpacks");
        if (File.Exists(config) || !Directory.Exists(packs)) return;
        var pack = Directory.GetFiles(packs, "Complementary*.zip").FirstOrDefault();
        if (pack is null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(config)!);
        File.WriteAllText(config, $"shaderPack={Path.GetFileName(pack)}\nenableShaders=true\n");
    }

    async void OnMicrosoft(object? sender, RoutedEventArgs e)
    {
        if (_login is not null) { _login.Cancel(); return; }
        await RunAsync(async () =>
        {
            using var login = _login = new CancellationTokenSource();
            MicrosoftButton.Content = "Girişi iptal et";
            try
            {
                var code = await _microsoft.BeginAsync(login.Token);
                CodeText.Text = $"{code.VerificationUri} adresine gidip şu kodu yaz: {code.UserCode} (panoya kopyalandı)";
                if (Clipboard is { } clipboard) await clipboard.SetTextAsync(code.UserCode);
                await Launcher.LaunchUriAsync(new Uri(code.VerificationUri));
                StatusText.Text = "Tarayıcıda giriş bekleniyor…";
                var session = await _microsoft.CompleteAsync(code, login.Token);
                CodeText.Text = $"Giriş yapıldı: {session.Name}";
                ShowAccount(session.Name);
                StatusText.Text = "Hazır";
            }
            catch (OperationCanceledException) when (login.IsCancellationRequested)
            {
                CodeText.Text = "Giriş iptal edildi.";
                StatusText.Text = "Hazır";
            }
            finally
            {
                _login = null;
                MicrosoftButton.Content = "Microsoft ile giriş yap";
            }
        });
    }

    void OnMicrosoftSignOut(object? sender, RoutedEventArgs e)
    {
        _microsoft.SignOut();
        CodeText.Text = "Microsoft hesabından çıkıldı.";
        ShowAccount(null);
    }

    async void OnSignIn(object? sender, RoutedEventArgs e) => await AccountAsync(false);
    async void OnSignUp(object? sender, RoutedEventArgs e) => await AccountAsync(true);

    Task AccountAsync(bool signUp) => RunAsync(async () =>
    {
        var email = EmailBox.Text?.Trim() ?? "";
        var password = PasswordBox.Text ?? "";
        if (email.Length == 0 || password.Length == 0)
            throw new InvalidOperationException("E-posta ve parola yaz.");
        _launcherUser = signUp
            ? await _supabase!.SignUpAsync(email, password)
            : await _supabase!.SignInAsync(email, password);
        PasswordBox.Text = "";
        ShowAccount(null);
        StatusText.Text = "Launcher hesabına giriş yapıldı.";
    });

    void OnSignOut(object? sender, RoutedEventArgs e)
    {
        _supabase?.SignOut();
        _launcherUser = null;
        ShowAccount(null);
    }

    void OnOpenFolder(object? sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_gameDir);
        Process.Start(new ProcessStartInfo(_gameDir) { UseShellExecute = true });
    }

    void ShowAccount(string? minecraftName) => AccountText.Text =
        minecraftName ?? _launcherUser ?? (_microsoft.HasSavedLogin ? "Microsoft hesabı hazır" : "Giriş yapılmadı");

    void Save()
    {
        _settings.RamMb = (int)RamSlider.Value;
        _settings.AutoJoin = AutoJoinBox.IsChecked == true;
        _settings.Version = VersionBox.SelectedItem as string ?? _settings.Version;
        foreach (var (slug, box) in _modBoxes) _settings.Mods[slug] = box.IsChecked == true;
        SecureFile.Write(_settingsPath, _settings);
    }

    // One operation at a time; errors are shown instead of closing the app.
    async Task RunAsync(Func<Task> work)
    {
        if (_busy) { StatusText.Text = "Önceki işlem sürüyor, biraz bekle."; return; }
        _busy = true;
        PlayButton.IsEnabled = false;
        try { await work(); }
        catch (Exception ex) { StatusText.Text = ex.Message; }
        finally
        {
            _busy = false;
            PlayButton.IsEnabled = true;
            Progress.Value = 0;
        }
    }
}
