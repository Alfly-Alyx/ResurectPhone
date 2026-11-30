namespace ResurectPhone.Core.NokiaN9;

public sealed record N9WifiProfile(string Id, string Name, string Security, bool? Automatic, bool Forced, bool Connected)
{
    public string DisplayName => Name + (Connected ? " — connecté" : "") +
        (Forced ? " — reconnexion forcée" : Automatic == true ? " — automatique" : " — manuel");
}
public sealed record N9VisibleWifi(string Name, int Signal);
public enum N9PasswordlessAccess
{
    Disabled,
    UsbOnly,
    /// <summary>Former "USB and Wi-Fi" mode, no longer offered; it must be closed.</summary>
    NetworkLegacy
}
public sealed record N9NetworkSnapshot(IReadOnlyList<N9WifiProfile> Profiles, IReadOnlyList<N9VisibleWifi> Available,
    string Address, bool RadioEnabled, bool PowerSaving, int? SearchInterval, string ReconnectState, N9PasswordlessAccess PasswordlessAccess);

public interface IN9NetworkService
{
    bool IsUsbTransport { get; }
    Task<N9NetworkSnapshot> ReadNetworksAsync(bool scan = false, CancellationToken cancellationToken = default);
    Task<N9MaintenanceReport> SetWifiAutomaticAsync(string profileId, bool enabled, bool force,
        char[]? administratorPassword = null, CancellationToken cancellationToken = default);
    Task<N9MaintenanceReport> ConnectWifiAsync(string profileId, CancellationToken cancellationToken = default);
    Task<N9MaintenanceReport> DisconnectWifiAsync(string profileId, char[]? administratorPassword = null,
        CancellationToken cancellationToken = default);
    /// <summary>Enables (USB subnet only) or disables passwordless developer login. Requires USB.</summary>
    Task<N9MaintenanceReport> SetUsbPasswordlessAsync(bool enabled, char[]? administratorPassword = null,
        CancellationToken cancellationToken = default);
}
