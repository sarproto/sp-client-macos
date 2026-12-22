#!/usr/bin/env bash
set -euo pipefail

RID="${1:-osx-arm64}"
OUT="${2:-artifacts/TrustTunnel.app}"
ARCHIVE="${3:-}"

rm -rf "$OUT"
mkdir -p "$OUT/Contents/MacOS" "$OUT/Contents/Resources"

dotnet publish src/TrustTunnel.Mac.App/TrustTunnel.Mac.App.csproj \
  -c Release -r "$RID" --self-contained true -o "$OUT/Contents/MacOS"

cp macos/Info.plist "$OUT/Contents/Info.plist"
chmod +x "$OUT/Contents/MacOS/TrustTunnelMac"

if command -v codesign >/dev/null 2>&1; then
  echo "Ad-hoc signing $OUT with macos/TrustTunnel.entitlements..."
  codesign --force --deep --sign - --entitlements macos/TrustTunnel.entitlements "$OUT"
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
