using System.Windows;
using System.Windows.Media;
using ResurectPhone.App.Presentation;

namespace ResurectPhone.App.Dialogs;

/// <summary>
/// The summary shown before any change on a phone: what changes, what does not, the risk and
/// the way back. "Annuler" is the default button: pressing Enter never changes the phone.
/// </summary>
public partial class ConfirmChangeDialog : Window
{
    public ConfirmChangeDialog(ChangeSummary summary)
    {
        InitializeComponent();
        Title = summary.Title;
        Heading.Text = summary.Title;
        Introduction.Text = summary.Introduction;
        ChangesList.ItemsSource = summary.Changes;
        if (summary.Unchanged is { Count: > 0 } unchanged)
        {
            UnchangedPanel.Visibility = Visibility.Visible;
            UnchangedText.Text = string.Join("\n", unchanged);
        }
        RiskLabel.Text = ChangeSummary.RiskLabel(summary.Risk);
        RiskText.Text = summary.RiskText;
        var (background, border) = summary.Risk switch
        {
            ChangeRisk.None or ChangeRisk.Low => ("#DFF6DD", "#9FD89F"),
            ChangeRisk.Moderate => ("#FFF4CE", "#E6C76B"),
            _ => ("#FDE7E9", "#E8A3AA")
        };
        RiskBorder.Background = (Brush)new BrushConverter().ConvertFromString(background)!;
        RiskBorder.BorderBrush = (Brush)new BrushConverter().ConvertFromString(border)!;
        RollbackText.Text = summary.Rollback;
        ConfirmButton.Content = summary.ConfirmLabel;
        if (summary.DoubleConfirmation is { } confirmation)
        {
            DoubleCheck.Visibility = Visibility.Visible;
            DoubleCheckText.Text = confirmation;
            ConfirmButton.IsEnabled = false;
        }

        var area = SystemParameters.WorkArea;
        MaxHeight = Math.Min(MaxHeight, area.Height);
    }

    private void DoubleCheck_Changed(object sender, RoutedEventArgs e) =>
        ConfirmButton.IsEnabled = DoubleCheck.IsChecked == true;

    private void Confirm_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
