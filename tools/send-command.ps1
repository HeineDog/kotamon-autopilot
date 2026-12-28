# Sends commands to the running mod, which runs them in order. Needs CommandFile = true in the mod's settings.
# Example: .\tools\send-command.ps1 clean, upgrade, 'autopilot on'
param(
    [Parameter(Mandatory)][ValidateSet('clean', 'upgrade', 'packs', 'sell', 'sell value', 'forecast', 'autopilot on', 'autopilot off', 'stop')][string[]]$Command,
    [string]$GameDir
)
$ErrorActionPreference = 'Stop'
$GameDir = & "$PSScriptRoot\find-game.ps1" -GameDir $GameDir
if (-not (Get-Process Kotamon -ErrorAction SilentlyContinue)) { throw 'KOTAMON is not running' }
$settings = "$GameDir\BepInEx\config\heinedog.kotamon.autopilot.cfg"
if (-not (Test-Path -LiteralPath $settings) -or -not (Select-String -LiteralPath $settings -Pattern '^CommandFile = true' -Quiet)) { throw 'Set CommandFile = true in the settings and restart the game' }

$file = "$GameDir\BepInEx\autopilot-commands.txt"
if (Test-Path -LiteralPath $file) { throw 'Earlier commands have not been read yet: the game may be paused or closed' }
# Written aside and then moved, so the mod never reads half a file.
[IO.File]::WriteAllLines("$file.tmp", $Command)
[IO.File]::Move("$file.tmp", $file)
$limit = (Get-Date).AddSeconds(15)
while ((Test-Path -LiteralPath $file) -and (Get-Date) -lt $limit) { Start-Sleep -Milliseconds 250 }
if (Test-Path -LiteralPath $file) { [IO.File]::Delete($file); throw 'The game did not read the commands, so they were withdrawn' }
'Commands received: ' + ($Command -join ', ')