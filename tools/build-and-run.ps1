<#
.SYNOPSIS
    Builds GrblPilot.slnx and starts the app, stopping whatever holds the build's output first.

.DESCRIPTION
    A running GrblPilot.Wpf.App keeps its own .exe and .dll open, so the next build fails with
    MSB3027/MSB3021 ("file is being used by another process") and the binaries on disk stay the
    old ones — measured: a WPF app left running from an earlier session blocked
    `dotnet build GrblPilot.slnx` until it was killed. The same is true of the viewer harness and
    the simulator, which a person may well have left open.

    So this is the order the project builds in:

      1. force-stop the running instances that hold the output,
      2. build the solution — a failed build starts nothing,
      3. start the freshly built app (a stale instance on screen is how "I fixed it but nothing
         changed" happens).

    -Stop only does step 1, -NoStart stops after step 2 (for a build whose only consumer is
    `dotnet test`, which would otherwise be blocked by the app this script just started).

    The app is the sender, so a job it was streaming keeps running on the controller after the
    kill — the machine must be idle before this is used on a live controller.

    -Detached starts the app through Win32_Process.Create instead of Start-Process, so it does not
    belong to this shell's process tree. An agent's shell reaps what it starts when the command
    ends, which is why an app started here can be on screen and then gone (measured: answering with
    its window up one command, absent the next, and nothing in the event log). A person's own
    terminal does not need this.

.EXAMPLE
    ./tools/build-and-run.ps1

.EXAMPLE
    ./tools/build-and-run.ps1 -Detached

.EXAMPLE
    ./tools/build-and-run.ps1 -NoStart

.EXAMPLE
    ./tools/build-and-run.ps1 -Stop
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',

    # Processes that hold the build's output. The app is the one a person leaves running.
    [string[]]$ProcessName = @('GrblPilot.Wpf.App', 'GrblPilot.Wpf.ViewerHarness', 'GrblSimulator'),

    # Stop the running instances and exit without building.
    [switch]$Stop,

    # Build the solution but do not start the app.
    [switch]$NoStart,

    # Start the app outside this shell's process tree (see the description).
    [switch]$Detached
)

$ErrorActionPreference = 'Stop'

$repo = Split-Path -Parent $PSScriptRoot
$appExe = Join-Path $repo "GrblPilot.Wpf.App/bin/$Configuration/net10.0-windows/GrblPilot.Wpf.App.exe"
$appProcess = 'GrblPilot.Wpf.App'

function Stop-RunningInstances {
    $stopped = 0

    foreach ($name in $ProcessName) {
        foreach ($process in @(Get-Process -Name $name -ErrorAction SilentlyContinue)) {
            try {
                $process.Kill()

                # The file handles are released when the process is gone, not when the kill is
                # issued, so wait for that before the build looks at the output.
                $process.WaitForExit(5000) | Out-Null
                Write-Host "Stopped $($process.ProcessName) (PID $($process.Id))."

                if ($name -eq $appProcess) {
                    Write-Host '  note: the app is the sender — a job it was streaming keeps running on the controller.'
                }

                $stopped++
            }
            catch {
                Write-Warning "Could not stop $($process.ProcessName) (PID $($process.Id)): $($_.Exception.Message)"
            }
        }
    }

    if ($stopped -eq 0) {
        Write-Host 'No running instance to stop.'
    }

    return $stopped
}

Stop-RunningInstances | Out-Null

if ($Stop) {
    return
}

Push-Location $repo
try {
    Write-Host "Building GrblPilot.slnx ($Configuration)..."

    dotnet build GrblPilot.slnx -c $Configuration --nologo

    if ($LASTEXITCODE -ne 0) {
        throw "The build failed (dotnet build exit $LASTEXITCODE) — nothing was started."
    }
}
finally {
    Pop-Location
}

if ($NoStart) {
    Write-Host 'Built. Not starting the app (-NoStart).'
    return
}

if (-not (Test-Path $appExe)) {
    throw "No application at $appExe — check that $Configuration builds GrblPilot.Wpf.App."
}

function Start-App {
    if (-not $Detached) {
        return (Start-Process -FilePath $appExe -PassThru).Id
    }

    # Created outside this shell's job. An agent's shell reaps what it starts the moment the command
    # ends — measured: the app appeared, was answering, and was gone by the next command, with no
    # crash in the event log. Win32_Process.Create leaves it running for whoever asked for it.
    $created = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{
        CommandLine = "`"$appExe`""
    }

    if ($created.ReturnValue -ne 0) {
        throw "Could not start $appExe (Win32_Process.Create returned $($created.ReturnValue))."
    }

    return [int]$created.ProcessId
}

$appPid = Start-App

# A window that dies during start-up (a broken resource, a converter) is worth reporting here
# rather than leaving a script that claims it started the app.
Start-Sleep -Milliseconds 1500

if (-not (Get-Process -Id $appPid -ErrorAction SilentlyContinue)) {
    throw "$appExe exited during start-up."
}

Write-Host "Started $($appProcess) (PID $appPid) from $appExe"

