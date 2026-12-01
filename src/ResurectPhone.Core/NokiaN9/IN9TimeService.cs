namespace ResurectPhone.Core.NokiaN9;

/// <summary>Date and time of the phone, compared with the PC, and the Wi-Fi time service.</summary>
public sealed record N9TimeState(
    DateTimeOffset PhoneTime,
    TimeSpan DifferenceWithPc,
    bool WifiSyncInstalled,
    bool WifiSyncRunning,
    string LastWifiSync)
{
    public bool IsOnTime => Math.Abs(DifferenceWithPc.TotalSeconds) < 60;
}

public interface IN9TimeService
{
    Task<N9TimeState> ReadTimeAsync(CancellationToken cancellationToken = default);

    /// <summary>Sets the phone clock from the PC, then keeps the automatic (mobile network) mode.</summary>
    Task<N9MaintenanceReport> SetClockFromPcAsync(char[]? administratorPassword = null, CancellationToken cancellationToken = default);

    /// <summary>Installs or removes the service that keeps the clock on time through Wi-Fi (SNTP).</summary>
    Task<N9MaintenanceReport> SetWifiTimeSyncAsync(bool enabled, char[]? administratorPassword = null, CancellationToken cancellationToken = default);
}
