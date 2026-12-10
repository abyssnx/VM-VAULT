#!/usr/bin/env bash
# Builds the Linux packages: self-contained tar.gz and AppImage (x86_64).
# Usage: packaging/linux/package.sh <version> <output-dir>
set -euo pipefail
version="$1"; out="$(mkdir -p "$2" && cd "$2" && pwd)"
root="$(cd "$(dirname "$0")/../.." && pwd)"
work="$(mktemp -d)"
export AVALONIA_TELEMETRY_OPTOUT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1

pub="$work/publish"
dotnet publish "$root/src/VMVault.App/VMVault.App.csproj" -c Release -r linux-x64 --self-contained true \
  -p:DebugType=none -p:SatelliteResourceLanguages=es -o "$pub"
cp "$root/LICENSE" "$pub/LICENSE.txt"
chmod +x "$pub/VMVault"

# tar.gz
name="VMVault-$version-linux-x64"
mkdir -p "$work/$name"
cp -a "$pub/." "$work/$name/"
cp "$root/src/VMVault.App/Assets/vmvault-256.png" "$work/$name/vmvault.png"
tar -C "$work" -czf "$out/$name.tar.gz" "$name"

# AppImage
app="$work/AppDir"
mkdir -p "$app/usr/bin" "$app/usr/share/icons/hicolor/256x256/apps"
cp -a "$pub/." "$app/usr/bin/"
cp "$root/src/VMVault.App/Assets/vmvault-256.png" "$app/vmvault.png"
cp "$root/src/VMVault.App/Assets/vmvault-256.png" "$app/usr/share/icons/hicolor/256x256/apps/vmvault.png"
cat > "$app/vmvault.desktop" <<DESKTOP
[Desktop Entry]
Type=Application
Name=VM Vault
Comment=Inventario y credenciales de máquinas virtuales
Exec=VMVault
Icon=vmvault
Categories=Utility;Security;
Terminal=false
DESKTOP
cat > "$app/AppRun" <<'APPRUN'
#!/bin/sh
here="$(dirname "$(readlink -f "$0")")"
exec "$here/usr/bin/VMVault" "$@"
APPRUN
chmod +x "$app/AppRun"

tool="$work/appimagetool"
curl -fsSL -o "$tool" https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-x86_64.AppImage
chmod +x "$tool"
APPIMAGE_EXTRACT_AND_RUN=1 ARCH=x86_64 "$tool" --no-appstream "$app" "$out/VMVault-$version-x86_64.AppImage"

rm -rf "$work"
ls -la "$out"
