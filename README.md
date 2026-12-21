# TrustTunnel UI — macOS (`ttui-client-macos`)

> **Статус: порт ещё не начат.** В репозитории пока только описание и лицензия — исходного кода
> macOS-клиента ещё нет.

Клиент VPN-протокола **TrustTunnel** для macOS. Платформенно-независимое ядро (модели, `tt://`/TOML,
маршрутизация, подписки, `ConnectionController`, ViewModels) уже готово и лежит в
[ttui-client-shared](https://github.com/trusttunnel-ui/ttui-client-shared); рабочая Windows-версия —
в [ttui-client-windows](https://github.com/trusttunnel-ui/ttui-client-windows).

## Что должно появиться в этом репозитории

Чек-лист порта и контракты — в
[PORTING.md](https://github.com/trusttunnel-ui/ttui-client-shared/blob/main/docs/PORTING.md).

- UI-голова на macOS (MAUI/Mac Catalyst, Avalonia или SwiftUI) по тем же `MainViewModel` и разделам:
  `dashboard`, `servers`, `routing`, `logs`, `settings`.
- Проект `TrustTunnel.Platform.Mac` с адаптерами контрактов `TrustTunnel.Core.Platform`:
  - `IAppPaths` — `~/Library/Application Support/TrustTunnelUI`;
  - `ISecretProtector` — Keychain Services;
  - `ISystemProxy` — `networksetup`/SystemConfiguration либо `UnsupportedSystemProxy`;
  - `IProcessResolver` — libproc/`nettop` (опционально);
  - `IStartupService` — LaunchAgent/`SMAppService`;
  - `IUrlProtocolService` — `CFBundleURLTypes` для схемы `tt://` в `Info.plist`;
  - `ITrafficMeter`, `INetworkProbe`, `IUiDispatcher`, `IEngineManager`.
- Выбор VPN-backend: `DesktopVpnBackend` (если запуск процесса движка допустим) или реализация
  поверх `NEPacketTunnelProvider` (для sandbox/App Store).
- Общий код подключается git-сабмодулем `shared/`
  (`git submodule add https://github.com/trusttunnel-ui/ttui-client-shared.git shared`).

## Сборка

Пока не применимо: исходного кода в репозитории нет.

## Лицензия

MIT, см. [LICENSE](LICENSE). Официальный движок [TrustTunnel Client](https://github.com/TrustTunnel/TrustTunnelClient) —
Apache-2.0.
