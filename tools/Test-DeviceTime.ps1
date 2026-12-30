[CmdletBinding()]
param(
	[Parameter(Mandatory)] [string] $Port,
	[string] $HotPotato = 'hotpotato',
	[string] $RestoreSource
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$hp = (Get-Command $HotPotato -CommandType Application | Select-Object -First 1).Source
$source = Join-Path $root 'examples/device/Time.hp'
$target = 'lilygo-t5-v2-4-q299-a'
$originalServer = $null
$restoreNeeded = $false
$uploaded = $false

function Invoke-Checked([string[]] $Arguments) {
	& $hp @Arguments
	if ($LASTEXITCODE -ne 0) { throw "Hot Potato exited with code $LASTEXITCODE." }
}

function Read-Status {
	return (Invoke-Checked @('device', 'time', 'status', '--port', $Port) | Out-String).Trim()
}

function Wait-Synchronized {
	$deadline = [DateTime]::UtcNow.AddSeconds(60)
	do {
		$status = Read-Status
		if ($status -match 'UTC Unix milliseconds: (\d+) \(NTP\); NTP ([^:]+): synchronized') {
			return $status
		}
		Start-Sleep -Seconds 1
	} while ([DateTime]::UtcNow -lt $deadline)
	throw "NTP did not synchronize: $status"
}

function Read-Time {
	return [long](Invoke-Checked @('invoke', 'UtcMilliseconds', '--port', $Port))
}

try {
	$status = Wait-Synchronized
	$originalServer = [regex]::Match($status, 'NTP ([^:]+): synchronized').Groups[1].Value
	Write-Output $status
	Invoke-Checked @('upload', $source, '--target', $target, '--port', $Port, '--restart')
	$uploaded = $true
	$valid = Invoke-Checked @('invoke', 'HasTime', '--port', $Port)
	if ($valid -ne 'true') { throw 'SDK returned an unavailable clock after NTP synchronized.' }
	$start = Read-Time
	$skew = [Math]::Abs([DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() - $start)
	if ($skew -gt 5000) { throw "Clock differs from host UTC by $skew ms." }
	$hour = [int](Invoke-Checked @('invoke', 'LocalHour', '60', '--port', $Port))
	$expected = [DateTimeOffset]::FromUnixTimeMilliseconds($start).ToOffset([TimeSpan]::FromHours(1)).Hour
	if ($hour -ne $expected) { throw "Incorrect UTC+1 local hour: $hour (expected $expected)." }
	Write-Output "SDK UTC is within $skew ms of host; UTC+1 hour $hour."
	$restoreNeeded = $true
	Invoke-Checked @('device', 'time', 'configure', 'not-an-ntp-server.invalid', '--port', $Port)
	Start-Sleep -Seconds 2
	$status = Read-Status
	if ($status -notmatch 'UTC Unix milliseconds: \d+ \(RTC\);') { throw "RTC holdover unavailable: $status" }
	$next = Read-Time
	if ($next -le $start) { throw 'RTC time did not advance while NTP was unavailable.' }
	Write-Output "RTC holdover advanced $($next - $start) ms with no reachable NTP server."
	Invoke-Checked @('device', 'time', 'configure', $originalServer, '--port', $Port)
	$restoreNeeded = $false
	Write-Output (Wait-Synchronized)
}
finally {
	if ($restoreNeeded -and $originalServer) {
		Invoke-Checked @('device', 'time', 'configure', $originalServer, '--port', $Port)
	}
	if ($uploaded -and $RestoreSource) {
		Invoke-Checked @('upload', $RestoreSource, '--target', $target, '--port', $Port, '--restart')
	}
}
