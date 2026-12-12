# Run immediately after session.ps1 -Action start -Fixture none on a fresh, owned
# 15.0 profile with Standard warmup. Review the client recording and role/position
# samples together. A lesson timer alone does not establish a successful action.
param(
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9_-]+$')][string]$Session,
    [string]$Harness = 'C:\wt\offline-release-15',
    [string]$Root = 'C:\sl-clients\beta15-observer'
)
$ErrorActionPreference = 'Stop'
$run = Get-Content -Raw -LiteralPath "$Root/sessions/$Session.json" | ConvertFrom-Json
if ($run.preset -ne 'test' -or $run.status -ne 'ready' -or $run.mode -ne 'official-15.0') {
    throw 'Expected an owned ready official 15.0 test session.'
}
$evidence = $run.evidence
Import-Module "$Harness/experiments/beta15/lab-control.psm1" -Force
Initialize-BetaLab -Evidence $evidence -ClientId $run.clientPid -CapturePreset test

function Send-TourKey([int]$Key, [int]$Hold, [int]$Frames) {
    Invoke-LabInput @{ frames=$Frames; audio=$true; keys=@($Key); inputFrames=$Hold } | Out-Null
}
function Save-TourState([string]$Name) {
    Save-BetaFrame "$evidence/$Name.png" | Out-Null
    $command = Join-Path $run.labApi 'fixture-command.txt'
    if (Test-Path -LiteralPath $command) { throw 'Another fixture command is pending.' }
    [IO.File]::WriteAllText($command, 'status')
}
function Wait-TourStep([string]$Stage) {
    $deadline = [DateTime]::UtcNow.AddSeconds(32)
    do {
        $lines = Get-Content -LiteralPath $run.serverLog -Tail 150
        if ($lines -match '\[SurfaceTour\] Tour unavailable') { throw 'Tour unavailable' }
        if ($lines -match "\[SurfaceTour\] $Stage ") { break }
        Start-Sleep -Milliseconds 150
        if ([DateTime]::UtcNow -gt $deadline) { throw "Missing stage $Stage" }
    } while ($true)
    Start-Sleep -Milliseconds 1650
    Save-TourState $Stage
}

Start-BetaRecording -Name 'tour' -Audio | Out-Null
try {
    Wait-TourStep gateA
    Send-TourKey 119 43 45   # walk to the steps
    Wait-TourStep cassie
    Send-TourKey 119 83 86
    Wait-TourStep gateB
    Wait-TourStep fox
    Start-Sleep -Milliseconds 4500
    Send-TourKey 122 4 8     # Z after spawn cooldown
    Start-Sleep -Milliseconds 650
    Save-TourState menu
    Send-TourKey 27 4 9      # Escape
    Wait-TourStep essence
    Wait-TourStep reveal
    Send-TourKey 114 40 42   # R
    Start-Sleep -Milliseconds 1800
    Save-TourState revealed
    Wait-TourStep hunt
    Send-TourKey 99 54 56    # C
    Start-Sleep -Milliseconds 2300
    Save-TourState hunting
    Wait-TourStep pounce
    Invoke-LabInput @{ frames=103; audio=$true; keyFrames=@(
        @{key=324; start=0; end=98}, @{key=323; start=91; end=96}
    ) } | Out-Null
    Start-Sleep -Milliseconds 1800
    Save-TourState leap
    Wait-TourStep exit
    Send-TourKey 99 51 54
    Start-Sleep -Milliseconds 2000
    Send-TourKey 114 38 40
    Start-Sleep -Seconds 12
    Save-TourState returned
} finally {
    $clip = Stop-BetaRecording
    if (!$clip.synchronized) { throw 'Tour capture lost audio synchronization.' }
    $clip.path
}
