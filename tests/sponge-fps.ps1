<#
.SYNOPSIS
  Frame rate while the sponge scrubs Drip graffiti, against the same scene with the sponge held idle.

.DESCRIPTION
  Needs a running Debug build in a slot with a loaded save (session.ps1 -Build <Drip worktree>).
  Stands at the barn wall, runs `dripbench idle` and `dripbench wipe`, and prints PASS or FAIL per check.

.EXAMPLE
  $env:CLAUDE_CODE_SESSION_ID='<lease>'; pwsh -File Drip/tests/sponge-fps.ps1 -Slot mptest
#>
param(
    [string]$Slot = 'mptest',
    [int]$Seconds = 8,
    # Strokes of graffiti stacked on the same spot before sponging.
    [int]$Layers = 1,
    # The wipe run keeps at least this share of the idle frame rate, and adds at most this many ms per frame.
    [double]$MinShare = .75,
    [double]$MaxAddedMs = 6
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..\..\Workspace").Path
$s1 = Join-Path $root 'tools\bridge\s1.py'
$failed = 0

function Check($name, $ok, $detail) {
    if ($ok) { Write-Host "PASS $name - $detail" } else { Write-Host "FAIL $name - $detail"; $script:failed++ }
}

function Bench($mode) {
    $out = python $s1 --slot $Slot run "dripbench $mode $Seconds $Layers" --until '\[Bench\] done' --max-wait (($Seconds + 15) * 1000) 2>&1 | Out-String
    Write-Host $out
    if ($out -notmatch "\[Bench\] $mode frames=(\d+) avg=([\d.]+)ms \(([\d.]+) fps\) p95=([\d.]+)ms max=([\d.]+)ms") {
        throw "No bench result for $mode"
    }
    [pscustomobject]@{
        Frames = [int]$Matches[1]; AvgMs = [double]$Matches[2]; Fps = [double]$Matches[3]
        P95 = [double]$Matches[4]; Max = [double]$Matches[5]; Undo = ($out -match '\[Bench\] PASS undo/redo')
    }
}

python $s1 --slot $Slot tp 192 1.8 -20.7 --yaw 0 | Out-Null
Start-Sleep -Seconds 3

$idle = Bench 'idle'
$wipe = Bench 'wipe'

Check 'idle baseline' ($idle.Frames -gt 50) "$($idle.Fps) fps over $($idle.Frames) frames"
$added = $wipe.AvgMs - $idle.AvgMs
Check 'wipe adds little frame time' ($added -le $MaxAddedMs) ("wipe {0} fps vs idle {1} fps, +{2:F1} ms per frame (budget {3} ms)" -f $wipe.Fps, $idle.Fps, $added, $MaxAddedMs)
Check 'wipe keeps frame rate' ($wipe.Fps -ge $idle.Fps * $MinShare) "wipe $($wipe.Fps) fps vs idle $($idle.Fps) fps (needs >= $($MinShare * 100)%)"
Check 'wipe undo and redo restore the paint' $wipe.Undo 'pigment painted, wiped, undone and redone match'
Check 'wipe p95 frame time' ($wipe.P95 -le $idle.P95 + 15) "p95 $($wipe.P95) ms vs idle p95 $($idle.P95) ms (budget +15 ms)"

if ($failed -gt 0) { Write-Host "$failed check(s) failed"; exit 1 }
Write-Host 'all checks passed'
