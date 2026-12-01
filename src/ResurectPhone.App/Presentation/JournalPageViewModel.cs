using System.IO;

namespace ResurectPhone.App.Presentation;

/// <summary>"Journal": what ResurectPhone did, to keep or to send when asking for help.</summary>
public sealed class JournalPageViewModel : PageViewModel
{
    private readonly IUserPrompts _prompts;

    public JournalPageViewModel(ActivityJournal journal, IUserPrompts prompts)
        : base("Journal", "Tout ce que ResurectPhone a fait, en clair. Enregistrez-le pour le joindre à une demande d’aide.")
    {
        Journal = journal;
        _prompts = prompts;
        ExportCommand = new RelayCommand(Export);
        OpenFolderCommand = new RelayCommand(
            () => _prompts.OpenFolder(Path.GetDirectoryName(Journal.FilePath)!),
            () => Journal.FilePath is not null);
    }

    public ActivityJournal Journal { get; }
    public RelayCommand ExportCommand { get; }
    public RelayCommand OpenFolderCommand { get; }

    private void Export()
    {
        var path = _prompts.PickSaveFile("Enregistrer le journal", "Journal texte (*.txt)|*.txt",
            "ResurectPhone-journal-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".txt");
        if (path is null)
            return;
        try
        {
            File.WriteAllText(path, Journal.Export());
            ShowMessage("Journal enregistré : " + path, StatusTone.Success);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowMessage(exception.Message, StatusTone.Critical);
        }
    }
}
