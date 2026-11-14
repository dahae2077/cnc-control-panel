/*
 * MillingSetup.cs - part of ioSender UI library
 *
 * The job as the milling screen builds it: the stock, the cutter, the material, and the operations
 * added so far.
 *
 * v0.02 / 2026-11-14 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Milling;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// The setup the milling screen is building: what is on the table, what cuts it, and the operations
/// that have joined the job.
/// </summary>
/// <remarks>
/// <para>
/// The advisor is asked, never obeyed: the screen asks <see cref="MillingAdvisor"/> for a recommendation,
/// shows it, and writes it into the numbers only when the operator presses the button. The spindle policy
/// is the job's (<see cref="MillingSpindleControl.Manual"/> by default), so a recommendation leaves the
/// spindle to the operator.
/// </para>
/// <para>
/// Kept out of the ViewModel so the job can be read and asserted without a screen around it — the stock is
/// the stock, an added operation is in <see cref="Job"/>, and a repeat puts the same spec in twice. The job
/// is immutable: every change replaces it.
/// </para>
/// </remarks>
public sealed class MillingSetup
{
    private readonly MillingSpindleControl _spindle;

    /// <summary>Builds the setup empty, on the shipped 100 × 50 × 20 block and a 6 mm end mill.</summary>
    /// <param name="spindle">Who starts the spindle — the job carries this into every program.</param>
    public MillingSetup(MillingSpindleControl spindle = MillingSpindleControl.Manual)
    {
        _spindle = spindle;
        Job = new MillingJob { Stock = Stock, SpindleControl = spindle };
    }

    /// <summary>The block on the table; 100 × 50 × 20 until the operator says otherwise.</summary>
    public MillingStock Stock { get; private set; } = new() { Width = 100, Height = 50, Thickness = 20 };

    /// <summary>The stock answered last time, kept for a screen that offers "지난번과 같게".</summary>
    public MillingStock? LastStock { get; private set; }

    /// <summary>The cutter in the spindle; a 6 mm end mill to start with.</summary>
    public MillingTool Tool { get; private set; } = new() { Kind = MillingToolKind.EndMill, Diameter = 6 };

    /// <summary>The material the recommendation is worked out for.</summary>
    public MillingMaterial Material { get; private set; } = MillingMaterial.Aluminium;

    /// <summary>The operations added so far, in cutting order, with the stock they are cut out of.</summary>
    public MillingJob Job { get; private set; }

    /// <summary>The operation added last, so "같은 작업 한 번 더" has something to repeat.</summary>
    public MillingOperationSpec? Last { get; private set; }

    /// <summary>Who starts the spindle.</summary>
    public MillingSpindleControl SpindleControl => _spindle;

    /// <summary>Records the stock; a stock with a zero side is refused and leaves the old one in place.</summary>
    /// <returns>Whether the stock was taken.</returns>
    public bool SetStock(MillingStock stock)
    {
        ArgumentNullException.ThrowIfNull(stock);

        if (!stock.IsValid)
            return false;

        Stock = stock;
        LastStock = stock;
        Job = Job with { Stock = stock };
        return true;
    }

    /// <summary>Records the cutter; a cutter without a diameter leaves the old one in place.</summary>
    public void SetTool(MillingTool tool)
    {
        ArgumentNullException.ThrowIfNull(tool);

        if (!tool.IsValid)
            return;

        Tool = tool;
    }

    /// <summary>Records the material the next recommendation is asked for.</summary>
    public void SetMaterial(MillingMaterial material) => Material = material;

    /// <summary>
    /// Adds one operation to the job — the screen's "작업 추가".
    /// </summary>
    /// <param name="operation">The pattern to cut.</param>
    /// <param name="parameters">The numbers it is cut with.</param>
    /// <returns>The operation that joined the job.</returns>
    public MillingOperationSpec Add(MillingOperation operation, MillingParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        var spec = new MillingOperationSpec { Operation = operation, Parameters = parameters, Tool = Tool };

        // The safe height travels with the job: the multi-operation program uses it between operations,
        // and the operator set it on the operation they were just editing.
        Job = Job.Add(spec) with { SafeZ = parameters.SafeZ };
        Last = spec;

        return spec;
    }

    /// <summary>Puts the last added operation into the job a second time: "같은 작업 한 번 더".</summary>
    /// <returns>Whether there was an operation to repeat.</returns>
    public bool Repeat()
    {
        if (Last is not MillingOperationSpec spec)
            return false;

        Job = Job.Add(spec);
        return true;
    }

    /// <summary>Takes one operation back out of the job.</summary>
    /// <returns>Whether there was an operation at that place.</returns>
    public bool RemoveAt(int index)
    {
        if (index < 0 || index >= Job.Operations.Count)
            return false;

        Job = Job.RemoveAt(index);
        Last = Job.Operations.Count > 0 ? Job.Operations[^1] : null;
        return true;
    }

    /// <summary>
    /// Moves one operation to another place in the cutting order — the list's up and down arrows. The
    /// operator chose the order, so nothing else may sort it.
    /// </summary>
    /// <param name="from">The operation's place now.</param>
    /// <param name="to">The place it takes.</param>
    /// <returns>Whether there were operations at both places.</returns>
    public bool Move(int from, int to)
    {
        if (from == to)
            return false;

        if (from < 0 || from >= Job.Operations.Count || to < 0 || to >= Job.Operations.Count)
            return false;

        Job = Job.Move(from, to);
        return true;
    }

    /// <summary>
    /// Puts the operation being edited back in the place it came from — the list's "고치기". The cutter
    /// is the one on the screen, so a job whose cutter was changed is edited as a whole, not patched.
    /// </summary>
    /// <param name="index">The operation's place in the cutting order.</param>
    /// <param name="operation">The pattern to cut.</param>
    /// <param name="parameters">The numbers it is cut with.</param>
    /// <returns>Whether there was an operation at that place.</returns>
    public bool ReplaceAt(int index, MillingOperation operation, MillingParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        if (index < 0 || index >= Job.Operations.Count)
            return false;

        var spec = new MillingOperationSpec { Operation = operation, Parameters = parameters, Tool = Tool };

        Job = Job.Replace(index, spec) with { SafeZ = parameters.SafeZ };
        Last = Job.Operations[^1];
        return true;
    }

    /// <summary>
    /// Changes one operation's numbers in place, keeping its pattern and its cutter — the row's own
    /// inline edit, for a depth or a feed that was simply mistyped.
    /// </summary>
    /// <param name="index">The operation's place in the cutting order.</param>
    /// <param name="parameters">The numbers that take the old ones' place.</param>
    /// <returns>Whether there was an operation at that place.</returns>
    public bool Retune(int index, MillingParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        if (index < 0 || index >= Job.Operations.Count)
            return false;

        MillingOperationSpec spec = Job.Operations[index] with { Parameters = parameters };

        Job = Job.Replace(index, spec) with { SafeZ = parameters.SafeZ };
        Last = Job.Operations[^1];
        return true;
    }

    /// <summary>Empties the job — the stock and the cutter stay as they are.</summary>
    public void Clear()
    {
        Job = Job with { Operations = [] };
        Last = null;
    }

    /// <summary>
    /// The sizes a shape starts at: the stock's own for a facing or a contour, half of it for a pocket,
    /// so the first program is a cut the block can actually take.
    /// </summary>
    /// <param name="shape">The pattern the numbers are for.</param>
    public MillingParameters Defaults(MillingOperation shape)
    {
        // Two millimetres is what a first cut is taken at; a thin block is not cut through in one go.
        double depth = Math.Max(0.1, Math.Min(2, Stock.Thickness / 2));
        MillingParameters parameters = new() { ToolDiameter = Tool.Diameter, Depth = depth, SafeZ = 5 };
        double narrow = Math.Min(Stock.Width, Stock.Height);

        return shape switch
        {
            MillingOperation.Face or MillingOperation.Contour =>
                parameters with { Width = Stock.Width, Height = Stock.Height },

            MillingOperation.RectangularPocket => parameters with
            {
                Width = Math.Max(Tool.Diameter * 2, Math.Round(Stock.Width / 2, 3)),
                Height = Math.Max(Tool.Diameter * 2, Math.Round(Stock.Height / 2, 3)),
            },

            MillingOperation.CircularPocket => parameters with
            {
                Diameter = Math.Max(Tool.Diameter * 2, Math.Round(narrow / 2, 3)),
            },

            MillingOperation.Slot => parameters with
            {
                SlotLength = Math.Max(Tool.Diameter, Math.Round(Stock.Width / 2, 3)),
            },

            _ => parameters,
        };
    }

    /// <summary>
    /// Recommends the same cut slower — "더 천천히": a smaller step-down and the feeds in proportion,
    /// with the pass count worked out again.
    /// </summary>
    /// <param name="advice">The recommendation being slowed down.</param>
    /// <param name="parameters">The operation's numbers, for the depth the passes are counted over.</param>
    public static MillingAdvice Slower(MillingAdvice advice, MillingParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(advice);
        ArgumentNullException.ThrowIfNull(parameters);

        double stepDown = Math.Max(0.1, Math.Round(advice.StepDown * 0.7, 3));

        return advice with
        {
            StepDown = stepDown,
            FeedRate = Math.Max(30, Math.Round(advice.FeedRate * 0.7, 0)),
            PlungeFeedRate = Math.Max(20, Math.Round(advice.PlungeFeedRate * 0.7, 0)),
            Passes = parameters.Depth > 0 ? (int)Math.Ceiling(parameters.Depth / stepDown) : 0,
        };
    }
}
