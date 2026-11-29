#requires -Version 7.2
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

function Assert-EncoderTraceReady {
    # This machine previously denied elevated ETW startup with EA FC/EA running.
    # Require those known conflicting processes to exit; never stop them here.
    $remaining = @(Get-Process | Where-Object {
        $_.ProcessName -in 'FC27', 'EADesktop', 'EAAntiCheat.GameServiceLauncher', 'EAAntiCheat.GameService'
    })
    if ($remaining.Count) {
        $details = ($remaining | ForEach-Object { "$($_.ProcessName) (PID $($_.Id))" }) -join ', '
        throw "Close EA FC and fully exit the EA app, including its tray icon, then rerun. Still running: $details. No trace or encoder workload was started."
    }
}

function Invoke-EncoderWpr {
    param([string]$WprPath, [ValidateSet('Start', 'Stop', 'Cancel')][string]$Action,
        [string]$Instance, [string]$Directory)
    $arguments = @(switch ($Action) {
        Start { @('-start', 'GPU.light', '-filemode', '-recordtempto', $Directory) }
        Stop { @('-stop', (Join-Path $Directory 'encoder.etl'), '-skipPdbGen') }
        Cancel { @('-cancel') }
    })
    # WPR requires this option last, including during failure cleanup.
    $arguments += @('-instancename', $Instance)
    $output = & $WprPath @arguments 2>&1
    $code = $LASTEXITCODE
    @("$Action instance=$Instance exit=$code", $output) |
        Out-File (Join-Path $Directory 'wpr.log') -Append -ErrorAction Continue
    return $code
}

function Invoke-EncoderTraceSession {
    param([string]$WprPath, [string]$Directory, [scriptblock]$Workload)
    $instance = 'InstantReplayEncoder-' + [Guid]::NewGuid().ToString('N')
    @{ instance = $instance; startedUtc = [DateTimeOffset]::UtcNow; profile = 'GPU.light.File' } |
        ConvertTo-Json | Set-Content (Join-Path $Directory 'trace-session.json')
    $active = $false
    $failure = $null
    $cleanupFailure = $null
    try {
        if ((Invoke-EncoderWpr $WprPath Start $instance $Directory) -ne 0) {
            throw 'WPR could not start the owned trace. See wpr.log; no workload was started.'
        }
        $active = $true
        & $Workload
    }
    catch { $failure = $_ }
    finally {
        if ($active) {
            try {
                if ((Invoke-EncoderWpr $WprPath Stop $instance $Directory) -ne 0) { throw 'WPR stop failed.' }
                $trace = Join-Path $Directory 'encoder.etl'
                if (-not (Test-Path -LiteralPath $trace) -or (Get-Item -LiteralPath $trace).Length -eq 0) {
                    throw 'WPR returned without a nonempty trace.'
                }
            }
            catch {
                $cleanupFailure = $_
                try {
                    if ((Invoke-EncoderWpr $WprPath Cancel $instance $Directory) -ne 0) { throw 'WPR cancel failed.' }
                }
                catch {
                    $cleanupFailure = "Owned trace cleanup failed. Run: wpr -cancel -instancename $instance. $($_.Exception.Message)"
                }
            }
        }
    }
    if ($cleanupFailure) { throw "$cleanupFailure Workload failure: $failure" }
    if ($failure) { throw $failure }
}

# Dot sourcing loads only the lifecycle functions for isolated cleanup checks.
if ($MyInvocation.InvocationName -eq '.') { return }

$principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Windows requires an administrator token for GPU/thread tracing. Right-click Trace encoder stalls.cmd and choose Run as administrator.'
}
Assert-EncoderTraceReady
$project = Split-Path $PSScriptRoot -Parent
$dotnet = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
$checkDll = Join-Path $PSScriptRoot 'bin\Release\net8.0-windows10.0.22621.0\win-x64\BufferChecks.dll'
$wpr = Join-Path $env:WINDIR 'System32\wpr.exe'
foreach ($path in @($dotnet, $checkDll, $wpr)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Required file missing: $path" }
}
$directory = Join-Path $project ('gameplay-validation\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + [Guid]::NewGuid().ToString('N') + '-encoder-trace')
if ([IO.DriveInfo]::new([IO.Path]::GetPathRoot($directory)).AvailableFreeSpace -lt 2GB) {
    throw 'At least 2 GiB free space is required before starting the trace.'
}
[void][IO.Directory]::CreateDirectory($directory)
Write-Host "Evidence: $directory"
try {
    Invoke-EncoderTraceSession $wpr $directory {
        $start = [Diagnostics.ProcessStartInfo]::new($dotnet)
        $start.WorkingDirectory = $project
        $start.UseShellExecute = $false
        $start.CreateNoWindow = $true
        $start.RedirectStandardOutput = $true
        $start.RedirectStandardError = $true
        foreach ($argument in @($checkDll, 'encoder-setup-profile', (Join-Path $directory 'profile'))) {
            $start.ArgumentList.Add($argument)
        }
        $child = [Diagnostics.Process]::Start($start)
        $stdout = $child.StandardOutput.ReadToEndAsync()
        $stderr = $child.StandardError.ReadToEndAsync()
        $clock = [Diagnostics.Stopwatch]::StartNew()
        try {
            while (-not $child.WaitForExit(250)) {
                if ($clock.Elapsed.TotalSeconds -gt 180) { throw 'Encoder workload exceeded its three-minute limit.' }
                if ([IO.DriveInfo]::new([IO.Path]::GetPathRoot($directory)).AvailableFreeSpace -lt 1GB) {
                    throw 'Less than 1 GiB disk space remains; stopping the diagnostic.'
                }
            }
            if ($child.ExitCode -ne 0) { throw "Encoder workload failed with exit code $($child.ExitCode). See workload.stderr.txt." }
        }
        finally {
            # Kill only the process created above, never a process-name match.
            if (-not $child.HasExited) { $child.Kill(); $child.WaitForExit() }
            $stdout.GetAwaiter().GetResult() | Set-Content (Join-Path $directory 'workload.stdout.txt')
            $stderr.GetAwaiter().GetResult() | Set-Content (Join-Path $directory 'workload.stderr.txt')
            $child.Dispose()
        }
    }
    Write-Host 'COMPLETE encoder workload and owned trace. A trace still needs analysis; this is not a performance pass.'
    exit 0
}
catch {
    $_ | Out-String | Set-Content (Join-Path $directory 'failure.txt')
    Write-Host "Trace stopped: $($_.Exception.Message)"
    exit 1
}
