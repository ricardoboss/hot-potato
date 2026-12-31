[CmdletBinding()]
param(

	[string] $OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$revision = (git -C $root rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $revision -notmatch '^[a-f0-9]{40}$') { throw 'Cannot determine the Git source revision.' }
$dirty = git -C $root status --porcelain --untracked-files=normal -- . ':(exclude)HotPotato.slnx'
if ($LASTEXITCODE -ne 0 -or $dirty) { throw 'Commit source and packaging changes before building a release.' }
$Version = (Get-Content (Join-Path $root 'VERSION') -Raw).Trim()
if ($Version -notmatch '^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$') { throw 'Invalid package version.' }
$buildVersion = "$Version+$($revision.Substring(0, 8))"
if (!$OutputDirectory) { $OutputDirectory = Join-Path $root 'dist' }
$output = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($OutputDirectory))
$env:HOT_POTATO_BUILD_VERSION = $buildVersion

function Invoke-Checked([string] $Program, [string[]] $Arguments) {
	& $Program @Arguments
	if ($LASTEXITCODE -ne 0) { throw "$Program exited with code $LASTEXITCODE." }
}

Push-Location $root
try {
	Invoke-Checked dotnet @('run', '--file', 'tools/GenerateBindings.cs', '--', '--check')
} finally {
	Pop-Location
}

$cache = Join-Path $output 'cache'
$stage = Join-Path $output ('stage-' + [Guid]::NewGuid().ToString('N'))
$payload = Join-Path $stage 'payload'
$bin = Join-Path $payload 'bin'
$libexec = Join-Path $payload 'libexec'
$target = Join-Path $payload 'targets/esp32'
$converter = Join-Path $cache ('esptool-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Force -Path $cache,$bin,$libexec,$target,$converter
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

Invoke-Checked dotnet @('publish', (Join-Path $root 'src/HotPotato.Cli'), '-c', 'Release', '-r', 'win-x64', '-p:PublishAot=true', "-p:Version=$Version", "-p:InformationalVersion=$buildVersion", "-p:SourceRevisionId=$revision", '-p:IncludeSourceRevisionInInformationalVersion=false', '-o', $bin)
# Debug symbols stay in the build output; install only the runnable host tools.
Get-ChildItem -LiteralPath $bin -File -Filter '*.pdb' | ForEach-Object { Remove-Item -LiteralPath $_.FullName }
# The host utilities must work without the Visual C++ Redistributable on a clean Windows install.
$hostTarget = 'x86_64-pc-windows-msvc'
$previousRustFlags = $env:RUSTFLAGS
try {
	$env:RUSTFLAGS = "$previousRustFlags -C target-feature=+crt-static".Trim()
	Invoke-Checked cargo @('build', '--manifest-path', (Join-Path $root 'runtime/Cargo.toml'), '--locked', '--release', '--target', $hostTarget)
	Copy-Item -LiteralPath (Join-Path $root "runtime/target/$hostTarget/release/hotpotato-vm.exe") -Destination $libexec
	Invoke-Checked cargo @('build', '--manifest-path', (Join-Path $root 'runtime/flasher/Cargo.toml'), '--locked', '--release', '--target', $hostTarget)
	Copy-Item -LiteralPath (Join-Path $root "runtime/flasher/target/$hostTarget/release/hotpotato-flasher.exe") -Destination $libexec
}
finally { $env:RUSTFLAGS = $previousRustFlags }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'hotpotato-completion.ps1') -Destination $bin
foreach ($tool in @((Join-Path $bin 'hotpotato.exe'), (Join-Path $libexec 'hotpotato-vm.exe'), (Join-Path $libexec 'hotpotato-flasher.exe'))) {
	$reported = & $tool --version
	if ($LASTEXITCODE -ne 0 -or $reported -ne $buildVersion) { throw "Product version mismatch: $tool" }
}
# Build the embedded runtime with the same version and source revision as the host.
& (Join-Path $root 'tools/Use-EspClang.ps1')
Push-Location (Join-Path $root 'runtime/esp32')
try {
	Invoke-Checked cargo @('build', '--locked', '--release')
	$metadata = cargo metadata --format-version 1 --no-deps | ConvertFrom-Json
	if ($LASTEXITCODE -ne 0) { throw 'Could not determine ESP32 artifact directory.' }
	$firmware = Join-Path $metadata.target_directory 'xtensa-esp32-espidf/release'
}
finally { Pop-Location }

# Retain required license notices, but no guides or example source in the payload.
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $payload
$notices = Join-Path $payload 'THIRD-PARTY-NOTICES.txt'
foreach ($license in (Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'licenses') -File | Sort-Object Name)) {
	Add-Content -LiteralPath $notices -Value ("=== $($license.Name) ===" + [Environment]::NewLine + (Get-Content -LiteralPath $license.FullName -Raw)) -Encoding utf8
}
$packages = @{}
foreach ($manifest in 'runtime/flasher/Cargo.toml', 'runtime/Cargo.toml') {
	$metadata = cargo metadata --manifest-path (Join-Path $root $manifest) --format-version 1 --filter-platform x86_64-pc-windows-msvc --locked | ConvertFrom-Json
	if ($LASTEXITCODE -ne 0) { throw "Could not determine dependencies of $manifest." }
	$resolved = @($metadata.resolve.nodes.id)
	foreach ($package in $metadata.packages) {
		if ($package.source -and $resolved -contains $package.id) { $packages[$package.id] = $package }
	}
}
foreach ($package in ($packages.Values | Sort-Object name, version)) {
	$packageDirectory = Split-Path -Parent $package.manifest_path
	$licenses = @(Get-ChildItem -LiteralPath $packageDirectory -File | Where-Object Name -Match '^(LICENSE|COPYING|NOTICE)([._-]|$)')
	foreach ($license in $licenses) {
		Add-Content -LiteralPath $notices -Value ("=== $($package.name) $($package.version) / $($license.Name) ===" + [Environment]::NewLine + (Get-Content -LiteralPath $license.FullName -Raw)) -Encoding utf8
	}
}
Copy-Item -LiteralPath (Join-Path $firmware 'bootloader.bin') -Destination $target
Invoke-Checked (Join-Path $libexec 'hotpotato-flasher.exe') @('partition-table', (Join-Path $target 'partition-table.bin'))
Invoke-Checked (Join-Path $converter 'esptool.exe') @('--chip', 'esp32', 'elf2image', '--flash-mode', 'dio', '--flash-size', '4MB', '--flash-freq', '40m', '--output', (Join-Path $target 'hotpotato-esp32.bin'), (Join-Path $firmware 'hotpotato-esp32'))
Invoke-Checked (Join-Path $libexec 'hotpotato-flasher.exe') @('validate', $target)
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Install.ps1') -Destination $stage

$sdk = Join-Path $payload 'sdk'
$null = New-Item -ItemType Directory -Path $sdk
Copy-Item -LiteralPath (Join-Path $root 'sdk/VERSION') -Destination $sdk
Get-ChildItem -LiteralPath (Join-Path $root 'sdk') -File -Filter '*.hp' | Copy-Item -Destination $sdk
Copy-Item -LiteralPath (Join-Path $root 'sdk/targets') -Destination $sdk -Recurse

$files = @(Get-ChildItem -LiteralPath $payload -Recurse -File | Sort-Object FullName | ForEach-Object {
	@{ path = [IO.Path]::GetRelativePath($payload, $_.FullName).Replace('\','/'); sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
})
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
