#requires -Version 5.1
[CmdletBinding()]
param(
    [string]$DotnetPath = 'dotnet',
    [string]$OutputDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) ('artifacts\portable-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))),
    [ValidateSet('preview', 'stable', 'public')][string]$Channel = 'preview',
    [string]$SignThumbprint = '',
    [string]$TimestampUrl = 'http://timestamp.digicert.com',
    [switch]$PublicRelease
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Choose a new output directory; existing packages are never overwritten.' }
$package = Join-Path $OutputDirectory 'BreadClip-win-x64'
[void][IO.Directory]::CreateDirectory($package)

& $DotnetPath publish (Join-Path $project 'Tray\InstantReplay.Tray.csproj') -c Release -r win-x64 `
    --self-contained true --disable-build-servers -m:1 -p:UseSharedCompilation=false -nodeReuse:false `
    -p:PublishSingleFile=false -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false -o $package 2>&1 |
    Tee-Object -FilePath (Join-Path $OutputDirectory 'publish.log') | Out-Host
if ($LASTEXITCODE -ne 0) { throw "Publish failed with exit code $LASTEXITCODE. No ZIP was created." }

Move-Item -LiteralPath (Join-Path $package 'InstantReplay.Tray.exe') -Destination (Join-Path $package 'Bread Clip.exe')

foreach ($required in @('Bread Clip.exe', 'InstantReplay.Tray.dll', 'InstantReplay.Core.dll',
    'coreclr.dll', 'hostfxr.dll', 'hostpolicy.dll', 'System.Windows.Forms.dll')) {
    if (-not (Test-Path -LiteralPath (Join-Path $package $required) -PathType Leaf)) { throw "Publish omitted $required." }
}
$config = Get-Content (Join-Path $package 'InstantReplay.Tray.runtimeconfig.json') -Raw | ConvertFrom-Json
if (@($config.runtimeOptions.includedFrameworks | Where-Object { $_.version -notlike '10.0.*' }).Count) { throw 'Expected the supported .NET 10 runtime.' }
if ($config.runtimeOptions.framework -or $config.runtimeOptions.frameworks -or
    -not $config.runtimeOptions.includedFrameworks) { throw 'The output is not a self-contained application.' }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'README.txt') -Destination $package
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'DISTRIBUTION.md') -Destination $package
$appVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $package 'Bread Clip.exe')).ProductVersion

# Retain package identities, copyrights and supplied license/notice files.
$assets = Get-Content (Join-Path $project 'Tray\obj\project.assets.json') -Raw | ConvertFrom-Json
$dependencies = @($assets.libraries.PSObject.Properties | Where-Object { $_.Value.type -eq 'package' } |
    ForEach-Object { $_.Value.path })
foreach ($framework in $assets.project.frameworks.PSObject.Properties.Value) {
    foreach ($download in $framework.downloadDependencies) {
        if ($download.name -eq 'Microsoft.Windows.SDK.NET.Ref' -or
            $download.name -in @($config.runtimeOptions.includedFrameworks | ForEach-Object { $_.name + '.Runtime.win-x64' })) {
            $version = $download.version.Trim('[', ']').Split(',')[0].Trim()
            $dependencies += ($download.name + '/' + $version).ToLowerInvariant()
        }
    }
}
$licenseRoot = Join-Path $package 'Licenses'
[void][IO.Directory]::CreateDirectory($licenseRoot)
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'MIT.txt') -Destination $licenseRoot
$notices = @('Bread Clip portable prototype - third-party notices',
    'Package identities below come from the restored build assets.',
    'MIT-licensed components use Licenses/MIT.txt with their respective copyrights.',
    'Additional license and third-party notice files are retained under Licenses/.', '')
foreach ($relative in ($dependencies | Sort-Object -Unique)) {
    $folder = $null
    foreach ($cache in $assets.packageFolders.PSObject.Properties.Name) {
        $candidate = Join-Path $cache $relative
        if (Test-Path -LiteralPath $candidate -PathType Container) { $folder = $candidate; break }
    }
    if ($null -eq $folder) { throw "Dependency metadata missing: $relative" }
    $spec = Get-ChildItem -LiteralPath $folder -Filter '*.nuspec' | Select-Object -First 1
    if ($null -eq $spec) { throw "Dependency license metadata missing: $relative" }
    $metadata = ([xml](Get-Content -LiteralPath $spec.FullName -Raw)).package.metadata
    $notices += @("$($metadata.id) $($metadata.version)", [string]$metadata.copyright,
        "License: $($metadata.license.InnerText) $($metadata.licenseUrl)", '')
    $supplied = @(Get-ChildItem -LiteralPath $folder -File | Where-Object Name -Match '^(LICENSE|THIRD-PARTY-NOTICES|NOTICE)(\.|$)')
    if ($supplied.Count) {
        $destination = Join-Path $licenseRoot ($metadata.id + '-' + $metadata.version)
        [void][IO.Directory]::CreateDirectory($destination)
        foreach ($file in $supplied) { Copy-Item -LiteralPath $file.FullName -Destination $destination }
    }
}
$notices += @('Inter 4.1 font — The Inter Project Authors (https://github.com/rsms/inter)', 'SIL Open Font License 1.1. Full license: Fonts/LICENSE-Inter.txt', '')
$notices += @('PresentMon 2.6.0 — Intel Corporation (https://github.com/GameTechDev/PresentMon)', 'MIT license: Telemetry/PresentMon-LICENSE.txt. Runs only during an opt-in FPS comparison.', '')
$notices | Set-Content -LiteralPath (Join-Path $package 'THIRD-PARTY-NOTICES.txt') -Encoding UTF8

$signed = $false
if (-not [string]::IsNullOrWhiteSpace($SignThumbprint)) {
    $signTool = Get-Command signtool.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source
    if (-not $signTool) {
        $signTool = Get-ChildItem -Path 'C:\Program Files (x86)\Windows Kits\10\bin' -Filter 'signtool.exe' -Recurse -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\x64\\signtool\.exe$' } |
            Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
    }
    if (-not $signTool) { throw 'signtool.exe not found; install Windows 10/11 SDK or add signtool.exe to PATH.' }
    foreach ($target in @('Bread Clip.exe', 'InstantReplay.Tray.dll', 'InstantReplay.Core.dll')) {
        & $signTool sign /sha1 $SignThumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 (Join-Path $package $target)
        if ($LASTEXITCODE -ne 0) { throw "Authenticode signing failed for $target (exit code $LASTEXITCODE)." }
    }
    $signed = $true
}

$files = @(Get-ChildItem -LiteralPath $package -Recurse -File | Sort-Object FullName | ForEach-Object {
    [ordered]@{ path = $_.FullName.Substring($package.Length + 1).Replace('\', '/'); bytes = $_.Length;
        sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
})
$createdUtc = [DateTimeOffset]::UtcNow.ToString('O')
[ordered]@{ createdUtc = $createdUtc; platform = 'Windows 11 x64';
    version = $appVersion; channel = $Channel; minimumWindowsBuild = 22621; signed = $signed;
    selfContained = $true; includedFrameworks = $config.runtimeOptions.includedFrameworks; files = $files } |
    ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $package 'manifest.json') -Encoding UTF8
& (Join-Path $PSScriptRoot 'VerifyPortable.ps1') -PackageDirectory $package -PublicRelease:$PublicRelease
$zip = Join-Path $OutputDirectory 'BreadClip-win-x64.zip'
Compress-Archive -LiteralPath $package -DestinationPath $zip -CompressionLevel Optimal
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
"$hash  BreadClip-win-x64.zip" | Set-Content -LiteralPath ($zip + '.sha256') -Encoding ASCII
[ordered]@{
    version             = $appVersion
    channel             = $Channel
    createdUtc          = $createdUtc
    platform            = 'Windows 11 x64'
    minimumWindowsBuild = 22621
    assetName           = 'BreadClip-win-x64.zip'
    bytes               = (Get-Item -LiteralPath $zip).Length
    sha256              = $hash
    signed              = $signed
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'release-metadata.json') -Encoding UTF8
Write-Host "Portable package: $zip"
Write-Host "SHA256: $hash"
