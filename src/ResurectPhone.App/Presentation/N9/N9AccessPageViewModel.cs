using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.App.Presentation.N9;

/// <summary>"Accès et sécurité": who can connect to the N9, and how. The sensitive settings live here only.</summary>
public sealed class N9AccessPageViewModel : N9PageViewModel
{
    private N9PasswordlessAccess? _passwordless;

    public N9AccessPageViewModel(N9Session session, IUserPrompts prompts, ActivityJournal journal)
        : base("Accès et sécurité", "Ce qui permet à ce PC de se connecter au N9, et comment le retirer.", session, prompts, journal)
    {
        DisablePasswordlessCommand = new AsyncRelayCommand(() => SetPasswordlessAsync(false),
            () => CanChange && _passwordless is not N9PasswordlessAccess.Disabled);
        CloseNetworkAccessCommand = new AsyncRelayCommand(() => SetPasswordlessAsync(true),
            () => CanChange && _passwordless == N9PasswordlessAccess.NetworkLegacy);
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(N9Session.HasPairing) or nameof(N9Session.State))
            {
                OnPropertyChanged(nameof(PairingText));
                OnPropertyChanged(nameof(HasPairing));
            }
        };
    }

    public AsyncRelayCommand DisablePasswordlessCommand { get; }
    public AsyncRelayCommand CloseNetworkAccessCommand { get; }
    public bool HasPairing => Session.HasPairing;

    public string PairingText => Session.HasPairing
        ? "Ce PC est autorisé : une clé qui lui est propre est enregistrée sur le N9, et l’identité du téléphone est vérifiée à chaque connexion."
        : "Ce PC n’est pas encore autorisé sur le N9. Rendez-vous dans « Brancher le téléphone ».";

    public string PasswordlessText => _passwordless switch
    {
        N9PasswordlessAccess.UsbOnly => "Activé, uniquement par le câble USB. Par Wi-Fi, une clé autorisée reste obligatoire.",
        N9PasswordlessAccess.NetworkLegacy => "Attention : l’ancien mode « USB et Wi-Fi » est actif. Tout appareil de votre réseau peut ouvrir une session sur le N9. Fermez-le ci-dessous.",
        N9PasswordlessAccess.Disabled => "Désactivé. Seuls les PC autorisés par une clé peuvent se connecter.",
        _ => Session.IsReady ? "Lecture…" : "Inconnu : connectez le N9 pour le lire."
    };

    public StatusTone PasswordlessTone => _passwordless switch
    {
        N9PasswordlessAccess.NetworkLegacy => StatusTone.Critical,
        N9PasswordlessAccess.UsbOnly => StatusTone.Attention,
        N9PasswordlessAccess.Disabled => StatusTone.Success,
        _ => StatusTone.Neutral
    };

    public override async Task OnShownAsync()
    {
        if (Session.Network is { } network && !IsBusy)
            await RunAsync("Lecture des accès du N9…", async () => SetPasswordless((await network.ReadNetworksAsync()).PasswordlessAccess));
    }

    protected override void OnSessionStateChanged()
    {
        if (!Session.IsReady)
            SetPasswordless(null);
        RaiseCommandStates();
    }

    protected override void RaiseCommandStates()
    {
        DisablePasswordlessCommand.RaiseCanExecuteChanged();
        CloseNetworkAccessCommand.RaiseCanExecuteChanged();
    }

    private void SetPasswordless(N9PasswordlessAccess? value)
    {
        _passwordless = value;
        OnPropertyChanged(nameof(PasswordlessText));
        OnPropertyChanged(nameof(PasswordlessTone));
        RaiseCommandStates();
    }

    private async Task SetPasswordlessAsync(bool usbOnly)
    {
        if (Session.Network is not { } network)
            return;
        var summary = usbOnly
            ? new ChangeSummary("Fermer l’accès par le réseau",
                "Le N9 n’acceptera plus de session sans mot de passe depuis le Wi-Fi.",
                ["La session sans mot de passe est limitée au câble USB.", "Les autres réseaux exigent une clé autorisée."],
                ChangeRisk.Low, "Cette opération réduit l’accès au téléphone.",
                "Une sauvegarde est créée sur le N9 ; « Revenir en arrière » remet l’état précédent.", "Fermer l’accès réseau")
            : new ChangeSummary("Désactiver l’accès sans mot de passe",
                "Le N9 n’acceptera plus aucune session sans mot de passe.",
                ["Le service ResurectPhone qui maintenait l’accès est arrêté.", "Le mot de passe du compte developer n’est plus vide.",
                 "Les PC déjà autorisés gardent leur clé."],
                ChangeRisk.Low, "SDK Connectivity redonnera un mot de passe temporaire à sa prochaine ouverture.",
                "Une sauvegarde est créée sur le N9 ; « Préparer l’accès USB » le réactive.", "Désactiver");
        if (!Prompts.ConfirmChange(summary))
            return;
        using var password = new AdministratorPasswordScope(Prompts);
        await RunAsync(summary.Title + "…", async () =>
        {
            var report = await password.RunAsync(secret => network.SetUsbPasswordlessAsync(usbOnly, secret));
            SetPasswordless((await network.ReadNetworksAsync()).PasswordlessAccess);
            ShowMessage(report.Summary, StatusTone.Success);
            Journal.Add(StatusTone.Success, summary.Title, report.Summary);
        });
    }
}
