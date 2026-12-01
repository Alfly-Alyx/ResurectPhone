namespace ResurectPhone.Core.NokiaN9;

/// <summary>Calls, SMS and mobile data as the phone reports them. No identifier (IMSI, ICCID, number) is read.</summary>
public sealed record N9CellularState(
    string SimStatus,
    string Registration,
    string OperatorName,
    int SignalPercent,
    string Technology)
{
    public bool HasSim => SimStatus is not ("NoSIM" or "" or "Unknown");
    public bool SimReady => SimStatus == "Ok";
    public bool IsRegistered => Registration is "Home" or "Roaming";
}

public interface IN9CellularService
{
    Task<N9CellularState> ReadCellularAsync(CancellationToken cancellationToken = default);
}
