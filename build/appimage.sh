#!/usr/bin/env bash
# Builds AgentKeel-<version>-x86_64.AppImage with the app, keel and keel-run inside.
# Usage: build/appimage.sh [version] [output-dir]
# Needs the .NET SDK, clang (for keel-run's NativeAOT) and appimagetool on PATH or in $APPIMAGETOOL.
set -euo pipefail

version="${1:-0.1.0}"
out="${2:-dist}"
root="$(cd "$(dirname "$0")/.." && pwd)"
tool="${APPIMAGETOOL:-$(command -v appimagetool || true)}"
if [ -z "$tool" ]; then
  echo "appimagetool not found: put it on PATH or set APPIMAGETOOL" >&2
  exit 1
fi

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
appdir="$work/AgentKeel.AppDir"
bin="$appdir/usr/bin"
mkdir -p "$bin"

common=(--configuration Release --runtime linux-x64 --output "$bin" -p:Version="$version" -p:DebugType=none)
single=(--self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true)
dotnet publish "$root/src/AgentKeel.App" "${common[@]}" "${single[@]}"
dotnet publish "$root/src/AgentKeel.Cli" "${common[@]}" "${single[@]}"
dotnet publish "$root/src/AgentKeel.Run" "${common[@]}"

icon="$root/docs/assets/logo.png"
cp "$icon" "$appdir/agentkeel.png"
cp "$icon" "$bin/agentkeel.png"
ln -s agentkeel.png "$appdir/.DirIcon"

cat > "$appdir/agentkeel.desktop" <<'DESKTOP'
[Desktop Entry]
Type=Application
Name=AgentKeel
Comment=MCP servers and skills for every coding agent
Exec=AgentKeel
Icon=agentkeel
Terminal=false
Categories=Development;Utility;
StartupWMClass=AgentKeel
DESKTOP

cat > "$appdir/AppRun" <<'APPRUN'
#!/bin/sh
# "keel ..." runs the CLI from the AppImage; anything else starts the app.
here="$(dirname "$(readlink -f "$0")")"
if [ "${1:-}" = "keel" ]; then
  shift
  exec "$here/usr/bin/keel" "$@"
fi
exec "$here/usr/bin/AgentKeel" "$@"
APPRUN
chmod +x "$appdir/AppRun"

mkdir -p "$out"
target="$(cd "$out" && pwd)/AgentKeel-$version-x86_64.AppImage"
ARCH=x86_64 "$tool" --no-appstream "$appdir" "$target"
echo "$target"
