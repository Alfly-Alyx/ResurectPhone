using ResurectPhone.Infrastructure.Windows.NokiaN9;
using Xunit;

namespace ResurectPhone.Infrastructure.Windows.Tests;

public sealed class N9HealthTests
{
    [Fact]
    public void GpsIsInPlaceOnlyWithTheGoogleServer()
    {
        Assert.True(N9SshConnectionService.GpsInPlace("Assistance GPS :\nPrimarySuplServer=supl.google.com\nSecondarySuplServer=supl.google.com\n"));
        Assert.False(N9SshConnectionService.GpsInPlace("PrimarySuplServer=supl.nokia.com\nSecondarySuplServer=supl.nokia.com\n"));
        Assert.False(N9SshConnectionService.GpsInPlace("PrimarySuplServer=supl.google.com\nSecondarySuplServer=supl.nokia.com\n"));
        Assert.False(N9SshConnectionService.GpsInPlace(string.Empty));
    }

    [Fact]
    public void AccountPromptsAreDisabledOnlyWhenBothSettingsAreSet()
    {
        Assert.True(N9SshConnectionService.AccountPromptsDisabled("/home/user/.config/Nokia/Maps.conf\nisSsoEnabled=False\n/home/user/.config/Nokia/Drive.ini\nssoDone=True\n"));
        Assert.True(N9SshConnectionService.AccountPromptsDisabled("isSsoEnabled = false\nssoDone = true\n"));
        Assert.False(N9SshConnectionService.AccountPromptsDisabled("isSsoEnabled=True\nssoDone=True\n"));
        Assert.False(N9SshConnectionService.AccountPromptsDisabled("/home/user/.config/Nokia/Maps.conf\nabsent\n/home/user/.config/Nokia/Drive.ini\nabsent\n"));
    }
}

public sealed class N9HideApplicationsScriptTests
{
    [Fact]
    public void TheScriptKeepsPackagesAndBacksUpMenuEntries()
    {
        var script = N9SshConnectionService.BuildHideApplicationsScript("/var/lib/resurectphone/maintenance/" + new string('a', 32), ["twitter-qml"]);

        Assert.Contains("restore.sh", script, StringComparison.Ordinal);
        Assert.Contains("hidden.list", script, StringComparison.Ordinal);
        Assert.Contains("/usr/share/applications/", script, StringComparison.Ordinal);
        Assert.DoesNotContain("dpkg --remove", script, StringComparison.Ordinal);
        Assert.DoesNotContain("apt-get", script, StringComparison.Ordinal);
        Assert.Contains("'twitter-qml'", script, StringComparison.Ordinal);
    }
}
