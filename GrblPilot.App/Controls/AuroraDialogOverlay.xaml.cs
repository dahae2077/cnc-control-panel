using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace GrblPilot.App.Controls;

/// <summary>Semantic accent tone for <see cref="AuroraDialogOverlay"/>.</summary>
public enum AuroraDialogTone
{
    /// <summary>Default blue-indigo-violet Aurora Focus ring.</summary>
    Aurora,

    /// <summary>Amber warning / caution ring (e.g. soft reset).</summary>
    Amber,

    /// <summary>Red-orange danger / alarm ring.</summary>
    Danger,
}

/// <summary>
/// Reusable Aurora Focus modal overlay dialog control.
/// Hosts a gradient ring card, optional icon badge, title, optional close button,
/// description well or custom <see cref="BodyContent"/>, and an <see cref="ActionsContent"/> slot
/// whose content keeps the caller's <see cref="FrameworkElement.DataContext"/>.
/// </summary>
public partial class AuroraDialogOverlay : UserControl
{
    public static readonly DependencyProperty ToneProperty =
        DependencyProperty.Register(nameof(Tone), typeof(AuroraDialogTone), typeof(AuroraDialogOverlay),
            new PropertyMetadata(AuroraDialogTone.Aurora));

    public static readonly DependencyProperty DialogWidthProperty =
        DependencyProperty.Register(nameof(DialogWidth), typeof(double), typeof(AuroraDialogOverlay),
            new PropertyMetadata(640d));

    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(AuroraDialogOverlay),
            new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty TitleFontSizeProperty =
        DependencyProperty.Register(nameof(TitleFontSize), typeof(double), typeof(AuroraDialogOverlay),
            new PropertyMetadata(38d));

    public static readonly DependencyProperty DescriptionProperty =
        DependencyProperty.Register(nameof(Description), typeof(string), typeof(AuroraDialogOverlay),
            new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty IconGlyphProperty =
        DependencyProperty.Register(nameof(IconGlyph), typeof(string), typeof(AuroraDialogOverlay),
            new PropertyMetadata(null));

    public static readonly DependencyProperty ShowCloseButtonProperty =
        DependencyProperty.Register(nameof(ShowCloseButton), typeof(bool), typeof(AuroraDialogOverlay),
            new PropertyMetadata(false));

    public static readonly DependencyProperty CloseCommandProperty =
        DependencyProperty.Register(nameof(CloseCommand), typeof(ICommand), typeof(AuroraDialogOverlay),
            new PropertyMetadata(null));

    public static readonly DependencyProperty TitleAutomationIdProperty =
        DependencyProperty.Register(nameof(TitleAutomationId), typeof(string), typeof(AuroraDialogOverlay),
            new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty DescriptionAutomationIdProperty =
        DependencyProperty.Register(nameof(DescriptionAutomationId), typeof(string), typeof(AuroraDialogOverlay),
            new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty CloseAutomationIdProperty =
        DependencyProperty.Register(nameof(CloseAutomationId), typeof(string), typeof(AuroraDialogOverlay),
            new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty BodyContentProperty =
        DependencyProperty.Register(nameof(BodyContent), typeof(object), typeof(AuroraDialogOverlay),
            new PropertyMetadata(null));

    public static readonly DependencyProperty ActionsContentProperty =
        DependencyProperty.Register(nameof(ActionsContent), typeof(object), typeof(AuroraDialogOverlay),
            new PropertyMetadata(null));

    public AuroraDialogOverlay() => InitializeComponent();

    public AuroraDialogTone Tone
    {
        get => (AuroraDialogTone)GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }

    public double DialogWidth
    {
        get => (double)GetValue(DialogWidthProperty);
        set => SetValue(DialogWidthProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public double TitleFontSize
    {
        get => (double)GetValue(TitleFontSizeProperty);
        set => SetValue(TitleFontSizeProperty, value);
    }

    public string Description
    {
        get => (string)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public string? IconGlyph
    {
        get => (string?)GetValue(IconGlyphProperty);
        set => SetValue(IconGlyphProperty, value);
    }

    public bool ShowCloseButton
    {
        get => (bool)GetValue(ShowCloseButtonProperty);
        set => SetValue(ShowCloseButtonProperty, value);
    }

    public ICommand? CloseCommand
    {
        get => (ICommand?)GetValue(CloseCommandProperty);
        set => SetValue(CloseCommandProperty, value);
    }

    public string TitleAutomationId
    {
        get => (string)GetValue(TitleAutomationIdProperty);
        set => SetValue(TitleAutomationIdProperty, value);
    }

    public string DescriptionAutomationId
    {
        get => (string)GetValue(DescriptionAutomationIdProperty);
        set => SetValue(DescriptionAutomationIdProperty, value);
    }

    public string CloseAutomationId
    {
        get => (string)GetValue(CloseAutomationIdProperty);
        set => SetValue(CloseAutomationIdProperty, value);
    }

    public object? BodyContent
    {
        get => GetValue(BodyContentProperty);
        set => SetValue(BodyContentProperty, value);
    }

    public object? ActionsContent
    {
        get => GetValue(ActionsContentProperty);
        set => SetValue(ActionsContentProperty, value);
    }
}

/// <summary>Collapses an element when its bound string is null or empty.</summary>
public sealed class EmptyStringToCollapsedConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.IsNullOrEmpty(value as string) ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
