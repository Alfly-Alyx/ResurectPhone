using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.App.Presentation.N9;

/// <summary>One tile of the phone's dashboard: a function, its state, and the action that fixes it.</summary>
public sealed class N9HealthItem : ObservableObject
{
    private string _statusText = "Pas encore vérifié";
    private string _detail = string.Empty;
    private StatusTone _tone = StatusTone.Neutral;
    private N9Health _health = N9Health.Unknown;

    public N9HealthItem(N9Function function, Action<N9Function> open, Func<N9HealthItem, Task> repair, Func<bool> canRepair)
    {
        Function = function;
        OpenCommand = new RelayCommand(() => open(function));
        RepairCommand = new AsyncRelayCommand(() => repair(this), () => NeedsRepair && canRepair());
    }

    public N9Function Function { get; }
    public string Title => Function.Title;
    public string Problem => Function.Problem;
    public string Glyph => Function.Glyph;
    public string ActionLabel => Function.ActionLabel;
    public RelayCommand OpenCommand { get; }
    public AsyncRelayCommand RepairCommand { get; }
    public bool NeedsRepair => Health == N9Health.NeedsRepair;

    public N9Health Health
    {
        get => _health;
        private set
        {
            if (SetField(ref _health, value))
            {
                OnPropertyChanged(nameof(NeedsRepair));
                RepairCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string StatusText
    {
        get => _statusText;
        set => SetField(ref _statusText, value);
    }

    public string Detail
    {
        get => _detail;
        set
        {
            if (SetField(ref _detail, value))
                OnPropertyChanged(nameof(HasDetail));
        }
    }

    public bool HasDetail => !string.IsNullOrWhiteSpace(Detail);

    public StatusTone Tone
    {
        get => _tone;
        set => SetField(ref _tone, value);
    }

    /// <summary>Turns a read-only diagnosis into a colour and a short sentence.</summary>
    public void Apply(N9MaintenanceReport report)
    {
        Detail = report.Detail;
        StatusText = report.Summary;
        Health = report.Health;
        Tone = report.Health switch
        {
            N9Health.Ok => StatusTone.Success,
            N9Health.NeedsRepair => StatusTone.Attention,
            _ => StatusTone.Neutral
        };
    }

    public void Fail(string message)
    {
        Health = N9Health.Unknown;
        Tone = StatusTone.Critical;
        StatusText = "Vérification impossible";
        Detail = message;
    }

    public void Reset()
    {
        Health = N9Health.Unknown;
        Tone = StatusTone.Neutral;
        StatusText = "Pas encore vérifié";
        Detail = string.Empty;
    }

    public void RaiseCanRepair() => RepairCommand.RaiseCanExecuteChanged();
}

/// <summary>
/// "État du téléphone": a dashboard read at a glance. One verdict at the top, then one tile per
/// function with its state and, when needed, the button that repairs it. Reading never changes the phone.
/// </summary>
public sealed class N9StatusPageViewModel : N9PageViewModel
{
    private string _verdict = string.Empty;
    private StatusTone _verdictTone = StatusTone.Neutral;
    private string _cellularText = "Pas encore vérifié";
    private string _cellularToDo = string.Empty;
    private StatusTone _cellularTone = StatusTone.Neutral;

    public N9StatusPageViewModel(N9Session session, IUserPrompts prompts, ActivityJournal journal, Action<N9Function> open)
        : base("État du téléphone", string.Empty, session, prompts, journal)
    {
        // Same order as the full renewal: each repair prepares the next one.
        Items = new[] { N9Functions.Repositories, N9Functions.Dependencies, N9Functions.Internet, N9Functions.Store, N9Functions.Gps, N9Functions.Account }
            .Select(function => new N9HealthItem(function, open, RepairOneAsync, () => CanChange))
            .ToArray();
        CheckAllCommand = new AsyncRelayCommand(CheckAllAsync, () => CanAct);
        RepairAllCommand = new AsyncRelayCommand(RepairAllAsync, () => CanChange && Items.Any(item => item.NeedsRepair));
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(N9Session.Device))
                OnPropertyChanged(nameof(Identity));
        };
    }

    public IReadOnlyList<N9HealthItem> Items { get; }
    public AsyncRelayCommand CheckAllCommand { get; }
    public AsyncRelayCommand RepairAllCommand { get; }

    public string Verdict { get => _verdict; private set { if (SetField(ref _verdict, value)) OnPropertyChanged(nameof(HasVerdict)); } }
    public StatusTone VerdictTone { get => _verdictTone; private set => SetField(ref _verdictTone, value); }
    public bool HasVerdict => !string.IsNullOrWhiteSpace(Verdict);
    public string CellularText { get => _cellularText; private set => SetField(ref _cellularText, value); }
    public string CellularToDo { get => _cellularToDo; private set => SetField(ref _cellularToDo, value); }
    public StatusTone CellularTone { get => _cellularTone; private set => SetField(ref _cellularTone, value); }

    /// <summary>The phone in one line: model, system, kernel.</summary>
    public string Identity => Session.Device is { } device
        ? $"{(device.ProductName.StartsWith("Nokia", StringComparison.OrdinalIgnoreCase) ? device.ProductName : "Nokia " + device.ProductName)} {device.ProductCode} · " +
          $"{device.SystemName} {device.SystemVersion} ({device.SystemBuild}) · noyau {device.KernelVersion}"
        : string.Empty;

    public override async Task OnShownAsync()
    {
        // Keep the last reading; read again only after a change made by ResurectPhone.
        if (NeedsReading && !IsBusy)
            await CheckAllAsync();
    }

    protected override void OnSessionStateChanged()
    {
        if (!Session.IsReady)
        {
            foreach (var item in Items)
                item.Reset();
            Verdict = string.Empty;
            MarkUnread();
        }
        RaiseCommandStates();
    }

    protected override void RaiseCommandStates()
    {
        CheckAllCommand.RaiseCanExecuteChanged();
        RepairAllCommand.RaiseCanExecuteChanged();
        foreach (var item in Items)
            item.RaiseCanRepair();
    }

    private async Task CheckAllAsync()
    {
        if (Session.Maintenance is not { } service)
            return;
        var failures = 0;
        await RunAsync("Lecture de l’état du téléphone…", async () => failures = await ReadAllAsync(service));
        if (failures > 0)
            ShowMessage($"{failures} vérification(s) impossible(s).", StatusTone.Attention);
    }

    private async Task<int> ReadAllAsync(IN9MaintenanceService service)
    {
        var failures = 0;
        foreach (var item in Items)
        {
            item.Tone = StatusTone.Working;
            item.StatusText = "Vérification…";
            try
            {
                item.Apply(await service.DiagnoseAsync(item.Function.Id));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failures++;
                item.Fail(exception.Message);
            }
        }
        if (service is IN9CellularService cellular)
        {
            try
            {
                var describer = new N9CellularPageViewModel(Session, Prompts, Journal);
                describer.Describe(await cellular.ReadCellularAsync());
                (CellularText, CellularToDo, CellularTone) = (describer.State, describer.ToDo, describer.Tone);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                (CellularText, CellularToDo, CellularTone) = ("Vérification impossible", exception.Message, StatusTone.Critical);
            }
        }
        UpdateVerdict();
        MarkRead();
        return failures;
    }

    private void UpdateVerdict()
    {
        var toFix = Items.Count(item => item.NeedsRepair);
        var ok = Items.Count(item => item.Health == N9Health.Ok);
        (Verdict, VerdictTone) = toFix == 0
            ? ($"Tout est en place : {ok} fonction(s) sur {Items.Count} vérifiées.", StatusTone.Success)
            : ($"{toFix} fonction(s) à réparer sur {Items.Count}.", StatusTone.Attention);
        RepairAllCommand.RaiseCanExecuteChanged();
    }

    private static string ActionIdOf(N9Function function) =>
        function.Kind == N9FunctionKind.Store ? "n9.alternative-stores" : function.Id;

    private Task RepairOneAsync(N9HealthItem item) => RepairAsync([item]);

    private Task RepairAllAsync() => RepairAsync(Items.Where(item => item.NeedsRepair).ToArray());

    private async Task RepairAsync(IReadOnlyList<N9HealthItem> items)
    {
        if (Session.Maintenance is not { } service || !Session.IsReadyByUsb || items.Count == 0)
            return;
        var summary = items.Count == 1
            ? items[0].Function.ToChangeSummary()
            : new ChangeSummary(
                "Réparer " + items.Count + " fonctions",
                "Dans cet ordre : " + string.Join(", ", items.Select(item => item.Title)) + ".",
                items.SelectMany(item => item.Function.Changes).Distinct().ToArray(),
                items.Max(item => item.Function.Risk),
                "Chaque réparation vérifie le téléphone avant d’agir. En cas d’échec, les suivantes ne sont pas lancées.",
                "Chaque réparation garde sa sauvegarde, à remettre depuis « Revenir en arrière ».",
                "Tout réparer");
        if (!Prompts.ConfirmChange(summary))
            return;
        using var password = new AdministratorPasswordScope(Prompts);
        var done = 0;
        await RunAsync("Réparation en cours. Gardez le câble branché.", async () =>
        {
            foreach (var item in items)
            {
                item.Tone = StatusTone.Working;
                item.StatusText = "Réparation…";
                var progress = new Progress<N9OperationProgress>(step => item.StatusText = step.Message);
                var report = await password.RunAsync(secret => service.ExecuteActionAsync(ActionIdOf(item.Function), progress, secret));
                ReportChange(item.Title, report.Summary +
                    (report.BackupPath is null ? string.Empty : "\nSauvegarde : " + report.BackupPath));
                done++;
            }
            await ReadAllAsync(service);
            ShowMessage(done == 1 ? "Réparation terminée." : $"{done} réparations terminées.", StatusTone.Success);
        });
        if (done < items.Count && Session.Maintenance is { } again)
        {
            using var suspension = Session.SuspendDiscovery();
            await ReadAllAsync(again);
        }
    }
}
