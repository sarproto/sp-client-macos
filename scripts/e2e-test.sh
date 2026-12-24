#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

WORK="$(mktemp -d)"
ENDPOINT_PID=""
TARGET_PID=""
cleanup() {
    [ -n "$ENDPOINT_PID" ] && kill "$ENDPOINT_PID" 2>/dev/null || true
    [ -n "$TARGET_PID" ] && kill "$TARGET_PID" 2>/dev/null || true
    rm -rf "$WORK"
}
trap cleanup EXIT

check_hash() {
    local expected="$1" file="$2" actual
    if command -v sha256sum >/dev/null 2>&1; then
        actual="$(sha256sum "$file" | awk '{print $1}')"
    else
        actual="$(shasum -a 256 "$file" | awk '{print $1}')"
    fi
    if [ "$actual" != "$expected" ]; then
        echo "error: SHA-256 mismatch for $file (expected $expected, got $actual)" >&2
        exit 1
    fi
}

EP_ASSET="trusttunnel-v1.3.1-macos-universal.tar.gz"
EP_URL="https://github.com/TrustTunnel/TrustTunnel/releases/download/v1.3.1/${EP_ASSET}"
EP_SHA="d99f7ec8f363835469e658c2120e9b17190928bb525093504592896c1756f652"
curl --fail --silent --show-error --location --retry 2 "$EP_URL" -o "$WORK/$EP_ASSET"
check_hash "$EP_SHA" "$WORK/$EP_ASSET"
tar -xzf "$WORK/$EP_ASSET" -C "$WORK"
ENDPOINT="$(find "$WORK" -type f -name trusttunnel_endpoint | head -n 1)"
test -n "$ENDPOINT"
chmod +x "$ENDPOINT"

bash "$ROOT/scripts/fetch-engine.sh" "$ROOT/third_party/saturn"
ENGINE="$ROOT/third_party/saturn/trusttunnel_client"
test -x "$ENGINE"

RUN="$WORK/run"
mkdir -p "$RUN"
cd "$RUN"
cat > creds.toml <<'EOF'
[[client]]
username = "e2e-user"
password = "e2e-pass-12345"
EOF
cat > cert.cnf <<'EOF'
[req]
distinguished_name = dn
x509_extensions = v3
prompt = no

[dn]
CN = vpn.test

[v3]
subjectAltName = DNS:vpn.test
basicConstraints = CA:TRUE
keyUsage = digitalSignature,keyEncipherment,keyCertSign
EOF
openssl req -x509 -newkey rsa:2048 -nodes -days 30 \
    -config cert.cnf -out cert.pem -keyout key.pem >/dev/null 2>&1
cat > vpn.toml <<'EOF'
listen_address = "127.0.0.1:17443"
credentials_file = "creds.toml"
allow_private_network_connections = true
[listen_protocols.http1]
[listen_protocols.http2]
EOF
cat > hosts.toml <<'EOF'
[[main_hosts]]
hostname = "vpn.test"
cert_chain_path = "cert.pem"
private_key_path = "key.pem"
EOF
cat > target.py <<'EOF'
from http.server import BaseHTTPRequestHandler, HTTPServer
class Handler(BaseHTTPRequestHandler):
    def do_GET(self):
        body = b"st-e2e-target-ok"
        self.send_response(200)
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)
    def log_message(self, *args):
        pass
HTTPServer(("127.0.0.1", 18080), Handler).serve_forever()
EOF
python3 target.py &
TARGET_PID=$!
"$ENDPOINT" vpn.toml hosts.toml > endpoint.log 2>&1 &
ENDPOINT_PID=$!

python3 - <<'EOF'
import socket, sys, time
for _ in range(100):
    try:
        s = socket.create_connection(("127.0.0.1", 17443), 0.2)
        s.close()
        break
    except OSError:
        time.sleep(0.05)
else:
    sys.exit("endpoint did not start")
EOF
sleep 0.5
LINK="$("$ENDPOINT" vpn.toml hosts.toml -c e2e-user -a 127.0.0.1:17443 --format deeplink --logfile /dev/null | head -n 1)"
test "${LINK:0:5}" = "tt://"

cd "$ROOT"
dotnet run --project tests/Saturn.Mac.E2E/Saturn.Mac.E2E.csproj -c Release -- "$LINK" "$ROOT/third_party/saturn" "http://127.0.0.1:18080/"
