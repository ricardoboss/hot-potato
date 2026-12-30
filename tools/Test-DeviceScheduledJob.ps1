[CmdletBinding()]
param(
	[Parameter(Mandatory)] [string] $Port,
	[string] $HotPotato = 'hotpotato'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$hp = (Get-Command $HotPotato -CommandType Application | Select-Object -First 1).Source
$source = Join-Path $root 'examples/device/ScheduledJob.hp'

function Invoke-Checked([string[]] $Arguments) {
	& $hp @Arguments
	if ($LASTEXITCODE -ne 0) { throw "Hot Potato exited with code $LASTEXITCODE." }
}

function Read-Counter([string] $Name) {
	return [long](Invoke-Checked @('invoke', "ScheduledJob.$Name", '--port', $Port))
}

function Read-Utc {
	$status = (Invoke-Checked @('device', 'time', 'status', '--port', $Port) | Out-String)
	$match = [regex]::Match($status, 'UTC Unix milliseconds: (\d+)')
	if (!$match.Success) { throw "Device time is not valid: $status" }
	return [long]$match.Groups[1].Value
}

function Verify-Scheduled([long] $Deadline, [long] $Previous, [string[]] $Submit) {
	if ((Invoke-Checked (@('invoke') + $Submit + @('--port', $Port))) -ne 'true') {
		throw 'Scheduled job rejected.'
	}
	Start-Sleep -Seconds 1
	if ((Read-Utc) -ge $Deadline) { throw 'Test did not sample before the deadline.' }
	if ((Read-Counter 'Completed') -ne $Previous) { throw 'Job ran before its deadline.' }
	$timeout = [DateTime]::UtcNow.AddSeconds(15)
	do {
		Start-Sleep -Milliseconds 250
		if ((Read-Counter 'Completed') -gt $Previous) {
			$completedAt = Read-Counter 'CompletedAt'
			if ($completedAt -lt $Deadline) { throw 'Completion preceded the UTC deadline.' }
			Write-Output "Scheduled completion $($completedAt - $Deadline) ms after UTC deadline."
			return
		}
	} while ([DateTime]::UtcNow -lt $timeout)
	throw 'Scheduled job did not complete.'
}

Invoke-Checked @('upload', $source, '--target', 'lilygo-t5-v2-4-q299-a', '--port', $Port, '--restart')
$deadline = (Read-Utc) + 6000
Verify-Scheduled $deadline 0 @('ScheduledJob.SubmitUtc', $deadline.ToString())
$deadline = ([long][Math]::Ceiling(((Read-Utc) + 6000) / 1000.0)) * 1000
$date = [DateTimeOffset]::FromUnixTimeMilliseconds($deadline).UtcDateTime
Verify-Scheduled $deadline 1 @(
	'ScheduledJob.SubmitDate', $date.Year.ToString(), $date.Month.ToString(), $date.Day.ToString(),
	$date.Hour.ToString(), $date.Minute.ToString(), $date.Second.ToString()
)
