#requires -Version 5.1
<#
.SYNOPSIS
    Automated release workflow for Bread Clip.
    Validates version, optionally updates InstantReplay.Tray.csproj, runs BufferChecks,
    publishes & verifies the portable build, optionally Authenticode-signs binaries,
    and publishes a GitHub Release with BreadClip-win-x64.zip, .sha256, and release-metadata.json.

.EXAMPLE
    .\Packaging\PublishRelease.ps1 -Version 0.281.0-preview -Channel preview -Notes "Hardened auto-updater and Liquid Glass UI." -DryRun

.EXAMPLE
    .\Packaging\PublishRelease.ps1 -Version 1.0.0 -Channel stable -NotesFile .\release-notes.md -SignThumbprint <SHA1-THUMBPRINT>
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Version,
    [ValidateSet('preview', 'stable')][string]$Channel = 'preview',
    [string]$Notes = '',
    [string]$NotesFile = '',
    [string]$SignThumbprint = '',
    [string]$TimestampUrl = 'http://timestamp.digicert.com',
    [string]$Repo = 'BreadMhmmmmm/breadclip',
    [string]$DotnetPath = '',
    [string]$OutputDirectory = '',
    [switch]$SkipTests,
    [switch]$Draft,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$csprojPath = Join-Path $projectRoot 'Tray\InstantReplay.Tray.csproj'

if ([string]::IsNullOrWhiteSpace($DotnetPath)) {
    $bundled = Join-Path $projectRoot 'tools\dotnet10\dotnet.exe'
    $DotnetPath = if (Test-Path -LiteralPath $bundled -PathType Leaf) { $bundled } else { 'dotnet' }
}

# 1. Validate version & channel alignment.
if ($Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') {
    throw "Invalid SemVer version '$Version'. Expected e.g. '0.281.0-preview' or '1.0.0'."
}
if ($Channel -eq 'stable' -and $Version -match '-') {
    throw "Stable channel releases cannot have a pre-release suffix ('$Version'). Use -Channel preview or remove the suffix."
}
$tag = "v$Version"

# 2. Verify GitHub CLI when publishing for real.
if (-not $DryRun) {
    $gh = Get-Command gh -ErrorAction SilentlyContinue
    if ($null -eq $gh) { throw "GitHub CLI ('gh') is required to publish releases. Install it or run with -DryRun." }
    & gh auth status 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "GitHub CLI is not authenticated. Run 'gh auth login' first." }
}

# 3. Resolve release notes.
$resolvedNotes = $Notes
if (-not [string]::IsNullOrWhiteSpace($NotesFile)) {
    if (-not (Test-Path -LiteralPath $NotesFile -PathType Leaf)) { throw "NotesFile not found: $NotesFile" }
    $resolvedNotes = Get-Content -LiteralPath $NotesFile -Raw
}
if ([string]::IsNullOrWhiteSpace($resolvedNotes)) {
    $resolvedNotes = "Bread Clip $Version ($Channel release)`n`n- Includes SHA-256 verified portable package and automatic update support."
}

# 4. Update <Version> in Tray\InstantReplay.Tray.csproj (skipped on -DryRun to keep workspace untouched).
$csprojContent = Get-Content -LiteralPath $csprojPath -Raw
$versionMatch = [regex]::Match($csprojContent, '<Version>([^<]+)</Version>')
if (-not $versionMatch.Success) { throw "Could not find <Version> element in $csprojPath" }
$currentVersion = $versionMatch.Groups[1].Value
if ($DryRun) {
    Write-Host "[DryRun] Current csproj version: $currentVersion (target release version: $Version)"
} elseif ($currentVersion -ne $Version) {
    $updatedCsproj = [regex]::Replace($csprojContent, '<Version>[^<]+</Version>', "<Version>$Version</Version>", 1)
    [IO.File]::WriteAllText($csprojPath, $updatedCsproj, [Text.UTF8Encoding]::new($false))
    Write-Host "Updated Tray\InstantReplay.Tray.csproj version: $currentVersion -> $Version"
} else {
    Write-Host "Tray\InstantReplay.Tray.csproj already at version $Version"
}

# 5. Run full verification suite gate.
if (-not $SkipTests) {
    Write-Host "Running BufferChecks verification suite..."
    & $DotnetPath run --project (Join-Path $projectRoot 'Verification\BufferChecks.csproj') -c Release
    if ($LASTEXITCODE -ne 0) { throw "Verification suite failed (exit code $LASTEXITCODE). Release aborted." }
} else {
    Write-Warning "Skipping BufferChecks verification suite (-SkipTests)."
}

# 6. Build, verify, and package portable release.
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $projectRoot ("artifacts\release-$Version-" + (Get-Date -Format 'yyyyMMdd-HHmmss'))
}
$publishParams = @{
    DotnetPath      = $DotnetPath
    OutputDirectory = $OutputDirectory
    Channel         = $Channel
}
if (-not [string]::IsNullOrWhiteSpace($SignThumbprint)) {
    $publishParams['SignThumbprint'] = $SignThumbprint
    $publishParams['TimestampUrl'] = $TimestampUrl
    if ($Channel -eq 'stable') { $publishParams['PublicRelease'] = $true }
}
& (Join-Path $PSScriptRoot 'PublishPortable.ps1') @publishParams

$zip = Join-Path $OutputDirectory 'BreadClip-win-x64.zip'
$shaFile = $zip + '.sha256'
$metaFile = Join-Path $OutputDirectory 'release-metadata.json'
foreach ($artifact in @($zip, $shaFile, $metaFile)) {
    if (-not (Test-Path -LiteralPath $artifact -PathType Leaf)) { throw "Expected release artifact missing: $artifact" }
}

# 7. Publish GitHub Release (or print exact command in -DryRun).
$ghArgs = @('release', 'create', $tag, $zip, $shaFile, $metaFile,
    '--repo', $Repo,
    '--title', "Bread Clip $Version",
    '--notes', $resolvedNotes)
if ($Channel -eq 'preview') { $ghArgs += '--prerelease' }
if ($Draft) { $ghArgs += '--draft' }

if ($DryRun) {
    Write-Host ""
    Write-Host "[DryRun] Release artifacts verified in: $OutputDirectory"
    Write-Host "[DryRun] Would execute:"
    Write-Host ("  gh " + (($ghArgs | ForEach-Object { if ($_ -match '\s') { "`"$_`"" } else { $_ } }) -join ' '))
    return
}

Write-Host "Publishing GitHub Release $tag to $Repo..."
& gh @ghArgs
if ($LASTEXITCODE -ne 0) { throw "gh release create failed with exit code $LASTEXITCODE." }
Write-Host "Published Bread Clip $Version ($Channel) to https://github.com/$Repo/releases/tag/$tag"
