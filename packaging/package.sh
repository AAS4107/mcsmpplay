#!/usr/bin/env bash
# Kullanım: package.sh <rid> <sürüm>   (çıktılar dist/ içine)
set -euo pipefail
rid="$1"; ver="$2"; out="publish/$rid"; mkdir -p dist
dotnet publish src/McsmpPlay.App -c Release -r "$rid" --self-contained true -o "$out"
bin=McsmpPlayLauncher

case "$rid" in
  win-*)
    one="publish/$rid-single"
    dotnet publish src/McsmpPlay.App -c Release -r "$rid" --self-contained true -o "$one" \
      -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true \
      -p:EnableCompressionInSingleFile=true -p:DebugType=none
    cp "$one/$bin.exe" "dist/mcsmpplay-$ver-windows-x64.exe" ;;
  osx-*)
    arch=$([ "$rid" = osx-arm64 ] && echo apple-silicon || echo intel)
    app="publish/$rid-app/MCsmpPLAY.app"
    mkdir -p "$app/Contents/MacOS"
    cp -R "$out"/. "$app/Contents/MacOS/"
    cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleName</key><string>MCsmpPLAY</string>
  <key>CFBundleIdentifier</key><string>me.aternos.mcsmpplay.launcher</string>
  <key>CFBundleExecutable</key><string>$bin</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$ver</string>
  <key>NSHighResolutionCapable</key><true/>
</dict></plist>
PLIST
    chmod +x "$app/Contents/MacOS/$bin"
    codesign --force --deep --sign - "$app"
    ditto -c -k --keepParent "$app" "dist/mcsmpplay-$ver-macos-$arch.zip" ;;
  linux-*)
    root="publish/pkg"; rm -rf "$root"
    mkdir -p "$root/opt/mcsmpplay" "$root/usr/bin" "$root/usr/share/applications"
    cp -R "$out"/. "$root/opt/mcsmpplay/"
    chmod +x "$root/opt/mcsmpplay/$bin"
    ln -s "/opt/mcsmpplay/$bin" "$root/usr/bin/mcsmpplay"
    cat > "$root/usr/share/applications/mcsmpplay.desktop" <<DESKTOP
[Desktop Entry]
Type=Application
Name=MCsmpPLAY Launcher
Exec=/usr/bin/mcsmpplay
Categories=Game;
Terminal=false
DESKTOP
    # Ubuntu / Debian
    fpm -s dir -t deb -n mcsmpplay -v "$ver" -a amd64 -C "$root" -p "dist/mcsmpplay-$ver-ubuntu-amd64.deb" \
      -d libx11-6 -d libice6 -d libsm6 -d libfontconfig1 .
    # Fedora
    fpm -s dir -t rpm -n mcsmpplay -v "$ver" -a x86_64 -C "$root" -p "dist/mcsmpplay-$ver-fedora-x86_64.rpm" \
      -d libX11 -d libICE -d libSM -d fontconfig --rpm-rpmbuild-define "_build_id_links none" . ;;
  *) echo "bilinmeyen hedef: $rid" >&2; exit 1 ;;
esac
