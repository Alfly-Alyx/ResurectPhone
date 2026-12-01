using ResurectPhone.App.Presentation;
using ResurectPhone.App.Presentation.N9;
using ResurectPhone.Core.Devices;
using ResurectPhone.Core.Discovery;
using ResurectPhone.Core.NokiaN9;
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

    [Fact]
    public async Task DetectionNeverRunsWhileAnOperationIsInProgress()
    {
        var (viewModel, connection, _) = Create(paired: true);

        using (viewModel.SuspendDiscovery())
            await viewModel.AutoDiscoverN9Async();

        Assert.Empty(connection.ConnectAllowPairing);
        Assert.Equal(N9LinkState.NotConnected, viewModel.State);
    }

    [Fact]
    public async Task APairedN9BecomesReadyByUsb()
    {
        var (viewModel, _, _) = Create(paired: true);

        await viewModel.AutoDiscoverN9Async();

        Assert.Equal(N9LinkState.ReadyUsb, viewModel.State);
        Assert.True(viewModel.IsReady);
        Assert.Null(viewModel.PrimaryActionText);
    }

    [Fact]
    public async Task AnUnpairedN9AsksTheUserToAuthoriseThisPc()
    {
        var (viewModel, _, _) = Create(paired: false);

        await viewModel.AutoDiscoverN9Async();

        Assert.Equal(N9LinkState.NeedsAuthorisation, viewModel.State);
        Assert.Equal("Autoriser ce PC…", viewModel.PrimaryActionText);
    }

    private static (N9Session, FakeN9Connection, FakeInteraction) Create(bool paired)
    {
        var connection = new FakeN9Connection { HasPairing = paired };
        var interaction = new FakeInteraction();
        var viewModel = new N9Session(new FakeDiscovery(), connection, interaction, new ActivityJournal());
        return (viewModel, connection, interaction);
    }

    internal sealed class FakeInteraction : IN9PairingInteraction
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
        public bool ConfirmForgetPairing() => false;

        public N9UsbSetupStageResult TryStageUsbSetupScript()
        {
            Writes.Add("StageScriptOnPhone");
            return new(N9UsbSetupStageStatus.Ready);
        }

        public void ExportUsbSetupScript() => Writes.Add("ExportScript");
    }
}
