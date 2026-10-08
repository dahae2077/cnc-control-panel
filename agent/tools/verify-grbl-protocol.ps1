<#
.SYNOPSIS
    Verifies agent/specs/grbl-protocol.md against the upstream Grbl/grblHAL sources it cites.

.DESCRIPTION
    The protocol document is only worth as much as its agreement with the real controllers, and
    the simulator is only worth as much as its agreement with the document. This script closes
    both loops mechanically:

      1. fetches the upstream files the document pins (commit SHAs) and compares the byte table,
         the state names, the report fields, the planner depth and the tool-change wording
      2. compares the simulator's own constants (GrblPilot.Simulator/GrblCommands.cs) with the document

    Step 2 always runs, so the script is useful without a network (-Offline).

.EXAMPLE
    pwsh agent/tools/verify-grbl-protocol.ps1
    pwsh agent/tools/verify-grbl-protocol.ps1 -Offline
#>
[CmdletBinding()]
param(
    [switch]$Offline,
    [string]$RepoRoot = (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))  # agent/tools/ -> repository root
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$docPath = Join-Path $RepoRoot 'agent/specs/grbl-protocol.md'
$simConstantsPath = Join-Path $RepoRoot 'GrblPilot.Simulator/GrblCommands.cs'
$workspace = Join-Path $env:TEMP 'grblpilot-protocol-verify'

# Upstream, pinned so a run is reproducible. Bumping these is a deliberate act: the document
# has to be re-read before the pins move.
$upstream = @(
    @{ Name = 'grbl.h'; Repo = 'grblHAL/core'; Sha = '451a539c6ed0f00499b8b48258f9aa7971fac384'; Path = 'grbl.h' }
    @{ Name = 'report.c'; Repo = 'grblHAL/core'; Sha = '451a539c6ed0f00499b8b48258f9aa7971fac384'; Path = 'report.c' }
    @{ Name = 'planner.h'; Repo = 'gnea/grbl'; Sha = 'bfb67f0c7963fe3ce4aaf8a97f9009ea5a8db36e'; Path = 'grbl/planner.h' }
    @{ Name = 'extensions.md'; Repo = 'John-Schreiber/grblHAL'; Sha = 'cee7b95bedd5bc5bc63e14f96eaf28b0d2fd4d17'; Path = 'doc/markdown/grblHAL%20extensions.md' }
)

$failures = [System.Collections.Generic.List[string]]::new()
$checks = [System.Collections.Generic.List[object]]::new()

function Add-Check([string]$Name, [int]$Checked, [int]$Bad, [string]$Detail) {
    $checks.Add([pscustomobject]@{ Check = $Name; Items = $Checked; Bad = $Bad; Detail = $Detail })
    if ($Bad -gt 0) { $failures.Add("$Name — $Detail") }
}

if (-not (Test-Path $docPath)) { throw "Not found: $docPath" }
$doc = Get-Content $docPath -Raw

# ── Parse the document ────────────────────────────────────────────────────────────

# | `0xNN` | `CMD_NAME` | ... — one byte per row by design, so this is exact.
$docBytes = @{}
foreach ($m in [regex]::Matches($doc, '(?m)^\|\s*`0x([0-9A-Fa-f]{2})`\s*\|\s*`(CMD_[A-Z0-9_]+)`')) {
    $docBytes[[int]("0x" + $m.Groups[1].Value)] = $m.Groups[2].Value
}

# | `State` | ... inside the state-name table
$docStates = @()
$stateSection = [regex]::Match($doc, '(?s)### 5\.1 상태 이름(.*?)### 5\.2')
foreach ($m in [regex]::Matches($stateSection.Value, '(?m)^\|\s*`([A-Za-z:0-9]+)`')) {
    $docStates += $m.Groups[1].Value
}

# | `Key:...` | ... inside the field table
$docFields = @()
$fieldSection = [regex]::Match($doc, '(?s)### 5\.2 필드(.*?)##')
foreach ($m in [regex]::Matches($fieldSection.Value, '(?m)^\|\s*`([A-Za-z]+):')) {
    $docFields += $m.Groups[1].Value
}

Write-Host "문서: 0x 바이트 $($docBytes.Count)개, 상태 $($docStates.Count)개, 필드 $($docFields.Count)개" -ForegroundColor Cyan

# ── Upstream comparison ───────────────────────────────────────────────────────────

if ($Offline) {
    Write-Host "오프라인: 원문 대조를 건너뜁니다(시뮬레이터 대조만 수행)." -ForegroundColor Yellow
}
else {
    New-Item -ItemType Directory -Force -Path $workspace | Out-Null

    foreach ($file in $upstream) {
        $target = Join-Path $workspace $file.Name
        if (-not (Test-Path $target)) {
            $url = "https://raw.githubusercontent.com/$($file.Repo)/$($file.Sha)/$($file.Path)"
            try { Invoke-WebRequest -Uri $url -OutFile $target -TimeoutSec 40 }
            catch { throw "원문을 받지 못했습니다: $url ($($_.Exception.Message))" }
        }
    }

    # 1. real-time byte values
    $header = Get-Content (Join-Path $workspace 'grbl.h') -Raw
    $upstreamBytes = @{}
    foreach ($m in [regex]::Matches($header, '#define\s+(CMD_[A-Z0-9_]+)\s+0x([0-9A-Fa-f]{2})')) {
        $upstreamBytes[$m.Groups[1].Value] = [int]("0x" + $m.Groups[2].Value)
    }

    $bad = 0; $detail = @()
    foreach ($value in $docBytes.Keys) {
        $name = $docBytes[$value]
        if (-not $upstreamBytes.ContainsKey($name)) { $bad++; $detail += "grbl.h에 없는 이름: $name"; continue }
        if ($upstreamBytes[$name] -ne $value) {
            $bad++
            $detail += ("{0}: 문서 0x{1:X2} vs 원문 0x{2:X2}" -f $name, $value, $upstreamBytes[$name])
        }
    }
    Add-Check '§4.1 실시간 바이트 ↔ grbl.h' $docBytes.Count $bad (($detail | Select-Object -First 5) -join '; ')

    # 2. status names
    $report = Get-Content (Join-Path $workspace 'report.c') -Raw
    $bad = 0; $detail = @()
    foreach ($state in $docStates) {
        $needle = $state -replace ':.*$', ':'
        if ($report -notmatch [regex]::Escape($needle)) { $bad++; $detail += "report.c에 없는 상태: $state" }
    }
    Add-Check '§5.1 상태 이름 ↔ report.c' $docStates.Count $bad (($detail | Select-Object -First 5) -join '; ')

    # 3. report fields
    $bad = 0; $detail = @()
    foreach ($field in $docFields) {
        if ($report -notmatch [regex]::Escape("|$field")) { $bad++; $detail += "report.c에 없는 필드: $field" }
    }
    Add-Check '§5.2 필드 ↔ report.c' $docFields.Count $bad (($detail | Select-Object -First 5) -join '; ')

    # 4. planner depth
    $planner = Get-Content (Join-Path $workspace 'planner.h') -Raw
    $actualDepth = [regex]::Match($planner, '#define\s+BLOCK_BUFFER_SIZE\s+(\d+)').Groups[1].Value
    $docDepth = [regex]::Match($doc, 'BLOCK_BUFFER_SIZE`?\(기본 (\d+)').Groups[1].Value
    Add-Check '§6.1 planner 깊이 ↔ planner.h' 1 ([int]($actualDepth -ne $docDepth)) `
        "원문 $actualDepth vs 문서 $docDepth"

    # 5. tool change wording
    $extensions = Get-Content (Join-Path $workspace 'extensions.md') -Raw
    $missing = @()
    foreach ($phrase in @('0xA3', 'secondary input buffer', 'cycle start')) {
        if ($extensions -notmatch [regex]::Escape($phrase)) { $missing += $phrase }
    }
    Add-Check '§8 공구 교체 ↔ extensions.md' 3 $missing.Count ("없는 문구: " + ($missing -join ', '))
}

# ── Simulator constants ───────────────────────────────────────────────────────────

if (-not (Test-Path $simConstantsPath)) { throw "Not found: $simConstantsPath" }
# The bytes the project defines are a subset of the protocol on purpose, so only the ones that
# exist are checked - both in the app's constants and in the simulator's copy of them.
$constantFiles = @(
    @{ Label = '앱(GrblConstants)'; Path = Join-Path $RepoRoot 'GrblPilot.Core/Grbl/GrblConstants.cs' }
    @{ Label = '시뮬레이터(GrblCommands)'; Path = Join-Path $RepoRoot 'GrblPilot.Simulator/GrblCommands.cs' }
)

foreach ($file in $constantFiles) {
    if (-not (Test-Path $file.Path)) { throw "Not found: $($file.Path)" }

    $source = Get-Content $file.Path -Raw
    $bad = 0; $checked = 0; $detail = @()

    foreach ($m in [regex]::Matches($source, '(?m)public const byte\s+(CMD_[A-Z0-9_]+)\s*=\s*0x([0-9A-Fa-f]{2})')) {
        $name = $m.Groups[1].Value
        $value = [int]("0x" + $m.Groups[2].Value)
        $checked++

        if (-not $docBytes.ContainsKey($value)) { $bad++; $detail += "문서에 없는 바이트: 0x$($value.ToString('X2')) ($name)"; continue }
        if ($docBytes[$value] -ne $name) { $bad++; $detail += "0x$($value.ToString('X2')): 코드 $name vs 문서 $($docBytes[$value])" }
    }

    Add-Check "상수 ↔ §4.1 [$($file.Label)]" $checked $bad (($detail | Select-Object -First 5) -join '; ')
}

# ── Report ────────────────────────────────────────────────────────────────────────

Write-Host ''
$checks | Format-Table -AutoSize | Out-String | Write-Host

if ($failures.Count -gt 0) {
    Write-Host "불일치 $($failures.Count)건:" -ForegroundColor Red
    $failures | ForEach-Object { Write-Host "  - $_" -ForegroundColor Red }
    exit 1
}

Write-Host '문서와 원문, 문서와 시뮬레이터가 일치합니다.' -ForegroundColor Green
exit 0
