#!/usr/bin/env bash
# MCsmpPLAY Launcher kurulumu (Ubuntu/Debian, Fedora, macOS)
set -euo pipefail

main() {
  local api="https://api.github.com/repos/AAS4107/mcsmpplay/releases/latest" suffix tmp url file
  case "$(uname -s)" in
    Darwin)
      if [ "$(sysctl -n hw.optional.arm64 2>/dev/null || echo 0)" = 1 ]; then suffix=macos-apple-silicon.zip
      else suffix=macos-intel.zip; fi ;;
    Linux)
      [ "$(uname -m)" = x86_64 ] || { echo "Yalnızca 64 bit Intel/AMD destekleniyor." >&2; return 1; }
      if command -v apt-get >/dev/null; then suffix=ubuntu-amd64.deb
      elif command -v dnf >/dev/null; then suffix=fedora-x86_64.rpm
      else echo "apt veya dnf bulunamadı." >&2; return 1; fi ;;
    *) echo "Desteklenmeyen sistem." >&2; return 1 ;;
  esac

  url=$(curl -fsSL "$api" | grep -o "https://[^\"]*$suffix" | head -n 1) || true
  [ -n "$url" ] || { echo "İndirme dosyası bulunamadı." >&2; return 1; }
  tmp=$(mktemp -d); chmod 755 "$tmp"; file="$tmp/mcsmpplay-$suffix"
  echo "İndiriliyor: $url"
  curl -fL --progress-bar -o "$file" "$url"

  case "$suffix" in
    *.deb) sudo apt-get install -y "$file" ;;
    *.rpm) sudo dnf install -y "$file" ;;
    *.zip)
      mkdir -p "$HOME/Applications"
      rm -rf "$HOME/Applications/MCsmpPLAY.app"
      ditto -x -k "$file" "$HOME/Applications" ;;
  esac
  rm -rf "$tmp"
  echo "Kurulum tamam: MCsmpPLAY"
}

main
