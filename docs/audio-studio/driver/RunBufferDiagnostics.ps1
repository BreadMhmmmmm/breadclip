param(
    [Parameter(Mandatory)][string]$CertificatePath,
    [Parameter(Mandatory)][string]$DeviceInstanceId
)

$ErrorActionPreference = 'Stop'
if ((Get-CimInstance Win32_ComputerSystem).Model -ne 'VirtualBox' -or
    (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion').EditionID -ne 'EnterpriseEval') {
    throw 'Use the isolated VirtualBox Windows Enterprise evaluation guest.'
}
if ((bcdedit /enum '{current}' | Out-String) -notmatch 'testsigning\s+Yes') {
    throw 'Guest test signing is required.'
}

function Invoke-Checked([string]$Tool, [string[]]$Arguments) {
    & $Tool @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Tool exited with $LASTEXITCODE." }
}

$kit = Get-PSDrive -PSProvider FileSystem | ForEach-Object {
    Join-Path $_.Root 'Program Files\Windows Kits\10\bin\10.0.28000.0'
} | Where-Object { Test-Path (Join-Path $_ 'x64\signtool.exe') } | Select-Object -First 1
if (!$kit) { throw 'The EWDK disc is unavailable.' }

$hardwareIds = (Get-PnpDeviceProperty -InstanceId $DeviceInstanceId -KeyName 'DEVPKEY_Device_HardwareIds').Data
if ($DeviceInstanceId -notmatch '^ROOT\\DEVGEN\\\{[0-9A-F-]+\}$' -or $hardwareIds -notcontains 'ROOT\BreadClipLabCable') {
    throw 'Expected the DevGen instance for ROOT\BreadClipLabCable.'
}

$work = 'C:\BreadClipBufferDiagnostics'
$driver = Join-Path $work 'Driver'
$verifier = 'C:\BreadClipVerifierWindowsNames\BufferChecks.exe'
$cert = Get-PfxCertificate -FilePath $CertificatePath
if (!(Test-Path "Cert:\CurrentUser\My\$($cert.Thumbprint)")) { throw 'The current guest user lacks the lab signing certificate.' }
if (!(Test-Path $verifier)) { throw 'The existing guest verifier is unavailable.' }
if (Test-Path $work) { throw "Previous diagnostics are in $work. Preserve them before running again." }

New-Item $driver -ItemType Directory | Out-Null
Copy-Item (Join-Path $PSScriptRoot 'Driver\*') $driver
Get-ChildItem $driver -File | ForEach-Object { $_.IsReadOnly = $false }
$sys = Join-Path $driver 'SimpleAudioSample.sys'
$cat = Join-Path $driver 'simpleaudiosample.cat'
$sign = Join-Path $kit 'x64\signtool.exe'
Invoke-Checked $sign @('sign','/fd','SHA256','/sha1',$cert.Thumbprint,'/ph',$sys)
Invoke-Checked (Join-Path $kit 'x86\Inf2Cat.exe') @("/driver:$driver",'/os:10_GE_X64','/uselocaltime')
Invoke-Checked $sign @('sign','/fd','SHA256','/sha1',$cert.Thumbprint,$cat)

Copy-Item (Join-Path $PSScriptRoot 'BufferChecks.dll') (Join-Path (Split-Path $verifier) 'BufferChecks.dll') -Force
$before = @(Invoke-Checked $verifier @('audio-studio-cable','defaults'))
if ($before.Count -ne 6) { throw 'Expected six default roles.' }
$before | Set-Content (Join-Path $work 'defaults-before.txt')
Invoke-Checked 'pnputil.exe' @('/add-driver',(Join-Path $driver 'SimpleAudioSample.inf'),'/install')
$device = @(Get-PnpDevice -PresentOnly -InstanceId $DeviceInstanceId)
if ($device.Count -ne 1 -or $device[0].Status -ne 'OK' -or $device[0].FriendlyName -ne 'Bread Clip Lab Cable') { throw 'Expected one working lab device.' }
$version = (Get-PnpDeviceProperty -InstanceId $device[0].InstanceId -KeyName 'DEVPKEY_Device_DriverVersion').Data
if ($version -ne '23.59.59.2') { throw "Unexpected active lab driver version $version." }
for ($attempt = 0; $attempt -lt 15; $attempt++) {
    $lines = @(Invoke-Checked $verifier @('audio-studio-cable','list'))
    $render = @($lines | Where-Object { $_ -match '^Render: ".+"$' })
    $capture = @($lines | Where-Object { $_ -match '^Capture: ".+"$' })
    if ($render.Count -eq 1 -and $capture.Count -eq 1) { break }
    if ($attempt -lt 14) { Start-Sleep -Seconds 2 }
}
if ($render.Count -ne 1 -or $capture.Count -ne 1) { throw 'Expected one active lab endpoint pair after installation.' }

$after = @(Invoke-Checked $verifier @('audio-studio-cable','defaults'))
$after | Set-Content (Join-Path $work 'defaults-after.txt')
if (Compare-Object $before $after) { throw 'Default role IDs changed.' }

$debugger = Join-Path $PSScriptRoot 'dbgviewcli64.exe'
$debugLog = Join-Path $work 'kernel.log'
$trials = Join-Path $work 'trials.log'
$collector = Start-Process $debugger -WindowStyle Hidden -PassThru -ArgumentList @(
    '--kernel','--no-win32','--filter','BreadClipCable:*','--clock-ms',
    '--duration','90','--log',$debugLog)
try {
    Start-Sleep -Seconds 2
    if ($collector.HasExited) { throw 'DebugView exited before the trials. Check guest setup and license acceptance.' }
    for ($i = 1; $i -le 8; $i++) {
        "Trial $i started $([DateTimeOffset]::UtcNow.ToString('O'))" | Tee-Object $trials -Append
        $stdout = Join-Path $work "trial-$i.out"
        $stderr = Join-Path $work "trial-$i.err"
        $trial = Start-Process $verifier -WindowStyle Hidden -PassThru -Wait -ArgumentList @(
            'audio-studio-cable', ($render[0] -replace '^Render: '), ($capture[0] -replace '^Capture: ')
        ) -RedirectStandardOutput $stdout -RedirectStandardError $stderr
        Get-Content $stdout, $stderr | Tee-Object $trials -Append
        "Exit code: $($trial.ExitCode)" | Tee-Object $trials -Append
    }
} finally {
    if (!$collector.HasExited) {
        & $debugger --stop
        if (!$collector.WaitForExit(10000)) { throw 'DebugView did not exit and flush its log.' }
    }
}
if (!(Test-Path $debugLog) -or !(Select-String -Path $debugLog -SimpleMatch 'BreadClipCable:' -Quiet)) {
    throw 'No cable counter lines were captured.'
}
Get-Content $debugLog
