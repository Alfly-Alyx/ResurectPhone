using System.Windows;
using System.Windows.Threading;
using ResurectPhone.App.Dialogs;
using ResurectPhone.App.Presentation;
using ResurectPhone.App.Presentation.N9;
using ResurectPhone.Infrastructure.Windows.Android;
using ResurectPhone.Infrastructure.Windows.Discovery;
using ResurectPhone.Infrastructure.Windows.NokiaN9;

namespace ResurectPhone.App;

public partial class App : Application
{
    private ActivityJournal? _journal;

    protected override void OnStartup(StartupEventArgs e)
    {
        ThemeManager.ApplyTo(Resources);
        base.OnStartup(e);

        _journal = new ActivityJournal(ActivityJournal.DefaultFilePath);
        DispatcherUnhandledException += OnUnhandledException;

        var discovery = new WindowsPhoneDiscoveryService();
        var n9Connection = new N9SshConnectionService();
        var pairingInteraction = new N9PairingInteraction(() => Current.MainWindow);
        var prompts = new WpfUserPrompts(() => Current.MainWindow);
        var session = new N9Session(discovery, n9Connection, pairingInteraction, _journal);
        var shell = new ShellViewModel(
            discovery,
            session,
            prompts,
            _journal,
            new AndroidAdbTaskManagerService(),
            new AndroidTaskManagerInteraction(() => Current.MainWindow))
        {
            AutomaticDetection = !e.Args.Contains("--sans-detection", StringComparer.OrdinalIgnoreCase),
            Flash = new N9Flasher()
        };
        _journal.Add(StatusTone.Neutral, "ResurectPhone démarré",
            shell.AutomaticDetection ? "Détection automatique en lecture seule." : "Détection automatique désactivée (--sans-detection).");

        var window = new MainWindow { DataContext = shell };
        MainWindow = window;
        window.Show();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _journal?.Add(StatusTone.Critical, "Erreur inattendue", e.Exception.ToString());
        MessageBox.Show(MainWindow!,
            "Une erreur inattendue est survenue. Elle est notée dans le Journal.\n\n" + e.Exception.Message,
            "ResurectPhone", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
