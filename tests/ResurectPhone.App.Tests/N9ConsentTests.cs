using ResurectPhone.App.Presentation;
using ResurectPhone.Core.Android;
using ResurectPhone.Core.Devices;
using ResurectPhone.Core.Discovery;
using ResurectPhone.Core.NokiaN9;
using ResurectPhone.Core.Recovery;
using ResurectPhone.Infrastructure.Windows.NokiaN9;
using Xunit;

namespace ResurectPhone.App.Tests;

/// <summary>
/// Rule 1 of docs/OBJECTIFS.md: plugging the phone is never an agreement. Automatic detection
/// only reads; every change to the phone follows an explicit, confirmed user action.
/// </summary>
public sealed class N9ConsentTests
{
    [Fact]
    public async Task PluggingAnUnpairedN9ChangesNothing()
    {
        var (viewModel, connection, interaction) = Create(paired: false);

        await viewModel.AutoDiscoverN9Async();
        await viewModel.AutoDiscoverN9Async();

        Assert.Empty(connection.Writes);
        Assert.Empty(interaction.Writes);
        Assert.Equal(0, interaction.PairingConfirmations);
        Assert.Equal("Nokia N9 détecté", viewModel.ConnectionTitle);
    }

    [Fact]
    public async Task PluggingAPairedN9OnlyReadsIt()
    {
        var (viewModel, connection, interaction) = Create(paired: true);

        await viewModel.AutoDiscoverN9Async();

        Assert.Equal([false], connection.ConnectAllowPairing);
        Assert.Equal(1, connection.DetailReads);
        Assert.Empty(connection.Writes);
        Assert.Empty(interaction.Writes);
    }

    [Fact]
    public async Task ARefusedKeyIsNeverReplacedAutomatically()
    {
        var (viewModel, connection, interaction) = Create(paired: true);
        connection.KeyAccepted = false;

        await viewModel.AutoDiscoverN9Async();

        Assert.Equal([false], connection.ConnectAllowPairing);
        Assert.Empty(connection.Writes);
        Assert.Equal(0, interaction.PairingConfirmations);
        Assert.Equal("Nouvel appairage nécessaire", viewModel.ConnectionTitle);
    }

    [Fact]
    public void DecliningThePairingSummaryChangesNothing()
    {
        var (viewModel, connection, interaction) = Create(paired: false);
        interaction.AcceptPairing = false;

        viewModel.ConnectN9Command.Execute(null);

        Assert.Equal(1, interaction.PairingConfirmations);
        Assert.Empty(connection.Writes);
    }

    [Fact]
    public void AcceptedPairingStillAsksForTheFingerprintAndRunsNoRootScript()
    {
        var (viewModel, connection, interaction) = Create(paired: false);

        viewModel.ConnectN9Command.Execute(null);

        Assert.Equal(["PairWithoutPassword"], connection.Writes);
        Assert.Equal(1, interaction.HostKeyConfirmations);
        Assert.DoesNotContain("PrepareUsbAccess", connection.Writes);
    }

    [Fact]
    public void DecliningUsbPreparationChangesNothing()
    {
        foreach (var paired in new[] { false, true })
        {
            var (viewModel, connection, interaction) = Create(paired);
            interaction.AcceptUsbPreparation = false;

            viewModel.PrepareN9UsbCommand.Execute(null);

            Assert.Equal(1, interaction.UsbConfirmations);
            Assert.Empty(connection.Writes);
            Assert.Empty(interaction.Writes);
        }
    }

    [Fact]
    public void ConfirmedUsbPreparationRunsOnlyAfterTheSummary()
    {
        var (viewModel, connection, interaction) = Create(paired: true);

        viewModel.PrepareN9UsbCommand.Execute(null);

        Assert.Equal(1, interaction.UsbConfirmations);
        Assert.Equal(["PrepareUsbAccess"], connection.Writes);
    }

    private static (MainWindowViewModel, FakeN9Connection, FakeInteraction) Create(bool paired)
    {
        var connection = new FakeN9Connection { HasPairing = paired };
        var interaction = new FakeInteraction();
        var viewModel = new MainWindowViewModel(new FakeDiscovery(), connection, interaction,
            new FakeAndroid(), new FakeAndroidInteraction());
        return (viewModel, connection, interaction);
    }

    private sealed class FakeDiscovery : IPhoneDiscoveryService
    {
        public Task<IReadOnlyList<DetectedPhone>> DiscoverAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DetectedPhone>>(
            [
                new("usb-n9", "Nokia N9", PhonePlatform.MeeGoHarmattan, null, null, null, null, PhoneCapability.ReadIdentity)
            ]);
    }

    private sealed class FakeN9Connection : IN9ConnectionService
    {
        private static readonly N9ConnectionStatus Reachable = new(true, true, true, "ok");

        public bool HasPairing { get; set; }
        public bool KeyAccepted { get; set; } = true;
        public string? SavedAddress => HasPairing ? N9SshConnectionService.DefaultUsbHost : null;
        public List<string> Writes { get; } = [];
        public List<bool> ConnectAllowPairing { get; } = [];
        public int DetailReads { get; private set; }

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
            return Task.FromResult(new N9DeviceDetails { ProductName = "N9", SystemName = "MeeGo Harmattan" });
        }

        public Task<N9UsbAccessResult> PrepareUsbAccessAsync(byte[] setupScript, char[]? administratorPassword = null,
            CancellationToken cancellationToken = default)
        {
            Writes.Add("PrepareUsbAccess");
            return Task.FromResult(new N9UsbAccessResult(false, "/var/lib/resurectphone/backups/usb-1-1"));
        }

        public void ForgetPairing() => HasPairing = false;
    }

    private sealed class FakeInteraction : IN9PairingInteraction
    {
        public bool AcceptPairing { get; set; } = true;
        public bool AcceptUsbPreparation { get; set; } = true;
        public int PairingConfirmations { get; private set; }
        public int UsbConfirmations { get; private set; }
        public int HostKeyConfirmations { get; private set; }
        public List<string> Writes { get; } = [];

        public bool ConfirmPairing() { PairingConfirmations++; return AcceptPairing; }
        public bool ConfirmUsbPreparation(bool phoneIsPaired) { UsbConfirmations++; return AcceptUsbPreparation; }
        public bool ConfirmHostKey(N9HostKeyIdentity identity) { HostKeyConfirmations++; return true; }
        public string? RequestTemporaryPassword() => null;
        public string? RequestWifiAddress(string? savedAddress) => null;
        public char[]? RequestAdministratorPassword() => null;
        public byte[] ReadUsbSetupScript() => [];
        public void ShowMaintenance(RecoveryFeature feature, IN9MaintenanceService service) { }
        public bool ConfirmForgetPairing() => false;

        public N9UsbSetupStageResult TryStageUsbSetupScript()
        {
            Writes.Add("StageScriptOnPhone");
            return new(N9UsbSetupStageStatus.Ready);
        }

        public void ExportUsbSetupScript() => Writes.Add("ExportScript");
    }

    private sealed class FakeAndroid : IAndroidTaskManagerService
    {
        public bool IsAdbAvailable => false;
        public Task<IReadOnlyList<AndroidDeviceIdentity>> DiscoverDevicesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AndroidDeviceIdentity>>([]);
        public Task<AndroidProcessSnapshot> CaptureAsync(string serial, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public Task<AndroidMemoryReleaseResult> ReleaseMemoryAsync(string serial, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeAndroidInteraction : IAndroidTaskManagerInteraction
    {
        public bool ConfirmMemoryRelease() => false;
    }
}
