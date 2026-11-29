#requires -Version 7.2
[CmdletBinding()]
param(
    [ValidateRange(1, 16)][int]$DisplayNumber = 2,
    [ValidateRange(10, 7200)][int]$DurationSeconds = 600,
    [ValidateRange(1, 144)][int]$FrameRate = 30,
    [string]$DotnetPath = (Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'),
    [string]$OutputDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) ('gameplay-validation\' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-buffer-memory'))
)

$ErrorActionPreference = 'Stop'
$projectDirectory = Split-Path $PSScriptRoot -Parent
$recorderDll = Join-Path $projectDirectory 'bin\Release\net8.0-windows10.0.22621.0\win-x64\InstantReplay.Poc.dll'
$checkDll = Join-Path $PSScriptRoot 'bin\Release\net8.0-windows10.0.22621.0\win-x64\BufferChecks.dll'
foreach ($path in @($DotnetPath, $recorderDll, $checkDll)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Required file missing: $path" }
}
$otherRecorders = @(Get-CimInstance Win32_Process | Where-Object {
    $_.Name -in @('InstantReplay.Poc.exe', 'InstantReplay.Tray.exe') -or
    ($_.Name -eq 'dotnet.exe' -and $_.CommandLine -match 'InstantReplay\.(Poc|Tray)\.dll')
})
if ($otherRecorders.Count) { throw 'Exit the existing InstantReplay recorder before measuring memory.' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $OutputDirectory) { throw "Use a new output directory: $OutputDirectory" }
[void][IO.Directory]::CreateDirectory($OutputDirectory)
[ordered]@{
    StartedUtc = [DateTimeOffset]::UtcNow.ToString('O')
    DisplayNumber = $DisplayNumber
    DurationSeconds = $DurationSeconds
    FrameRate = $FrameRate
    RecorderSha256 = (Get-FileHash -LiteralPath $recorderDll -Algorithm SHA256).Hash
    CoreSha256 = (Get-FileHash -LiteralPath (Join-Path (Split-Path $recorderDll -Parent) 'InstantReplay.Core.dll') -Algorithm SHA256).Hash
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $OutputDirectory 'run.json')
$bufferRoot = Join-Path ([IO.Path]::GetTempPath()) 'InstantReplay.Poc'
$buffersBefore = @(Get-ChildItem -LiteralPath $bufferRoot -Directory -ErrorAction SilentlyContinue | ForEach-Object FullName)
if (-not ('BufferMemoryForeground' -as [type])) {
    Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class BufferMemoryForeground {
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
}
'@
}

$start = [Diagnostics.ProcessStartInfo]::new($DotnetPath)
$start.WorkingDirectory = $projectDirectory
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.RedirectStandardInput = $true
$start.RedirectStandardOutput = $true
$start.RedirectStandardError = $true
foreach ($argument in @($recorderDll, 'rolling', "$DisplayNumber", $OutputDirectory, '--fps', "$FrameRate")) { $start.ArgumentList.Add($argument) }
$recorder = [Diagnostics.Process]::Start($start)
$stdout = $recorder.StandardOutput.ReadToEndAsync()
$stderr = $recorder.StandardError.ReadToEndAsync()
$clock = [Diagnostics.Stopwatch]::StartNew()
$samples = [Collections.Generic.List[object]]::new()
$bufferDirectory = $null
$nextGpuSample = 0
$nextProgress = 30
$saved = $false
$deadline = $DurationSeconds + 90
try {
    while (-not $recorder.HasExited) {
        $seconds = $clock.Elapsed.TotalSeconds
        if (-not $saved -and $seconds -ge $DurationSeconds) {
            $recorder.StandardInput.WriteLine('save 300')
            $recorder.StandardInput.WriteLine('quit')
            $recorder.StandardInput.Flush()
            $saved = $true
        }
        if ($seconds -ge $deadline) { throw 'Recording/export exceeded its cleanup deadline.' }
        $recorder.Refresh()
        if ($recorder.HasExited) { break }
        if ($null -eq $bufferDirectory) {
            $newBuffers = @(Get-ChildItem -LiteralPath $bufferRoot -Directory -ErrorAction SilentlyContinue |
                Where-Object { $_.FullName -notin $buffersBefore })
            if ($newBuffers.Count -gt 1) { throw 'Another buffer appeared; cannot attribute its storage to this recorder.' }
            if ($newBuffers.Count -eq 1) { $bufferDirectory = $newBuffers[0].FullName }
        }
        $files = if ($null -ne $bufferDirectory) {
            @(Get-ChildItem -LiteralPath $bufferDirectory -File -ErrorAction SilentlyContinue)
        } else { @() }
        $foregroundId = [uint32]0
        [void][BufferMemoryForeground]::GetWindowThreadProcessId([BufferMemoryForeground]::GetForegroundWindow(), [ref]$foregroundId)
        $foreground = if ($foregroundId) { Get-Process -Id $foregroundId -ErrorAction SilentlyContinue } else { $null }
        $gpu = @()
        if ($seconds -ge $nextGpuSample) {
            $gpu = @(Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUProcessMemory |
                Where-Object { $_.Name.StartsWith("pid_$($recorder.Id)_") })
            $nextGpuSample = $seconds + 10
        }
        $sample = [pscustomobject]@{
            Seconds = [Math]::Round($seconds, 3)
            CpuSeconds = $recorder.TotalProcessorTime.TotalSeconds
            WorkingSetMiB = $recorder.WorkingSet64 / 1MB
            PrivateMiB = $recorder.PrivateMemorySize64 / 1MB
            DedicatedGpuMiB = if ($gpu.Count) { ($gpu | Measure-Object DedicatedUsage -Sum).Sum / 1MB } else { $null }
            SharedGpuMiB = if ($gpu.Count) { ($gpu | Measure-Object SharedUsage -Sum).Sum / 1MB } else { $null }
            VideoSegments = @($files | Where-Object Name -Match '^\d{6}\.mp4$').Count
            BufferMiB = ($files | Measure-Object Length -Sum).Sum / 1MB
            Foreground = if ($null -ne $foreground) { $foreground.ProcessName } else { '' }
            Phase = if ($saved) { 'export-shutdown' } else { 'recording' }
        }
        $samples.Add($sample)
        if ($seconds -ge $nextProgress) {
            $samples | Export-Csv -LiteralPath (Join-Path $OutputDirectory 'process-samples.csv') -NoTypeInformation
            Write-Host ('{0:F0}/{1}s: working set {2:F1} MiB, private {3:F1} MiB, {4} video segments, buffer {5:F1} MiB' -f
                $seconds, $DurationSeconds, $sample.WorkingSetMiB, $sample.PrivateMiB, $sample.VideoSegments, $sample.BufferMiB)
            $nextProgress = $seconds + 30
        }
        Start-Sleep -Milliseconds 1000
    }
}
finally {
    try {
        if (-not $recorder.HasExited) {
            try { $recorder.StandardInput.WriteLine('quit'); $recorder.StandardInput.Flush() } catch { }
            if (-not $recorder.WaitForExit(15000)) {
                $recorder.Kill($true)
                $recorder.WaitForExit()
            }
        }
        $clock.Stop()
        $stdout.GetAwaiter().GetResult() | Set-Content -LiteralPath (Join-Path $OutputDirectory 'console.txt')
        $stderr.GetAwaiter().GetResult() | Set-Content -LiteralPath (Join-Path $OutputDirectory 'recorder.jsonl')
        $samples | Export-Csv -LiteralPath (Join-Path $OutputDirectory 'process-samples.csv') -NoTypeInformation
        $exitCode = $recorder.ExitCode
    }
    finally { $recorder.Dispose() }
}
if ($exitCode -ne 0) { throw "Recorder exited with code $exitCode. See recorder.jsonl." }
if (-not $saved -or $null -eq $bufferDirectory) { throw 'Recorder stopped before the planned save.' }
if (Test-Path -LiteralPath $bufferDirectory) { throw 'Recorder left its temporary buffer behind.' }
$events = @(Get-Content -LiteralPath (Join-Path $OutputDirectory 'recorder.jsonl') |
    Where-Object { $_.StartsWith('{') } | ForEach-Object { $_ | ConvertFrom-Json })
if (@($events | Where-Object level -eq 'error').Count) { throw 'Recording logged an error; see recorder.jsonl.' }
$clips = @(Get-ChildItem -LiteralPath $OutputDirectory -Filter '*.mp4')
if ($clips.Count -ne 1) { throw "Expected one replay; found $($clips.Count)." }
$decode = @(& $DotnetPath $checkDll inspect $clips[0].FullName --audio --fps $FrameRate)
if ($LASTEXITCODE -ne 0) { throw 'Replay decode failed.' }
$decode | Tee-Object -FilePath (Join-Path $OutputDirectory 'decode.txt')
$videoMatch = [regex]::Match(($decode -join "`n"), 'Decoded video: (\d+) frames, ([\d.,]+)s')
if (-not $videoMatch.Success) { throw 'Replay inspection did not report its decoded duration.' }
$videoSeconds = [double]::Parse($videoMatch.Groups[2].Value.Replace(',', '.'), [Globalization.CultureInfo]::InvariantCulture)
if ($DurationSeconds -ge 330 -and $videoSeconds -lt 299) { throw 'The replay did not cover the requested five-minute window.' }
$recording = @($samples | Where-Object Phase -eq 'recording')
$early = @($recording | Where-Object { $_.Seconds -ge 120 -and $_.Seconds -lt 240 })
$late = @($recording | Where-Object { $_.Seconds -ge ($DurationSeconds - 120) })
$summary = [ordered]@{
    DurationSeconds = $DurationSeconds
    FrameRate = $FrameRate
    DisplayNumber = $DisplayNumber
    RecorderElapsedSeconds = $clock.Elapsed.TotalSeconds
    FullRetentionWindowExercised = $DurationSeconds -ge 330
    DecodedVideoFrames = [int]$videoMatch.Groups[1].Value
    DecodedVideoSeconds = $videoSeconds
    PeakWorkingSetMiB = ($samples | Measure-Object WorkingSetMiB -Maximum).Maximum
    PeakPrivateMiB = ($samples | Measure-Object PrivateMiB -Maximum).Maximum
    PeakDedicatedGpuMiB = ($samples | Measure-Object DedicatedGpuMiB -Maximum).Maximum
    PeakSharedGpuMiB = ($samples | Measure-Object SharedGpuMiB -Maximum).Maximum
    PeakRecordingVideoSegments = ($recording | Measure-Object VideoSegments -Maximum).Maximum
    PeakRecordingBufferMiB = ($recording | Measure-Object BufferMiB -Maximum).Maximum
    EarlySettledWorkingSetMiB = if ($early.Count) { ($early | Measure-Object WorkingSetMiB -Average).Average } else { $null }
    LateWorkingSetMiB = if ($late.Count) { ($late | Measure-Object WorkingSetMiB -Average).Average } else { $null }
    EarlySettledPrivateMiB = if ($early.Count) { ($early | Measure-Object PrivateMiB -Average).Average } else { $null }
    LatePrivateMiB = if ($late.Count) { ($late | Measure-Object PrivateMiB -Average).Average } else { $null }
    ForegroundCounts = @($recording | Group-Object Foreground | Select-Object Name, Count)
    Clip = $clips[0].Name
    BufferRemoved = $true
    Limits = 'Screen content and settings unclassified; no game-impact or A/V action-timing claim. GPU memory sampled about every ten seconds; brief peaks can be missed. Memory ranges are observations, not a leak-free guarantee.'
}
$summary | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'summary.json')
Get-Content -LiteralPath (Join-Path $OutputDirectory 'console.txt')
Write-Host 'PASS capture, replay decode, and rolling-buffer cleanup. Memory observations saved in summary.json.'
if ($DurationSeconds -lt 330) { Write-Host 'SMOKE ONLY: the full retention window was not exercised.' }
