<#
.SYNOPSIS
    Starts the GrblSimulator and the GrblPilot Avalonia app for manual debugging, and stops
    both again.

.DESCRIPTION
    The app's DEBUG build auto-connects to a simulator on the port configured in
    GrblPilot.Avalonia.App/appsettings.json ("Simulator:Port", default 2324) about two
    seconds after start-up, so the simulator must be listening first — this script starts
    them in that order and keeps their output in log files.

    PIDs are recorded so -Stop can clean up exactly the processes this script started.

.EXAMPLE
    ./tools/run-app-with-simulator.ps1
    ./tools/run-app-with-simulator.ps1 -Stop
#>
[CmdletBinding()]
param(
    # Must match "Simulator:Port" in GrblPilot.Avalonia.App/appsettings.json for auto-connect.
    [int]$Port = 2324,
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
    [switch]$Stop
)

$ErrorActionPreference = 'Stop'

$repo = Split-Path -Parent $PSScriptRoot
$logDir = if ($env:GRBLPILOT_E2E_ARTIFACTS) {
    Join-Path $env:GRBLPILOT_E2E_ARTIFACTS 'manual'
} else {
    Join-Path $env:TEMP 'grblpilot-e2e\manual'
}
$pidFile = Join-Path $logDir 'pids.txt'
New-Item -ItemType Directory -Force -Path $logDir | Out-Null

function Stop-TrackedProcesses {
    if (-not (Test-Path $pidFile)) {
        Write-Host "Nothing to stop (no $pidFile)."
        return
    }

    foreach ($line in Get-Content $pidFile) {
        $parts = $line -split '=', 2
        if ($parts.Count -ne 2) { continue }

        $processId = 0
        if (-not [int]::TryParse($parts[1], [ref]$processId)) { continue }

        if (Get-Process -Id $processId -ErrorAction SilentlyContinue) {
            Stop-Process -Id $processId -Force
            Write-Host ("stopped {0} (pid {1})" -f $parts[0], $processId)
        }
    }

    Remove-Item $pidFile -Force -ErrorAction SilentlyContinue
}

if ($Stop) {
    Stop-TrackedProcesses
    exit 0
}

Write-Host "Building $Configuration..."
dotnet build (Join-Path $repo 'GrblPilot.slnx') -c $Configuration -v q --nologo
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

$simulatorExe = Join-Path $repo "GrblSimulator\bin\$Configuration\net9.0\GrblSimulator.exe"
$appExe = Join-Path $repo "GrblPilot.Avalonia.App\bin\$Configuration\net9.0\GrblPilot.Avalonia.App.exe"

foreach ($exe in @($simulatorExe, $appExe)) {
    if (-not (Test-Path $exe)) { throw "Not found: $exe" }
}

Stop-TrackedProcesses   # never leave a previous pair behind

$simulator = Start-Process -FilePath $simulatorExe -ArgumentList '--port', $Port `
    -RedirectStandardOutput (Join-Path $logDir 'simulator.log') `
    -RedirectStandardError (Join-Path $logDir 'simulator.err.log') `
    -WindowStyle Hidden -PassThru
Write-Host ("simulator started (pid {0}) on port {1}" -f $simulator.Id, $Port)

Start-Sleep -Seconds 2   # the app auto-connects ~2s after it starts

$app = Start-Process -FilePath $appExe -WorkingDirectory (Split-Path $appExe) `
    -RedirectStandardOutput (Join-Path $logDir 'app.log') `
    -RedirectStandardError (Join-Path $logDir 'app.err.log') `
    -PassThru
Write-Host ("app started (pid {0})" -f $app.Id)

@("simulator=$($simulator.Id)", "app=$($app.Id)") | Set-Content -Path $pidFile

Write-Host ""
Write-Host "Logs   : $logDir"
Write-Host "  app.log        app diagnostics (auto-connect result, errors)"
Write-Host "  simulator.log  controller protocol traffic"
Write-Host "Stop   : ./tools/run-app-with-simulator.ps1 -Stop"
