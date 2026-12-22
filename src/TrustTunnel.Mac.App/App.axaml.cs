using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using TrustTunnel.Mac.App.Services;

namespace TrustTunnel.Mac.App;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            MacAppServices.Initialize();
            desktop.MainWindow = new MainWindow(MacAppServices.Main);
            desktop.Exit += (_, _) =>
            {
                try { MacAppServices.Connection.DisconnectAsync().GetAwaiter().GetResult(); } catch { }
                MacAppServices.Main?.Dispose();
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
