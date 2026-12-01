using System.Collections.ObjectModel;
using System.IO;
using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.App.Presentation.N9;

/// <summary>"Applications": save, remove, reinstall and install applications, each with a backup first.</summary>
public sealed class N9ApplicationsPageViewModel : N9PageViewModel
{
    private readonly Func<bool> _isExpert;
    private IReadOnlyList<N9Application> _all = [];
    private string _filter = string.Empty;
    private N9Application? _selected;
    private string _selectionDetail = string.Empty;
    private bool _canForceRemoval;
    private string? _lastBackup;

    public N9ApplicationsPageViewModel(N9Session session, IUserPrompts prompts, ActivityJournal journal, Func<bool> isExpert)
        : base("Applications", "Sauvegarder, retirer ou réinstaller une application. Une sauvegarde précède toujours la suppression.",
            session, prompts, journal)
    {
        _isExpert = isExpert;
        RefreshCommand = new AsyncRelayCommand(LoadAsync, () => CanAct);
        BackupCommand = new AsyncRelayCommand(BackupAsync, () => CanChange && Selected is not null);
        RemoveCommand = new AsyncRelayCommand(() => RemoveAsync(false), () => CanChange && Selected is not null && Selected.RemovalBlock is null);
        ForceRemoveCommand = new AsyncRelayCommand(() => RemoveAsync(true), () => CanChange && Selected is not null && CanForceRemoval);
        RestoreCommand = new AsyncRelayCommand(RestoreBackupAsync, () => CanChange);
        InstallCommand = new AsyncRelayCommand(InstallPackageAsync, () => CanChange);
        OpenBackupsCommand = new RelayCommand(() => Prompts.OpenFolder(BackupDirectory()));
    }

    public ObservableCollection<N9Application> Applications { get; } = [];
    public AsyncRelayCommand RefreshCommand { get; }
    public AsyncRelayCommand BackupCommand { get; }
    public AsyncRelayCommand RemoveCommand { get; }
    public AsyncRelayCommand ForceRemoveCommand { get; }
    public AsyncRelayCommand RestoreCommand { get; }
    public AsyncRelayCommand InstallCommand { get; }
    public RelayCommand OpenBackupsCommand { get; }

    public bool IsExpert => _isExpert();
    public string CountText => _all.Count == 0 ? string.Empty : $"{Applications.Count} application(s) sur {_all.Count}";

    public string Filter
    {
        get => _filter;
        set
        {
            if (SetField(ref _filter, value))
                ApplyFilter();
        }
    }

    public N9Application? Selected
    {
        get => _selected;
        set
        {
            if (!SetField(ref _selected, value))
                return;
            CanForceRemoval = false;
            SelectionDetail = value is null ? string.Empty
                : value.RemovalBlock is { } block ? "Cette application est protégée : " + block
                : "Paquet " + value.Metadata.Package + ", version " + value.Metadata.Version + ".";
            OnPropertyChanged(nameof(HasSelection));
            RaiseCommandStates();
        }
    }

    public bool HasSelection => Selected is not null;

    public string SelectionDetail
    {
        get => _selectionDetail;
        private set => SetField(ref _selectionDetail, value);
    }

    public bool CanForceRemoval
    {
        get => _canForceRemoval;
        private set
        {
            if (SetField(ref _canForceRemoval, value))
                ForceRemoveCommand.RaiseCanExecuteChanged();
        }
    }

    public void RefreshExpertMode()
    {
        OnPropertyChanged(nameof(IsExpert));
        RaiseCommandStates();
    }

    public override async Task OnShownAsync()
    {
        OnPropertyChanged(nameof(IsExpert));
        if (Session.IsReady && _all.Count == 0 && !IsBusy)
            await LoadAsync();
    }

    protected override void OnSessionStateChanged()
    {
        if (!Session.IsReady)
        {
            _all = [];
            Applications.Clear();
            Selected = null;
            OnPropertyChanged(nameof(CountText));
        }
        RaiseCommandStates();
    }

    protected override void RaiseCommandStates()
    {
        RefreshCommand.RaiseCanExecuteChanged();
        BackupCommand.RaiseCanExecuteChanged();
        RemoveCommand.RaiseCanExecuteChanged();
        ForceRemoveCommand.RaiseCanExecuteChanged();
        RestoreCommand.RaiseCanExecuteChanged();
        InstallCommand.RaiseCanExecuteChanged();
    }

    private async Task LoadAsync()
    {
        if (Session.Maintenance is not { } service)
            return;
        await RunAsync("Lecture des applications installées…", async () =>
        {
            _all = await service.ReadApplicationsAsync();
            ApplyFilter();
            ShowMessage($"{_all.Count} applications trouvées. Les composants essentiels du système sont protégés.", StatusTone.Success);
        });
    }

    private void ApplyFilter()
    {
        var filter = Filter.Trim();
        var previous = Selected;
        Applications.Clear();
        foreach (var application in _all.Where(app => filter.Length == 0 ||
                     app.DisplayName.Contains(filter, StringComparison.CurrentCultureIgnoreCase)))
            Applications.Add(application);
        Selected = previous is not null && Applications.Contains(previous) ? previous : null;
        OnPropertyChanged(nameof(CountText));
    }

    private static string BackupDirectory()
    {
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ResurectPhone", "N9", "Backups");
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static string BackupDestination(N9Application application) =>
        Path.Combine(BackupDirectory(), application.Metadata.Package + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".deb");

    private async Task BackupAsync()
    {
        if (Session.Maintenance is not { } service || Selected is not { } app)
            return;
        using var password = new AdministratorPasswordScope(Prompts);
        await RunAsync("Sauvegarde de « " + app.Name + " »…", async () =>
        {
            var destination = BackupDestination(app);
            var report = await password.RunAsync(secret => service.ExportApplicationAsync(app.Metadata.Package, destination, secret));
            _lastBackup = report.LocalFile ?? destination;
            ShowMessage(report.Summary + "\nFichier : " + _lastBackup +
                (report.CanRestoreApplication ? string.Empty : "\nCe fichier est une reconstruction : il ne pourra pas être réinstallé automatiquement."),
                StatusTone.Success);
            Journal.Add(StatusTone.Success, "Application sauvegardée : " + app.Name, _lastBackup);
        });
    }

    private async Task RemoveAsync(bool force)
    {
        if (Session.Maintenance is not { } service || Selected is not { } app)
            return;

        N9MaintenanceReport? preview = null;
        if (!await RunAsync("Simulation de la suppression…", async () => preview = await service.PreviewRemovalAsync(app.Metadata.Package)))
            return;
        CanForceRemoval = IsExpert && preview!.CanForceRemoval && app.RemovalBlock is null;
        if (!force && !preview!.CanApply)
        {
            ShowMessage("Suppression impossible sans risque : " + preview.Summary + "\n" + preview.Detail +
                (CanForceRemoval ? "\n\nEn mode expert, « Supprimer en ignorant les dépendances » reste possible." : string.Empty),
                StatusTone.Attention);
            return;
        }

        var summary = new ChangeSummary(
            force ? "Supprimer en ignorant les dépendances" : "Supprimer « " + app.Name + " »",
            "ResurectPhone sauvegarde l’application sur ce PC, puis la retire du N9.",
            force
                ? ["« " + app.Name + " » est retirée sans tenir compte des applications qui en dépendent.", "Une sauvegarde est enregistrée dans Documents\\ResurectPhone\\N9\\Backups."]
                : ["« " + app.Name + " » est retirée du téléphone.", "Une sauvegarde est enregistrée dans Documents\\ResurectPhone\\N9\\Backups."],
            force ? ChangeRisk.High : ChangeRisk.Low,
            force
                ? "Les applications qui dépendent de celle-ci peuvent cesser de fonctionner. La réinstallation par Aegis n’est pas garantie."
                : "Les données personnelles de l’application peuvent ne pas être dans la sauvegarde. " + preview!.Detail,
            "« Réinstaller une sauvegarde » remet l’application si son paquet original a pu être conservé.",
            force ? "Supprimer quand même" : "Sauvegarder puis supprimer",
            DoubleConfirmation: force ? "J’ai compris que d’autres applications peuvent cesser de fonctionner." : null);
        if (!Prompts.ConfirmChange(summary))
        {
            ShowMessage("Suppression annulée. Rien n’a été modifié.", StatusTone.Neutral);
            return;
        }

        using var password = new AdministratorPasswordScope(Prompts);
        await RunAsync("Sauvegarde puis suppression de « " + app.Name + " »…", async () =>
        {
            var destination = BackupDestination(app);
            var backup = await password.RunAsync(secret => service.ExportApplicationAsync(app.Metadata.Package, destination, secret));
            var removed = await password.RunAsync(secret => service.RemoveApplicationAsync(app.Metadata.Package, force, secret));
            _lastBackup = backup.CanRestoreApplication ? backup.LocalFile ?? destination : null;
            ShowMessage(removed.Summary + "\nSauvegarde : " + destination, StatusTone.Success);
            Journal.Add(StatusTone.Success, "Application supprimée : " + app.Name, "Sauvegarde : " + destination);
            _all = await service.ReadApplicationsAsync();
            ApplyFilter();
        });
    }

    private async Task RestoreBackupAsync()
    {
        var path = _lastBackup is not null && File.Exists(_lastBackup)
            ? _lastBackup
            : Prompts.PickFile("Réinstaller une sauvegarde", "Sauvegarde d’application (*.deb)|*.deb", BackupDirectory());
        if (path is null)
            return;
        await InstallFileAsync(path, "Réinstaller la sauvegarde");
    }

    private async Task InstallPackageAsync()
    {
        var path = Prompts.PickFile("Installer un paquet", "Paquet Debian (*.deb)|*.deb");
        if (path is null)
            return;
        await InstallFileAsync(path, "Installer ce paquet");
    }

    private async Task InstallFileAsync(string path, string label)
    {
        if (Session.Maintenance is not { } service)
            return;
        N9LocalPackage? package = null;
        if (!await RunAsync("Vérification du fichier sur le PC…", async () => package = await service.InspectLocalPackageAsync(path)))
            return;
        if (package!.IsRebuiltBackup || N9PackageMaintenancePolicy.IsProtectedPackage(package.Metadata))
        {
            ShowMessage(package.IsRebuiltBackup
                ? "Ce fichier est une sauvegarde reconstruite : Harmattan refuserait de l’installer. Rien n’a été modifié."
                : "Ce paquet remplacerait un composant protégé du système. Rien n’a été modifié.", StatusTone.Attention);
            return;
        }

        var summary = new ChangeSummary(
            label,
            $"{package.Metadata.Package} {package.Metadata.Version} ({package.Metadata.Architecture}) est vérifié et prêt à être installé.",
            ["Le paquet est copié sur le N9 par le câble, puis installé.", "Empreinte SHA-256 : " + package.Sha256],
            ChangeRisk.Moderate,
            "Harmattan contrôle aussi les dépendances et la provenance du paquet. Installez uniquement des fichiers de confiance.",
            "L’application se retire ensuite depuis cet écran.",
            "Installer");
        if (!Prompts.ConfirmChange(summary))
            return;
        using var password = new AdministratorPasswordScope(Prompts);
        await RunAsync("Installation sur le N9…", async () =>
        {
            var report = await password.RunAsync(secret => service.InstallLocalPackageAsync(package, secret));
            ShowMessage(report.Summary, StatusTone.Success);
            Journal.Add(StatusTone.Success, "Paquet installé : " + package.Metadata.Package, report.Summary);
            _all = await service.ReadApplicationsAsync();
            ApplyFilter();
        });
    }
}
