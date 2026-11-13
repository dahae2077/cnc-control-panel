/*
 * MillingWorkflow.cs - part of ioSender UI library
 *
 * The job as the console builds it: the stock, the cutter, one operation at a time, and the numbers
 * the advisor recommends for it.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Milling;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// The console's job under construction: what has been answered so far, and what the answers add up to.
/// </summary>
/// <remarks>
/// <para>
/// The conversation asks one question at a time; this is the answer to all of them so far. Keeping it
/// out of the ViewModel means the numbers can be read and asserted without a conversation around them —
/// the stock is the stock, the accepted operation is in <see cref="Job"/>, and a step taken back takes
/// exactly one operation out.
/// </para>
/// <para>
/// The advisor is asked, never obeyed: <see cref="Advise"/> returns the recommendation for the
/// operator to read, and only <see cref="Accept"/> writes it into the parameters and the job. The
/// spindle policy is the job's (<see cref="MillingSpindleControl.Manual"/> by default), so applying a
/// recommendation leaves the spindle to the operator.
/// </para>
/// </remarks>
public sealed class MillingWorkflow
{
    private readonly MillingAdvisor _advisor;
    private readonly IMillingProgramGenerator _generator;
    private readonly MillingSpindleControl _spindle;

    /// <summary>Builds the workflow on the advisor that recommends and the CAM that turns the job into GCode.</summary>
    /// <param name="advisor">The recommendation for a material and a cutter.</param>
    /// <param name="generator">The CAM the job's own program comes from.</param>
    /// <param name="spindle">Who starts the spindle — the job carries this into every program.</param>
    public MillingWorkflow(MillingAdvisor advisor, IMillingProgramGenerator generator,
                           MillingSpindleControl spindle = MillingSpindleControl.Manual)
    {
        _advisor = advisor ?? throw new ArgumentNullException(nameof(advisor));
        _generator = generator ?? throw new ArgumentNullException(nameof(generator));
        _spindle = spindle;

        Job = new MillingJob { Stock = Stock, SpindleControl = spindle };
    }

    /// <summary>The block on the table; 100 × 50 × 20 until the operator says otherwise.</summary>
    public MillingStock Stock { get; private set; } = new() { Width = 100, Height = 50, Thickness = 20 };

    /// <summary>The stock answered last time, for "지난번과 같게".</summary>
    public MillingStock? LastStock { get; private set; }

    /// <summary>The cutter in the spindle; a 6 mm end mill to start with.</summary>
    public MillingTool Tool { get; private set; } = new() { Kind = MillingToolKind.EndMill, Diameter = 6 };

    /// <summary>The material the last recommendation was made for.</summary>
    public MillingMaterial Material { get; private set; } = MillingMaterial.Aluminium;

    /// <summary>The shape being set up, or null before ④ is answered.</summary>
    public MillingOperation? Shape { get; private set; }

    /// <summary>The numbers the shape is being cut with — the operator's until the advice is accepted.</summary>
    public MillingParameters? Parameters { get; private set; }

    /// <summary>The recommendation for the shape and the material, or null before ⑤ is answered.</summary>
    public MillingAdvice? Advice { get; private set; }

    /// <summary>The setup: the stock and the operations accepted so far, in cutting order.</summary>
    public MillingJob Job { get; private set; }

    /// <summary>The operation accepted last, so "같은 작업 한 번 더" has something to repeat.</summary>
    public MillingOperationSpec? Last { get; private set; }

    /// <summary>Whether the operation being set up has already joined the job.</summary>
    public bool Accepted { get; private set; }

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

    /// <summary>Records the cutter; its diameter is also what the parameters are generated with.</summary>
    public void SetTool(MillingTool tool)
    {
        ArgumentNullException.ThrowIfNull(tool);

        if (!tool.IsValid)
            return;

        Tool = tool;

        if (Parameters is MillingParameters parameters)
            Parameters = parameters with { ToolDiameter = tool.Diameter };
    }

    /// <summary>
    /// Starts a new operation on the stock: the shape, and the sizes it is cut with to begin with.
    /// </summary>
    /// <param name="shape">The pattern to cut.</param>
    public void Start(MillingOperation shape)
    {
        Shape = shape;
        Parameters = Defaults(shape);
        Advice = null;
        Accepted = false;
    }

    /// <summary>
    /// Works out the recommendation for a material and keeps it, without touching the numbers yet.
    /// </summary>
    /// <param name="material">The material the operator named.</param>
    public MillingAdvice Advise(MillingMaterial material)
    {
        if (Shape is not MillingOperation shape || Parameters is not MillingParameters parameters)
            throw new InvalidOperationException("A recommendation needs a shape and its sizes.");

        Material = material;
        Advice = _advisor.Recommend(shape, material, Tool, parameters);
        return Advice;
    }

    /// <summary>
    /// Recommends the same cut slower — the console's "더 천천히": a smaller step-down and the feeds in
    /// proportion, with the pass count worked out again.
    /// </summary>
    public MillingAdvice Slower()
    {
        if (Advice is not MillingAdvice advice || Parameters is not MillingParameters parameters)
            throw new InvalidOperationException("There is no recommendation to slow down.");

        double stepDown = Math.Max(0.1, Math.Round(advice.StepDown * 0.7, 3));

        Advice = advice with
        {
            StepDown = stepDown,
            FeedRate = Math.Max(30, Math.Round(advice.FeedRate * 0.7, 0)),
            PlungeFeedRate = Math.Max(20, Math.Round(advice.PlungeFeedRate * 0.7, 0)),
            Passes = parameters.Depth > 0 ? (int)Math.Ceiling(parameters.Depth / stepDown) : 0,
        };

        return Advice;
    }

    /// <summary>Sets the depth the operator entered on the keypad, in millimetres below the top.</summary>
    public void SetDepth(double depth)
    {
        if (Parameters is MillingParameters parameters && depth > 0)
            Parameters = parameters with { Depth = depth };
    }

    /// <summary>Sets the cutting feed the operator entered, in millimetres per minute.</summary>
    public void SetFeed(double feed)
    {
        if (Parameters is MillingParameters parameters && feed > 0)
            Parameters = parameters with { FeedRate = feed };
    }

    /// <summary>
    /// Takes the advice: writes it into the numbers, builds the operation and puts it into the job.
    /// </summary>
    /// <returns>The operation that joined the job.</returns>
    public MillingOperationSpec Accept()
    {
        if (Shape is not MillingOperation shape
            || Parameters is not MillingParameters parameters
            || Advice is not MillingAdvice advice)
        {
            throw new InvalidOperationException("There is no operation to accept.");
        }

        MillingParameters applied = advice.ApplyTo(parameters, _spindle);
        MillingOperationSpec spec = new() { Operation = shape, Parameters = applied, Tool = Tool };

        Job = Job.Add(spec);
        Parameters = applied;
        Last = spec;
        Accepted = true;

        return spec;
    }

    /// <summary>Puts the last accepted operation into the job a second time: "같은 작업 한 번 더".</summary>
    public bool Repeat()
    {
        if (Last is not MillingOperationSpec spec)
            return false;

        Job = Job.Add(spec);
        return true;
    }

    /// <summary>Takes the last operation back out — the console walking a step back out of ⑥.</summary>
    public void Unwind()
    {
        if (!Accepted || Job.Operations.Count == 0)
            return;

        Job = Job.RemoveAt(Job.Operations.Count - 1);
        Accepted = false;
    }

    /// <summary>The operation being set up, before it joins the job — what the read-back describes.</summary>
    public MillingOperationSpec? Draft() =>
        Shape is MillingOperation shape && Parameters is MillingParameters parameters
            ? new MillingOperationSpec { Operation = shape, Parameters = parameters, Tool = Tool }
            : null;

    /// <summary>The program for the whole job as it stands, or the generator's refusal.</summary>
    public MillingProgram Program() => _generator.Generate(Job);

    /// <summary>
    /// The program the read-back is timed from: the operation being set up with the advice as written —
    /// what the operator is about to get, not what the job holds yet.
    /// </summary>
    public MillingProgram ReadBack()
    {
        if (Shape is not MillingOperation shape
            || Parameters is not MillingParameters parameters
            || Advice is not MillingAdvice advice)
        {
            return MillingProgram.Invalid(MillingError.InvalidDimensions);
        }

        return _generator.Generate(shape, advice.ApplyTo(parameters, _spindle));
    }

    /// <summary>
    /// The sizes a shape starts at: the stock's own for a facing or a contour, half of it for a pocket,
    /// so the first read-back is a cut the block can actually take.
    /// </summary>
    private MillingParameters Defaults(MillingOperation shape)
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
}
