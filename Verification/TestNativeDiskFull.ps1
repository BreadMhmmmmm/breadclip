#requires -Version 7.2
[CmdletBinding()]
param(
    [ValidateSet('Audio', 'VideoExport')][string]$Scenario = 'VideoExport',
    [ValidateRange(1, 16)][int]$DisplayNumber = 2,
    [string]$DotnetPath = (Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'),
    [string]$OutputDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) ('gameplay-validation\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-native-disk-full'))
)

$ErrorActionPreference = 'Stop'
$projectDirectory = Split-Path $PSScriptRoot -Parent
$evidenceRoot = [IO.Path]::GetFullPath((Join-Path $projectDirectory 'gameplay-validation'))
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $OutputDirectory.StartsWith($evidenceRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'The diagnostic directory must be inside this project''s gameplay-validation folder.'
}
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Use a new diagnostic directory.' }
for ($ancestor = [IO.DirectoryInfo]::new($OutputDirectory).Parent; $null -ne $ancestor; $ancestor = $ancestor.Parent) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Diagnostic directory ancestors must not be junctions or symbolic links.'
    }
}
$principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Administrator access is required to mount the temporary 64 MiB virtual disk. Right-click Test native disk full.cmd and choose Run as administrator.'
}
$recorderDll = Join-Path $projectDirectory 'bin\Release\net8.0-windows10.0.22621.0\win-x64\InstantReplay.Poc.dll'
$checkDll = Join-Path $PSScriptRoot 'bin\Release\net8.0-windows10.0.22621.0\win-x64\BufferChecks.dll'
foreach ($path in @($DotnetPath, $recorderDll, $checkDll)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Required file missing: $path" }
}
foreach ($command in @('Get-DiskImage', 'Get-Disk', 'Initialize-Disk', 'New-Partition', 'Format-Volume',
    'Get-Volume', 'Add-PartitionAccessPath', 'Remove-PartitionAccessPath', 'Dismount-DiskImage', 'diskpart.exe')) {
    [void](Get-Command $command -ErrorAction Stop)
}

[void][IO.Directory]::CreateDirectory($OutputDirectory)
$imagePath = Join-Path $OutputDirectory 'isolated-test.vhd'
$mountPath = Join-Path $OutputDirectory 'mounted-volume'
$childTemp = Join-Path $mountPath 'recorder-temp'
$bufferRoot = Join-Path $childTemp 'InstantReplay.Poc'
$fillerPath = Join-Path $mountPath 'owned-filler.bin'
$diskSize = 64MB
$recorder = $null
$stdoutTask = $null
$stderrTask = $null
$bufferDirectory = $null
$testPassed = $false
$errors = [Collections.Generic.List[string]]::new()
$diskCreated = $false
$imageDetached = $false
$mountAdded = $false
$fillerBytes = 0L
$phaseDirectory = $OutputDirectory
$phaseResults = [Collections.Generic.List[object]]::new()

function Assert-OwnedDisk {
    $image = Get-DiskImage -ImagePath $imagePath -ErrorAction Stop
    $owned = @($image | Get-Disk -ErrorAction Stop)
    if (-not $image.Attached -or $owned.Count -ne 1 -or
        [IO.Path]::GetFullPath($image.ImagePath) -ne $imagePath -or
        $owned[0].Size -ne $diskSize -or $owned[0].IsBoot -or $owned[0].IsSystem -or
        [string]$owned[0].BusType -notin '15', 'File Backed Virtual') {
        throw 'The disk does not match the newly created 64 MiB file-backed test image; refusing disk operations.'
    }
    return $owned[0]
}

function Start-TestChild {
    param([string[]]$Arguments, [bool]$RedirectTemp)
    if ($null -ne $script:recorder) { $script:recorder.Dispose() }
    $start = [Diagnostics.ProcessStartInfo]::new($DotnetPath)
    $start.WorkingDirectory = $projectDirectory
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    if ($RedirectTemp) {
        $start.Environment['TMP'] = $childTemp
        $start.Environment['TEMP'] = $childTemp
    }
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $script:recorder = [Diagnostics.Process]::Start($start)
    $script:stdoutTask = $recorder.StandardOutput.ReadToEndAsync()
    $script:stderrTask = $recorder.StandardError.ReadToEndAsync()
}

function Fill-OwnedVolume {
    param([int]$ReserveBytes = 0)
    [void](Assert-OwnedDisk)
    $mountedVolume = Get-Volume -FilePath ($mountPath + '\') -ErrorAction Stop
    if ($mountedVolume.UniqueId -ne $expectedVolume -or $mountedVolume.Size -gt $diskSize) {
        throw 'Test volume identity changed; refusing filler writes.'
    }
    $filler = [IO.FileStream]::new($fillerPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write,
        [IO.FileShare]::None, 4096, [IO.FileOptions]::WriteThrough)
    $written = 0L
    try {
        $nativeFull = $false
        $block = [byte[]]::new(64KB)
        while ($written + $block.Length -le $diskSize) {
            try { $filler.Write($block, 0, $block.Length); $written += $block.Length }
            catch {
                $cause = $_.Exception.GetBaseException()
                if ($cause.HResult -notin -2147024784, -2147024857, -2147286928) { throw }
                $nativeFull = $true
                break
            }
        }
        if (-not $nativeFull) { throw 'Filler reached its 64 MiB limit without a native disk-full error; refusing further writes.' }
        if ($ReserveBytes -gt 0) {
            if ($filler.Length -lt $ReserveBytes) { throw 'Insufficient filler space to reserve export capacity.' }
            $filler.SetLength($filler.Length - $ReserveBytes)
            $filler.Flush($true)
        }
    }
    finally { $filler.Dispose() }
    return $written
}

function Wait-WorkerSignal {
    param([string]$Name)
    $deadline = [Diagnostics.Stopwatch]::StartNew()
    while (-not (Test-Path -LiteralPath (Join-Path $phaseDirectory $Name))) {
        if ($recorder.HasExited) { throw "Test child exited before $Name; inspect this phase's worker result/logs." }
        if ($deadline.Elapsed.TotalSeconds -ge 45) { throw "Test child did not provide $Name before its deadline." }
        Start-Sleep -Milliseconds 100
    }
}

function Stop-OwnedRecorder {
    if ($null -eq $recorder) { return }
    try {
        if (-not $recorder.HasExited) {
            if ($Scenario -eq 'VideoExport') {
                Set-Content -LiteralPath (Join-Path $phaseDirectory 'cancel.signal') -Value 'Parent is stopping this test phase.'
            }
            try { $recorder.StandardInput.WriteLine('quit'); $recorder.StandardInput.Flush() } catch { }
            if (-not $recorder.WaitForExit(15000)) {
                $recorder.Kill($true)
                if (-not $recorder.WaitForExit(10000)) { throw 'The test recorder did not exit after termination.' }
                throw 'The test recorder exceeded its shutdown deadline and was terminated; this is not a pass.'
            }
        }
    }
    finally {
        if ($recorder.HasExited) {
            $stdoutTask.GetAwaiter().GetResult() | Set-Content -LiteralPath (Join-Path $phaseDirectory 'recorder.stdout.txt')
            $stderrTask.GetAwaiter().GetResult() | Set-Content -LiteralPath (Join-Path $phaseDirectory 'recorder.stderr.txt')
        }
    }
}

Start-Transcript -LiteralPath (Join-Path $OutputDirectory 'console.txt') | Out-Null
try {
    Write-Host 'Creating one temporary 64 MiB virtual disk. Only that filesystem will be filled.'
    $diskpartScript = Join-Path $OutputDirectory 'create-image.txt'
    # DiskPart stops its script on error: never use noerr or select a physical disk.
    @("create vdisk file=`"$imagePath`" maximum=64 type=expandable", 'attach vdisk') |
        Set-Content -LiteralPath $diskpartScript
    $diskCreated = $true
    & "$env:SystemRoot\System32\diskpart.exe" /s $diskpartScript |
        Set-Content -LiteralPath (Join-Path $OutputDirectory 'diskpart.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Virtual-disk creation/attachment failed; see diskpart.txt.' }
    $disk = Assert-OwnedDisk
    if ("$($disk.PartitionStyle)" -ne 'RAW') { throw 'The new test disk is not empty; refusing initialization.' }
    $disk | Initialize-Disk -PartitionStyle MBR -ErrorAction Stop | Out-Null
    $disk = Assert-OwnedDisk
    $partition = New-Partition -DiskNumber $disk.Number -UseMaximumSize -ErrorAction Stop
    $disk = Assert-OwnedDisk
    if ($partition.DiskNumber -ne $disk.Number) { throw 'Partition ownership changed; refusing formatting.' }
    $volume = $partition | Format-Volume -FileSystem NTFS -NewFileSystemLabel 'IR_DISK_TEST' -Confirm:$false -ErrorAction Stop
    if ($volume.Size -le 16MB -or $volume.Size -gt $diskSize) { throw 'Unexpected test filesystem size.' }
    [void][IO.Directory]::CreateDirectory($mountPath)
    Add-PartitionAccessPath -DiskNumber $disk.Number -PartitionNumber $partition.PartitionNumber -AccessPath $mountPath -ErrorAction Stop
    $mountAdded = $true
    [void][IO.Directory]::CreateDirectory($childTemp)
    $expectedVolume = $volume.UniqueId
    $mountedVolume = Get-Volume -FilePath ($mountPath + '\') -ErrorAction Stop
    if ($mountedVolume.UniqueId -ne $expectedVolume -or $mountedVolume.Size -gt $diskSize) {
        throw 'Mount path does not resolve to the owned small volume; refusing to write.'
    }
    $disk | Select-Object Number, Size, BusType, IsBoot, IsSystem, PartitionStyle |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $OutputDirectory 'owned-disk.json')

    if ($Scenario -eq 'VideoExport') {
        foreach ($phase in 'video', 'export') {
            $phaseDirectory = Join-Path $OutputDirectory $phase
            [void][IO.Directory]::CreateDirectory($phaseDirectory)
            Write-Host "Starting native $phase disk-full check."
            Start-TestChild -Arguments @($checkDll, 'native-disk-full-worker', $phase, $mountPath, $phaseDirectory, "$DisplayNumber") -RedirectTemp ($phase -eq 'video')
            Wait-WorkerSignal 'ready.signal'
            $reserve = if ($phase -eq 'export') { 64KB } else { 0 }
            $filled = Fill-OwnedVolume -ReserveBytes $reserve
            $fillerBytes += $filled
            Set-Content -LiteralPath (Join-Path $phaseDirectory 'full.signal') -Value 'Owned filesystem exhausted.'
            if ($phase -eq 'export') {
                Wait-WorkerSignal 'export-failed.signal'
                [void](Assert-OwnedDisk)
                Remove-Item -LiteralPath $fillerPath -ErrorAction Stop
                Set-Content -LiteralPath (Join-Path $phaseDirectory 'retry.signal') -Value 'Space freed; retry export.'
            }
            if (-not $recorder.WaitForExit(60000)) { throw "Native $phase check did not finish before its deadline." }
            Stop-OwnedRecorder
            $result = Get-Content -LiteralPath (Join-Path $phaseDirectory 'result.json') -Raw | ConvertFrom-Json
            if ($recorder.ExitCode -ne 0 -or $result.state -ne 'Complete') { throw "Native $phase worker failed; see its result/logs." }
            $phaseResults.Add([ordered]@{ Phase = $phase; NativeDiskFullVerified = $true; FillerBytes = $filled; ReservedBytes = $reserve })
            if (Test-Path -LiteralPath $fillerPath) { Remove-Item -LiteralPath $fillerPath -ErrorAction Stop }
            Write-Host "PASS native $phase disk-full check."
        }
        $testPassed = $true
    }
    else {
        # Only this child uses the isolated TEMP/TMP; parent diagnostics remain outside.
        Start-TestChild -Arguments @($recorderDll, 'rolling', "$DisplayNumber", $OutputDirectory, '--fps', '30') -RedirectTemp $true
        $deadline = [Diagnostics.Stopwatch]::StartNew()
        $baseline = $null
        while ($deadline.Elapsed.TotalSeconds -lt 45 -and -not $recorder.HasExited) {
            $buffers = @(Get-ChildItem -LiteralPath $bufferRoot -Directory -ErrorAction SilentlyContinue)
            if ($buffers.Count -gt 1) { throw 'More than one test buffer appeared.' }
            if ($buffers.Count -eq 1) {
                $bufferDirectory = $buffers[0].FullName
                $baseline = Get-ChildItem -LiteralPath $bufferDirectory -File -Filter '*.mp4' |
                    Where-Object Name -Match '^\d{6}\.mp4$' | Select-Object -First 1
                if ($null -ne $baseline) { break }
            }
            Start-Sleep -Milliseconds 100
        }
        if ($null -eq $baseline) { throw 'The recorder did not complete a segment on the isolated volume before the deadline.' }
        $preserved = Join-Path $OutputDirectory 'before-disk-full.mp4'
        Copy-Item -LiteralPath $baseline.FullName -Destination $preserved -ErrorAction Stop
        Write-Host 'A native encoded segment completed. Filling only the owned virtual filesystem now.'
        $fillerBytes = Fill-OwnedVolume
        if (-not $recorder.WaitForExit(30000)) { throw 'Recording did not stop within 30 seconds of native disk exhaustion.' }
        Stop-OwnedRecorder
        if ($recorder.ExitCode -ne 1) { throw "Expected recorder failure exit code 1; got $($recorder.ExitCode)." }
        $entries = @(Get-Content -LiteralPath (Join-Path $OutputDirectory 'recorder.stderr.txt') |
            Where-Object { $_.StartsWith('{') } | ForEach-Object { $_ | ConvertFrom-Json })
        $failure = @($entries | Where-Object name -eq 'rolling_failed')
        if ($failure.Count -ne 1 -or $failure[0].data.hresult -notin '0x80070070','0x80070027','0x80030070') {
            throw 'The recorder did not report the native disk-full cause exactly once; inspect recorder.stderr.txt.'
        }
        if (@($entries | Where-Object name -eq 'capture_stopped').Count -ne 1 -or
            (Test-Path -LiteralPath $bufferDirectory)) {
            throw 'Disk-full shutdown did not stop capture and remove its buffer.'
        }
        & $DotnetPath $checkDll inspect $preserved *> (Join-Path $OutputDirectory 'preserved-video-inspection.txt')
        if ($LASTEXITCODE -ne 0) { throw 'The completed video segment from before exhaustion did not fully decode.' }
        $testPassed = $true
        Write-Host 'PASS native filesystem exhaustion reached the recorder, stopped capture, removed its buffer, and preserved a decodable earlier segment.'
    }
}
catch {
    $errors.Add($_.Exception.ToString())
    Write-Host "Test stopped: $($_.Exception.Message)"
}
finally {
    try { Stop-OwnedRecorder } catch { $errors.Add($_.Exception.ToString()) }
    # Detach only our exact image. Never format, dismount, or delete by an arbitrary disk number.
    if ($diskCreated -and (Test-Path -LiteralPath $imagePath)) {
        try {
            $image = Get-DiskImage -ImagePath $imagePath -ErrorAction Stop
            if ($image.Attached -and $mountAdded) {
                try {
                    $disk = Assert-OwnedDisk
                    Remove-PartitionAccessPath -DiskNumber $disk.Number -PartitionNumber $partition.PartitionNumber -AccessPath ($mountPath + '\') -ErrorAction Stop
                }
                catch { $errors.Add("Mount-path cleanup failed: $($_.Exception)") }
            }
            if ($image.Attached) { Dismount-DiskImage -ImagePath $imagePath -ErrorAction Stop | Out-Null }
            if ((Get-DiskImage -ImagePath $imagePath -ErrorAction Stop).Attached) { throw 'Owned test image remains attached.' }
            $imageDetached = $true
            Remove-Item -LiteralPath $imagePath -ErrorAction Stop
        }
        catch { $errors.Add("Image cleanup failed: $($_.Exception)") }
    }
    if ($null -ne $recorder) { $recorder.Dispose() }
    [ordered]@{
        State = if ($testPassed -and $errors.Count -eq 0 -and $imageDetached) { 'Complete' } else { 'Failed' }
        NativeDiskFullVerified = $testPassed
        Scenario = $Scenario
        Phases = @($phaseResults)
        FillerBytes = $fillerBytes
        ImageDetached = $imageDetached
        Errors = @($errors)
        Limits = 'A 64 MiB NTFS virtual filesystem, reused sequentially for requested phases; not physical hardware failure. Audio scenario and VideoExport scenario exercise different writers.'
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'result.json')
    Write-Host "Evidence: $OutputDirectory"
    Stop-Transcript | Out-Null
}
if (-not $testPassed -or $errors.Count -ne 0 -or -not $imageDetached) { exit 1 }
exit 0
