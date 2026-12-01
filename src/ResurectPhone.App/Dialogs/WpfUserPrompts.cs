using System.Diagnostics;
using System.Windows;
using Microsoft.Win32;
using ResurectPhone.App.Presentation;

namespace ResurectPhone.App.Dialogs;

public sealed class WpfUserPrompts(Func<Window?> ownerProvider) : IUserPrompts
{
    public bool ConfirmChange(ChangeSummary summary) =>
        new ConfirmChangeDialog(summary) { Owner = ownerProvider() }.ShowDialog() == true;

    public char[]? RequestAdministratorPassword()
    {
        var dialog = new N9PairingDialog(administrator: true) { Owner = ownerProvider() };
        try
        {
            return dialog.ShowDialog() == true ? dialog.ReadPasswordCharacters() : null;
        }
        finally
        {
            dialog.ClearPassword();
        }
    }

    public string? PickFile(string title, string filter, string? initialDirectory = null)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true };
        if (initialDirectory is not null)
            dialog.InitialDirectory = initialDirectory;
        return dialog.ShowDialog(ownerProvider()) == true ? dialog.FileName : null;
    }

    public string? PickSaveFile(string title, string filter, string fileName)
    {
        var dialog = new SaveFileDialog { Title = title, Filter = filter, FileName = fileName, AddExtension = true, OverwritePrompt = true };
        return dialog.ShowDialog(ownerProvider()) == true ? dialog.FileName : null;
    }

    public void OpenFolder(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(ownerProvider()!, "Le dossier n’a pas pu être ouvert : " + exception.Message, "ResurectPhone",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
