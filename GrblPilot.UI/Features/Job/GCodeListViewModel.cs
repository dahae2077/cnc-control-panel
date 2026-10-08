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
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Job;

/// <summary>
/// Represents a single GCode block (line) with metadata for the list control.
/// </summary>
public class GCodeBlock
{
    /// <summary>1-based line number in the program.</summary>
    public uint LineNum { get; set; }

    /// <summary>Raw GCode data string.</summary>
    public string Data { get; set; } = "";

    /// <summary>Sent status indicator (e.g. "" or "✓").</summary>
    public string Sent { get; set; } = "";

    /// <summary>Whether execution should pause before this block.</summary>
    public bool BreakAt { get; set; }

    /// <summary>Whether this block is a comment-only line.</summary>
    public bool IsComment { get; set; }
}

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
    private void OnRunnerFileChanged(object? sender, EventArgs e) => RebuildFromRunner();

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

        // A freshly loaded program has nothing behind it yet: the listing must not look half-executed.
        ExecutedLine = 0;
        ExecutingBlock = null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _jobRunner.FileChanged -= OnRunnerFileChanged;
        _jobRunner.StateChanged -= OnRunnerStateChanged;
    }

    // ── Callbacks (set by host to decouple from other ViewModels) ──

    /// <summary>
    /// Optional callback for confirmation dialogs (title, message) → true if confirmed.
    /// When not set, <see cref="IMessageBoxService.ConfirmAsync"/> asks the user instead.
    /// </summary>
    public Func<string, string, bool>? ConfirmCallback { get; set; }

    /// <summary>
    /// Optional callback to copy text to the MDI input.
    /// </summary>
    public Action<string>? CopyToMDICallback { get; set; }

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
    private bool _isJobRunning;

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
    public bool SingleSelected => SelectedBlock != null;

    /// <summary>True when one or more blocks are selected.</summary>
    public bool MultipleSelected =>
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

    /// <summary>
    /// Send selected blocks to the controller, ordered by line number.
    /// </summary>
    [RelayCommand]
    private async Task SendToControllerAsync(CancellationToken ct)
    {
        var toSend = GetSelectedBlocksOrdered();
        if (toSend.Count == 0)
        {
            _messageBox.ShowError("No Selection", "Select one or more GCode blocks to send.");
            return;
        }

        if (_jobRunner.State != JobState.Idle)
        {
            _messageBox.ShowError("Job Running",
                "A job is running. Stop it before sending lines manually.");
            return;
        }

        try
        {
            // Use the shared streamer so these lines obey the same stop-and-wait
            // flow control as a job; writing them straight to the port would risk
            // overrunning the controller buffers.
            _streamer.Attach();
            try
            {
                foreach (var block in toSend)
                {
                    ct.ThrowIfCancellationRequested();

                    if (string.IsNullOrWhiteSpace(block.Data) || block.IsComment)
                        continue;

                    var ack = await _streamer.SendAndAwaitAckAsync(block.Data, ct);
                    block.Sent = ack == GCodeStreamer.LineAck.Acknowledged ? "✓" : "✗";

                    if (ack != GCodeStreamer.LineAck.Acknowledged)
                    {
                        _messageBox.ShowError("Send Failed",
                            $"The controller did not accept line {block.LineNum}.");
                        break;
                    }
                }
            }
            finally
            {
                _streamer.Detach();
            }

            // Refresh the UI (ObservableCollection doesn't auto-detect property changes on items)
            OnPropertyChanged(nameof(Blocks));
        }
        catch (OperationCanceledException)
        {
            // Send was cancelled
        }
        catch (Exception ex)
        {
            _messageBox.ShowError("Send Failed", $"Failed to send to controller:\n{ex.Message}");
        }
    }

    /// <summary>
    /// Start job execution from the first selected line.
    /// Requires confirmation via <see cref="ConfirmCallback"/> or <see cref="IMessageBoxService"/>.
    /// </summary>
    [RelayCommand]
    private async Task StartFromHereAsync(CancellationToken ct)
    {
        var toSend = GetSelectedBlocksOrdered();
        if (toSend.Count == 0)
        {
            _messageBox.ShowError("No Selection", "Select a starting line first.");
            return;
        }

        uint firstLine = toSend[0].LineNum;
        string title = "여기서부터 실행";
        string message = $"{firstLine}번 라인부터 작업을 실행하시겠습니까?";

        // A host-provided callback wins (used by tests/embedding); otherwise the injected
        // message box asks the user. Never proceed without an answer.
        bool confirmed = ConfirmCallback is not null
            ? ConfirmCallback(title, message)
            : await _messageBox.ConfirmAsync(title, message);

        if (!confirmed)
            return;

        try
        {
            // Delegate to the job runner so the program is streamed with the same
            // acknowledgement-based flow control used by the main job control.
            // Sending the lines directly here would bypass that and risk
            // overrunning the controller buffers.
            void OnLineCompleted(object? sender, int line)
            {
                int index = line - 1;
                if (index >= 0 && index < Blocks.Count)
                    Blocks[index].Sent = "✓";
            }

            _jobRunner.LineCompleted += OnLineCompleted;
            try
            {
                await _jobRunner.StartAsync((int)firstLine, ct);
            }
            finally
            {
                _jobRunner.LineCompleted -= OnLineCompleted;
            }

            OnPropertyChanged(nameof(Blocks));
        }
        catch (OperationCanceledException)
        {
            // Cancelled
        }
        catch (Exception ex)
        {
            _messageBox.ShowError("Job Failed", $"Failed to start job from line {firstLine}:\n{ex.Message}");
        }
    }

    /// <summary>
    /// Copy the selected block's data to the MDI input via <see cref="CopyToMDICallback"/>.
    /// </summary>
    [RelayCommand]
    private void CopyToMDI()
    {
        if (SelectedBlock == null || string.IsNullOrWhiteSpace(SelectedBlock.Data))
        {
            _messageBox.ShowError("No Selection", "Select a GCode block to copy to MDI.");
            return;
        }

        if (CopyToMDICallback != null)
        {
            CopyToMDICallback(SelectedBlock.Data);
        }
        else
        {
            _messageBox.ShowError("Not Available", "MDI copy callback is not configured.");
        }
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

        // Notify the UI that the item changed
        OnPropertyChanged(nameof(Blocks));
    }

    // ── Helpers ─────────────────────────────────────────

    /// <summary>
    /// Returns selected blocks ordered by <see cref="GCodeBlock.LineNum"/>.
    /// Falls back to the single <see cref="SelectedBlock"/> if multi-select is empty.
    /// </summary>
    private List<GCodeBlock> GetSelectedBlocksOrdered()
    {
        var selected = SelectedBlocks?.OfType<GCodeBlock>().ToList() ?? [];

        if (selected.Count > 0)
            return selected.OrderBy(b => b.LineNum).ToList();

        if (SelectedBlock != null)
            return new List<GCodeBlock> { SelectedBlock };

        return new List<GCodeBlock>();
    }
}
