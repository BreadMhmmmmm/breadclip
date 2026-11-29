#requires -Version 7.2
# Pure event tracking checks. No capture, processes, dumps, or ETW.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ObserveEncoderWait.ps1')
$state = @{ Pending = @{}; Completed = @{} }
$origin = [DateTimeOffset]::Parse('2026-10-23T00:00:00Z')
function Event([string]$Name, $Segment, [DateTimeOffset]$Time, [hashtable]$Timing = @{}) {
    $data = if ($Name -like 'encoder_trial_*') { @{ trial = $Segment } } else { @{ segment = $Segment } }
    foreach ($field in $Timing.Keys) { $data[$field] = $Timing[$field] }
    return @{ time = $Time; name = $Name; data = $data } | ConvertTo-Json -Compress
}
Register-EncoderProgress $state (Event 'segment_closing' 7 $origin)
if (Get-OverdueEncode $state $origin.AddMilliseconds(999)) { throw 'Early snapshot trigger.' }
if ((Get-OverdueEncode $state $origin.AddSeconds(1)).Index -ne 7) { throw 'Missing one-second trigger.' }
Register-EncoderProgress $state (Event 'segment_closing' 7 $origin.AddMilliseconds(900))
if ((Get-OverdueEncode $state $origin.AddSeconds(1)).Index -ne 7) { throw 'Duplicate close reset the deadline.' }
Register-EncoderProgress $state (Event 'segment_written' 7 $origin.AddSeconds(2))
if (Get-OverdueEncode $state $origin.AddSeconds(3)) { throw 'Completed segment triggered a dump.' }
Register-EncoderProgress $state (Event 'segment_closing' 7 $origin)
if ($state.Pending.Count) { throw 'Late close reopened a completed segment.' }
foreach ($line in @('not json', '{}', '{"name":"segment_closing","data":{"segment":0}}',
    (Event 'segment_closing' -1 $origin), (Event 'segment_closing' 'invalid' $origin),
    (Event 'other_event' 8 $origin))) { Register-EncoderProgress $state $line }
if ($state.Pending.Count) { throw 'Malformed or unrelated event triggered a pending close.' }
Register-EncoderProgress $state (Event 'segment_closing' 8 $origin.AddSeconds(1))
Register-EncoderProgress $state (Event 'segment_closing' 9 $origin)
if ((Get-OverdueEncode $state $origin.AddSeconds(3)).Index -ne 9) { throw 'Did not select oldest pending segment.' }
if (Get-OverdueEncode $state $origin.AddSeconds(-1)) { throw 'Future close triggered a snapshot.' }
Register-EncoderProgress $state (Event 'segment_written' 9 $origin.AddSeconds(4))
if ((Get-OverdueEncode $state $origin.AddSeconds(5)).Index -ne 8) { throw 'One completion removed a different pending segment.' }

$state = @{ Pending = @{}; Completed = @{} }
Register-EncoderProgress $state (Event 'encoder_trial_started' 0 $origin)
if (Get-OverdueEncode $state $origin.AddMilliseconds(1999)) { throw 'Trial used the live-close threshold.' }
if ((Get-OverdueEncode $state $origin.AddSeconds(2)).Key -ne 'trial/0') { throw 'Missing two-second trial trigger.' }
Register-EncoderProgress $state (Event 'encoder_trial_started' 0 $origin.AddSeconds(1))
if ((Get-OverdueEncode $state $origin.AddSeconds(2)).Key -ne 'trial/0') { throw 'Duplicate trial reset its deadline.' }
Register-EncoderProgress $state (Event 'segment_closing' 0 $origin)
Register-EncoderProgress $state (Event 'encoder_trial_completed' 0 $origin.AddSeconds(3))
if ($state.Pending.Count -ne 1 -or -not $state.Pending.ContainsKey('segment/0')) {
    throw 'A trial completion removed a live segment with the same index.'
}
Register-EncoderProgress $state (Event 'encoder_trial_started' 0 $origin)
if ($state.Pending.ContainsKey('trial/0')) { throw 'Stale trial start reopened a completed operation.' }
Register-EncoderProgress $state '{"time":"2026-10-23T00:00:00Z","name":"encoder_trial_started","data":{"segment":1}}'
Register-EncoderProgress $state (Event 'encoder_trial_started' -1 $origin)
if ($state.Pending.Count -ne 1) { throw 'Invalid trial metadata triggered a pending operation.' }
Register-EncoderProgress $state (Event 'segment_written' 0 $origin.AddSeconds(3))
if (Get-OverdueEncode $state $origin.AddSeconds(5)) { throw 'Completed work still triggered a snapshot.' }
$state = @{ Pending = @{}; Completed = @{} }
# Both lines can be drained in one poll after a scheduling or log-delivery delay.
Register-EncoderProgress $state (Event 'segment_closing' 17 $origin)
Register-EncoderProgress $state (Event 'segment_written' 17 $origin.AddSeconds(5))
if (Get-OverdueEncode $state $origin.AddSeconds(6)) { throw 'Completed work should not trigger a late snapshot.' }
$observation = Get-EncoderObservation $state $null $false
if ($observation.Status -ne 'SlowEncodeCompletedWithoutSnapshot' -or $observation.Operation.data.segment -ne 17) {
    throw 'A completed five-second wait was reported as no slow encoding.'
}
Register-EncoderProgress $state (Event 'segment_written' 17 $origin.AddMilliseconds(10))
if ((Get-EncoderObservation $state $null $false).Status -ne 'SlowEncodeCompletedWithoutSnapshot') {
    throw 'A duplicate completion erased an observed wait.'
}

foreach ($kind in @('segment', 'trial')) {
    $startName = if ($kind -eq 'trial') { 'encoder_trial_started' } else { 'segment_closing' }
    $endName = if ($kind -eq 'trial') { 'encoder_trial_completed' } else { 'segment_written' }
    $field = if ($kind -eq 'trial') { 'finalizationMs' } else { 'encoderFinalizationMs' }
    $threshold = if ($kind -eq 'trial') { 2 } else { 1 }
    foreach ($offset in @(-0.001, 0.0)) {
        $state = @{ Pending = @{}; Completed = @{} }
        Register-EncoderProgress $state (Event $startName 18 $origin)
        Register-EncoderProgress $state (Event $endName 18 $origin.AddSeconds($threshold + $offset))
        $expected = if ($offset -lt 0) { 'NoSnapshotTriggered' } else { 'SlowEncodeCompletedWithoutSnapshot' }
        if ((Get-EncoderObservation $state $null $false).Status -ne $expected) {
            throw "$kind completed-wait threshold is incorrect."
        }
        $state = @{ Pending = @{}; Completed = @{} }
        Register-EncoderProgress $state (Event $endName 18 $origin @{ $field = ($threshold + $offset) * 1000 })
        if ((Get-EncoderObservation $state $null $false).Status -ne $expected) {
            throw "$kind native-stage threshold is incorrect when no start event was observed."
        }
    }
    $state = @{ Pending = @{}; Completed = @{} }
    Register-EncoderProgress $state (Event $startName 19 $origin.AddSeconds(10))
    Register-EncoderProgress $state (Event $endName 19 $origin.AddSeconds(5) @{ $field = 5000 })
    if ((Get-EncoderObservation $state $null $false).Status -ne 'SlowEncodeCompletedWithoutSnapshot') {
        throw 'A backwards wall clock hid a measured native wait.'
    }
    foreach ($invalid in @($null, -1, 'NaN', 'Infinity', 'invalid')) {
        $state = @{ Pending = @{}; Completed = @{} }
        Register-EncoderProgress $state (Event $endName 20 $origin @{ $field = $invalid })
        if ((Get-EncoderObservation $state $null $false).Status -ne 'NoSnapshotTriggered') {
            throw 'Invalid native timing triggered slow-completion classification.'
        }
    }
}
if ((Get-EncoderObservation $state @{ operation = 'trial/20' } $false).Status -ne 'EncoderWaitSnapshot' -or
    (Get-EncoderObservation $state @{ operation = $null } $true).Status -ne 'SnapshotPreflight') {
    throw 'Real-snapshot and preflight result classification changed.'
}
Write-Host 'PASS encoder wait tracking and results: live/trial thresholds, independent keys, duplicate/stale events, malformed input, clock order, oldest pending selection, completed slow waits, native timing fallback, and snapshot/preflight classification.'
