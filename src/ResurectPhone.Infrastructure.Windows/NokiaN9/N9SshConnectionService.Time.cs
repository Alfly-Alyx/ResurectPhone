using System.Globalization;
using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.Infrastructure.Windows.NokiaN9;

public sealed partial class N9SshConnectionService : IN9TimeService
{
    private const string TimePackage = "resurectphone-n9-time";
    private const string TimeDirectory = "/usr/lib/resurectphone-time";
    private const string TimePolicy = "/etc/dbus-1/system.d/resurectphone-time-wifi.conf";

    public Task<N9TimeState> ReadTimeAsync(CancellationToken cancellationToken = default) =>
        WithMaintenanceClientAsync(async (client, _) =>
        {
            var result = await RunMaintenanceScriptAsync(client,
                "date +%s\n" +
                "dpkg-query -W -f='${Status}\\n' " + TimePackage + " 2>/dev/null | grep -q 'install ok installed' && echo installed || echo absent\n" +
                "ps | grep -v grep | grep -q time-wifi.py && echo running || echo stopped\n" +
                "cat /var/lib/resurectphone/time-wifi.state 2>/dev/null || echo\nexit 0", null, cancellationToken);
            var lines = result.Output.Split('\n');
            var phone = long.TryParse(lines.ElementAtOrDefault(0)?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
                ? DateTimeOffset.FromUnixTimeSeconds(seconds)
                : DateTimeOffset.MinValue;
            return new N9TimeState(phone, phone - DateTimeOffset.UtcNow,
                lines.ElementAtOrDefault(1)?.Trim() == "installed",
                lines.ElementAtOrDefault(2)?.Trim() == "running",
                lines.ElementAtOrDefault(3)?.Trim() ?? string.Empty);
        }, cancellationToken);

    public async Task<N9MaintenanceReport> SetClockFromPcAsync(char[]? administratorPassword = null, CancellationToken cancellationToken = default)
    {
        try
        {
            await WithMaintenanceClientAsync((client, _) => WithAdministratorAsync(client, administratorPassword, async password =>
            {
                await SynchronizeClockAsync(client, password, cancellationToken);
                return true;
            }, cancellationToken), cancellationToken);
            return new N9MaintenanceReport("Date et heure mises à jour depuis le PC", "Le mode automatique (réseau mobile) est conservé.", Health: N9Health.Ok);
        }
        finally { if (administratorPassword is not null) Array.Clear(administratorPassword); }
    }

    public async Task<N9MaintenanceReport> SetWifiTimeSyncAsync(bool enabled, char[]? administratorPassword = null, CancellationToken cancellationToken = default)
    {
        try
        {
            return await WithMaintenanceClientAsync((client, _) => WithAdministratorAsync(client, administratorPassword, async password =>
            {
                if (!enabled)
                {
                    var removal = await RunMaintenanceScriptAsync(client,
                        "initctl stop resurectphone-time >/dev/null 2>&1 || true\ndpkg -r " + TimePackage + "\n" +
                        "dbus-send --system --type=method_call --print-reply --dest=org.freedesktop.DBus /org/freedesktop/DBus org.freedesktop.DBus.ReloadConfig >/dev/null\n" +
                        "! dpkg-query -W -f='${Status}' " + TimePackage + " 2>/dev/null | grep -q 'install ok installed'", password, cancellationToken);
                    RequireSuccess(removal, "Le service d’heure par Wi-Fi n’a pas pu être retiré.\n" + LimitOutput(removal.Output));
                    return new N9MaintenanceReport("Heure par Wi-Fi désactivée", "Le service a été retiré. L’heure reste mise à jour par le réseau mobile.");
                }

                var install = await RunMaintenanceScriptAsync(client, BuildTimePackageScript(ReadResource("sync-time.py"), ReadResource("time-wifi.py")), password, cancellationToken, TimeSpan.FromMinutes(3));
                RequireSuccess(install, "L’installation du service d’heure par Wi-Fi a échoué.\n" + LimitOutput(install.Output));
                return new N9MaintenanceReport("Heure par Wi-Fi activée",
                    "Toutes les 15 minutes, quand le Wi-Fi est connecté, le N9 demande l’heure à pool.ntp.org (ou time.google.com) et se corrige s’il dérive de plus de 2 secondes. Le réseau mobile continue aussi de régler l’heure.",
                    Health: N9Health.Ok);
            }, cancellationToken), cancellationToken);
        }
        finally { if (administratorPassword is not null) Array.Clear(administratorPassword); }
    }

    private static string ReadResource(string name)
    {
        using var resource = typeof(N9SshConnectionService).Assembly.GetManifestResourceStream("ResurectPhone.Infrastructure.Windows.NokiaN9.Resources." + name)
            ?? throw new InvalidOperationException("Composant absent : " + name);
        using var reader = new StreamReader(resource);
        return reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    /// <summary>
    /// Builds, as root (Aegis refuses files owned by another user), a small package with the
    /// SNTP loop, an upstart job and a D-Bus rule letting root set the clock through timed.
    /// </summary>
    internal static string BuildTimePackageScript(string syncTime, string timeWifi)
    {
        var work = "/var/tmp/resurectphone-time-" + Guid.NewGuid().ToString("N");
        return "set -eu\numask 022\nwork=" + work + "\ntrap 'rm -rf \"$work\"' 0\n" +
            "mkdir -p \"$work/data" + TimeDirectory + "\" \"$work/data/etc/init\" \"$work/data/etc/dbus-1/system.d\" \"$work/control\"\n" +
            "cat > \"$work/data" + TimeDirectory + "/sync_time.py\" <<'RESURECTPHONE_SYNC'\n" + syncTime + "\nRESURECTPHONE_SYNC\n" +
            "cat > \"$work/data" + TimeDirectory + "/time-wifi.py\" <<'RESURECTPHONE_TIMEWIFI'\n" + timeWifi + "\nRESURECTPHONE_TIMEWIFI\n" +
            "cat > \"$work/data/etc/init/resurectphone-time.conf\" <<'RESURECTPHONE_TIME_JOB'\n" +
            "description \"ResurectPhone : heure par Wi-Fi\"\nstart on started xsession\nstop on stopping xsession\nrespawn\nrespawn limit 5 60\n" +
            "exec /usr/bin/python " + TimeDirectory + "/time-wifi.py\nRESURECTPHONE_TIME_JOB\n" +
            "cat > \"$work/data" + TimePolicy + "\" <<'RESURECTPHONE_TIME_POLICY'\n" +
            "<!DOCTYPE busconfig PUBLIC \"-//freedesktop//DTD D-BUS Bus Configuration 1.0//EN\" \"http://www.freedesktop.org/standards/dbus/1.0/busconfig.dtd\">\n" +
            "<busconfig><policy user=\"root\"><allow send_destination=\"com.nokia.time\" send_interface=\"com.nokia.time\" send_member=\"wall_clock_settings\"/></policy></busconfig>\n" +
            "RESURECTPHONE_TIME_POLICY\n" +
            "cat > \"$work/control/control\" <<'RESURECTPHONE_TIME_CONTROL'\nPackage: " + TimePackage + "\nVersion: 0.1.0\nArchitecture: all\nMaintainer: ResurectPhone\nPriority: optional\nSection: utils\n" +
            "Description: Keeps the Nokia N9 clock on time through Wi-Fi (SNTP)\nRESURECTPHONE_TIME_CONTROL\n" +
            "chmod 755 \"$work/data" + TimeDirectory + "/time-wifi.py\"\n" +
            "cd \"$work/data\"\nfor file in ." + TimeDirectory + "/sync_time.py ." + TimeDirectory + "/time-wifi.py ./etc/init/resurectphone-time.conf ." + TimePolicy + "; do\n" +
            "  file=${file#./}\n  hash=$(sha1sum \"$file\" | cut -d ' ' -f 1)\n  printf 'S 15 com.nokia.maemo H 40 %s R %s %s\\n' \"$hash\" \"${#file}\" \"$file\"\n" +
            "done > \"$work/control/digsigsums\"\n" +
            "busybox tar czf \"$work/data.tar.gz\" .\ncd \"$work/control\"\nbusybox tar czf \"$work/control.tar.gz\" .\ncd \"$work\"\nprintf '2.0\\n' > debian-binary\n" +
            "(printf '!<arch>\\n'; for file in debian-binary control.tar.gz data.tar.gz; do size=$(wc -c < \"$file\" | tr -d ' '); " +
            "printf '%-16s%-12s%-6s%-6s%-8s%-10s`\\n' \"$file\" 0 0 0 100644 \"$size\"; cat \"$file\"; if [ $((size % 2)) = 1 ]; then printf '\\n'; fi; done) > package.deb\n" +
            "dpkg -i \"$work/package.deb\"\n" +
            "dbus-send --system --type=method_call --print-reply --dest=org.freedesktop.DBus /org/freedesktop/DBus org.freedesktop.DBus.ReloadConfig >/dev/null\n" +
            "initctl reload-configuration\ninitctl restart resurectphone-time >/dev/null 2>&1 || initctl start resurectphone-time >/dev/null 2>&1\n" +
            "initctl status resurectphone-time | grep -q 'start/running'\necho 'Service heure par Wi-Fi installé et démarré.'\n";
    }
}
