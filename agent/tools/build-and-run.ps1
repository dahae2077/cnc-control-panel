<#
.SYNOPSIS
    Builds GrblPilot.slnx and starts the app, stopping whatever holds the build's output first.

.DESCRIPTION
    A running GrblPilot.App keeps its own .exe and .dll open, so the next build fails with
    MSB3027/MSB3021 ("file is being used by another process") and the binaries on disk stay the
    old ones — measured: a WPF app left running from an earlier session blocked
    `dotnet build GrblPilot.slnx` until it was killed. The viewer harness is the same. The
    simulator is not: it is not part of GrblPilot.slnx, so it holds nothing this build writes and
    is left running — killing it would also stop the app's DEBUG auto-connect from reaching a
    controller and loading its test_gcode.nc fixture.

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
    terminal does not need this. That path also writes <logDir>/app.log (the app's own diagnostics),
    because a window with no console swallows them.

    Either way the app is started **in its own folder**: the host reads appsettings.json from its
    content root, which is the working directory. Started anywhere else it comes up without the
    DEBUG auto-connect — and without the sample GCode that auto-load brings — instead of failing
    loudly (measured: the content root came out as c:\Windows\System32\spool\drivers\x64\3).

.EXAMPLE
    ./agent/tools/build-and-run.ps1

.EXAMPLE
    ./agent/tools/build-and-run.ps1 -Detached

.EXAMPLE
    ./agent/tools/build-and-run.ps1 -NoStart

.EXAMPLE
    ./agent/tools/build-and-run.ps1 -Stop
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',

    # Processes that hold the build's output. The simulator is deliberately not one of them: it is
    # not part of GrblPilot.slnx, so it cannot block this build, and killing it would take the app's
    # DEBUG auto-connect (and with it the test_gcode.nc fixture) down as well.
    [string[]]$ProcessName = @('GrblPilot.App', 'GrblPilot.ViewerHarness'),

    # Stop the running instances and exit without building.
    [switch]$Stop,

    # Build the solution but do not start the app.
    [switch]$NoStart,

    # Start the app outside this shell's process tree (see the description).
    [switch]$Detached,

    # Optional command-line arguments passed through to GrblPilot.App (e.g. --no-auto-connect).
    [string[]]$AppArgs = @()
)

$ErrorActionPreference = 'Stop'

$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)  # agent/tools/ -> repository root
# Output lives under the repository root, one folder per project (see Directory.Build.props).
$appExe = Join-Path $repo "bin/GrblPilot.App/bin/$Configuration/net10.0-windows/GrblPilot.App.exe"
$appProcess = 'GrblPilot.App'

# Same place run-app-with-simulator.ps1 keeps its logs, so app.log is in one place either way.
$logDir = if ($env:GRBLPILOT_E2E_ARTIFACTS) {
    Join-Path $env:GRBLPILOT_E2E_ARTIFACTS 'manual'
} else {
    Join-Path $env:TEMP 'grblpilot-e2e\manual'
}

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

Push-Location -LiteralPath $repo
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

if (-not (Test-Path -LiteralPath $appExe)) {
    throw "No application at $appExe — check that $Configuration builds GrblPilot.App."
}

function Start-App {
    $appDir = Split-Path -Parent $appExe

    if (-not $Detached) {
        if ($AppArgs.Count -gt 0) { Start-Process -FilePath $appExe -WorkingDirectory $appDir -ArgumentList $AppArgs } else { Start-Process -FilePath $appExe -WorkingDirectory $appDir }
        return
    }

    # Created outside this shell's job. An agent's shell reaps what it starts the moment the command
    # ends — measured: the app appeared, was answering, and was gone by the next command, with no
    # crash in the event log. Win32_Process.Create (through cmd, so the diagnostics have somewhere to
    # go) leaves it running for whoever asked for it.

    $argSuffix = ''
    if ($AppArgs.Count -gt 0) {
        $quoted = foreach ($arg in $AppArgs) { if ($arg -match '\s') { "`"$arg`"" } else { $arg } }
        $argSuffix = ' ' + ($quoted -join ' ')
    }
    $commandLine = "`"$appExe`"$argSuffix"

    $created = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{
        CommandLine      = $commandLine

        # The app must start in its own folder: the host reads appsettings.json from its content
        # root, which is the working directory, so launched from anywhere else it comes up without
        # the DEBUG auto-connect — and without the sample GCode that auto-load brings (measured:
        # the content root came out as c:\Windows\System32\spool\drivers\x64\3).
        CurrentDirectory = $appDir
    }

    if ($created.ReturnValue -ne 0) {
        throw "Could not start $appExe (Win32_Process.Create returned $($created.ReturnValue))."
    }

}

Start-App

# A window that dies during start-up (a broken resource, a converter) is worth reporting here
# rather than leaving a script that claims it started the app.
Start-Sleep -Milliseconds 1500

$running = @(Get-Process -Name $appProcess -ErrorAction SilentlyContinue)

if ($running.Count -eq 0) {
    throw "$appExe exited during start-up."
}

Write-Host "Started $appProcess (PID $($running[0].Id)) from $appExe"

