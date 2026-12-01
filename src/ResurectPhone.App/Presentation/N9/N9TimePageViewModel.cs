using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.App.Presentation.N9;

/// <summary>"Date et heure": the phone's clock against the PC, and automatic time through Wi-Fi.</summary>
public sealed class N9TimePageViewModel : N9PageViewModel
{
    private N9TimeState? _state;

    public N9TimePageViewModel(N9Session session, IUserPrompts prompts, ActivityJournal journal)
        : base("Date et heure", "L’heure fausse empêche les sites sécurisés et la boutique de fonctionner.", session, prompts, journal)
    {
        RefreshCommand = new AsyncRelayCommand(ReadAsync, () => CanAct);
        SetNowCommand = new AsyncRelayCommand(SetNowAsync, () => CanChange);
        EnableWifiCommand = new AsyncRelayCommand(() => SetWifiAsync(true), () => CanChange && _state is { WifiSyncInstalled: false });
        DisableWifiCommand = new AsyncRelayCommand(() => SetWifiAsync(false), () => CanChange && _state is { WifiSyncInstalled: true });
    }

    public AsyncRelayCommand RefreshCommand { get; }
    public AsyncRelayCommand SetNowCommand { get; }
    public AsyncRelayCommand EnableWifiCommand { get; }
    public AsyncRelayCommand DisableWifiCommand { get; }

    public bool HasState => _state is not null;

    public string ClockText => _state is not { } state ? string.Empty
        : state.IsOnTime
            ? $"À l’heure : {state.PhoneTime.ToLocalTime():dd/MM/yyyy HH:mm}"
            : $"Heure fausse : le N9 indique {state.PhoneTime.ToLocalTime():dd/MM/yyyy HH:mm} ({Describe(state.DifferenceWithPc)})";

    public StatusTone ClockTone => _state is not { } state ? StatusTone.Neutral : state.IsOnTime ? StatusTone.Success : StatusTone.Attention;

    public string WifiText => _state is not { } state ? string.Empty
        : !state.WifiSyncInstalled ? "Heure par Wi-Fi : désactivée. Sans carte SIM, rien ne remet le N9 à l’heure."
        : state.WifiSyncRunning ? "Heure par Wi-Fi : activée" + (string.IsNullOrWhiteSpace(state.LastWifiSync) ? "." : " — dernier contrôle : " + state.LastWifiSync)
        : "Heure par Wi-Fi : installée mais arrêtée. Redémarrez le N9.";

    public StatusTone WifiTone => _state is not { } state ? StatusTone.Neutral
        : state is { WifiSyncInstalled: true, WifiSyncRunning: true } ? StatusTone.Success : StatusTone.Attention;

    private static string Describe(TimeSpan difference)
    {
        var abs = difference.Duration();
        var text = abs.TotalDays >= 2 ? $"{abs.TotalDays:0} jours" : abs.TotalHours >= 2 ? $"{abs.TotalHours:0} heures" : $"{abs.TotalMinutes:0} minutes";
        return text + (difference < TimeSpan.Zero ? " de retard" : " d’avance");
    }

    public override async Task OnShownAsync()
    {
        if (NeedsReading && !IsBusy)
            await ReadAsync();
    }

    protected override void OnSessionStateChanged() => RaiseCommandStates();

    protected override void RaiseCommandStates()
    {
        RefreshCommand.RaiseCanExecuteChanged();
        SetNowCommand.RaiseCanExecuteChanged();
        EnableWifiCommand.RaiseCanExecuteChanged();
        DisableWifiCommand.RaiseCanExecuteChanged();
    }

    private void Show(N9TimeState state)
    {
        _state = state;
        MarkRead();
        OnPropertyChanged(nameof(HasState));
        OnPropertyChanged(nameof(ClockText));
        OnPropertyChanged(nameof(ClockTone));
        OnPropertyChanged(nameof(WifiText));
        OnPropertyChanged(nameof(WifiTone));
        RaiseCommandStates();
    }

    private async Task ReadAsync()
    {
        if (Session.Maintenance is not IN9TimeService time)
            return;
        await RunAsync("Lecture de l’heure du N9…", async () => Show(await time.ReadTimeAsync()));
    }

    private async Task SetNowAsync()
    {
        if (Session.Maintenance is not IN9TimeService time)
            return;
        var summary = new ChangeSummary("Mettre le N9 à l’heure", "L’heure du PC est envoyée au téléphone.",
            ["La date et l’heure du N9 prennent celles du PC.", "Le mode automatique (réseau mobile) reste actif."],
            ChangeRisk.Low, "Seule l’horloge change.", "Il suffit de régler l’heure dans les Paramètres du N9.", "Mettre à l’heure");
        if (!Prompts.ConfirmChange(summary))
            return;
        using var password = new AdministratorPasswordScope(Prompts);
        await RunAsync("Mise à l’heure…", async () =>
        {
            var report = await password.RunAsync(secret => time.SetClockFromPcAsync(secret));
            ReportChange(report.Summary, report.Detail);
            Show(await time.ReadTimeAsync());
            ShowMessage(report.Summary, StatusTone.Success);
        });
    }

    private async Task SetWifiAsync(bool enable)
    {
        if (Session.Maintenance is not IN9TimeService time)
            return;
        var summary = enable
            ? new ChangeSummary("Activer l’heure par Wi-Fi",
                "Le N9 se remettra à l’heure seul dès qu’il est connecté au Wi-Fi, en plus du réseau mobile.",
                ["Un petit service ResurectPhone est installé (paquet resurectphone-n9-time).",
                 "Toutes les 15 minutes, s’il est connecté au Wi-Fi, il demande l’heure à pool.ntp.org et corrige le N9 s’il dérive.",
                 "Une règle autorise ce service à régler l’horloge du téléphone."],
                ChangeRisk.Low, "Le service fonctionne sur le téléphone, sans accès depuis le réseau.",
                "« Désactiver l’heure par Wi-Fi » retire complètement le service.", "Activer")
            : new ChangeSummary("Désactiver l’heure par Wi-Fi", "Le service est retiré du N9.",
                ["Le paquet resurectphone-n9-time et sa règle sont retirés."],
                ChangeRisk.Low, "L’heure reste réglée par le réseau mobile, s’il y a une carte SIM.",
                "Vous pourrez le réactiver ici.", "Désactiver");
        if (!Prompts.ConfirmChange(summary))
            return;
        using var password = new AdministratorPasswordScope(Prompts);
        await RunAsync(summary.Title + "…", async () =>
        {
            var report = await password.RunAsync(secret => time.SetWifiTimeSyncAsync(enable, secret));
            ReportChange(report.Summary, report.Detail);
            Show(await time.ReadTimeAsync());
            ShowMessage(report.Summary, StatusTone.Success);
        });
    }
}
