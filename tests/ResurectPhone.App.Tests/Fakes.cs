using ResurectPhone.App.Presentation;
using ResurectPhone.Core.Devices;
using ResurectPhone.Core.Discovery;
using ResurectPhone.Core.NokiaN9;
using ResurectPhone.Infrastructure.Windows.NokiaN9;

namespace ResurectPhone.App.Tests;

internal sealed class FakeDiscovery : IPhoneDiscoveryService
{
    public bool N9Plugged { get; set; } = true;

    public Task<IReadOnlyList<DetectedPhone>> DiscoverAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DetectedPhone>>(N9Plugged
            ? [new("usb-n9", "Nokia N9", PhonePlatform.MeeGoHarmattan, null, null, null, null, PhoneCapability.ReadIdentity)]
            : []);
}

/// <summary>
/// A N9 that records every write. Reads (connect with the saved key, details, diagnoses, lists)
/// are not writes; everything that would change the phone is added to <see cref="Writes"/>.
/// </summary>
internal sealed class FakeN9Connection : IN9ConnectionService, IN9MaintenanceService, IN9NetworkService, IN9AppCatalogService
{
    public Task<IReadOnlyList<N9PackageState>> ReadPackageStatesAsync(IEnumerable<string> packages, CancellationToken cancellationToken = default)
    {
        Reads.Add("PackageStates");
        return Task.FromResult<IReadOnlyList<N9PackageState>>(packages.Select(package => package switch
        {
            "facebookqml" => new N9PackageState(package, "1.3.2+0m8", true),
            "twitter-qml" => new N9PackageState(package, "1.3.50+0m8", true),
            _ => new N9PackageState(package, null, false)
        }).ToArray());
    }

    public Task<N9MaintenanceReport> InstallCatalogAppAsync(string appId, IProgress<N9OperationProgress>? progress = null,
        char[]? administratorPassword = null, CancellationToken cancellationToken = default) => Write("Catalog:" + appId, administratorPassword, "Installé");

    public Task<N9MaintenanceReport> HideApplicationsAsync(IReadOnlyList<string> packages, char[]? administratorPassword = null,
        CancellationToken cancellationToken = default) => Write("Hide:" + string.Join(",", packages), administratorPassword, "Retirées du menu");

    private static readonly N9ConnectionStatus Reachable = new(true, true, true, "ok");

    public bool HasPairing { get; set; }
    public bool KeyAccepted { get; set; } = true;
    public bool RequireCustomAdministratorPassword { get; set; }
    public string? FailOnAction { get; set; }
    public string? SavedAddress => HasPairing ? N9SshConnectionService.DefaultUsbHost : null;
    public List<string> Writes { get; } = [];
    public List<string> Reads { get; } = [];
    public List<bool> ConnectAllowPairing { get; } = [];
    public List<char[]?> PasswordsReceived { get; } = [];
    public int DetailReads { get; private set; }
    public bool IsUsbTransport => true;

    public Task<N9ConnectionStatus> ConnectAtAddressAsync(string address, string? temporaryPassword = null,
        Func<N9HostKeyIdentity, bool>? approveHostKey = null, bool allowPairing = false,
        CancellationToken cancellationToken = default)
    {
        ConnectAllowPairing.Add(allowPairing);
        if (HasPairing && KeyAccepted)
            return Task.FromResult(Reachable);
        if (!allowPairing)
            throw new N9AuthenticationRequiredException("clé refusée");
        Writes.Add("PairAtAddress");
        return Task.FromResult(Reachable);
    }

    public Task<N9ConnectionStatus> PairAsync(string temporaryPassword, Func<N9HostKeyIdentity, bool> approveHostKey,
        CancellationToken cancellationToken = default)
    {
        Writes.Add("Pair");
        return Task.FromResult(Reachable);
    }

    public Task<N9ConnectionStatus> PairWithoutPasswordAsync(Func<N9HostKeyIdentity, bool> approveHostKey,
        CancellationToken cancellationToken = default)
    {
        if (!approveHostKey(new N9HostKeyIdentity("ssh-rsa", "abc", 2048)))
            throw new N9ConnectionException("empreinte refusée");
        Writes.Add("PairWithoutPassword");
        HasPairing = true;
        return Task.FromResult(Reachable);
    }

    public Task<N9ConnectionStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Reachable);

    public Task<N9DeviceDetails> ReadDeviceDetailsAsync(CancellationToken cancellationToken = default)
    {
        DetailReads++;
        return Task.FromResult(new N9DeviceDetails
        {
            ProductName = "N9", ProductCode = "RM-696", SalesCode = "059K114", SystemName = "MeeGo Harmattan",
            SystemVersion = "PR1.3", SystemBuild = "DFL61_HARMATTAN_40.2012.21-3_PR_005", KernelVersion = "2.6.32.54-dfl61-20121301"
        });
    }

    public Task<N9UsbAccessResult> PrepareUsbAccessAsync(byte[] setupScript, char[]? administratorPassword = null,
        CancellationToken cancellationToken = default)
    {
        Writes.Add("PrepareUsbAccess");
        return Task.FromResult(new N9UsbAccessResult(false, "/var/lib/resurectphone/backups/usb-1-1"));
    }

    public void ForgetPairing() => HasPairing = false;

    private Task<N9MaintenanceReport> Write(string name, char[]? password, string summary = "Opération terminée")
    {
        PasswordsReceived.Add(password);
        if (RequireCustomAdministratorPassword && password is null)
            throw new N9AdministratorRequiredException();
        if (FailOnAction == name)
            throw new N9MaintenanceFailureException("Échec simulé de " + name, "/var/lib/resurectphone/maintenance/" + new string('a', 32));
        Writes.Add(name);
        return Task.FromResult(new N9MaintenanceReport(summary, "Détail de " + name, BackupPath: "/var/lib/resurectphone/maintenance/" + new string('b', 32)));
    }

    public Task<IReadOnlyList<N9SettingsBackup>> ReadSettingsBackupsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<N9SettingsBackup>>(
        [
            new("n9.gps", "/var/lib/resurectphone/maintenance/" + new string('c', 32), "GPS et Cartes", new DateTimeOffset(2026, 9, 26, 14, 30, 0, TimeSpan.Zero)),
            new("n9.repositories", "/var/lib/resurectphone/maintenance/" + new string('d', 32), "Sources de téléchargement", new DateTimeOffset(2026, 9, 26, 14, 10, 0, TimeSpan.Zero))
        ]);

    public Task<N9MaintenanceReport> LaunchApplicationAsync(string applicationId, CancellationToken cancellationToken = default)
    {
        Reads.Add("Launch:" + applicationId);
        return Task.FromResult(new N9MaintenanceReport("Application ouverte", applicationId));
    }

    public Task<N9MaintenanceReport> ExecuteActionAsync(string actionId, IProgress<N9OperationProgress>? progress = null,
        char[]? administratorPassword = null, CancellationToken cancellationToken = default) =>
        Write(actionId, administratorPassword);

    public Task<IReadOnlyList<N9Application>> ReadApplicationsAsync(CancellationToken cancellationToken = default)
    {
        Reads.Add("Applications");
        return Task.FromResult<IReadOnlyList<N9Application>>([]);
    }

    public Task<N9MaintenanceReport> DiagnoseAsync(string featureId, CancellationToken cancellationToken = default)
    {
        Reads.Add("Diagnose:" + featureId);
        return Task.FromResult(featureId switch
        {
            "n9.internet" => new N9MaintenanceReport("Correctif TLS non enregistré", "Aucune installation TLS ResurectPhone enregistrée.", Health: N9Health.NeedsRepair),
            "n9.dependencies" => new N9MaintenanceReport("Dépendances en bon état", "apt-get check : OK", Health: N9Health.Ok),
            "n9.gps" => new N9MaintenanceReport("Assistance GPS en service", "PrimarySuplServer=supl.google.com", Health: N9Health.Ok),
            _ => new N9MaintenanceReport("Diagnostic " + featureId, "Détail", CanApply: true)
        });
    }

    public Task<N9MaintenanceReport> ApplyAsync(string featureId, char[]? administratorPassword = null,
        CancellationToken cancellationToken = default) => Write("Apply:" + featureId, administratorPassword);

    public Task<N9LocalPackage> InspectLocalPackageAsync(string path, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<N9MaintenanceReport> InstallLocalPackageAsync(N9LocalPackage package, char[]? administratorPassword = null,
        CancellationToken cancellationToken = default) => Write("Install:" + package.Metadata.Package, administratorPassword);

    public Task<N9MaintenanceReport> ExportApplicationAsync(string packageId, string destination, char[]? administratorPassword = null,
        CancellationToken cancellationToken = default) => Write("Export:" + packageId, administratorPassword);

    public Task<N9MaintenanceReport> PreviewRemovalAsync(string packageId, CancellationToken cancellationToken = default) =>
        Task.FromResult(new N9MaintenanceReport("Suppression simulée", "Aucun autre paquet retiré.", CanApply: true));

    public Task<N9MaintenanceReport> RemoveApplicationAsync(string packageId, bool forceDependencies, char[]? administratorPassword = null,
        CancellationToken cancellationToken = default) => Write("Remove:" + packageId, administratorPassword);

    public Task<N9MaintenanceReport> RestoreSettingsAsync(string backupPath, char[]? administratorPassword = null,
        CancellationToken cancellationToken = default) => Write("Restore:" + backupPath, administratorPassword, "Réglages restaurés");

    public Task<N9NetworkSnapshot> ReadNetworksAsync(bool scan = false, CancellationToken cancellationToken = default)
    {
        Reads.Add("Networks");
        return Task.FromResult(new N9NetworkSnapshot(
            [new("wifi-1", "Maison", "wpa", true, false, true), new("wifi-2", "Bureau", "wpa", false, false, false)],
            scan ? [new("Maison", 80)] : [], "192.168.1.42", true, false, 60, "connected", N9PasswordlessAccess.UsbOnly));
    }

    public Task<N9MaintenanceReport> SetWifiAutomaticAsync(string profileId, bool enabled, bool force, char[]? administratorPassword = null,
        CancellationToken cancellationToken = default) => Write($"Wifi:{profileId}:{enabled}:{force}", administratorPassword);

    public Task<N9MaintenanceReport> ConnectWifiAsync(string profileId, CancellationToken cancellationToken = default) =>
        Write("WifiConnect:" + profileId, null);

    public Task<N9MaintenanceReport> DisconnectWifiAsync(string profileId, char[]? administratorPassword = null,
        CancellationToken cancellationToken = default) => Write("WifiDisconnect:" + profileId, administratorPassword);

    public Task<N9MaintenanceReport> SetUsbPasswordlessAsync(bool enabled, char[]? administratorPassword = null,
        CancellationToken cancellationToken = default) => Write("Passwordless:" + enabled, administratorPassword);
}

internal sealed class FakePrompts : IUserPrompts
{
    public bool Accept { get; set; } = true;
    public char[]? AdministratorPassword { get; set; }
    public List<ChangeSummary> Summaries { get; } = [];
    public int PasswordRequests { get; private set; }

    public bool ConfirmChange(ChangeSummary summary)
    {
        Summaries.Add(summary);
        return Accept;
    }

    public char[]? RequestAdministratorPassword()
    {
        PasswordRequests++;
        return AdministratorPassword?.ToArray();
    }

    public string? PickFile(string title, string filter, string? initialDirectory = null) => null;
    public string? PickSaveFile(string title, string filter, string fileName) => null;
    public void OpenFolder(string path) { }
}
