using System.Collections.ObjectModel;
using System.IO;
using System.Text;

namespace ResurectPhone.App.Presentation;

public sealed record JournalEntry(DateTimeOffset Time, StatusTone Tone, string Title, string Detail)
{
    public string TimeText => Time.ToLocalTime().ToString("dd/MM HH:mm:ss");
    public string ToLine() => $"{Time.ToLocalTime():yyyy-MM-dd HH:mm:ss} [{Tone}] {Title}" +
        (string.IsNullOrWhiteSpace(Detail) ? string.Empty : Environment.NewLine + "    " +
            Detail.Replace("\n", Environment.NewLine + "    ", StringComparison.Ordinal));
}

/// <summary>
/// What ResurectPhone did, in plain words. Kept in memory for the Journal screen and appended
/// to a local file, so that a user asking for help has something to send.
/// Passwords never reach this journal: callers only log summaries.
/// </summary>
public sealed class ActivityJournal
{
    private const int MaximumEntries = 500;
    private readonly string? _filePath;
    private readonly object _fileLock = new();

    public ActivityJournal(string? filePath = null)
    {
        _filePath = filePath;
    }

    public static string DefaultFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ResurectPhone", "journal.txt");

    public ObservableCollection<JournalEntry> Entries { get; } = [];

    public string? FilePath => _filePath;

    public void Add(StatusTone tone, string title, string detail = "")
    {
        var entry = new JournalEntry(DateTimeOffset.Now, tone, title, detail.Trim());
        void Insert()
        {
            Entries.Insert(0, entry);
            while (Entries.Count > MaximumEntries)
                Entries.RemoveAt(Entries.Count - 1);
        }

        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
            Insert();
        else
            dispatcher.Invoke(Insert);

        if (_filePath is null)
            return;
        try
        {
            lock (_fileLock)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
                File.AppendAllText(_filePath, entry.ToLine() + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The journal must never stop an operation on the phone.
        }
    }

    public string Export()
    {
        var builder = new StringBuilder();
        builder.AppendLine("Journal ResurectPhone — " + DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        builder.AppendLine();
        foreach (var entry in Entries.Reverse())
            builder.AppendLine(entry.ToLine());
        return builder.ToString();
    }
}
