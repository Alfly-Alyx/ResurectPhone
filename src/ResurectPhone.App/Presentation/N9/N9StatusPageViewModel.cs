using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.App.Presentation.N9;

/// <summary>One line of the phone's health table.</summary>
public sealed class N9HealthItem : ObservableObject
{
    private string _statusText = "Pas encore vérifié";
    private string _detail = string.Empty;
    private StatusTone _tone = StatusTone.Neutral;

    public N9HealthItem(N9Function function, Action<N9Function> open)
    {
        Function = function;
        OpenCommand = new RelayCommand(() => open(function));
    }

    public N9Function Function { get; }
    public string Title => Function.Title;
    public string Problem => Function.Problem;
    public string Glyph => Function.Glyph;
    public RelayCommand OpenCommand { get; }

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
        (Tone, StatusText) = Function.Id switch
        {
            "n9.internet" => report.BackupPath is not null
                ? (StatusTone.Success, "Correctif installé par ResurectPhone")
                : (StatusTone.Attention, "Correctif non installé : les sites https risquent de ne pas s’ouvrir"),
            "n9.dependencies" => report.Summary.Contains("bon état", StringComparison.Ordinal)
                ? (StatusTone.Success, "Aucune application Nokia ne bloque les installations")
                : (StatusTone.Attention, report.Summary),
            "n9.gps" or "n9.account" when report.Detail.Contains("supl.google.com", StringComparison.Ordinal) =>
                (StatusTone.Success, "Réglages ResurectPhone en place"),
            "n9.gps" when report.Detail.Contains("supl.nokia.com", StringComparison.Ordinal) =>
                (StatusTone.Attention, "Assistance GPS encore réglée sur le serveur Nokia fermé"),
            "n9.repositories" => report.CanApply
                ? (StatusTone.Neutral, "Miroirs accessibles : la réparation est possible")
                : (StatusTone.Attention, report.Summary),
            _ => (StatusTone.Neutral, report.Summary)
        };
    }

    public void Fail(string message)
    {
        Tone = StatusTone.Critical;
        StatusText = "Vérification impossible";
        Detail = message;
    }

    public void Reset()
    {
        Tone = StatusTone.Neutral;
        StatusText = "Pas encore vérifié";
        Detail = string.Empty;
    }
}

/// <summary>"État du téléphone": identity and a health table, read only.</summary>
public sealed class N9StatusPageViewModel : N9PageViewModel
{
    public N9StatusPageViewModel(N9Session session, IUserPrompts prompts, ActivityJournal journal, Action<N9Function> open)
        : base("État du téléphone", "Ce qui fonctionne et ce qui reste à réparer. La vérification lit le téléphone sans rien modifier.",
            session, prompts, journal)
    {
        Items = N9Functions.Repairs.Select(function => new N9HealthItem(function, open)).ToArray();
        CheckAllCommand = new AsyncRelayCommand(CheckAllAsync, () => CanAct);
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(N9Session.Device))
                OnPropertyChanged(nameof(Identity));
        };
    }

    public IReadOnlyList<N9HealthItem> Items { get; }
    public AsyncRelayCommand CheckAllCommand { get; }

    public IReadOnlyList<KeyValuePair<string, string>> Identity
    {
        get
        {
            if (Session.Device is not { } device)
                return [];
            return new[]
            {
                new KeyValuePair<string, string>("Modèle", device.ProductName),
                new("Type matériel", device.ProductCode),
                new("Code régional", device.SalesCode),
                new("Système", (device.SystemName + " " + device.SystemVersion).Trim()),
                new("Version", device.SystemBuild),
                new("Noyau", device.KernelVersion)
            }.Where(pair => !string.IsNullOrWhiteSpace(pair.Value)).ToArray();
        }
    }

    public override async Task OnShownAsync()
    {
        if (Session.IsReady && Items.All(item => item.StatusText == "Pas encore vérifié"))
            await CheckAllAsync();
    }

    protected override void OnSessionStateChanged()
    {
        if (!Session.IsReady)
            foreach (var item in Items)
                item.Reset();
        CheckAllCommand.RaiseCanExecuteChanged();
    }

    protected override void RaiseCommandStates() => CheckAllCommand.RaiseCanExecuteChanged();

    private async Task CheckAllAsync()
    {
        if (Session.Maintenance is not { } service)
            return;
        var failures = 0;
        await RunAsync("Lecture de l’état du téléphone…", async () =>
        {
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
        });
        ShowMessage(failures == 0
                ? "État lu à " + DateTime.Now.ToString("HH:mm") + ". Rien n’a été modifié sur le téléphone."
                : $"État lu à {DateTime.Now:HH:mm}, avec {failures} vérification(s) impossible(s). Rien n’a été modifié.",
            failures == 0 ? StatusTone.Success : StatusTone.Attention);
    }
}
