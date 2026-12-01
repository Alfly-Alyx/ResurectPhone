using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.App.Presentation.N9;

/// <summary>"Appels et SMS": SIM card and mobile network, read only, with what to do when they do not work.</summary>
public sealed class N9CellularPageViewModel : N9PageViewModel
{
    private string _state = string.Empty;
    private string _details = string.Empty;
    private string _toDo = string.Empty;
    private StatusTone _tone = StatusTone.Neutral;

    public N9CellularPageViewModel(N9Session session, IUserPrompts prompts, ActivityJournal journal)
        : base("Appels et SMS", string.Empty, session, prompts, journal)
    {
        RefreshCommand = new AsyncRelayCommand(ReadAsync, () => CanAct);
    }

    public AsyncRelayCommand RefreshCommand { get; }
    public string State { get => _state; private set { if (SetField(ref _state, value)) OnPropertyChanged(nameof(HasState)); } }
    public string Details { get => _details; private set => SetField(ref _details, value); }
    public string ToDo { get => _toDo; private set => SetField(ref _toDo, value); }
    public StatusTone Tone { get => _tone; private set => SetField(ref _tone, value); }
    public bool HasState => !string.IsNullOrWhiteSpace(State);

    public override async Task OnShownAsync()
    {
        if (Session.IsReady && !IsBusy)
            await ReadAsync();
    }

    protected override void OnSessionStateChanged() => RefreshCommand.RaiseCanExecuteChanged();
    protected override void RaiseCommandStates() => RefreshCommand.RaiseCanExecuteChanged();

    private async Task ReadAsync()
    {
        if (Session.Maintenance is not IN9CellularService cellular)
            return;
        await RunAsync("Lecture de la carte SIM et du réseau mobile…", async () => Describe(await cellular.ReadCellularAsync()));
    }

    internal void Describe(N9CellularState state)
    {
        Details = $"Carte SIM : {state.SimStatus} · Réseau : {state.Registration} · Opérateur : {(state.OperatorName.Length == 0 ? "aucun" : state.OperatorName)} · " +
            $"Signal : {state.SignalPercent} % · Technologie : {state.Technology}";
        if (!state.HasSim)
        {
            (State, Tone, ToDo) = ("Aucune carte SIM détectée", StatusTone.Attention,
                "À faire : éteignez le N9, insérez une carte SIM, puis rallumez-le. Sans carte SIM, ni appels ni SMS.");
        }
        else if (!state.SimReady)
        {
            (State, Tone, ToDo) = ("Carte SIM présente mais pas prête (" + state.SimStatus + ")", StatusTone.Attention,
                "À faire : déverrouillez la carte avec son code PIN sur le téléphone. Si elle reste refusée, vérifiez qu’elle est active auprès de l’opérateur.");
        }
        else if (!state.IsRegistered)
        {
            (State, Tone, ToDo) = ("Pas de réseau mobile", StatusTone.Attention,
                "À faire : vérifiez que le mode avion est coupé et que vous êtes dans une zone couverte. Le N9 ne fonctionne qu’en 2G et 3G : si votre opérateur a arrêté ces réseaux, appels et SMS ne sont plus possibles.");
        }
        else
        {
            (State, Tone, ToDo) = ($"Réseau {(state.OperatorName.Length == 0 ? "mobile" : state.OperatorName)}, signal {state.SignalPercent} %", StatusTone.Success,
                "Rien à faire : appels et SMS fonctionnent sans les services Nokia disparus.");
        }
    }
}
