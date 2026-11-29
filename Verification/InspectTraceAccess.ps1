#requires -Version 7.2
# Read-only security diagnostic; the native probe creates and stops only its own trace.
[CmdletBinding()]
param(
    [string]$OutputDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) ('gameplay-validation\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-trace-access'))
)
$ErrorActionPreference = 'Stop'
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Use a new diagnostic directory.' }
[void][IO.Directory]::CreateDirectory($OutputDirectory)
$exitCode = 0
Start-Transcript -LiteralPath (Join-Path $OutputDirectory 'console.txt') | Out-Null
try {
    $principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
    $elevated = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    $gameProcesses = @(Get-Process | Where-Object ProcessName -in 'FC27','EADesktop','EAAntiCheat.GameServiceLauncher' | Select-Object ProcessName, Id)
    @{ Elevated = $elevated; TimeUtc = [DateTimeOffset]::UtcNow.ToString('O'); GameProcesses = $gameProcesses } |
        ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'context.json')
    Write-Host "Administrator token: $elevated. Running game-related processes: $($gameProcesses.Count)."
    if ($gameProcesses.Count) {
        $remaining = ($gameProcesses | ForEach-Object { "$($_.ProcessName) (PID $($_.Id))" }) -join ', '
        throw "Close EA FC and the EA app completely, then rerun this check. Still running: $remaining. No ETW probe started."
    }
    & "$env:SystemRoot\System32\whoami.exe" /groups | Set-Content -LiteralPath (Join-Path $OutputDirectory 'token-groups.txt')
    & "$env:SystemRoot\System32\whoami.exe" /priv | Set-Content -LiteralPath (Join-Path $OutputDirectory 'token-privileges.txt')
    Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class ReplayEtwSecurityRead {
    [DllImport("advapi32.dll", ExactSpelling = true)]
    public static extern uint EventAccessQuery(ref Guid id, byte[] buffer, ref uint size);
}
'@
    # An unregistered GUID queries ETW's default controller/provider permissions.
    # No EventAccessControl/EventAccessRemove or registry writes are performed.
    $traceId = [Guid]::NewGuid()
    $traceSize = [uint32]0
    $traceCode = [ReplayEtwSecurityRead]::EventAccessQuery([ref]$traceId, $null, [ref]$traceSize)
    $descriptor = $null
    if ($traceCode -in 0,234 -and $traceSize -gt 0) {
        $traceBytes = [byte[]]::new($traceSize)
        $traceCode = [ReplayEtwSecurityRead]::EventAccessQuery([ref]$traceId, $traceBytes, [ref]$traceSize)
        if ($traceCode -eq 0) {
            $traceSd = [Security.AccessControl.RawSecurityDescriptor]::new($traceBytes, 0)
            $descriptor = $traceSd.GetSddlForm([Security.AccessControl.AccessControlSections]::All)
        }
    }
    @{ Guid = $traceId; Code = $traceCode; Sddl = $descriptor } | ConvertTo-Json |
        Set-Content -LiteralPath (Join-Path $OutputDirectory 'default-etw-permissions.json')
    Write-Host "Default ETW permission query: code $traceCode."
    Add-Type -Path (Join-Path $PSScriptRoot 'TraceStartupProbe.cs')
    $probe = [InstantReplay.Verification.TraceStartupProbe]::Run()
    $probe | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'trace-probe.json')
    foreach ($result in $probe) { Write-Host "$($result.Stage): $($result.Message) (code $($result.Code))." }
    if ($traceCode -ne 0 -or @($probe | Where-Object { $_.Code -ne 0 -and $_.Stage -notlike '*denial tolerated*' }).Count) {
        $exitCode = 1
        Write-Host 'Trace access remains blocked; diagnostic evidence saved.'
    }
}
catch {
    $exitCode = 1
    $_ | Out-String | Set-Content -LiteralPath (Join-Path $OutputDirectory 'failure.txt')
    Write-Host "Diagnostic failed: $($_.Exception.Message)"
}
finally {
    Write-Host "Evidence: $OutputDirectory"
    Stop-Transcript | Out-Null
}
exit $exitCode
