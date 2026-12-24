<p align="center">
  <img src="https://raw.githubusercontent.com/saturn-vpn/.github/main/assets/banners/saturn-client-macos.svg" alt="Saturn for macOS" width="100%" />
</p>

<p align="center">
  <a href="https://github.com/saturn-vpn/saturn-client-macos/actions/workflows/ci.yml"><img src="https://github.com/saturn-vpn/saturn-client-macos/actions/workflows/ci.yml/badge.svg" alt="CI" /></a>
  <a href="https://github.com/saturn-vpn/saturn-client-macos/releases/latest"><img src="https://img.shields.io/github/v/release/saturn-vpn/saturn-client-macos?color=5B8DEF&label=release" alt="Latest Release" /></a>
  <a href="https://saturn-vpn.github.io/clients/macos"><img src="https://img.shields.io/badge/docs-saturn-vpn.github.io-8B5CF6" alt="Docs" /></a>
  <img src="https://img.shields.io/badge/platform-Apple%20Silicon%20%7C%20Intel-0B0F1A" alt="macOS" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-10D99B" alt="MIT License" /></a>
</p>

<p align="center">
  <a href="https://saturn-vpn.github.io/">Website</a> ·
  <a href="https://saturn-vpn.github.io/clients/macos">Docs</a> ·
  <a href="https://github.com/saturn-vpn/saturn-panel">Panel</a> ·
  <a href="https://github.com/saturn-vpn/saturn">Protocol</a> ·
  <a href="https://github.com/saturn-vpn/saturn-client-windows">Windows</a> ·
  <a href="https://github.com/saturn-vpn/saturn-client-android">Android</a> ·
  <a href="https://github.com/saturn-vpn/saturn-client-ios">iOS</a> ·
  <a href="https://github.com/saturn-vpn/saturn-client-shared">Shared Core</a>
</p>

# Saturn for macOS

A modern, minimal open-source VPN client for macOS (Apple Silicon & Intel) built with **Avalonia 11** and **.NET 10** around the shared portable [saturn-client-shared](https://github.com/saturn-vpn/saturn-client-shared) layer (`shared/` submodule) and the upstream [TrustTunnel Client](https://github.com/TrustTunnel/TrustTunnelClient) engine (Apache-2.0, v1.3.0).

## What's included

- **`src/Saturn.Platform.Mac`** (`net10.0`) — macOS platform adapters:
  - `MacAppPaths` — `~/Library/Application Support/Saturn` (supports `SATURN_HOME` override);
  - `MacSecretProtector` — AES-256-GCM envelope keys backed by macOS Keychain Services via `security -i` stdin (no secrets on argv), plus legacy `plain1:` compatibility;
  - `MacSystemProxy` — `networksetup` capture, enable, disable, and restore (including `proxybypassdomains`) across active network services;
  - `MacStartupService` — `~/Library/LaunchAgents/org.saturn.ui.plist` launch-at-login toggle;
  - `MacPrivilegeService` — `geteuid()` check and POSIX-quoted `osascript` administrator relaunch preserving `SATURN_HOME`;
  - `MacProtocolService` — `saturn://` and `tt://` URL scheme registration via `CFBundleURLTypes` in `macos/Info.plist`;
  - `MacProcessResolver` — `lsof`-based local port → process name lookup (excluding own PID);
  - `MacTrafficMeter` — `netstat -ibn` counter parser supporting both 10-column `utun` and 11-column formats;
  - `MacEnginePlatform` — upstream `trusttunnel_client` (`macos-universal`) discovery and `SIGINT` graceful stop.
- **`src/Saturn.Mac.App`** (`net10.0`, Avalonia 11) — 5-tab UI (`Home`, `Servers`, `Routing`, `Logs`, `Settings`), VSync kinetic orb, `saturn://`/`tt://` deep-link activation, CLI arg handling, dark/light theme support, native Avalonia dialogs & file pickers, and server deletion.
- **`tests/Saturn.Mac.Tests`** — unit tests for macOS platform adapters.
- **`macos/` & `scripts/`** — `Info.plist` (`AppIcon.icns`), entitlements, `package-app.sh`, SHA-256 pinned `fetch-engine.sh`, and real-endpoint `e2e-test.sh`.

## Installation and Gatekeeper

Download `saturn-client-macos-osx-arm64.zip` (Apple Silicon) or `saturn-client-macos-osx-x64.zip` (Intel) from [Releases](https://github.com/saturn-vpn/saturn-client-macos/releases/latest) and verify its SHA-256 against `SHA256SUMS.txt`.

The released `.app` is ad-hoc signed (not Developer ID notarized). On first launch, either right-click `Saturn.app` → **Open**, or remove the quarantine attribute:

```bash
xattr -dr com.apple.quarantine Saturn.app
```

## Build and test

```bash
git clone --recursive https://github.com/saturn-vpn/saturn-client-macos.git
cd saturn-client-macos

python3 shared/scripts/check-ui-contract.py --repo .
dotnet build Saturn.Mac.slnx -c Release
dotnet test Saturn.Mac.slnx -c Release --no-build
```

Package a `.app` bundle on macOS:

```bash
./scripts/package-app.sh osx-arm64 artifacts/Saturn.app
```

Full documentation is available at [https://saturn-vpn.github.io/clients/macos](https://saturn-vpn.github.io/clients/macos).

## Attribution & License

Application code is licensed under the **MIT License** ([LICENSE](LICENSE)). The bundled **TrustTunnel Client** engine (v1.3.0, AdGuard Software Limited / TrustTunnel) is licensed under **Apache-2.0**.
