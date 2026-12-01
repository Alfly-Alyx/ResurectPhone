using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.App.Presentation.N9;

public enum StepState
{
    Todo,
    Current,
    Done
}

public sealed record WizardStep(int Number, string Title, string Text, StepState State)
{
    public bool IsDone => State == StepState.Done;
    public bool IsCurrent => State == StepState.Current;
}

/// <summary>"Brancher le téléphone": four steps to connect the N9, in plain words.</summary>
public sealed class N9ConnectPageViewModel : N9PageViewModel
{
    private readonly IN9FlashService? _flash;

    public N9ConnectPageViewModel(N9Session session, IUserPrompts prompts, ActivityJournal journal, IN9FlashService? flash = null)
        : base("Brancher le téléphone", string.Empty, session, prompts, journal)
    {
        _flash = flash;
        StageSourcesCommand = new AsyncRelayCommand(StageSourcesAsync, () => _flash is not null && !IsBusy);
        session.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Steps));
    }

    public bool CanStageSources => _flash is not null;
    public AsyncRelayCommand StageSourcesCommand { get; }

    /// <summary>
    /// After a reinstall, developer mode downloads from Nokia's closed servers. Copying a small
    /// package that points the phone to working mirrors lets it install again. Only a file is
    /// copied to the phone's storage: the user installs it on the phone.
    /// </summary>
    private async Task StageSourcesAsync()
    {
        if (_flash is not { } flash)
            return;
        string? path = null;
        await RunAsync("Copie sur le N9…", async () => path = await flash.StageMirrorSourcesPackageAsync());
        if (path is null && MessageTone != StatusTone.Critical)
            ShowMessage("Aucun N9 visible en stockage USB. Branchez-le et choisissez « Mode stockage de masse » sur le téléphone, puis recommencez.", StatusTone.Attention);
        else if (path is not null)
        {
            ShowMessage("Fichier copié : " + path + ". Suivez les étapes sur le téléphone.", StatusTone.Success);
            Journal.Add(StatusTone.Success, "Sources de téléchargement copiées sur le N9", path);
        }
    }

    public IReadOnlyList<WizardStep> Steps
    {
        get
        {
            var detected = Session.IsDetectedOnUsb || Session.IsReady;
            var authorised = Session.HasPairing && Session.State is not (N9LinkState.KeyRefused or N9LinkState.NeedsAuthorisation);
            var ready = Session.IsReady;
            StepState Of(bool done, bool previousDone) => done ? StepState.Done : previousDone ? StepState.Current : StepState.Todo;
            return
            [
                new(1, "Activer le mode développeur sur le N9",
                    "Sur le téléphone : Paramètres › Sécurité › Mode développeur. Une seule fois suffit. " +
                    "L’application « SDK Connectivity » apparaît alors sur le N9.",
                    detected ? StepState.Done : StepState.Current),
                new(2, "Brancher le câble USB",
                    "Reliez le N9 au PC. Quand le téléphone demande le mode de connexion, choisissez « Mode SDK ». " +
                    "ResurectPhone le détecte seul, sans rien modifier.",
                    Of(detected, true)),
                new(3, "Autoriser ce PC",
                    "Une seule fois : ResurectPhone ajoute une clé propre à ce PC sur le téléphone, après vous avoir montré ce qui change. " +
                    "Il vous demande parfois le mot de passe temporaire affiché par SDK Connectivity.",
                    Of(authorised && ready, detected)),
                new(4, "C’est prêt",
                    "Le téléphone est connecté. Ouvrez « État du téléphone » pour voir ce qui fonctionne, " +
                    "ou « Remise en service complète » pour tout réparer d’un coup.",
                    Of(ready, authorised && detected))
            ];
        }
    }
}
