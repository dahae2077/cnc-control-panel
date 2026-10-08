/*
 * ToolViewModel.cs - part of ioSender UI library
 *
 * Tool table management ViewModel: add, remove, save tool entries.
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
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
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.UI.Features.Tools;

/// <summary>
/// Manages the CNC tool table: add, remove, and persist tool entries.
/// Backed by <see cref="IDiagnosticsService"/> for logging and
/// <see cref="IMessageBoxService"/> for user interaction.
/// </summary>
public partial class ToolViewModel : ObservableObject, IToolLengthSource
{
    private readonly IDiagnosticsService _diagnostics;
    private readonly IMessageBoxService _messageBox;

    public ToolViewModel(IDiagnosticsService diagnostics, IMessageBoxService messageBox)
    {
        _diagnostics = diagnostics;
        _messageBox = messageBox;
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
    private ToolEntry? _selectedTool;

    /// <summary>True when a tool row is selected and the remove command is usable.</summary>
    public bool CanRemove => SelectedTool != null;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private string _filePath = "tools.json";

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
    /// Persist the tool table to a JSON file.
    /// </summary>
    [RelayCommand]
    private void SaveTools()
    {
        try
        {
            var json = JsonSerializer.Serialize(Tools, new JsonSerializerOptions
            {
                WriteIndented = true
            });
            System.IO.File.WriteAllText(FilePath, json);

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
