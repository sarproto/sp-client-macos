using System.Diagnostics;
using System.Runtime.InteropServices;
using TrustTunnel.Engine;

namespace TrustTunnel.Platform.Mac;

/// <summary>macOS specifics for the official TrustTunnel client executable (arm64 / x86_64).</summary>
public sealed class MacEnginePlatform : IEnginePlatform
{
    public string ExecutableName => "trusttunnel_client";

    public string DownloadAssetMarker =>
        RuntimeInformation.ProcessArchitecture == Architecture.Arm64
            ? "macos-aarch64"
            : "macos-x86_64";

    public IReadOnlyList<string> RuntimeFiles { get; } = [];

    public bool TrySendInterrupt(Process process)
    {
        if (!OperatingSystem.IsMacOS()) return false;
        try
        {
            const int SIGINT = 2;
            return kill(process.Id, SIGINT) == 0;
        }
        catch
        {
            return false;
        }
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int kill(int pid, int sig);
}
