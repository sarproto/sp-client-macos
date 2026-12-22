using System.Net;
using TrustTunnel.Core.Models;
using TrustTunnel.Platform.Mac;
using Xunit;

namespace TrustTunnel.Mac.Tests;

public class MacPlatformTests
{
    private sealed class InMemoryKeychain : IMacKeychainStore
    {
        private readonly Dictionary<string, string> _items = new();
        public void SetPassword(string service, string account, string secret) =>
            _items[$"{service}:{account}"] = secret;
        public string? GetPassword(string service, string account) =>
            _items.TryGetValue($"{service}:{account}", out var val) ? val : null;
    }

    private sealed class FakeMacExec : IMacCommandExecutor
    {
        public List<string> Commands { get; } = [];
        public Func<string, IReadOnlyList<string>, (int, string)> Handler { get; set; } = (_, _) => (0, "");

        public (int ExitCode, string StdOut) Run(string fileName, IReadOnlyList<string> args)
        {
            Commands.Add($"{fileName} {string.Join(' ', args)}");
            return Handler(fileName, args);
        }
    }

    [Fact]
    public void MacSecretProtector_RoundTripsAesGcmAndReadsLegacyPlain1()
    {
        var protector = new MacSecretProtector(new InMemoryKeychain());
        var encrypted = protector.Protect("super-secret-vpn-pass");
        Assert.StartsWith(MacSecretProtector.Prefix, encrypted);
        Assert.DoesNotContain("super-secret", encrypted);
        Assert.Equal("super-secret-vpn-pass", protector.Unprotect(encrypted));

        var legacy = "plain1:" + Convert.ToBase64String("old-pass"u8.ToArray());
        Assert.Equal("old-pass", protector.Unprotect(legacy));
    }

    [Fact]
    public void MacSystemProxy_ParsesServices_Enables_And_Restores()
    {
        var exec = new FakeMacExec
        {
            Handler = (_, args) =>
            {
                if (args[0] == "-listallnetworkservices")
                    return (0, "An asterisk (*) denotes that a network service is disabled.\nWi-Fi\n*Bluetooth PAN\nEthernet\n");
                if (args[0] == "-getwebproxy")
                    return (0, "Enabled: Yes\nServer: 10.0.0.2\nPort: 8080\n");
                if (args[0] == "-getsecurewebproxy" || args[0] == "-getsocksfirewallproxy")
                    return (0, "Enabled: No\nServer: \nPort: 0\n");
                return (0, "");
            }
        };

        var proxy = new MacSystemProxy(exec, forceSupported: true);
        var services = proxy.ListNetworkServices();
        Assert.Equal(["Wi-Fi", "Ethernet"], services);

        var snap = proxy.Capture();
        Assert.True(snap.Existed);
        Assert.NotNull(snap.NativeState);

        proxy.Enable("127.0.0.1:10808");
        Assert.Contains(exec.Commands, c => c.Contains("-setwebproxy Wi-Fi 127.0.0.1 10808"));
        Assert.Contains(exec.Commands, c => c.Contains("-setsocksfirewallproxystate Ethernet on"));

        proxy.Restore(snap);
        Assert.Contains(exec.Commands, c => c.Contains("-setwebproxy Wi-Fi 10.0.0.2 8080"));
        Assert.Contains(exec.Commands, c => c.Contains("-setwebproxystate Wi-Fi on"));
        Assert.Contains(exec.Commands, c => c.Contains("-setsocksfirewallproxystate Wi-Fi off"));
    }

    [Fact]
    public void MacStartupService_CreatesAndRemovesLaunchAgentPlist()
    {
        var tempPlist = Path.Combine(Path.GetTempPath(), $"ttui-mac-{Guid.NewGuid():N}.plist");
        try
        {
            var startup = new MacStartupService(tempPlist, "/Applications/TrustTunnel.app/Contents/MacOS/TrustTunnel");
            Assert.False(startup.IsEnabled());

            startup.SetEnabled(true);
            Assert.True(startup.IsEnabled());
            var xml = File.ReadAllText(tempPlist);
            Assert.Contains("org.trusttunnel.ui", xml);
            Assert.Contains("--autostart", xml);

            startup.SetEnabled(false);
            Assert.False(startup.IsEnabled());
        }
        finally
        {
            if (File.Exists(tempPlist)) File.Delete(tempPlist);
        }
    }

    [Fact]
    public void MacHelpers_ParseLsofAndNetstat()
    {
        Assert.Equal("Google Chrome", MacProcessResolver.ParseLsofCommandLine("p1234\ncGoogle Chrome\nf10\n"));

        const string netstat = """
            Name  Mtu   Network       Address            Ipkts Ierrs     Ibytes    Opkts Oerrs     Obytes  Coll
            utun3 1500  <Link#18>     utun3                 12     0       4096       10     0       2048     0
            """;
        var counters = MacTrafficMeter.ParseNetstatCounters(netstat, "utun3");
        Assert.Equal(4096, counters.Received);
        Assert.Equal(2048, counters.Sent);
    }

    [Fact]
    public void MacEnginePlatform_UsesExpectedMacBinaryName()
    {
        var platform = new MacEnginePlatform();
        Assert.Equal("trusttunnel_client", platform.ExecutableName);
        Assert.StartsWith("macos-", platform.DownloadAssetMarker);
        Assert.Empty(platform.RuntimeFiles);
    }
}
