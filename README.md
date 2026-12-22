# TrustTunnel UI — macOS (`ttui-client-macos`)

A simple, kid-friendly **TrustTunnel** VPN client for macOS built around the shared portable layer
[ttui-client-shared](https://github.com/trusttunnel-ui/ttui-client-shared) (`shared/` submodule) and
**Avalonia UI** (`net10.0`).

## What's included

- `src/TrustTunnel.Platform.Mac` (`net10.0`) — macOS platform adapters:
  - `MacAppPaths` — `~/Library/Application Support/TrustTunnelUI` (supports `TRUSTTUNNELUI_HOME` override);
  - `MacSecretProtector` — AES-256-GCM envelope keys backed by macOS Keychain Services (`security` CLI), plus legacy `plain1:` compatibility;
  - `MacSystemProxy` — `networksetup` capture, enable, disable, and restore across active network services;
  - `MacStartupService` — `~/Library/LaunchAgents/org.trusttunnel.ui.plist` generator and toggle;
  - `MacPrivilegeService` — `geteuid()` check and `osascript` administrator relaunch;
  - `MacProtocolService` — `tt://` URL scheme status (`CFBundleURLTypes` in `macos/Info.plist`);
  - `MacProcessResolver` — `lsof`-based local port → process name lookup;
  - `MacTrafficMeter` — `netstat -ibn` interface counter parser;
  - `MacEnginePlatform` — official `trusttunnel_client` (`macos-aarch64` / `macos-x86_64`) discovery and `SIGINT` graceful stop.
- `src/TrustTunnel.Mac.App` (`net10.0`, Avalonia 11) — friendly modern UI with breathing shield orb, one-tap **Turn On / Turn Off**, **Apps & Web / All Apps** mode toggle, **Paste `tt://` link**, dark/bright theme toggle, routing rules, logs, and settings.
- `tests/TrustTunnel.Mac.Tests` — unit tests for macOS adapters.
- `macos/Info.plist`, `macos/TrustTunnel.entitlements`, `scripts/package-app.sh` — macOS `.app` bundle packaging.

## Build and test

```bash
dotnet build TrustTunnel.Mac.slnx -c Release
dotnet test TrustTunnel.Mac.slnx -c Release --no-build
```

Run the UI locally (cross-platform via Avalonia):

```bash
dotnet run --project src/TrustTunnel.Mac.App/TrustTunnel.Mac.App.csproj -c Release
```

Package a `.app` bundle on macOS:

```bash
./scripts/package-app.sh osx-arm64 artifacts/TrustTunnel.app
```

## Notes

- For local development without pushing `ttui-client-shared`, the `shared/` submodule points at the updated local shared commit; push `ttui-client-shared` before running remote GitHub Actions CI.
- On macOS, bundle the official `trusttunnel_client` binary under `engine/` (or download it via Settings → Update engine).

## Installation and Gatekeeper

The released `.app` is ad-hoc signed (not Developer ID signed or notarized). After downloading the
zip, macOS Gatekeeper may block the first launch. Either right-click `TrustTunnel.app` → **Open**,
or remove the quarantine attribute:

```bash
xattr -dr com.apple.quarantine TrustTunnel.app
```

For a warning-free distribution, sign with a Developer ID Application certificate and notarize the
archive with Apple's notary service.

## License

MIT, see [LICENSE](LICENSE). The official [TrustTunnel Client](https://github.com/TrustTunnel/TrustTunnelClient) engine is Apache-2.0.
