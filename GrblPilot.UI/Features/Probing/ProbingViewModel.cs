/*
 * ProbingViewModel.cs - part of ioSender UI library
 *
 * The probing widget's state: which way the probe travels, how far and how fast, the probe it runs, and
 * the work zero its result sets.
 *
 * v0.03 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.GCode;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Probing;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.Jog;
using GrblPilot.UI.Services;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.UI.Features.Probing;

/// <summary>
/// The probing widget: the direction the probe travels, the numbers it travels with, the one action
/// that runs it, and the work zero the result sets.
/// </summary>
/// <remarks>
/// <para>
/// The direction is one of six (<c>+X −X +Y −Y +Z −Z</c>) and the view lays them out the way the jog pad
/// is laid out, so the operator picks one with a fingertip instead of opening a drop-down, which on a
/// touch panel is tap-open-tap-item. It is held here rather than left in the control because the probe
/// command that reads it belongs to this ViewModel.
/// </para>
/// <para>
/// A probe is one line down the link, not a program: it is run by <see cref="IProbeRunner"/> and the
/// answer is what the panel shows. Nothing is streamed here, and nothing is left waiting — the runner
/// comes back on the controller's answer, on an alarm, on a refusal, or on a timeout, and the operator
/// can stop the move with <see cref="CancelProbeCommand"/>.
/// </para>
/// <para>
/// The result is a <b>machine</b> position, which is what the controller reports. Setting the work zero
/// does not depend on it: <c>G10 L20</c> takes where the machine is standing, so the number the operator
/// types is what the probed point should <em>read</em> — a touch plate's thickness, or an edge finder's
/// radius.
/// </para>
/// </remarks>
public partial class ProbingViewModel : ObservableObject, IClosableDialog
{
    /// <summary>Probe feed in mm/min. Slow: the tool is being driven into the work by itself.</summary>
    private const double DefaultFeedRate = 50d;

    /// <summary>How far the probe is allowed to travel, in mm.</summary>
    public const double DefaultDistance = 10d;

    private readonly IProbeRunner _probe;
    private readonly IControllerProtocol _controller;
    private readonly ILocalizationService? _localization;
    private readonly IMachineOperationState? _operationState;

    /// <summary>The probe in flight, so <see cref="CancelProbeCommand"/> can end its wait.</summary>
    private CancellationTokenSource? _running;

    /// <summary>What the last probe asked for, and what it answered — the pair a work zero is set from.</summary>
    private ProbeRequest? _lastRequest;
    private ProbeResult? _lastResult;

    public ProbingViewModel(IProbeRunner probe, IControllerProtocol controller,
                            ILocalizationService? localization = null,
                            IMachineOperationState? operationState = null)
    {
        _probe = probe;
        _controller = controller;
        _localization = localization;
        _operationState = operationState;

        if (_operationState is not null)
        {
            _operationState.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(IMachineOperationState.CanProbe)
                    or nameof(IMachineOperationState.Current))
                {
                    StartProbeCommand.NotifyCanExecuteChanged();
                }
            };
        }
    }

    /// <summary>
    /// Closes the dialog this panel is hosted in. Assigned by <see cref="IWindowService"/>; a panel
    /// hosted outside a dialog (a view test) keeps it null and the close button does nothing.
    /// </summary>
    public Action? OnClose { get; set; }

    /// <summary>Close the probing dialog — the panel is a modal now, so it needs its own way out.</summary>
    [RelayCommand]
    private void Close() => OnClose?.Invoke();

    // ── The jog panel the dialog carries ────────────────

    /// <summary>The jog panel's ViewModel; assigned by the shell — see <see cref="Jog"/>.</summary>
    private JogViewModel? _jog;

    /// <summary>
    /// The jog panel's ViewModel, shown beside the probe so the operator can move the head between
    /// probes: the modal blocks the shell's own jog panel, and positioning before a probe is part of
    /// the same setup step. The shell assigns it (a feature never reaches into another feature's
    /// ViewModel) — the same join as <see cref="GrblPilot.UI.Features.Jog.JogViewModel.ProbingRequested"/>,
    /// in the other direction. Null (a panel hosted on its own, as some tests do) leaves the column
    /// out rather than showing dead keys.
    /// </summary>
    public JogViewModel? Jog
    {
        get => _jog;
        set
        {
            if (SetProperty(ref _jog, value))
                OnPropertyChanged(nameof(HasJog));
        }
    }

    /// <summary>Whether the dialog has a jog panel to show.</summary>
    public bool HasJog => _jog is not null;

    // ── Direction pad ───────────────────────────────────

    /// <summary>
    /// The direction the probe travels — the pad's own codes, <c>+X</c> … <c>-Z</c>. Straight down by
    /// default: that is the axis a probe is set up on first (tool length, or a touch-off on the work).
    /// </summary>
    [ObservableProperty]
    private string _direction = "-Z";

    /// <summary>
    /// Choose the direction the probe travels; the pad's buttons carry one direction each. A code that is
    /// not one of the six is ignored rather than stored, so <see cref="Direction"/> is always runnable.
    /// </summary>
    [RelayCommand]
    private void SelectDirection(string? code)
    {
        if (ProbeDirections.FromCode(code) is not null)
            Direction = code!;
    }

    // ── What the probe looks for ────────────────────────

    /// <summary>
    /// <c>true</c> for a release probe (<c>G38.4</c>) — travelling until contact is <b>lost</b>. The
    /// touch-off is the other radio of the pair and the machine's usual one.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTouch))]
    private bool _isRelease;

    /// <summary>Travel until the probe signals (<c>G38.2</c>) — the default, and the other radio.</summary>
    public bool IsTouch => !IsRelease;

    /// <summary>Pick what the probe looks for; the two radio buttons carry one kind each.</summary>
    [RelayCommand]
    private void SelectKind(string? kind) =>
        IsRelease = string.Equals(kind, nameof(ProbeKind.Away), StringComparison.Ordinal);

    // ── The numbers the probe travels with ──────────────

    /// <summary>Probe feed in mm/min.</summary>
    [ObservableProperty]
    private double _feedRate = DefaultFeedRate;

    /// <summary>How far the probe may travel, in mm. The limit, not the destination.</summary>
    [ObservableProperty]
    private double _maxDistance = DefaultDistance;

    /// <summary>
    /// What the probed point should read once it becomes the work zero: a touch plate's thickness, or a
    /// stylus' radius. Zero for a surface that <em>is</em> the work zero.
    /// </summary>
    [ObservableProperty]
    private double _probeOffset;

    // ── State ───────────────────────────────────────────

    /// <summary>While a probe is in flight: the start button is spent and the stop button is the way out.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartProbeCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelProbeCommand))]
    private bool _isProbing;

    partial void OnIsProbingChanged(bool value)
    {
        _operationState?.SetProbing(value);
    }

    /// <summary>The sentence under the buttons: where the probe touched, or why it did not.</summary>
    [ObservableProperty]
    private string _resultText = string.Empty;

    /// <summary>Whether there is a result to show at all.</summary>
    [ObservableProperty]
    private bool _hasResult;

    /// <summary>Whether the last probe <b>touched</b> — the result is dressed as a success or as a failure.</summary>
    [ObservableProperty]
    private bool _isSuccess;

    /// <summary>A work zero can only be set from a probe that touched something.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SetZeroCommand))]
    private bool _canSetZero;

    private bool CanStart => !IsProbing && (_operationState?.CanProbe ?? true);

    private bool CanCancel => IsProbing;

    // ── Commands ────────────────────────────────────────

    /// <summary>
    /// Run the probe. The panel does not wait on the move itself: the runner answers when the controller
    /// does, and the numbers the request was built from are fixed at the moment the button was pressed.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartProbeAsync(CancellationToken ct)
    {
        if (ProbeDirections.FromCode(Direction) is not { } direction)
        {
            ShowResult(Text("Probing_NeedDirection", "Choose the direction the probe travels first."), success: false);
            return;
        }

        var request = new ProbeRequest(direction, MaxDistance, FeedRate,
                                       IsRelease ? ProbeKind.Away : ProbeKind.Toward);

        if (!request.IsValid)
        {
            ShowResult(Text("Probing_NeedNumbers", "The feed and the travel must both be greater than zero."),
                       success: false);
            return;
        }

        _lastRequest = request;
        _lastResult = null;
        _running = CancellationTokenSource.CreateLinkedTokenSource(ct);

        IsProbing = true;
        CanSetZero = false;
        ShowResult(Text("Probing_Running", "Probing…"), success: false);

        try
        {
            ProbeResult result = await _probe.RunAsync(request, _running.Token);

            _lastResult = result;
            ShowResult(Describe(result), result.Success);
            CanSetZero = result.Success;
        }
        finally
        {
            _running.Dispose();
            _running = null;
            IsProbing = false;
        }
    }

    /// <summary>
    /// Stop the probe where it stands. A probe is a motion like a jog, and jog cancel is what a
    /// controller aborts one with — an aborted probe never reports, so the wait is ended here rather
    /// than by anything the controller sends.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCancel))]
    private async Task CancelProbeAsync()
    {
        await _controller.JogCancelAsync();
        _running?.Cancel();
    }

    /// <summary>
    /// Set the work zero from the probed point. <c>G10 L20</c> takes the machine's <b>current</b> position
    /// — the tool is standing on the surface the probe found — and makes it read as the offset the
    /// operator typed, so a 10 mm plate leaves the work's top face reading zero.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSetZero))]
    private async Task SetZeroAsync(CancellationToken ct)
    {
        if (_lastRequest is not { } request || _lastResult is not { Success: true })
            return;

        string line = WorkZeroCommand.Build(request.Direction, ProbeOffset);
        await _controller.SendLineAsync(line, ct);

        ShowResult(Text("Probing_ZeroSet", "The work zero was set from the probed point.") + $" ({line})",
                   success: true);
    }

    // ── Internals ───────────────────────────────────────

    /// <summary>The sentence the result line carries. The wording follows the selected language.</summary>
    private string Describe(ProbeResult result) => result.Outcome switch
    {
        ProbeOutcome.Contact =>
            Text("Probing_Contact", "The probe touched at") + " " + Position(result.Position),

        ProbeOutcome.NoContact =>
            Text("Probing_NoContact", "No contact within the travel — the surface is further away than the distance."),

        ProbeOutcome.AlreadyTripped =>
            Text("Probing_AlreadyTripped",
                 "The probe was already signalling before the move — the tool is touching something, or the probe is disconnected."),

        ProbeOutcome.Rejected =>
            Text("Probing_Rejected", "The controller refused the probe") + Detail(result),

        _ => Text("Probing_Aborted", "The probe did not finish") + Detail(result),
    };

    /// <summary>A machine position, the way the controller reported it.</summary>
    private static string Position(Point6D point) => string.Create(CultureInfo.InvariantCulture,
        $"X {point.X:0.000}  Y {point.Y:0.000}  Z {point.Z:0.000}");

    private string Detail(ProbeResult result)
    {
        if (string.IsNullOrEmpty(result.Detail))
            return string.Empty;

        if (GrblMessageCatalog.TryDescribeProtocolLine(result.Detail, out string key, out string fallback))
            return $" ({Text(key, fallback)})";

        return $" ({result.Detail})";
    }

    private void ShowResult(string text, bool success)
    {
        ResultText = text;
        IsSuccess = success;
        HasResult = !string.IsNullOrEmpty(text);
    }

    private string Text(string key, string fallback) => _localization?.GetString(key, fallback) ?? fallback;
}
