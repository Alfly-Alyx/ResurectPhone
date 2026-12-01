using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace ResurectPhone.App.Presentation;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>Colour of a status indicator, from the user's point of view.</summary>
public enum StatusTone
{
    Neutral,
    Success,
    Attention,
    Critical,
    Working
}

/// <summary>Base of every screen shown in the main window.</summary>
public abstract class PageViewModel : ObservableObject
{
    private bool _isBusy;
    private string _message = string.Empty;
    private StatusTone _messageTone;

    protected PageViewModel(string title, string subtitle)
    {
        Title = title;
        Subtitle = subtitle;
    }

    public string Title { get; }
    public string Subtitle { get; }

    public bool IsBusy
    {
        get => _isBusy;
        protected set
        {
            if (SetField(ref _isBusy, value))
                OnBusyChanged();
        }
    }

    /// <summary>Result of the last operation, in plain words.</summary>
    public string Message
    {
        get => _message;
        protected set
        {
            if (SetField(ref _message, value))
                OnPropertyChanged(nameof(HasMessage));
        }
    }

    public StatusTone MessageTone
    {
        get => _messageTone;
        protected set => SetField(ref _messageTone, value);
    }

    public bool HasMessage => !string.IsNullOrWhiteSpace(Message);

    protected void ShowMessage(string message, StatusTone tone)
    {
        Message = message;
        MessageTone = tone;
    }

    /// <summary>Called each time the screen becomes visible.</summary>
    public virtual Task OnShownAsync() => Task.CompletedTask;

    /// <summary>Called when the user leaves the screen.</summary>
    public virtual void OnHidden()
    {
    }

    protected virtual void OnBusyChanged()
    {
    }
}
