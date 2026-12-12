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
function Wait-TourStep([string]$Stage, [int]$Seconds=12) {
    $end = [DateTime]::UtcNow.AddSeconds($Seconds)
    do {
        $latest = Get-Content -LiteralPath $run.serverLog -Tail 180 | Where-Object { $_ -match '\[SurfaceTour\]' } | Select-Object -Last 1
        if ($latest -match 'failed|unavailable') { throw $latest }
        if ($latest -match "\[SurfaceTour\] $Stage ") { Write-Output "$Stage $(Get-Date -Format HH:mm:ss)"; return }
        Start-Sleep -Milliseconds 100
    } until ([DateTime]::UtcNow -gt $end)
    Save-BetaFrame "$evidence/failed-$Stage.png" | Out-Null
    throw "Expected $Stage, got $latest"
}

function Get-TourFrames([double]$Seconds) {
    $fps = (Invoke-LabInput @{frames=10}).observedFps
    [int][Math]::Clamp([Math]::Ceiling($fps*$Seconds),5,140)
}
function Send-HeldKey([int]$Key, [double]$Seconds) {
    $ticks = Get-TourFrames $Seconds
    Send-TourKey $Key $ticks ($ticks+4)
}
function Invoke-GuardTrial([string]$Name, [int]$Choice) {
    Send-TourKey 114 50 53
    if ($Name -eq 'first') { Wait-TourStep Hunt }
    Start-Sleep -Milliseconds 3400
    Send-TourKey 99 2 6
    Wait-TourStep Pounce 5
    Start-Sleep -Milliseconds 650
    Save-TourState "$Name-curse"
    $ticks = [Math]::Max(32,(Get-TourFrames 2.1))
    Invoke-LabInput @{ frames=($ticks+5); audio=$true; keyFrames=@(
        @{key=324; start=0; end=($ticks+3)}, @{key=323; start=$ticks; end=($ticks+2)}
    ) } | Out-Null
    Wait-TourStep Drag 3
    Start-Sleep -Milliseconds 500
    Save-BetaFrame "$evidence/$Name-grab.png" | Out-Null
    Send-HeldKey 119 2.1
    Wait-TourStep Steal 2
    Save-TourState "$Name-line"
    Send-TourKey $Choice 2 5
}

Start-BetaRecording -Name 'trial' -Audio | Out-Null
try {
    # Use the player console to enter the same practice lane directly.
    Invoke-LabInput @{frames=10; inputFrames=2; keys=@(96)} | Out-Null
    & "$Harness/experiments/beta15/console-text.ps1" -Profile $run.clientProfile -Text '.tour 953' | Out-Null
    Invoke-LabInput @{frames=12; inputFrames=2; keys=@(13)} | Out-Null
    Invoke-LabInput @{frames=8; inputFrames=2; keys=@(96)} | Out-Null
    Wait-TourStep Mask
    Start-Sleep -Seconds 9
    Wait-TourStep Mask 1
    Send-TourKey 122 3 10
    Invoke-LabInput @{frames=12; inputFrames=8; cursorX=0.355; cursorY=0.55} | Out-Null
    Save-TourState menu
    Invoke-LabInput @{frames=12; inputFrames=3; cursorX=0.355; cursorY=0.55; keys=@(323)} | Out-Null
    Wait-TourStep Bewitch
    Start-Sleep -Seconds 6
    Save-TourState scientist
    Send-TourKey 102 85 88
    Wait-TourStep Slash
    Start-Sleep -Milliseconds 1250
    Save-TourState hexed
    Send-TourKey 323 4 8
    Wait-TourStep Conceal
    Start-Sleep -Seconds 5
    Send-TourKey 114 50 53
    Wait-TourStep Reveal
    Start-Sleep -Seconds 6
    Save-TourState guard
    Invoke-GuardTrial first 324
    Wait-TourStep Final
    Start-Sleep -Seconds 9
    Save-TourState stolen
    Invoke-GuardTrial second 323
    Wait-TourStep Finish
    Start-Sleep -Seconds 2
    Save-TourState success
    Start-Sleep -Seconds 5
    Save-TourState returned
} finally {
    $clip = Stop-BetaRecording
    $clip.path
    if (!$clip.synchronized) { throw 'Tour capture lost audio synchronization.' }
}
