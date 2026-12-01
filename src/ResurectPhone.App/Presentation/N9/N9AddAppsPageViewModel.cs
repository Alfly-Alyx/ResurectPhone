using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.App.Presentation.N9;

public sealed class CatalogAppItem : ObservableObject
{
    private string _state = "État inconnu";
    private StatusTone _tone = StatusTone.Neutral;

    public CatalogAppItem(N9CatalogApp app, AsyncRelayCommand install)
    {
        App = app;
        InstallCommand = install;
    }

    public N9CatalogApp App { get; }
    public string Name => App.Name;
    public string Kind => App.Kind;
    public string Description => App.Description;
    public string Limits => App.Limits;
    public string Packages => string.Join(" + ", App.Packages.Select(package => package.Package + " " + package.Version));
    public AsyncRelayCommand InstallCommand { get; }

    public string State { get => _state; set => SetField(ref _state, value); }
    public StatusTone Tone { get => _tone; set => SetField(ref _tone, value); }
}

public sealed class DeadServiceItem : ObservableObject
{
    private bool _isSelected;
    private string _state = "État inconnu";
    private bool _canHide;

    public DeadServiceItem(N9DeadServiceApp app) => App = app;

    public N9DeadServiceApp App { get; }
    public string Name => App.Name;
    public string Service => App.Service;
    public bool IsSelected { get => _isSelected; set => SetField(ref _isSelected, value); }
    public string State { get => _state; set => SetField(ref _state, value); }

    public bool CanHide
    {
        get => _canHide;
        set
        {
            if (SetField(ref _canHide, value) && !value)
                IsSelected = false;
        }
    }
}

/// <summary>
/// "Ajouter des applications": a file manager and a web browser, downloaded and checked by the PC;
/// and the applications of closed services (Facebook, Twitter…), removed from the menu.
/// </summary>
public sealed class N9AddAppsPageViewModel : N9PageViewModel
{
    public N9AddAppsPageViewModel(N9Session session, IUserPrompts prompts, ActivityJournal journal)
        : base("Ajouter ou retirer des applications", string.Empty, session, prompts, journal)
    {
        Apps = N9AppCatalog.Apps.Select(app => new CatalogAppItem(app, new AsyncRelayCommand(() => InstallAsync(app), () => CanChange))).ToArray();
        DeadApps = N9AppCatalog.DeadServiceApps.Select(app => new DeadServiceItem(app)).ToArray();
        HideCommand = new AsyncRelayCommand(HideAsync, () => CanChange && DeadApps.Any(item => item.IsSelected));
        foreach (var item in DeadApps)
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(DeadServiceItem.IsSelected))
                    HideCommand.RaiseCanExecuteChanged();
            };
    }

    public IReadOnlyList<CatalogAppItem> Apps { get; }
    public IReadOnlyList<DeadServiceItem> DeadApps { get; }
    public AsyncRelayCommand HideCommand { get; }

    private IN9AppCatalogService? Catalog => Session.IsReady ? Session.Maintenance as IN9AppCatalogService : null;

    public override async Task OnShownAsync()
    {
        if (Catalog is { } catalog && !IsBusy)
            await RunAsync("Lecture des applications du N9…", () => ReadAsync(catalog));
    }

    protected override void OnSessionStateChanged() => RaiseCommandStates();

    protected override void RaiseCommandStates()
    {
        foreach (var app in Apps)
            app.InstallCommand.RaiseCanExecuteChanged();
        HideCommand.RaiseCanExecuteChanged();
    }

    private async Task ReadAsync(IN9AppCatalogService catalog)
    {
        var states = await catalog.ReadPackageStatesAsync(
            Apps.Select(app => app.App.MainPackage).Concat(DeadApps.Select(app => app.App.Package)));
        foreach (var item in Apps)
        {
            var state = states.FirstOrDefault(s => s.Package == item.App.MainPackage);
            var expected = item.App.Packages[^1].Version;
            (item.State, item.Tone) = state?.Version switch
            {
                null => ("Pas installé", StatusTone.Neutral),
                var version when version == expected => ("Installé (" + version + ")", StatusTone.Success),
                var version => ("Installé en version " + version, StatusTone.Success)
            };
        }
        foreach (var item in DeadApps)
        {
            var state = states.FirstOrDefault(s => s.Package == item.App.Package);
            item.State = state is null || !state.IsInstalled ? "Pas installée"
                : state.HasLauncherEntry ? "Dans le menu" : "Retirée du menu";
            item.CanHide = state is { IsInstalled: true, HasLauncherEntry: true };
        }
        HideCommand.RaiseCanExecuteChanged();
    }

    private async Task InstallAsync(N9CatalogApp app)
    {
        if (Catalog is not { } catalog || !Session.IsReadyByUsb)
            return;
        var changes = app.Packages.Select(package => $"{package.Package} {package.Version} est téléchargé par le PC, vérifié (SHA-256), puis installé.").ToList();
        if (app.DeadSourceListToRemove is { } list)
            changes.Add("La source de téléchargement fermée qu’ajoute l’application (" + list + ") est retirée.");
        var summary = new ChangeSummary(
            "Installer " + app.Name,
            app.Description,
            changes,
            ChangeRisk.Low,
            "Une application tierce est ajoutée. " + app.Limits,
            "L’application se supprime depuis l’écran « Applications ».",
            "Installer");
        if (!Prompts.ConfirmChange(summary))
            return;
        using var password = new AdministratorPasswordScope(Prompts);
        var progress = new Progress<N9OperationProgress>(step => ShowMessage(step.Message, StatusTone.Working));
        await RunAsync("Installation de " + app.Name + "…", async () =>
        {
            var report = await password.RunAsync(secret => catalog.InstallCatalogAppAsync(app.Id, progress, secret));
            await ReadAsync(catalog);
            ShowMessage(report.Summary, StatusTone.Success);
            Journal.Add(StatusTone.Success, report.Summary, report.Detail);
        });
    }

    private async Task HideAsync()
    {
        if (Catalog is not { } catalog || !Session.IsReadyByUsb)
            return;
        var selected = DeadApps.Where(item => item.IsSelected).ToArray();
        var summary = new ChangeSummary(
            "Retirer du menu : " + string.Join(", ", selected.Select(item => item.Name)),
            "Ces applications ne fonctionnent plus : leur service a fermé.",
            selected.Select(item => "« " + item.Name + " » disparaît du menu du téléphone.").ToArray(),
            ChangeRisk.Low,
            "Les paquets restent installés : le système Harmattan en a besoin, et les désinstaller bloquerait l’installation d’autres applications.",
            "Les icônes sont sauvegardées sur le téléphone. « Revenir en arrière » les remet.",
            "Retirer du menu");
        if (!Prompts.ConfirmChange(summary))
            return;
        using var password = new AdministratorPasswordScope(Prompts);
        await RunAsync("Retrait du menu…", async () =>
        {
            var report = await password.RunAsync(secret => catalog.HideApplicationsAsync(selected.Select(item => item.App.Package).ToArray(), secret));
            await ReadAsync(catalog);
            ShowMessage(report.Summary, StatusTone.Success);
            Journal.Add(StatusTone.Success, summary.Title, report.Detail);
        });
    }
}
