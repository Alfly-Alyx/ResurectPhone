using System.Collections.ObjectModel;
using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.App.Presentation.N9;

/// <summary>"Réseaux Wi-Fi": the networks saved on the N9 and how it reconnects to them.</summary>
public sealed class N9WifiPageViewModel : N9PageViewModel
{
    private N9WifiProfile? _selected;
    private string _state = string.Empty;
    private string _visible = string.Empty;

    public N9WifiPageViewModel(N9Session session, IUserPrompts prompts, ActivityJournal journal)
        : base("Réseaux Wi-Fi", string.Empty, session, prompts, journal)
    {
        RefreshCommand = new AsyncRelayCommand(() => RefreshAsync(false), () => CanAct);
        ScanCommand = new AsyncRelayCommand(() => RefreshAsync(true), () => CanAct);
        ConnectCommand = new AsyncRelayCommand(() => ChangeAsync("Se connecter à ce réseau",
            ["Le N9 se connecte au réseau « {0} »."], ChangeRisk.Low,
            (network, id, _) => network.ConnectWifiAsync(id)), () => CanAct && Selected is not null);
        // One switch: on = the N9 reconnects by itself, even when ResurectPhone is closed (forced mode);
        // off = the N9 connects only when asked.
        ForceCommand = new AsyncRelayCommand(() => ChangeAsync("Activer la reconnexion automatique",
            ["Le N9 se reconnecte seul au réseau « {0} » dès qu’il est à portée ou que la connexion se perd, même quand ResurectPhone est fermé.",
             "Le mode avion et l’arrêt du Wi-Fi restent respectés."], ChangeRisk.Low,
            (network, id, secret) => network.SetWifiAutomaticAsync(id, true, true, secret)), () => CanChange && Selected is { } profile && !IsReconnecting(profile));
        ManualCommand = new AsyncRelayCommand(() => ChangeAsync("Désactiver la reconnexion automatique",
            ["Le N9 ne se connectera plus seul au réseau « {0} »."], ChangeRisk.Low,
            (network, id, secret) => network.SetWifiAutomaticAsync(id, false, false, secret)), () => CanChange && Selected is { } profile && IsReconnecting(profile));
        DisconnectCommand = new AsyncRelayCommand(() => ChangeAsync("Déconnecter",
            ["Le N9 se déconnecte du réseau « {0} »."], ChangeRisk.Low,
            (network, id, secret) => network.DisconnectWifiAsync(id, secret)), () => CanChange && Selected is not null);
    }

    public ObservableCollection<N9WifiProfile> Profiles { get; } = [];
    public AsyncRelayCommand RefreshCommand { get; }
    public AsyncRelayCommand ScanCommand { get; }
    public AsyncRelayCommand ConnectCommand { get; }
    public AsyncRelayCommand ForceCommand { get; }
    public AsyncRelayCommand ManualCommand { get; }
    public AsyncRelayCommand DisconnectCommand { get; }

    public N9WifiProfile? Selected
    {
        get => _selected;
        set
        {
            if (SetField(ref _selected, value))
            {
                OnPropertyChanged(nameof(ReconnectText));
                OnPropertyChanged(nameof(HasSelection));
                RaiseCommandStates();
            }
        }
    }

    public bool HasSelection => Selected is not null;

    public string ReconnectText => Selected is not { } profile ? string.Empty
        : IsReconnecting(profile) ? "Reconnexion automatique : activée" : "Reconnexion automatique : désactivée";

    private static bool IsReconnecting(N9WifiProfile profile) => profile.Forced || profile.Automatic == true;

    public string NetworkState
    {
        get => _state;
        private set => SetField(ref _state, value);
    }

    public string VisibleNetworks
    {
        get => _visible;
        private set => SetField(ref _visible, value);
    }

    public override async Task OnShownAsync()
    {
        if (Session.IsReady && Profiles.Count == 0 && !IsBusy)
            await RefreshAsync(false);
    }

    protected override void OnSessionStateChanged()
    {
        if (!Session.IsReady)
        {
            Profiles.Clear();
            NetworkState = string.Empty;
        }
        RaiseCommandStates();
    }

    protected override void RaiseCommandStates()
    {
        RefreshCommand.RaiseCanExecuteChanged();
        ScanCommand.RaiseCanExecuteChanged();
        ConnectCommand.RaiseCanExecuteChanged();
        ForceCommand.RaiseCanExecuteChanged();
        ManualCommand.RaiseCanExecuteChanged();
        DisconnectCommand.RaiseCanExecuteChanged();
    }

    private async Task RefreshAsync(bool scan)
    {
        if (Session.Network is not { } network)
            return;
        await RunAsync(scan ? "Recherche des réseaux à portée…" : "Lecture des réseaux…", () => ReadAsync(network, scan));
    }

    private async Task ReadAsync(IN9NetworkService network, bool scan)
    {
        var selectedId = Selected?.Id;
        var snapshot = await network.ReadNetworksAsync(scan);
        Profiles.Clear();
        foreach (var profile in snapshot.Profiles)
            Profiles.Add(profile);
        Selected = Profiles.FirstOrDefault(p => p.Id == selectedId) ?? Profiles.FirstOrDefault(p => p.Connected) ?? Profiles.FirstOrDefault();
        var state = $"Wi-Fi {(snapshot.RadioEnabled ? "allumé" : "éteint ou mode avion")} · adresse du N9 : {(string.IsNullOrWhiteSpace(snapshot.Address) ? "aucune" : snapshot.Address)}";
        if (snapshot.PowerSaving)
            state += "\nLe mode économie d’énergie du N9 peut retarder la connexion automatique.";
        if (snapshot.Profiles.Any(p => p.Forced))
            state += "\nReconnexion forcée : " + snapshot.ReconnectState switch
            {
                "connected" => "réseau connecté",
                "connecting" => "connexion en cours",
                "retrying" => "nouvel essai prévu",
                "radio-off" => "suspendue (Wi-Fi éteint)",
                "error" => "service réseau indisponible",
                "waiting" => "en attente du réseau",
                "disabled" => "désactivée",
                _ => "en attente du service"
            };
        NetworkState = state;
        if (scan)
            VisibleNetworks = snapshot.Available.Count == 0
                ? "Aucun réseau à portée signalé par le N9."
                : "À portée : " + string.Join(" · ", snapshot.Available.Select(p => p.Name));
    }

    private async Task ChangeAsync(string title, string[] changes, ChangeRisk risk,
        Func<IN9NetworkService, string, char[]?, Task<N9MaintenanceReport>> action)
    {
        if (Session.Network is not { } network || Selected is not { } profile)
            return;
        var summary = new ChangeSummary(title, "Réglage du Wi-Fi du N9.",
            changes.Select(change => string.Format(change, profile.Name)).ToArray(), risk,
            "Seul le réglage de ce réseau change.",
            "Vous pouvez remettre le réglage précédent depuis cet écran à tout moment.",
            title);
        if (!Prompts.ConfirmChange(summary))
            return;
        using var password = new AdministratorPasswordScope(Prompts);
        await RunAsync(title + "…", async () =>
        {
            var report = await password.RunAsync(secret => action(network, profile.Id, secret));
            await ReadAsync(network, false);
            ShowMessage(report.Summary, StatusTone.Success);
            Journal.Add(StatusTone.Success, "Wi-Fi : " + title + " (" + profile.Name + ")", report.Summary);
        });
    }
}
