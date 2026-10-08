<#
.SYNOPSIS
    Captures the GrblPilot app window to a PNG so the UI can be looked at while it runs.

.DESCRIPTION
    Looking at the window is the quickest way to see a UI problem, but two traps make a naive
    capture lie:

      * PrintWindow returns the last composited frame of a covered window, so a window that is
        behind another one looks frozen even when it is updating;
      * Windows does not let a background process take the foreground, so SetForegroundWindow
        alone leaves the app behind whatever is on top and a screen grab shows the wrong window.

    This script restores the window, floats it above the others, waits for a frame and then
    copies the pixels off the screen - what the user actually sees. The window's topmost flag is
    put back afterwards. -Crop keeps a capture small enough to read reliably.

    System.Drawing is only available to Windows PowerShell, so the script re-invokes itself under
    powershell.exe when it is started from PowerShell 7.

.PARAMETER Process
    Process name to capture. Defaults to the app.

.PARAMETER Out
    Target PNG. Defaults to <artifacts>\manual\shots\app-<timestamp>[-<tag>].png

.PARAMETER Crop
    Optional window-relative "x,y,width,height" region.

.PARAMETER Tag
    Optional suffix for the default file name, e.g. -Tag after-start.

.PARAMETER NoTopmost
    Capture without raising the window. Use it when the window is already in front; a covered
    window captured this way is stale.

.PARAMETER PrintWindow
    Ask the window to draw itself instead of grabbing the screen. Works for covered windows but
    shows the last painted frame.

.EXAMPLE
    ./agent/tools/screenshot-app.ps1
    ./agent/tools/screenshot-app.ps1 -Crop 0,300,700,700 -Tag dro
#>
[CmdletBinding()]
param(
    [string]$Process = 'GrblPilot.Wpf.App',
    [string]$Out,
    [string]$Crop,
    [string]$Tag,
    [switch]$NoTopmost,
    [switch]$PrintWindow,
    [int]$SettleMs = 900
)

$ErrorActionPreference = 'Stop'

# GDI+ lives in the Windows PowerShell runtime; hand the call over when running on Core.
if ($PSVersionTable.PSEdition -eq 'Core') {
    $forward = @()
    foreach ($name in $PSBoundParameters.Keys) {
        $value = $PSBoundParameters[$name]
        if ($value -is [switch]) {
            if ($value) { $forward += "-$name" }
        } else {
            $forward += @("-$name", "$value")
        }
    }

    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath @forward
    exit $LASTEXITCODE
}

Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;

public static class GrblPilotWindow
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int command);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);

    public static readonly IntPtr Topmost = new IntPtr(-1);
    public static readonly IntPtr NoTopmost = new IntPtr(-2);
    public const uint NoSizeNoMoveShow = 0x0001 | 0x0002 | 0x0040;   // NOSIZE | NOMOVE | SHOWWINDOW
    public const uint NoSizeNoMove = 0x0001 | 0x0002;
}
'@

$target = Get-Process -Name $Process -ErrorAction SilentlyContinue |
    Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1

if (-not $target) {
    throw "No window found for process '$Process'. Start the app first (agent/tools/run-app-with-simulator.ps1)."
}

$hwnd = $target.MainWindowHandle
$floated = $false

try {
    if (-not $NoTopmost) {
        [void][GrblPilotWindow]::ShowWindow($hwnd, 9)   # SW_RESTORE
        [void][GrblPilotWindow]::SetWindowPos($hwnd, [GrblPilotWindow]::Topmost, 0, 0, 0, 0,
            [GrblPilotWindow]::NoSizeNoMoveShow)
        $floated = $true
        Start-Sleep -Milliseconds $SettleMs
    }

    $rect = New-Object GrblPilotWindow+RECT
    [void][GrblPilotWindow]::GetWindowRect($hwnd, [ref]$rect)

    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top

    if ($width -le 0 -or $height -le 0) {
        throw "The window reports no usable size ($width x $height)."
    }

    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)

    try {
        if ($PrintWindow) {
            $hdc = $graphics.GetHdc()
            try {
                if (-not [GrblPilotWindow]::PrintWindow($hwnd, $hdc, 2)) {
                    Write-Warning 'PrintWindow failed; the captured frame may be empty.'
                }
            } finally {
                $graphics.ReleaseHdc($hdc)
            }
        } else {
            $graphics.CopyFromScreen(
                (New-Object System.Drawing.Point($rect.Left, $rect.Top)),
                [System.Drawing.Point]::Empty,
                (New-Object System.Drawing.Size($width, $height)))
        }

        $shot = $bitmap

        if ($Crop) {
            $parts = $Crop -split ','
            if ($parts.Count -ne 4) { throw "-Crop must be 'x,y,width,height'." }

            $region = New-Object System.Drawing.Rectangle `
                ([int]$parts[0]), ([int]$parts[1]), ([int]$parts[2]), ([int]$parts[3])
            $shot = $bitmap.Clone($region, $bitmap.PixelFormat)
        }

        if (-not $Out) {
            $root = if ($env:GRBLPILOT_E2E_ARTIFACTS) { $env:GRBLPILOT_E2E_ARTIFACTS } else { Join-Path $env:TEMP 'grblpilot-e2e' }
            $dir = Join-Path $root 'manual\shots'
            New-Item -ItemType Directory -Force -Path $dir | Out-Null

            $name = 'app-{0}{1}.png' -f (Get-Date -Format 'yyyyMMdd-HHmmss'),
                $(if ($Tag) { "-$Tag" } else { '' })
            $Out = Join-Path $dir $name
        } else {
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Out) | Out-Null
        }

        $shot.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
    } finally {
        $graphics.Dispose()
        $bitmap.Dispose()
    }
} finally {
    if ($floated) {
        [void][GrblPilotWindow]::SetWindowPos($hwnd, [GrblPilotWindow]::NoTopmost, 0, 0, 0, 0,
            [GrblPilotWindow]::NoSizeNoMove)
    }
}

$file = Get-Item $Out
Write-Output "shot: $($file.FullName) ($($file.Length) bytes)"
