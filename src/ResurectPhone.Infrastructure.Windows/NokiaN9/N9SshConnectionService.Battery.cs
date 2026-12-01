using System.Globalization;
using System.Text.RegularExpressions;
using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.Infrastructure.Windows.NokiaN9;

public sealed partial class N9SshConnectionService : IN9BatteryService
{
    public Task<int?> ReadBatteryPercentAsync(CancellationToken cancellationToken = default) =>
        WithMaintenanceClientAsync(async (client, _) =>
        {
            var result = await RunMaintenanceScriptAsync(client, "hal-device 2>/dev/null | grep 'battery.charge_level.percentage'\nexit 0", null, cancellationToken);
            return ParseBattery(result.Output);
        }, cancellationToken);

    /// <summary>hal lists several devices; the battery is the one with a non-zero level.</summary>
    internal static int? ParseBattery(string output)
    {
        var values = Regex.Matches(output, @"battery\.charge_level\.percentage = (\d+)", RegexOptions.CultureInvariant)
            .Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))
            .ToArray();
        return values.Length == 0 ? null : values.Max();
    }
}
