#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
SATURN_BIN_DIR="${SATURN_BIN_DIR:-$ROOT/../saturn/target/release}"
SERVER_BIN="$SATURN_BIN_DIR/saturn-server"
CLIENT_BIN="$SATURN_BIN_DIR/saturn-client"

if [[ ! -x "$SERVER_BIN" || ! -x "$CLIENT_BIN" ]]; then
  echo "Build saturn-server and saturn-client first (cargo build --release --workspace in saturn/)." >&2
  exit 1
fi

TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"; kill ${SRV_PID:-} 2>/dev/null || true' EXIT
DEV_OUT="$("$CLIENT_BIN" --generate-device)"
DEV_KEY="$(echo "$DEV_OUT" | awk '/device-key:/{print $2}')"
DEV_PUB="$(echo "$DEV_OUT" | awk '/device-pub:/{print $2}')"
"$SERVER_BIN" keygen --out "$TMP/server.key" >/dev/null
cat >"$TMP/server.toml" <<EOF
listen_udp = "127.0.0.1:14433"
listen_tcp = "127.0.0.1:14433"
stealth = true
[tls]
server_key_file = "$TMP/server.key"
sni = "localhost"
[egress]
allow_private = true
[[devices]]
name = "mac-e2e"
public_key = "$DEV_PUB"
enabled = true
EOF
"$SERVER_BIN" --config "$TMP/server.toml" >"$TMP/server.log" 2>&1 &
SRV_PID=$!
sleep 1
PIN="$(awk '/tls cert sha256:/{print $4}' "$TMP/server.log" | head -n1)"
LINK="saturn://v1?addr=127.0.0.1:14433&sni=localhost&pin=${PIN}&key=${DEV_KEY}&transport=auto&stealth=1#MacE2E"
dotnet run --project "$ROOT/tests/Saturn.Mac.E2E/Saturn.Mac.E2E.csproj" -- "$LINK" "$CLIENT_BIN"
