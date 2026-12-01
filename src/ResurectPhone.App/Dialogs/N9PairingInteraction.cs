using System.IO;
using System.Windows;
using Microsoft.Win32;
using ResurectPhone.App.Presentation;
using ResurectPhone.Core.NokiaN9;
using ResurectPhone.Infrastructure.Windows.NokiaN9;

namespace ResurectPhone.App.Dialogs;

public sealed class N9PairingInteraction(Func<Window?> ownerProvider) : IN9PairingInteraction
{
    public string? RequestWifiAddress(string? savedAddress)
    {
        var panel = new System.Windows.Controls.StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(new System.Windows.Controls.TextBlock { Text = "Adresse IPv4 affichée par SDK Connectivity en mode WLAN", TextWrapping = TextWrapping.Wrap });
        var input = new System.Windows.Controls.TextBox { Text = savedAddress ?? "", Margin = new Thickness(0,12,0,12) };
        panel.Children.Add(input);
        var button = new System.Windows.Controls.Button { Content = "Connecter", IsDefault = true };
        panel.Children.Add(button);
        var dialog = new Window { Title = "Connecter le N9 par Wi-Fi", Width = 460, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = panel, Owner = ownerProvider(), ShowInTaskbar = false };
        button.Click += (_, _) => dialog.DialogResult = true;
        dialog.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        return dialog.ShowDialog() == true ? input.Text.Trim() : null;
    }

    public string? RequestTemporaryPassword()
    {
        var dialog = new N9PairingDialog { Owner = ownerProvider() };
        try
        {
            return dialog.ShowDialog() == true ? dialog.TemporaryPassword : null;
        }
        finally
        {
            dialog.ClearPassword();
        }
    }

    public bool ConfirmHostKey(N9HostKeyIdentity identity)
    {
        bool ShowDialog()
        {
            var dialog = new N9HostKeyDialog(identity) { Owner = ownerProvider() };
            return dialog.ShowDialog() == true;
        }

        return Application.Current.Dispatcher.CheckAccess()
            ? ShowDialog()
            : Application.Current.Dispatcher.Invoke(ShowDialog);
    }

    public bool ConfirmForgetPairing() => MessageBox.Show(
        ownerProvider(),
        "ResurectPhone supprimera de ce PC la clé et l’empreinte enregistrées pour le N9. Il faudra autoriser ce PC à nouveau pour reconnecter le téléphone.\n\nRien n’est modifié sur le téléphone.",
        "Oublier l’autorisation de ce PC",
        MessageBoxButton.YesNo,
        MessageBoxImage.Warning,
        MessageBoxResult.No) == MessageBoxResult.Yes;

    public bool ConfirmPairing() => Confirm(new ChangeSummary(
        "Autoriser ce PC sur le Nokia N9",
        "ResurectPhone va enregistrer ce PC sur le téléphone, pour pouvoir le lire et le réparer ensuite.",
        ["Une clé propre à ce PC est ajoutée au fichier /home/developer/.ssh/authorized_keys2 du N9."],
        ChangeRisk.Low,
        "Ce PC pourra lire le téléphone sans mot de passe tant que la clé est présente. L’identité du téléphone vous sera montrée juste après, pour confirmation.",
        "« Oublier l’autorisation » (écran Accès et sécurité) supprime la clé de ce PC. Sur le téléphone, la ligne « resurectphone-n9 » peut être retirée du fichier authorized_keys2.",
        "Autoriser ce PC",
        ["Aucun réglage, aucun mot de passe, aucune application, aucun accès administrateur."]));

    public bool ConfirmUsbPreparation(bool phoneIsPaired) => Confirm(phoneIsPaired
        ? new ChangeSummary(
            "Préparer l’accès USB sans mot de passe",
            "ResurectPhone va modifier le Nokia N9 en administrateur, par le câble USB uniquement.",
            [
                "/etc/ssh/sshd_config : le compte developer peut se connecter sans mot de passe depuis le câble USB ; depuis le Wi-Fi ou tout autre réseau, c’est refusé.",
                "Le mot de passe du compte developer est vidé et maintenu vide par le paquet resurectphone-n9.",
                "Le mode USB par défaut devient « SDK »."
            ],
            ChangeRisk.Moderate,
            "Toute personne qui branche ce N9 à un ordinateur peut ouvrir une session developer sans mot de passe. Si le mot de passe administrateur est resté « rootme », cette session peut aussi devenir administrateur.",
            "Une sauvegarde est créée sur le N9. « Désactiver l’accès sans mot de passe » (écran Accès et sécurité) ou « Revenir en arrière » remet l’état précédent.",
            "Préparer l’accès USB")
        : new ChangeSummary(
            "Copier la préparation USB sur le N9",
            "Ce PC n’est pas encore autorisé sur le N9. ResurectPhone copie un fichier ; c’est vous qui le lancerez sur le téléphone.",
            [
                "Le fichier resurectphone-usb-setup.sh est copié dans le dossier ResurectPhone du stockage du N9 (ou enregistré ailleurs si la copie est impossible).",
                "Rien n’est exécuté par ResurectPhone."
            ],
            ChangeRisk.Low,
            "Une fois lancé par vous avec devel-su, le script permet la connexion sans mot de passe du compte developer depuis le câble USB seulement.",
            "Le script garde une sauvegarde sur le N9 pour revenir en arrière.",
            "Copier le fichier"));

    private bool Confirm(ChangeSummary summary) =>
        new ConfirmChangeDialog(summary) { Owner = ownerProvider() }.ShowDialog() == true;

    public N9UsbSetupStageResult TryStageUsbSetupScript() =>
        N9UsbSetupStager.TryStage(ReadUsbSetupScript());

    public void ExportUsbSetupScript()
    {
        var dialog = new SaveFileDialog
        {
            FileName = N9UsbSetupStager.FileName,
            Filter = "Script N9 (*.sh)|*.sh",
            AddExtension = true,
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(ownerProvider()) != true)
            return;

        File.WriteAllBytes(dialog.FileName, ReadUsbSetupScript());

        MessageBox.Show(
            ownerProvider(),
            "Copiez ce fichier dans MyDocs/ResurectPhone du N9 en mode stockage USB. Sur le N9, ouvrez Terminal, lancez devel-su, puis saisissez :\n" +
            "sh /home/user/MyDocs/ResurectPhone/resurectphone-usb-setup.sh\n\n" +
            "Revenez au mode USB SDK, puis cliquez sur « J’ai lancé la préparation, se connecter ».",
            "Préparer l’accès USB du N9",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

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

    public byte[] ReadUsbSetupScript()
    {
        using var source = typeof(N9PairingInteraction).Assembly.GetManifestResourceStream(
            "ResurectPhone.N9UsbSetup") ?? throw new InvalidOperationException(
            "Le script de préparation USB est absent de l’application.");
        using var destination = new MemoryStream();
        source.CopyTo(destination);
        return destination.ToArray();
    }
}
