/*
 * ToolViewModel.cs - part of ioSender UI library
 *
 * Tool table management ViewModel: add, remove, save and load tool entries, and write one tool's
 * length into the controller's own tool table.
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
using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Tools;

/// <summary>
/// Manages the CNC tool table: add, remove, and persist tool entries, and write a tool's length
/// into the controller's table.
/// Backed by <see cref="IDiagnosticsService"/> for logging and
/// <see cref="IMessageBoxService"/> for user interaction.
/// </summary>
/// <remarks>
/// <para>
/// Saving and loading are the two halves of one round trip: what <b>Save</b> writes,
/// <see cref="LoadTools"/> and the constructor read back. A missing file is the normal state of a
/// fresh installation — not a failure — and a file that cannot be read is kept beside itself as
/// <c>tools.json.invalid</c> rather than discarded, which is the treatment the app's own
/// configuration file gets.
/// </para>
/// <para>
/// The panel's rows and the controller's table are two different tables, and the app's file being
/// saved says nothing about the machine: only the write button reaches the controller, which keeps
/// its table in its own non-volatile storage. That is why the three commands that talk to the
/// controller are gated on a link — a press the panel called "written" while nothing went out is
/// the silent failure the gating exists to prevent.
/// </para>
/// </remarks>
public partial class ToolViewModel : ObservableObject, IToolLengthSource
{
    /// <summary>How the table is written and read, indented so an operator can edit it by hand.</summary>
    private static readonly JsonSerializerOptions ToolJson = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly IDiagnosticsService _diagnostics;
    private readonly IMessageBoxService _messageBox;
    private readonly IControllerProtocol _controller;

    /// <summary>
    /// Applies the link's Connected/Disconnected events to the UI: they arrive on whatever thread
    /// the connect ran on.
    /// </summary>
    private readonly IUiDispatcher _dispatcher;

    /// <param name="diagnostics">Where a load or save problem is recorded.</param>
    /// <param name="messageBox">How a failed load the operator asked for is told to them.</param>
    /// <param name="controller">What the write/apply/cancel buttons send on.</param>
    /// <param name="commService">Whether there is a link at all; optional so the panel can be built headless.</param>
    /// <param name="dispatcher">How an off-thread link event reaches the UI thread.</param>
    /// <param name="filePath">Optional path override (used by tests); the table's own file otherwise.</param>
    public ToolViewModel(IDiagnosticsService diagnostics, IMessageBoxService messageBox,
                         IControllerProtocol controller, ICommunicationService? commService = null,
                         IUiDispatcher? dispatcher = null, string? filePath = null)
    {
        _diagnostics = diagnostics;
        _messageBox = messageBox;
        _controller = controller;

        // Applied straight away when no UI framework registered one (unit tests, headless services).
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();

        if (!string.IsNullOrWhiteSpace(filePath))
            FilePath = filePath;

        if (commService is not null)
        {
            IsControllerConnected = commService.ActiveStream?.IsOpen == true;
            commService.Connected += (_, _) => _dispatcher.Post(() => IsControllerConnected = true);
            commService.Disconnected += (_, _) => _dispatcher.Post(() => IsControllerConnected = false);
        }

        // The table the operator saved last session comes back with the app: a load that waited for a
        // press would leave the panel empty at every start. Nothing is said about it — the panel is not
        // on screen yet, and "no file saved yet" is not a failure — but the log carries the reason.
        ReadTable(announce: false);
    }

    // ── Tool collection ─────────────────────────────────

    /// <summary>
    /// The tool table entries. Bind to a DataGrid or ListView.
    /// </summary>
    public ObservableCollection<ToolEntry> Tools { get; } = new();

    /// <inheritdoc/>
    /// <remarks>
    /// This is the table a program's <c>G43 H…</c> reads: the controller reports its work offsets,
    /// not the lengths of the tools, so the viewer asks the panel that owns them. Two entries with
    /// the same tool number keep the last one's length — the grid shows one row per entry.
    /// </remarks>
    public IReadOnlyDictionary<int, double> GetToolLengths()
    {
        var lengths = new Dictionary<int, double>();

        foreach (ToolEntry tool in Tools)
            lengths[tool.ToolNumber] = tool.LengthOffset;

        return lengths;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRemove))]
    [NotifyCanExecuteChangedFor(nameof(WriteLengthCommand))]
    [NotifyCanExecuteChangedFor(nameof(ApplyLengthCommand))]
    private ToolEntry? _selectedTool;

    /// <summary>True when a tool row is selected and the remove command is usable.</summary>
    public bool CanRemove => SelectedTool != null;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private string _filePath = "tools.json";

    // ── What the controller can be told ─────────────────

    /// <summary>
    /// True while a link to the controller is open. The panel can hold a table without one, but
    /// nothing it does can reach a machine that is not there.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadFromControllerCommand))]
    [NotifyCanExecuteChangedFor(nameof(WriteLengthCommand))]
    [NotifyCanExecuteChangedFor(nameof(ApplyLengthCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelLengthCommand))]
    private bool _isControllerConnected;

    /// <summary>Whether the commands that need a link have anywhere to go.</summary>
    public bool CanControl => IsControllerConnected;

    /// <summary>Whether a tool is selected to write or apply a length for, on an open link.</summary>
    public bool CanWrite => IsControllerConnected && SelectedTool is { ToolNumber: > 0 };

    /// <summary>
    /// Read the table the controller keeps back into the panel — what the machine holds once a length
    /// was written into it, which the app's own file cannot say.
    /// </summary>
    /// <remarks>
    /// What came back replaces the rows, because the panel is then showing the machine. An answer
    /// listing no tool leaves them alone: a controller that keeps no table is not the operator's rows
    /// being wrong, and a press that wiped them would destroy work.
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanControl))]
    private async Task ReadFromControllerAsync(CancellationToken ct)
    {
        try
        {
            IReadOnlyList<ControllerToolEntry> entries = await _controller.LoadToolTableAsync(ct);

            if (entries.Count == 0)
            {
                _diagnostics.LogTrace(
                    "The controller holds no tool table; the table is left as it is.");
                StatusMessage = "The controller holds no tool table; the table is left as it is.";
                return;
            }

            Replace(entries.Select(entry => new ToolEntry
            {
                ToolNumber = entry.ToolNumber,
                Description = entry.Description,
                Diameter = entry.Diameter,
                OffsetX = entry.Offset.X,
                OffsetY = entry.Offset.Y,
                LengthOffset = entry.Offset.Z
            }).ToList());

            _diagnostics.LogTrace($"Read {Tools.Count} tools from the controller.");
            StatusMessage = $"Read {Tools.Count} tools from the controller.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Read cancelled.";
        }
        catch (Exception ex)
        {
            _diagnostics.LogWarning(
                $"Failed to read the tool table from the controller: {ex.Message}");
            StatusMessage = $"Read failed: {ex.Message}";
        }
    }

    /// <summary>
    /// Write the selected tool's length into the controller's own tool table, so a program's
    /// <c>G43 H…</c> finds it there and it outlives a reset.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanWrite))]
    private async Task WriteLengthAsync(CancellationToken ct)
    {
        ToolEntry tool = SelectedTool!;

        try
        {
            await _controller.SetToolLengthAsync(tool.ToolNumber, tool.LengthOffset, ct);

            _diagnostics.LogTrace(
                $"Tool {tool.ToolNumber} length {tool.LengthOffset:F3} written to the controller.");
            StatusMessage = $"Tool {tool.ToolNumber} length written to the controller.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Write cancelled.";
        }
        catch (Exception ex)
        {
            _diagnostics.LogWarning(
                $"Failed to write tool {tool.ToolNumber} to the controller: {ex.Message}");
            StatusMessage = $"Write failed: {ex.Message}";
        }
    }

    /// <summary>Apply the length the controller's table holds for the selected tool (<c>G43 H…</c>).</summary>
    [RelayCommand(CanExecute = nameof(CanWrite))]
    private async Task ApplyLengthAsync(CancellationToken ct)
    {
        ToolEntry tool = SelectedTool!;

        try
        {
            await _controller.ApplyToolLengthAsync(tool.ToolNumber, ct);

            _diagnostics.LogTrace($"Tool {tool.ToolNumber} length applied.");
            StatusMessage = $"Tool {tool.ToolNumber} length applied.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Apply cancelled.";
        }
        catch (Exception ex)
        {
            _diagnostics.LogWarning($"Failed to apply tool {tool.ToolNumber}: {ex.Message}");
            StatusMessage = $"Apply failed: {ex.Message}";
        }
    }

    /// <summary>
    /// Take the tool length offset off again (<c>G49</c>). Any tool will do — what is being
    /// cancelled is the offset in force, whatever put it there.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanControl))]
    private async Task CancelLengthAsync(CancellationToken ct)
    {
        try
        {
            await _controller.ApplyToolLengthAsync(0, ct);

            _diagnostics.LogTrace("Tool length offset cancelled.");
            StatusMessage = "Tool length offset cancelled.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Cancel cancelled.";
        }
        catch (Exception ex)
        {
            _diagnostics.LogWarning($"Failed to cancel the tool length offset: {ex.Message}");
            StatusMessage = $"Cancel failed: {ex.Message}";
        }
    }

    // ── Add ─────────────────────────────────────────────

    /// <summary>
    /// Append a new blank tool entry to the table.
    /// The tool number is auto-assigned to the next available integer.
    /// </summary>
    [RelayCommand]
    private void AddTool()
    {
        int nextNumber = 1;
        if (Tools.Count > 0)
            nextNumber = Tools.Max(t => t.ToolNumber) + 1;

        var entry = new ToolEntry { ToolNumber = nextNumber };
        Tools.Add(entry);
        SelectedTool = entry;

        _diagnostics.LogTrace($"Tool {nextNumber} added.");
        StatusMessage = $"Tool {nextNumber} added.";
    }

    // ── Remove ──────────────────────────────────────────

    /// <summary>
    /// Remove the currently selected tool entry from the table.
    /// </summary>
    [RelayCommand]
    private void RemoveTool()
    {
        if (SelectedTool == null)
            return;

        int removedNumber = SelectedTool.ToolNumber;
        Tools.Remove(SelectedTool);
        SelectedTool = Tools.Count > 0 ? Tools[^1] : null;

        _diagnostics.LogTrace($"Tool {removedNumber} removed.");
        StatusMessage = $"Tool {removedNumber} removed.";
    }

    // ── Save ────────────────────────────────────────────

    /// <summary>
    /// Persist the tool table to <see cref="FilePath"/>.
    /// </summary>
    [RelayCommand]
    private void SaveTools()
    {
        try
        {
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Tools, ToolJson));

            _diagnostics.LogTrace($"Tools saved to {FilePath} ({Tools.Count} entries).");
            StatusMessage = $"Saved {Tools.Count} tools to {FilePath}.";
        }
        catch (Exception ex)
        {
            _diagnostics.LogWarning($"Failed to save tools: {ex.Message}");
            _messageBox.ShowError("Save Failed", ex.Message);
            StatusMessage = $"Save failed: {ex.Message}";
        }
    }

    // ── Load ────────────────────────────────────────────

    /// <summary>
    /// Read the tool table back from <see cref="FilePath"/>: what the operator presses after the file
    /// was changed outside the app.
    /// </summary>
    [RelayCommand]
    private void LoadTools() => ReadTable(announce: true);

    /// <summary>
    /// Puts what the file holds in place of the table. <paramref name="announce"/> is true for the
    /// operator's press and false for the load the constructor does: a message box in front of the app
    /// starting up helps nobody, and the log says the same thing to whoever looks.
    /// </summary>
    private void ReadTable(bool announce)
    {
        if (!File.Exists(FilePath))
        {
            // Nothing saved yet: the table is left as it stands, which at startup is empty.
            _diagnostics.LogTrace($"No tool file at {FilePath}; the table is left as it is.");

            if (announce)
                StatusMessage = $"No tool file at {FilePath}.";
            return;
        }

        try
        {
            List<ToolEntry>? entries =
                JsonSerializer.Deserialize<List<ToolEntry>>(File.ReadAllText(FilePath), ToolJson);

            Replace(entries ?? []);

            _diagnostics.LogTrace($"Loaded {Tools.Count} tools from {FilePath}.");

            if (announce)
                StatusMessage = $"Loaded {Tools.Count} tools from {FilePath}.";
        }
        catch (Exception ex)
        {
            // A file that cannot be read: the table in hand is left alone (it is the file that is
            // broken, not what the operator built up), and the file itself is kept for inspection.
            _diagnostics.LogWarning($"Failed to load tools from {FilePath}: {ex.Message}");
            KeepFileAside();

            if (announce)
            {
                StatusMessage = $"Load failed: {ex.Message}";
                _messageBox.ShowError("Load Failed", ex.Message);
            }
        }
    }

    /// <summary>Puts <paramref name="entries"/> in the table, in the order the file held them.</summary>
    private void Replace(List<ToolEntry> entries)
    {
        Tools.Clear();

        foreach (ToolEntry entry in entries)
            Tools.Add(entry);

        // The row the operator's next press acts on: the last one, as it is after a remove.
        SelectedTool = Tools.Count > 0 ? Tools[^1] : null;

        // Two rows with the same number are both kept — the grid shows one row per entry, and what a
        // program's G43 H… reads is the last one's length (GetToolLengths) — but it is worth a word.
        foreach (int repeated in Tools.GroupBy(tool => tool.ToolNumber)
                                      .Where(group => group.Count() > 1)
                                      .Select(group => group.Key))
            _diagnostics.LogWarning($"Tool {repeated} is listed more than once in {FilePath}.");
    }

    /// <summary>Moves a file that could not be read next to itself, where it can be looked at.</summary>
    private void KeepFileAside()
    {
        try
        {
            if (File.Exists(FilePath))
                File.Move(FilePath, FilePath + ".invalid", overwrite: true);
        }
        catch (Exception ex)
        {
            _diagnostics.LogWarning($"Could not move aside '{FilePath}': {ex.Message}");
        }
    }
}

/// <summary>
/// A single row in the CNC tool table.
/// </summary>
public partial class ToolEntry : ObservableObject
{
    [ObservableProperty]
    private int _toolNumber;

    [ObservableProperty]
    private double _offsetX;

    [ObservableProperty]
    private double _offsetY;

    [ObservableProperty]
    private double _offsetZ;

    [ObservableProperty]
    private double _diameter;

    [ObservableProperty]
    private string _description = string.Empty;

    /// <summary>Tool length offset (typically the Z wear offset).</summary>
    [ObservableProperty]
    private double _lengthOffset;

    /// <summary>Tool diameter wear offset.</summary>
    [ObservableProperty]
    private double _diameterOffset;

    /// <summary>Tool type label (e.g. end mill, drill, probe).</summary>
    [ObservableProperty]
    private string _toolType = string.Empty;

    /// <summary>Free-form operator comment.</summary>
    [ObservableProperty]
    private string _comment = string.Empty;

    /// <summary>Human-readable display string for the tool entry.</summary>
    public override string ToString() =>
        $"T{ToolNumber} | Ø{Diameter:F3} | X{OffsetX:F3} Y{OffsetY:F3} Z{OffsetZ:F3} | {Description}";
}
