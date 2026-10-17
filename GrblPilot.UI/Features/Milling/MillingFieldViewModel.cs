/*
 * MillingFieldViewModel.cs - part of ioSender UI library
 *
 * One number of the milling wizard, as the drawing shows it: the value the operator types on the
 * dimension line, and where on the drawing that line is.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using GrblPilot.Core.Milling;
using GrblPilot.UI.Controls;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// A parameter the drawing carries an input for: its value, its name, and where its dimension line is.
/// </summary>
/// <remarks>
/// <para>
/// The value is a string, and that is the point: the view decides when to commit it — Enter, or the box
/// losing focus — so typing "100" is one change to the wizard rather than three. A value that cannot be
/// read is put back, so the box shows what the wizard actually holds instead of text that means nothing.
/// </para>
/// <para>
/// The placement comes from the preview: the drawing says where the dimension for this parameter is
/// (<see cref="Place"/>), and an operation with no such dimension takes the box off the drawing
/// (<see cref="Unplace"/>) rather than leaving it somewhere meaningless.
/// </para>
/// </remarks>
public sealed class MillingFieldViewModel : ObservableObject, IDimensionField
{
    private readonly Func<double> _read;
    private readonly Action<double> _write;
    private readonly Func<string> _name;

    public MillingFieldViewModel(MillingField field, Func<string> name, Func<double> read, Action<double> write)
    {
        Field = field;
        _name = name ?? throw new ArgumentNullException(nameof(name));
        _read = read ?? throw new ArgumentNullException(nameof(read));
        _write = write ?? throw new ArgumentNullException(nameof(write));

        string member = field.ToString();
        AutomationId = $"milling.dim.{char.ToLowerInvariant(member[0])}{member[1..]}";
    }

    /// <summary>Which parameter this box edits.</summary>
    public MillingField Field { get; }

    /// <summary>The box's AutomationId, so a scenario reaches it by id rather than by its text.</summary>
    public string AutomationId { get; }

    /// <summary>What the box is called, in the operator's language — the short form it shows.</summary>
    public string Name => _name();

    /// <summary>
    /// The value as it is typed. Setting it does not write on every keystroke: the view commits, and only
    /// then does the wizard rebuild.
    /// </summary>
    public string Value
    {
        get => _read().ToString("0.###", CultureInfo.CurrentCulture);
        set
        {
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out double parsed))
                _write(parsed);

            // Push back whatever is now stored: a number the wizard could not read leaves the box showing
            // the value it does hold.
            OnPropertyChanged();
        }
    }

    // ── Where on the drawing the box goes ───────────────

    /// <summary>Whether the current operation draws a dimension for this parameter at all.</summary>
    public bool IsPlaced { get; private set; }

    /// <summary>Which view the dimension is drawn in.</summary>
    public MillingView View { get; private set; }

    /// <summary>Whether the line runs vertically — measuring Y in the plan, or the depth in the front view.</summary>
    public bool Vertical { get; private set; }

    /// <summary>The span's ends along the axis it measures.</summary>
    public double From { get; private set; }

    public double To { get; private set; }

    /// <summary>Where the line stands on the other axis.</summary>
    public double Station { get; private set; }

    /// <summary>Whether the view pushes the line outwards, clear of the block.</summary>
    public bool Outward { get; private set; }

    /// <summary>Put the box on a dimension line the preview drew.</summary>
    public void Place(MillingDimension dimension)
    {
        IsPlaced = true;
        View = dimension.View;
        Vertical = dimension.Vertical;
        From = dimension.From;
        To = dimension.To;
        Station = dimension.Station;
        Outward = dimension.Outward;

        OnPropertyChanged(nameof(IsPlaced));
    }

    /// <summary>Take the box off the drawing: this operation has no dimension for it.</summary>
    public void Unplace()
    {
        IsPlaced = false;
        OnPropertyChanged(nameof(IsPlaced));
    }
}
