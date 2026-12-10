#!/usr/bin/env bash
# Builds "VM Vault.app" zipped for Apple Silicon (osx-arm64) and Intel (osx-x64). Runs on macOS (sips, iconutil, ditto).
# The bundle is only ad-hoc signed (required to run on Apple Silicon): it is NOT signed with a developer certificate nor notarized.
# Usage: packaging/macos/package.sh <version> <output-dir>
set -euo pipefail
version="$1"; out="$(mkdir -p "$2" && cd "$2" && pwd)"
root="$(cd "$(dirname "$0")/../.." && pwd)"
work="$(mktemp -d)"
export AVALONIA_TELEMETRY_OPTOUT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1

# Icon
iconset="$work/vmvault.iconset"; mkdir -p "$iconset"
src="$root/src/VMVault.App/Assets/vmvault-256.png"
for s in 16 32 64 128 256; do
  sips -z $s $s "$src" --out "$iconset/icon_${s}x${s}.png" >/dev/null
done
for s in 16 32 128; do cp "$iconset/icon_$((s*2))x$((s*2)).png" "$iconset/icon_${s}x${s}@2x.png"; done
iconutil -c icns "$iconset" -o "$work/vmvault.icns"

for rid in osx-arm64 osx-x64; do
  pub="$work/publish-$rid"
  dotnet publish "$root/src/VMVault.App/VMVault.App.csproj" -c Release -r "$rid" --self-contained true \
    -p:DebugType=none -p:SatelliteResourceLanguages=es -o "$pub"

  bundle="$work/$rid/VM Vault.app"
  mkdir -p "$bundle/Contents/MacOS" "$bundle/Contents/Resources"
  cp -a "$pub/." "$bundle/Contents/MacOS/"
  cp "$work/vmvault.icns" "$bundle/Contents/Resources/vmvault.icns"
  cp "$root/LICENSE" "$bundle/Contents/Resources/LICENSE.txt"
  cat > "$bundle/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>VM Vault</string>
  <key>CFBundleDisplayName</key><string>VM Vault</string>
  <key>CFBundleIdentifier</key><string>io.github.abyssnx.vmvault</string>
  <key>CFBundleVersion</key><string>$version</string>
  <key>CFBundleShortVersionString</key><string>$version</string>
  <key>CFBundleExecutable</key><string>VMVault</string>
  <key>CFBundleIconFile</key><string>vmvault.icns</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>LSMinimumSystemVersion</key><string>12.0</string>
  <key>NSHighResolutionCapable</key><true/>
  <key>CFBundleDevelopmentRegion</key><string>es</string>
</dict>
</plist>
PLIST
  chmod +x "$bundle/Contents/MacOS/VMVault"
  codesign --force --deep --sign - "$bundle"
  ditto -c -k --keepParent "$bundle" "$out/VMVault-$version-macos-${rid#osx-}.zip"
done

rm -rf "$work"
ls -la "$out"
