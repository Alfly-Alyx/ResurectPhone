using ResurectPhone.Core.Devices;
using ResurectPhone.Core.Discovery;
using ResurectPhone.Core.NokiaN9;
using ResurectPhone.Infrastructure.Windows.NokiaN9;

namespace ResurectPhone.App.Presentation.N9;

/// <summary>
/// The link between this PC and the Nokia N9, shared by every N9 screen.
/// Rule 1 of docs/OBJECTIFS.md: automatic detection only reads. It may reconnect with a key
/// that the user already authorised, but it never pairs, copies a file or runs a script.
/// Every change starts from a command that the user clicked, after a summary.
/// </summary>
public sealed class N9Session : ObservableObject
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    private readonly IPhoneDiscoveryService _discovery;
    private readonly IN9ConnectionService _connection;
    private readonly IN9PairingInteraction _interaction;
    private readonly ActivityJournal _journal;
    private N9LinkState _state = N9LinkState.NotConnected;
    private string _connectionTitle = "Aucun Nokia N9 branché";
    private string _connectionDetail = "Branchez le N9 avec son câble USB et choisissez « Mode SDK » sur le téléphone. ResurectPhone le détecte sans rien modifier.";
    private N9DeviceDetails? _device;
    private bool _isConnecting;
    private bool _isAutoDiscovering;
    private bool _isDetectedOnUsb;
    private bool _announced;
    private int _suspensions;
    private DateTime _lastAutomaticAttemptUtc = DateTime.MinValue;

    public N9Session(
        IPhoneDiscoveryService discovery,
        IN9ConnectionService connection,
        IN9PairingInteraction interaction,
        ActivityJournal journal)
    {
        _discovery = discovery;
        _connection = connection;
        _interaction = interaction;
        _journal = journal;
        ConnectN9Command = new AsyncRelayCommand(() => ConnectN9Async(false), () => !IsConnectingN9);
        ConnectN9WifiCommand = new AsyncRelayCommand(() => ConnectN9WifiAsync(), () => !IsConnectingN9);
        PrepareN9UsbCommand = new AsyncRelayCommand(PrepareN9UsbAsync, () => !IsConnectingN9);
        ForgetN9PairingCommand = new RelayCommand(ForgetN9Pairing, () => HasPairing && !IsConnectingN9);
    }

    /// <summary>Raised the first time a N9 appears on the USB cable, so that the window can show it.</summary>
    public event EventHandler? N9Detected;

    /// <summary>Raised when the phone becomes ready or stops being ready.</summary>
    public event EventHandler? ReadinessChanged;

    public AsyncRelayCommand ConnectN9Command { get; }
    public AsyncRelayCommand ConnectN9WifiCommand { get; }
    public AsyncRelayCommand PrepareN9UsbCommand { get; }
    public RelayCommand ForgetN9PairingCommand { get; }

    public N9LinkState State
    {
        get => _state;
        private set
        {
            var wasReady = IsReady;
            if (!SetField(ref _state, value))
                return;
            OnPropertyChanged(nameof(IsReady));
            OnPropertyChanged(nameof(IsReadyByUsb));
            OnPropertyChanged(nameof(IsReadyByWifi));
            OnPropertyChanged(nameof(Tone));
            OnPropertyChanged(nameof(PrimaryActionText));
            OnPropertyChanged(nameof(HasPrimaryAction));
            OnPropertyChanged(nameof(ShortStatus));
            if (wasReady != IsReady)
                ReadinessChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public string ConnectionTitle
    {
        get => _connectionTitle;
        private set => SetField(ref _connectionTitle, value);
    }

    public string ConnectionDetail
    {
        get => _connectionDetail;
        private set => SetField(ref _connectionDetail, value);
    }

    public bool IsConnectingN9
    {
        get => _isConnecting;
        private set
        {
            if (!SetField(ref _isConnecting, value))
                return;
            OnPropertyChanged(nameof(Tone));
            ConnectN9Command.RaiseCanExecuteChanged();
            ConnectN9WifiCommand.RaiseCanExecuteChanged();
            PrepareN9UsbCommand.RaiseCanExecuteChanged();
            ForgetN9PairingCommand.RaiseCanExecuteChanged();
        }
    }

    public bool IsDetectedOnUsb
    {
        get => _isDetectedOnUsb;
        private set => SetField(ref _isDetectedOnUsb, value);
    }

    public bool HasPairing => _connection.HasPairing;
    public bool IsReady => State is N9LinkState.ReadyUsb or N9LinkState.ReadyWifi;
    public bool IsReadyByUsb => State == N9LinkState.ReadyUsb;
    public bool IsReadyByWifi => State == N9LinkState.ReadyWifi;
    public N9DeviceDetails? Device => _device;
    public string? SavedAddress => _connection.SavedAddress;

    /// <summary>Maintenance engine, only while the phone is connected.</summary>
    public IN9MaintenanceService? Maintenance => IsReady ? _connection as IN9MaintenanceService : null;
    public IN9NetworkService? Network => IsReady ? _connection as IN9NetworkService : null;
    public IN9KernelService? Kernel => IsReadyByUsb ? _connection as IN9KernelService : null;

    public StatusTone Tone => IsConnectingN9 ? StatusTone.Working : State switch
    {
        N9LinkState.ReadyUsb => StatusTone.Success,
        N9LinkState.ReadyWifi => StatusTone.Success,
        N9LinkState.Connecting => StatusTone.Working,
        N9LinkState.NeedsAuthorisation or N9LinkState.KeyRefused or N9LinkState.WaitingForManualSetup => StatusTone.Attention,
        N9LinkState.Error => StatusTone.Critical,
        _ => StatusTone.Neutral
    };

    /// <summary>One line for the navigation pane.</summary>
    public string ShortStatus => State switch
    {
        N9LinkState.ReadyUsb => "Connecté par câble",
        N9LinkState.ReadyWifi => "Connecté par Wi-Fi (consultation)",
        N9LinkState.Connecting => "Connexion…",
        N9LinkState.NeedsAuthorisation => "Branché : autorisation à donner",
        N9LinkState.KeyRefused => "Nouvelle autorisation nécessaire",
        N9LinkState.WaitingForManualSetup => "Préparation à terminer sur le N9",
        N9LinkState.Error => "Connexion impossible",
        _ => "Non branché"
    };

    public bool HasPrimaryAction => PrimaryActionText is not null;

    /// <summary>The single next step that the status banner offers, or null when nothing is expected.</summary>
    public string? PrimaryActionText => State switch
    {
        N9LinkState.NeedsAuthorisation => "Autoriser ce PC…",
        N9LinkState.KeyRefused => "Autoriser à nouveau…",
        N9LinkState.WaitingForManualSetup => "J’ai lancé la préparation, se connecter",
        N9LinkState.Error => "Réessayer",
        N9LinkState.NotConnected => "Rechercher le téléphone",
        _ => null
    };

    /// <summary>Stops automatic detection while an operation runs on the phone.</summary>
    public IDisposable SuspendDiscovery()
    {
        _suspensions++;
        return new Suspension(this);
    }

    /// <summary>
    /// Periodic detection. It only reads: it may reconnect with a key that the user already
    /// authorised, but it never pairs, copies a file, or runs a script on the phone.
    /// Plugging the cable is never an agreement to change the phone.
    /// </summary>
    public async Task AutoDiscoverN9Async()
    {
        if (_suspensions > 0 || _isAutoDiscovering || IsConnectingN9)
            return;

        _isAutoDiscovering = true;
        try
        {
            var phones = await _discovery.DiscoverAsync();
            var n9 = phones.FirstOrDefault(phone => phone.Platform == PhonePlatform.MeeGoHarmattan);
            if (n9 is null)
            {
                IsDetectedOnUsb = false;
                await FollowWifiOrDisconnectAsync();
                return;
            }

            IsDetectedOnUsb = true;
            if (!_announced)
            {
                _announced = true;
                N9Detected?.Invoke(this, EventArgs.Empty);
            }

            if (State == N9LinkState.ReadyUsb)
                return;

            if (!_connection.HasPairing)
            {
                // Without a key, any connection would change the phone: wait for the user.
                if (State == N9LinkState.WaitingForManualSetup)
                    ShowN9SetupInstructions();
                else
                    ShowN9PairingInvitation();
                return;
            }

            if (DateTime.UtcNow - _lastAutomaticAttemptUtc < RetryDelay)
                return;

            _lastAutomaticAttemptUtc = DateTime.UtcNow;
            SetStatus(N9LinkState.Connecting, "Nokia N9 détecté",
                "Liaison USB détectée. Lecture du téléphone avec l’autorisation déjà donnée à ce PC…");
            await ConnectN9Async(true);
        }
        catch (Exception)
        {
            // A temporarily unavailable USB search is retried on the next pass.
        }
        finally
        {
            _isAutoDiscovering = false;
        }
    }

    private async Task FollowWifiOrDisconnectAsync()
    {
        if (_connection.HasPairing && _connection is IN9NetworkService { IsUsbTransport: false })
        {
            if (DateTime.UtcNow - _lastAutomaticAttemptUtc <= RetryDelay)
                return;
            _lastAutomaticAttemptUtc = DateTime.UtcNow;
            if (State == N9LinkState.ReadyWifi)
            {
                var status = await _connection.GetStatusAsync();
                if (!status.IsReachable || !status.IsHarmattan)
                {
                    _device = null;
                    SetStatus(N9LinkState.NotConnected, "Nokia N9 déconnecté du Wi-Fi", status.Detail);
                }
            }
            else if (_connection.SavedAddress is { } address)
            {
                await ConnectN9WifiAsync(address, automatic: true);
            }
            return;
        }

        _lastAutomaticAttemptUtc = DateTime.MinValue;
        if (State == N9LinkState.WaitingForManualSetup || State == N9LinkState.NotConnected)
            return;
        _device = null;
        OnPropertyChanged(nameof(Device));
        SetStatus(N9LinkState.NotConnected, "Nokia N9 débranché",
            "Rebranchez le câble USB et choisissez « Mode SDK » sur le téléphone pour reprendre.");
    }

    private async Task ConnectN9Async(bool automatic)
    {
        IsConnectingN9 = true;
        try
        {
            var usbPhones = await _discovery.DiscoverAsync();
            if (!usbPhones.Any(phone => phone.Platform == PhonePlatform.MeeGoHarmattan))
                throw new N9ConnectionException("Aucun N9 n’est visible sur le câble USB. Branchez-le et choisissez « Mode SDK » sur le téléphone.");
            IsDetectedOnUsb = true;

            N9ConnectionStatus? status = null;
            if (_connection.HasPairing)
            {
                SetStatus(N9LinkState.Connecting, "Connexion au Nokia N9…",
                    "Vérification de l’identité du téléphone avec l’autorisation enregistrée.");
                try
                {
                    // Read-only: an unknown or refused key never triggers a new pairing here.
                    status = await _connection.ConnectAtAddressAsync(N9SshConnectionService.DefaultUsbHost);
                }
                catch (N9AuthenticationRequiredException exception) when (automatic)
                {
                    SetStatus(N9LinkState.KeyRefused, "Nouvel appairage nécessaire",
                        "Le téléphone ne reconnaît plus ce PC (" + exception.Message + "). Rien n’a été modifié. " +
                        "Cliquez sur « Autoriser à nouveau » si c’est bien votre N9.");
                    return;
                }
                catch (N9AuthenticationRequiredException)
                {
                    // Manual click: a new pairing is offered below, after confirmation.
                }
            }

            if (status is null)
            {
                if (automatic)
                {
                    ShowN9PairingInvitation();
                    return;
                }
                status = await PairN9WithConsentAsync();
                if (status is null)
                    return;
            }

            if (!status.IsReachable || !status.IsHarmattan)
            {
                SetStatus(N9LinkState.Error, status.IsPaired ? "Nokia N9 appairé" : "Connexion impossible", status.Detail);
                return;
            }

            var details = await _connection.ReadDeviceDetailsAsync();
            _device = details;
            OnPropertyChanged(nameof(Device));
            var viaWifi = _connection is IN9NetworkService { IsUsbTransport: false };
            SetStatus(viaWifi ? N9LinkState.ReadyWifi : N9LinkState.ReadyUsb,
                PhoneName(details) + (viaWifi ? " connecté par Wi-Fi" : " connecté par câble"),
                viaWifi
                    ? "Vous pouvez consulter le téléphone. Les réparations demandent le câble USB."
                    : "Tout est prêt. " + ShortSystem(details) + "Rien ne sera modifié sans votre accord.");
            if (!automatic)
                _journal.Add(StatusTone.Success, "Nokia N9 connecté", DescribeN9(details));
        }
        catch (N9ConnectionException exception)
        {
            ShowError("Connexion au N9 impossible", exception.Message);
        }
        catch (Exception)
        {
            ShowError("Connexion au N9 interrompue",
                "ResurectPhone n’a pas pu lire le téléphone. Vérifiez que le N9 est en « Mode SDK », puis rebranchez le câble USB.");
        }
        finally
        {
            IsConnectingN9 = false;
            OnPropertyChanged(nameof(HasPairing));
            ForgetN9PairingCommand.RaiseCanExecuteChanged();
        }
    }

    private void ShowError(string title, string detail)
    {
        if (State == N9LinkState.WaitingForManualSetup)
        {
            ShowN9SetupInstructions();
            return;
        }
        SetStatus(N9LinkState.Error, title, detail);
        _journal.Add(StatusTone.Critical, title, detail);
    }

    /// <summary>
    /// Installs this PC's key on the phone. Only reached from a user click, and only after the
    /// user confirmed the summary of what changes and approved the phone's fingerprint.
    /// </summary>
    private async Task<N9ConnectionStatus?> PairN9WithConsentAsync()
    {
        if (!_interaction.ConfirmPairing())
        {
            SetStatus(N9LinkState.NeedsAuthorisation, "Autorisation annulée", "Aucune modification n’a été faite sur le N9.");
            return null;
        }

        try
        {
            SetStatus(N9LinkState.Connecting, "Autorisation de ce PC…",
                "Vérification de l’identité du N9 et ajout de la clé de ce PC.");
            var status = await _connection.PairWithoutPasswordAsync(_interaction.ConfirmHostKey);
            _journal.Add(StatusTone.Success, "Ce PC est autorisé sur le N9", "Clé ajoutée sans mot de passe.");
            return status;
        }
        catch (N9AuthenticationRequiredException)
        {
            var password = _interaction.RequestTemporaryPassword();
            if (password is null)
            {
                SetStatus(N9LinkState.NeedsAuthorisation, "Mot de passe du téléphone nécessaire",
                    "Ouvrez l’application SDK Connectivity sur le N9 : elle affiche un mot de passe temporaire. " +
                    "Cliquez ensuite sur « Autoriser ce PC » et saisissez-le. Il ne sert qu’une fois.");
                return null;
            }

            SetStatus(N9LinkState.Connecting, "Autorisation de ce PC…",
                "Ajout de la clé de ce PC, utilisable même lorsque le mot de passe temporaire change.");
            var status = await _connection.PairAsync(password, _interaction.ConfirmHostKey);
            _journal.Add(StatusTone.Success, "Ce PC est autorisé sur le N9", "Clé ajoutée avec le mot de passe temporaire.");
            return status;
        }
    }

    private async Task ConnectN9WifiAsync(string? address = null, bool automatic = false)
    {
        address ??= _interaction.RequestWifiAddress(_connection.SavedAddress is "192.168.2.15" ? null : _connection.SavedAddress);
        if (string.IsNullOrWhiteSpace(address))
            return;
        IsConnectingN9 = true;
        try
        {
            SetStatus(N9LinkState.Connecting, "Connexion au N9 par Wi-Fi…", "Adresse : " + address);
            N9ConnectionStatus status;
            try
            {
                status = await _connection.ConnectAtAddressAsync(address, approveHostKey: _interaction.ConfirmHostKey);
            }
            catch (N9AuthenticationRequiredException) when (!automatic)
            {
                if (!_interaction.ConfirmPairing())
                    throw new N9ConnectionException("Autorisation annulée. Aucune modification n’a été faite sur le N9.");
                var password = _interaction.RequestTemporaryPassword();
                if (password is null)
                    throw new N9ConnectionException("Connexion annulée.");
                status = await _connection.ConnectAtAddressAsync(address, password, _interaction.ConfirmHostKey, allowPairing: true);
            }
            if (!status.IsHarmattan || !status.IsReachable)
                throw new N9ConnectionException(status.Detail);
            var details = await _connection.ReadDeviceDetailsAsync();
            _device = details;
            OnPropertyChanged(nameof(Device));
            SetStatus(N9LinkState.ReadyWifi, PhoneName(details) + " connecté par Wi-Fi",
                "Adresse " + address + ". Vous pouvez consulter le téléphone ; les réparations demandent le câble USB.");
            if (!automatic)
                _journal.Add(StatusTone.Success, "Nokia N9 connecté par Wi-Fi", address);
        }
        catch (Exception error)
        {
            _device = null;
            OnPropertyChanged(nameof(Device));
            if (automatic)
                SetStatus(N9LinkState.NotConnected, "Nokia N9 injoignable par Wi-Fi", error.Message);
            else
                ShowError("Connexion Wi-Fi au N9 impossible", error.Message);
        }
        finally
        {
            IsConnectingN9 = false;
            OnPropertyChanged(nameof(HasPairing));
            ForgetN9PairingCommand.RaiseCanExecuteChanged();
        }
    }

    private void ShowN9PairingInvitation()
    {
        SetStatus(N9LinkState.NeedsAuthorisation, "Nokia N9 détecté",
            "Rien n’a été modifié sur le téléphone. Cliquez sur « Autoriser ce PC » : ResurectPhone vous montrera d’abord ce qui va changer.");
    }

    private void ShowN9SetupInstructions()
    {
        SetStatus(N9LinkState.WaitingForManualSetup, "Préparation copiée sur le N9",
            "Sur le N9, revenez au « Mode SDK ». Ouvrez Terminal, tapez devel-su puis " +
            "sh /home/user/MyDocs/ResurectPhone/resurectphone-usb-setup.sh. Cliquez ensuite sur « J’ai lancé la préparation ».");
    }

    private async Task<string> PrepareConnectedN9UsbAsync()
    {
        try
        {
            var script = _interaction.ReadUsbSetupScript();
            try
            {
                await _connection.PrepareUsbAccessAsync(script);
            }
            catch (N9AdministratorRequiredException)
            {
                var password = _interaction.RequestAdministratorPassword();
                if (password is null)
                    return "Préparation annulée : aucune modification administrateur n’a été faite.";
                await _connection.PrepareUsbAccessAsync(script, password);
            }
            _journal.Add(StatusTone.Success, "Accès USB sans mot de passe préparé", "Fermé au Wi-Fi ; désactivable dans Accès et sécurité.");
            return "Accès USB sans mot de passe prêt. Il reste fermé au Wi-Fi et se désactive dans « Accès et sécurité ».";
        }
        catch (N9ConnectionException exception)
        {
            _journal.Add(StatusTone.Critical, "Préparation USB non terminée", exception.Message);
            return exception.Message;
        }
        catch (Exception)
        {
            return "La préparation USB a été interrompue ; vous pouvez la relancer.";
        }
    }

    /// <summary>
    /// Explicit "Préparer l’accès USB" action. Every path asks for confirmation first, then either
    /// runs the root preparation over USB (paired phone) or copies the script for a manual run.
    /// </summary>
    private async Task PrepareN9UsbAsync()
    {
        if (!_interaction.ConfirmUsbPreparation(_connection.HasPairing))
        {
            ConnectionDetail = "Préparation annulée. Aucune modification n’a été faite sur le N9.";
            return;
        }

        if (_connection.HasPairing)
        {
            await ConnectN9Async(false);
            if (State != N9LinkState.ReadyUsb)
                return;
            IsConnectingN9 = true;
            try
            {
                ConnectionDetail = "Préparation de l’accès USB sans mot de passe…";
                ConnectionDetail = await PrepareConnectedN9UsbAsync();
            }
            finally
            {
                IsConnectingN9 = false;
            }
            return;
        }

        var result = _interaction.TryStageUsbSetupScript();
        switch (result.Status)
        {
            case N9UsbSetupStageStatus.Ready:
                _journal.Add(StatusTone.Attention, "Préparation copiée sur le N9", "À lancer sur le téléphone avec devel-su.");
                ShowN9SetupInstructions();
                return;
            case N9UsbSetupStageStatus.Conflict:
                SetStatus(State, "Fichier de préparation déjà présent",
                    "Le N9 contient un fichier différent avec le même nom. Enregistrez le nouveau fichier ailleurs.");
                break;
            case N9UsbSetupStageStatus.Error:
                SetStatus(State, "Copie sur le N9 impossible",
                    "Le stockage USB du N9 est inaccessible. Enregistrez le fichier ailleurs.");
                break;
        }

        _interaction.ExportUsbSetupScript();
    }

    private void ForgetN9Pairing()
    {
        if (!_interaction.ConfirmForgetPairing())
            return;

        _connection.ForgetPairing();
        _device = null;
        OnPropertyChanged(nameof(Device));
        _journal.Add(StatusTone.Neutral, "Autorisation de ce PC oubliée", "Clé et empreinte supprimées de ce PC.");
        SetStatus(IsDetectedOnUsb ? N9LinkState.NeedsAuthorisation : N9LinkState.NotConnected,
            "Autorisation oubliée", "La clé de ce PC et l’empreinte du téléphone ont été supprimées de ce PC.");
        OnPropertyChanged(nameof(HasPairing));
        ForgetN9PairingCommand.RaiseCanExecuteChanged();
    }

    private void SetStatus(N9LinkState state, string title, string detail)
    {
        State = state;
        ConnectionTitle = title;
        ConnectionDetail = detail;
        OnPropertyChanged(nameof(Tone));
    }

    private static string PhoneName(N9DeviceDetails details) =>
        string.IsNullOrWhiteSpace(details.ProductName) ? "Nokia N9"
        : details.ProductName.StartsWith("Nokia", StringComparison.OrdinalIgnoreCase) ? details.ProductName
        : "Nokia " + details.ProductName;

    private static string ShortSystem(N9DeviceDetails details)
    {
        var system = (details.SystemName + " " + details.SystemVersion).Trim();
        return system.Length == 0 ? string.Empty : system + ". ";
    }

    public static string DescribeN9(N9DeviceDetails details)
    {
        var values = new[]
        {
            details.SystemName,
            details.SystemVersion,
            string.IsNullOrWhiteSpace(details.SystemBuild) ? null : details.SystemBuild,
            string.IsNullOrWhiteSpace(details.ProductCode) ? null : details.ProductCode,
            string.IsNullOrWhiteSpace(details.KernelVersion) ? null : $"noyau {details.KernelVersion}"
        };
        return string.Join(" · ", values.Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    private sealed class Suspension(N9Session session) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            session._suspensions--;
        }
    }
}
