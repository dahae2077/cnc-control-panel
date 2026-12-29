/*
 * DebugWindowViewModel.cs - part of GrblPilot UI library
 *
 * ViewModel for the modeless debug log window: displays unhandled exceptions,
 * XAML binding errors, warnings and diagnostics entries with copy/clear support.
 */

using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Diagnostics;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.ToolWindows;

/// <summary>
/// Live diagnostics and error log window opened from Help → Debug Window.
/// Captures unhandled exceptions, XAML binding errors, warnings and traces routed
/// through <see cref="IDiagnosticsService"/>.
/// </summary>
public sealed partial class DebugWindowViewModel : ObservableObject
{
    private readonly IDiagnosticsService _diagnostics;
    private readonly IUiDispatcher _dispatcher;
    private readonly List<string> _entries = [];
    private readonly object _lock = new();

    public DebugWindowViewModel(IDiagnosticsService diagnostics, IUiDispatcher? dispatcher = null)
    {
        _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();

        foreach (string entry in _diagnostics.GetEntries())
            _entries.Add(entry);

        _diagnostics.EntryAdded += OnEntryAdded;
        RebuildLogText();
    }

    /// <summary>Set by the WPF host (<c>WindowService</c>) to copy text to the clipboard.</summary>
    public Action<string>? CopyRequested { get; set; }

    [ObservableProperty]
    private string _logText = string.Empty;

    [ObservableProperty]
    private int _entryCount;

    [ObservableProperty]
    private bool _errorsAndWarningsOnly;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    partial void OnErrorsAndWarningsOnlyChanged(bool value) => RebuildLogText();

    [RelayCommand]
    private void CopyAll()
    {
        string text = LogText;
        if (string.IsNullOrEmpty(text))
            return;

        CopyRequested?.Invoke(text);
        StatusMessage = "복사됨";
    }

    [RelayCommand]
    private void Clear()
    {
        lock (_lock)
            _entries.Clear();

        _diagnostics.ClearEntries();
        StatusMessage = string.Empty;
        RebuildLogText();
    }

    [RelayCommand]
    private void Refresh()
    {
        lock (_lock)
        {
            _entries.Clear();
            _entries.AddRange(_diagnostics.GetEntries());
        }

        StatusMessage = string.Empty;
        RebuildLogText();
    }

    private void OnEntryAdded(object? sender, string entry)
    {
        lock (_lock)
            _entries.Add(entry);

        _dispatcher.Post(RebuildLogText);
    }

    private void RebuildLogText()
    {
        string[] snapshot;
        lock (_lock)
            snapshot = _entries.ToArray();

        bool filter = ErrorsAndWarningsOnly;
        var sb = new StringBuilder();
        int count = 0;

        foreach (string line in snapshot)
        {
            if (filter && !IsErrorOrWarning(line))
                continue;

            sb.AppendLine(line);
            count++;
        }

        EntryCount = count;
        LogText = sb.ToString();
    }

    private static bool IsErrorOrWarning(string line) =>
        line.Contains("[FATAL]", StringComparison.Ordinal)
        || line.Contains("[WARN]", StringComparison.Ordinal)
        || line.Contains("[BIND]", StringComparison.Ordinal)
        || line.Contains("[ERROR]", StringComparison.Ordinal)
        || line.Contains("FAIL:", StringComparison.Ordinal);
}
