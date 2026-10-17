/*
 * ToolEntry.cs - part of ioSender UI library
 *
 * One row of the tool table.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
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
