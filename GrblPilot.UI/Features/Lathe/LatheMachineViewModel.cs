/*
 * LatheMachineViewModel.cs - part of ioSender UI library
 *
 * The console's machine view: the bar in the chuck, what the cuts so far have left of it, where the
 * tool stands, and how far the slides go.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Lathe;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Lathe;

/// <summary>
/// The picture of the machine doing the job: one bar, the cuts taken off it, the tool where the
/// controller says it stands, and the stroke the operator's own lathe has.
/// </summary>
/// <remarks>
/// <para>
/// Built by Core (<see cref="ILatheSceneBuilder"/>) from the same material builder the program's cuts
/// come from, so what is on screen cannot promise a cut the program would not make. Nothing is drawn
/// until a bar is chucked: the console opens on an empty machine, which is the honest picture of a
/// lathe with nothing in it.
/// </para>
/// <para>
/// What is taken off the bar is decided here and nowhere else: a cut is recorded when a button runs it
/// (<see cref="Take"/>) and, for a sequence, as the machine reaches each step
/// (<see cref="TakeThrough"/>). A move, the spindle, a pause or a note takes nothing off, so nothing is
/// recorded for it — otherwise the picture would say more had been cut than has been.
/// </para>
/// <para>
/// The controller's reports arrive on the link's receive thread and are marshalled before the picture
/// is touched. A stationary machine keeps reporting the same position, so a report that says nothing
/// new is dropped rather than redrawing for nothing — which is what makes a jog show up as the tool
/// moving and nothing else.
/// </para>
/// </remarks>
public partial class LatheMachineViewModel : ObservableObject
{
    private readonly LathePaletteViewModel _palette;
    private readonly ILatheSceneBuilder _scenes;
    private readonly IControllerProtocol _controller;
    private readonly IMachineState _machine;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILocalizationService? _localization;

    /// <summary>The cuts taken off the bar, in the order they were taken.</summary>
    private readonly List<LatheStep> _taken = [];

    /// <summary>The bar in the chuck, or nothing until the operator says what they put in it.</summary>
    private LatheStock _stock = LatheStock.None;

    /// <summary>Where the controller last said the tool stands, or null before it has said.</summary>
    private LatheTool? _tool;

    /// <summary>How far the machine's own slides go, as the controller reports it.</summary>
    private LatheTravel _travel = LatheTravel.None;

    /// <summary>The picture of the machine doing the job — what the bar looks like now.</summary>
    private LatheScene _scene = LatheScene.Empty;

    /// <summary>
    /// The last step of the sequence that has been taken off the bar, counted from zero (-1 for none).
    /// </summary>
    /// <remarks>
    /// A running sequence is reported by the program line the machine has reached, which says which
    /// step is under the tool; everything up to and including it is what the picture shows as cut. It
    /// is reset when a run starts, so running the same program twice takes the cuts twice — which is
    /// what the machine does.
    /// </remarks>
    private int _takenThrough = -1;

    /// <summary>Builds the machine view on the palette's numbers and the controller's reports.</summary>
    /// <param name="palette">The action and numbers the picture is drawn from.</param>
    /// <param name="scenes">Core's scene builder — the same material builder the program uses.</param>
    /// <param name="controller">Where the tool position and the machine's stroke come from.</param>
    /// <param name="machine">The machine view the controller keeps up to date.</param>
    /// <param name="dispatcher">How a report from the link's thread reaches the UI thread.</param>
    /// <param name="localization">The operator's language, or none before a view has registered one.</param>
    public LatheMachineViewModel(LathePaletteViewModel palette, ILatheSceneBuilder scenes,
                                 IControllerProtocol controller, IMachineState machine,
                                 IUiDispatcher? dispatcher = null, ILocalizationService? localization = null)
    {
        _palette = palette ?? throw new ArgumentNullException(nameof(palette));
        _scenes = scenes ?? throw new ArgumentNullException(nameof(scenes));
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        _machine = machine ?? throw new ArgumentNullException(nameof(machine));
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();
        _localization = localization;

        // The picture follows what the action on screen would do and what the settings are: turning the
        // diameter of the bar in the chuck is turning a different bar, so the picture has to show the
        // one that is there.
        _palette.Changed += (_, _) => Redraw();

        // The controller's report is what makes a jog move the tool: it is a position report like any
        // other, so the picture cannot disagree with the DRO.
        _controller.StateChanged += OnStateChanged;

        Redraw();
    }

    /// <summary>Raised when the picture changed, so what is said about the job can be said again.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised with the line the console should show as what it last did.</summary>
    public event EventHandler<string>? StatusChanged;

    /// <summary>
    /// The picture of the machine doing the job: the bar in the chuck, what the cuts taken so far have
    /// left of it, where the tool stands, and how far the slides go.
    /// </summary>
    public LatheScene Scene => _scene;

    /// <summary>Whether a bar is chucked — the machine view is an empty machine until one is.</summary>
    public bool HasStock => _stock.IsUsable;

    /// <summary>Whether the controller has told us how far the machine's slides go.</summary>
    public bool HasStroke => _travel.IsKnown;

    /// <summary>
    /// The machine's stroke in the operator's own words, or empty while the controller has not said.
    /// </summary>
    /// <remarks>
    /// Grbl stores the travel limits in machine coordinates, where the machine origin sits at the top of
    /// the travel — so the two numbers are the ones the operator set in their own controller
    /// (<c>$130</c> and <c>$132</c>), which is exactly what makes the picture of the machine
    /// <em>their</em> machine.
    /// </remarks>
    public string StrokeText => _travel.IsKnown
        ? string.Format(CultureInfo.CurrentCulture, Text("Lathe_StrokeFormat", "Stroke X {0} · Z {1} mm"),
            _travel.Cross.ToString("0.#", CultureInfo.CurrentCulture),
            _travel.Bed.ToString("0.#", CultureInfo.CurrentCulture))
        : string.Empty;

    /// <summary>How far the slides go, as the controller reports it — what a warning is measured against.</summary>
    public LatheTravel Travel => _travel;

    // ── The bar in the chuck ────────────────────────────

    /// <summary>
    /// Chucks a bar of the sizes on screen, which is what the machine view draws in the jaws from then
    /// on. Until one is added the picture is an empty machine: a lathe job is one piece of material, so
    /// there is nothing to cut until the operator says what they have put in the chuck.
    /// </summary>
    [RelayCommand]
    private void AddStock()
    {
        LatheParameters numbers = _palette.Parameters;

        if (numbers.StockDiameter <= 0 || numbers.StockLength <= 0)
        {
            Say(Text("Lathe_StockNeedsSize", "A bar needs a diameter and a length, both over zero."));
            return;
        }

        _stock = new LatheStock(numbers.StockDiameter, numbers.StockLength);

        // A new bar is a new job: the cuts the last one took are not on this one.
        _taken.Clear();
        _takenThrough = -1;
        Redraw();

        Say(string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_StockAddedFormat", "A Ø{0} × {1} mm bar is chucked."),
            numbers.StockDiameter.ToString("0.###", CultureInfo.CurrentCulture),
            numbers.StockLength.ToString("0.###", CultureInfo.CurrentCulture)));
    }

    /// <summary>Takes the bar back out: the machine view is an empty machine again.</summary>
    [RelayCommand]
    private void RemoveStock()
    {
        _stock = LatheStock.None;

        // Nothing is being cut any more, so the cuts that were taken are not on a bar that is not there.
        _taken.Clear();
        _takenThrough = -1;
        Redraw();

        Say(Text("Lathe_StockRemoved", "The bar is out of the chuck."));
    }

    // ── What the machine has taken off the bar ──────────

    /// <summary>Records that a cut has been taken off the bar, and redraws what is left.</summary>
    /// <remarks>
    /// Only cuts are recorded: a rapid, the spindle, a pause or a note takes nothing off, so adding them
    /// would leave the picture saying more had been cut than has been.
    /// </remarks>
    /// <param name="step">The step the machine just ran.</param>
    public void Take(LatheStep step)
    {
        ArgumentNullException.ThrowIfNull(step);

        if (step.Operation is null)
            return;

        _taken.Add(step);
        Redraw();
    }

    /// <summary>
    /// Records that the sequence's steps up to <paramref name="step"/> have been taken off the bar, for
    /// the machine view to draw. A step that cuts nothing takes nothing off, which the view settles.
    /// </summary>
    /// <param name="step">The step under the tool, counted from zero (-1 for none).</param>
    /// <param name="steps">The sequence's rows, in the order they are taken.</param>
    public void TakeThrough(int step, IReadOnlyList<LatheStepViewModel> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);

        for (int index = _takenThrough + 1; index <= step && index < steps.Count; index++)
            Take(steps[index].Step);

        _takenThrough = Math.Max(_takenThrough, step);
    }

    /// <summary>
    /// A run is starting: it takes the bar from where it is. The cuts of the run before it were taken
    /// off the bar as it was then and are already in the picture, so this run's steps are taken as the
    /// machine reaches them.
    /// </summary>
    public void Restart() => _takenThrough = -1;

    /// <summary>
    /// Redraws the bar from the steps a sequence holds — what the console calls after a step is taken
    /// back out. The picture shows the job that is left, so undoing a misheard cut does not leave the
    /// bar wearing it.
    /// </summary>
    /// <param name="steps">The cuts still in the sequence, in the order they are taken.</param>
    public void ShowCuts(IEnumerable<LatheStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);

        _taken.Clear();
        _takenThrough = -1;

        foreach (LatheStep step in steps)
        {
            if (step.Operation is not null)
                _taken.Add(step);
        }

        Redraw();
    }

    // ── Drawing it ──────────────────────────────────────

    /// <summary>
    /// Draws the machine view again from the bar, the cuts taken off it and where the tool stands.
    /// </summary>
    /// <remarks>
    /// A bar that is already chucked follows the sizes on screen: turning the diameter of the bar in the
    /// chuck is turning a different bar, so the picture has to show the one that is there. Nothing is
    /// rebuilt here when there is no bar: the scene then is an empty machine, which is what the operator
    /// sees until they add one.
    /// </remarks>
    private void Redraw()
    {
        LatheParameters numbers = _palette.Parameters;

        if (_stock.IsUsable)
            _stock = new LatheStock(numbers.StockDiameter, numbers.StockLength);

        _scene = _scenes.Build(_stock, _taken, _palette.Cut, numbers, _tool, _travel);

        OnPropertyChanged(nameof(Scene));
        OnPropertyChanged(nameof(HasStock));
        OnPropertyChanged(nameof(HasStroke));
        OnPropertyChanged(nameof(StrokeText));

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Takes where the controller says the tool stands, and how far its slides go, into the picture.
    /// </summary>
    /// <remarks>
    /// A stationary machine keeps reporting the same position (four times a second in this app), so a
    /// report that says nothing new is dropped rather than redrawing the picture for nothing.
    /// </remarks>
    private void OnStateChanged(object? sender, ControllerState report)
    {
        Point6D work = report.ComputedWorkPosition;
        var tool = new LatheTool { Z = work.Z, Diameter = work.X };
        var travel = new LatheTravel(_machine.MaxTravel.X, _machine.MaxTravel.Z);

        // Reports arrive on the link's receive thread; the picture is drawn from the UI thread.
        _dispatcher.Post(() =>
        {
            if (Same(tool, _tool) && travel == _travel)
                return;

            _tool = tool;
            _travel = travel;
            Redraw();
        });
    }

    /// <summary>Whether two tool positions are the same point.</summary>
    private static bool Same(LatheTool a, LatheTool? b) =>
        b is not null && a.Z == b.Z && a.Diameter == b.Diameter;

    /// <summary>Says what the console last did, in the one line the operator reads.</summary>
    private void Say(string text) => StatusChanged?.Invoke(this, text);

    /// <summary>A UI string in the operator's language (see <see cref="LatheNames.Text"/>).</summary>
    private string Text(string key, string fallback) => LatheNames.Text(_localization, key, fallback);
}
