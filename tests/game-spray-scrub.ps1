<#
.SYNOPSIS
  The sponge still cleans a drawing of the game itself (SpraySurface) after the spray list is cached per stroke.

.DESCRIPTION
  Needs a running Debug build in a slot with a loaded save. `dripspray` draws on the nearest empty surface and
  logs where it is; the script stands in front of it, holds the sponge down (`dripspray wipe`) and checks that
  the drawing's painted pixel count reaches zero. The tp snaps the player to a nearby spot, so a few headings
  are tried until the cursor is on the drawing.

.EXAMPLE
  $env:CLAUDE_CODE_SESSION_ID='<lease>'; pwsh -File Drip/tests/game-spray-scrub.ps1 -Slot mptest
#>
param([string]$Slot = 'mptest')

$ErrorActionPreference = 'Stop'
$s1 = Join-Path (Resolve-Path "$PSScriptRoot\..\..\Workspace").Path 'tools\bridge\s1.py'

function Run($command, $until) {
    $args = @('--slot', $Slot, 'run', $command, '--max-wait', '8000')
    if ($until) { $args += @('--until', $until) }
    python $s1 @args 2>&1 | Out-String
}

python $s1 --slot $Slot tp 192 1.8 -20.7 --yaw 0 | Out-Null
$made = Run 'dripspray'
if ($made -notmatch 'centre ([\d.-]+) ([\d.-]+) ([\d.-]+) forward ([\d.-]+) ([\d.-]+) ([\d.-]+)') { Write-Host "FAIL setup - no game spray created: $made"; exit 1 }
$c = $Matches[1..6] | ForEach-Object { [double]::Parse($_, [Globalization.CultureInfo]::InvariantCulture) }
Run 'dripgive sponge' | Out-Null
$before = (Run 'dripspray state') -match 'game pixels (\d+)' | ForEach-Object { [int]$Matches[1] }
$yaw = [Math]::Atan2(-$c[3], -$c[5]) * 180 / [Math]::PI
$x = $c[0] + $c[3] * 1.5; $z = $c[2] + $c[5] * 1.5
$scrubbed = $false
foreach ($turn in 0, -6, -12, -18, 6) {
    python $s1 --slot $Slot tp $x ($c[1] - 1.5) $z --yaw ($yaw + $turn) | Out-Null
    Start-Sleep -Seconds 2
    $out = Run 'dripspray wipe' 'Scrubbed off a game spray'
    if ($out -match 'Scrubbed off a game spray') { $scrubbed = $true; break }
}
$after = (Run 'dripspray state') -match 'game pixels (-?\d+)' | ForEach-Object { [int]$Matches[1] }

if ($before -gt 0 -and $scrubbed -and $after -eq 0) { Write-Host "PASS sponge cleans a game spray - pixels $before -> $after" }
else { Write-Host "FAIL sponge cleans a game spray - pixels $before -> $after, scrubbed log line: $scrubbed"; exit 1 }
