using Sp.Core.Platform;

namespace Sp.Platform.Mac;

/// <summary>Standard macOS application storage paths (~/Library/Application Support/SpUI).</summary>
public static class MacAppPaths
{
    public const string DefaultFolderName = "SpUI";

    public static AppPaths CreateDefault(string? bundledEngineDirectory = null)
    {
        var overrideRoot = Environment.GetEnvironmentVariable("SPUI_HOME");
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
