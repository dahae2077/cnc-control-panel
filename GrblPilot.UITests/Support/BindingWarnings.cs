/*
 * BindingWarnings.cs - part of GrblPilot UI tests
 *
 * Catches WPF data-binding failures while a scenario runs. Compiled bindings in the views catch typos
 * in a view's own paths, but a binding inside a DataTemplate, or one whose data arrives later, only
 * resolves at runtime — and until it does, it silently shows nothing
 * (docs/avalonia-app-review.md, finding C-1; carried over from the Avalonia head's own sink).
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Diagnostics;
using System.Windows.Diagnostics;

namespace GrblPilot.UITests.Support;

/// <summary>
/// Collects WPF's binding diagnostics: every scenario asserts it produced none, so a broken path shows
/// up as a failing scenario instead of a panel that quietly stays empty.
/// </summary>
public static class BindingWarnings
{
    private static readonly Collector Sink = new();
    private static bool _installed;

    /// <summary>Starts collecting (idempotent — the trace source is process-wide).</summary>
    public static void Start()
    {
        if (_installed)
            return;

        PresentationTraceSources.Refresh();

        TraceSource source = PresentationTraceSources.DataBindingSource;
        source.Listeners.Add(Sink);
        source.Switch.Level = SourceLevels.Warning;

        _installed = true;
    }

    /// <summary>The binding warnings seen so far.</summary>
    public static IReadOnlyList<string> Messages
    {
        get
        {
            lock (Sink.Seen)
                return Sink.Seen.ToList();
        }
    }

    /// <summary>Forgets what was collected, so the next scenario starts with a clean slate.</summary>
    public static void Clear()
    {
        lock (Sink.Seen)
            Sink.Seen.Clear();
    }

    private sealed class Collector : TraceListener
    {
        public List<string> Seen { get; } = new();

        public override void Write(string? message) => Append(message);

        public override void WriteLine(string? message) => Append(message);

        private void Append(string? message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            lock (Seen)
            {
                // WPF raises several lines per failure; the first one names the binding.
                if (Seen.Count < 200)
                    Seen.Add(message.Trim());
            }
        }
    }
}
