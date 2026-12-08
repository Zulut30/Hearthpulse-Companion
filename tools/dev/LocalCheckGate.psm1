# The local check slots for PowerShell (tools/dev/check.ps1, tools/bgsim/sync.ps1): the same named mutexes, holder
# records, worker shares and limits as tools/dev/local_check_gate.py, whose docstring explains them. Keep the two in step.

$script:Name = if ($env:HEARTHPULSE_GATE) { $env:HEARTHPULSE_GATE } else { 'Hearthpulse.LocalCheck' }
$script:Slots = 3
$script:GameWorkers = 2
$script:SliceMs = 15000
$script:Grace = 120
$script:UnrecordedLimit = 3600
$TimedOut = 124

function Get-Epoch { [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() / 1000.0 }

# The dev tools' scratch folder, as local_check_gate.scratch(): HEARTHPULSE_SCRATCH, else .hp-cache beside the main
# checkout (the parent of the shared .git), so every worktree shares it, on the repository's drive.
function Get-ScratchPath([string]$Child = '') {
    if ($env:HEARTHPULSE_SCRATCH) { $root = [IO.Path]::GetFullPath($env:HEARTHPULSE_SCRATCH) }
    else {
        $repo = Split-Path (Split-Path $PSScriptRoot)
        $main = $repo
        try { $common = git -C $repo rev-parse --path-format=absolute --git-common-dir 2>$null } catch { $common = $null }
        if ($LASTEXITCODE -eq 0 -and $common) { $main = Split-Path ([IO.Path]::GetFullPath($common)) }
        $root = [IO.Path]::Combine((Split-Path $main), '.hp-cache')
    }
    if ($Child) { [IO.Path]::Combine($root, $Child) } else { $root }
}

function Get-HolderPath([int]$Slot) { Join-Path ([IO.Path]::GetTempPath()) "$script:Name.$Slot.json" }

function Read-HolderRecord([int]$Slot) {
    try { $record = Get-Content -Raw -LiteralPath (Get-HolderPath $Slot) -ErrorAction Stop | ConvertFrom-Json } catch { return $null }
    if ($record.pid -is [int] -or $record.pid -is [long]) { $record } else { $null }
}

function Get-LiveRecords([int]$Count) {
    # A record whose process has ended is no holder. The comma keeps an array of one element (or of $null) an array.
    , @(0..($Count - 1) | ForEach-Object {
        $record = Read-HolderRecord $_
        if ($record -and (Get-Process -Id $record.pid -ErrorAction SilentlyContinue)) { $record } else { $null }
    })
}

function Get-WorkerShare([bool]$Game, [int]$Cores) {
    if ($Game) { [Math]::Min($script:GameWorkers, $Cores) } else { $Cores }
}

function Format-Holder($record) {
    if (-not $record) { return 'a holder that left no record (an old script or a manual wrapper)' }
    $now = Get-Epoch
    $started = [DateTimeOffset]::FromUnixTimeMilliseconds([long]($record.started * 1000)).LocalDateTime
    $deadline = [DateTimeOffset]::FromUnixTimeMilliseconds([long]($record.deadline * 1000)).LocalDateTime
    'pid {0} in {1}, {2}; since {3:HH:mm:ss} ({4:n0} min), its current step ends by {5:HH:mm:ss}' -f `
        $record.pid, $record.worktree, $record.command, $started, (($now - $record.started) / 60), $deadline
}

function Get-StaleReason($records, [double]$waited) {
    $now = Get-Epoch
    foreach ($record in $records) {
        if ($record -and ($now - $record.deadline) -gt $script:Grace) {
            return "pid $($record.pid) is $([int](($now - $record.deadline) / 60)) min past its deadline"
        }
    }
    if (@($records | Where-Object { -not $_ }).Count -and $waited -ge $script:UnrecordedLimit) {
        return "a holder left no record and $([int]($waited / 60)) min have passed"
    }
    $null
}

function Enter-LocalCheckGate([string]$Command, [int]$TimeoutSeconds = 3600, [int]$Workers = 0) {
    <# Takes a check slot (waiting, with the holders printed once, while all are held) and records this process as its
       holder. Returns the gate: Slot ($null when running beside stale holders), Workers (cores to use), Game. #>
    $game = [bool](Get-Process -Name Hearthstone -ErrorAction SilentlyContinue)
    $count = if ($game) { 1 } else { $script:Slots }
    $mutexes = @(0..($count - 1) | ForEach-Object { [Threading.Mutex]::new($false, "$script:Name.$_") })
    $slot = $null
    for ($i = 0; $i -lt $count -and $null -eq $slot; $i++) {
        try { if ($mutexes[$i].WaitOne(0)) { $slot = $i } } catch [Threading.AbandonedMutexException] { $slot = $i }
    }
    if ($null -eq $slot) {
        Write-Host "Waiting for a free check slot ($count in use):"
        foreach ($record in (Get-LiveRecords $count)) { Write-Host "  $(Format-Holder $record)" }
        $watch = [Diagnostics.Stopwatch]::StartNew()
        while ($null -eq $slot) {
            try {
                $index = [Threading.WaitHandle]::WaitAny([Threading.WaitHandle[]]$mutexes, $script:SliceMs)
                if ($index -ne [Threading.WaitHandle]::WaitTimeout) { $slot = $index; break }
            } catch [Threading.AbandonedMutexException] {
                $slot = $_.Exception.MutexIndex; break
            }
            $reason = Get-StaleReason (Get-LiveRecords $count) $watch.Elapsed.TotalSeconds
            if ($reason) { Write-Host "Not waiting any longer ($reason); running beside it."; break }
        }
    }
    if (-not $Workers) { $Workers = Get-WorkerShare $game ([Environment]::ProcessorCount) }
    $root = (git rev-parse --show-toplevel 2>$null)
    $gate = [pscustomobject]@{ Mutexes = $mutexes; Slot = $slot; Workers = $Workers; Game = $game
        Record = [ordered]@{ pid = $PID; worktree = $(if ($root) { $root } else { (Get-Location).Path }); command = $Command
            started = (Get-Epoch); deadline = (Get-Epoch); workers = $Workers } }
    Set-LocalCheckDeadline $gate $TimeoutSeconds
    $gate
}

function Set-LocalCheckDeadline($Gate, [int]$Seconds) {
    if ($null -eq $Gate.Slot) { return }
    $Gate.Record.deadline = (Get-Epoch) + $Seconds
    $path = Get-HolderPath $Gate.Slot
    $temporary = "$path.$PID.tmp"
    try {
        [IO.File]::WriteAllText($temporary, ($Gate.Record | ConvertTo-Json -Compress), [Text.UTF8Encoding]::new($false))
        Move-Item -LiteralPath $temporary -Destination $path -Force
    } catch { }
}

function Exit-LocalCheckGate($Gate) {
    if ($null -ne $Gate.Slot) {
        $record = Read-HolderRecord $Gate.Slot
        if ($record -and $record.pid -eq $PID) { Remove-Item -LiteralPath (Get-HolderPath $Gate.Slot) -ErrorAction SilentlyContinue }
        $Gate.Mutexes[$Gate.Slot].ReleaseMutex()
    }
    foreach ($mutex in $Gate.Mutexes) { $mutex.Dispose() }
}

function Invoke-Bounded([string]$FilePath, [string[]]$Arguments, [int]$TimeoutSeconds, $Gate) {
    <# Runs a program with the console's output; past the limit kills its process tree and returns $TimedOut. #>
    if ($Gate) { Set-LocalCheckDeadline $Gate ($TimeoutSeconds + 60) }
    $info = [Diagnostics.ProcessStartInfo]::new($FilePath)
    $info.UseShellExecute = $false
    $info.WorkingDirectory = (Get-Location).ProviderPath  # Set-Location does not move the process's own folder
    $info.Arguments = ($Arguments | ForEach-Object {
        if ($_ -match '[\s"]' -or $_ -eq '') { '"' + ($_ -replace '(\\*)"', '$1$1\"' -replace '(\\+)$', '$1$1') + '"' } else { $_ }
    }) -join ' '
    $process = [Diagnostics.Process]::Start($info)
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        & taskkill.exe /T /F /PID $process.Id | Out-Null
        $process.WaitForExit()
        Write-Host ("{0} {1}: no exit after {2:n0} min, process tree killed" -f $FilePath, ($Arguments | Select-Object -First 2), ($TimeoutSeconds / 60)) -ForegroundColor Red
        return $TimedOut
    }
    $process.ExitCode
}

Export-ModuleMember -Function Enter-LocalCheckGate, Set-LocalCheckDeadline, Exit-LocalCheckGate, Invoke-Bounded, Get-WorkerShare, Get-StaleReason, Get-ScratchPath -Variable TimedOut
