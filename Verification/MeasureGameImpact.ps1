#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][int]$GameProcessId,
    [ValidateRange(1, 16)][int]$DisplayNumber = 2,
    [ValidateRange(5, 300)][int]$DurationSeconds = 60,
    [ValidateRange(0, 60)][int]$WarmupSeconds = 15,
    [ValidateRange(1, 144)][int]$FrameRate = 30,
    [string]$PresentMonPath = (Join-Path $PSScriptRoot 'Tools\PresentMon-2.6.0-x64.exe'),
    [string]$DotnetPath = (Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'),
    [string]$OutputDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) ('gameplay-validation\' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-frame-times'))
)

$ErrorActionPreference = 'Stop'
$projectDirectory = Split-Path $PSScriptRoot -Parent
$recorderDll = Join-Path $projectDirectory 'bin\Release\net8.0-windows10.0.22621.0\win-x64\InstantReplay.Poc.dll'
foreach ($path in @($PresentMonPath, $DotnetPath, $recorderDll)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Required file missing: $path. See Verification/GameImpact.md." }
}
$expectedHash = 'b2a706bc6ad475749e3b7e3409263aa1e6906d45bdcf993f6dbc0f660188f1af'
if ((Get-FileHash -LiteralPath $PresentMonPath -Algorithm SHA256).Hash.ToLowerInvariant() -ne $expectedHash) {
    throw 'Expected the official PresentMon 2.6.0 x64 executable. Its SHA256 differs.'
}
$game = Get-Process -Id $GameProcessId
$gameStarted = $game.StartTime
$otherRecorders = @(Get-CimInstance Win32_Process | Where-Object {
    $_.Name -in @('InstantReplay.Poc.exe', 'InstantReplay.Tray.exe') -or
    ($_.Name -eq 'dotnet.exe' -and $_.CommandLine -match 'InstantReplay\.(Poc|Tray)\.dll')
})
if ($otherRecorders.Count) { throw 'Exit the existing InstantReplay recorder before measuring a recording-off baseline.' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $OutputDirectory) { throw "Use a new output directory: $OutputDirectory" }
[void][IO.Directory]::CreateDirectory($OutputDirectory)
if (-not ('GameImpactForeground' -as [type])) {
    Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class GameImpactForeground {
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
}
'@
}

function Get-ForegroundProcessId {
    $foregroundProcess = [uint32]0
    [void][GameImpactForeground]::GetWindowThreadProcessId([GameImpactForeground]::GetForegroundWindow(), [ref]$foregroundProcess)
    return $foregroundProcess
}

function Wait-GameForeground {
    Write-Host 'Waiting for the game to stay foreground for three seconds (up to two minutes).'
    $deadline = [Diagnostics.Stopwatch]::StartNew()
    $stable = [Diagnostics.Stopwatch]::new()
    while ($stable.Elapsed.TotalSeconds -lt 3) {
        $game.Refresh()
        if ($game.HasExited) { throw 'The target game exited before measurement.' }
        if ((Get-ForegroundProcessId) -eq $GameProcessId) {
            if (-not $stable.IsRunning) { $stable.Start() }
        }
        else { $stable.Reset() }
        if ($deadline.Elapsed.TotalSeconds -ge 120) { throw 'The game did not become foreground; this measurement window did not start.' }
        Start-Sleep -Milliseconds 250
    }
}

function Start-MeasurementProcess([string]$Executable, [string[]]$Arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new($Executable)
    $start.WorkingDirectory = $projectDirectory
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::Start($start)
    return [pscustomobject]@{
        Process = $process
        Stdout = $process.StandardOutput.ReadToEndAsync()
        Stderr = $process.StandardError.ReadToEndAsync()
    }
}

function Save-ProcessLog($Run, [string]$Prefix) {
    $stdout = $Run.Stdout.GetAwaiter().GetResult()
    $stderr = $Run.Stderr.GetAwaiter().GetResult()
    $stdout | Set-Content -LiteralPath "$Prefix.stdout.txt"
    $stderr | Set-Content -LiteralPath "$Prefix.stderr.txt"
    if ($Run.Process.ExitCode -ne 0) {
        $detail = if (-not [string]::IsNullOrWhiteSpace($stderr)) { $stderr } else { $stdout }
        $detail = ($detail -replace '\s+', ' ').Trim()
        if ($detail.Length -gt 1200) { $detail = $detail.Substring(0, 1200) + '...' }
        throw "Process exited with code $($Run.Process.ExitCode): $detail See $Prefix.stderr.txt."
    }
}

function Complete-Observer($Run, [string]$SessionName, [string]$Directory) {
    try {
        if (-not $Run.Process.HasExited) {
            # Stop only this script's uniquely named ETW session on early failure.
            $stopper = Start-MeasurementProcess $PresentMonPath @('--session_name', $SessionName, '--terminate_existing_session')
            try {
                if (-not $stopper.Process.WaitForExit(5000)) { $stopper.Process.Kill(); throw 'PresentMon session stop timed out.' }
                Save-ProcessLog $stopper (Join-Path $Directory 'presentmon-stop')
            }
            finally { $stopper.Process.Dispose() }
        }
        if (-not $Run.Process.WaitForExit(5000)) {
            $Run.Process.Kill()
            throw 'The observer did not exit after its ETW session stopped.'
        }
        Save-ProcessLog $Run (Join-Path $Directory 'presentmon')
    }
    finally { $Run.Process.Dispose() }
}

function Test-ObserverStartup {
    Write-Host 'Checking PresentMon trace access before waiting for game focus...'
    $directory = Join-Path $OutputDirectory 'observer-preflight'
    [void][IO.Directory]::CreateDirectory($directory)
    $sessionName = 'InstantReplay-impact-' + [Guid]::NewGuid().ToString('N')
    $run = Start-MeasurementProcess $PresentMonPath @(
        '--process_id', "$GameProcessId", '--no_csv', '--session_name', $sessionName,
        '--timed', '1', '--terminate_after_timed', '--no_console_stats',
        '--no_track_input', '--no_track_gpu', '--no_track_display', '--v1_metrics')
    $errors = [Collections.Generic.List[Exception]]::new()
    try {
        if (-not $run.Process.WaitForExit(10000)) { throw 'PresentMon startup check timed out.' }
    }
    catch { $errors.Add($_.Exception) }
    finally {
        try { Complete-Observer $run $sessionName $directory }
        catch { $errors.Add($_.Exception) }
    }
    if ($errors.Count) {
        $sessionCreationDenied = $false
        # Diagnostic only: no permission changes, no game injection, no recorded frames.
        try {
            if (-not ('InstantReplay.Verification.TraceStartupProbe' -as [type])) {
                Add-Type -Path (Join-Path $PSScriptRoot 'TraceStartupProbe.cs')
            }
            $probe = [InstantReplay.Verification.TraceStartupProbe]::Run()
            $sessionCreationDenied = @($probe | Where-Object { $_.Stage -eq 'StartTraceW' -and $_.Code -eq 5 }).Count -gt 0
            $probe | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath (Join-Path $directory 'trace-probe.json')
            foreach ($result in $probe | Where-Object Code -ne 0) {
                Write-Host "ETW diagnostic: $($result.Stage): $($result.Message) (code $($result.Code))."
            }
        }
        catch { Write-Warning "Additional ETW diagnostic failed: $($_.Exception.Message)" }
        if ($errors.Count -eq 1) {
            if ($sessionCreationDenied) {
                throw [UnauthorizedAccessException]::new(
                    "Windows denied ETW trace-session creation. The PresentMon gameplay benchmark cannot run in this environment. The comparison stopped before recorder startup; screen-capture compatibility and game performance remain untested by this run. Evidence: $directory.",
                    $errors[0])
            }
            throw $errors[0]
        }
        throw [AggregateException]::new('PresentMon startup check and cleanup failed.', $errors)
    }
    Write-Host 'PresentMon trace access OK. Switch to the game and keep the same scene focused.'
}

function Get-FrameSummary([string]$CsvPath, [string]$Phase) {
    $rows = @(Import-Csv -LiteralPath $CsvPath)
    if (-not $rows.Count -or $rows[0].PSObject.Properties.Name -notcontains 'msBetweenPresents') {
        throw "No PresentMon 1.x frame intervals in $CsvPath."
    }
    if (@($rows | Where-Object { [int]$_.ProcessID -ne $GameProcessId }).Count) { throw 'PresentMon included another process.' }
    # One process can present multiple swap chains. Report its most active chain and retain all raw rows.
    $chain = $rows | Group-Object SwapChainAddress | Sort-Object Count -Descending | Select-Object -First 1
    # The first interval can begin before the capture window.
    $intervals = @($chain.Group | Select-Object -Skip 1 | ForEach-Object {
        $value = [double]::Parse($_.msBetweenPresents, [Globalization.CultureInfo]::InvariantCulture)
        if ([double]::IsFinite($value) -and $value -gt 0) { $value }
    } | Sort-Object)
    if ($intervals.Count -lt 2) { throw "Too few frame intervals in $CsvPath." }
    $mean = ($intervals | Measure-Object -Average).Average
    return [pscustomobject]@{
        Phase = $Phase
        SwapChain = $chain.Name
        Frames = $intervals.Count
        MeasuredSeconds = ($intervals | Measure-Object -Sum).Sum / 1000
        PresentsPerSecond = 1000 / $mean
        MeanIntervalMs = $mean
        P95IntervalMs = $intervals[[Math]::Ceiling($intervals.Count * 0.95) - 1]
        P99IntervalMs = $intervals[[Math]::Ceiling($intervals.Count * 0.99) - 1]
    }
}

$summaries = [Collections.Generic.List[object]]::new()
$observations = [Collections.Generic.List[object]]::new()
Test-ObserverStartup
foreach ($phase in @('off-before', 'on', 'off-after')) {
    Write-Host "$phase : $WarmupSeconds seconds settling, $DurationSeconds seconds measuring. Keep the same scene."
    $recorder = $null
    $present = $null
    $sessionName = 'InstantReplay-impact-' + [Guid]::NewGuid().ToString('N')
    $phaseErrors = [Collections.Generic.List[Exception]]::new()
    $phaseDirectory = Join-Path $OutputDirectory $phase
    [void][IO.Directory]::CreateDirectory($phaseDirectory)
    try {
        Wait-GameForeground
        if ($phase -eq 'on') {
            $recorder = Start-MeasurementProcess $DotnetPath @($recorderDll, 'rolling', "$DisplayNumber", $phaseDirectory, '--fps', "$FrameRate")
        }
        for ($second = 0; $second -lt $WarmupSeconds; $second++) {
            Start-Sleep -Seconds 1
            if ((Get-ForegroundProcessId) -ne $GameProcessId) { throw 'Game focus changed while settling. Restart with the same scene.' }
            if ($null -ne $recorder -and $recorder.Process.HasExited) { throw 'Recorder exited during settling.' }
        }
        $cpuStart = if ($null -ne $recorder) { $recorder.Process.TotalProcessorTime.TotalSeconds } else { 0 }
        $clock = [Diagnostics.Stopwatch]::StartNew()
        $csv = Join-Path $phaseDirectory 'frames.csv'
        $present = Start-MeasurementProcess $PresentMonPath @(
            '--process_id', "$GameProcessId", '--output_file', $csv,
            '--session_name', $sessionName,
            '--timed', "$DurationSeconds", '--terminate_after_timed', '--no_console_stats',
            '--no_track_input', '--no_track_gpu', '--no_track_display', '--v1_metrics')
        while (-not $present.Process.HasExited) {
            if ($clock.Elapsed.TotalSeconds -gt $DurationSeconds + 15) { throw 'PresentMon exceeded its measurement deadline.' }
            $foregroundId = Get-ForegroundProcessId
            $workingSet = $null
            if ($null -ne $recorder) {
                $recorder.Process.Refresh()
                if ($recorder.Process.HasExited) { throw 'Recorder stopped while measuring.' }
                $workingSet = $recorder.Process.WorkingSet64 / 1MB
            }
            $observations.Add([pscustomobject]@{
                Phase = $phase; Seconds = $clock.Elapsed.TotalSeconds
                ForegroundProcessId = $foregroundId; RecorderWorkingSetMiB = $workingSet
            })
            if ($foregroundId -ne $GameProcessId) { throw 'Game focus changed during measurement; this comparison is invalid. Restart with the same scene.' }
            Start-Sleep -Milliseconds 1000
        }
        $present.Process.WaitForExit()
        # The finally block saves observer logs and checks its exit code once.
        # Do not parse an absent/partial CSV after a failed trace startup.
        if ($present.Process.ExitCode -eq 0) {
            $currentGame = Get-Process -Id $GameProcessId
            if ($currentGame.StartTime -ne $gameStarted) { throw 'The game restarted during measurement.' }
            $summary = Get-FrameSummary $csv $phase
            if ($summary.MeasuredSeconds -lt $DurationSeconds * 0.8) { throw "Incomplete frame coverage for $phase." }
            $summary | Add-Member -NotePropertyName RecorderCpuPercentOfOneCore -NotePropertyValue $(if ($null -ne $recorder) {
                ($recorder.Process.TotalProcessorTime.TotalSeconds - $cpuStart) / $clock.Elapsed.TotalSeconds * 100
            } else { 0 })
            $summaries.Add($summary)
        }
    }
    catch { $phaseErrors.Add($_.Exception) }
    finally {
        if ($null -ne $present) {
            try { Complete-Observer $present $sessionName $phaseDirectory }
            catch { $phaseErrors.Add($_.Exception) }
        }
        if ($null -ne $recorder) {
            try {
                if (-not $recorder.Process.HasExited) {
                    $recorder.Process.StandardInput.WriteLine('quit')
                    $recorder.Process.StandardInput.Flush()
                }
                if (-not $recorder.Process.WaitForExit(30000)) { throw 'Recorder cleanup is still pending; do not start another measurement.' }
                Save-ProcessLog $recorder (Join-Path $phaseDirectory 'recorder')
            }
            catch { $phaseErrors.Add($_.Exception) }
            finally { $recorder.Process.Dispose() }
        }
        $observations | Export-Csv -LiteralPath (Join-Path $OutputDirectory 'process-samples.csv') -NoTypeInformation
    }
    if ($phaseErrors.Count -eq 1) { throw $phaseErrors[0] }
    if ($phaseErrors.Count -gt 1) { throw [AggregateException]::new('Measurement and cleanup failed.', $phaseErrors) }
}
$summaries | Export-Csv -LiteralPath (Join-Path $OutputDirectory 'summary.csv') -NoTypeInformation
$foregroundChanged = @($observations | Where-Object ForegroundProcessId -ne $GameProcessId).Count
$baseline = ($summaries[0].PresentsPerSecond + $summaries[2].PresentsPerSecond) / 2
$baselineDrift = ($summaries[2].PresentsPerSecond / $summaries[0].PresentsPerSecond - 1) * 100
$delta = ($summaries[1].PresentsPerSecond / $baseline - 1) * 100
$report = @(
    '# Game presentation interval comparison', '',
    "Game: $($game.ProcessName), PID $GameProcessId. Display $DisplayNumber. Recorder cap $FrameRate FPS. PresentMon 2.6.0.", '',
    '| Phase | Intervals | Presents/s | Mean ms | P95 ms | P99 ms | Recorder CPU, one core |',
    '| --- | ---: | ---: | ---: | ---: | ---: | ---: |'
)
foreach ($summary in $summaries) {
    $report += '| {0} | {1} | {2:F2} | {3:F3} | {4:F3} | {5:F3} | {6:F2}% |' -f
        $summary.Phase, $summary.Frames, $summary.PresentsPerSecond, $summary.MeanIntervalMs,
        $summary.P95IntervalMs, $summary.P99IntervalMs, $summary.RecorderCpuPercentOfOneCore
}
$report += @('', ('Recording-on presentation rate change vs mean baseline: {0:F2}%.' -f $delta),
    ('Baseline drift, after vs before: {0:F2}%.' -f $baselineDrift),
    "Foreground samples outside target game: $foregroundChanged / $($observations.Count).", '',
    'These are application presentation intervals, not displayed-frame or GPU timings. No replay export occurs during measurement.',
    'A repeatable scene and unchanged graphics settings are required to interpret the difference. Foreground checks do not classify gameplay content.',
    'Keep both baseline windows: scene changes, thermal drift, frame caps, or background work can obscure recorder impact.')
if ($DurationSeconds -lt 30 -or $WarmupSeconds -lt 5) {
    $report += ''; $report += 'SMOKE ONLY: short windows or insufficient settling. This run does not validate gaming impact.'
}
$report | Set-Content -LiteralPath (Join-Path $OutputDirectory 'report.md')
$report | ForEach-Object { Write-Host $_ }
Write-Host "Evidence: $OutputDirectory"
