#!/usr/bin/env bash
set -euo pipefail
VERSION="${1:-1.0.0}"
OUT_DIR="$(cd "$(dirname "$0")/.." && pwd)/third_party/saturn"
mkdir -p "$OUT_DIR"

LOCAL_BIN="$(cd "$(dirname "$0")/../.." && pwd)/saturn/target/release/saturn-client"
if [[ -x "$LOCAL_BIN" ]]; then
  cp -f "$LOCAL_BIN" "$OUT_DIR/saturn-client"
  chmod +x "$OUT_DIR/saturn-client"
  echo "Copied local saturn-client -> $OUT_DIR"
  exit 0
fi

ASSET="saturn-v${VERSION}-macos-universal.tar.gz"
URL="https://github.com/saturn-vpn/saturn/releases/download/v${VERSION}/${ASSET}"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
curl -fsSL "$URL" -o "$TMP/$ASSET"
tar -xzf "$TMP/$ASSET" -C "$TMP"
BIN="$(find "$TMP" -type f -name saturn-client | head -n1)"
cp -f "$BIN" "$OUT_DIR/saturn-client"
chmod +x "$OUT_DIR/saturn-client"
echo "Installed saturn-client v${VERSION} -> $OUT_DIR"
