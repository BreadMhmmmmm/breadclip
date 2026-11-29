#requires -Version 7.2
# Exercises real capture/recording and cooperative child shutdown; never fills or mounts a disk.
$ErrorActionPreference = 'Stop'
$projectDirectory = Split-Path $PSScriptRoot -Parent
$DotnetPath = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
$checkDll = Join-Path $PSScriptRoot 'bin\Release\net8.0-windows10.0.22621.0\win-x64\BufferChecks.dll'
$OutputDirectory = Join-Path $projectDirectory ('gameplay-validation\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-disk-worker-cancellation')
[void][IO.Directory]::CreateDirectory($OutputDirectory)
$mountPath = Join-Path $OutputDirectory 'ordinary-test-folder'
$childTemp = Join-Path $mountPath 'recorder-temp'
[void][IO.Directory]::CreateDirectory($childTemp)
$Scenario = 'VideoExport'
$recorder = $null
$phaseDirectory = $OutputDirectory
$tokens = $null
$parseErrors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $PSScriptRoot 'TestNativeDiskFull.ps1'), [ref]$tokens, [ref]$parseErrors)
if ($parseErrors.Count) { throw ($parseErrors.Message -join '; ') }
foreach ($name in 'Start-TestChild', 'Stop-OwnedRecorder', 'Wait-WorkerSignal') {
    $function = $ast.Find({ param($node)
        $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $name
    }, $true)
    if ($null -eq $function) { throw "Missing test-parent function $name." }
    Set-Item -Path "function:$name" -Value $function.Body.GetScriptBlock()
}
try {
    foreach ($phase in 'video', 'export') {
        $phaseDirectory = Join-Path $OutputDirectory $phase
        [void][IO.Directory]::CreateDirectory($phaseDirectory)
        Start-TestChild -Arguments @($checkDll, 'native-disk-full-worker', $phase, $mountPath, $phaseDirectory, '2') -RedirectTemp ($phase -eq 'video')
        Wait-WorkerSignal 'ready.signal'
        # Uses the actual parent's shutdown path to create cancel.signal and await native disposal.
        Stop-OwnedRecorder
        $result = Get-Content -LiteralPath (Join-Path $phaseDirectory 'result.json') -Raw | ConvertFrom-Json
        if ($recorder.ExitCode -ne 1 -or $result.state -ne 'Failed' -or $result.error -notmatch 'OperationCanceledException') {
            throw "The $phase worker did not report the intended cooperative cancellation."
        }
        $entries = @(Get-Content -LiteralPath (Join-Path $phaseDirectory 'recorder.jsonl') | ForEach-Object { $_ | ConvertFrom-Json })
        $ready = @($entries | Where-Object name -eq 'native_disk_full_ready')
        if ($ready.Count -ne 1 -or (Test-Path -LiteralPath $ready[0].data.bufferDirectory) -or
            @($entries | Where-Object name -eq 'capture_stopped').Count -ne 1) {
            throw "The $phase worker did not remove its buffer and stop capture exactly once."
        }
        Write-Host "PASS $phase worker readiness, parent cancellation, native shutdown, buffer removal, and expected failure result."
    }
}
finally {
    Stop-OwnedRecorder
    if ($null -ne $recorder) { $recorder.Dispose() }
    Write-Host "Evidence: $OutputDirectory"
}
