using System.Net;
using System.Runtime.InteropServices;
using System.Security;
using Saturn.Core.Platform;

namespace Saturn.Platform.Mac;

public sealed class MacPrivilegeService : IPrivilegeService
{
    public bool IsElevated
    {
        get
        {
            if (!OperatingSystem.IsMacOS()) return false;
            try { return geteuid() == 0; } catch { return false; }
        }
    }

    public bool IsElevationSupported => OperatingSystem.IsMacOS();
    public string ExecutablePath => Environment.ProcessPath ?? "";

    public bool RelaunchElevated(string arguments)
    {
        if (!OperatingSystem.IsMacOS() || string.IsNullOrWhiteSpace(ExecutablePath)) return false;
        var userHome = MacAppPaths.CreateDefault().Root;
        var shellParts = new List<string>
        {
            $"SATURN_HOME={PosixQuote(userHome)}",
            PosixQuote(ExecutablePath),
        };
        foreach (var arg in SplitArguments(arguments))
            shellParts.Add(PosixQuote(arg));

        var shellCmd = string.Join(' ', shellParts) + " >/dev/null 2>&1 &";
        var escapedForAppleScript = shellCmd.Replace("\\", "\\\\").Replace("\"", "\\\"");
        var (code, _) = MacCommandRunner.Run("/usr/bin/osascript",
            ["-e", $"do shell script \"{escapedForAppleScript}\" with administrator privileges"]);
        return code == 0;
    }

    private static string PosixQuote(string value) =>
        "'" + value.Replace("'", "'\\''") + "'";

    private static IEnumerable<string> SplitArguments(string arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments)) yield break;
        var current = new System.Text.StringBuilder();
        var inQuote = false;
        var quoteChar = '\0';
        for (var i = 0; i < arguments.Length; i++)
        {
            var c = arguments[i];
            if (inQuote)
            {
                if (c == quoteChar) inQuote = false;
                else current.Append(c);
            }
            else if (c is '"' or '\'')
            {
                inQuote = true;
                quoteChar = c;
            }
            else if (char.IsWhiteSpace(c))
            {
                if (current.Length > 0)
                {
                    yield return current.ToString();
                    current.Clear();
                }
            }
            else
            {
                current.Append(c);
            }
        }
        if (current.Length > 0) yield return current.ToString();
    }

    [DllImport("libc")]
    private static extern uint geteuid();
}

/// <summary>Manages a user LaunchAgent plist for launch-at-login on macOS.</summary>
public sealed class MacStartupService : IStartupService
{
    public const string Label = "org.saturn.ui";
    private readonly string _plistPath;
    private readonly string _executablePath;

    public MacStartupService(string? plistPath = null, string? executablePath = null)
    {
        _plistPath = plistPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Library", "LaunchAgents", $"{Label}.plist");
        _executablePath = executablePath ?? Environment.ProcessPath ?? "/Applications/Saturn.app/Contents/MacOS/SaturnMac";
    }

    public bool IsSupported => true;
    public string PlistPath => _plistPath;
    public bool IsEnabled() => File.Exists(_plistPath);

    public void SetEnabled(bool enabled)
    {
        if (!enabled)
        {
            if (File.Exists(_plistPath)) File.Delete(_plistPath);
            return;
        }
        var dir = Path.GetDirectoryName(_plistPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(_plistPath, BuildLaunchAgentPlist(_executablePath));
    }

    public static string BuildLaunchAgentPlist(string executablePath)
    {
        var escaped = SecurityElement.Escape(executablePath) ?? executablePath;
        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
                <key>Label</key>
                <string>{Label}</string>
                <key>ProgramArguments</key>
                <array>
                    <string>{escaped}</string>
                    <string>--autostart</string>
                </array>
                <key>RunAtLoad</key>
                <true/>
                <key>ProcessType</key>
                <string>Interactive</string>
            </dict>
            </plist>
            """;
    }
}

/// <summary>Reports <c>saturn://</c> / <c>saturn://</c> URL scheme registration (configured via <c>CFBundleURLTypes</c> in Info.plist).</summary>
public sealed class MacProtocolService : IUrlProtocolService
{
    public bool IsSupported => OperatingSystem.IsMacOS();
    public bool IsRegistered() => OperatingSystem.IsMacOS();
    public void Register() { }
    public void Unregister() { }
}

/// <summary>Resolves local client PIDs on macOS using <c>lsof</c> (best-effort).</summary>
public sealed class MacProcessResolver : IProcessResolver
{
    public string? GetProcessName(IPEndPoint client, int listenerPort)
    {
        if (!OperatingSystem.IsMacOS()) return null;
        var (code, output) = MacCommandRunner.Run("/usr/sbin/lsof",
            ["-nP", $"-iTCP:{client.Port}", "-sTCP:ESTABLISHED", "-F", "pc"]);
        if (code != 0) return null;
        return ParseLsofCommandLine(output, Environment.ProcessId);
    }

    public static string? ParseLsofCommandLine(string output, int? excludePid = null)
    {
        int? currentPid = null;
        foreach (var line in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Length < 2) continue;
            if (line[0] == 'p' && int.TryParse(line[1..].Trim(), out var pid))
            {
                currentPid = pid;
                continue;
            }
            if (line[0] == 'c')
            {
                if (excludePid.HasValue && currentPid == excludePid.Value) continue;
                var name = line[1..].Trim();
                if (name.Length > 0) return name;
            }
        }
        return null;
    }
}

/// <summary>Reads interface byte counters on macOS via <c>netstat -ibn</c>.</summary>
public sealed class MacTrafficMeter : ITrafficMeter
{
    public AdapterCounters Read(string adapterName)
    {
        if (!OperatingSystem.IsMacOS() || string.IsNullOrWhiteSpace(adapterName)) return default;
        var (code, output) = MacCommandRunner.Run("/usr/sbin/netstat", ["-ibn", "-I", adapterName]);
        if (code != 0) return default;
        return ParseNetstatCounters(output, adapterName);
    }

    public static AdapterCounters ParseNetstatCounters(string output, string adapterName)
    {
        foreach (var raw in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Skip(1))
        {
            var cols = raw.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (cols.Length < 10 || !cols[0].Equals(adapterName, StringComparison.OrdinalIgnoreCase)) continue;
            var (inIdx, outIdx) = cols.Length == 10 ? (5, 8) : (6, 9);
            if (long.TryParse(cols[inIdx], out var ibytes) && long.TryParse(cols[outIdx], out var obytes))
                return new AdapterCounters(ibytes, obytes);
        }
        return default;
    }
}
