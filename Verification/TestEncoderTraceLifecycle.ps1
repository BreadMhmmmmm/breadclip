#requires -Version 7.2
# Mocks WPR completely. No capture, child process, tracing, or administrator access.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'TraceEncoderSetup.ps1')
$realWprCommand = ${function:Invoke-EncoderWpr}

function Get-Process { $script:mockProcesses }

function Mock-WprExecutable {
    $script:nativeArguments = @($args)
    $global:LASTEXITCODE = $script:nativeExitCode
    'Mock native output.'
}

function Invoke-EncoderWpr {
    param([string]$WprPath, [string]$Action, [string]$Instance, [string]$Directory)
    $script:calls.Add([pscustomobject]@{ Action = $Action; Instance = $Instance })
    if ($Action -eq 'Start' -and $script:scenario -eq 'StartFailure') { return 1 }
    if ($Action -eq 'Stop' -and $script:scenario -in 'StopFailure', 'CancelFailure') { return 1 }
    if ($Action -eq 'Stop' -and $script:scenario -eq 'StopException') { throw 'Injected stop exception.' }
    if ($Action -eq 'Cancel' -and $script:scenario -eq 'CancelFailure') { return 1 }
    if ($Action -eq 'Stop' -and $script:scenario -ne 'MissingTrace') {
        [IO.File]::WriteAllText((Join-Path $Directory 'encoder.etl'), 'mock trace')
    }
    return 0
}

$fixture = Join-Path $env:TEMP ('InstantReplay.TraceChecks-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($fixture)
try {
    foreach ($name in @('FC27', 'EADesktop', 'EAAntiCheat.GameServiceLauncher', 'EAAntiCheat.GameService', 'unrelated')) {
        $script:mockProcesses = @([pscustomobject]@{ ProcessName = $name; Id = 12345 })
        $blocked = $false
        try { Assert-EncoderTraceReady }
        catch {
            if ($_.Exception.Message -notlike "*Still running: $name (PID 12345)*No trace or encoder workload was started*") {
                throw 'FAIL preflight did not identify the remaining process'
            }
            $blocked = $true
        }
        if ($blocked -ne ($name -ne 'unrelated')) { throw "FAIL process preflight $name" }
        Write-Host "PASS process preflight $name"
    }
    $script:mockProcesses = @()
    Assert-EncoderTraceReady
    Write-Host 'PASS empty process preflight'
    foreach ($action in @('Start', 'Stop', 'Cancel')) {
        $script:nativeExitCode = if ($action -eq 'Cancel') { 5 } else { 0 }
        $code = & $realWprCommand 'Mock-WprExecutable' $action 'owned-test-instance' $fixture
        if ($code -ne $nativeExitCode -or $nativeArguments[-2] -ne '-instancename' -or
            $nativeArguments[-1] -ne 'owned-test-instance' -or $nativeArguments[0] -ne "-$($action.ToLowerInvariant())") {
            throw "FAIL native $action scope or exit code"
        }
        Write-Host "PASS native $action argument scope and exit code"
    }
    foreach ($scenario in @('Success', 'StartFailure', 'WorkloadFailure', 'StopFailure', 'StopException', 'CancelFailure', 'MissingTrace')) {
        $script:scenario = $scenario
        $script:calls = [Collections.Generic.List[object]]::new()
        $script:workloads = 0
        $failure = $null
        try {
            Invoke-EncoderTraceSession 'mock-wpr' $fixture {
                $script:workloads++
                if ($script:scenario -eq 'WorkloadFailure') { throw 'Injected workload failure.' }
            }
        }
        catch { $failure = $_.Exception.Message }
        $expected = switch ($scenario) {
            StartFailure { 'Start' }
            { $_ -in 'StopFailure', 'StopException', 'CancelFailure', 'MissingTrace' } { 'Start,Stop,Cancel' }
            default { 'Start,Stop' }
        }
        if (($calls.Action -join ',') -ne $expected) { throw "FAIL $scenario command sequence" }
        $instances = @($calls.Instance | Select-Object -Unique)
        if ($instances.Count -ne 1 -or $instances[0] -notmatch '^InstantReplayEncoder-[0-9a-f]{32}$') {
            throw "FAIL $scenario touched an unowned trace"
        }
        $expectedWorkloads = if ($scenario -eq 'StartFailure') { 0 } else { 1 }
        if ($workloads -ne $expectedWorkloads) { throw "FAIL $scenario workload admission" }
        if (($scenario -eq 'Success') -ne ($null -eq $failure)) { throw "FAIL $scenario error reporting" }
        if ($scenario -eq 'WorkloadFailure' -and $failure -notlike '*Injected workload failure*') {
            throw 'FAIL original workload failure was lost'
        }
        if ($scenario -eq 'CancelFailure' -and $failure -notlike "*wpr -cancel -instancename $($instances[0])*") {
            throw 'FAIL missing owned-session recovery command'
        }
        Remove-Item -LiteralPath (Join-Path $fixture 'encoder.etl') -ErrorAction SilentlyContinue
        Write-Host "PASS $scenario"
    }
}
finally {
    # The fixture contains only these known mock files; no recursive deletion.
    foreach ($name in @('encoder.etl', 'trace-session.json', 'wpr.log')) {
        Remove-Item -LiteralPath (Join-Path $fixture $name) -ErrorAction SilentlyContinue
    }
    Remove-Item -LiteralPath $fixture
}
Write-Host '16/16 trace preflight/command/lifecycle checks passed; no native trace sessions were created.'
