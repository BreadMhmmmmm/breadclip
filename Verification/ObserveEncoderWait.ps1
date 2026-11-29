#requires -Version 7.2
[CmdletBinding()]
param(
    [ValidateRange(1, 16)][int]$DisplayNumber = 2,
    [switch]$EncoderProfile,
    [switch]$ProbeOnly,
    [string]$OutputDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) ('gameplay-validation\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-encoder-wait'))
)
$ErrorActionPreference = 'Stop'

function Register-EncoderProgress {
    param($State, [string]$Line)
    try {
        $entry = $Line | ConvertFrom-Json
        if ($entry.name -in 'segment_closing', 'segment_written') {
            $kind = 'segment'; $index = $entry.data.segment
            $started = $entry.name -eq 'segment_closing'
        }
        elseif ($entry.name -in 'encoder_trial_started', 'encoder_trial_completed') {
            $kind = 'trial'; $index = $entry.data.trial
            $started = $entry.name -eq 'encoder_trial_started'
        }
        else { return }
        if ($null -eq $index -or [string]$index -notmatch '^\d+$') { return }
        $index = [int]$index
        $key = "$kind/$index"
        $time = [DateTimeOffset]$entry.time
        if ($started) {
            # Never replace an earlier close or reopen a completed segment.
            if (-not $State.Pending.ContainsKey($key) -and -not $State.Completed.ContainsKey($key)) {
                $State.Pending[$key] = [pscustomobject]@{ Key = $key; Kind = $kind; Index = $index; StartedUtc = $time }
            }
        }
        else {
            if ($State.Completed.ContainsKey($key)) { return }
            if ($State.Pending.ContainsKey($key)) {
                $entry | Add-Member -NotePropertyName observerElapsedSeconds -NotePropertyValue `
                    ($time - $State.Pending[$key].StartedUtc).TotalSeconds -Force
            }
            $State.Pending.Remove($key)
            $State.Completed[$key] = $entry
        }
    }
    catch { } # Non-JSON console text and malformed diagnostics are not triggers.
}

function Get-OverdueEncode {
    param($State, [DateTimeOffset]$Now)
    # Frozen six-frame trials should finish well below two seconds; allow startup
    # headroom while preserving the existing one-second live-close threshold.
    return $State.Pending.Values | Where-Object {
        ($Now - $_.StartedUtc).TotalSeconds -ge $(if ($_.Kind -eq 'trial') { 2 } else { 1 })
    } | Sort-Object StartedUtc | Select-Object -First 1
}

function Get-EncoderObservation {
    param($State, $Snapshot, [bool]$ProbeOnly)
    if ($ProbeOnly) { return [pscustomobject]@{ Status = 'SnapshotPreflight'; Operation = $null } }
    if ($null -ne $Snapshot) {
        return [pscustomobject]@{ Status = 'EncoderWaitSnapshot'; Operation = $State.Completed[$Snapshot.operation] }
    }
    # A completion may arrive before the next poll. It cannot trigger a useful
    # live dump, but its measured wait must not disappear from the result.
    $slow = foreach ($entry in $State.Completed.Values) {
        $trial = $entry.name -eq 'encoder_trial_completed'
        $threshold = if ($trial) { 2 } else { 1 }
        $fields = if ($trial) { @('setupMs', 'finalizationMs', 'releaseMs') }
            else { @('encoderSetupMs', 'encoderFinalizationMs', 'encoderWriterReleaseMs') }
        $measurements = @(@{ Value = $entry.observerElapsedSeconds; Scale = 1 })
        foreach ($field in $fields) { $measurements += @{ Value = $entry.data.$field; Scale = 1000 } }
        foreach ($measurement in $measurements) {
            $duration = 0.0
            if ([double]::TryParse([string]$measurement.Value, [Globalization.NumberStyles]::Float,
                [Globalization.CultureInfo]::InvariantCulture, [ref]$duration) -and
                [double]::IsFinite($duration) -and $duration / $measurement.Scale -ge $threshold) {
                $entry
                break
            }
        }
    }
    $slow = $slow | Sort-Object { [DateTimeOffset]$_.time } | Select-Object -First 1
    return [pscustomobject]@{
        Status = if ($null -ne $slow) { 'SlowEncodeCompletedWithoutSnapshot' } else { 'NoSnapshotTriggered' }
        Operation = $slow
    }
}

if ($MyInvocation.InvocationName -eq '.') { return }
$project = Split-Path $PSScriptRoot -Parent
$dotnet = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
$recorderDll = if ($EncoderProfile) {
    Join-Path $project 'Verification\bin\Release\net8.0-windows10.0.22621.0\win-x64\BufferChecks.dll'
} else { Join-Path $project 'bin\Release\net8.0-windows10.0.22621.0\win-x64\InstantReplay.Poc.dll' }
$timeoutSeconds = if ($EncoderProfile) { 180 } else { 360 }
foreach ($path in @($dotnet, $recorderDll)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Required file missing: $path" }
}
$other = @(Get-CimInstance Win32_Process | Where-Object {
    $_.Name -in 'InstantReplay.Poc.exe', 'InstantReplay.Tray.exe', 'BufferChecks.exe' -or
    ($_.Name -eq 'dotnet.exe' -and $_.CommandLine -match 'InstantReplay\.(Poc|Tray)\.dll|BufferChecks\.dll')
})
if ($other.Count) { throw 'Exit the existing recorder or verification workload before starting this diagnostic.' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$root = [IO.Path]::GetFullPath((Join-Path $project 'gameplay-validation'))
if (-not $OutputDirectory.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $OutputDirectory)) { throw 'Use a new directory inside this project''s gameplay-validation folder.' }
for ($ancestor = [IO.DirectoryInfo]::new($OutputDirectory).Parent; $ancestor; $ancestor = $ancestor.Parent) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Evidence directory ancestors must not be junctions or symbolic links.'
    }
}
if ([IO.DriveInfo]::new([IO.Path]::GetPathRoot($OutputDirectory)).AvailableFreeSpace -lt 1GB) {
    throw 'At least 1 GiB free disk space is required.'
}
[void][IO.Directory]::CreateDirectory($OutputDirectory)
Add-Type @'
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
public static class ReplayOwnedProcessDump {
    [DllImport("dbghelp.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MiniDumpWriteDump(IntPtr process, uint processId, IntPtr file,
        uint type, IntPtr exception, IntPtr streams, IntPtr callback);
    public static void Write(Process child, string path) {
        if (child.HasExited) throw new InvalidOperationException("The owned process has exited.");
        using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) {
            // Normal stacks/modules plus unloaded-module, memory-region, and thread metadata.
            // No full-memory or GPU-surface dump; one snapshot of the created child only.
            if (!MiniDumpWriteDump(child.Handle, (uint)child.Id, file.SafeFileHandle.DangerousGetHandle(),
                0x1820, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }
}
'@
$start = [Diagnostics.ProcessStartInfo]::new($dotnet)
$start.WorkingDirectory = $project
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.RedirectStandardInput = $true
$start.RedirectStandardOutput = $true
$start.RedirectStandardError = $true
$arguments = if ($EncoderProfile) {
    @($recorderDll, 'encoder-setup-profile', (Join-Path $OutputDirectory 'profile'))
} else { @($recorderDll, 'rolling', "$DisplayNumber", $OutputDirectory, '--fps', '144') }
foreach ($argument in $arguments) { $start.ArgumentList.Add($argument) }
$bufferRoot = Join-Path ([IO.Path]::GetTempPath()) 'InstantReplay.Poc'
$before = @(Get-ChildItem -LiteralPath $bufferRoot -Directory -ErrorAction SilentlyContinue | ForEach-Object FullName)
$stdout = $null
$lineTask = $null
$log = $null
$failure = $null
$state = @{ Pending = @{}; Completed = @{} }
$clock = [Diagnostics.Stopwatch]::StartNew()
$snapshot = $null
$stopAt = $null
$buffer = $null
$killed = $false
$nextProgress = 30
$child = [Diagnostics.Process]::Start($start)
try {
    $stdout = $child.StandardOutput.ReadToEndAsync()
    $lineTask = $child.StandardError.ReadLineAsync()
    $log = [IO.StreamWriter]::new((Join-Path $OutputDirectory 'recorder.jsonl'))
    $log.AutoFlush = $true
    @{ startedUtc = [DateTimeOffset]::UtcNow; childId = $child.Id;
        workload = if ($EncoderProfile) { 'IsolatedEncoderProfile' } else { 'RollingCapture' };
        displayNumber = if ($EncoderProfile) { $null } else { $DisplayNumber };
        frameRate = 144; timeoutSeconds = $timeoutSeconds; probeOnly = [bool]$ProbeOnly;
        snapshotThresholdSeconds = if ($EncoderProfile) { 2 } else { 1 };
        administratorToken = ([Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator);
        workloadSha256 = (Get-FileHash $recorderDll).Hash;
        coreSha256 = (Get-FileHash (Join-Path (Split-Path $recorderDll) 'InstantReplay.Core.dll')).Hash } |
        ConvertTo-Json | Set-Content (Join-Path $OutputDirectory 'run.json')
    Write-Host "Observing owned process PID $($child.Id). Evidence: $OutputDirectory"
    while (-not $child.WaitForExit(100)) {
        while ($null -ne $lineTask -and $lineTask.IsCompleted) {
            $line = $lineTask.GetAwaiter().GetResult()
            if ($null -eq $line) { $lineTask = $null; break }
            if ($null -ne $log) { $log.WriteLine($line) }
            Register-EncoderProgress $state $line
            $lineTask = $child.StandardError.ReadLineAsync()
        }
        if (-not $EncoderProfile -and $null -eq $buffer) {
            $new = @(Get-ChildItem -LiteralPath $bufferRoot -Directory -ErrorAction SilentlyContinue |
                Where-Object { $_.FullName -notin $before })
            if ($new.Count -gt 1) { throw 'Cannot attribute newly created buffers to the owned recorder.' }
            if ($new.Count -eq 1) { $buffer = $new[0].FullName }
        }
        $overdue = Get-OverdueEncode $state ([DateTimeOffset]::UtcNow)
        if ($null -eq $snapshot -and ($null -ne $overdue -or ($ProbeOnly -and $state.Completed.Count -gt 0))) {
            $snapshot = [ordered]@{ operation = if ($ProbeOnly) { $null } else { $overdue.Key };
                segment = if (-not $ProbeOnly -and $overdue.Kind -eq 'segment') { $overdue.Index } else { $null };
                trial = if (-not $ProbeOnly -and $overdue.Kind -eq 'trial') { $overdue.Index } else { $null };
                probeOnly = [bool]$ProbeOnly; startedUtc = [DateTimeOffset]::UtcNow; completedUtc = $null }
            $snapshot | ConvertTo-Json | Set-Content (Join-Path $OutputDirectory 'snapshot.json')
            [ReplayOwnedProcessDump]::Write($child, (Join-Path $OutputDirectory 'wait.dmp'))
            $snapshot.completedUtc = [DateTimeOffset]::UtcNow
            $snapshot | ConvertTo-Json | Set-Content (Join-Path $OutputDirectory 'snapshot.json')
            Write-Host 'Saved one local native snapshot. Snapshot overhead can affect the observed timing.'
        }
        $recovered = $null -ne $snapshot -and ($ProbeOnly -or $state.Completed.ContainsKey($snapshot.operation))
        if ($EncoderProfile -and $clock.Elapsed.TotalSeconds -ge $timeoutSeconds) { throw 'Owned encoder profile exceeded its deadline.' }
        if (-not $EncoderProfile -and $null -eq $stopAt -and ($recovered -or $clock.Elapsed.TotalSeconds -ge $timeoutSeconds)) {
            if ($recovered) { $child.StandardInput.WriteLine('save 30') }
            $child.StandardInput.WriteLine('quit')
            $child.StandardInput.Flush()
            $stopAt = $clock.Elapsed.TotalSeconds
        }
        if ($null -ne $stopAt -and $clock.Elapsed.TotalSeconds - $stopAt -gt 30) { throw 'Owned recorder exceeded its shutdown deadline.' }
        if ([IO.DriveInfo]::new([IO.Path]::GetPathRoot($OutputDirectory)).AvailableFreeSpace -lt 512MB) { throw 'Low disk space; stopping diagnostic.' }
        if ($clock.Elapsed.TotalSeconds -ge $nextProgress) {
            Write-Host ("{0:F0}/{1}s: {2} completed operations, {3} pending." -f $clock.Elapsed.TotalSeconds, $timeoutSeconds, $state.Completed.Count, $state.Pending.Count)
            $nextProgress += 30
        }
    }
}
catch { $failure = $_ }
finally {
    try {
        if (-not $child.HasExited) {
            try { $child.StandardInput.WriteLine('quit'); $child.StandardInput.Flush() } catch { }
            if (-not $child.WaitForExit(30000)) { $child.Kill(); $child.WaitForExit(); $killed = $true }
        }
        while ($null -ne $lineTask) {
            $line = $lineTask.GetAwaiter().GetResult()
            if ($null -eq $line) { break }
            if ($null -ne $log) { $log.WriteLine($line) }
            Register-EncoderProgress $state $line
            $lineTask = $child.StandardError.ReadLineAsync()
        }
        if ($null -ne $stdout) { $stdout.GetAwaiter().GetResult() | Set-Content (Join-Path $OutputDirectory 'console.txt') }
        $exitCode = $child.ExitCode
    }
    finally { try { if ($null -ne $log) { $log.Dispose() } } finally { $child.Dispose() } }
}
if ($failure) { $failure | Out-String | Set-Content (Join-Path $OutputDirectory 'failure.txt'); throw $failure }
try {
    if ($killed -or $exitCode -ne 0) { throw "Owned process exited unsuccessfully: $exitCode (killed=$killed)." }
    if ($ProbeOnly -and ($null -eq $snapshot -or $null -eq $snapshot.completedUtc -or
        -not (Test-Path -LiteralPath (Join-Path $OutputDirectory 'wait.dmp') -PathType Leaf))) {
        throw 'Snapshot preflight ended without a completed native snapshot.'
    }
    if (-not $EncoderProfile -and ($null -eq $buffer -or (Test-Path -LiteralPath $buffer))) { throw 'Owned rolling buffer cleanup was not confirmed.' }
    if ($EncoderProfile -and ($state.Completed.Count -ne 80 -or $state.Pending.Count -ne 0 -or
        -not (Test-Path -LiteralPath (Join-Path $OutputDirectory 'profile\summary.json')))) {
        throw 'The encoder profile did not complete all eighty trials.'
    }
    $events = @(Get-Content (Join-Path $OutputDirectory 'recorder.jsonl') | Where-Object { $_.StartsWith('{') } | ForEach-Object { $_ | ConvertFrom-Json })
    if (@($events | Where-Object level -eq 'error').Count) { throw 'Recorder logged an error; see recorder.jsonl.' }
    $observation = Get-EncoderObservation $state $snapshot ([bool]$ProbeOnly)
    @{ status = $observation.Status;
        bufferRemoved = if ($EncoderProfile) { $null } else { $true }; childExited = $true;
        completedOperations = $state.Completed.Count; observedOperation = $observation.Operation;
        limits = 'One owned-child snapshot; no ETW, reset, or benchmark. A live close or frozen-frame trial can include setup, queued frames, finalization, release, or publication. Inspect native stacks and timings before classifying.' } |
        ConvertTo-Json -Depth 6 | Set-Content (Join-Path $OutputDirectory 'result.json')
    Write-Host 'COMPLETE owned process cleanup. Review result.json and any snapshot; no fix is established by collection.'
}
catch { $_ | Out-String | Set-Content (Join-Path $OutputDirectory 'failure.txt'); throw }
