using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace GrblPilot.E2ETests.Support;

/// <summary>
/// Drives the headless window with real input events, so scenarios exercise the click /
/// key bindings the user does instead of invoking commands directly.
/// </summary>
public static class E2EInput
{
    /// <summary>Left-clicks <paramref name="control"/>.</summary>
    public static void Click(Window window, Control control)
    {
        Point point = HitPoint(window, control);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        PumpFrame();
    }

    /// <summary>
    /// Left-clicks a point of the window: for controls whose parts answer differently, such as
    /// the view cube in the corner of the viewport.
    /// </summary>
    public static void ClickAt(Window window, Point point)
    {
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        PumpFrame();
    }

    /// <summary>Types <paramref name="text"/> into the focused control.</summary>
    public static void Type(Window window, Control control, string text)
    {
        control.Focus();
        PumpFrame();
        window.KeyTextInput(text);
        PumpFrame();
    }

    /// <summary>Types <paramref name="text"/> into the focused control and presses Enter.</summary>
    public static void TypeAndEnter(Window window, Control control, string text)
    {
        Type(window, control, text);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        PumpFrame();
    }

    /// <summary>
    /// Pumps the dispatcher and forces a render tick. Headless rendering is driven by the
    /// test, so layout and binding results only appear after this runs.
    /// </summary>
    public static void PumpFrame()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    }

    /// <summary>
    /// Pumps until <paramref name="condition"/> holds. Returns false on timeout, letting the
    /// caller assert with a useful message instead of hanging the run.
    /// <para>
    /// A frame is pumped <i>before</i> each check, so a condition that has just become true
    /// is also reflected in the rendered tree — reading the UI right after this returns sees
    /// up-to-date text.
    /// </para>
    /// </summary>
    public static bool WaitFor(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            PumpFrame();

            if (condition())
                return true;

            Thread.Sleep(25);
        }

        PumpFrame();
        return condition();
    }

    /// <summary>
    /// Pumps frames for <paramref name="duration"/> with no condition to wait for — used to
    /// observe what a held button does while time passes.
    /// </summary>
    public static void PumpFor(TimeSpan duration)
    {
        var deadline = DateTime.UtcNow + duration;
        while (DateTime.UtcNow < deadline)
        {
            PumpFrame();
            Thread.Sleep(25);
        }
    }

    /// <summary>Centre of a control in window coordinates, for input dispatch.</summary>
    private static Point CentreOf(Window window, Control control)
    {
        Point? topLeft = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window);
        if (topLeft is not { } point)
            throw new InvalidOperationException($"{control.GetType().Name} is not attached to the window.");

        return point;
    }

    /// <summary>
    /// A point inside <paramref name="control"/> that the hit test actually resolves to it.
    /// <para>
    /// The centre is preferred, which is what the toolbar and panel buttons answer to. The buttons
    /// in the job bar do not: that bar is docked in the space left between the side panels, so its
    /// transform and the hit test disagree — a click aimed at the visual centre lands beside the
    /// button and the window swallows it. Its rectangle is scanned (closest point to the centre
    /// first), so scenarios keep driving real mouse input instead of calling commands directly.
    /// </para>
    /// </summary>
    private static Point HitPoint(Window window, Control control)
    {
        Point centre = CentreOf(window, control);
        if (Hits(window, centre, control))
            return centre;

        if (control.TranslatePoint(new Point(0, 0), window) is not { } origin)
            return centre;

        Point best = centre;
        double bestDistance = double.MaxValue;

        for (int y = 0; y < control.Bounds.Height; y += 2)
        {
            for (int x = 0; x < control.Bounds.Width; x += 2)
            {
                var candidate = new Point(origin.X + x, origin.Y + y);
                double distance = Math.Abs(x - control.Bounds.Width / 2)
                                  + Math.Abs(y - control.Bounds.Height / 2);

                if (distance < bestDistance && Hits(window, candidate, control))
                {
                    best = candidate;
                    bestDistance = distance;
                }
            }
        }

        return best;
    }

    /// <summary>Whether the hit test at <paramref name="point"/> resolves on <paramref name="control"/>.</summary>
    private static bool Hits(Window window, Point point, Control control)
    {
        for (Visual? visual = window.InputHitTest(point) as Visual;
             visual is not null;
             visual = visual.Parent as Visual)
        {
            if (ReferenceEquals(visual, control))
                return true;
        }

        return false;
    }
}
