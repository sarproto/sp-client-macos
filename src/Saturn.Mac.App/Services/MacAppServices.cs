using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Saturn.AppLogic;
using Saturn.Core.Models;
using Saturn.Core.Platform;
using Saturn.Core.State;
using Saturn.Core.Toml;
using Saturn.Core.Utils;
using Saturn.Desktop;
using Saturn.Platform.Mac;
using Saturn.Presentation.Services;
using Saturn.Presentation.ViewModels;

namespace Saturn.Mac.App.Services;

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
    public void OpenFolder(string path)
    {
        try { Directory.CreateDirectory(path); } catch { /* ignore */ }
        OpenTarget(path);
    }

    public void OpenUrl(string url) => OpenTarget(url);

    private static void OpenTarget(string target)
    {
        try
        {
            if (OperatingSystem.IsMacOS())
            {
                var psi = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false };
                psi.ArgumentList.Add(target);
                Process.Start(psi);
            }
            else
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("ui", "Failed to open target: " + ex.Message);
        }
    }
}

public sealed class MacAppLifecycle : IAppLifecycle
{
    public string Version
    {
        get
        {
            var v = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version;
            return v != null ? $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}" : "2.0.0";
        }
    }

    public string PlatformName => OperatingSystem.IsMacOS() ? "macOS" : "macOS (Avalonia preview)";

    public void Shutdown()
    {
        if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }
}

public sealed class MacDialogService : IDialogService
{
    private static Window? MainWindow =>
        (Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    public bool Confirm(string title, string message, string confirmLabel = "OK", bool danger = false)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            AppLog.Info("ui", $"Confirm requested off UI thread: {title} — {message}");
            return false;
        }
        var owner = MainWindow;
        if (owner == null)
        {
            AppLog.Info("ui", $"Confirm requested without window: {title} — {message}");
            return false;
        }

        var result = false;
        var frame = new DispatcherFrame();
        var dialog = BuildDialog(title, message, confirmLabel, "Cancel", danger, ok =>
        {
            result = ok;
            frame.Continue = false;
        });
        dialog.Closed += (_, _) => frame.Continue = false;
        _ = dialog.ShowDialog(owner);
        Dispatcher.UIThread.PushFrame(frame);
        return result;
    }

    public void Info(string title, string message)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var owner = MainWindow;
            if (owner == null)
            {
                AppLog.Info("ui", $"{title}: {message}");
                return;
            }
            var dialog = BuildDialog(title, message, "OK", cancelLabel: null, danger: false, _ => { });
            _ = dialog.ShowDialog(owner);
        });
    }

    public Profile? EditProfile(Profile? existing, string title) => existing?.Clone();
    public RoutingRule? EditRule(RoutingRule? existing) => existing?.Clone();
    public ImportResult? ImportConfig(string initialText = "", bool subscriptionMode = false) => null;

    public string? OpenFile(string title, IReadOnlyList<FilePickerFilter> filters)
    {
        var owner = MainWindow;
        if (owner?.StorageProvider == null || !Dispatcher.UIThread.CheckAccess()) return null;
        string? path = null;
        var frame = new DispatcherFrame();
        _ = PickOpenAsync(owner, title, filters).ContinueWith(t =>
        {
            if (t.IsCompletedSuccessfully) path = t.Result;
            Dispatcher.UIThread.Post(() => frame.Continue = false);
        });
        Dispatcher.UIThread.PushFrame(frame);
        return path;
    }

    public string? SaveFile(string title, IReadOnlyList<FilePickerFilter> filters, string defaultFileName)
    {
        var owner = MainWindow;
        if (owner?.StorageProvider == null || !Dispatcher.UIThread.CheckAccess()) return null;
        string? path = null;
        var frame = new DispatcherFrame();
        _ = PickSaveAsync(owner, title, filters, defaultFileName).ContinueWith(t =>
        {
            if (t.IsCompletedSuccessfully) path = t.Result;
            Dispatcher.UIThread.Post(() => frame.Continue = false);
        });
        Dispatcher.UIThread.PushFrame(frame);
        return path;
    }

    private static async Task<string?> PickOpenAsync(Window owner, string title, IReadOnlyList<FilePickerFilter> filters)
    {
        var types = filters.Select(f => new FilePickerFileType(f.Name)
        {
            Patterns = f.Pattern.Split([';', ' '], StringSplitOptions.RemoveEmptyEntries)
        }).ToList();
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = types.Count > 0 ? types : null,
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    private static async Task<string?> PickSaveAsync(Window owner, string title, IReadOnlyList<FilePickerFilter> filters, string suggested)
    {
        var types = filters.Select(f => new FilePickerFileType(f.Name)
        {
            Patterns = f.Pattern.Split([';', ' '], StringSplitOptions.RemoveEmptyEntries)
        }).ToList();
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggested,
            FileTypeChoices = types.Count > 0 ? types : null,
        });
        return file?.TryGetLocalPath();
    }

    private static Window BuildDialog(string title, string message, string primaryLabel, string? cancelLabel, bool danger, Action<bool> onResult)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 360,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = new SolidColorBrush(Color.Parse("#141E33")),
            Padding = new Thickness(20),
        };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 16, 0, 0),
        };
        if (cancelLabel != null)
        {
            var cancelBtn = new Button { Content = cancelLabel, Padding = new Thickness(14, 7) };
            cancelBtn.Click += (_, _) => { onResult(false); dialog.Close(); };
            buttons.Children.Add(cancelBtn);
        }
        var okBtn = new Button
        {
            Content = primaryLabel,
            Padding = new Thickness(16, 7),
            Background = new SolidColorBrush(Color.Parse(danger ? "#FB7185" : "#5B8DEF")),
            Foreground = Brushes.White,
        };
        okBtn.Click += (_, _) => { onResult(true); dialog.Close(); };
        buttons.Children.Add(okBtn);

        dialog.Content = new StackPanel
        {
            Spacing = 10,
            Margin = new Thickness(20),
            Children =
            {
                new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse("#F4F7FC")) },
                new TextBlock { Text = message, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.Parse("#94A3B8")) },
                buttons,
            },
        };
        return dialog;
    }
}
