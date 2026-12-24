#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
VERSION="${SATURN_ENGINE_VERSION:-1.3.0}"
DEST="${1:-$ROOT/third_party/saturn}"
ASSET="trusttunnel_client-v${VERSION}-macos-universal.tar.gz"
URL="https://github.com/TrustTunnel/TrustTunnelClient/releases/download/v${VERSION}/${ASSET}"
# SHA-256 of the official TrustTunnel Client v1.3.0 macOS universal archive.
EXPECTED="2896dd6e0ddeed6b379c5a7be72b26ba1bbc7ad830182ebc2d1f880965925186"

TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

echo "Downloading Saturn Client v${VERSION} for macOS..."
curl --fail --silent --show-error --location --retry 2 "$URL" -o "$TMP/$ASSET"
if command -v sha256sum >/dev/null 2>&1; then
    ACTUAL="$(sha256sum "$TMP/$ASSET" | awk '{print $1}')"
else
    ACTUAL="$(shasum -a 256 "$TMP/$ASSET" | awk '{print $1}')"
fi
if [ "$ACTUAL" != "$EXPECTED" ]; then
    echo "error: SHA-256 mismatch for $ASSET (expected $EXPECTED, got $ACTUAL)" >&2
    exit 1
fi
tar -xzf "$TMP/$ASSET" -C "$TMP"
EXE="$(find "$TMP" -type f -name trusttunnel_client | head -n 1)"
test -n "$EXE"
mkdir -p "$DEST"
install -m 0755 "$EXE" "$DEST/trusttunnel_client"
LICENSE="$(find "$TMP" -type f -name LICENSE | head -n 1 || true)"
if [ -n "$LICENSE" ]; then
    install -m 0644 "$LICENSE" "$DEST/LICENSE"
fi
echo "Installed official Saturn Client v${VERSION} into $DEST"
