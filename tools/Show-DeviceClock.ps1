[CmdletBinding()]
param(
	[Parameter(Mandatory)] [string] $Port,
	[string] $HotPotato = 'hotpotato'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$hp = (Get-Command $HotPotato -CommandType Application | Select-Object -First 1).Source
& $hp upload (Join-Path $root 'examples/device/ClockDisplay.hp') --target lilygo-t5-v2-4-q299-a --port $Port --restart
if ($LASTEXITCODE -ne 0) { throw 'Clock display upload failed.' }
