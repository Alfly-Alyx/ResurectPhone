using System.Windows;
using System.Windows.Threading;
using ResurectPhone.App.Presentation;

namespace ResurectPhone.App;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _discoveryTimer = new() { Interval = TimeSpan.FromSeconds(5) };

    public MainWindow()
    {
        InitializeComponent();

        var workArea = SystemParameters.WorkArea;
        MaxWidth = workArea.Width;
        MaxHeight = workArea.Height;
        Width = Math.Min(Width, workArea.Width);
        Height = Math.Min(Height, workArea.Height);
        _discoveryTimer.Tick += async (_, _) =>
        {
            if (DataContext is ShellViewModel shell)
                await shell.AutoDiscoverAsync();
        };
        Loaded += async (_, _) =>
        {
            if (DataContext is not ShellViewModel shell || !shell.AutomaticDetection)
                return;
            _discoveryTimer.Start();
            await shell.AutoDiscoverAsync();
        };
        Closed += (_, _) =>
        {
            _discoveryTimer.Stop();
            (DataContext as ShellViewModel)?.Shutdown();
        };
    }
}
