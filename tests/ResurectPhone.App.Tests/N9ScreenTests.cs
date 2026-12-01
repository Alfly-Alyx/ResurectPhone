using ResurectPhone.App.Presentation;
using ResurectPhone.App.Presentation.N9;
using Xunit;

namespace ResurectPhone.App.Tests;

/// <summary>
/// Rules 1, 5 and 6 of docs/OBJECTIFS.md on the new screens: every change is preceded by a
/// summary (what changes, risk, way back), a refusal changes nothing, and reading screens only read.
/// </summary>
public sealed class N9ScreenTests
{
    private static async Task<(N9Session Session, FakeN9Connection Phone, FakePrompts Prompts, ActivityJournal Journal)> ConnectedAsync()
    {
        var phone = new FakeN9Connection { HasPairing = true };
        var journal = new ActivityJournal();
        var session = new N9Session(new FakeDiscovery(), phone, new N9ConsentTests.FakeInteraction(), journal);
        await session.AutoDiscoverN9Async();
        Assert.Equal(N9LinkState.ReadyUsb, session.State);
        return (session, phone, new FakePrompts(), journal);
    }

    [Fact]
    public async Task ARepairShowsItsSummaryAndDoesNothingWhenDeclined()
    {
        var (session, phone, prompts, journal) = await ConnectedAsync();
        prompts.Accept = false;
        var page = new N9FunctionPageViewModel(N9Functions.Internet, session, prompts, journal);

        page.ApplyCommand.Execute(null);

        var summary = Assert.Single(prompts.Summaries);
        Assert.NotEmpty(summary.Changes);
        Assert.False(string.IsNullOrWhiteSpace(summary.Rollback));
        Assert.Equal(ChangeRisk.Moderate, summary.Risk);
        Assert.Empty(phone.Writes);
    }

    [Fact]
    public async Task AnAcceptedRepairRunsOnlyItsOwnAction()
    {
        var (session, phone, prompts, journal) = await ConnectedAsync();
        var page = new N9FunctionPageViewModel(N9Functions.Gps, session, prompts, journal);

        page.ApplyCommand.Execute(null);

        Assert.Equal(["n9.gps"], phone.Writes);
        Assert.Equal(StatusTone.Success, page.MessageTone);
        Assert.Contains(journal.Entries, entry => entry.Title == N9Functions.Gps.ActionLabel);
    }

    [Fact]
    public async Task TheStoreScreenInstallsTheChosenStore()
    {
        var (session, phone, prompts, journal) = await ConnectedAsync();
        var page = new N9FunctionPageViewModel(N9Functions.Store, session, prompts, journal);
        page.SelectedChoice = page.Choices.Single(choice => choice.Id == "n9.store.warehouse");

        page.ApplyCommand.Execute(null);

        Assert.Equal(["n9.store.warehouse"], phone.Writes);
    }

    [Fact]
    public void RepairsAreUnavailableWithoutAUsbConnection()
    {
        var phone = new FakeN9Connection { HasPairing = true };
        var session = new N9Session(new FakeDiscovery { N9Plugged = false }, phone, new N9ConsentTests.FakeInteraction(), new ActivityJournal());
        var page = new N9FunctionPageViewModel(N9Functions.Internet, session, new FakePrompts(), new ActivityJournal());

        Assert.False(page.ApplyCommand.CanExecute(null));
        Assert.True(page.IsUnavailable);
        Assert.False(string.IsNullOrWhiteSpace(page.UnavailableReason));
    }

    [Fact]
    public async Task TheHealthCheckOnlyReads()
    {
        var (session, phone, prompts, journal) = await ConnectedAsync();
        var page = new N9StatusPageViewModel(session, prompts, journal, _ => { });

        page.CheckAllCommand.Execute(null);

        Assert.Empty(phone.Writes);
        Assert.Empty(prompts.Summaries);
        Assert.Equal(N9Functions.Repairs.Count, phone.Reads.Count(read => read.StartsWith("Diagnose:", StringComparison.Ordinal)));
        Assert.Equal(StatusTone.Attention, page.Items.Single(item => item.Function.Id == "n9.internet").Tone);
        Assert.Equal(StatusTone.Success, page.Items.Single(item => item.Function.Id == "n9.dependencies").Tone);
        Assert.Equal(StatusTone.Success, page.Items.Single(item => item.Function.Id == "n9.gps").Tone);
        Assert.Contains("RM-696", page.Identity, StringComparison.Ordinal);
        Assert.Equal(StatusTone.Attention, page.VerdictTone);
        Assert.Equal("1 fonction(s) à réparer sur 6.", page.Verdict);
    }

    [Fact]
    public async Task ReturningToTheDashboardDoesNotReadThePhoneAgainUnlessSomethingChanged()
    {
        var (session, phone, prompts, journal) = await ConnectedAsync();
        var page = new N9StatusPageViewModel(session, prompts, journal, _ => { });
        await page.OnShownAsync();
        var reads = phone.Reads.Count;

        await page.OnShownAsync();
        Assert.Equal(reads, phone.Reads.Count);

        var gps = new N9FunctionPageViewModel(N9Functions.Gps, session, prompts, journal);
        gps.ApplyCommand.Execute(null);
        var afterChange = phone.Reads.Count;
        await page.OnShownAsync();
        Assert.True(phone.Reads.Count > afterChange);
    }

    [Fact]
    public async Task TheDashboardRepairsOnlyWhatNeedsIt()
    {
        var (session, phone, prompts, journal) = await ConnectedAsync();
        var page = new N9StatusPageViewModel(session, prompts, journal, _ => { });
        page.CheckAllCommand.Execute(null);
        var internet = page.Items.Single(item => item.Function.Id == "n9.internet");
        Assert.True(internet.RepairCommand.CanExecute(null));
        Assert.False(page.Items.Single(item => item.Function.Id == "n9.gps").RepairCommand.CanExecute(null));

        prompts.Accept = false;
        page.RepairAllCommand.Execute(null);
        Assert.Empty(phone.Writes);

        prompts.Accept = true;
        page.RepairAllCommand.Execute(null);
        Assert.Equal(["n9.internet"], phone.Writes);
    }

    [Fact]
    public async Task TheFullRenewalAsksOnceAndRunsTheStepsInOrder()
    {
        var (session, phone, prompts, journal) = await ConnectedAsync();
        var page = new N9RenewalPageViewModel(session, prompts, journal);

        page.StartCommand.Execute(null);

        Assert.Single(prompts.Summaries);
        // Dependencies are healthy in the fake: that step reads and does not write.
        Assert.Equal(["n9.repositories", "n9.internet", "Apply:n9.alternative-stores", "n9.gps"], phone.Writes);
        Assert.All(page.Steps, step => Assert.Equal(StatusTone.Success, step.Tone));
    }

    [Fact]
    public async Task DecliningTheFullRenewalChangesNothing()
    {
        var (session, phone, prompts, journal) = await ConnectedAsync();
        prompts.Accept = false;
        var page = new N9RenewalPageViewModel(session, prompts, journal);

        page.StartCommand.Execute(null);

        Assert.Empty(phone.Writes);
    }

    [Fact]
    public async Task TheFullRenewalStopsAtTheFirstFailure()
    {
        var (session, phone, prompts, journal) = await ConnectedAsync();
        phone.FailOnAction = "n9.internet";
        var page = new N9RenewalPageViewModel(session, prompts, journal);

        page.StartCommand.Execute(null);

        Assert.Equal(["n9.repositories"], phone.Writes);
        Assert.Equal(StatusTone.Critical, page.Steps.Single(step => step.ActionId == "n9.internet").Tone);
        Assert.Equal("Non lancé", page.Steps.Single(step => step.ActionId == "n9.gps").StatusText);
        Assert.Equal(StatusTone.Critical, page.MessageTone);
        Assert.Contains("Revenir en arrière", page.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACustomRootPasswordIsAskedOnceForTheWholeRenewal()
    {
        var (session, phone, prompts, journal) = await ConnectedAsync();
        phone.RequireCustomAdministratorPassword = true;
        prompts.AdministratorPassword = "secret".ToCharArray();
        var page = new N9RenewalPageViewModel(session, prompts, journal);

        page.StartCommand.Execute(null);

        Assert.Equal(1, prompts.PasswordRequests);
        Assert.Equal(4, phone.Writes.Count);
    }

    [Fact]
    public async Task UnselectedStepsAreNotRun()
    {
        var (session, phone, prompts, journal) = await ConnectedAsync();
        var page = new N9RenewalPageViewModel(session, prompts, journal);
        foreach (var step in page.Steps.Where(step => step.ActionId != "n9.gps"))
            step.IsSelected = false;

        page.StartCommand.Execute(null);

        Assert.Equal(["n9.gps"], phone.Writes);
    }

    [Fact]
    public async Task WifiSettingsNeedASummary()
    {
        var (session, phone, prompts, journal) = await ConnectedAsync();
        var page = new N9WifiPageViewModel(session, prompts, journal);
        await page.OnShownAsync();
        prompts.Accept = false;

        // « Maison » already reconnects by itself: only the "off" switch is offered.
        Assert.False(page.ForceCommand.CanExecute(null));
        page.ManualCommand.Execute(null);
        page.ConnectCommand.Execute(null);

        Assert.Equal(2, prompts.Summaries.Count);
        Assert.Empty(phone.Writes);
        Assert.Equal("Reconnexion automatique : activée", page.ReconnectText);
    }

    [Fact]
    public async Task KernelsAndRomsAreComparedWithThePhone()
    {
        var (session, phone, prompts, journal) = await ConnectedAsync();
        var kernels = new N9SystemImagesPageViewModel("Noyau", session, prompts, journal);
        var roms = new N9SystemImagesPageViewModel("ROM", session, prompts, journal);

        Assert.Single(kernels.Images, row => row.IsOnPhone);
        Assert.Equal("Noyau Nokia Harmattan", kernels.Images.Single(row => row.IsOnPhone).Name);
        Assert.All(kernels.Images, row => Assert.Equal("Noyau", row.Kind));
        Assert.Single(roms.Images, row => row.IsOnPhone);
        Assert.All(roms.Images, row => Assert.Equal("ROM", row.Kind));
        Assert.Empty(phone.Writes);
    }

    [Fact]
    public async Task TurningOnAutomaticReconnectionUsesTheForcedMode()
    {
        var (session, phone, prompts, journal) = await ConnectedAsync();
        var page = new N9WifiPageViewModel(session, prompts, journal);
        await page.OnShownAsync();
        page.Selected = page.Profiles.Single(profile => profile.Name == "Bureau");

        page.ForceCommand.Execute(null);

        Assert.Equal(["Wifi:wifi-2:True:True"], phone.Writes);
    }

    [Fact]
    public async Task InstallingACatalogApplicationNeedsASummary()
    {
        var (session, phone, prompts, journal) = await ConnectedAsync();
        var page = new N9AddAppsPageViewModel(session, prompts, journal);
        await page.OnShownAsync();
        var opera = page.Apps.Single(app => app.App.Id == "operamini");

        prompts.Accept = false;
        opera.InstallCommand.Execute(null);
        Assert.Empty(phone.Writes);

        prompts.Accept = true;
        opera.InstallCommand.Execute(null);
        Assert.Equal(["Catalog:operamini"], phone.Writes);
        Assert.Equal(2, prompts.Summaries[^1].Changes.Count);
    }

    [Fact]
    public async Task ClosedServiceAppsAreOnlyRemovedFromTheMenu()
    {
        var (session, phone, prompts, journal) = await ConnectedAsync();
        var page = new N9AddAppsPageViewModel(session, prompts, journal);
        await page.OnShownAsync();
        var twitter = page.DeadApps.Single(app => app.App.Package == "twitter-qml");
        Assert.True(twitter.CanHide);
        Assert.False(page.DeadApps.Single(app => app.App.Package == "ovistoreclient").CanHide);

        twitter.IsSelected = true;
        page.HideCommand.Execute(null);

        Assert.Equal(["Hide:twitter-qml"], phone.Writes);
        Assert.Contains("Revenir en arrière", prompts.Summaries[^1].Rollback, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RestoringABackupNeedsASummary()
    {
        var (session, phone, prompts, journal) = await ConnectedAsync();
        var page = new N9UndoPageViewModel(session, prompts, journal);
        await page.OnShownAsync();
        Assert.Equal(2, page.Backups.Count);

        prompts.Accept = false;
        page.RestoreCommand.Execute(null);
        Assert.Empty(phone.Writes);

        prompts.Accept = true;
        page.RestoreCommand.Execute(null);
        Assert.Equal(["Restore:" + page.Backups[0].Backup.Path], phone.Writes);
    }

    [Fact]
    public async Task DisablingPasswordlessAccessNeedsASummary()
    {
        var (session, phone, prompts, journal) = await ConnectedAsync();
        var page = new N9AccessPageViewModel(session, prompts, journal);
        await page.OnShownAsync();
        prompts.Accept = false;

        page.DisablePasswordlessCommand.Execute(null);

        Assert.Single(prompts.Summaries);
        Assert.Empty(phone.Writes);
        Assert.False(page.CloseNetworkAccessCommand.CanExecute(null));
    }
}
