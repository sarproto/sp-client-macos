#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

RID="${1:-osx-arm64}"
OUT="${2:-artifacts/Saturn.app}"
ARCHIVE="${3:-}"

ENGINE_DIR="$ROOT/third_party/saturn"
if [ ! -x "$ENGINE_DIR/trusttunnel_client" ]; then
  bash "$ROOT/scripts/fetch-engine.sh" "$ENGINE_DIR"
fi

rm -rf "$OUT"
mkdir -p "$OUT/Contents/MacOS" "$OUT/Contents/Resources" "$OUT/Contents/MacOS/engine"

dotnet publish src/Saturn.Mac.App/Saturn.Mac.App.csproj \
  -c Release -r "$RID" --self-contained true -o "$OUT/Contents/MacOS"

install -m 0755 "$ENGINE_DIR/trusttunnel_client" "$OUT/Contents/MacOS/engine/trusttunnel_client"
if [ -f "$ENGINE_DIR/LICENSE" ]; then
  install -m 0644 "$ENGINE_DIR/LICENSE" "$OUT/Contents/MacOS/engine/LICENSE"
fi

cp macos/Info.plist "$OUT/Contents/Info.plist"
if [ -f "$ROOT/macos/AppIcon.icns" ]; then
  install -m 0644 "$ROOT/macos/AppIcon.icns" "$OUT/Contents/Resources/AppIcon.icns"
fi
chmod +x "$OUT/Contents/MacOS/SaturnMac" "$OUT/Contents/MacOS/engine/trusttunnel_client"

if command -v codesign >/dev/null 2>&1; then
  echo "Ad-hoc signing $OUT with macos/Saturn.entitlements..."
  codesign --force --deep --sign - --entitlements macos/Saturn.entitlements "$OUT"
fi

if [ -n "$ARCHIVE" ]; then
  mkdir -p "$(dirname "$ARCHIVE")"
  rm -f "$ARCHIVE"
  if command -v ditto >/dev/null 2>&1; then
    ditto -c -k --sequesterRsrc --keepParent "$OUT" "$ARCHIVE"
  else
    parent="$(dirname "$OUT")"
    base="$(basename "$OUT")"
    (cd "$parent" && zip -ryq "$(cd "$(dirname "$ARCHIVE")" && pwd)/$(basename "$ARCHIVE")" "$base")
  fi
  echo "Packaged macOS archive at $ARCHIVE"
fi

echo "Built macOS app bundle at $OUT"
