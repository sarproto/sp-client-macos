#!/usr/bin/env bash
set -euo pipefail
RID="${1:-osx-arm64}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$ROOT/dist/$RID"
APP="$OUT/Saturn.app"
rm -rf "$APP"
dotnet publish "$ROOT/src/Saturn.Mac.App/Saturn.Mac.App.csproj" -c Release -r "$RID" --self-contained -o "$APP/Contents/MacOS"
mkdir -p "$APP/Contents/Resources" "$APP/Contents/MacOS/engine"
cp -f "$ROOT/macos/Info.plist" "$APP/Contents/Info.plist"
cp -f "$ROOT/macos/AppIcon.icns" "$APP/Contents/Resources/AppIcon.icns" 2>/dev/null || true
cp -f "$ROOT/third_party/saturn/saturn-client" "$APP/Contents/MacOS/engine/saturn-client"
chmod +x "$APP/Contents/MacOS/engine/saturn-client"
codesign --force --deep --sign - --entitlements "$ROOT/macos/Saturn.entitlements" "$APP"
ditto -c -k --sequesterRsrc --keepParent "$APP" "$OUT/Saturn-macos-$RID.zip"
echo "Packaged $APP"
