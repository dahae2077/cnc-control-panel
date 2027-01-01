/*
 * GCodeListViewModel.cs - part of ioSender UI library
 *
 * GCode list control ViewModel: display, select, send GCode blocks.
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.GCode.Editing;
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Job;


/// <summary>
/// ViewModel for the GCode list control. Manages a collection of <see cref="GCodeBlock"/>
/// items with selection, send-to-controller, breakpoints, and file-drop support.
/// Uses callbacks instead of direct references to other ViewModels for loose coupling.
/// </summary>
public partial class GCodeListViewModel : ObservableObject, IDisposable
{
    private readonly IControllerProtocol _controller;
    private readonly IJobRunner _jobRunner;
    private readonly GCodeStreamer _streamer;
    private readonly IMessageBoxService _messageBox;

    /// <summary>
    /// The runner reports lines and state from its streaming task; the executing-line tracking is
    /// only ever changed through this, so the UI thread owns it.
    /// </summary>
    private readonly IUiDispatcher _dispatcher;

    public GCodeListViewModel(
        IControllerProtocol controller,
        IJobRunner jobRunner,
        GCodeStreamer streamer,
        IMessageBoxService messageBox,
        IUiDispatcher? dispatcher = null)
    {
        _controller = controller;
        _jobRunner = jobRunner;
        _streamer = streamer;
        _messageBox = messageBox;

        // Applied straight away when no UI framework registered one (unit tests, headless services).
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();
        _blocks = new ObservableCollection<GCodeBlock>();

        // Mirror whatever the runner holds. The listing used to be filled only by the
        // drag-and-drop path, so opening a file from the File menu (which goes through
        // JobViewModel) left the program list empty.
        _jobRunner.FileChanged += OnRunnerFileChanged;

        // Let the listing follow the program while it runs (the view does the scrolling).
        _jobRunner.StateChanged += OnRunnerStateChanged;
    }

    /// <summary>Rebuild the listing from the runner's loaded program.</summary>
    private void OnRunnerFileChanged(object? sender, EventArgs e) => _dispatcher.Post(RebuildFromRunner);

    /// <summary>
    /// The controller is working through the program: the view uses the rising edge to start
    /// following the executing line again (cycle start), and the falling edge to stop.
    /// </summary>
    private void OnRunnerStateChanged(object? sender, JobState state) =>
        _dispatcher.Post(() => IsJobRunning = IsRunning(state));

    private static bool IsRunning(JobState state) =>
        state is JobState.Running or JobState.Paused or JobState.AwaitingToolChange;

    /// <summary>
    /// Show where the machine has got to: the listing dims what is behind the tool and marks the line
    /// it is cutting. The line comes from the viewer, which works it out of the coordinates the
    /// controller reports — the lines this app has had acknowledged are a whole planner buffer ahead
    /// of the axes, so they would show progress the machine has not made yet. The shell relays it
    /// (<c>MainViewModel</c>), which keeps the two features from knowing about each other.
    /// </summary>
    /// <param name="line">Line the machine has reached; 0 while nothing has run.</param>
    public void ShowMachineLine(int line)
    {
        int index = line - 1;

        ExecutingBlock = index >= 0 && index < Blocks.Count ? Blocks[index] : null;
        ExecutedLine = line;
    }

    /// <summary>Raised when the listing is to be scrolled to a line the operator asked for.</summary>
    /// <remarks>
    /// A request rather than something done here: only the view can reach the grid, and the listing already
    /// has one rule about when it may be moved — the auto-scroll that follows the machine stops the moment
    /// the operator takes hold (see <c>GCodeListView</c>). The line the operator asked for is their own
    /// move and goes through that rule's own door.
    /// </remarks>
    public event EventHandler<GCodeBlock>? ScrollIntoViewRequested;

    /// <summary>
    /// Move the listing to a program line: it is selected, and the listing is scrolled to it.
    /// </summary>
    /// <param name="line">1-based line number, as the program's lines are numbered.</param>
    /// <remarks>
    /// What the shell calls when the operator asks for a line from somewhere else — the line under the
    /// pointer in the 3D view. Out-of-range lines are ignored rather than clamped: a line this program does
    /// not have is not a line of it.
    /// </remarks>
    public void SelectLine(uint line)
    {
        int index = (int)line - 1;

        if (index < 0 || index >= Blocks.Count)
            return;

        GCodeBlock block = Blocks[index];

        SelectedBlock = block;
        ScrollIntoViewRequested?.Invoke(this, block);
    }

    /// <summary>Parses the runner's lines into <see cref="GCodeBlock"/> entries.</summary>
    private void RebuildFromRunner()
    {
        var lines = _jobRunner.Lines;
        var blocks = new List<GCodeBlock>(lines.Count);

        uint lineNum = 0;
        foreach (string line in lines)
        {
            lineNum++;
            string trimmed = line.Trim();

            blocks.Add(new GCodeBlock
            {
                LineNum = lineNum,
                Data = line,
                Sent = "",
                BreakAt = false,
                IsComment = trimmed.StartsWith(';') || trimmed.StartsWith('(')
                            || trimmed.StartsWith("N") && trimmed.Contains('(')
            });
        }

        LoadBlocks(blocks);
        OnPropertyChanged(nameof(Blocks));

        string joined = lines.Count == 0 ? string.Empty : string.Join("\n", lines);
        ProgramText = joined;
        HasUnsavedChanges = false;
        IsEditing = false;
        UpdateDiagnostics(joined);

        // A freshly loaded program has nothing behind it yet: the listing must not look half-executed.
        ExecutedLine = 0;
        ExecutingBlock = null;
        SelectedBlock = null;
        BreakpointsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _jobRunner.FileChanged -= OnRunnerFileChanged;
        _jobRunner.StateChanged -= OnRunnerStateChanged;
    }

    // ── Callbacks (set by host to decouple from other ViewModels) ──

    // ── Observable properties ───────────────────────────

    /// <summary>All GCode blocks currently loaded.</summary>
    [ObservableProperty]
    private ObservableCollection<GCodeBlock> _blocks;

    /// <summary>
    /// The block the controller has just finished, or null when nothing is running. The view scrolls
    /// the listing to it while a job runs; this only says which line is current.
    /// </summary>
    [ObservableProperty]
    private GCodeBlock? _executingBlock;

    /// <summary>
    /// The line number the <b>machine</b> has reached (0 when nothing has run yet), which is what the
    /// listing colours itself by: everything behind it is dimmed, and it is green while the job runs.
    /// </summary>
    /// <remarks>
    /// Set through <see cref="ShowMachineLine"/>, which the shell calls with the viewer's line — the
    /// coordinates the controller reports, not the lines it has acknowledged (those lead the axes by a
    /// planner buffer). One value for the whole list rather than a flag per block: every realised row
    /// reads it and recomputes its own colour, so a 50,000-line program costs the same as a ten-line
    /// one (<c>ExecutedLineToForegroundConverter</c>).
    /// </remarks>
    [ObservableProperty]
    private int _executedLine;

    /// <summary>
    /// True while the controller is working through the program. The view starts following the
    /// executing line again on the rising edge — pressing cycle start is what asks for it.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEnterEditMode))]
    private bool _isJobRunning;

    // ── Editor state ────────────────────────────────────

    /// <summary>Full GCode document text displayed in the AvalonEdit control.</summary>
    [ObservableProperty]
    private string _programText = string.Empty;

    /// <summary>True when the operator unlocked editing mode (always false while running).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEnterEditMode))]
    private bool _isEditing;

    /// <summary>True when the editor buffer differs from the program loaded in the runner.</summary>
    [ObservableProperty]
    private bool _hasUnsavedChanges;

    /// <summary>Latest syntax/semantic diagnostics for the document.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DiagnosticCount))]
    [NotifyPropertyChangedFor(nameof(HasDiagnostics))]
    private IReadOnlyList<GCodeDiagnostic> _diagnostics = [];

    /// <summary>0-based index of the currently focused diagnostic.</summary>
    [ObservableProperty]
    private int _currentDiagnosticIndex = -1;

    /// <summary>Plain-language Korean summary shown directly in the footer bar (no tooltips).</summary>
    [ObservableProperty]
    private string _diagnosticSummary = string.Empty;

    /// <summary>True when the operator is allowed to enter edit mode.</summary>
    public bool CanEnterEditMode => !IsJobRunning && !IsEditing;

    /// <summary>Number of diagnostics detected in the current document.</summary>
    public int DiagnosticCount => Diagnostics.Count;

    /// <summary>True when one or more diagnostics exist.</summary>
    public bool HasDiagnostics => Diagnostics.Count > 0;

    /// <summary>Raised when the view should jump the caret to a specific 1-based line and 0-based column.</summary>
    public event EventHandler<(int Line, int Column)>? NavigateToPositionRequested;

    /// <summary>Raised when the view should pull the latest text from the editor buffer before apply.</summary>
    public event EventHandler? SyncEditorTextRequested;

    /// <summary>Updates diagnostics from the given document text.</summary>
    public void UpdateDiagnostics(string? text)
    {
        IReadOnlyList<GCodeDiagnostic> found = GCodeDocumentValidator.Validate(text);
        Diagnostics = found;

        if (found.Count == 0)
        {
            CurrentDiagnosticIndex = -1;
            DiagnosticSummary = string.Empty;
            return;
        }

        if (CurrentDiagnosticIndex < 0 || CurrentDiagnosticIndex >= found.Count)
            CurrentDiagnosticIndex = 0;

        GCodeDiagnostic active = found[CurrentDiagnosticIndex];
        DiagnosticSummary = $"{active.Line}줄: {active.Message}";
    }

    /// <summary>Marks the editor buffer dirty and notifies the ViewModel of the new text.</summary>
    public void NotifyEditorTextChanged(string text)
    {
        if (!IsEditing)
            return;

        HasUnsavedChanges = true;
        ProgramText = text;
    }

    /// <summary>Updates <see cref="SelectedBlock"/> when the operator clicks a line in the editor.</summary>
    public void SelectBlockByLine(int lineNumber)
    {
        int index = lineNumber - 1;
        if (index >= 0 && index < Blocks.Count)
            SelectedBlock = Blocks[index];
    }

    /// <summary>The single selected block (DataGrid selected item).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SingleSelected))]
    [NotifyPropertyChangedFor(nameof(MultipleSelected))]
    private GCodeBlock? _selectedBlock;

    /// <summary>
    /// All selected blocks (DataGrid multi-select). Typed as <c>System.Collections.IList</c>
    /// because <c>DataGrid.SelectedItems</c> is a non-generic list; entries are filtered with
    /// <c>OfType&lt;GCodeBlock&gt;</c> when used.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SingleSelected))]
    [NotifyPropertyChangedFor(nameof(MultipleSelected))]
    private System.Collections.IList? _selectedBlocks;

    // ── Computed properties ─────────────────────────────

    /// <summary>True when exactly one block is selected.</summary>
    private bool SingleSelected => SelectedBlock != null;

    /// <summary>True when one or more blocks are selected.</summary>
    private bool MultipleSelected =>
        (SelectedBlocks != null && SelectedBlocks.Count > 0) || SelectedBlock != null;

    // ── Public methods ──────────────────────────────────

    /// <summary>
    /// Replace all blocks with the given collection.
    /// </summary>
    public void LoadBlocks(IEnumerable<GCodeBlock> blocks)
    {
        Blocks.Clear();
        foreach (var block in blocks)
            Blocks.Add(block);
    }

    /// <summary>
    /// Load a GCode file from disk into the job runner. The listing is rebuilt from
    /// <see cref="IJobRunner.FileChanged"/>, so this path and the File menu produce the
    /// same result.
    /// </summary>
    public async Task HandleFileDrop(string filePath, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            _messageBox.ShowError("File Error", $"File not found: {filePath}");
            return;
        }

        try
        {
            // Loading raises FileChanged, which rebuilds the block listing.
            await _jobRunner.LoadFileAsync(filePath, ct);
        }
        catch (OperationCanceledException)
        {
            // User cancelled — silently ignore
        }
        catch (Exception ex)
        {
            _messageBox.ShowError("Load Failed", $"Failed to load GCode file:\n{ex.Message}");
        }
    }

    // ── Commands ────────────────────────────────────────

    /// <summary>Toggle breakpoints on every line in the program (single-block via breakpoints).</summary>
    [RelayCommand]
    private void ToggleSingleBlock()
    {
        if (Blocks.Count == 0)
            return;

        bool enableAll = !Blocks.All(b => b.BreakAt);
        foreach (GCodeBlock block in Blocks)
        {
            block.BreakAt = enableAll;
            _jobRunner.SetBreakpoint((int)block.LineNum, enableAll);
        }

        BreakpointsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Raised when the set of breakpoint lines changes.</summary>
    public event EventHandler? BreakpointsChanged;

    /// <summary>Current 1-based line numbers marked as breakpoints.</summary>
    public IReadOnlyCollection<int> BreakpointLines => _jobRunner.Breakpoints;

    /// <summary>Toggle a breakpoint directly by 1-based line number (e.g. gutter tap).</summary>
    public void ToggleBreakAtLine(int lineNumber)
    {
        int index = lineNumber - 1;
        if (index < 0 || index >= Blocks.Count)
            return;

        GCodeBlock block = Blocks[index];
        block.BreakAt = !block.BreakAt;
        _jobRunner.SetBreakpoint((int)block.LineNum, block.BreakAt);
        BreakpointsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Toggle the <see cref="GCodeBlock.BreakAt"/> flag on the selected block.
    /// </summary>
    [RelayCommand]
    private void ToggleBreak()
    {
        if (SelectedBlock == null)
        {
            _messageBox.ShowError("No Selection", "Select a GCode block to toggle breakpoint.");
            return;
        }

        SelectedBlock.BreakAt = !SelectedBlock.BreakAt;
        _jobRunner.SetBreakpoint((int)SelectedBlock.LineNum, SelectedBlock.BreakAt);
        BreakpointsChanged?.Invoke(this, EventArgs.Empty);
    }

    // ── Editor commands ─────────────────────────────────

    [RelayCommand]
    private void EnterEditMode()
    {
        if (IsJobRunning)
            return;

        IsEditing = true;
        HasUnsavedChanges = false;
        UpdateDiagnostics(ProgramText);
    }

    [RelayCommand]
    private void CancelEdit()
    {
        if (!IsEditing)
            return;

        string original = _jobRunner.Lines.Count == 0
            ? string.Empty
            : string.Join("\n", _jobRunner.Lines);

        ProgramText = original;
        HasUnsavedChanges = false;
        IsEditing = false;
        UpdateDiagnostics(original);
    }

    [RelayCommand]
    private async Task ApplyEditAsync()
    {
        if (!IsEditing)
            return;

        SyncEditorTextRequested?.Invoke(this, EventArgs.Empty);

        string text = GCodeFormatter.Format(ProgramText ?? string.Empty);
        if (!string.Equals(text, ProgramText, StringComparison.Ordinal))
            ProgramText = text;
        UpdateDiagnostics(text);

        if (Diagnostics.Count > 0)
        {
            GCodeDiagnostic first = Diagnostics[0];
            bool proceed = await _messageBox.ConfirmAsync(
                "문법 오류 확인",
                $"문법 오류 {Diagnostics.Count}건이 있습니다.\n예: {first.Line}줄 - {first.Message}\n\n그래도 적용하시겠습니까?");
            if (!proceed)
            {
                NavigateToPositionRequested?.Invoke(this, (first.Line, first.StartColumn));
                return;
            }
        }

        string[] lines = string.IsNullOrEmpty(text)
            ? []
            : text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        string name = _jobRunner.ProgramName ?? "편집된 프로그램.nc";
        _jobRunner.LoadProgram(lines, name);
    }

    [RelayCommand]
    private void NextDiagnostic()
    {
        if (Diagnostics.Count == 0)
            return;

        int next = (CurrentDiagnosticIndex + 1) % Diagnostics.Count;
        CurrentDiagnosticIndex = next;
        GCodeDiagnostic target = Diagnostics[next];
        DiagnosticSummary = $"{target.Line}줄: {target.Message}";
        NavigateToPositionRequested?.Invoke(this, (target.Line, target.StartColumn));
    }

    [RelayCommand]
    private void PreviousDiagnostic()
    {
        if (Diagnostics.Count == 0)
            return;

        int prev = CurrentDiagnosticIndex <= 0 ? Diagnostics.Count - 1 : CurrentDiagnosticIndex - 1;
        CurrentDiagnosticIndex = prev;
        GCodeDiagnostic target = Diagnostics[prev];
        DiagnosticSummary = $"{target.Line}줄: {target.Message}";
        NavigateToPositionRequested?.Invoke(this, (target.Line, target.StartColumn));
    }
}
