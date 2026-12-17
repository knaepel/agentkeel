#!/usr/bin/env bash
# Builds AgentKeel-<version>-<arch>.dmg: AgentKeel.app with the app, keel and keel-run inside.
# Usage: build/macos-app.sh [version] [output-dir] [arch]
# Needs the .NET SDK on PATH and macOS tools (sips, iconutil, codesign, hdiutil).
# The bundle is signed ad hoc, so it launches locally; downloaded copies need
# Gatekeeper approval once.
set -euo pipefail

version="${1:-0.1.0}"
out="${2:-dist}"
rid="${3:-osx-arm64}"
root="$(cd "$(dirname "$0")/.." && pwd)"

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
staging="$work/AgentKeel"
app="$staging/AgentKeel.app"
contents="$app/Contents"
macos="$contents/MacOS"
resources="$contents/Resources"
mkdir -p "$macos" "$resources"

common=(--configuration Release --runtime "$rid" --output "$macos" -p:Version="$version" -p:DebugType=none)
single=(--self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true)
dotnet publish "$root/src/AgentKeel.App" "${common[@]}" "${single[@]}"
dotnet publish "$root/src/AgentKeel.Cli" "${common[@]}" "${single[@]}"
dotnet publish "$root/src/AgentKeel.Run" "${common[@]}"

# App, keel and keel-run share Contents/MacOS, so keel-run stays next to keel and AgentKeel.
rm -rf "$macos/keel-run.dSYM"

icon="$root/docs/assets/logo.png"
iconset="$work/agentkeel.iconset"
mkdir "$iconset"
for size in 16 32 64 128 256 512; do
  sips -z "$size" "$size" "$icon" --out "$iconset/icon_${size}x${size}.png" > /dev/null
  double=$((size * 2))
  sips -z "$double" "$double" "$icon" --out "$iconset/icon_${size}x${size}@2x.png" > /dev/null
done
icns="$resources/agentkeel.icns"
iconutil -c icns "$iconset" -o "$icns"

cat > "$contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleName</key>
    <string>AgentKeel</string>
    <key>CFBundleDisplayName</key>
    <string>AgentKeel</string>
    <key>CFBundleIdentifier</key>
    <string>io.agentkeel.AgentKeel</string>
    <key>CFBundleVersion</key>
    <string>$version</string>
    <key>CFBundleShortVersionString</key>
    <string>$version</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleExecutable</key>
    <string>AgentKeel</string>
    <key>CFBundleIconFile</key>
    <string>agentkeel</string>
    <key>LSMinimumSystemVersion</key>
    <string>13.0</string>
    <key>NSHighResolutionCapable</key>
    <true/>
    <key>NSPrincipalClass</key>
    <string>NSApplication</string>
</dict>
</plist>
PLIST

codesign --force --sign - "$app"

ln -s /Applications "$staging/Applications"
mkdir -p "$out"
target="$(cd "$out" && pwd)/AgentKeel-$version-$rid.dmg"
hdiutil create -volname AgentKeel -srcfolder "$staging" -ov -format UDZO "$target"
echo "$target"
