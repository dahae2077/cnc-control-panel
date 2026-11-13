/*
 * MillingConsoleSetup.cs - part of ioSender UI library
 *
 * ① to ⑤: the stock, the cutter, the zero, the shape and the numbers — the conversation that decides
 * what will be cut.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Milling;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// The first five steps of the console: what is on the table, what cuts it, where zero is, and what the
/// cut numbers are.
/// </summary>
/// <remarks>
/// <para>
/// The answers are taken here and the sentences they earn are said here; the console is what decides
/// which question comes next and when the machine may move. Splitting it that way keeps one owner for the
/// step (<see cref="MillingConsoleViewModel"/>) and one owner for the setup
/// (<see cref="MillingWorkflow"/> plus the zero), which is also what lets a scenario read the job without
/// a conversation around it.
/// </para>
/// <para>
/// <see cref="AirRunInvalidated"/> is the console's warning that a trace no longer counts: a zero set
/// again, an operation taken back out, or a shape changed. The trace is of the job as it was, so the
/// console has to say "헛돌리기부터 다시 해야 합니다" and ask for it again.
/// </para>
/// </remarks>
public sealed class MillingConsoleSetup
{
    private readonly MillingWorkflow _workflow;
    private readonly MillingOriginViewModel _origin;
    private readonly IMillingLibrary _library;
    private readonly IMillingNarrator _narrator;

    /// <summary>Builds the setup on the job, the zero and the tables the console works with.</summary>
    public MillingConsoleSetup(MillingWorkflow workflow, MillingOriginViewModel origin,
                               IMillingLibrary library, IMillingNarrator narrator)
    {
        _workflow = workflow ?? throw new ArgumentNullException(nameof(workflow));
        _origin = origin ?? throw new ArgumentNullException(nameof(origin));
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _narrator = narrator ?? throw new ArgumentNullException(nameof(narrator));
    }

    /// <summary>Raised with a line the console should say.</summary>
    public event EventHandler<string>? Said;

    /// <summary>The job under construction.</summary>
    public MillingWorkflow Workflow => _workflow;

    /// <summary>The work zero.</summary>
    public MillingOriginViewModel Origin => _origin;

    /// <summary>The recommendation as the narrator said it — the question at ⑤.</summary>
    public string ReadBack { get; private set; } = string.Empty;

    /// <summary>Whether what has been answered has made an air run done earlier no longer true.</summary>
    public bool AirRunInvalidated { get; private set; }

    /// <summary>Reads and clears <see cref="AirRunInvalidated"/>.</summary>
    public bool TakeInvalidation()
    {
        bool invalidated = AirRunInvalidated;
        AirRunInvalidated = false;
        return invalidated;
    }

    /// <summary>
    /// Takes one answer for a step in ①–⑤.
    /// </summary>
    /// <param name="prompt">The question the answer is for.</param>
    /// <param name="key">The pressed answer's key.</param>
    /// <param name="ct">Cancels the commands the answer sends.</param>
    /// <returns>The question to ask next, or null when there is nothing to move on to.</returns>
    public async Task<MillingPrompt?> TakeAsync(MillingPrompt prompt, string key, CancellationToken ct = default)
    {
        switch (prompt)
        {
            case MillingPrompt.Stock:
                return TakeStock(key);

            case MillingPrompt.Tool:
                return TakeTool(key);

            case MillingPrompt.Origin:
                return await TakeOriginXyAsync(key, ct).ConfigureAwait(false);

            case MillingPrompt.OriginZ:
                return await TakeOriginZAsync(key, ct).ConfigureAwait(false);

            case MillingPrompt.Shape:
                return TakeShape(key);

            case MillingPrompt.ShapeReview:
                return ReviewShape(key);

            case MillingPrompt.Material:
                return TakeMaterial(key);

            case MillingPrompt.Advice:
                return TakeAdvice(key);

            default:
                return null;
        }
    }

    /// <summary>
    /// What "되돌리기" means inside ①–⑤: the question before this one, with the operation taken out and the
    /// air run invalidated when the step taken back changes what would be cut.
    /// </summary>
    /// <param name="prompt">Where the conversation is.</param>
    /// <returns>The question to go back to, or null when there is nothing to undo here.</returns>
    public MillingPrompt? StepBack(MillingPrompt prompt)
    {
        switch (prompt)
        {
            case MillingPrompt.Stock:
                Say(MillingConsoleSpeech.NothingToUndo);
                return null;

            case MillingPrompt.Tool:
                Say(MillingConsoleSpeech.Undone(MillingConsoleSpeech.StepName(MillingConsoleStep.Stock)));
                return MillingPrompt.Stock;

            case MillingPrompt.Origin:
            case MillingPrompt.OriginZ:
                Say(MillingConsoleSpeech.Undone(MillingConsoleSpeech.StepName(MillingConsoleStep.Tool)));
                return MillingPrompt.Tool;

            case MillingPrompt.Shape:
                Say(MillingConsoleSpeech.Undone(MillingConsoleSpeech.StepName(MillingConsoleStep.Origin)));
                _origin.Reset();
                AirRunInvalidated = true;
                return MillingPrompt.Origin;

            case MillingPrompt.ShapeReview:
                Say(MillingConsoleSpeech.Undone(MillingConsoleSpeech.StepName(MillingConsoleStep.Shape)));
                _workflow.Start(_workflow.Shape ?? MillingOperation.Face);
                AirRunInvalidated = true;
                return MillingPrompt.Shape;

            case MillingPrompt.Material:
                Say(MillingConsoleSpeech.Undone(MillingConsoleSpeech.StepName(MillingConsoleStep.Shape)));
                return MillingPrompt.ShapeReview;

            case MillingPrompt.Advice:
                Say(MillingConsoleSpeech.Undone(MillingConsoleSpeech.StepName(MillingConsoleStep.CutSettings)));
                return MillingPrompt.Material;

            default:
                return null;
        }
    }

    /// <summary>Records a stock the operator typed on the keypad (the "직접 넣기" answer).</summary>
    /// <returns>The question to ask next.</returns>
    public MillingPrompt? EnterStock(double width, double height, double thickness)
    {
        var stock = new MillingStock { Width = width, Height = height, Thickness = thickness };

        if (!_workflow.SetStock(stock))
        {
            Say(MillingConsoleSpeech.StockInvalid);
            return null;
        }

        TakeStock(stock);
        return MillingPrompt.Tool;
    }

    /// <summary>Records a cutter the operator described with numbers (a diameter not on the palette).</summary>
    /// <returns>The question to ask next.</returns>
    public MillingPrompt? EnterTool(double diameter)
    {
        if (diameter <= 0)
            return null;

        TakeTool(new MillingTool { Kind = MillingToolKind.EndMill, Diameter = diameter });
        return MillingPrompt.Origin;
    }

    /// <summary>Sets the depth the operator entered, while the recommendation is on screen.</summary>
    /// <returns>The question to say again — the recommendation, with the new depth in it.</returns>
    public MillingPrompt? EnterDepth(double depth)
    {
        if (depth <= 0 || _workflow.Advice is not MillingAdvice advice)
            return null;

        _workflow.SetDepth(depth);
        ReadBack = ReadBackOf(advice);
        return MillingPrompt.Advice;
    }

    /// <summary>Sets the cutting feed the operator entered, while the recommendation is on screen.</summary>
    /// <returns>The question to say again — the recommendation, with the new feed in it.</returns>
    public MillingPrompt? EnterFeed(double feed)
    {
        if (feed <= 0 || _workflow.Advice is not MillingAdvice advice)
            return null;

        _workflow.SetFeed(feed);
        ReadBack = ReadBackOf(advice);
        return MillingPrompt.Advice;
    }

    // ── ① Stock ─────────────────────────────────────────

    private MillingPrompt? TakeStock(string key)
    {
        if (key == "stock:custom")
        {
            Say(MillingConsoleSpeech.StockCustomHint);
            return null;
        }

        MillingStock? stock = key switch
        {
            "stock:recommended" => new MillingStock { Width = 100, Height = 50, Thickness = 20 },
            "stock:last" => _workflow.LastStock,
            _ => null,
        };

        if (stock is null)
        {
            Say(MillingConsoleSpeech.NoLastStock);
            return null;
        }

        TakeStock(stock);
        return MillingPrompt.Tool;
    }

    private void TakeStock(MillingStock stock)
    {
        _workflow.SetStock(stock);
        Say(MillingConsoleSpeech.StockReadBack(stock));
    }

    // ── ② Tool ──────────────────────────────────────────

    private MillingPrompt? TakeTool(string key)
    {
        string[] parts = key.Split(':');

        if (parts.Length != 3
            || !Enum.TryParse(parts[1], out MillingToolKind kind)
            || !Enum.IsDefined(kind)
            || !double.TryParse(parts[2], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double diameter))
        {
            return null;
        }

        MillingTool tool = _library.Tools.FirstOrDefault(candidate =>
            candidate.Kind == kind && Math.Abs(candidate.Diameter - diameter) < 1e-9)
            ?? new MillingTool { Kind = kind, Diameter = diameter };

        TakeTool(tool);
        return MillingPrompt.Origin;
    }

    private void TakeTool(MillingTool tool)
    {
        _workflow.SetTool(tool);
        Say(MillingConsoleSpeech.ToolReadBack(tool));
    }

    // ── ③ Origin ────────────────────────────────────────

    private async Task<MillingPrompt?> TakeOriginXyAsync(string key, CancellationToken ct)
    {
        if (key != "origin:xy")
            return null;

        try
        {
            await _origin.ZeroXyAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Say(ex.Message);
            return null;
        }

        Say(MillingConsoleSpeech.OriginXyDone);
        return MillingPrompt.OriginZ;
    }

    private async Task<MillingPrompt?> TakeOriginZAsync(string key, CancellationToken ct)
    {
        if (key != "origin:z")
            return null;

        if (!_origin.State.XSet || !_origin.State.YSet)
        {
            Say(MillingConsoleSpeech.OriginXyNeeded);
            return MillingPrompt.Origin;
        }

        Say(MillingConsoleSpeech.OriginZDone);

        try
        {
            if (!await _origin.ZeroZAsync(ct).ConfigureAwait(false))
            {
                AirRunInvalidated = true;
                Say(MillingConsoleSpeech.OriginCheckFailed);
                return MillingPrompt.OriginZ;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Say(ex.Message);
            return null;
        }

        // A zero set again is a new place: whatever was traced above the stock was traced somewhere else.
        AirRunInvalidated = true;

        Say(MillingConsoleSpeech.OriginChecked);
        return MillingPrompt.Shape;
    }

    // ── ④ Shape ─────────────────────────────────────────

    private MillingPrompt? TakeShape(string key)
    {
        string[] parts = key.Split(':');

        if (parts.Length != 2 || !Enum.TryParse(parts[1], out MillingOperation shape) || !Enum.IsDefined(shape))
            return null;

        _workflow.Start(shape);
        return MillingPrompt.ShapeReview;
    }

    private MillingPrompt? ReviewShape(string key) => key switch
    {
        "shape:yes" => MillingPrompt.Material,
        "shape:edit" => EditShape(),
        _ => null,
    };

    private MillingPrompt? EditShape()
    {
        Say(MillingConsoleSpeech.ShapeEdit);
        return MillingPrompt.Shape;
    }

    // ── ⑤ Depth and feeds ───────────────────────────────

    private MillingPrompt? TakeMaterial(string key)
    {
        string[] parts = key.Split(':');

        if (parts.Length != 2 || !Enum.TryParse(parts[1], out MillingMaterial material) || !Enum.IsDefined(material))
            return null;

        MillingAdvice advice = _workflow.Advise(material);
        ReadBack = ReadBackOf(advice);

        // A recommendation that cannot be cut is said before it is offered, so "이대로" is never a trap.
        MillingSafetyIssue? blocking = advice.Issues
            .FirstOrDefault(issue => issue.Severity == MillingSafetySeverity.Blocking);

        if (blocking is not null)
            Say(_narrator.Explain(blocking));

        return MillingPrompt.Advice;
    }

    private MillingPrompt? TakeAdvice(string key)
    {
        switch (key)
        {
            case "advice:apply":
                _workflow.Accept();
                AirRunInvalidated = true;
                return MillingPrompt.AirRun;

            case "advice:slower":
                ReadBack = ReadBackOf(_workflow.Slower());
                return MillingPrompt.Advice;

            case "advice:custom":
                Say(MillingConsoleSpeech.CustomNumbers);
                return null;

            default:
                return null;
        }
    }

    /// <summary>The recommendation said back as the operator will hear it.</summary>
    private string ReadBackOf(MillingAdvice advice) =>
        _workflow.Draft() is MillingOperationSpec draft
            ? _narrator.ReadBack(draft, _workflow.Material, advice, _workflow.ReadBack(), _workflow.SpindleControl)
            : MillingConsoleSpeech.NoAdvice;

    private void Say(string text) => Said?.Invoke(this, text);
}
