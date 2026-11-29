#requires -Version 7.2
# Executes only the ownership guard with mocked Storage cmdlets. No disk operations.
$ErrorActionPreference = 'Stop'
$tokens = $null
$parseErrors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $PSScriptRoot 'TestNativeDiskFull.ps1'), [ref]$tokens, [ref]$parseErrors)
if ($parseErrors.Count) { throw ($parseErrors.Message -join '; ') }
$guard = $ast.Find({ param($node)
    $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Assert-OwnedDisk'
}, $true)
if ($null -eq $guard) { throw 'Disk ownership guard missing.' }
Set-Item -Path function:Assert-OwnedDisk -Value $guard.Body.GetScriptBlock()

$imagePath = Join-Path $PSScriptRoot 'mock-owned-image.vhd'
$diskSize = 64MB
function Get-DiskImage {
    [CmdletBinding()] param([string]$ImagePath)
    return $script:mockImage
}
function Get-Disk {
    [CmdletBinding()] param([Parameter(ValueFromPipeline)]$InputObject)
    process { $script:mockDisks }
}

$cases = @(
    @{ Name = 'owned virtual disk accepted'; Reject = $false },
    @{ Name = 'Windows formatted virtual bus accepted'; Disk = @{ BusType = 'File Backed Virtual' }; Reject = $false },
    @{ Name = 'boot disk rejected'; Disk = @{ IsBoot = $true } },
    @{ Name = 'system disk rejected'; Disk = @{ IsSystem = $true } },
    @{ Name = 'physical disk rejected'; Disk = @{ BusType = 17 } },
    @{ Name = 'formatted physical bus rejected'; Disk = @{ BusType = 'NVMe' } },
    @{ Name = 'unknown bus rejected'; Disk = @{ BusType = 'Unknown' } },
    @{ Name = 'wrong size rejected'; Disk = @{ Size = 1TB } },
    @{ Name = 'different image rejected'; Image = @{ ImagePath = (Join-Path $PSScriptRoot 'other.vhd') } },
    @{ Name = 'detached image rejected'; Image = @{ Attached = $false } },
    @{ Name = 'missing disk rejected'; Count = 0 },
    @{ Name = 'ambiguous disk rejected'; Count = 2 }
)
foreach ($case in $cases) {
    $image = @{ ImagePath = $imagePath; Attached = $true }
    $disk = @{ Number = 99; Size = $diskSize; BusType = 15; IsBoot = $false; IsSystem = $false }
    if ($case.Image) { foreach ($key in $case.Image.Keys) { $image[$key] = $case.Image[$key] } }
    if ($case.Disk) { foreach ($key in $case.Disk.Keys) { $disk[$key] = $case.Disk[$key] } }
    $script:mockImage = [pscustomobject]$image
    $count = if ($case.ContainsKey('Count')) { $case.Count } else { 1 }
    $script:mockDisks = @(for ($index = 0; $index -lt $count; $index++) { [pscustomobject]$disk })
    $rejected = $false
    try { [void](Assert-OwnedDisk) }
    catch {
        if ($_.Exception.Message -notlike '*refusing disk operations*') { throw }
        $rejected = $true
    }
    $shouldReject = if ($case.ContainsKey('Reject')) { $case.Reject } else { $true }
    if ($rejected -ne $shouldReject) { throw "FAIL $($case.Name)" }
    Write-Host "PASS $($case.Name)"
}
Write-Host "$($cases.Count)/$($cases.Count) disk-ownership guard checks passed; no native disk changes."
