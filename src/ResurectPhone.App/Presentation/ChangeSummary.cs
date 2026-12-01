namespace ResurectPhone.App.Presentation;

public enum ChangeRisk
{
    /// <summary>Reads the phone only.</summary>
    None,
    Low,
    Moderate,
    High
}

/// <summary>
/// Everything the user must read before ResurectPhone writes anything on a phone
/// (rule 1 and rule 5 of docs/OBJECTIFS.md): what changes, what does not, the risk and the way back.
/// </summary>
public sealed record ChangeSummary(
    string Title,
    string Introduction,
    IReadOnlyList<string> Changes,
    ChangeRisk Risk,
    string RiskText,
    string Rollback,
    string ConfirmLabel,
    IReadOnlyList<string>? Unchanged = null,
    /// <summary>Asks the user to tick a box before confirming, for operations that can lose data.</summary>
    string? DoubleConfirmation = null)
{
    public static string RiskLabel(ChangeRisk risk) => risk switch
    {
        ChangeRisk.None => "Aucun risque : lecture seule",
        ChangeRisk.Low => "Risque faible",
        ChangeRisk.Moderate => "Risque modéré",
        _ => "Risque élevé"
    };
}

/// <summary>Questions that the screens ask the user. Implemented with WPF windows, replaced by fakes in tests.</summary>
public interface IUserPrompts
{
    bool ConfirmChange(ChangeSummary summary);

    /// <summary>Custom root password, only when the factory one was refused. Null when cancelled.</summary>
    char[]? RequestAdministratorPassword();

    string? PickFile(string title, string filter, string? initialDirectory = null);

    string? PickSaveFile(string title, string filter, string fileName);

    void OpenFolder(string path);
}
