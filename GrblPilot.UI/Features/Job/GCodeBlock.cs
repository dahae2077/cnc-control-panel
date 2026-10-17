/*
 * GCodeBlock.cs - part of ioSender UI library
 *
 * One line of the program listing as the list shows it.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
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
    internal bool BreakAt { get; set; }

    /// <summary>Whether this block is a comment-only line.</summary>
    public bool IsComment { get; set; }
}
