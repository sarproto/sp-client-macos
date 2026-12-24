using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Styling;
using Avalonia.Threading;
using Saturn.Core.Models;
using Saturn.Mac.App.Services;
using Saturn.Presentation;
using Saturn.Presentation.ViewModels;

namespace Saturn.Mac.App;

public partial class MainWindow : Window
{
    private static readonly string[] TabKeys = UiContract.Sections.Select(section => section.Key).ToArray();
    private readonly MainViewModel _main;
    private readonly RadialGradientBrush _ambientBrush;
    private readonly GradientStop _ambientStop0 = new(Color.Parse("#2C5B8DEF"), 0);
    private Color _lastGlowColor = Color.Parse("#2C5B8DEF");
    private string _activePageKey = "dashboard";
    private bool _dark = true;
    private bool _initializingToggles = true;

    public MainWindow() : this(MacAppServices.Main) { }

    public MainWindow(MainViewModel main)
    {
        InitializeComponent();
        _main = main;
        ModeAppsBtn.Content = $"🌐 {UiContract.Texts.AppsAndWeb}";
        ModeAllBtn.Content = $"💻 {UiContract.Texts.WholeDevice}";

        _ambientBrush = new RadialGradientBrush
        {
            Center = new RelativePoint(0.5, 0.48, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.5, 0.48, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.68, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(0.62, RelativeUnit.Relative),
            GradientStops = { _ambientStop0, new GradientStop(Colors.Transparent, 1) }
        };
        AmbientGlow.Background = _ambientBrush;
        ConfigurePageTransitions(HomePage, ServersPage, RoutingPage, LogsPage, SettingsPage);

        _main.PropertyChanged += (_, _) => Dispatcher.UIThread.Post(RefreshAll);
        _main.Dashboard.PropertyChanged += (_, _) => Dispatcher.UIThread.Post(RefreshDashboard);
        _main.Settings.PropertyChanged += (_, _) => Dispatcher.UIThread.Post(RefreshSettingsInfo);
        _main.Servers.Items.CollectionChanged += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (_activePageKey == "servers") RenderServers();
        });
        _main.Routing.Rules.CollectionChanged += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (_activePageKey == "routing") RenderRules();
        });
        _main.Logs.Entries.CollectionChanged += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (_activePageKey == "logs") RenderLogs();
        });

        _dark = _main.Settings.ThemeIndex != (int)AppTheme.Light;
        StartupToggle.IsChecked = _main.Settings.LaunchAtStartup;
        ReconnectToggle.IsChecked = _main.Settings.AutoReconnect;
        SystemProxyToggle.IsChecked = _main.Settings.EnableSystemProxy;
        _initializingToggles = false;

        ApplyThemePalette();
        RefreshAll();
    }

    private Color FgPrimary => Color.Parse(_dark ? UiContract.Palette.TextPrimary : UiContract.Palette.TextPrimaryLight);
    private Color FgSecondary => Color.Parse(_dark ? UiContract.Palette.TextSecondary : "#455875");
    private Color FgMuted => Color.Parse(_dark ? UiContract.Palette.TextMuted : "#64748B");
    private Color CardBg => Color.Parse(_dark ? "#AD131D31" : "#E8FFFFFF");
    private Color DockBg => Color.Parse(_dark ? "#B80D1424" : "#E6FFFFFF");

    private void ApplyThemePalette()
    {
        if (Application.Current != null)
            Application.Current.RequestedThemeVariant = _dark ? ThemeVariant.Dark : ThemeVariant.Light;
        Background = new SolidColorBrush(Color.Parse(_dark ? UiContract.Palette.Background : UiContract.Palette.BackgroundLight));
        ThemeBtn.Content = _dark ? "☀" : "🌙";
        var fg = new SolidColorBrush(FgPrimary);
        HeaderTitle.Foreground = fg;
        StatusTitle.Foreground = fg;
        HeroName.Foreground = fg;
        DockBorder.Background = new SolidColorBrush(DockBg);
        ModePillBorder.Background = new SolidColorBrush(CardBg);
        LogsPage.Background = new SolidColorBrush(CardBg);
        Orb.IsLightTheme = !_dark;
        ApplyThemeToVisualPanel(SettingsPage, fg);
    }

    private static void ApplyThemeToVisualPanel(Control root, IBrush fg)
    {
        if (root is ScrollViewer sv && sv.Content is Panel panel)
        {
            foreach (var child in panel.Children)
            {
                if (child is Border b && b.Child is Grid g)
                {
                    foreach (var gc in g.Children)
                    {
                        if (gc is TextBlock tb) tb.Foreground = fg;
                    }
                }
            }
        }
    }

    private static void ConfigurePageTransitions(params Control[] pages)
    {
        foreach (var page in pages)
        {
            page.Transitions =
            [
                new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(180), Easing = new CubicEaseOut() }
            ];
        }
    }

    private void RefreshAll()
    {
        HeaderTitle.Text = _main.CurrentNav.Key == "dashboard" ? "Saturn" : _main.CurrentTitle;

        var glowColor = _main.SidebarState switch
        {
            ConnectionState.Connected => Color.Parse("#3610D99B"),
            ConnectionState.Connecting or ConnectionState.Reconnecting => Color.Parse("#2EFBBF24"),
            ConnectionState.Error => Color.Parse("#2CFB7185"),
            _ => Color.Parse("#2C5B8DEF"),
        };
        if (glowColor != _lastGlowColor)
        {
            _lastGlowColor = glowColor;
            _ambientStop0.Color = glowColor;
        }

        RefreshDashboard();
        RefreshSettingsInfo();
        if (_activePageKey == "servers") RenderServers();
        else if (_activePageKey == "routing") RenderRules();
        else if (_activePageKey == "logs") RenderLogs();
    }

    private void RefreshSettingsInfo()
    {
        EngineInfoText.Text = string.IsNullOrWhiteSpace(_main.Settings.EngineVersion)
            ? _main.Settings.EngineStatus
            : $"{_main.Settings.EngineStatus} · {_main.Settings.EngineVersion}";
        VersionText.Text = _main.Settings.Version;
    }

    private void RefreshDashboard()
    {
        var d = _main.Dashboard;
        Orb.State = d.State;
        Orb.HasProfile = d.HasProfile;
        Orb.IsLightTheme = !_dark;
        OrbGlyph.Text = !d.HasProfile ? "+" : d.State switch
        {
            ConnectionState.Connected => "✓",
            ConnectionState.Connecting or ConnectionState.Reconnecting => "↻",
            ConnectionState.Error => "!",
            _ => "⏻",
        };

        TopCapsule.IsVisible = d.HasProfile;
        PasteQuickBtn.IsVisible = !d.HasProfile;
        TelemetryCapsule.IsVisible = d.IsConnected;

        HeroName.Text = d.CurrentName;
        HeroInitial.Text = d.CurrentInitial;
        StatusTitle.Text = d.HeroTitle;
        StatusHint.Text = d.HeroHint;
        StatDown.Text = $"↓ {d.SpeedDown}";
        StatUp.Text = $"↑ {d.SpeedUp}";
        StatPing.Text = $"• {d.LatencyText}";
        StatTime.Text = $"⏱ {d.SessionTime}";

        SetActive(ModeAppsBtn, d.IsProxyMode);
        SetActive(ModeAllBtn, !d.IsProxyMode);
    }

    private void RenderServers()
    {
        ServersListPanel.Children.Clear();
        if (_main.Servers.IsEmpty)
        {
            ServersListPanel.Children.Add(new TextBlock
            {
                Text = $"{_main.Servers.EmptyTitle}\n{_main.Servers.EmptyHint}",
                Foreground = new SolidColorBrush(FgMuted),
                Margin = new Thickness(0, 48, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
            });
            return;
        }
        foreach (var item in _main.Servers.Items)
        {
            var row = new Border
            {
                Background = new SolidColorBrush(item.IsConnected
                    ? Color.Parse(_dark ? "#10332C" : "#D9F7ED")
                    : item.IsActive
                        ? Color.Parse(_dark ? "#1B2E52" : "#E2ECFF")
                        : CardBg),
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(12, 10),
            };
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto") };
            var avatar = new Border
            {
                Width = 36, Height = 36, CornerRadius = new CornerRadius(18),
                Background = new SolidColorBrush(Color.Parse(item.IsConnected ? "#10D99B" : "#5B8DEF")),
                Child = new TextBlock
                {
                    Text = item.Initial, Foreground = Brushes.White, FontWeight = FontWeight.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
            var name = new TextBlock
            {
                Text = item.Name, FontWeight = FontWeight.SemiBold, FontSize = 13.5,
                Foreground = new SolidColorBrush(FgPrimary),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            var ping = new TextBlock
            {
                Text = item.HasPing ? $"● {item.PingText}" : "",
                FontSize = 11, Foreground = new SolidColorBrush(FgSecondary),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0)
            };
            var useBtn = new Button
            {
                Content = "▶", Width = 32, Height = 32, CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(Color.Parse(_dark ? "#212F4E" : "#DCE7F7")),
                Foreground = new SolidColorBrush(FgPrimary),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
            };
            var delBtn = new Button
            {
                Content = "✕", Width = 30, Height = 30, CornerRadius = new CornerRadius(15),
                Background = new SolidColorBrush(Color.Parse(_dark ? "#3D1C26" : "#FDE6EC")),
                Foreground = new SolidColorBrush(Color.Parse("#FB7185")),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            ToolTip.SetTip(delBtn, "Delete server");
            var captured = item;
            useBtn.Click += (_, _) => { _main.Servers.Select(captured); ShowPage("dashboard"); };
            delBtn.Click += (_, _) => _main.Servers.DeleteCommand.Execute(captured);
            Grid.SetColumn(avatar, 0);
            Grid.SetColumn(name, 1);
            Grid.SetColumn(ping, 2);
            Grid.SetColumn(useBtn, 3);
            Grid.SetColumn(delBtn, 4);
            grid.Children.Add(avatar);
            grid.Children.Add(name);
            grid.Children.Add(ping);
            grid.Children.Add(useBtn);
            grid.Children.Add(delBtn);
            row.Child = grid;
            ServersListPanel.Children.Add(row);
        }
    }

    private void RenderRules()
    {
        RulesListPanel.Children.Clear();
        SetActive(RouteVpnBtn, _main.Routing.FinalActionProxy);
        SetActive(RouteDirectBtn, _main.Routing.FinalActionDirect);
        foreach (var rule in _main.Routing.Rules)
        {
            var row = new Border
            {
                Background = new SolidColorBrush(CardBg),
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(12, 10),
            };
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            var toggle = new ToggleSwitch { IsChecked = rule.Enabled, Margin = new Thickness(0, 0, 10, 0) };
            var captured = rule;
            toggle.IsCheckedChanged += (_, _) => captured.Enabled = toggle.IsChecked == true;
            var name = new TextBlock
            {
                Text = rule.Name, FontWeight = FontWeight.SemiBold, FontSize = 13,
                Foreground = new SolidColorBrush(FgPrimary), VerticalAlignment = VerticalAlignment.Center
            };
            var icon = new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(15),
                Background = new SolidColorBrush(Color.Parse(rule.Action switch
                {
                    RuleAction.Block => _dark ? "#3D1C26" : "#FDE6EC",
                    RuleAction.Direct => _dark ? "#10332C" : "#D9F7ED",
                    _ => _dark ? "#1B2E52" : "#E2ECFF"
                })),
                Child = new TextBlock
                {
                    Text = rule.Action switch { RuleAction.Block => "⊘", RuleAction.Direct => "🌐", _ => "🌙" },
                    FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetColumn(toggle, 0); Grid.SetColumn(name, 1); Grid.SetColumn(icon, 2);
            grid.Children.Add(toggle); grid.Children.Add(name); grid.Children.Add(icon);
            row.Child = grid;
            RulesListPanel.Children.Add(row);
        }
    }

    private void RenderLogs()
    {
        LogsListPanel.Children.Clear();
        if (_main.Logs.Entries.Count == 0)
        {
            LogsListPanel.Children.Add(new TextBlock
            {
                Text = "No logs yet",
                Foreground = new SolidColorBrush(FgMuted),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 48, 0, 0),
            });
            return;
        }
        foreach (var entry in _main.Logs.Entries.TakeLast(100))
        {
            LogsListPanel.Children.Add(new TextBlock
            {
                Text = $"{entry.Timestamp:HH:mm}  ●  {entry.Message}",
                FontSize = 11, Foreground = new SolidColorBrush(FgSecondary),
                TextWrapping = TextWrapping.Wrap,
            });
        }
    }

    private void ShowPage(string key)
    {
        if (key == _activePageKey) return;
        _activePageKey = key;
        _main.Navigate(key);

        HomePage.IsVisible = key == "dashboard";
        ServersPage.IsVisible = key == "servers";
        RoutingPage.IsVisible = key == "routing";
        LogsPage.IsVisible = key == "logs";
        SettingsPage.IsVisible = key == "settings";

        Control target = key switch
        {
            "servers" => ServersPage,
            "routing" => RoutingPage,
            "logs" => LogsPage,
            "settings" => SettingsPage,
            _ => HomePage,
        };
        target.Opacity = 0;
        Dispatcher.UIThread.Post(() =>
        {
            target.Opacity = 1;
        }, DispatcherPriority.Render);

        var idx = Math.Max(0, Array.IndexOf(TabKeys, key));
        var offsetX = idx * 68.0;
        DockActivePill.RenderTransform = TransformOperations.Parse($"translateX({offsetX}px)");

        SetActive(NavHome, key == "dashboard");
        SetActive(NavServers, key == "servers");
        SetActive(NavRouting, key == "routing");
        SetActive(NavLogs, key == "logs");
        SetActive(NavSettings, key == "settings");
        RefreshAll();
    }

    private static void SetActive(Button b, bool active)
    {
        if (active) b.Classes.Add("active");
        else b.Classes.Remove("active");
    }

    private void NavHome_Click(object? s, RoutedEventArgs e) => ShowPage("dashboard");
    private void NavServers_Click(object? s, RoutedEventArgs e) => ShowPage("servers");
    private void NavRouting_Click(object? s, RoutedEventArgs e) => ShowPage("routing");
    private void NavLogs_Click(object? s, RoutedEventArgs e) => ShowPage("logs");
    private void NavSettings_Click(object? s, RoutedEventArgs e) => ShowPage("settings");

    private void Orb_Clicked(object? s, EventArgs e)
    {
        if (!_main.Dashboard.HasProfile) { ShowPage("servers"); return; }
        _main.Dashboard.ToggleConnectionCommand.Execute(null);
    }

    private void ModeApps_Click(object? s, RoutedEventArgs e) => _main.Dashboard.SetModeCommand.Execute(ConnectionMode.Proxy);
    private void ModeAll_Click(object? s, RoutedEventArgs e) => _main.Dashboard.SetModeCommand.Execute(ConnectionMode.Tun);
    private void PasteLink_Click(object? s, RoutedEventArgs e) => _main.Servers.ImportClipboardCommand.Execute(null);
    private void ServerSearch_Changed(object? s, TextChangedEventArgs e) => _main.Servers.SearchText = ServerSearchBox.Text ?? "";
    private void RouteAllVpn_Click(object? s, RoutedEventArgs e) { _main.Routing.FinalActionProxy = true; RenderRules(); }
    private void RouteSelected_Click(object? s, RoutedEventArgs e) { _main.Routing.FinalActionDirect = true; RenderRules(); }

    private void StartupToggle_Changed(object? s, RoutedEventArgs e)
    {
        if (_initializingToggles) return;
        _main.Settings.LaunchAtStartup = StartupToggle.IsChecked == true;
    }

    private void ReconnectToggle_Changed(object? s, RoutedEventArgs e)
    {
        if (_initializingToggles) return;
        _main.Settings.AutoReconnect = ReconnectToggle.IsChecked == true;
    }

    private void SystemProxyToggle_Changed(object? s, RoutedEventArgs e)
    {
        if (_initializingToggles) return;
        _main.Settings.EnableSystemProxy = SystemProxyToggle.IsChecked == true;
    }

    private void UpdateEngine_Click(object? s, RoutedEventArgs e) => _main.Settings.DownloadEngineCommand.Execute(null);
    private void OpenDataFolder_Click(object? s, RoutedEventArgs e) => _main.Settings.OpenDataFolderCommand.Execute(null);

    private void ThemeBtn_Click(object? s, RoutedEventArgs e)
    {
        _dark = !_dark;
        _main.Settings.ThemeIndex = _dark ? (int)AppTheme.Dark : (int)AppTheme.Light;
        ApplyThemePalette();
        RefreshAll();
    }
}
