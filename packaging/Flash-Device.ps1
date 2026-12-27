[CmdletBinding(SupportsShouldProcess, ConfirmImpact='High')]
param(
	[Parameter(Mandatory)]
	[string] $Port
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$target = Join-Path $root 'targets/esp32'
$tool = Join-Path $root 'vendor/esptool/esptool.exe'
if ($PSCmdlet.ShouldProcess($Port, 'Replace classic ESP32 firmware (back up existing firmware first)')) {
	& $tool --chip esp32 --port $Port flash-id
	if ($LASTEXITCODE -ne 0) { throw 'Device identification failed.' }
	& $tool --chip esp32 --port $Port --baud 460800 write-flash --flash-mode dio --flash-size 2MB --flash-freq 40m 0x1000 (Join-Path $target 'bootloader.bin') 0x8000 (Join-Path $target 'partition-table.bin') 0x10000 (Join-Path $target 'hotpotato-esp32.bin')
	if ($LASTEXITCODE -ne 0) { throw 'Firmware installation failed.' }
}
