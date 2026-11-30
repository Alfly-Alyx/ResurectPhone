using ResurectPhone.Core.NokiaN9;
using ResurectPhone.Infrastructure.Windows.NokiaN9;

namespace ResurectPhone.Infrastructure.Windows.Tests;

/// <summary>Rule 2 of docs/OBJECTIFS.md: root only over USB, never a passwordless network login.</summary>
public sealed class N9UsbOnlyRootTests
{
    [Fact]
    public void AdministratorCommandsAreAllowedOverUsb() =>
        N9SshConnectionService.EnsureAdministratorTransport(N9SshConnectionService.DefaultUsbHost);

    [Theory]
    [InlineData("192.168.1.9")]
    [InlineData("10.0.0.20")]
    [InlineData("192.168.2.16")]
    public void AdministratorCommandsAreRefusedOverWifi(string wifiAddress) =>
        Assert.Throws<N9UsbRequiredException>(() => N9SshConnectionService.EnsureAdministratorTransport(wifiAddress));

    [Theory]
    [InlineData("OFF\n", N9PasswordlessAccess.Disabled)]
    [InlineData("USB\n", N9PasswordlessAccess.UsbOnly)]
    [InlineData("NETWORK\n", N9PasswordlessAccess.NetworkLegacy)]
    [InlineData("", N9PasswordlessAccess.Disabled)]
    public void PasswordlessStateIsReported(string output, N9PasswordlessAccess expected) =>
        Assert.Equal(expected, N9SshConnectionService.ParsePasswordlessAccess(output));

    [Fact]
    public void SetupScriptNeverOpensPasswordlessNetworkAccess()
    {
        var script = ReadSetupScript();

        Assert.Contains("usb-wifi)", script);
        Assert.Contains("n'est plus proposé", script);
        Assert.DoesNotContain("wifi_auth", script);
        Assert.DoesNotContain("touch \"$work/wifi-sdk-enabled\"", script);
        Assert.Contains("awk -v allow=no", script);
        Assert.Contains("grep -q '^passwordauthentication no$'", script);
        // Restoring an older "USB and Wi-Fi" backup must not reopen the network.
        Assert.DoesNotContain("was-wifi-enabled", script);
        Assert.Contains("print \"    PasswordAuthentication no\"", script);
    }

    [Fact]
    public void SetupScriptCanCloseThePasswordlessAccess()
    {
        var script = ReadSetupScript();

        Assert.Contains("disable) ;;", script);
        Assert.Contains("RESURECTPHONE_USB_DISABLED", script);
        Assert.Contains("$1 == \"developer\" && $2 == \"\" { $2=\"*\" }", script);
        // The watcher must be stopped before the password is sealed, or it would empty it again.
        Assert.True(script.IndexOf("initctl stop resurectphone-usb-access", script.IndexOf("disable) ;;", StringComparison.Ordinal), StringComparison.Ordinal)
            < script.IndexOf("seal_password /etc/passwd", StringComparison.Ordinal));
    }

    private static string ReadSetupScript()
    {
        using var stream = typeof(N9SshConnectionService).Assembly.GetManifestResourceStream("ResurectPhone.N9SdkSetup")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
