param(
    [Parameter(Mandatory)][string]$InstallDirectory,
    [Parameter(Mandatory)][string]$PayloadDirectory,
    [Parameter(Mandatory)][int]$WaitForPid,
    [Parameter(Mandatory)][string]$ManifestSha256,
    [Parameter(Mandatory)][string]$ResultPath
)
$ErrorActionPreference = 'Stop'
$install = [IO.Path]::GetFullPath($InstallDirectory).TrimEnd('\')
$payload = [IO.Path]::GetFullPath($PayloadDirectory).TrimEnd('\')
$stage = [IO.Directory]::GetParent($payload).FullName
$parent = [IO.Directory]::GetParent($install).FullName
$rollback = Join-Path $parent ('.BreadClip-rollback-' + [guid]::NewGuid().ToString('N'))
$log = Join-Path $stage 'update-install.txt'
$resultDir = [IO.Path]::GetDirectoryName($ResultPath)
$resultJsonPath = Join-Path $resultDir 'update-result.json'
$moved = $false
$committed = $false
$targetVersion = ''

function Get-InstallerSha256([string]$Path) {
    $stream = [IO.File]::OpenRead($Path)
    try {
        $sha = [Security.Cryptography.SHA256]::Create()
        try { return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '') }
        finally { $sha.Dispose() }
    }
    finally { $stream.Dispose() }
}

function Move-WithRetry([string]$Source, [string]$Destination, [int]$Attempts = 12, [int]$DelayMs = 400) {
    for ($i = 1; $i -le $Attempts; $i++) {
        try {
            Move-Item -LiteralPath $Source -Destination $Destination
            return
        } catch {
            if ($i -eq $Attempts) { throw }
            Start-Sleep -Milliseconds $DelayMs
        }
    }
}

function Write-Result([string]$Status, [string]$Version, [string]$Message, [string]$RollbackDir = $null) {
    $Message | Set-Content -LiteralPath $ResultPath -Encoding UTF8
    [ordered]@{
        status = $Status
        version = $Version
        message = $Message
        timestampUtc = [DateTimeOffset]::UtcNow.ToString('O')
        rollbackPath = $RollbackDir
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $resultJsonPath -Encoding UTF8
}

try {
    if ([IO.Directory]::GetParent($stage).FullName -ne $parent -or [IO.Path]::GetFileName($stage) -notlike '.BreadClip-update-*' -or [IO.Path]::GetFileName($payload) -ne 'payload') {
        throw 'Invalid update paths.'
    }
    foreach ($root in @($install, $payload, $stage)) {
        if ((Get-Item -LiteralPath $root).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Linked update/installation folders are not supported.'
        }
    }
    foreach ($item in Get-ChildItem -LiteralPath $payload -Recurse -Force) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Update contains a link.' }
    }
    $manifestPath = Join-Path $payload 'manifest.json'
    if ((Get-InstallerSha256 $manifestPath) -ne $ManifestSha256) { throw 'Update manifest changed after download.' }
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $targetVersion = [string]$manifest.version
    if ($manifest.minimumWindowsBuild -and [Environment]::OSVersion.Version.Build -lt [int]$manifest.minimumWindowsBuild) {
        throw "This update requires Windows 11 build $($manifest.minimumWindowsBuild) or newer."
    }

    $listed = @{}
    foreach ($file in $manifest.files) {
        if ([IO.Path]::IsPathRooted($file.path) -or $file.path -match '(^|[\\/])\.\.?([\\/]|$)|:') { throw 'Unsafe update file.' }
        $path = [IO.Path]::GetFullPath((Join-Path $payload $file.path))
        if (-not $path.StartsWith($payload + '\', [StringComparison]::OrdinalIgnoreCase) -or $listed.ContainsKey($path)) { throw 'Unsafe update file.' }
        $listed[$path] = $true
        if ((Get-Item -LiteralPath $path).Length -ne $file.bytes -or (Get-InstallerSha256 $path) -ne $file.sha256) { throw 'Update file changed after download.' }
    }
    foreach ($file in Get-ChildItem -LiteralPath $payload -Recurse -File) {
        if ($file.FullName -ne $manifestPath -and -not $listed.ContainsKey($file.FullName)) { throw 'Unlisted update file.' }
    }

    $running = Get-Process -Id $WaitForPid -ErrorAction SilentlyContinue
    if ($running -and -not $running.WaitForExit(90000)) {
        throw 'Bread Clip is still finishing recording. Nothing was replaced.'
    }
    Start-Sleep -Milliseconds 250
    $executable = Join-Path $install 'Bread Clip.exe'
    if (Get-CimInstance Win32_Process -Filter "Name = 'Bread Clip.exe' OR Name = 'InstantReplay.Tray.exe'" |
        Where-Object { $_.ExecutablePath -and [IO.Path]::GetDirectoryName($_.ExecutablePath) -eq $install }) {
        throw 'Bread Clip was reopened. Nothing was replaced.'
    }

    # Release any inherited working-directory handle before renaming the installation.
    Set-Location -LiteralPath $stage
    [Environment]::CurrentDirectory = $stage

    # Transactional same-volume directory swap with retry for transient Defender/Explorer locks.
    Move-WithRetry -Source $install -Destination $rollback
    $moved = $true
    Move-WithRetry -Source $payload -Destination $install
    $committed = $true

    $app = Start-Process -FilePath $executable -WorkingDirectory $install -WindowStyle Hidden -PassThru
    if ($app.WaitForExit(4000)) { throw 'Updated app stopped during startup.' }

    "PASS updated to $targetVersion; rollback: $rollback" | Set-Content -LiteralPath $log -Encoding UTF8
    Write-Result -Status 'succeeded' -Version $targetVersion -Message "Updated to $targetVersion. Saved clips and settings were preserved." -RollbackDir $rollback
} catch {
    $reason = $_.Exception.Message
    if ($moved) {
        if ($committed -and (Test-Path -LiteralPath $install)) {
            $active = Get-CimInstance Win32_Process -Filter "Name = 'Bread Clip.exe'" | Where-Object { $_.ExecutablePath -eq (Join-Path $install 'Bread Clip.exe') }
            if ($active) {
                "Update needs manual review; new process is still active. Rollback: $rollback" | Set-Content -LiteralPath $log -Encoding UTF8
                exit 1
            }
            Move-WithRetry -Source $install -Destination (Join-Path $stage 'failed-payload')
        }
        Move-WithRetry -Source $rollback -Destination $install
        if (Test-Path -LiteralPath (Join-Path $install 'Bread Clip.exe')) {
            try { Start-Process -FilePath (Join-Path $install 'Bread Clip.exe') -WorkingDirectory $install -WindowStyle Hidden } catch { }
        }
    }
    $message = "FAILED: $reason; saved clips and settings were not modified."
    $message | Set-Content -LiteralPath $log -Encoding UTF8
    Write-Result -Status 'failed' -Version $targetVersion -Message $message
    if (-not $moved -and (Test-Path -LiteralPath (Join-Path $install 'Bread Clip.exe'))) {
        $stillRunning = Get-Process -Id $WaitForPid -ErrorAction SilentlyContinue
        if (-not $stillRunning) {
            try { Start-Process -FilePath (Join-Path $install 'Bread Clip.exe') -WorkingDirectory $install -WindowStyle Hidden } catch { }
        }
    }
    exit 1
}
