# MCsmpPLAY Launcher

C# (.NET 10, Avalonia, NuGet) ile yazılmış, `oyna.mcsmpplay.com.tr` sunucusu için Minecraft: Java Edition launcher'ı.

- Sunucuyu çok oyunculu listesine ekler, oyun açılınca otomatik bağlanır.
- Fabric + Sodium, Lithium, Iris, Complementary shader, ses modları ve Replay Mod'u Modrinth'ten indirir.
- Oyuna resmi Microsoft hesabıyla giriş yapılır (Java Edition gerekir).

## Tek komutla kurulum
Windows (PowerShell):

    irm https://raw.githubusercontent.com/AAS4107/mcsmpplay/main/docs/install.ps1 | iex

Linux ve macOS (Terminal):

    curl -fsSL https://raw.githubusercontent.com/AAS4107/mcsmpplay/main/docs/install.sh | bash

Ana adres (`oyna.mcsmpplay.com.tr`) yanıt vermezse `MCsmpPLAY.aternos.me` denenir.

## İndirme
GitHub → **Actions** → son başarılı `build` → **Artifacts**. `v1.0.0` gibi bir etiket gönderilirse **Releases** altında da yayımlanır.

| Sistem | Dosya |
|---|---|
| Windows | `...-windows-x64.zip` → `McsmpPlayLauncher.exe` |
| Ubuntu / Debian | `sudo apt install ./...-ubuntu-amd64.deb` |
| Fedora | `sudo dnf install ./...-fedora-x86_64.rpm` |
| macOS Intel / M serisi | `...-macos-intel.zip` / `...-macos-apple-silicon.zip` |

macOS paketi Apple onaylı değildir: ilk açılışta Sistem Ayarları → Gizlilik ve Güvenlik → **Yine de Aç**.

## Supabase (launcher hesabı)
1. Supabase'de proje aç. Parolaları Supabase Auth karma olarak saklar.
2. İsteğe bağlı: `supabase/schema.sql` dosyasını SQL Editor'de çalıştır.
3. GitHub → Settings → Secrets and variables → Actions → **Variables**: `SUPABASE_URL`, `SUPABASE_ANON_KEY`.
   `service_role` anahtarını **asla** koyma.

Proje adresi ve herkese açık (publishable) anahtar depoda hazırdır. Ayar boşsa launcher hesabı ekranı gizlenir. Launcher hesabı arayüzde bir kapıdır, sunucuyu korumaz.

## Alan adı (oyna.mcsmpplay.com.tr)
1. `mcsmpplay.com.tr` DNS ayarlarında adı `oyna` olan iki **NS** kaydı ekle: `galileo.aternos.org` ve `columbus.aternos.org`.
2. Aternos → sunucun → **Domains** sayfasına `oyna.mcsmpplay.com.tr` yazıp ekle. Yayılması 24 saati bulabilir.

## Site
`docs/` klasörü sitedir. GitHub → Settings → Pages → **Deploy from a branch** → `main` / `/docs`.
Kayıt ve giriş için `docs/config.js` içine Supabase adresini ve **anon** anahtarını yaz.
Supabase → Authentication → URL Configuration → **Site URL** alanına sitenin adresini yaz.

## Android
Bu launcher Android'de çalışmaz; Java Edition'ı Android'de açmak ayrı bir yerel çalışma ortamı gerektirir.

## Geliştirme
    dotnet run --project tests/McsmpPlay.Tests
    dotnet run --project src/McsmpPlay.App
