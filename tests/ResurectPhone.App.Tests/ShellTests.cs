using ResurectPhone.App.Presentation;
using ResurectPhone.App.Presentation.N9;
using ResurectPhone.Core.Android;
using Xunit;

namespace ResurectPhone.App.Tests;

public sealed class ShellTests
{
    private static (ShellViewModel Shell, FakeN9Connection Phone) Create(bool paired = false)
    {
        var phone = new FakeN9Connection { HasPairing = paired };
        var journal = new ActivityJournal();
        var discovery = new FakeDiscovery();
        var session = new N9Session(discovery, phone, new N9ConsentTests.FakeInteraction(), journal);
        var shell = new ShellViewModel(discovery, session, new FakePrompts(), journal, new FakeAndroid(), new FakeAndroidInteraction());
        return (shell, phone);
    }

    [Fact]
    public void TheWindowStartsOnTheHomeScreen()
    {
        var (shell, _) = Create();

        Assert.IsType<HomePageViewModel>(shell.CurrentPage);
        Assert.False(shell.HasFamily);
    }

    [Fact]
    public async Task PluggingAN9OpensItsScreensWithoutChangingIt()
    {
        var (shell, phone) = Create();

        await shell.AutoDiscoverAsync();

        Assert.True(shell.IsN9Family);
        Assert.IsType<N9ConnectPageViewModel>(shell.CurrentPage);
        Assert.Empty(phone.Writes);
    }

    [Fact]
    public void ExpertScreensAppearOnlyInExpertMode()
    {
        var (shell, _) = Create();
        shell.OpenFamily(PhoneFamily.NokiaN9);

        Assert.DoesNotContain(shell.NavItems, item => item.IsExpert);
        Assert.DoesNotContain(shell.NavItems, item => item.IsHeader && item.Title == "Mode expert");

        shell.IsExpertMode = true;
        Assert.Contains(shell.NavItems, item => item.Title == N9Functions.Kernel.Title);

        shell.SelectedItem = shell.NavItems.Single(item => item.Title == N9Functions.Kernel.Title);
        shell.IsExpertMode = false;
        Assert.True(shell.IsN9Family);
        Assert.IsType<N9ConnectPageViewModel>(shell.CurrentPage);
    }

    [Fact]
    public void EachRepairHasItsOwnScreen()
    {
        var (shell, _) = Create();
        shell.OpenFamily(PhoneFamily.NokiaN9);

        foreach (var function in N9Functions.Repairs)
        {
            shell.SelectedItem = shell.NavItems.Single(item => item.Title == function.Title);
            var page = Assert.IsType<N9FunctionPageViewModel>(shell.CurrentPage);
            Assert.Same(function, page.Function);
        }
    }

    [Fact]
    public void ReturningHomeLeavesTheFamily()
    {
        var (shell, _) = Create();
        shell.OpenFamily(PhoneFamily.Android);

        shell.SelectedItem = shell.NavItems[0];

        Assert.False(shell.HasFamily);
        Assert.IsType<HomePageViewModel>(shell.CurrentPage);
    }

    [Fact]
    public void EveryRepairDescribesItsRiskAndWayBack()
    {
        foreach (var function in N9Functions.Repairs.Concat(N9Functions.ExpertFunctions))
        {
            Assert.NotEmpty(function.Changes);
            Assert.False(string.IsNullOrWhiteSpace(function.RiskText), function.Id);
            Assert.False(string.IsNullOrWhiteSpace(function.Rollback), function.Id);
            Assert.False(string.IsNullOrWhiteSpace(function.Tested), function.Id);
        }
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
