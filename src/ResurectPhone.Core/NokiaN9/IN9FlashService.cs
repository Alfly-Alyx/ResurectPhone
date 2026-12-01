namespace ResurectPhone.Core.NokiaN9;

public enum N9FlashPlan
{
    /// <summary>Reinstall the complete Nokia system (ROM) and its kernel: back to factory, closed mode.</summary>
    FactoryRom,
    /// <summary>Reinstall the ROM, then write kernel-plus over the Nokia kernel (open mode).</summary>
    KernelPlus
}

/// <summary>Everything checked on the PC before a flash. Nothing is written while checking.</summary>
public sealed record N9FlashReadiness(IReadOnlyList<(string Check, bool Passed, string Detail)> Checks)
{
    public bool Ready => Checks.All(check => check.Passed);
}

public interface IN9FlashService
{
    /// <summary>Checks the files on the PC (flasher, ROM and kernel hashes) and the battery level given.</summary>
    Task<N9FlashReadiness> CheckAsync(N9FlashPlan plan, int? batteryPercent, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs the Nokia flasher. The phone must be switched off, then plugged in when asked. Every
    /// step runs to its end: stopping in the middle can make the phone unusable until reflashed.
    /// </summary>
    Task<N9MaintenanceReport> FlashAsync(N9FlashPlan plan, IProgress<N9OperationProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// After a reflash, developer mode cannot be installed from Nokia's closed servers. This builds a
    /// small package pointing the phone to working mirrors and copies it to the N9 in USB storage mode.
    /// Returns the path written, or null when no N9 storage is visible.
    /// </summary>
    Task<string?> StageMirrorSourcesPackageAsync(CancellationToken cancellationToken = default);
}

public interface IN9BatteryService
{
    Task<int?> ReadBatteryPercentAsync(CancellationToken cancellationToken = default);
}
