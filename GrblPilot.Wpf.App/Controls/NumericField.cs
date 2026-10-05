/*
 * NumericField.cs - part of ioSender App (WPF)
 *
 * A numeric entry field: a text box with a step-up/step-down spinner, bound to a value that stays
 * inside its bounds. Replaces Avalonia's NumericUpDown, which WPF does not have.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GrblPilot.UI.Controls;

namespace GrblPilot.Wpf.App.Controls;

/// <summary>
/// Entry field for one number, with spinner buttons (docs/wpf-migration-file-map.md R14).
/// </summary>
/// <remarks>
/// <para>
/// The arithmetic lives in <see cref="NumericFieldViewModel"/>; this control is the surface that shows
/// it. The dependency properties mirror the view model in both directions — a binding writes them, the
/// spinner writes the model — and they converge because the model only raises a change when the value
/// really changes (so a clamped round trip settles instead of looping).
/// </para>
/// <para>
/// The template binds <c>Text</c> with <c>UpdateSourceTrigger=PropertyChanged</c>: the value has to
/// follow typing, not focus (R22). Losing focus or pressing Enter runs <c>Commit</c>, which rewrites
/// the text from the value so a clamped entry becomes visible.
/// </para>
/// </remarks>
[TemplatePart(Name = TextBoxPart, Type = typeof(TextBox))]
public class NumericField : Control
{
    private const string TextBoxPart = "PART_TextBox";

    private readonly NumericFieldViewModel _model = new();
    private bool _mirroring;

    static NumericField()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(NumericField), new FrameworkPropertyMetadata(typeof(NumericField)));
    }

    /// <summary>Creates a field that keeps its view model in step.</summary>
    public NumericField()
    {
        _model.PropertyChanged += OnModelChanged;

        SetReadOnlyProperty(StepUpCommandPropertyKey, _model.StepUpCommand);
        SetReadOnlyProperty(StepDownCommandPropertyKey, _model.StepDownCommand);
        SetReadOnlyProperty(CommitCommandPropertyKey, _model.CommitCommand);
    }

    /// <summary>The value, always clamped to <see cref="Minimum"/>..<see cref="Maximum"/>.</summary>
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(NumericField),
        new FrameworkPropertyMetadata(
            0d, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnValueChanged));

    /// <summary>Lowest value the field accepts.</summary>
    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(double), typeof(NumericField),
        new FrameworkPropertyMetadata(double.NegativeInfinity,
            (d, e) => ((NumericField)d)._model.Minimum = (double)e.NewValue));

    /// <summary>Highest value the field accepts.</summary>
    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(NumericField),
        new FrameworkPropertyMetadata(double.PositiveInfinity,
            (d, e) => ((NumericField)d)._model.Maximum = (double)e.NewValue));

    /// <summary>How far the spinner buttons move the value.</summary>
    public static readonly DependencyProperty IncrementProperty = DependencyProperty.Register(
        nameof(Increment), typeof(double), typeof(NumericField),
        new FrameworkPropertyMetadata(1d,
            (d, e) => ((NumericField)d)._model.Increment = (double)e.NewValue));

    /// <summary>Digits shown after the decimal separator.</summary>
    public static readonly DependencyProperty DecimalPlacesProperty = DependencyProperty.Register(
        nameof(DecimalPlaces), typeof(int), typeof(NumericField),
        new FrameworkPropertyMetadata(0,
            (d, e) => ((NumericField)d)._model.DecimalPlaces = (int)e.NewValue));

    /// <summary>What the text box shows; typing it in parses as far as it can.</summary>
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(NumericField),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (d, e) =>
            {
                var field = (NumericField)d;

                if (!field._mirroring)
                    field._model.Text = e.NewValue as string ?? string.Empty;
            }));

    private static readonly DependencyPropertyKey StepUpCommandPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(StepUpCommand), typeof(ICommand),
            typeof(NumericField), new PropertyMetadata(null));

    private static readonly DependencyPropertyKey StepDownCommandPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(StepDownCommand), typeof(ICommand),
            typeof(NumericField), new PropertyMetadata(null));

    private static readonly DependencyPropertyKey CommitCommandPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(CommitCommand), typeof(ICommand),
            typeof(NumericField), new PropertyMetadata(null));

    /// <summary>Moves the value up by <see cref="Increment"/> (wired to the spinner).</summary>
    public ICommand StepUpCommand => (ICommand)GetValue(StepUpCommandPropertyKey.DependencyProperty);

    /// <summary>Moves the value down by <see cref="Increment"/> (wired to the spinner).</summary>
    public ICommand StepDownCommand => (ICommand)GetValue(StepDownCommandPropertyKey.DependencyProperty);

    /// <summary>Rewrites the text from the value; the template runs it on leave and on Enter.</summary>
    public ICommand CommitCommand => (ICommand)GetValue(CommitCommandPropertyKey.DependencyProperty);

    /// <summary>The value the operator is asking for.</summary>
    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>Lowest accepted value.</summary>
    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    /// <summary>Highest accepted value.</summary>
    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>Step size of the spinner.</summary>
    public double Increment
    {
        get => (double)GetValue(IncrementProperty);
        set => SetValue(IncrementProperty, value);
    }

    /// <summary>Digits shown after the decimal separator.</summary>
    public int DecimalPlaces
    {
        get => (int)GetValue(DecimalPlacesProperty);
        set => SetValue(DecimalPlacesProperty, value);
    }

    /// <summary>Text shown in the entry box.</summary>
    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>
    /// Pushes a model value into its dependency property. <c>SetCurrentValue</c> is used so an existing
    /// binding is updated rather than replaced — a cleared binding would silently detach the field.
    /// </summary>
    private void OnModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        switch (args.PropertyName)
        {
            case nameof(NumericFieldViewModel.Value):
                SetCurrentValue(ValueProperty, _model.Value);
                break;

            case nameof(NumericFieldViewModel.Text):
                _mirroring = true;
                SetCurrentValue(TextProperty, _model.Text);
                _mirroring = false;
                break;
        }
    }

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((NumericField)d)._model.Value = (double)e.NewValue;

    private void SetReadOnlyProperty(DependencyPropertyKey key, object value) =>
        SetValue(key, value);

    /// <inheritdoc />
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        if (GetTemplateChild(TextBoxPart) is TextBox box)
        {
            box.LostKeyboardFocus += (_, _) => _model.Commit();
            box.KeyDown += OnTextBoxKeyDown;
        }
    }

    private void OnTextBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            _model.Commit();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            _model.Revert();
            e.Handled = true;
        }
    }
}
