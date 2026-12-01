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

public sealed class N9CellularParsingTests
{
    [Fact]
    public void AMissingSimIsReported()
    {
        var state = N9SshConnectionService.ParseCellular(
            "@sim\nmethod return sender=:1.2\n   string \"NoSIM\"\n@registration\n   variant       string \"Offline\"\n@operator\n   variant       string \"\"\n@signal\n   variant       int32 0\n@technology\n   variant       string \"Unknown\"\n");

        Assert.False(state.HasSim);
        Assert.Equal("Offline", state.Registration);
        Assert.Equal(string.Empty, state.OperatorName);
    }

    [Fact]
    public void ARegisteredSimIsReported()
    {
        var state = N9SshConnectionService.ParseCellular(
            "@sim\n string \"Ok\"\n@registration\n variant string \"Home\"\n@operator\n variant string \"Orange F\"\n@signal\n variant int32 74\n@technology\n variant string \"UMTS\"\n");

        Assert.True(state.SimReady);
        Assert.True(state.IsRegistered);
        Assert.Equal("Orange F", state.OperatorName);
        Assert.Equal(74, state.SignalPercent);
    }
}

public sealed class N9TimePackageTests
{
    [Fact]
    public void TheTimeServiceIsBuiltAsAPackageWithItsJobAndRule()
    {
        var script = N9SshConnectionService.BuildTimePackageScript("print(1)", "print(2)");

        Assert.Contains("/usr/lib/resurectphone-time/sync_time.py", script, StringComparison.Ordinal);
        Assert.Contains("/etc/init/resurectphone-time.conf", script, StringComparison.Ordinal);
        Assert.Contains("send_member=\"wall_clock_settings\"", script, StringComparison.Ordinal);
        Assert.Contains("/var/tmp/resurectphone-time-", script, StringComparison.Ordinal);
        Assert.DoesNotContain("/home/developer", script, StringComparison.Ordinal);
    }
}
