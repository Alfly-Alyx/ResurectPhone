using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using ResurectPhone.App.Presentation;
using ResurectPhone.App.Presentation.N9;

namespace ResurectPhone.App.Views;

/// <summary>Colours of a status: "fg" text, "bg" soft background, "dot" strong fill.</summary>
public sealed class ToneBrushConverter : IValueConverter
{
    private static SolidColorBrush Brush(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }

    private static readonly Dictionary<(StatusTone, string), Brush> Brushes = new()
    {
        [(StatusTone.Success, "fg")] = Brush("#0E700E"),
        [(StatusTone.Success, "bg")] = Brush("#DFF6DD"),
        [(StatusTone.Success, "dot")] = Brush("#13A10E"),
        [(StatusTone.Attention, "fg")] = Brush("#8A5300"),
        [(StatusTone.Attention, "bg")] = Brush("#FFF4CE"),
        [(StatusTone.Attention, "dot")] = Brush("#E3A21A"),
        [(StatusTone.Critical, "fg")] = Brush("#B3261E"),
        [(StatusTone.Critical, "bg")] = Brush("#FDE7E9"),
        [(StatusTone.Critical, "dot")] = Brush("#D13438"),
        [(StatusTone.Working, "fg")] = Brush("#005A9E"),
        [(StatusTone.Working, "bg")] = Brush("#E5F1FB"),
        [(StatusTone.Working, "dot")] = Brush("#0067C0"),
        [(StatusTone.Neutral, "fg")] = Brush("#5C5C5C"),
        [(StatusTone.Neutral, "bg")] = Brush("#F0F0F0"),
        [(StatusTone.Neutral, "dot")] = Brush("#A0A0A0")
    };

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        Brushes[(value is StatusTone tone ? tone : StatusTone.Neutral, parameter as string ?? "fg")];

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Visible when the value is true, a non-empty text, or a non-empty list. "invert" reverses it.</summary>
public sealed class VisibleWhenConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var visible = value switch
        {
            bool flag => flag,
            int count => count != 0,
            string text => !string.IsNullOrWhiteSpace(text),
            ICollection collection => collection.Count > 0,
            null => false,
            _ => true
        };
        if (parameter as string == "invert")
            visible = !visible;
        return visible ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Glyph of a wizard step: a tick when done, its number otherwise.</summary>
public sealed class StepMarkConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is WizardStep step ? step.IsDone ? "" : step.Number.ToString(CultureInfo.CurrentCulture) : string.Empty;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Tone of a wizard step.</summary>
public sealed class StepToneConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is StepState state ? state switch
        {
            StepState.Done => StatusTone.Success,
            StepState.Current => StatusTone.Working,
            _ => StatusTone.Neutral
        } : StatusTone.Neutral;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
