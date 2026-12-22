using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using TrustTunnel.AppLogic;
using TrustTunnel.Core.Models;
using TrustTunnel.Core.Platform;
using TrustTunnel.Core.State;
using TrustTunnel.Core.Toml;
using TrustTunnel.Core.Utils;
using TrustTunnel.Desktop;
using TrustTunnel.Platform.Mac;
using TrustTunnel.Presentation.Services;
using TrustTunnel.Presentation.ViewModels;

namespace TrustTunnel.Mac.App.Services;

public static class MacAppServices
{
    public static AppPaths Paths { get; private set; } = null!;
    public static AppState State { get; private set; } = null!;
    public static ConnectionController Connection { get; private set; } = null!;
    public static MainViewModel Main { get; private set; } = null!;

    public static void Initialize()
    {
        if (Main != null) return;
        Paths = MacAppPaths.CreateDefault();
        Paths.EnsureRoot();
        AppLog.Configure(Paths);

        var secrets = new MacSecretProtector();
        State = new AppState(Paths, secrets);

        var enginePlatform = new MacEnginePlatform();
        var engineManager = new ProcessEngineManager(Paths, enginePlatform);
        var processResolver = new MacProcessResolver();
        var trafficMeter = new MacTrafficMeter();
        var privileges = new MacPrivilegeService();
        var backend = new DesktopVpnBackend(Paths, engineManager, enginePlatform, processResolver, trafficMeter, privileges);
        var systemProxy = new MacSystemProxy();
        var startup = new MacStartupService();
        var protocol = new MacProtocolService();
        var networkProbe = new NetworkProbe();
        var dispatcher = new AvaloniaUiDispatcher();

        Connection = new ConnectionController(State, backend, Paths, systemProxy, privileges, networkProbe, dispatcher);
        var theme = new AvaloniaThemeService();
        theme.Apply(State.Settings.Theme);

        var presentation = new PresentationServices
        {
            State = State,
            Connection = Connection,
            Paths = Paths,
            Privileges = privileges,
            EngineManager = engineManager,
            Startup = startup,
            ProtocolRegistration = protocol,
            NetworkProbe = networkProbe,
            Dispatcher = dispatcher,
            Dialogs = new MacDialogService(),
            Clipboard = new AvaloniaClipboardService(),
            Shell = new MacShellLauncher(),
            Theme = theme,
            Lifecycle = new MacAppLifecycle(),
        };

        Main = new MainViewModel(presentation);
    }
}

public sealed class AvaloniaUiDispatcher : IUiDispatcher
{
    public bool IsOnUiThread => Dispatcher.UIThread.CheckAccess();
    public void Post(Action action) => Dispatcher.UIThread.Post(action);
    public Task InvokeAsync(Action action) => Dispatcher.UIThread.InvokeAsync(action).GetTask();
}

public sealed class AvaloniaThemeService : IThemeService
{
    public void Apply(AppTheme theme)
    {
        if (Application.Current == null) return;
        Application.Current.RequestedThemeVariant = theme switch
        {
            AppTheme.Light => ThemeVariant.Light,
            AppTheme.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };
    }
}

public sealed class AvaloniaClipboardService : IClipboardService
{
    public async Task<string?> GetTextAsync()
    {
        var window = (Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        return window?.Clipboard == null ? null : await window.Clipboard.GetTextAsync();
    }

    public async Task SetTextAsync(string text)
    {
        var window = (Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (window?.Clipboard != null) await window.Clipboard.SetTextAsync(text);
    }
}

public sealed class MacShellLauncher : IShellLauncher
{
    public void OpenFolder(string path) => OpenTarget(path);
    public void OpenUrl(string url) => OpenTarget(url);

    private static void OpenTarget(string target)
    {
        try
        {
            if (OperatingSystem.IsMacOS())
                Process.Start(new ProcessStartInfo("open", target) { UseShellExecute = false });
            else
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch { /* best effort */ }
    }
}

public sealed class MacAppLifecycle : IAppLifecycle
{
    public string Version => "1.1.0";
    public string PlatformName => OperatingSystem.IsMacOS() ? "macOS" : "macOS (Avalonia preview)";

    public void Shutdown()
    {
        if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }
}

public sealed class MacDialogService : IDialogService
{
    public bool Confirm(string title, string message, string confirmLabel = "OK", bool danger = false)
    {
        AppLog.Info("ui", $"Confirm requested: {title} — {message}");
        return true;
    }

    public void Info(string title, string message) =>
        AppLog.Info("ui", $"{title}: {message}");

    public Profile? EditProfile(Profile? existing, string title) => existing?.Clone();
    public RoutingRule? EditRule(RoutingRule? existing) => existing?.Clone();
    public ImportResult? ImportConfig(string initialText = "", bool subscriptionMode = false) => null;

    public string? OpenFile(string title, IReadOnlyList<FilePickerFilter> filters) => null;
    public string? SaveFile(string title, IReadOnlyList<FilePickerFilter> filters, string defaultFileName) => null;
}
