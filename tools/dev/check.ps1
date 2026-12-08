<#
.SYNOPSIS
  Quick local check before a commit: builds only the projects the change touches, runs the tests of the touched areas,
  the pool API and the skill scripts - on every logical core while Hearthstone is closed (two while it runs), at Idle
  priority, so the game and the desktop still come first.

.DESCRIPTION
  The change is everything that differs from the merge base with main (commits, staged and unstaged edits, new files).
  Builds are strict like CI (HEARTHPULSE_STRICT: any warning fails) unless -Fast. Tests: a changed test file runs its
  class; a changed source file runs the classes whose name contains the file's name (ProfileUpload.cs ->
  *ProfileUpload*); shared build settings (Directory.Build.*, .editorconfig, the solution) build and test everything.
  Timing tests are left out (they measure wall-clock time, which a busy PC skews); CI runs them. CI stays the full
  check: coverage, the ratchet, Linux and macOS.

  Tests run through tools/dev/test_shards.py: both suites at once, each split by class over several processes, so the
  serialized parts (Avalonia Headless, the nonparallel collections, the whole Windows suite) run side by side.
  Measured on the 16-core PC (2026-12-08): -All -Configuration Release in a fresh worktree 3 min 41 s (13 min 22 s
  before), again with nothing changed 2 min 40 s.

  What the check writes goes to the scratch folder (Get-ScratchPath: HEARTHPULSE_SCRATCH, else .hp-cache beside the
  main checkout, on the repository's drive): the build output to hpa-<checkout> (--artifacts-path; the checkout's bin\
  and obj\ stay untouched, so the main checkout's bin\Release, where the owner's app runs from, too), shard logs and
  .trx files to hpt-<checkout>, the tests' temporary files to tmp\. -InPlace builds into bin\ and obj\ instead.
  tools/dev/clean-scratch.ps1 removes what has not been touched for days.

  Each check takes one of the slots Hearthpulse.LocalCheck.<i> (tools/dev/LocalCheckGate.psm1): several worktrees check
  at once (three), each on every core; while Hearthstone runs, one check at a time on two. A waiter prints who
  holds the slots. Every step has a time limit (build 20 min, tests 30, scripts 10): past it the step's process tree is
  killed and the step fails, and a waiter runs beside a holder that is past its deadline.

.EXAMPLE
  powershell -File tools/dev/check.ps1              # the change against main
  powershell -File tools/dev/check.ps1 -All         # whole solution, every suite
  powershell -File tools/dev/check.ps1 -Full        # alias for -All
  powershell -File tools/dev/check.ps1 -Fast        # no analyzers, warnings stay warnings: an edit-compile loop, not a final check
  powershell -File tools/dev/check.ps1 -Base HEAD~1 # only the last commit
  powershell -File tools/dev/check.ps1 -Jobs 4      # a quieter run: 4 cores whatever the game does
  powershell -File tools/dev/check.ps1 -All -Configuration Release  # everything, as CI (a CI failure, a release)
  powershell -File tools/dev/check.ps1 -InPlace     # build into the checkout's bin\ and obj\
#>
[CmdletBinding()]
param(
    [string]$Base = '',
    [Alias('Full')][switch]$All,
    [switch]$Fast,
    [switch]$NoTests,
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
    [ValidateRange(1, 1024)][int]$Jobs = 0,
    [string]$Artifacts = '',
    [switch]$InPlace
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
Set-Location $root
Import-Module (Join-Path $PSScriptRoot 'LocalCheckGate.psm1') -Force

# Child processes inherit the Idle class (Windows passes Idle and BelowNormal on to the processes a process starts).
(Get-Process -Id $PID).PriorityClass = 'Idle'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = 'true'
$env:DOTNET_NOLOGO = 'true'
$env:DOTNET_CLI_UI_LANGUAGE = 'en'
# No reused MSBuild nodes: they would outlive the check at their own priority.
$env:MSBUILDDISABLENODEREUSE = '1'
if ($Fast) { $env:HEARTHPULSE_FAST = 'true'; $env:HEARTHPULSE_STRICT = '' } else { $env:HEARTHPULSE_STRICT = 'true' }

# The build output outside the checkout, at a short path (under a long one e_sqlite3.dll fails to load).
$checkout = Split-Path $root -Leaf
if (-not $Artifacts -and -not $InPlace) { $Artifacts = Get-ScratchPath "hpa-$checkout" }
$artifactsArguments = [string[]]@(); $testArtifacts = [string[]]@()
if ($Artifacts) {
    $Artifacts = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Artifacts)
    $artifactsArguments = [string[]]@('--artifacts-path', $Artifacts); $testArtifacts = [string[]]@('--artifacts', $Artifacts)
}
$coreTests = 'tests/Hearthpulse.Tests/Hearthpulse.Tests.csproj'
$presentationTests = 'tests/Hearthpulse.Presentation.Tests/Hearthpulse.Presentation.Tests.csproj'

if (-not $Base) { $Base = (git merge-base HEAD main).Trim() }
$files = @(git diff --name-only $Base) + @(git ls-files --others --exclude-standard) |
    Where-Object { $_ } | ForEach-Object { $_ -replace '\\', '/' } | Sort-Object -Unique
if (-not $All -and -not $files) { 'Nothing changed against ' + $Base + '.'; exit 0 }

$build = [System.Collections.Generic.List[string]]::new()  # projects (or the solution) to build
$suites = @{}                                              # test project -> class-name fragments; '*' = all
$scripts = $false; $pool = $false
function Add-Suite([string]$project, [string]$fragment) {
    if (-not $suites.ContainsKey($project)) { $suites[$project] = [System.Collections.Generic.HashSet[string]]::new() }
    [void]$suites[$project].Add($fragment)
}
# 'LocBindingTests.Meta.cs' -> 'LocBindingTests'; 'MainViewModel.Feature.cs' -> 'MainViewModel'.
function Get-Stem([string]$path) { ([IO.Path]::GetFileName($path) -split '\.')[0] }

foreach ($f in $files) {
    $cs = $f -match '\.(cs|xaml|axaml)$'
    switch -Regex ($f) {
        '^(Directory\.Build\.(props|targets)|\.editorconfig|Hearthpulse\.slnx|global\.json|NuGet\.config)$' { $All = $true }
        '^src/Hearthpulse\.(Core|UI)/' { $build.Add($coreTests); if ($cs) { Add-Suite $coreTests (Get-Stem $f) } }
        '^src/Hearthpulse\.(Presentation|App)/' {
            $build.Add($presentationTests); $build.Add($coreTests)
            if ($cs) { Add-Suite $presentationTests (Get-Stem $f); Add-Suite $coreTests (Get-Stem $f) }
        }
        '^src/Hearthpulse\.Desktop/' { $build.Add('src/Hearthpulse.Desktop/Hearthpulse.Desktop.csproj') }
        '^tests/Hearthpulse\.Tests/' {
            $build.Add($coreTests)
            Add-Suite $coreTests $(if ($f -match '\.cs$') { Get-Stem $f } else { '*' })
        }
        '^tests/Hearthpulse\.Presentation\.Tests/' {
            $build.Add($presentationTests)
            Add-Suite $presentationTests $(if ($f -match '\.cs$') { Get-Stem $f } else { '*' })
        }
        '^tools/(Hearthpulse\.\w+)/' { $build.Add("tools/$($Matches[1])/$($Matches[1]).csproj") }
        '^server/pool/' { $pool = $true }
        '^(tools/|\.claude/|docs/)|\.(py|md)$' { $scripts = $true }
    }
}
if ($All) {
    $build = @('Hearthpulse.slnx'); $suites = @{ $coreTests = @('*'); $presentationTests = @('*') }
    $scripts = $true; $pool = $true
}

$failed = [System.Collections.Generic.List[string]]::new()
function Invoke-Step([string]$title, [string]$program, [string[]]$arguments, [int]$minutes) {
    Write-Host "== $title" -ForegroundColor Cyan
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $code = Invoke-Bounded $program $arguments ($minutes * 60) $gate
    Write-Host ("   {0:n0} s" -f $watch.Elapsed.TotalSeconds)
    if ($code) { $failed.Add($title) }
    return -not $code
}

$gate = Enter-LocalCheckGate "check.ps1 $(if ($All) { '-All ' })-Configuration $Configuration" 1800 $Jobs
try {
    $Jobs = $gate.Workers
    Write-Host "slot $(if ($null -ne $gate.Slot) { $gate.Slot } else { '-' }), $Jobs worker(s)"
    $env:DOTNET_PROCESSOR_COUNT = [string]$Jobs
    # The compiler server (VBCSCompiler) runs at normal priority whoever starts it, so beside the game every compiler
    # is a process of this check, at Idle. With the game closed the warm server compiles the solution in 29 s instead
    # of 71 (16 cores, 2026-12-08).
    $servers = if ($gate.Game) { [string[]]@('--disable-build-servers', '-p:UseSharedCompilation=false') } else { [string[]]@() }

    $built = @{}
    foreach ($project in ($build | Sort-Object -Unique)) {
        $built[$project] = Invoke-Step "build $project" 'dotnet' (@('build', $project, '-c', $Configuration, "-m:$Jobs",
            '--source', 'https://api.nuget.org/v3/index.json', '-p:RestoreDisableParallel=true', '-nodeReuse:false',
            '-nologo', '-v:q', '-clp:NoSummary') + $servers + $artifactsArguments) 20
    }

    if (-not $NoTests) {
        $arguments = [System.Collections.Generic.List[string]]::new()
        foreach ($project in $suites.Keys) {
            if ($built.ContainsKey('Hearthpulse.slnx')) { $ok = $built['Hearthpulse.slnx'] } else { $ok = $built[$project] }
            if (-not $ok) { continue }
            if ($project -eq $presentationTests -and $IsWindows -eq $false) { continue }  # net10.0-windows
            $fragments = @($suites[$project])
            $filter = if ($fragments -contains '*') { 'Category!=Timing' }
                else { '(' + (($fragments | ForEach-Object { "FullyQualifiedName~$_" }) -join '|') + ')&Category!=Timing' }
            $arguments.AddRange([string[]]@('--suite', $project, $filter))
        }
        if ($arguments.Count) {
            $results = Get-ScratchPath "hpt-$checkout"
            Remove-Item -LiteralPath $results -Recurse -Force -ErrorAction SilentlyContinue
            [void](Invoke-Step 'tests' 'python' (@('-B', '-I', 'tools/dev/test_shards.py', 'run', '--configuration', $Configuration,
                '--jobs', $Jobs, '--results', $results, '--timeout', '1680') + $testArtifacts + $arguments) 30)
        }
    }

    if ($pool) { [void](Invoke-Step 'pool API' 'node' @('--test', 'server/pool/test/validation.test.mjs') 10) }
    if ($scripts) { [void](Invoke-Step 'skill scripts' 'python' @('-B', '-I', '-m', 'unittest', 'discover', '-s', 'tools/skill_checks', '-q') 10) }
} finally {
    Exit-LocalCheckGate $gate
}

if ($failed.Count) { Write-Host "FAILED: $($failed -join ', ')" -ForegroundColor Red; exit 1 }
Write-Host 'OK' -ForegroundColor Green
