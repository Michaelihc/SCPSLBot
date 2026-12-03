param($Context)
$ErrorActionPreference = 'Stop'

if ((Get-LabRound).state -eq 'lobby') {
    $null = Start-LabRound
}
$actorId = $Context.Actor.id
$null = Invoke-LabServer "/forcerole $actorId NtfPrivate"
$null = Wait-LabActor { param($actor) $actor.role -eq 'NtfPrivate' } 'Expected the warmup player to spawn'
$null = Invoke-LabServer "/god $actorId enable"
$settings = Wait-LabCondition -Message 'The client did not receive both menu sections' -Condition {
    $clientSettings = Get-LabSettings
    $ids = @($clientSettings.settings.id)
    if ($ids -contains 1130003 -and $ids -contains 1090001 -and $ids -contains 1090002) {
        $clientSettings
    }
}
$warmup = @($settings.settings | Where-Object { $_.id -ge 1130000 -and $_.id -lt 1131000 })
$useKeys = @($settings.settings | Where-Object { $_.id -in @(1090001, 1090002) -and $_.type -eq 'SSKeybindSetting' })
if ($warmup.Count -lt 2 -or $useKeys.Count -ne 2) {
    throw 'Expected the warmup panel and both shared use keys in the client settings'
}
if ($warmup[-1].index -ge $useKeys[0].index) {
    throw 'Expected every warmup control to appear above Primary Use and Secondary Use'
}
@($warmup + $useKeys) | Select-Object index, id, label | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $Context.Evidence 'warmup-menu-order.json') -Encoding utf8

$null = Invoke-LabInput @{frames=30; inputFrames=2; keys=@(27)}
Invoke-LabClick @((Get-LabUi) | Where-Object name -eq 'Settings')[0]
Invoke-LabClick @((Get-LabUi) | Where-Object name -eq 'Button Server-specific')[0]
$settings = Get-LabSettings
if (!$settings.tabOpen) { throw 'The native Server-Specific Settings tab did not open' }
$null = Invoke-LabScreenshot -Name warmup-controls

$view = $settings.viewport.rect
for ($step = 0; $step -lt 12; $step++) {
    $secondary = $settings.settings | Where-Object id -eq 1090002
    if ($secondary.rect.y0 -ge $view.y0) { break }
    $null = Invoke-LabInput @{
        frames=24; inputFrames=3; scroll=-0.1
        cursorX=($view.x0+$view.x1)/2; cursorY=($view.y0+$view.y1)/2
    }
    $settings = Get-LabSettings
}
$secondary = $settings.settings | Where-Object id -eq 1090002
if (!$secondary.rect -or $secondary.rect.y0 -lt $view.y0 -or $secondary.rect.y1 -gt $view.y1) {
    throw 'Secondary Use did not scroll into the settings viewport'
}
$null = Invoke-LabScreenshot -Name shared-use-keys
