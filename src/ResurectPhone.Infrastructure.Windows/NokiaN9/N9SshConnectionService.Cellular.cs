using System.Globalization;
using System.Text.RegularExpressions;
using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.Infrastructure.Windows.NokiaN9;

public sealed partial class N9SshConnectionService : IN9CellularService
{
    // Read-only calls to the Nokia cellular daemon (CSD). Only status values are requested.
    private const string CellularScript = """
        q() { dbus-send --system --print-reply "$@" 2>/dev/null; }
        echo "@sim"; q --dest=com.nokia.csd.SIM /com/nokia/csd/sim com.nokia.csd.SIM.GetSIMStatus
        echo "@registration"; q --dest=com.nokia.csd.CSNet /com/nokia/csd/csnet org.freedesktop.DBus.Properties.Get string:com.nokia.csd.CSNet.NetworkRegistration string:RegistrationStatus
        echo "@operator"; q --dest=com.nokia.csd.CSNet /com/nokia/csd/csnet org.freedesktop.DBus.Properties.Get string:com.nokia.csd.CSNet.NetworkOperator string:OperatorName
        echo "@signal"; q --dest=com.nokia.csd.CSNet /com/nokia/csd/csnet org.freedesktop.DBus.Properties.Get string:com.nokia.csd.CSNet.SignalStrength string:SignalPercent
        echo "@technology"; q --dest=com.nokia.csd.CSNet /com/nokia/csd/csnet org.freedesktop.DBus.Properties.Get string:com.nokia.csd.CSNet.RadioAccess string:Technology
        exit 0
        """;

    public Task<N9CellularState> ReadCellularAsync(CancellationToken cancellationToken = default) =>
        WithMaintenanceClientAsync(async (client, _) =>
        {
            var result = await RunMaintenanceScriptAsync(client, CellularScript, null, cancellationToken);
            return ParseCellular(result.Output);
        }, cancellationToken);

    internal static N9CellularState ParseCellular(string output)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        string? section = null;
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('@'))
            {
                section = line[1..];
                continue;
            }
            if (section is null || values.ContainsKey(section))
                continue;
            var match = Regex.Match(line, "(?:string \"(?<text>[^\"]*)\"|int32 (?<number>-?\\d+))", RegexOptions.CultureInvariant);
            if (match.Success)
                values[section] = match.Groups["text"].Success ? match.Groups["text"].Value : match.Groups["number"].Value;
        }
        string Get(string key) => values.TryGetValue(key, out var value) ? value : "Unknown";
        return new N9CellularState(
            Get("sim"),
            Get("registration"),
            values.TryGetValue("operator", out var name) ? name : string.Empty,
            int.TryParse(Get("signal"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var signal) ? signal : 0,
            Get("technology"));
    }
}
