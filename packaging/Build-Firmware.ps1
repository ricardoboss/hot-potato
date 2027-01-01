[CmdletBinding()]
param(
	[Parameter(Mandatory)] [string] $OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReleaseArtifacts.ps1')
$root = Split-Path -Parent $PSScriptRoot
$identity = Get-ReleaseIdentity $root
$env:HOT_POTATO_BUILD_VERSION = $identity.buildVersion
$stage = Initialize-ArtifactDirectory $OutputDirectory

# The Windows SDK needs neighboring Clang DLLs; on Linux source the espup export file.
if ($PSVersionTable.PSEdition -eq 'Desktop' -or $IsWindows) {
	& (Join-Path $root 'tools/Use-EspClang.ps1')
}
elseif (!$env:LIBCLANG_PATH) {
	throw 'Source the espup export file before building firmware on Linux.'
}

Push-Location (Join-Path $root 'runtime/esp32')
try {
	$espIdfOutput = $null
	& cargo build --locked --release --message-format=json-render-diagnostics | ForEach-Object {
		$message = $_ | ConvertFrom-Json
		if ($message.reason -eq 'build-script-executed' -and $message.package_id -match '#esp-idf-sys@') {
			$espIdfOutput = $message.out_dir
		}
		if ($message.reason -eq 'compiler-message' -and $message.message.rendered) {
			Write-Host $message.message.rendered
		}
	}
	if ($LASTEXITCODE -ne 0 -or !$espIdfOutput) { throw 'ESP32 build or ESP-IDF artifact discovery failed.' }
	$firmwareMetadata = cargo metadata --format-version 1 --filter-platform xtensa-esp32-espidf --locked | ConvertFrom-Json
	if ($LASTEXITCODE -ne 0) { throw 'Could not determine ESP32 dependencies and artifact directory.' }
	$firmware = Join-Path $firmwareMetadata.target_directory 'xtensa-esp32-espidf/release'
	$espRustSysroot = (& rustc --print sysroot).Trim()
}
finally { Pop-Location }

Copy-Item -LiteralPath (Join-Path $firmware 'bootloader.bin'), (Join-Path $firmware 'hotpotato-esp32') -Destination $stage
$notices = Join-Path $stage 'THIRD-PARTY-NOTICES.txt'
& (Join-Path $PSScriptRoot 'Write-ThirdPartyNotices.ps1') -RepositoryRoot $root -Destination $notices -Scope Firmware -FirmwareMetadata $firmwareMetadata -EspIdfOutput $espIdfOutput
Copy-RustNotice $espRustSysroot (Join-Path $stage 'rust-esp32-COPYRIGHT-library.html')
Write-ArtifactManifest $stage $identity 'esp32-firmware'
