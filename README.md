# Sp UI — macOS (`sp-client-macos`)

A simple, kid-friendly **Sp** VPN client for macOS built around the shared portable layer
[sp-client-shared](https://github.com/sarproto/sp-client-shared) (`shared/` submodule) and
**Avalonia UI** (`net10.0`).

## What's included

- `src/Sp.Platform.Mac` (`net10.0`) — macOS platform adapters:
  - `MacAppPaths` — `~/Library/Application Support/SpUI` (supports `SPUI_HOME` override);
  - `MacSecretProtector` — AES-256-GCM envelope keys backed by macOS Keychain Services (`security` CLI), plus legacy `plain1:` compatibility;
  - `MacSystemProxy` — `networksetup` capture, enable, disable, and restore across active network services;
  - `MacStartupService` — `~/Library/LaunchAgents/org.sp.ui.plist` generator and toggle;
  - `MacPrivilegeService` — `geteuid()` check and `osascript` administrator relaunch;
  - `MacProtocolService` — `sar://` URL scheme status (`CFBundleURLTypes` in `macos/Info.plist`);
  - `MacProcessResolver` — `lsof`-based local port → process name lookup;
  - `MacTrafficMeter` — `netstat -ibn` interface counter parser;
  - `MacEnginePlatform` — official `trusttunnel_client` (`macos-aarch64` / `macos-x86_64`) discovery and `SIGINT` graceful stop.
- `src/Sp.Mac.App` (`net10.0`, Avalonia 11) — friendly modern UI with breathing shield orb, one-tap **Turn On / Turn Off**, **Apps & Web / All Apps** mode toggle, **Paste `sar://` link**, dark/bright theme toggle, routing rules, logs, and settings.
- `tests/Sp.Mac.Tests` — unit tests for macOS adapters.
- `macos/Info.plist`, `macos/Sp.entitlements`, `scripts/package-app.sh` — macOS `.app` bundle packaging.

## Build and test

```bash
dotnet build Sp.Mac.slnx -c Release
dotnet test Sp.Mac.slnx -c Release --no-build
```

Run the UI locally (cross-platform via Avalonia):

```bash
dotnet run --project src/Sp.Mac.App/Sp.Mac.App.csproj -c Release
```

Package a `.app` bundle on macOS:

```bash
./scripts/package-app.sh osx-arm64 artifacts/Sp.app
```

## Notes

- For local development without pushing `sp-client-shared`, the `shared/` submodule points at the updated local shared commit; push `sp-client-shared` before running remote GitHub Actions CI.
- The official `trusttunnel_client` engine is downloaded and bundled into `Sp.app/Contents/MacOS/engine/` automatically by `scripts/package-app.sh` via `scripts/fetch-engine.sh` (pinned to v1.3.0 with SHA-256 verification); the app can also update it in **Settings → Update engine**.

## Installation and Gatekeeper

The released `.app` is ad-hoc signed (not Developer ID signed or notarized). After downloading the
zip, macOS Gatekeeper may block the first launch. Either right-click `Sp.app` → **Open**,
or remove the quarantine attribute:

```bash
xattr -dr com.apple.quarantine Sp.app
```

For a warning-free distribution, sign with a Developer ID Application certificate and notarize the
archive with Apple's notary service.

## License

MIT, see [LICENSE](LICENSE). The official [Sp Client](https://github.com/TrustTunnel/TrustTunnelClient) engine is Apache-2.0.
