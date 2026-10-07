/*
 * LatheMachineViewModel.cs - part of ioSender UI library
 *
 * The console's machine view: the bar in the chuck, what the cuts taken so far have left of it, where
 * the tool stands, and how far the machine's own slides go.
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using GrblPilot.Core.GCode;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Lathe;
using GrblPilot.Core.Machine;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Lathe;

/// <summary>
/// The picture of the machine doing the job, and the state it is drawn from.
/// </summary>
/// <remarks>
/// <para>
/// This is what turns the console from a GCode generator into an interactive one. It holds the bar
/// that is in the chuck and the cuts that have been <b>taken</b> off it — a step that ran, not a step
/// that was typed — and it follows the controller: the tool is drawn where the last status report said
/// it was, so a jog moves it and the picture agrees with the DRO, and the machine's own stroke
/// (<c>$130</c> across, <c>$132</c> along the bed) is read once the controller answers.
/// </para>
/// <para>
/// The picture itself is built by Core (<see cref="ILatheSceneBuilder"/>), from the same material
/// builder the program's cuts come from, so what is on screen cannot promise a cut the program would
/// not make.
/// </para>
/// <para>
/// Nothing here is streamed: <see cref="LatheViewModel"/> is what runs a step and then hands it over
/// with <see cref="Take"/>.
/// </para>
/// </remarks>
public partial class LatheMachineViewModel : ObservableObject, IDisposable
{
    private readonly ILatheSceneBuilder _scenes;
    private readonly IGrblProtocol _grbl;
    private readonly IMachineState _machine;
    private readonly ILocalizationService? _localization;
    private readonly IUiDispatcher _dispatcher;

    /// <summary>The cuts taken off the bar, in the order they were taken.</summary>
    private readonly List<LatheStep> _taken = [];

    private LatheStock _stock = LatheStock.None;
    private LatheOperation? _action;
    private LatheParameters _parameters = new();
    private LatheTool? _tool;
    private LatheTravel _travel = LatheTravel.None;
    private LatheScene _scene = LatheScene.Empty;

    /// <summary>Builds the view on the machine it is drawn from and the controller it follows.</summary>
    public LatheMachineViewModel(ILatheSceneBuilder scenes, IGrblProtocol grbl, IMachineState machine,
                                 ILocalizationService? localization = null,
                                 IUiDispatcher? dispatcher = null)
    {
        _scenes = scenes ?? throw new ArgumentNullException(nameof(scenes));
        _grbl = grbl ?? throw new ArgumentNullException(nameof(grbl));
        _machine = machine ?? throw new ArgumentNullException(nameof(machine));
        _localization = localization;
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();

        // Reports arrive on the link's receive thread; the picture is drawn from the UI thread.
        _grbl.StatusReportReceived += OnStatusReportReceived;
    }

    // ── What the view draws ─────────────────────────────

    /// <summary>The picture the machine view paints.</summary>
    public LatheScene Scene => _scene;

    /// <summary>Whether a bar is chucked — the picture is an empty machine until one is.</summary>
    public bool HasStock => _stock.IsUsable;

    /// <summary>How many cuts have been taken off the bar, so the operator can see it is being worked.</summary>
    public int CutsTaken => _taken.Count;

    /// <summary>Whether the controller has told us how far the machine's slides go.</summary>
    public bool HasStroke => _travel.IsKnown;

    /// <summary>
    /// The machine's stroke in the operator's own words, or empty while the controller has not said.
    /// </summary>
    /// <remarks>
    /// Grbl stores the travel limits in machine coordinates, where the machine origin sits at the top
    /// of the travel — so the numbers are the two the operator set in their own controller (<c>$130</c>
    /// and <c>$132</c>), which is exactly what makes the picture of the machine <em>their</em> machine.
    /// </remarks>
    public string StrokeText => _travel.IsKnown
        ? string.Format(CultureInfo.CurrentCulture, Text("Lathe_StrokeFormat", "Stroke X {0} · Z {1} mm"),
            N(_travel.Cross), N(_travel.Bed))
        : string.Empty;

    // ── Setting the bar up ──────────────────────────────

    /// <summary>
    /// Chucks a bar of the sizes the console is set to, which is what the picture draws from then on.
    /// </summary>
    /// <returns>False when the sizes cannot be a bar, so the console can say why.</returns>
    public bool AddStock()
    {
        if (_parameters.StockDiameter <= 0 || _parameters.StockLength <= 0)
            return false;

        _stock = new LatheStock(_parameters.StockDiameter, _parameters.StockLength);

        // A new bar is a new job: the cuts the last one took are not on this one.
        _taken.Clear();
        Rebuild();
        return true;
    }

    /// <summary>Takes the bar out of the chuck: the picture goes back to an empty machine.</summary>
    /// <remarks>
    /// The console is what presses this, because taking the bar out also moves the dimension boxes off
    /// the drawing — and the console is what knows where they go.
    /// </remarks>
    public void RemoveStock()
    {
        _stock = LatheStock.None;
        _taken.Clear();
        Rebuild();
    }

    // ── What the console tells it ───────────────────────

    /// <summary>
    /// The action the palette is set to and the sizes it would be taken with: what the dashed line
    /// aims at. Called on every rebuild of the console, so the picture follows the numbers.
    /// </summary>
    public void Update(LatheOperation? action, LatheParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        _action = action;
        _parameters = parameters;

        // A bar that is already chucked follows the sizes on screen: changing the diameter of the bar
        // in the chuck is turning a different bar, and the picture has to show the one that is there.
        if (_stock.IsUsable)
            _stock = new LatheStock(parameters.StockDiameter, parameters.StockLength);

        Rebuild();
    }

    /// <summary>Records that a cut has been taken off the bar, and redraws what is left.</summary>
    /// <remarks>
    /// Only cuts are recorded: a rapid, the spindle, a pause or a note takes nothing off, so adding
    /// them would leave the count of cuts saying more than has been cut.
    /// </remarks>
    public void Take(LatheStep step)
    {
        ArgumentNullException.ThrowIfNull(step);

        if (step.Operation is null)
            return;

        _taken.Add(step);
        Rebuild();
    }

    // ── Following the controller ────────────────────────

    /// <summary>
    /// Take where the controller says the tool is, and how far its slides go, into the picture.
    /// </summary>
    /// <remarks>
    /// A stationary machine keeps reporting the same position (four times a second in this app), so a
    /// report that says nothing new is dropped rather than redrawing the picture for nothing. This is
    /// the whole of what jogging does to the view: a jog is a report like any other, so the tool is
    /// drawn where the machine says it is and the picture cannot disagree with the DRO.
    /// </remarks>
    public void Follow(GrblStateReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        Point6D work = report.ComputedWorkPosition;
        var tool = new LatheTool { Z = work.Z, Diameter = work.X };
        var travel = new LatheTravel(_machine.MaxTravel.X, _machine.MaxTravel.Z);

        _dispatcher.Post(() =>
        {
            if (Same(tool, _tool) && travel == _travel)
                return;

            _tool = tool;
            _travel = travel;
            Rebuild();
        });
    }

    /// <summary>Reports arrive on the link's receive thread; the picture is drawn from the UI thread.</summary>
    private void OnStatusReportReceived(object? sender, GrblStateReport report) => Follow(report);

    /// <summary>Whether two tool positions are the same point.</summary>
    private static bool Same(LatheTool a, LatheTool? b) =>
        b is not null && a.Z == b.Z && a.Diameter == b.Diameter;

    /// <summary>Draws the picture again from the bar, the cuts taken and where the tool stands.</summary>
    private void Rebuild()
    {
        _scene = _scenes.Build(_stock, _taken, _action, _parameters, _tool, _travel);

        OnPropertyChanged(nameof(Scene));
        OnPropertyChanged(nameof(HasStock));
        OnPropertyChanged(nameof(CutsTaken));
        OnPropertyChanged(nameof(HasStroke));
        OnPropertyChanged(nameof(StrokeText));
    }

    /// <summary>A number as a caption shows it.</summary>
    private static string N(double value) => (value == 0 ? 0 : value).ToString("0.#", CultureInfo.CurrentCulture);

    /// <summary>
    /// A UI string in the operator's language, falling back to English where no UI framework
    /// registered a service (unit tests, headless services).
    /// </summary>
    private string Text(string key, string fallback) => _localization?.GetString(key, fallback) ?? fallback;

    public void Dispose() => _grbl.StatusReportReceived -= OnStatusReportReceived;
}
