<#
.SYNOPSIS
    Starts the GrblPilot.Simulator and the GrblPilot WPF app for manual debugging, and stops
    both again.

.DESCRIPTION
    The app's DEBUG build auto-connects to a simulator on the port configured in
    GrblPilot.App/appsettings.json ("Simulator:Port", default 2324) about two
    seconds after start-up, so the simulator must be listening first — this script starts
    them in that order and keeps their output in log files.

    PIDs are recorded so -Stop can clean up exactly the processes this script started.

    The simulator runs with a one-block planner buffer (-PlanBufferSize 1) by default:
    its `ok` for a line waits until the previous move has finished, so the app's progress
    (program listing, toolpath viewer) follows the axes line by line. With the real
    controller depth (15) a whole short program is acknowledged up front and the viewer
    jumps to the end before the machine has moved — fine for unit tests, useless for
    watching the two stay in step. Pass -PlanBufferSize 15 for that behaviour.

.EXAMPLE
    ./agent/tools/run-app-with-simulator.ps1
    ./agent/tools/run-app-with-simulator.ps1 -PlanBufferSize 15
    ./agent/tools/run-app-with-simulator.ps1 -Stop
#>
[CmdletBinding()]
param(
    # Must match "Simulator:Port" in GrblPilot.App/appsettings.json for auto-connect.
    [int]$Port = 2324,
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',

    # Planner blocks the simulator accepts ahead of the motion. 1 = line-by-line acks.
    [ValidateRange(1, 1000)][int]$PlanBufferSize = 1,

    [switch]$Stop
)

$ErrorActionPreference = 'Stop'

$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)  # agent/tools/ -> repository root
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

            # Wait for the exit: a running app holds its own bin DLLs, and the build below would
            # fail to copy them (MSB3027) while it is still shutting down.
            Wait-Process -Id $processId -Timeout 10 -ErrorAction SilentlyContinue
        }
    }

    Remove-Item $pidFile -Force -ErrorAction SilentlyContinue
}

if ($Stop) {
    Stop-TrackedProcesses
    exit 0
}

# Stop the previous pair *before* building: the app locks the DLLs in its own output folder.
Stop-TrackedProcesses

Write-Host "Building $Configuration..."
dotnet build (Join-Path $repo 'GrblPilot.slnx') -c $Configuration -v q --nologo
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

# The simulator is not part of GrblPilot.slnx, so build it on its own and find its output by
# glob: the target framework folder (net10.0) moved once already, and a hardcoded path kept
# launching a stale exe from the previous one without saying so.
Write-Host "Building GrblPilot.Simulator $Configuration..."
dotnet build (Join-Path $repo 'GrblPilot.Simulator\GrblPilot.Simulator.csproj') -c $Configuration -v q --nologo
if ($LASTEXITCODE -ne 0) { throw 'Simulator build failed.' }

# Output lives under the repository root, one folder per project (see Directory.Build.props).
$simulatorExe = Get-ChildItem -Path (Join-Path $repo "bin\GrblPilot.Simulator\bin\$Configuration") `
        -Filter 'GrblPilot.Simulator.exe' -Recurse -File -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1 -ExpandProperty FullName

$appExe = Join-Path $repo "bin\GrblPilot.App\bin\$Configuration\net10.0-windows\GrblPilot.App.exe"

foreach ($exe in @($simulatorExe, $appExe)) {
    if ([string]::IsNullOrEmpty($exe) -or -not (Test-Path $exe)) { throw "Not found: $exe" }
}

$simulator = Start-Process -FilePath $simulatorExe `
    -ArgumentList '--port', $Port, '--plan-buffer', $PlanBufferSize `
    -RedirectStandardOutput (Join-Path $logDir 'simulator.log') `
    -RedirectStandardError (Join-Path $logDir 'simulator.err.log') `
    -WindowStyle Hidden -PassThru
Write-Host ("simulator started (pid {0}) on port {1}, plan buffer {2} block(s)" -f `
    $simulator.Id, $Port, $PlanBufferSize)
Write-Host ("  exe: {0}" -f $simulatorExe)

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
if ($PlanBufferSize -eq 1) {
    Write-Host "Motion : acks wait for the previous move — the viewer follows the axes 1:1"
} else {
    Write-Host "Motion : the controller accepts $PlanBufferSize blocks ahead (real controller = 15)"
}
Write-Host "Stop   : ./agent/tools/run-app-with-simulator.ps1 -Stop"
