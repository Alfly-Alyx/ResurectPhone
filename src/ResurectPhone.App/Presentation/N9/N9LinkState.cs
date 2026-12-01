namespace ResurectPhone.App.Presentation.N9;

/// <summary>
/// Explicit state of the link between this PC and the Nokia N9. Replaces the former set of
/// booleans (identified, staged, maintenance open…) of the main window.
/// </summary>
public enum N9LinkState
{
    /// <summary>No N9 on the USB cable and no Wi-Fi link.</summary>
    NotConnected,
    /// <summary>A N9 is plugged in but this PC is not authorised yet. Nothing has been changed.</summary>
    NeedsAuthorisation,
    /// <summary>This PC had a key, but the phone refused it (phone reset, key removed…).</summary>
    KeyRefused,
    /// <summary>The preparation file was copied on the phone: the user must run it there.</summary>
    WaitingForManualSetup,
    Connecting,
    /// <summary>Connected by USB: every function is available.</summary>
    ReadyUsb,
    /// <summary>Connected by Wi-Fi: reading only, administrator operations need the cable.</summary>
    ReadyWifi,
    Error
}
