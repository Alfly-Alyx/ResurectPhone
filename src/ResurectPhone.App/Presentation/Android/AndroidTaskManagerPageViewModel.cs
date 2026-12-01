using System.Collections.ObjectModel;
using System.Globalization;
using ResurectPhone.Core.Android;

namespace ResurectPhone.App.Presentation.Android;

/// <summary>"Gestionnaire des tâches" for Android, extracted from the former main window.</summary>
public sealed class AndroidTaskManagerPageViewModel : PageViewModel
{
    private readonly IAndroidTaskManagerService _service;
    private readonly IAndroidTaskManagerInteraction _interaction;
    private readonly ActivityJournal _journal;
    private string? _serial;
    private CancellationTokenSource? _monitor;
    private IReadOnlyList<AndroidProcessInfo> _latest = [];
    private bool _isMonitoring;
    private bool _isReleasing;
    private bool _isSearching;
    private string _filter = string.Empty;
    private string _phoneTitle = "Aucun téléphone Android";
    private string _phoneDetail = "Activez le débogage USB sur le téléphone, branchez-le, puis cliquez sur « Rechercher ».";
    private StatusTone _phoneTone = StatusTone.Neutral;
    private string _cpu = "—";
    private string _memory = "—";
    private string _available = "—";
    private string _count = "0";
    private string _lastRefresh = "Aucune mesure";

    public AndroidTaskManagerPageViewModel(IAndroidTaskManagerService service, IAndroidTaskManagerInteraction interaction, ActivityJournal journal)
        : base("Gestionnaire des tâches", "Les applications qui tournent sur le téléphone et ce qu’elles consomment, en temps réel et sans accès root.")
    {
        _service = service;
        _interaction = interaction;
        _journal = journal;
        SearchCommand = new AsyncRelayCommand(SearchAsync, () => !_isSearching && !_isReleasing);
        ToggleMonitoringCommand = new RelayCommand(ToggleMonitoring, () => _serial is not null && !_isSearching && !_isReleasing);
        ReleaseMemoryCommand = new AsyncRelayCommand(ReleaseMemoryAsync, () => _serial is not null && !_isSearching && !_isReleasing);
    }

    public ObservableCollection<AndroidProcessViewModel> Processes { get; } = [];
    public AsyncRelayCommand SearchCommand { get; }
    public RelayCommand ToggleMonitoringCommand { get; }
    public AsyncRelayCommand ReleaseMemoryCommand { get; }

    public string PhoneTitle { get => _phoneTitle; private set => SetField(ref _phoneTitle, value); }
    public string PhoneDetail { get => _phoneDetail; private set => SetField(ref _phoneDetail, value); }
    public StatusTone PhoneTone { get => _phoneTone; private set => SetField(ref _phoneTone, value); }
    public string CpuText { get => _cpu; private set => SetField(ref _cpu, value); }
    public string MemoryText { get => _memory; private set => SetField(ref _memory, value); }
    public string AvailableMemoryText { get => _available; private set => SetField(ref _available, value); }
    public string ProcessCountText { get => _count; private set => SetField(ref _count, value); }
    public string LastRefreshText { get => _lastRefresh; private set => SetField(ref _lastRefresh, value); }
    public string MonitoringButtonText => _isMonitoring ? "Arrêter le suivi" : "Suivre en temps réel";
    public string MemoryButtonText => _isReleasing ? "Libération…" : "Libérer la mémoire…";

    public string Filter
    {
        get => _filter;
        set
        {
            if (SetField(ref _filter, value))
                ApplyFilter();
        }
    }

    public override async Task OnShownAsync()
    {
        if (_serial is null && !_isSearching)
            await SearchAsync();
    }

    public override void OnHidden() => StopMonitoring();

    private void RaiseStates()
    {
        SearchCommand.RaiseCanExecuteChanged();
        ToggleMonitoringCommand.RaiseCanExecuteChanged();
        ReleaseMemoryCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(MonitoringButtonText));
        OnPropertyChanged(nameof(MemoryButtonText));
    }

    private void SetPhone(string title, string detail, StatusTone tone)
    {
        PhoneTitle = title;
        PhoneDetail = detail;
        PhoneTone = tone;
    }

    private async Task SearchAsync()
    {
        StopMonitoring();
        _isSearching = true;
        RaiseStates();
        SetPhone("Recherche du téléphone Android…", "Lecture seule par ADB.", StatusTone.Working);
        try
        {
            _serial = null;
            if (!_service.IsAdbAvailable)
            {
                SetPhone("Outil ADB introuvable", "Installez Android Platform Tools (ADB) sur ce PC, puis relancez la recherche.", StatusTone.Critical);
                return;
            }

            var devices = await _service.DiscoverDevicesAsync();
            var ready = devices.FirstOrDefault(device => device.IsReady);
            if (ready is null)
            {
                var unauthorised = devices.Any(device => device.State.Equals("unauthorized", StringComparison.OrdinalIgnoreCase));
                SetPhone(unauthorised ? "Autorisation à donner sur le téléphone" : "Aucun téléphone Android",
                    unauthorised
                        ? "Déverrouillez le téléphone et acceptez la demande « Autoriser le débogage USB »."
                        : "Activez le débogage USB (Paramètres › Options pour les développeurs), branchez le téléphone, puis cliquez sur « Rechercher ».",
                    StatusTone.Attention);
                return;
            }

            _serial = ready.Serial;
            var version = string.IsNullOrWhiteSpace(ready.ApiLevel) ? ready.AndroidVersion : $"{ready.AndroidVersion} (API {ready.ApiLevel})";
            SetPhone(ready.DisplayName, "Android " + version + ". Prêt : cliquez sur « Suivre en temps réel ».", StatusTone.Success);
        }
        catch (AndroidAdbException exception)
        {
            SetPhone("Connexion Android impossible", exception.Message, StatusTone.Critical);
        }
        catch (Exception)
        {
            SetPhone("Recherche interrompue", "ADB n’a pas répondu. Rebranchez le câble USB, puis réessayez.", StatusTone.Critical);
        }
        finally
        {
            _isSearching = false;
            RaiseStates();
        }
    }

    private void ToggleMonitoring()
    {
        if (_isMonitoring)
        {
            StopMonitoring();
            PhoneDetail = "Suivi arrêté. La dernière mesure reste affichée.";
            return;
        }
        if (_serial is null)
            return;
        var cancellation = new CancellationTokenSource();
        _monitor = cancellation;
        _isMonitoring = true;
        RaiseStates();
        PhoneDetail = "Première mesure… Le pourcentage du processeur apparaît à la deuxième.";
        _ = MonitorAsync(_serial, cancellation);
    }

    private async Task MonitorAsync(string serial, CancellationTokenSource cancellation)
    {
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                var snapshot = await _service.CaptureAsync(serial, cancellation.Token);
                if (_serial != serial)
                    return;
                ApplySnapshot(snapshot);
                await Task.Delay(TimeSpan.FromSeconds(1), cancellation.Token);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (AndroidAdbException exception)
        {
            PhoneDetail = exception.Message;
        }
        catch (Exception)
        {
            PhoneDetail = "Le suivi a été interrompu. Rebranchez le téléphone, puis réessayez.";
        }
        finally
        {
            if (ReferenceEquals(_monitor, cancellation))
            {
                _monitor = null;
                _isMonitoring = false;
                RaiseStates();
            }
            cancellation.Dispose();
        }
    }

    private void StopMonitoring()
    {
        var cancellation = _monitor;
        _monitor = null;
        cancellation?.Cancel();
        if (_isMonitoring)
        {
            _isMonitoring = false;
            RaiseStates();
        }
    }

    private async Task ReleaseMemoryAsync()
    {
        var serial = _serial;
        if (serial is null || !_interaction.ConfirmMemoryRelease())
            return;
        var resume = _isMonitoring;
        StopMonitoring();
        _isReleasing = true;
        RaiseStates();
        PhoneDetail = "Android ferme les applications en arrière-plan, puis ResurectPhone mesure le résultat…";
        try
        {
            var result = await _service.ReleaseMemoryAsync(serial);
            ApplySnapshot(result.Snapshot);
            PhoneDetail = result.ReleasedMemoryBytes > 0
                ? $"{FormatBytes(result.ReleasedMemoryBytes)} de mémoire vive récupérés."
                : "Android n’a pas libéré de mémoire supplémentaire : le système était déjà optimisé.";
            _journal.Add(StatusTone.Success, "Android : mémoire libérée", PhoneDetail);
        }
        catch (AndroidAdbException exception)
        {
            PhoneDetail = exception.Message;
        }
        catch (Exception)
        {
            PhoneDetail = "L’optimisation a été interrompue sans modifier les données du téléphone.";
        }
        finally
        {
            _isReleasing = false;
            RaiseStates();
            if (resume && _serial == serial)
                ToggleMonitoring();
        }
    }

    private void ApplySnapshot(AndroidProcessSnapshot snapshot)
    {
        _latest = snapshot.Processes;
        CpuText = snapshot.CpuUsagePercent is { } cpu ? cpu.ToString("0.0' %'", CultureInfo.CurrentCulture) : "Mesure…";
        MemoryText = snapshot.TotalMemoryBytes > 0 ? $"{FormatBytes(snapshot.UsedMemoryBytes)} / {FormatBytes(snapshot.TotalMemoryBytes)}" : "Indisponible";
        AvailableMemoryText = snapshot.TotalMemoryBytes > 0 ? FormatBytes(snapshot.AvailableMemoryBytes) : "Indisponible";
        ProcessCountText = snapshot.Processes.Count.ToString(CultureInfo.CurrentCulture);
        LastRefreshText = $"Mesuré à {snapshot.CapturedAt.ToLocalTime():HH:mm:ss}";
        if (!string.IsNullOrWhiteSpace(snapshot.Detail))
            PhoneDetail = snapshot.Detail;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var filter = Filter.Trim();
        var processes = filter.Length == 0 ? _latest : _latest.Where(process =>
            process.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase) ||
            process.User.Contains(filter, StringComparison.CurrentCultureIgnoreCase) ||
            process.CommandLine.Contains(filter, StringComparison.CurrentCultureIgnoreCase) ||
            process.ProcessId.ToString(CultureInfo.InvariantCulture).Contains(filter, StringComparison.Ordinal));
        Processes.Clear();
        foreach (var process in processes)
            Processes.Add(new(process));
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = ["o", "Ko", "Mo", "Go", "To"];
        var value = (double)Math.Max(0, bytes);
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return $"{value:0.#} {units[unit]}";
    }
}
