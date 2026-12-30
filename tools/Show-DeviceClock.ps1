[CmdletBinding()]
param(
	[Parameter(Mandatory)] [string] $Port,
	[string] $HotPotato = 'hotpotato'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$hp = (Get-Command $HotPotato -CommandType Application | Select-Object -First 1).Source
$status = (& $hp device time status --port $Port | Out-String).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Could not query the configured NTP server.' }
$match = [regex]::Match($status, '; NTP ([A-Za-z0-9.-]{1,253}):')
if (!$match.Success) { throw "Unrecognized clock status: $status" }
$server = $match.Groups[1].Value
$source = [IO.File]::ReadAllText((Join-Path $root 'examples/device/ClockDisplay.hp'))
$directory = [IO.Directory]::CreateTempSubdirectory('hp-clock-display-').FullName
$file = Join-Path $directory 'ClockDisplay.hp'
try {
	[IO.File]::WriteAllText($file, $source.Replace('"pool.ntp.org"', ('"' + $server + '"')))
	& $hp upload $file --target lilygo-t5-v2-4-q299-a --port $Port --restart
	if ($LASTEXITCODE -ne 0) { throw 'Clock display upload failed.' }
	Write-Output "Clock display: UTC+1, NTP $server (device configuration at upload)."
}
finally {
	if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
	Remove-Item -LiteralPath $directory
}
