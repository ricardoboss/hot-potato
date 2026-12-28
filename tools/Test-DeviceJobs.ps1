[CmdletBinding()]
param(
	[Parameter(Mandatory)] [string] $Port,
	[Parameter(Mandatory)] [string] $Esptool,
	[string] $RestoreProject,
	[string] $HotPotato = 'hotpotato'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$hp = (Get-Command $HotPotato -ErrorAction Stop).Source
$flasher = Join-Path (Split-Path -Parent (Split-Path -Parent $hp)) 'libexec/hotpotato-flasher.exe'
$artifacts = Join-Path $root 'runtime/target/device-test-cli'
$fixture = Join-Path $root 'runtime/tests/fixtures'
$image = Join-Path $artifacts 'DeviceJobs.hpbc'
$firmware = Join-Path $artifacts 'firmware'
$null = New-Item -ItemType Directory -Force -Path $firmware

function Invoke-Checked([string] $Program, [string[]] $Arguments) {
	& $Program @Arguments
	if ($LASTEXITCODE -ne 0) { throw "$Program exited with code $LASTEXITCODE." }
}

Push-Location $root
try {
	Invoke-Checked dotnet @('run', '--file', 'tools/GenerateBindings.cs', '--', '--check')
	Invoke-Checked dotnet @(
		'build', 'src/HotPotato.Cli', '-c', 'Release', '--artifacts-path', $artifacts,
		"-p:HotPotatoTestSdk=$(Join-Path $fixture 'Test.Device.hp')"
	)
	$cli = Join-Path $artifacts 'bin/HotPotato.Cli/release/hotpotato.dll'
	Invoke-Checked dotnet @($cli, 'compile', (Join-Path $fixture 'DeviceJobs.hp'), '--output', $image)

	$previousVersion = $env:HOT_POTATO_BUILD_VERSION
	$env:HOT_POTATO_BUILD_VERSION = "$(Get-Content VERSION -Raw | ForEach-Object Trim)+device-test"
	& (Join-Path $root 'tools/Use-EspClang.ps1')
	Push-Location 'runtime/esp32'
	try {
		Invoke-Checked cargo @('build', '--locked', '--release', '--features', 'device-test')
		$metadata = cargo metadata --format-version 1 --no-deps | ConvertFrom-Json
		if ($LASTEXITCODE -ne 0) { throw 'Could not locate test firmware.' }
		$release = Join-Path $metadata.target_directory 'xtensa-esp32-espidf/release'
	}
	finally {
		Pop-Location
		$env:HOT_POTATO_BUILD_VERSION = $previousVersion
	}

	Copy-Item -LiteralPath (Join-Path $release 'bootloader.bin') -Destination $firmware
	Copy-Item -LiteralPath (Join-Path $release 'partition-table.bin') -Destination $firmware
	Invoke-Checked $Esptool @(
		'--chip', 'esp32', 'elf2image', '--flash-mode', 'dio', '--flash-size', '2MB', '--flash-freq', '40m',
		'--output', (Join-Path $firmware 'hotpotato-esp32.bin'), (Join-Path $release 'hotpotato-esp32')
	)

	try {
		Invoke-Checked $flasher @('flash', $Port, $firmware)
		Start-Sleep -Seconds 3
		Invoke-Checked dotnet @($cli, 'upload', $image, '--port', $Port, '--trace-protocol')
		Start-Sleep -Seconds 2

		function Read-Counter([string] $Name) {
			$value = dotnet $cli invoke "Application.$Name" --port $Port
			if ($LASTEXITCODE -ne 0) { throw "Could not read $Name." }
			return [int]$value
		}

		$ticks = Read-Counter 'Ticks'
		$completed = Read-Counter 'Completed'
		$latest = Read-Counter 'Latest'
		$length = Read-Counter 'Length'
		$rejected = Read-Counter 'Rejected'
		if ($ticks -lt 50 -or $completed -lt 3 -or $ticks -lt $completed * 3 -or
			$latest -ne 41 -or $length -ne 2 -or $rejected -ne 0) {
			throw "Unexpected device results: ticks=$ticks completed=$completed latest=$latest length=$length rejected=$rejected."
		}

		Write-Host "Device test passed: ticks=$ticks completed=$completed latest=$latest length=$length rejected=$rejected."
	}
	finally {
		# Never leave test-only bindings resident on the board.
		Invoke-Checked $hp @('device', 'setup', '--port', $Port, '--yes')
		if ($RestoreProject) {
			Start-Sleep -Seconds 3
			Invoke-Checked $hp @('upload', $RestoreProject, '--port', $Port)
		}
	}
}
finally {
	Pop-Location
}
