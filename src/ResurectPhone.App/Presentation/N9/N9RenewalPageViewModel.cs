using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.App.Presentation.N9;

public sealed class RenewalStep : ObservableObject
{
    private bool _isSelected = true;
    private StatusTone _tone = StatusTone.Neutral;
    private string _statusText = "À faire";

    public RenewalStep(N9Function function, string actionId)
    {
        Function = function;
        ActionId = actionId;
    }

    public N9Function Function { get; }
    public string ActionId { get; }
    public string Title => Function.Title;
    public string Description => Function.Description;
    public string Glyph => Function.Glyph;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }

    public StatusTone Tone
    {
        get => _tone;
        set => SetField(ref _tone, value);
    }

    public string StatusText
    {
        get => _statusText;
        set => SetField(ref _statusText, value);
    }
}

/// <summary>
/// "Remise en service complète": the repairs in the right order, after one summary of every
/// change. Stops at the first failure and keeps the backups of the steps already done.
/// </summary>
public sealed class N9RenewalPageViewModel : N9PageViewModel
{
    public N9RenewalPageViewModel(N9Session session, IUserPrompts prompts, ActivityJournal journal)
        : base("Remise en service complète",
            "Toutes les réparations utiles, dans le bon ordre, après une seule confirmation.",
            session, prompts, journal)
    {
        Steps =
        [
            new(N9Functions.Repositories, "n9.repositories"),
            new(N9Functions.Dependencies, "n9.dependencies"),
            new(N9Functions.Internet, "n9.internet"),
            new(N9Functions.Store, "n9.alternative-stores"),
            new(N9Functions.Gps, "n9.gps")
        ];
        StartCommand = new AsyncRelayCommand(StartAsync, () => CanChange && Steps.Any(step => step.IsSelected));
        foreach (var step in Steps)
            step.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(RenewalStep.IsSelected))
                    StartCommand.RaiseCanExecuteChanged();
            };
    }

    public IReadOnlyList<RenewalStep> Steps { get; }
    public AsyncRelayCommand StartCommand { get; }

    public string Notice =>
        "Chaque étape a été essayée séparément sur un N9. L’enchaînement complet n’a pas encore été essayé d’un seul tenant. " +
        "Comptez une dizaine de minutes, câble branché et batterie chargée.";

    protected override void OnSessionStateChanged() => StartCommand.RaiseCanExecuteChanged();
    protected override void RaiseCommandStates() => StartCommand.RaiseCanExecuteChanged();

    private async Task StartAsync()
    {
        if (Session.Maintenance is not { } service || !Session.IsReadyByUsb)
            return;
        var selected = Steps.Where(step => step.IsSelected).ToArray();
        var summary = new ChangeSummary(
            "Remise en service complète",
            "ResurectPhone va enchaîner " + selected.Length + " réparation(s) sur le N9, dans cet ordre : " +
                string.Join(", ", selected.Select(step => step.Title)) + ".",
            selected.SelectMany(step => step.Function.Changes).Distinct().ToArray(),
            selected.Max(step => step.Function.Risk),
            "Chaque étape vérifie le téléphone avant d’agir. En cas d’échec, l’enchaînement s’arrête et les étapes déjà faites restent en place.",
            "Chaque étape garde sa sauvegarde. « Revenir en arrière » liste tout ce qui peut être restauré, même après avoir fermé ResurectPhone.",
            "Tout réparer");
        if (!Prompts.ConfirmChange(summary))
        {
            ShowMessage("Remise en service annulée. Rien n’a été modifié sur le téléphone.", StatusTone.Neutral);
            return;
        }

        foreach (var step in Steps)
        {
            step.Tone = StatusTone.Neutral;
            step.StatusText = step.IsSelected ? "En attente" : "Non demandé";
        }

        using var password = new AdministratorPasswordScope(Prompts);
        var done = 0;
        RenewalStep? current = null;
        Journal.Add(StatusTone.Working, "Remise en service complète : début", string.Join(", ", selected.Select(step => step.Title)));
        var succeeded = await RunAsync("Remise en service en cours. Gardez le câble branché.", async () =>
        {
            foreach (var step in selected)
            {
                current = step;
                step.Tone = StatusTone.Working;
                step.StatusText = "En cours…";
                ShowMessage($"Étape {done + 1} sur {selected.Length} : {step.Title}…", StatusTone.Working);
                var progress = new Progress<N9OperationProgress>(update => step.StatusText = update.Message);

                if (step.ActionId == "n9.dependencies")
                {
                    var check = await service.DiagnoseAsync("n9.dependencies");
                    if (!check.CanApply)
                    {
                        step.Tone = StatusTone.Success;
                        step.StatusText = check.Summary;
                        done++;
                        continue;
                    }
                }

                // The store installs MeeShop directly: sources and dependencies were handled just before.
                var report = step.ActionId == "n9.alternative-stores" && selected.Any(s => s.ActionId == "n9.repositories")
                    ? await password.RunAsync(secret => service.ApplyAsync(step.ActionId, secret))
                    : await password.RunAsync(secret => service.ExecuteActionAsync(step.ActionId, progress, secret));
                step.Tone = StatusTone.Success;
                step.StatusText = "Fait : " + report.Summary;
                Journal.Add(StatusTone.Success, step.Title, report.Summary +
                    (report.BackupPath is null ? string.Empty : "\nSauvegarde : " + report.BackupPath));
                done++;
            }
        });

        if (succeeded)
        {
            ShowMessage("Remise en service terminée. Relancez les applications ouvertes sur le N9, puis vérifiez « État du téléphone ».", StatusTone.Success);
            Journal.Add(StatusTone.Success, "Remise en service complète : terminée", $"{done} étape(s) réalisée(s).");
            return;
        }

        if (current is not null)
        {
            current.Tone = StatusTone.Critical;
            current.StatusText = "Non terminé";
        }
        foreach (var step in selected.SkipWhile(step => step != current).Skip(1))
            step.StatusText = "Non lancé";
        ShowMessage(password.WasCancelled
                ? "Remise en service arrêtée : le mot de passe administrateur n’a pas été saisi."
                : Message + $"\n\n{done} étape(s) sur {selected.Length} terminée(s). Les suivantes n’ont pas été lancées.",
            password.WasCancelled ? StatusTone.Attention : StatusTone.Critical);
    }
}
