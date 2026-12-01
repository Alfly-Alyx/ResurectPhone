using ResurectPhone.App.Presentation;
using ResurectPhone.App.Presentation.N9;
using ResurectPhone.Core.NokiaN9;
using Xunit;

namespace ResurectPhone.App.Tests;

public sealed class N9FlashScreenTests
{
    private sealed class FakeFlash(bool ready) : IN9FlashService
    {
        public List<N9FlashPlan> Flashed { get; } = [];

        public Task<N9FlashReadiness> CheckAsync(N9FlashPlan plan, int? batteryPercent, CancellationToken cancellationToken = default) =>
            Task.FromResult(new N9FlashReadiness([("Fichiers", ready, ready ? "ok" : "absents")]));

        public Task<N9MaintenanceReport> FlashAsync(N9FlashPlan plan, IProgress<N9OperationProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            Flashed.Add(plan);
            return Task.FromResult(new N9MaintenanceReport("Flashé", "journal"));
        }

        public Task<string?> StageMirrorSourcesPackageAsync(CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
    }

    private static (N9SystemImagesPageViewModel Page, FakeFlash Flash, FakePrompts Prompts) Create(string kind, bool ready)
    {
        var flash = new FakeFlash(ready);
        var prompts = new FakePrompts();
        var session = new N9Session(new FakeDiscovery(), new FakeN9Connection(), new N9ConsentTests.FakeInteraction(), new ActivityJournal());
        return (new N9SystemImagesPageViewModel(kind, session, prompts, new ActivityJournal(), flash), flash, prompts);
    }

    [Fact]
    public void NothingIsAskedOrFlashedWhenChecksFail()
    {
        var (page, flash, prompts) = Create("Noyau", ready: false);

        page.KernelPlusCommand.Execute(null);

        Assert.Empty(prompts.Summaries);
        Assert.Empty(flash.Flashed);
        Assert.Single(page.Checks);
    }

    [Fact]
    public void FlashingNeedsADoubleConfirmation()
    {
        var (page, flash, prompts) = Create("Noyau", ready: true);
        prompts.Accept = false;

        page.KernelPlusCommand.Execute(null);

        var summary = Assert.Single(prompts.Summaries);
        Assert.Equal(ChangeRisk.High, summary.Risk);
        Assert.False(string.IsNullOrWhiteSpace(summary.DoubleConfirmation));
        Assert.Empty(flash.Flashed);
    }

    [Fact]
    public void TheRomScreenReinstallsTheFactorySystem()
    {
        var (page, flash, _) = Create("ROM", ready: true);

        page.FactoryCommand.Execute(null);

        Assert.Equal([N9FlashPlan.FactoryRom], flash.Flashed);
    }
}
