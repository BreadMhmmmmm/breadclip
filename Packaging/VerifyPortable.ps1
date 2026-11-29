#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][string]$PackageDirectory, [switch]$PublicRelease)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($PackageDirectory).TrimEnd('\', '/')
$manifest = Get-Content -LiteralPath (Join-Path $root 'manifest.json') -Raw | ConvertFrom-Json
$exe = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $root 'Bread Clip.exe'))
if ($manifest.version -ne $exe.ProductVersion) { throw 'Release version does not match the application.' }
$release = [Version]($manifest.version.Split('-')[0])
$updateVersion = [Version]::new($release.Major, $release.Minor, [Math]::Max(0, $release.Build), [Math]::Max(0, $release.Revision))
$assembly = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $root 'InstantReplay.Tray.dll'))
if ($exe.FileVersion -ne $updateVersion.ToString() -or $assembly.Version -ne $updateVersion) {
    throw 'Update version must match the numeric executable and assembly versions.'
}
if (-not $manifest.selfContained -or $manifest.minimumWindowsBuild -ne 22621 -or -not $manifest.files.Count) { throw 'Invalid release manifest.' }
$listed = @{}
foreach ($entry in $manifest.files) {
    if ([IO.Path]::IsPathRooted($entry.path) -or $entry.path -match '(^|[\\/])\.\.?([\\/]|$)|:') { throw 'Unsafe manifest path.' }
    $file = [IO.Path]::GetFullPath((Join-Path $root $entry.path))
    if (-not $file.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase) -or $listed.ContainsKey($file)) { throw 'Unsafe or duplicate manifest entry.' }
    $listed[$file] = $true
    $item = Get-Item -LiteralPath $file
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Release payload contains a link.' }
    if ($item.Length -ne $entry.bytes -or (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $entry.sha256) { throw "Payload mismatch: $($entry.path)" }
}
foreach ($item in Get-ChildItem -LiteralPath $root -Recurse -Force) {
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Release payload contains a link.' }
    if ($item.PSIsContainer) { continue }
    if ($item.Name -eq 'manifest.json' -and $item.DirectoryName -eq $root) { continue }
    if (-not $listed.ContainsKey($item.FullName)) { throw "Unlisted release file: $($item.Name)" }
    $builtInSound = $item.FullName -in @('Fart.wav', 'Boing.wav', 'Pop.wav' | ForEach-Object { Join-Path $root ('Assets\Sounds\' + $_) })
    if ($item.Name -in @('settings.json', 'setup.json', 'appearance.json', 'recorder.jsonl') -or
        ($item.Extension -in @('.mp4', '.m4a', '.wav', '.mp3', '.dmp', '.pfx', '.key', '.pdb') -and -not $builtInSound)) { throw 'Private/test material in release.' }
}
foreach ($required in @('Bread Clip.exe', 'InstantReplay.Tray.dll', 'InstantReplay.Core.dll', 'coreclr.dll', 'hostfxr.dll',
    'System.Windows.Forms.dll', 'Telemetry/PresentMon-2.6.0-x64.exe', 'Telemetry/PresentMon-LICENSE.txt', 'Fonts/LICENSE-Inter.txt', 'THIRD-PARTY-NOTICES.txt', 'README.txt', 'DISTRIBUTION.md')) {
    if (-not $listed.ContainsKey([IO.Path]::GetFullPath((Join-Path $root $required)))) { throw "Missing release file: $required" }
}
Write-Host "PASS $($listed.Count) release files, hashes, paths and private-data exclusions."
if ($PublicRelease) {
    if ($manifest.version -match 'preview' -or $manifest.channel -notin @('public', 'stable')) { throw 'Public release requires a stable version and completed release gates in DISTRIBUTION.md.' }
    foreach ($name in @('Bread Clip.exe', 'InstantReplay.Tray.dll', 'InstantReplay.Core.dll')) {
        if ((Get-AuthenticodeSignature -LiteralPath (Join-Path $root $name)).Status -ne 'Valid') { throw "Public release requires valid publisher signing: $name" }
    }
}
