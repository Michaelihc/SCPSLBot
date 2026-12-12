# Run immediately after session.ps1 -Action start -Fixture none on a fresh, owned
# 15.0 profile with Standard warmup. Review the client recording and role/position
# samples together. A lesson timer alone does not establish a successful action.
param(
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9_-]+$')][string]$Session,
    [string]$Harness = 'C:\wt\offline-release-15',
    [string]$Root = 'C:\sl-clients\beta15-observer',
    # Optional second owned 15.0 server configured as the tour's loopback destination.
    [ValidatePattern('^[A-Za-z0-9_-]+$')][string]$BetaProfile
)
$ErrorActionPreference = 'Stop'
$run = Get-Content -Raw -LiteralPath "$Root/sessions/$Session.json" | ConvertFrom-Json
if ($run.preset -ne 'test' -or $run.status -ne 'ready' -or $run.mode -ne 'official-15.0') {
    throw 'Expected an owned ready official 15.0 test session.'
}
$evidence = $run.evidence
if ($BetaProfile) {
    $destination = Get-Content -Raw -LiteralPath "$Root/profiles/$BetaProfile/server.json" | ConvertFrom-Json
    $config = Get-Content -LiteralPath "$($run.labApi)/configs/$($run.port)/BotRoundControl/config.yml"
    if ($destination.mode -ne 'official-15.0' -or $destination.port -eq $run.port -or
        !($config -match "^tour_beta_reconnect_port:\s+$($destination.port)\s*$")) {
        throw 'Expected a separate local 15.0 server on the configured tour port.'
    }
}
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
function Get-TourStep {
    Get-Content -LiteralPath $run.serverLog -Tail 180 | Where-Object { $_ -match '\[SurfaceTour\]' } | Select-Object -Last 1
}
function Wait-TourStep([string]$Stage, [int]$Seconds=12) {
    $end = [DateTime]::UtcNow.AddSeconds($Seconds)
    do {
        $latest = Get-TourStep
        if ($latest -match 'failed|unavailable') { throw $latest }
        if ($latest -match "\[SurfaceTour\] $Stage ") { Write-Output "$Stage $(Get-Date -Format HH:mm:ss)"; return }
        Start-Sleep -Milliseconds 100
    } until ([DateTime]::UtcNow -gt $end)
    Save-BetaFrame "$evidence/failed-$Stage.png" | Out-Null
    throw "Expected $Stage, got $latest"
}

function Invoke-TourApproach([switch]$Pedestal) {
    # The middle scientist stands at z = -4. Stop within Slash range even when
    # frame time changes between the initial approach and the curse.
    $command = Join-Path $run.labApi 'fixture-command.txt'
    $fps = (Invoke-LabInput @{frames=10}).observedFps
    for ($i = 0; $i -lt 15; $i++) {
        Start-Sleep -Milliseconds 250
        if (Test-Path -LiteralPath $command) { throw 'Another fixture command is pending.' }
        $before = @(Select-String -LiteralPath $run.serverLog -SimpleMatch 'OFFICIAL15 fixture state:').Count
        [IO.File]::WriteAllText($command, 'status')
        $end = [DateTime]::UtcNow.AddSeconds(2)
        do {
            Start-Sleep -Milliseconds 100
            $states = @(Select-String -LiteralPath $run.serverLog -SimpleMatch 'OFFICIAL15 fixture state:')
        } until ($states.Count -gt $before -or [DateTime]::UtcNow -gt $end)
        if ($states.Count -le $before -or $states[-1].Line -notmatch 'position=\(([-\d.]+),[^,]+,\s*([-\d.]+)\)') {
            throw 'Missing practice position.'
        }
        if ($Pedestal) {
            # On a fresh profile, seat zero faces the left gold pedestal.
            $distance = 86.25 - [double]$Matches[1]
            $key = if ($distance -gt 0) { 100 } else { 97 }
        } else {
            $distance = -5.4 - [double]$Matches[2]
            $key = if ($distance -gt 0) { 119 } else { 115 }
        }
        if ([Math]::Abs($distance) -lt 0.36) { return }
        $frames = [int][Math]::Clamp([Math]::Abs($distance)*$fps/5, 2, 30)
        $fps = (Invoke-LabInput @{frames=$frames+4; inputFrames=$frames; keys=@($key)}).observedFps
    }
    throw 'Unable to reach the interaction point.'
}

function Invoke-GuardTrial([string]$Name, [int]$Choice) {
    Send-TourKey 114 50 53
    if ($Name -eq 'first') { Wait-TourStep Hunt }
    Start-Sleep -Milliseconds 3400
    Send-TourKey 99 2 6
    Wait-TourStep Pounce 5
    Start-Sleep -Milliseconds 1450
    Save-TourState "$Name-curse"
    $fps = (Invoke-LabInput @{frames=8}).observedFps
    $ticks = [int][Math]::Clamp(2.4*$fps,14,100)
    $charge = Invoke-LabInput @{ frames=($ticks+5); audio=$true; keyFrames=@(
        @{key=324; start=0; end=($ticks+3)}, @{key=323; start=$ticks; end=($ticks+2)}
    ) }
    Wait-TourStep Drag 3
    Start-Sleep -Milliseconds 300
    # The frame rate can change sharply when the grapple camera takes over.
    # Keep moving in short bursts until the server observes the stripe crossing.
    $fps = $charge.observedFps
    $until = [DateTime]::UtcNow.AddSeconds(5)
    do {
        $walk = [int][Math]::Clamp(0.48*$fps, 3, 19)
        $fps = (Invoke-LabInput @{ frames=$walk+1; inputFrames=$walk; keys=@(119) }).observedFps
        $step = Get-Content -LiteralPath $run.serverLog -Tail 100 |
            Where-Object { $_ -match '\[SurfaceTour\]' } | Select-Object -Last 1
        if ($step -match '\[SurfaceTour\] Steal ') { break }
        if ($step -notmatch '\[SurfaceTour\] Drag ') { throw "Lost grapple before crossing the line. $step" }
    } while ([DateTime]::UtcNow -lt $until)
    if ($step -notmatch '\[SurfaceTour\] Steal ') { throw 'Grapple did not cross the line in time.' }
    Send-TourKey $Choice 3 5
    Save-TourState "$Name-line"
}

Start-BetaRecording -Name 'trial' -Audio | Out-Null
try {
    # Use the player console to enter the shared showcase.
    Invoke-LabInput @{frames=10; inputFrames=2; keys=@(96)} | Out-Null
    & "$Harness/experiments/beta15/console-text.ps1" -Profile $run.clientProfile -Text '.tour 953' | Out-Null
    Invoke-LabInput @{frames=12; inputFrames=2; keys=@(13)} | Out-Null
    Invoke-LabInput @{frames=8; inputFrames=2; keys=@(96)} | Out-Null
    Wait-TourStep Gallery
    Start-Sleep -Seconds 3
    Save-TourState observer
    Start-Sleep -Seconds 5
    Save-TourState colleague
    Invoke-TourApproach -Pedestal
    Invoke-LabInput @{frames=14; inputFrames=10; dy=-0.96} | Out-Null
    Save-TourState teal
    $hold = [int][Math]::Clamp((Invoke-LabInput @{frames=10}).observedFps * 1.25, 16, 100)
    Send-TourKey 101 $hold ($hold+3)
    Wait-TourStep Mask
    Start-Sleep -Seconds 6
    # A completed SCP-173 disguise must not unlock the scientist exercise.
    Send-TourKey 122 3 10
    Invoke-LabInput @{frames=12; inputFrames=8; cursorX=0.355; cursorY=0.55} | Out-Null
    Save-TourState menu
    Invoke-LabInput @{frames=12; inputFrames=3; cursorX=0.355; cursorY=0.55; keys=@(323)} | Out-Null
    Start-Sleep -Seconds 7
    Wait-TourStep Mask 1
    Save-TourState statue
    Send-TourKey 122 3 10
    Invoke-LabInput @{frames=12; inputFrames=8; cursorX=0.5; cursorY=0.45} | Out-Null
    Save-TourState whitecoat
    Invoke-LabInput @{frames=12; inputFrames=3; cursorX=0.5; cursorY=0.45; keys=@(323)} | Out-Null
    Wait-TourStep Mimic
    Start-Sleep -Seconds 5
    Save-TourState medkit
    Invoke-LabInput @{frames=9; keyFrames=@(
        @{key=323; start=0; end=2}, @{key=324; start=5; end=7}
    )} | Out-Null
    Start-Sleep -Seconds 2
    Wait-TourStep Mimic 1
    Save-TourState cancelled
    Send-TourKey 323 3 7
    Start-Sleep -Milliseconds 1000
    Save-TourState bandaging
    Wait-TourStep Bewitch
    Start-Sleep -Seconds 5
    Save-TourState group
    Invoke-TourApproach
    Save-TourState scientist
    $fps = (Invoke-LabInput @{frames=10}).observedFps
    $hold = [int][Math]::Clamp($fps*2.6, 45, 140)
    Send-TourKey 102 $hold ($hold+3)
    # Frame rate can rise after the approach, shortening the first hold.
    Start-Sleep -Milliseconds 450
    if ((Get-TourStep) -match '\[SurfaceTour\] Bewitch ') {
        Send-TourKey 102 135 138
    }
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
    if ($BetaProfile) {
        Start-Sleep -Seconds 5
    } else {
        Start-Sleep -Seconds 17
        Save-TourState returned
    }
} finally {
    $clip = Stop-BetaRecording
    $clip.path
    if (!$clip.synchronized) { throw 'Tour capture lost audio synchronization.' }
}
if ($BetaProfile) {
    $joined = 'OFFICIAL15 native player joined'
    $before = @(Select-String -LiteralPath $destination.log -SimpleMatch $joined).Count
    # Avoid starting another audio capture across the reconnect.
    Invoke-LabInput @{frames=111; inputFrames=105; keys=@(101)} | Out-Null
    $end = [DateTime]::UtcNow.AddSeconds(25)
    do {
        Start-Sleep -Milliseconds 500
        if (@(Select-String -LiteralPath $destination.log -SimpleMatch $joined).Count -gt $before -and
            (Select-String -LiteralPath $run.serverLog -SimpleMatch "requested 15.0 beta via UDP $($destination.port).")) {
            Write-Output "Joined local beta on port $($destination.port)"
            return
        }
    } until ([DateTime]::UtcNow -gt $end)
    throw 'No confirmed transfer to the local beta.'
}
