using TrustTunnel.Core.Platform;

namespace TrustTunnel.Platform.Mac;

/// <summary>Standard macOS application storage paths (~/Library/Application Support/TrustTunnelUI).</summary>
public static class MacAppPaths
{
    public const string DefaultFolderName = "TrustTunnelUI";

    public static AppPaths CreateDefault(string? bundledEngineDirectory = null)
    {
        var overrideRoot = Environment.GetEnvironmentVariable("TRUSTTUNNELUI_HOME");
        var root = !string.IsNullOrWhiteSpace(overrideRoot)
            ? overrideRoot
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Library",
                "Application Support",
                DefaultFolderName);

        var engineDir = bundledEngineDirectory
                        ?? Path.Combine(AppContext.BaseDirectory, "engine");

        return new AppPaths(root, engineDir);
    }
}
