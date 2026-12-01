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
    public N9ConnectPageViewModel(N9Session session, IUserPrompts prompts, ActivityJournal journal)
        : base("Brancher le téléphone", "Quatre étapes pour que ce PC puisse lire et réparer votre Nokia N9.", session, prompts, journal)
    {
        session.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Steps));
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
