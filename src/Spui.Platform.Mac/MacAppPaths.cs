using Spui.Core.Platform;

namespace Spui.Platform.Mac;

/// <summary>Standard macOS application storage paths (~/Library/Application Support/SpuiUI).</summary>
public static class MacAppPaths
{
    public const string DefaultFolderName = "SpuiUI";

    public static AppPaths CreateDefault(string? bundledEngineDirectory = null)
    {
        var overrideRoot = Environment.GetEnvironmentVariable("SPUIUI_HOME");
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
