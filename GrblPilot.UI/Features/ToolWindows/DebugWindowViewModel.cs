/*
 * DebugWindowViewModel.cs - part of GrblPilot UI library
 *
 * ViewModel for the modeless debug log window: displays unhandled exceptions,
 * XAML binding errors, warnings and diagnostics entries with copy/clear support.
 */

using System.Collections.ObjectModel;
using System.Text;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Diagnostics;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.ToolWindows;

/// <summary>One auto-generated category checkbox in the debug window.</summary>
public sealed partial class DiagnosticCategoryTab(string key, string label, Action onChanged) : ObservableObject
{
    public string Key { get; } = key;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Header))]
    private int _count;

    [ObservableProperty]
    private bool _isSelected = true;

    public string Header => $"{label} ({Count})";

    partial void OnIsSelectedChanged(bool value) => onChanged();
}

/// <summary>
/// Live diagnostics and error log window opened from Help → Debug Window.
/// Captures unhandled exceptions, XAML binding errors, warnings and traces routed
/// through <see cref="IDiagnosticsService"/>.
/// </summary>
public sealed partial class DebugWindowViewModel : ObservableObject
{
    private static readonly Regex TagRegex = new(@"\[([A-Za-z0-9_]+)\]", RegexOptions.Compiled);

    private readonly IDiagnosticsService _diagnostics;
    private readonly IUiDispatcher _dispatcher;
    private readonly List<string> _entries = [];
    private readonly Dictionary<string, DiagnosticCategoryTab> _categoryMap = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    public DebugWindowViewModel(IDiagnosticsService diagnostics, IUiDispatcher? dispatcher = null)
    {
        _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();

        foreach (string entry in _diagnostics.GetEntries())
            _entries.Add(entry);

        _diagnostics.EntryAdded += OnEntryAdded;
        RebuildView();
    }

    /// <summary>Checkboxes generated dynamically as new diagnostic categories appear.</summary>
    public ObservableCollection<DiagnosticCategoryTab> Categories { get; } = [];

    /// <summary>Set by the WPF host (<c>WindowService</c>) to copy text to the clipboard.</summary>
    public Action<string>? CopyRequested { get; set; }

    /// <summary>Set by the WPF host (<c>WindowService</c>) to open the portable logs folder.</summary>
    public Action? OpenLogFolderRequested { get; set; }

    /// <summary>Set by the WPF host (<c>WindowService</c>) to export the visible log text to a file.</summary>
    public Func<string, bool>? SaveLogRequested { get; set; }

    [ObservableProperty]
    private string _logText = string.Empty;

    [ObservableProperty]
    private int _entryCount;

    [ObservableProperty]
    private bool _errorsAndWarningsOnly;

    [ObservableProperty]
    private string _filterText = string.Empty;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    partial void OnErrorsAndWarningsOnlyChanged(bool value) => RebuildLogText();

    partial void OnFilterTextChanged(string value) => RebuildLogText();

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
    private void OpenLogFolder()
    {
        OpenLogFolderRequested?.Invoke();
    }

    [RelayCommand]
    private void SaveLog()
    {
        string text = LogText;
        if (string.IsNullOrEmpty(text))
            return;

        if (SaveLogRequested?.Invoke(text) == true)
            StatusMessage = "저장됨";
    }

    [RelayCommand]
    private void Clear()
    {
        lock (_lock)
            _entries.Clear();

        _diagnostics.ClearEntries();
        StatusMessage = string.Empty;
        ResetCategories();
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
        RebuildView();
    }

    private void OnEntryAdded(object? sender, string entry)
    {
        lock (_lock)
            _entries.Add(entry);

        _dispatcher.Post(RebuildView);
    }

    private void ResetCategories()
    {
        _categoryMap.Clear();
        Categories.Clear();
    }

    private void RebuildView()
    {
        string[] snapshot;
        lock (_lock)
            snapshot = _entries.ToArray();

        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (string line in snapshot)
        {
            string category = ExtractCategory(line);
            counts[category] = counts.TryGetValue(category, out int current) ? current + 1 : 1;

            if (!_categoryMap.TryGetValue(category, out DiagnosticCategoryTab? item))
            {
                item = new DiagnosticCategoryTab(category, category, RebuildLogText);
                _categoryMap[category] = item;
                Categories.Add(item);
            }
        }

        foreach (DiagnosticCategoryTab item in Categories)
            item.Count = counts.TryGetValue(item.Key, out int c) ? c : 0;

        RebuildLogText(snapshot);
    }

    private void RebuildLogText()
    {
        string[] snapshot;
        lock (_lock)
            snapshot = _entries.ToArray();

        RebuildLogText(snapshot);
    }

    private void RebuildLogText(string[] snapshot)
    {
        bool filterErrors = ErrorsAndWarningsOnly;
        string search = FilterText.Trim();

        var sb = new StringBuilder();
        int count = 0;

        foreach (string line in snapshot)
        {
            string category = ExtractCategory(line);
            if (_categoryMap.TryGetValue(category, out DiagnosticCategoryTab? item) && !item.IsSelected)
                continue;

            if (filterErrors && !IsErrorOrWarning(line))
                continue;

            if (search.Length > 0 && !line.Contains(search, StringComparison.OrdinalIgnoreCase))
                continue;

            sb.AppendLine(line);
            count++;
        }

        EntryCount = count;
        LogText = sb.ToString();
    }

    /// <summary>
    /// Extracts the most specific bracketed category tag from a formatted diagnostics line.
    /// Example: <c>[22:02:01.123] [WARN] [BIND] ...</c> → <c>BIND</c>,
    /// <c>[22:02:01.123] [TRACE] [GrblHalDiscoveryService] [DISC] ...</c> → <c>DISC</c>.
    /// </summary>
    public static string ExtractCategory(string line)
    {
        string? levelFallback = null;
        string? firstSemantic = null;

        foreach (Match match in TagRegex.Matches(line))
        {
            string tag = match.Groups[1].Value;
            if (tag is "TRACE" or "WARN" or "ERROR" or "FATAL" or "HEALTH")
            {
                levelFallback ??= tag;
                continue;
            }

            // Prefer the last short uppercase tag (e.g. [DISC] after [GrblHalDiscoveryService]).
            if (tag.All(c => char.IsUpper(c) || char.IsDigit(c) || c == '_'))
                return tag;

            firstSemantic ??= tag;
        }

        return firstSemantic ?? levelFallback ?? "GENERAL";
    }

    private static bool IsErrorOrWarning(string line) =>
        line.Contains("[FATAL]", StringComparison.Ordinal)
        || line.Contains("[WARN]", StringComparison.Ordinal)
        || line.Contains("[BIND]", StringComparison.Ordinal)
        || line.Contains("[RES]", StringComparison.Ordinal)
        || line.Contains("[ERROR]", StringComparison.Ordinal)
        || line.Contains("FAIL:", StringComparison.Ordinal);
}
