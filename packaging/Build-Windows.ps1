[CmdletBinding()]
param(
	[string] $OutputDirectory,
	[string] $HostArtifacts,
	[string] $FirmwareArtifacts
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReleaseArtifacts.ps1')
$root = Split-Path -Parent $PSScriptRoot
$identity = Get-ReleaseIdentity $root
$Version = $identity.version
$buildVersion = $identity.buildVersion
$revision = $identity.sourceRevision
if (!$OutputDirectory) { $OutputDirectory = Join-Path $root 'dist' }
$output = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($OutputDirectory))
$cache = Join-Path $output 'cache'
$work = Join-Path $output ('stage-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Force -Path $work
if (!$HostArtifacts) {
	$HostArtifacts = Join-Path $work 'host'
	& (Join-Path $PSScriptRoot 'Build-WindowsHost.ps1') -OutputDirectory $HostArtifacts
}
if (!$FirmwareArtifacts) {
	$FirmwareArtifacts = Join-Path $work 'firmware'
	& (Join-Path $PSScriptRoot 'Build-Firmware.ps1') -OutputDirectory $FirmwareArtifacts
}
$HostArtifacts = Confirm-ArtifactManifest $HostArtifacts $identity 'windows-host'
$FirmwareArtifacts = Confirm-ArtifactManifest $FirmwareArtifacts $identity 'esp32-firmware'

$stage = Join-Path $work 'bundle'
$null = New-Item -ItemType Directory -Path $stage
Copy-Item -LiteralPath (Join-Path $HostArtifacts 'Install.ps1'), (Join-Path $HostArtifacts 'payload') -Destination $stage -Recurse
$payload = Join-Path $stage 'payload'
$libexec = Join-Path $payload 'libexec'
$target = Join-Path $payload 'targets/esp32'
$rustNotices = Join-Path $payload 'licenses'
Copy-Item -LiteralPath (Join-Path $FirmwareArtifacts 'THIRD-PARTY-NOTICES.txt') -Destination (Join-Path $rustNotices 'esp32-THIRD-PARTY-NOTICES.txt')
Copy-Item -LiteralPath (Join-Path $FirmwareArtifacts 'rust-esp32-COPYRIGHT-library.html') -Destination $rustNotices
Add-Content -LiteralPath (Join-Path $payload 'THIRD-PARTY-NOTICES.txt') -Value @(
	'ESP32 firmware notices: licenses/esp32-THIRD-PARTY-NOTICES.txt'
	'Rust esp32 standard library notices: licenses/rust-esp32-COPYRIGHT-library.html'
) -Encoding utf8

$converter = Join-Path $cache ('esptool-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Force -Path $cache,$target,$converter
$archive = Join-Path $cache 'esptool-v5.3.1-windows-amd64.zip'
if (!(Test-Path -LiteralPath $archive)) {
	Invoke-WebRequest 'https://github.com/espressif/esptool/releases/download/v5.3.1/esptool-v5.3.1-windows-amd64.zip' -OutFile $archive
}
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne '2B4A73C45DB27426685896F64CE3E557F63A64F43CC100CB65C0CC3486AF96D3') {
	throw 'Espressif archive checksum mismatch.'
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try {
	foreach ($name in 'esptool.exe') {
		$entry = $zip.GetEntry("esptool-windows-amd64/$name")
		if (!$entry) { throw "Missing vendor file: $name" }
		[IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $converter $name))
	}
}
finally { $zip.Dispose() }

Copy-Item -LiteralPath (Join-Path $FirmwareArtifacts 'bootloader.bin') -Destination $target
Invoke-Checked (Join-Path $libexec 'hotpotato-flasher.exe') @('partition-table', (Join-Path $target 'partition-table.bin'))
Invoke-Checked (Join-Path $converter 'esptool.exe') @('--chip', 'esp32', 'elf2image', '--flash-mode', 'dio', '--flash-size', '4MB', '--flash-freq', '40m', '--output', (Join-Path $target 'hotpotato-esp32.bin'), (Join-Path $FirmwareArtifacts 'hotpotato-esp32'))
Invoke-Checked (Join-Path $libexec 'hotpotato-flasher.exe') @('validate', $target)


$files = @(Get-FileHashes $payload)
@{ version = $Version; buildVersion = $buildVersion; sourceRevision = $revision; platform = 'win-x64'; files = $files } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $stage 'release.json') -Encoding utf8
$destination = Join-Path $output "hotpotato-$buildVersion-win-x64.zip"
if (Test-Path -LiteralPath $destination) { throw "Package already exists: $destination" }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $destination -CompressionLevel Optimal
$hash = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash
"$hash  $([IO.Path]::GetFileName($destination))" | Set-Content -LiteralPath "$destination.sha256" -Encoding ascii
# Retain the new bundle and two previous successful builds; ignore unrelated artifacts.
$previous = @(Get-ChildItem -LiteralPath $output -File | Where-Object {
	$_.Name -match '^hotpotato-\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?\+[a-f0-9]{8}-win-x64\.zip$' -and
	$_.FullName -ne $destination -and
	-not $_.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint) -and
	(Test-Path -LiteralPath "$($_.FullName).sha256" -PathType Leaf)
} | Sort-Object LastWriteTimeUtc -Descending)
foreach ($obsolete in ($previous | Select-Object -Skip 2)) {
	if ([IO.Path]::GetDirectoryName($obsolete.FullName) -ne $output) { throw 'Invalid release cleanup path.' }
	Remove-Item -LiteralPath $obsolete.FullName, "$($obsolete.FullName).sha256"
}
Write-Host "Bundle: $destination"
