using System.ComponentModel;
using ResurectPhone.Core.NokiaN9;

namespace ResurectPhone.App.Presentation.N9;

/// <summary>Root password kept for the length of one user action, then erased.</summary>
public sealed class AdministratorPasswordScope(IUserPrompts prompts) : IDisposable
{
    private char[]? _password;

    public bool WasCancelled { get; private set; }

    public async Task<T> RunAsync<T>(Func<char[]?, Task<T>> action)
    {
        try
        {
            return await action(_password?.ToArray());
        }
        catch (N9AdministratorRequiredException) when (_password is null)
        {
            _password = prompts.RequestAdministratorPassword();
            if (_password is null)
            {
                WasCancelled = true;
                throw new N9ConnectionException("Opération annulée : mot de passe administrateur non saisi.");
            }
            return await action(_password.ToArray());
        }
    }

    public void Dispose()
    {
        if (_password is not null)
            Array.Clear(_password);
        _password = null;
    }
}

/// <summary>Common base of the Nokia N9 screens.</summary>
public abstract class N9PageViewModel : PageViewModel
{
    protected N9PageViewModel(string title, string subtitle, N9Session session, IUserPrompts prompts, ActivityJournal journal)
        : base(title, subtitle)
    {
        Session = session;
        Prompts = prompts;
        Journal = journal;
        session.PropertyChanged += OnSessionChanged;
    }

    public N9Session Session { get; }
    protected IUserPrompts Prompts { get; }
    protected ActivityJournal Journal { get; }

    public bool IsReady => Session.IsReady;
    public bool IsReadyByUsb => Session.IsReadyByUsb;
    public bool CanAct => Session.IsReady && !IsBusy;
    public bool CanChange => Session.IsReadyByUsb && !IsBusy;

    /// <summary>Why the action buttons are disabled, in plain words; empty when they are enabled.</summary>
    public string UnavailableReason => Session.State switch
    {
        N9LinkState.ReadyUsb => string.Empty,
        N9LinkState.ReadyWifi => "Le N9 est relié par Wi-Fi : vous pouvez consulter, mais les réparations demandent le câble USB.",
        _ => "Branchez d’abord le N9 et autorisez ce PC dans « Brancher le téléphone »."
    };

    public bool IsUnavailable => !Session.IsReadyByUsb;

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(N9Session.State) or nameof(N9Session.IsReady))
        {
            OnPropertyChanged(nameof(IsReady));
            OnPropertyChanged(nameof(IsReadyByUsb));
            OnPropertyChanged(nameof(CanAct));
            OnPropertyChanged(nameof(CanChange));
            OnPropertyChanged(nameof(UnavailableReason));
            OnPropertyChanged(nameof(IsUnavailable));
            OnSessionStateChanged();
        }
    }

    protected virtual void OnSessionStateChanged()
    {
    }

    /// <summary>Notes a change made on the phone: journal entry, and other screens will read the phone again.</summary>
    protected void ReportChange(string title, string detail)
    {
        Journal.Add(StatusTone.Success, title, detail);
        Session.NotifyPhoneChanged();
    }

    private int _readStamp = -1;

    /// <summary>True the first time, and after any change made on the phone since the last reading.</summary>
    protected bool NeedsReading => Session.IsReady && _readStamp != Session.ChangeStamp;

    /// <summary>Records that the screen shows the phone as it is now.</summary>
    protected void MarkRead() => _readStamp = Session.ChangeStamp;

    protected void MarkUnread() => _readStamp = -1;

    protected override void OnBusyChanged()
    {
        OnPropertyChanged(nameof(CanAct));
        OnPropertyChanged(nameof(CanChange));
        RaiseCommandStates();
    }

    protected virtual void RaiseCommandStates()
    {
    }

    /// <summary>
    /// Runs an operation on the phone: pauses automatic detection, shows progress, and turns
    /// any failure into a plain message. Returns false when it failed.
    /// </summary>
    protected async Task<bool> RunAsync(string workingText, Func<Task> operation)
    {
        if (IsBusy)
            return false;
        IsBusy = true;
        ShowMessage(workingText, StatusTone.Working);
        using var suspension = Session.SuspendDiscovery();
        try
        {
            await operation();
            if (MessageTone == StatusTone.Working)
                ShowMessage(string.Empty, StatusTone.Neutral);
            return true;
        }
        catch (OperationCanceledException)
        {
            ShowMessage("Opération annulée. Les fichiers déjà téléchargés et vérifiés seront réutilisés.", StatusTone.Attention);
            return false;
        }
        catch (Exception exception)
        {
            var text = exception is N9MaintenanceFailureException failure
                ? exception.Message + "\n\nUne sauvegarde existe : « Revenir en arrière » permet de remettre l’état précédent (" + failure.BackupPath + ")."
                : exception.Message;
            ShowMessage("L’opération n’a pas abouti. " + text, StatusTone.Critical);
            Journal.Add(StatusTone.Critical, Title + " : opération non terminée", text);
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
