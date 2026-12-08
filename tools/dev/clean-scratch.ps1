<#
.SYNOPSIS
  Deletes what the dev tools left in the scratch folder and nothing has touched for -Days days, and says how much
  space that freed.

.DESCRIPTION
  The scratch folder (Get-ScratchPath in LocalCheckGate.psm1: HEARTHPULSE_SCRATCH, else .hp-cache beside the main
  checkout) holds check.ps1's build output (hpa-<checkout>) and shard results (hpt-<checkout>), render.py's build
  output, data copies and base renders (hpa-*, hpd-*, hpm, hpma, hp-base-renders\), visual_check.py's renders
  (hp-visual-*) and the tests' temporary files (tmp\). Each entry at its top level is one unit, and so is each entry
  inside tmp\ and hp-base-renders\: a unit goes when its newest file is older than -Days days. Whatever was written in
  the last hour stays whatever -Days says, so a running check keeps its folders. The base checkout hpm is a git
  worktree of the repository: it is removed with `git worktree remove`, which also forgets it.

  -IncludeTemp also looks at the places these tools used before the scratch folder, in %TEMP% on the system drive:
  only folders by the names they gave them (hpa-*, hpd-*, hpt-*, hpm, hpma, hp-base-renders, hp-render-*, hp-visual-*,
  hearthpulse-tests-*), by the same age rule. The app's data folders (%APPDATA%\Hearthpulse,
  %LOCALAPPDATA%\Hearthpulse-dev, a HEARTHPULSE_DATA elsewhere) are never looked at.

.EXAMPLE
  powershell -File tools/dev/clean-scratch.ps1                       # older than 7 days
  powershell -File tools/dev/clean-scratch.ps1 -Days 2 -IncludeTemp  # also the old %TEMP% folders
  powershell -File tools/dev/clean-scratch.ps1 -WhatIf               # list and count, delete nothing
#>
[CmdletBinding()]
param(
    [ValidateRange(0, 3650)][int]$Days = 7,
    [string]$Root = '',
    [switch]$IncludeTemp,
    [switch]$WhatIf
)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'LocalCheckGate.psm1') -Force
$repo = Split-Path (Split-Path $PSScriptRoot)
if (-not $Root) { $Root = Get-ScratchPath }
$now = [DateTime]::UtcNow
$cutoff = $now.AddDays(-$Days)
$recent = $now.AddHours(-1)
if ($cutoff -gt $recent) { $cutoff = $recent }

# Folders whose entries age one by one: many runs share them.
$containers = @('tmp', 'hp-base-renders')
$legacyNames = @('hpa-*', 'hpd-*', 'hpt-*', 'hpm', 'hpma', 'hp-base-renders', 'hp-render-*', 'hp-visual-*', 'hearthpulse-tests-*')

# Size and newest write time of a file or a folder tree, without following junctions or symbolic links.
function Measure-Entry([IO.FileSystemInfo]$Item) {
    $bytes = [long]0; $newest = $Item.LastWriteTimeUtc
    if ($Item -is [IO.DirectoryInfo] -and -not ($Item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        $pending = [Collections.Generic.Stack[IO.DirectoryInfo]]::new(); $pending.Push($Item)
        while ($pending.Count) {
            $folder = $pending.Pop()
            try { $children = $folder.EnumerateFileSystemInfos() } catch { continue }
            foreach ($child in $children) {
                if ($child.LastWriteTimeUtc -gt $newest) { $newest = $child.LastWriteTimeUtc }
                if ($child -is [IO.DirectoryInfo]) {
                    if (-not ($child.Attributes -band [IO.FileAttributes]::ReparsePoint)) { $pending.Push($child) }
                } else { $bytes += $child.Length }
            }
        }
    } elseif ($Item -is [IO.FileInfo]) { $bytes = $Item.Length }
    [pscustomobject]@{ Bytes = $bytes; Newest = $newest }
}

function Get-Units([string]$Folder, [string[]]$Names) {
    if (-not [IO.Directory]::Exists($Folder)) { return }
    foreach ($item in ([IO.DirectoryInfo]::new($Folder)).EnumerateFileSystemInfos()) {
        # The old %TEMP% places: only folders by the exact names these tools gave them.
        if ($Names -and ($item -isnot [IO.DirectoryInfo] -or -not ($Names | Where-Object { $item.Name -clike $_ }))) { continue }
        if ($item -is [IO.DirectoryInfo] -and $containers -contains $item.Name) {
            foreach ($inner in $item.EnumerateFileSystemInfos()) { $inner }
        } else { $item }
    }
}

function Remove-Unit([IO.FileSystemInfo]$Item) {
    if ($Item -is [IO.DirectoryInfo] -and [IO.File]::Exists((Join-Path $Item.FullName '.git'))) {
        # A git worktree (render.py's base checkout): git forgets it and deletes its folder.
        try { & git -C $repo worktree remove --force $Item.FullName 2>&1 | Out-Null } catch { }
        if (-not [IO.Directory]::Exists($Item.FullName)) { return }
    }
    # .NET deletes a junction or symbolic link inside the tree, never what it points to.
    if ($Item -is [IO.DirectoryInfo]) { [IO.Directory]::Delete($Item.FullName, $true) } else { [IO.File]::Delete($Item.FullName) }
}

$places = @([pscustomobject]@{ Folder = $Root; Names = @() })
if ($IncludeTemp) { $places += [pscustomobject]@{ Folder = [IO.Path]::GetTempPath(); Names = $legacyNames } }

$invariant = [Globalization.CultureInfo]::InvariantCulture
$freed = [long]0; $kept = [long]0; $removed = 0; $failed = 0
foreach ($place in $places) {
    foreach ($item in @(Get-Units $place.Folder $place.Names)) {
        $measure = Measure-Entry $item
        if ($measure.Newest -gt $cutoff) { $kept += $measure.Bytes; continue }
        $size = [string]::Format($invariant, '{0,8:n1} MB', $measure.Bytes / 1MB)
        if ($WhatIf) { "would delete $size  $($item.FullName)"; $freed += $measure.Bytes; $removed++; continue }
        try {
            Remove-Unit $item
            "deleted $size  $($item.FullName)"; $freed += $measure.Bytes; $removed++
        } catch {
            "kept (in use?) $size  $($item.FullName): $($_.Exception.Message)"; $failed++; $kept += $measure.Bytes
        }
    }
}

$verb = if ($WhatIf) { 'would free' } else { 'freed' }
[string]::Format($invariant, '{0} entries, {1} {2:n2} GB; {3:n2} GB newer than {4} days kept; {5} could not be deleted. Scratch: {6}',
    $removed, $verb, ($freed / 1GB), ($kept / 1GB), $Days, $failed, $Root)
