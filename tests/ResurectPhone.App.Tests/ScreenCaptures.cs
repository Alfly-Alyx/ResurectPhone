using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ResurectPhone.App.Presentation;
using ResurectPhone.App.Presentation.N9;
using Xunit;

namespace ResurectPhone.App.Tests;

/// <summary>
/// Renders every screen with a fake N9 into PNG files, to review the interface without touching
/// a real phone. Runs only when RESURECTPHONE_CAPTURES names an output folder.
/// </summary>
public sealed class ScreenCaptures
{
    [Fact]
    public void RenderEveryScreen()
    {
        var folder = Environment.GetEnvironmentVariable("RESURECTPHONE_CAPTURES");
        if (string.IsNullOrWhiteSpace(folder))
            return;
        Directory.CreateDirectory(folder);

        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { Render(folder); }
            catch (Exception exception) { failure = exception; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
            throw new InvalidOperationException("Rendu impossible", failure);
    }

    private static void Render(string folder)
    {
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Clear();
        var theme = Environment.GetEnvironmentVariable("RESURECTPHONE_THEME") ?? "Windows11";
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        { Source = new Uri($"pack://application:,,,/ResurectPhone;component/Themes/{theme}.xaml", UriKind.Absolute) });
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        { Source = new Uri("pack://application:,,,/ResurectPhone;component/Views/Shared.xaml", UriKind.Absolute) });

        var phone = new FakeN9Connection { HasPairing = false };
        var discovery = new FakeDiscovery { N9Plugged = false };
        var journal = new ActivityJournal();
        var interaction = new N9ConsentTests.FakeInteraction();
        var session = new N9Session(discovery, phone, interaction, journal);
        var shell = new ShellViewModel(discovery, session, new FakePrompts { Accept = false }, journal,
            new NoAndroid(), new NoAndroidInteraction()) { AutomaticDetection = false };
        var window = new MainWindow { DataContext = shell, Width = 1240, Height = 820, Left = -20000, Top = 0, ShowInTaskbar = false };
        window.Show();

        void Save(string name)
        {
            Pump();
            window.UpdateLayout();
            Pump();
            var content = (FrameworkElement)window.Content;
            var scale = 1.0;
            var bitmap = new RenderTargetBitmap((int)(content.ActualWidth * scale), (int)(content.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(content);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(folder, name + ".png"));
            encoder.Save(stream);
        }

        Save("01-accueil");
        discovery.N9Plugged = true;
        session.AutoDiscoverN9Async().GetAwaiter().GetResult();
        Save("02-accueil-n9-branche");
        shell.OpenFamily(PhoneFamily.NokiaN9);
        Save("03-n9-a-autoriser");
        phone.HasPairing = true;
        session.ConnectN9Command.Execute(null);
        Pump();
        Save("04-n9-pret-brancher");

        void Open(string title, string file)
        {
            shell.SelectedItem = shell.NavItems.Single(item => item.Title == title);
            Pump();
            Save(file);
        }

        Open("État du téléphone", "05-etat");
        Open("Remise en service complète", "06-remise-en-service");
        Open(N9Functions.Internet.Title, "07-internet");
        Open(N9Functions.Store.Title, "08-boutique");
        Open(N9Functions.Gps.Title, "09-gps");
        Open("Applications", "10-applications");
        Open("Réseaux Wi-Fi", "11-wifi");
        Open("Accès et sécurité", "12-acces");
        Open("Revenir en arrière", "13-retour-arriere");
        Open("Appels et SMS", "07a-appels-sms");
        Open("Date et heure", "07b-date-heure");
        Open("Noyaux", "14a-noyaux");
        Open("ROM", "14c-rom");
        Open("Ajouter ou retirer", "14b-ajouter-retirer");
        Open(N9Functions.Kernel.Title, "14-noyau");
        Open(N9Functions.DeveloperTools.Title, "15-outils");
        Open("Journal", "16-journal");
        shell.OpenFamily(PhoneFamily.Android);
        Pump();
        Save("17-android");
        shell.OpenFamily(PhoneFamily.WindowsPhone);
        Pump();
        Save("18-windows-phone");

        var dialog = new ResurectPhone.App.Dialogs.ConfirmChangeDialog(N9Functions.Internet.ToChangeSummary())
        { Left = -20000, ShowInTaskbar = false };
        dialog.Show();
        Pump();
        dialog.UpdateLayout();
        var dialogBitmap = new RenderTargetBitmap((int)dialog.ActualWidth, (int)dialog.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        dialogBitmap.Render(dialog);
        var dialogEncoder = new PngBitmapEncoder();
        dialogEncoder.Frames.Add(BitmapFrame.Create(dialogBitmap));
        using (var stream = File.Create(Path.Combine(folder, "19-recapitulatif.png")))
            dialogEncoder.Save(stream);
        dialog.Close();
        window.Close();
    }

    private static void Pump()
    {
        for (var i = 0; i < 5; i++)
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () => frame.Continue = false);
            Dispatcher.PushFrame(frame);
        }
    }

    private sealed class NoAndroid : ResurectPhone.Core.Android.IAndroidTaskManagerService
    {
        public bool IsAdbAvailable => false;
        public Task<IReadOnlyList<ResurectPhone.Core.Android.AndroidDeviceIdentity>> DiscoverDevicesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ResurectPhone.Core.Android.AndroidDeviceIdentity>>([]);
        public Task<ResurectPhone.Core.Android.AndroidProcessSnapshot> CaptureAsync(string serial, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public Task<ResurectPhone.Core.Android.AndroidMemoryReleaseResult> ReleaseMemoryAsync(string serial, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class NoAndroidInteraction : IAndroidTaskManagerInteraction
    {
        public bool ConfirmMemoryRelease() => false;
    }
}
