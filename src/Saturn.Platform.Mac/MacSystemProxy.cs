using System.Text.Json;
using Saturn.Core.Platform;

namespace Saturn.Platform.Mac;

/// <summary>Shell command execution seam for macOS adapters (testable without spawning processes).</summary>
public interface IMacCommandExecutor
{
    (int ExitCode, string StdOut) Run(string fileName, IReadOnlyList<string> args);
}

internal static class MacCommandRunner
{
    public static (int ExitCode, string StdOut) Run(string fileName, IReadOnlyList<string> args) =>
        RunCore(fileName, args, stdin: null);

    public static (int ExitCode, string StdOut) RunWithInput(string fileName, IReadOnlyList<string> args, string stdin) =>
        RunCore(fileName, args, stdin);

    private static (int ExitCode, string StdOut) RunCore(string fileName, IReadOnlyList<string> args, string? stdin)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo(fileName)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = stdin != null,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (var arg in args) psi.ArgumentList.Add(arg);
            using var proc = System.Diagnostics.Process.Start(psi);
            if (proc == null) return (-1, "");

            var stdoutTask = proc.StandardOutput.ReadToEndAsync();
            var stderrTask = proc.StandardError.ReadToEndAsync();

            if (stdin != null)
            {
                proc.StandardInput.Write(stdin);
                proc.StandardInput.Flush();
                proc.StandardInput.Close();
            }

            if (!proc.WaitForExit(5000))
            {
                try { proc.Kill(entireProcessTree: true); } catch { /* ignore */ }
                return (-1, "");
            }

            Task.WaitAll([stdoutTask, stderrTask], TimeSpan.FromSeconds(2));
            var output = stdoutTask.IsCompletedSuccessfully ? stdoutTask.Result : "";
            return (proc.ExitCode, output);
        }
        catch
        {
            return (-1, "");
        }
    }
}

internal sealed class DefaultMacCommandExecutor : IMacCommandExecutor
{
    public (int ExitCode, string StdOut) Run(string fileName, IReadOnlyList<string> args) =>
        MacCommandRunner.Run(fileName, args);
}

public sealed record MacProxyServiceState(string Service, bool WebEnabled, string WebHost, int WebPort,
    bool SecureWebEnabled, string SecureWebHost, int SecureWebPort,
    bool SocksEnabled, string SocksHost, int SocksPort,
    IReadOnlyList<string>? BypassDomains = null);

/// <summary>Manages macOS HTTP/HTTPS/SOCKS system proxy via <c>networksetup</c>.</summary>
public sealed class MacSystemProxy : ISystemProxy
{
    private readonly IMacCommandExecutor _exec;
    private readonly bool _forceSupported;

    public MacSystemProxy(IMacCommandExecutor? executor = null, bool? forceSupported = null)
    {
        _exec = executor ?? new DefaultMacCommandExecutor();
        _forceSupported = forceSupported ?? OperatingSystem.IsMacOS();
    }

    public bool IsSupported => _forceSupported;

    public SystemProxySnapshot Capture()
    {
        if (!IsSupported) return new SystemProxySnapshot();
        var states = ListNetworkServices().Select(ReadServiceState).ToList();
        return new SystemProxySnapshot
        {
            Existed = states.Count > 0,
            NativeState = JsonSerializer.Serialize(states),
        };
    }

    public void Enable(string hostPort, string? bypass = null)
    {
        if (!IsSupported) return;
        var (host, port) = ParseHostPort(hostPort);
        var bypassDomains = ParseBypassList(bypass);
        foreach (var service in ListNetworkServices())
        {
            _exec.Run("/usr/sbin/networksetup", ["-setwebproxy", service, host, port.ToString()]);
            _exec.Run("/usr/sbin/networksetup", ["-setsecurewebproxy", service, host, port.ToString()]);
            _exec.Run("/usr/sbin/networksetup", ["-setsocksfirewallproxy", service, host, port.ToString()]);
            _exec.Run("/usr/sbin/networksetup", ["-setwebproxystate", service, "on"]);
            _exec.Run("/usr/sbin/networksetup", ["-setsecurewebproxystate", service, "on"]);
            _exec.Run("/usr/sbin/networksetup", ["-setsocksfirewallproxystate", service, "on"]);
            if (bypassDomains.Count > 0)
            {
                var args = new List<string> { "-setproxybypassdomains", service };
                args.AddRange(bypassDomains);
                _exec.Run("/usr/sbin/networksetup", args);
            }
        }
    }

    public void Disable()
    {
        if (!IsSupported) return;
        foreach (var service in ListNetworkServices())
        {
            _exec.Run("/usr/sbin/networksetup", ["-setwebproxystate", service, "off"]);
            _exec.Run("/usr/sbin/networksetup", ["-setsecurewebproxystate", service, "off"]);
            _exec.Run("/usr/sbin/networksetup", ["-setsocksfirewallproxystate", service, "off"]);
        }
    }

    public void Restore(SystemProxySnapshot snapshot)
    {
        if (!IsSupported) return;
        if (string.IsNullOrWhiteSpace(snapshot.NativeState))
        {
            Disable();
            return;
        }
        try
        {
            var states = JsonSerializer.Deserialize<List<MacProxyServiceState>>(snapshot.NativeState);
            if (states == null || states.Count == 0)
            {
                Disable();
                return;
            }
            foreach (var s in states)
            {
                if (!string.IsNullOrWhiteSpace(s.WebHost) && s.WebPort > 0)
                    _exec.Run("/usr/sbin/networksetup", ["-setwebproxy", s.Service, s.WebHost, s.WebPort.ToString()]);
                _exec.Run("/usr/sbin/networksetup", ["-setwebproxystate", s.Service, s.WebEnabled ? "on" : "off"]);

                if (!string.IsNullOrWhiteSpace(s.SecureWebHost) && s.SecureWebPort > 0)
                    _exec.Run("/usr/sbin/networksetup", ["-setsecurewebproxy", s.Service, s.SecureWebHost, s.SecureWebPort.ToString()]);
                _exec.Run("/usr/sbin/networksetup", ["-setsecurewebproxystate", s.Service, s.SecureWebEnabled ? "on" : "off"]);

                if (!string.IsNullOrWhiteSpace(s.SocksHost) && s.SocksPort > 0)
                    _exec.Run("/usr/sbin/networksetup", ["-setsocksfirewallproxy", s.Service, s.SocksHost, s.SocksPort.ToString()]);
                _exec.Run("/usr/sbin/networksetup", ["-setsocksfirewallproxystate", s.Service, s.SocksEnabled ? "on" : "off"]);

                if (s.BypassDomains != null)
                {
                    var bypassArgs = new List<string> { "-setproxybypassdomains", s.Service };
                    if (s.BypassDomains.Count == 0)
                        bypassArgs.Add("Empty");
                    else
                        bypassArgs.AddRange(s.BypassDomains);
                    _exec.Run("/usr/sbin/networksetup", bypassArgs);
                }
            }
        }
        catch
        {
            Disable();
        }
    }

    public bool IsOurProxyActive(string hostPort)
    {
        if (!IsSupported) return false;
        var (host, port) = ParseHostPort(hostPort);
        return ListNetworkServices()
            .Select(ReadServiceState)
            .Any(s => (s.WebEnabled && s.WebHost == host && s.WebPort == port) ||
                      (s.SocksEnabled && s.SocksHost == host && s.SocksPort == port));
    }

    public IReadOnlyList<string> ListNetworkServices()
    {
        var (code, output) = _exec.Run("/usr/sbin/networksetup", ["-listallnetworkservices"]);
        if (code != 0) return [];
        return ParseNetworkServices(output);
    }

    public static IReadOnlyList<string> ParseNetworkServices(string output) =>
        output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith("An asterisk", StringComparison.OrdinalIgnoreCase) && !l.StartsWith('*'))
            .ToList();

    public MacProxyServiceState ReadServiceState(string service)
    {
        var (_, web) = _exec.Run("/usr/sbin/networksetup", ["-getwebproxy", service]);
        var (_, sweb) = _exec.Run("/usr/sbin/networksetup", ["-getsecurewebproxy", service]);
        var (_, socks) = _exec.Run("/usr/sbin/networksetup", ["-getsocksfirewallproxy", service]);
        var (bypassCode, bypassOut) = _exec.Run("/usr/sbin/networksetup", ["-getproxybypassdomains", service]);
        var (wEn, wHost, wPort) = ParseProxyOutput(web);
        var (swEn, swHost, swPort) = ParseProxyOutput(sweb);
        var (sEn, sHost, sPort) = ParseProxyOutput(socks);
        var bypassDomains = bypassCode == 0 ? ParseBypassDomainsOutput(bypassOut) : null;
        return new MacProxyServiceState(service, wEn, wHost, wPort, swEn, swHost, swPort, sEn, sHost, sPort, bypassDomains);
    }

    public static IReadOnlyList<string> ParseBypassDomainsOutput(string output) =>
        output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith("There aren't any bypass domains", StringComparison.OrdinalIgnoreCase))
            .ToList();

    public static (bool Enabled, string Host, int Port) ParseProxyOutput(string output)
    {
        var enabled = false;
        var host = "";
        var port = 0;
        foreach (var raw in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = raw.IndexOf(':');
            if (idx <= 0) continue;
            var key = raw[..idx].Trim();
            var value = raw[(idx + 1)..].Trim();
            if (key.Equals("Enabled", StringComparison.OrdinalIgnoreCase))
                enabled = value.Equals("Yes", StringComparison.OrdinalIgnoreCase);
            else if (key.Equals("Server", StringComparison.OrdinalIgnoreCase))
                host = value;
            else if (key.Equals("Port", StringComparison.OrdinalIgnoreCase))
                int.TryParse(value, out port);
        }
        return (enabled, host, port);
    }

    public static (string Host, int Port) ParseHostPort(string hostPort)
    {
        var trimmed = hostPort.Trim();
        var idx = trimmed.LastIndexOf(':');
        if (idx > 0 && int.TryParse(trimmed[(idx + 1)..], out var port))
            return (trimmed[..idx], port);
        return (trimmed, 10808);
    }

    public static IReadOnlyList<string> ParseBypassList(string? bypass)
    {
        if (string.IsNullOrWhiteSpace(bypass))
            return ["localhost", "127.0.0.1", "::1", "*.local", "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16"];
        return bypass.Split([';', ',', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0 && !s.Equals("<local>", StringComparison.OrdinalIgnoreCase))
            .ToList();
    }
}
