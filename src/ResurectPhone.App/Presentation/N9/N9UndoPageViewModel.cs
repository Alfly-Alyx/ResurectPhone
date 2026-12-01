using System.Collections.ObjectModel;
using System.IO;
using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.App.Presentation.N9;

public sealed record BackupItem(N9SettingsBackup Backup, string FunctionTitle)
{
    public string When => Backup.CreatedAt == DateTimeOffset.MinValue ? "Date inconnue" : Backup.CreatedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
    public string Label => Backup.Label;
}

/// <summary>"Revenir en arrière": every saved state that ResurectPhone can put back (rule 6).</summary>
public sealed class N9UndoPageViewModel : N9PageViewModel
{
    private BackupItem? _selected;

    public N9UndoPageViewModel(N9Session session, IUserPrompts prompts, ActivityJournal journal)
        : base("Revenir en arrière", "Chaque modification garde une sauvegarde. Choisissez celle à remettre sur le téléphone.",
            session, prompts, journal)
    {
        RefreshCommand = new AsyncRelayCommand(LoadAsync, () => CanAct);
        RestoreCommand = new AsyncRelayCommand(RestoreAsync, () => CanChange && Selected is not null);
        OpenApplicationBackupsCommand = new RelayCommand(() =>
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ResurectPhone", "N9", "Backups");
            Directory.CreateDirectory(directory);
            Prompts.OpenFolder(directory);
        });
    }

    public ObservableCollection<BackupItem> Backups { get; } = [];
    public AsyncRelayCommand RefreshCommand { get; }
    public AsyncRelayCommand RestoreCommand { get; }
    public RelayCommand OpenApplicationBackupsCommand { get; }
    public bool IsEmpty => Backups.Count == 0;

    public BackupItem? Selected
    {
        get => _selected;
        set
        {
            if (SetField(ref _selected, value))
                RestoreCommand.RaiseCanExecuteChanged();
        }
    }

    public override async Task OnShownAsync()
    {
        if (Session.IsReady && !IsBusy)
            await LoadAsync();
    }

    protected override void OnSessionStateChanged()
    {
        if (!Session.IsReady)
        {
            Backups.Clear();
            OnPropertyChanged(nameof(IsEmpty));
        }
        RaiseCommandStates();
    }

    protected override void RaiseCommandStates()
    {
        RefreshCommand.RaiseCanExecuteChanged();
        RestoreCommand.RaiseCanExecuteChanged();
    }

    private static string TitleOf(string featureId) =>
        N9Functions.Repairs.Concat(N9Functions.SystemFunctions).FirstOrDefault(function => function.Id == featureId)?.Title
        ?? (featureId == "n9.networks" ? "Wi-Fi et accès" : featureId);

    private async Task LoadAsync()
    {
        if (Session.Maintenance is not { } service)
            return;
        await RunAsync("Lecture de l’historique…", async () =>
        {
            var backups = await service.ReadSettingsBackupsAsync();
            Backups.Clear();
            foreach (var backup in backups.OrderByDescending(backup => backup.CreatedAt))
                Backups.Add(new BackupItem(backup, TitleOf(backup.FeatureId)));
            Selected = Backups.FirstOrDefault();
            OnPropertyChanged(nameof(IsEmpty));
            ShowMessage(Backups.Count == 0 ? "Aucune sauvegarde de réglages pour ce téléphone." : $"{Backups.Count} sauvegarde(s) disponible(s).", StatusTone.Neutral);
        });
    }

    private async Task RestoreAsync()
    {
        if (Session.Maintenance is not { } service || Selected is not { } item)
            return;
        var summary = new ChangeSummary(
            "Revenir en arrière : " + item.FunctionTitle,
            "ResurectPhone remet sur le N9 l’état sauvegardé le " + item.When + " (" + item.Label + ").",
            ["Les fichiers et paquets modifiés par cette opération reprennent leur état d’avant.",
             "La sauvegarde est retirée de la liste une fois restaurée."],
            ChangeRisk.Low,
            "La restauration n’agit que sur ce que ResurectPhone avait modifié lors de cette opération.",
            "Vous pourrez refaire la réparation ensuite.",
            "Restaurer");
        if (!Prompts.ConfirmChange(summary))
            return;
        using var password = new AdministratorPasswordScope(Prompts);
        string? result = null;
        var restored = await RunAsync("Restauration en cours sur le N9…", async () =>
        {
            var report = await password.RunAsync(secret => service.RestoreSettingsAsync(item.Backup.Path, secret));
            Journal.Add(StatusTone.Success, "Retour arrière : " + item.FunctionTitle, report.Summary);
            result = report.Summary;
        });
        if (!restored)
            return;
        await LoadAsync();
        ShowMessage(result + " L’état d’avant est remis sur le téléphone.", StatusTone.Success);
    }
}
