param($Context, [string]$PrepareSeed)
# Package this generated fixture at configs/8910/StatsBots/seasons/current.json.
if ($PrepareSeed) {
    $record = @{Name='Lab player'; Updated=[DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
        Sample=@{Shots=99; Hits=40; Kills=36; Deaths=20; CombatSeconds=240}}
    @{Number=1; Players=@{'76561190000000001@steam'=$record}} |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $PrepareSeed -Encoding utf8NoBOM
    return
}
$ErrorActionPreference = 'Stop'
$uid = '76561190000000001@steam'
$me = $Context.Actor.id
$null = Start-LabRound -Role NtfPrivate -God
$null = Invoke-LabServer "/statsbots rank $uid" -Expect 'Placement.*shots 9[0-9]/100'
$null = Invoke-LabServer '/statsbots top' -Expect 'No placed players'
$null = Invoke-LabSetup '.warmuprank'
$null = Invoke-LabInput @{frames=30;inputFrames=2;keys=@(96)}
Invoke-LabScreenshot -Name placement | Out-Null
$null = Invoke-LabInput @{frames=30;inputFrames=2;keys=@(96)}

function Target {
    $spawn = (Invoke-LabServer '/bot_add' -Expect 'player_id=\d+') -join ' '
    $id = [int][regex]::Match($spawn, 'player_id=(\d+)').Groups[1].Value
    $null = Invoke-LabServer "/forcerole $id ClassD"
    Start-Sleep -Seconds 2
    $null = Invoke-LabServer "/effect Ensnared 1 120 $id" -Expect "affected 1"
    $null = Move-LabActor -Door GATE_A -ActorId $id
    return $id
}

$null = Move-LabActor -Door GATE_A
$id = Target
$actor = @(Observe | Where-Object id -eq $me)[0]
$gun = @($actor.items | Where-Object { "$_" -like 'Gun*' })[0]
if (!$gun) { throw 'Expected a native firearm in the NTF inventory' }
$null = Select-LabItem -Type "$gun"
$null = Invoke-LabInput @{frames=75;inputFrames=32;keys=@(115)}
$null = Invoke-LabSetup 'record-start season-placement'
try {
    for ($attempt = 0; $attempt -lt 4; $attempt++) {
        $target = @(Observe -Hitboxes | Where-Object id -eq $id)[0]
        if (!$target -or $target.role -eq 'Spectator') { $id = Target }
        $null = Set-LabAim -TargetActorId $id -StandOff 3
        $null = Invoke-LabInput @{frames=65;inputFrames=28;keys=@(323)}
        if (((Invoke-LabServer "/statsbots rank $uid") -join ' ') -match 'season 1 · (Bronze|Silver|Gold|Platinum|Diamond|Master) \d+') { break }
    }
    $null = Invoke-LabServer "/statsbots rank $uid" -Expect 'season 1 · (Bronze|Silver|Gold|Platinum|Diamond|Master) \d+'
    $deadline = [datetime]::UtcNow.AddSeconds(40)
    do {
        $rows = (Invoke-LabServer '/statsbots top') -join ' '
        $personal = (Invoke-LabServer "/statsbots rank $uid") -join ' '
        $score = [regex]::Match($personal, 'season 1 · ((?:Bronze|Silver|Gold|Platinum|Diamond|Master) \d+)').Groups[1].Value
        $listed = $score -and $rows.Contains("#1  OfflineLab-1  ·  $score")
        if ($listed) { break }
        Start-Sleep -Seconds 1
    } while ([datetime]::UtcNow -lt $deadline)
    if (!$listed) { throw "Personal rank and published standings did not converge. $personal / $rows" }
    $null = Invoke-LabSetup '.warmuprank'
    $null = Invoke-LabInput @{frames=40}
    Invoke-LabScreenshot -Name rated-hud | Out-Null
    $null = Invoke-LabSetup '.warmuptop'
    $null = Invoke-LabInput @{frames=45;inputFrames=2;keys=@(96)}
    Invoke-LabScreenshot -Name standings | Out-Null
} finally {
    Complete-LabRecordings
}
