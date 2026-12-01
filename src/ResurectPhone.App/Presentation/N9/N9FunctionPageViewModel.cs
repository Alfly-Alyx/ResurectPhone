using System.Collections.ObjectModel;
using System.IO;
using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.App.Presentation.N9;

public sealed record N9Choice(string Id, string Title, string Description);

/// <summary>One repair, on its own screen: the problem, the check, the action, the way back.</summary>
public sealed class N9FunctionPageViewModel : N9PageViewModel
{
    private N9Choice? _selectedChoice;
    private string _diagnosis = string.Empty;
    private N9Health _health = N9Health.Unknown;
    private string _details = string.Empty;
    private double? _progress;
    private string? _localFolder;
    private N9SettingsBackup? _selectedBackup;
    private CancellationTokenSource? _cancellation;

    public N9FunctionPageViewModel(N9Function function, N9Session session, IUserPrompts prompts, ActivityJournal journal)
        : base(function.Title, function.Problem, session, prompts, journal)
    {
        Function = function;
        Choices = function.Kind switch
        {
            N9FunctionKind.Store =>
            [
                new("n9.alternative-stores", "MeeShop GUI 0.8 (recommandé)", "Boutique OpenRepos récente : navigation, installation et mises à jour."),
                new("n9.store.warehouse", "Warehouse 0.1.9", "Ancien client OpenRepos. Installe aussi le correctif Internet.")
            ],
            N9FunctionKind.DeveloperTools => N9Functions.DeveloperToolGroups.Select(group => new N9Choice(group.Id, group.Title, group.Description)).ToArray(),
            _ => []
        };
        _selectedChoice = Choices.FirstOrDefault();
        Shortcuts = (function.Shortcuts ?? []).Select(shortcut =>
            new ShortcutViewModel(shortcut.Label, new AsyncRelayCommand(() => LaunchAsync(shortcut.ApplicationId), () => CanAct))).ToArray();
        CheckCommand = new AsyncRelayCommand(CheckAsync, () => CanAct);
        ApplyCommand = new AsyncRelayCommand(ApplyAsync, () => CanChange && (Choices.Count == 0 || SelectedChoice is not null));
        CancelCommand = new RelayCommand(() => _cancellation?.Cancel(), () => _cancellation is not null);
        RestoreCommand = new AsyncRelayCommand(RestoreAsync, () => CanChange && SelectedBackup is not null);
        OpenFolderCommand = new RelayCommand(() => Prompts.OpenFolder(_localFolder!), () => _localFolder is not null);
        ExportCommand = new RelayCommand(Export, () => !string.IsNullOrWhiteSpace(Details));
    }

    public N9Function Function { get; }
    public string Glyph => Function.Glyph;
    public string Description => Function.Description;
    public string Tested => Function.Tested;
    public string RiskLabel => ChangeSummary.RiskLabel(Function.Risk);
    public string RiskText => Function.RiskText;
    public string Rollback => Function.Rollback;
    public IReadOnlyList<string> Changes => Function.Changes;
    public string ActionLabel => Function.ActionLabel;
    public StatusTone RiskTone => Function.Risk switch
    {
        ChangeRisk.None or ChangeRisk.Low => StatusTone.Success,
        ChangeRisk.Moderate => StatusTone.Attention,
        _ => StatusTone.Critical
    };

    public IReadOnlyList<N9Choice> Choices { get; }
    public bool HasChoices => Choices.Count > 0;
    public string ChoiceLabel => Function.Kind == N9FunctionKind.Store ? "Boutique à installer" : "Ensemble d’outils";
    public IReadOnlyList<ShortcutViewModel> Shortcuts { get; }
    public bool HasShortcuts => Shortcuts.Count > 0;
    public ObservableCollection<N9SettingsBackup> Backups { get; } = [];
    public bool HasBackups => Backups.Count > 0;
    public bool HasBackupSupport => Function.BackupFeatureIds is { Count: > 0 };

    public AsyncRelayCommand CheckCommand { get; }
    public AsyncRelayCommand ApplyCommand { get; }
    public RelayCommand CancelCommand { get; }
    public AsyncRelayCommand RestoreCommand { get; }
    public RelayCommand OpenFolderCommand { get; }
    public RelayCommand ExportCommand { get; }

    public N9Choice? SelectedChoice
    {
        get => _selectedChoice;
        set
        {
            if (SetField(ref _selectedChoice, value))
            {
                ApplyCommand.RaiseCanExecuteChanged();
                if (Function.Kind == N9FunctionKind.DeveloperTools)
                    Diagnosis = string.Empty;
            }
        }
    }

    public N9SettingsBackup? SelectedBackup
    {
        get => _selectedBackup;
        set
        {
            if (SetField(ref _selectedBackup, value))
                RestoreCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>Short result of the last check, in plain words.</summary>
    public string Diagnosis
    {
        get => _diagnosis;
        private set
        {
            if (SetField(ref _diagnosis, value))
                OnPropertyChanged(nameof(HasDiagnosis));
        }
    }

    public bool HasDiagnosis => !string.IsNullOrWhiteSpace(Diagnosis);

    /// <summary>What the last read found: working, to repair, or unknown.</summary>
    public N9Health Health
    {
        get => _health;
        private set
        {
            if (SetField(ref _health, value))
            {
                OnPropertyChanged(nameof(StateTone));
                OnPropertyChanged(nameof(ToDo));
                OnPropertyChanged(nameof(IsOk));
            }
        }
    }

    /// <summary>The function already works: its action stays available but is no longer the main button.</summary>
    public bool IsOk => Health == N9Health.Ok;

    public StatusTone StateTone => Health switch
    {
        N9Health.Ok => StatusTone.Success,
        N9Health.NeedsRepair => StatusTone.Attention,
        _ => StatusTone.Neutral
    };

    /// <summary>The action to take for this function, in plain words.</summary>
    public string ToDo => Health switch
    {
        N9Health.Ok => "Rien à faire : cette fonction est en place.",
        N9Health.NeedsRepair => "À faire : « " + ActionLabel + " ».",
        _ => string.Empty
    };

    private void ApplyReading(N9MaintenanceReport report)
    {
        Diagnosis = report.Summary;
        Details = report.Detail;
        Health = report.Health;
        MarkRead();
    }

    /// <summary>Technical details, folded by default.</summary>
    public string Details
    {
        get => _details;
        private set
        {
            if (SetField(ref _details, value))
            {
                OnPropertyChanged(nameof(HasDetails));
                ExportCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasDetails => !string.IsNullOrWhiteSpace(Details);

    public double? Progress
    {
        get => _progress;
        private set
        {
            if (SetField(ref _progress, value))
            {
                OnPropertyChanged(nameof(ProgressValue));
                OnPropertyChanged(nameof(IsProgressIndeterminate));
            }
        }
    }

    public double ProgressValue => Progress ?? 0;
    public bool IsProgressIndeterminate => Progress is null;
    public bool CanCancel => _cancellation is not null;

    public override async Task OnShownAsync()
    {
        if (NeedsReading && !IsBusy)
            await CheckAsync();
        else
            await ReloadBackupsAsync();
    }

    protected override void OnSessionStateChanged() => RaiseCommandStates();

    protected override void RaiseCommandStates()
    {
        CheckCommand.RaiseCanExecuteChanged();
        ApplyCommand.RaiseCanExecuteChanged();
        RestoreCommand.RaiseCanExecuteChanged();
        foreach (var shortcut in Shortcuts)
            shortcut.Command.RaiseCanExecuteChanged();
    }

    private string DiagnosisId => Function.Kind switch
    {
        N9FunctionKind.DeveloperTools => SelectedChoice?.Id ?? N9Functions.DeveloperToolGroups[0].Id,
        N9FunctionKind.Store => "n9.alternative-stores",
        _ => Function.Id
    };

    private async Task CheckAsync()
    {
        if (Session.Maintenance is not { } service)
            return;
        await RunAsync("Lecture du téléphone…", async () =>
        {
            ApplyReading(await service.DiagnoseAsync(DiagnosisId));
        });
        await ReloadBackupsAsync();
    }

    private async Task ApplyAsync()
    {
        if (Session.Maintenance is not { } service || !Session.IsReadyByUsb)
            return;
        var title = Function.Kind == N9FunctionKind.Store || Function.Kind == N9FunctionKind.DeveloperTools
            ? Function.ActionLabel + " : " + SelectedChoice?.Title
            : Function.ActionLabel;
        if (!Prompts.ConfirmChange(Function.ToChangeSummary(Function.ActionLabel) with { Title = title }))
            return;

        using var password = new AdministratorPasswordScope(Prompts);
        var progress = new Progress<N9OperationProgress>(step =>
        {
            ShowMessage(step.Message, StatusTone.Working);
            Progress = step.Percent;
        });
        var succeeded = await RunAsync("Opération en cours sur le N9. Gardez le câble branché.", async () =>
        {
            N9MaintenanceReport report;
            if (Function.Kind == N9FunctionKind.Kernel && Session.Kernel is { } kernel)
            {
                _cancellation = new CancellationTokenSource();
                OnPropertyChanged(nameof(CanCancel));
                CancelCommand.RaiseCanExecuteChanged();
                var prepared = await password.RunAsync(secret => kernel.PrepareKernelAsync(progress, secret, _cancellation.Token));
                _localFolder = prepared.Directory;
                OpenFolderCommand.RaiseCanExecuteChanged();
                report = new N9MaintenanceReport("Noyau préparé et sauvegarde vérifiée",
                    "Sur le PC : " + prepared.Directory + "\nSur le N9 : " + prepared.RemoteDirectory +
                    "\nSauvegarde du noyau : " + prepared.BackupImage + "\nSHA-256 : " + prepared.BackupSha256 +
                    "\nLe noyau actif reste " + prepared.OriginalKernel + ". Aucun flashage n’a été effectué.");
            }
            else
            {
                var actionId = Function.Kind is N9FunctionKind.Store or N9FunctionKind.DeveloperTools
                    ? SelectedChoice!.Id
                    : Function.Id;
                report = await password.RunAsync(secret => service.ExecuteActionAsync(actionId, progress, secret));
            }
            if (report.LocalFile is not null)
            {
                _localFolder = Path.GetDirectoryName(report.LocalFile);
                OpenFolderCommand.RaiseCanExecuteChanged();
            }
            Diagnosis = report.Summary;
            Details = report.Detail;
            ShowMessage("Terminé : " + report.Summary, StatusTone.Success);
            ReportChange(title, report.Summary + (report.BackupPath is null ? string.Empty : "\nSauvegarde : " + report.BackupPath));
        });
        _cancellation?.Dispose();
        _cancellation = null;
        Progress = null;
        OnPropertyChanged(nameof(CanCancel));
        CancelCommand.RaiseCanExecuteChanged();
        if (!succeeded && password.WasCancelled)
            ShowMessage("Opération annulée : mot de passe administrateur non saisi.", StatusTone.Neutral);
        if (succeeded)
            await RereadAsync();
        await ReloadBackupsAsync();
    }

    /// <summary>Reads the phone again after a change, keeping the result message on screen.</summary>
    private async Task RereadAsync()
    {
        if (Session.Maintenance is not { } service || Function.Kind == N9FunctionKind.Kernel)
            return;
        try
        {
            using var suspension = Session.SuspendDiscovery();
            ApplyReading(await service.DiagnoseAsync(DiagnosisId));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Health = N9Health.Unknown;
        }
    }

    private async Task RestoreAsync()
    {
        if (Session.Maintenance is not { } service || SelectedBackup is not { } backup)
            return;
        var summary = new ChangeSummary(
            "Revenir à des réglages sauvegardés",
            "ResurectPhone remet sur le N9 les fichiers et paquets sauvegardés le " + backup.DisplayName + ".",
            ["Les réglages modifiés par cette opération reprennent leur état d’avant.", "La sauvegarde est retirée de l’historique une fois restaurée."],
            ChangeRisk.Low,
            "La restauration n’agit que sur ce que ResurectPhone avait modifié.",
            "Vous pourrez relancer la réparation ensuite.",
            "Restaurer");
        if (!Prompts.ConfirmChange(summary))
            return;
        using var password = new AdministratorPasswordScope(Prompts);
        await RunAsync("Restauration en cours sur le N9…", async () =>
        {
            var report = await password.RunAsync(secret => service.RestoreSettingsAsync(backup.Path, secret));
            Diagnosis = report.Summary;
            Details = report.Detail;
            ShowMessage(report.Summary, StatusTone.Success);
            ReportChange(Function.Title + " : réglages restaurés", backup.Path);
        });
        await ReloadBackupsAsync();
    }

    private async Task LaunchAsync(string applicationId)
    {
        if (Session.Maintenance is not { } service)
            return;
        if (applicationId == "store")
            applicationId = SelectedChoice?.Id == "n9.store.warehouse" ? "warehouse" : "meeshop";
        await RunAsync("Ouverture de l’application sur le N9…", async () =>
        {
            var report = await service.LaunchApplicationAsync(applicationId);
            ShowMessage(report.Summary, StatusTone.Success);
        });
    }

    private async Task ReloadBackupsAsync()
    {
        if (Session.Maintenance is not { } service || Function.BackupFeatureIds is not { Count: > 0 } ids)
            return;
        try
        {
            var backups = await service.ReadSettingsBackupsAsync();
            Backups.Clear();
            foreach (var backup in backups.Where(backup => ids.Contains(backup.FeatureId)))
                Backups.Add(backup);
            SelectedBackup = Backups.FirstOrDefault();
            OnPropertyChanged(nameof(HasBackups));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Details += "\nHistorique local indisponible : " + exception.Message;
        }
    }

    private void Export()
    {
        var path = Prompts.PickSaveFile("Enregistrer les détails", "Rapport texte (*.txt)|*.txt", Function.Id + "-rapport.txt");
        if (path is null)
            return;
        try
        {
            File.WriteAllText(path, DateTimeOffset.Now + "\n" + Function.Title + "\n" + Diagnosis + "\n\n" + Details);
            ShowMessage("Détails enregistrés dans " + path, StatusTone.Success);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowMessage(exception.Message, StatusTone.Critical);
        }
    }
}

public sealed record ShortcutViewModel(string Label, AsyncRelayCommand Command);
