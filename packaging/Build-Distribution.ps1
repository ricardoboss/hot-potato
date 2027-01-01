[CmdletBinding()]
param(
	[string] $OutputDirectory,
	[string] $HostArtifacts,
	[string] $FirmwareArtifacts,
	[string] $AssemblyHostArtifacts,
	[Parameter(Mandatory)] [ValidateSet("win-x64", "linux-x64", "linux-arm64", "linux-arm")] [string] $Platform
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReleaseArtifacts.ps1')
$root = Split-Path -Parent $PSScriptRoot
$identity = Get-ReleaseIdentity $root
$Version = $identity.version
$buildVersion = $identity.buildVersion
$revision = $identity.sourceRevision
$windows = $Platform -eq 'win-x64'
$installer = if ($windows) { 'Install.ps1' } else { 'Install.sh' }
$hostKind = if ($windows) { 'windows-host' } else { "$Platform-host" }
$extension = if ($windows) { '.zip' } else { '.tar.gz' }
$flasherName = if ($windows) { 'hotpotato-flasher.exe' } else { 'hotpotato-flasher' }
if (!$OutputDirectory) { $OutputDirectory = Join-Path $root 'dist' }
$output = [IO.Path]::TrimEndingDirectorySeparator($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory))
$cache = Join-Path $output 'cache'
$work = Join-Path $output ('stage-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Force -Path $work
if (!$HostArtifacts) {
	$HostArtifacts = Join-Path $work 'host'
	& (Join-Path $PSScriptRoot 'Build-Host.ps1') -OutputDirectory $HostArtifacts -Platform $Platform
}
if (!$FirmwareArtifacts) {
	$FirmwareArtifacts = Join-Path $work 'firmware'
	& (Join-Path $PSScriptRoot 'Build-Firmware.ps1') -OutputDirectory $FirmwareArtifacts
}
$HostArtifacts = Confirm-ArtifactManifest $HostArtifacts $identity $hostKind
$FirmwareArtifacts = Confirm-ArtifactManifest $FirmwareArtifacts $identity 'esp32-firmware'
$cross = $Platform -in 'linux-arm64', 'linux-arm'
if ($cross) {
	if (!$AssemblyHostArtifacts) { throw 'ARM package assembly requires matching Linux x64 host artifacts.' }
	$AssemblyHostArtifacts = Confirm-ArtifactManifest $AssemblyHostArtifacts $identity 'linux-x64-host'
}

$stage = Join-Path $work 'bundle'
$null = New-Item -ItemType Directory -Path $stage
Copy-Item -LiteralPath (Join-Path $HostArtifacts $installer), (Join-Path $HostArtifacts 'payload') -Destination $stage -Recurse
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
$asset = if ($windows) { 'esptool-v5.3.1-windows-amd64.zip' } else { 'esptool-v5.3.1-linux-amd64.tar.gz' }
$expectedHash = if ($windows) { '2B4A73C45DB27426685896F64CE3E557F63A64F43CC100CB65C0CC3486AF96D3' }
else { 'E9CC641F8E4A0B644B52836D7A6B59F3C6D3261213C5CCC41F8F3C3035D06AA4' }
$archive = Join-Path $cache $asset
if (!(Test-Path -LiteralPath $archive)) {
	Invoke-WebRequest "https://github.com/espressif/esptool/releases/download/v5.3.1/$asset" -OutFile $archive
}
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expectedHash) {
	throw 'Espressif archive checksum mismatch.'
}
if ($windows) {
	Add-Type -AssemblyName System.IO.Compression.FileSystem
	$zip = [IO.Compression.ZipFile]::OpenRead($archive)
	try {
		$entry = $zip.GetEntry('esptool-windows-amd64/esptool.exe')
		if (!$entry) { throw 'Missing vendor file: esptool.exe' }
		$esptool = Join-Path $converter 'esptool.exe'
		[IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $esptool)
	}
	finally { $zip.Dispose() }
}
else {
	Invoke-Checked tar @('-xzf', $archive, '-C', $converter, 'esptool-linux-amd64/esptool')
	$esptool = Join-Path $converter 'esptool-linux-amd64/esptool'
	# GitHub artifact downloads do not preserve executable permissions.
	Invoke-Checked chmod @('+x', $esptool, (Join-Path $stage $installer), (Join-Path $payload 'bin/hotpotato'), (Join-Path $libexec 'hotpotato-vm'), (Join-Path $libexec $flasherName))
}

$assemblyFlasher = Join-Path $libexec $flasherName
if ($cross) {
	$assemblyFlasher = Join-Path $converter 'hotpotato-flasher'
	Copy-Item -LiteralPath (Join-Path $AssemblyHostArtifacts 'payload/libexec/hotpotato-flasher') -Destination $assemblyFlasher
	Invoke-Checked chmod @('+x', $assemblyFlasher)
}
Copy-Item -LiteralPath (Join-Path $FirmwareArtifacts 'bootloader.bin') -Destination $target
Invoke-Checked $assemblyFlasher @('partition-table', (Join-Path $target 'partition-table.bin'))
Invoke-Checked $esptool @('--chip', 'esp32', 'elf2image', '--flash-mode', 'dio', '--flash-size', '4MB', '--flash-freq', '40m', '--output', (Join-Path $target 'hotpotato-esp32.bin'), (Join-Path $FirmwareArtifacts 'hotpotato-esp32'))
Invoke-Checked $assemblyFlasher @('validate', $target)


$files = @(Get-FileHashes $payload)
$manifestDirectory = if ($windows) { $stage } else { $payload }
@{ version = $Version; buildVersion = $buildVersion; sourceRevision = $revision; platform = $Platform; files = $files } |
	ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $manifestDirectory 'release.json') -Encoding utf8
$destination = Join-Path $output "hotpotato-$buildVersion-$Platform$extension"
if (Test-Path -LiteralPath $destination) { throw "Package already exists: $destination" }
if ($windows) {
	Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $destination -CompressionLevel Optimal
}
else {
	# Verify the exact same payload, including the installed release manifest, with coreutils.
	Write-ChecksumFile (Join-Path $stage 'payload.sha256') @(Get-FileHashes $payload | ForEach-Object { "$($_.sha256.ToLowerInvariant())  $($_.path)" })
	Invoke-Checked tar @('-czf', $destination, '-C', $stage, '.')
}
$hash = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash
Write-ChecksumFile "$destination.sha256" @("$hash  $([IO.Path]::GetFileName($destination))")
# Retain the new bundle and two previous successful builds; ignore unrelated artifacts.
$previous = @(Get-ChildItem -LiteralPath $output -File | Where-Object {
	$_.Name -match ('^hotpotato-\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?\+[a-f0-9]{8}-' + [regex]::Escape("$Platform$extension") + '$') -and
	$_.FullName -ne $destination -and
	-not $_.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint) -and
	(Test-Path -LiteralPath "$($_.FullName).sha256" -PathType Leaf)
} | Sort-Object LastWriteTimeUtc -Descending)
foreach ($obsolete in ($previous | Select-Object -Skip 2)) {
	if ([IO.Path]::GetDirectoryName($obsolete.FullName) -ne $output) { throw 'Invalid release cleanup path.' }
	Remove-Item -LiteralPath $obsolete.FullName, "$($obsolete.FullName).sha256"
}
Write-Host "Bundle: $destination"
