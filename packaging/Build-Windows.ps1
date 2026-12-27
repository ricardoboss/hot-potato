[CmdletBinding()]
param(
	[Parameter(Mandatory)]
	[string] $FirmwareDir,
	[string] $Version,
	[string] $OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$revision = (git -C $root rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $revision -notmatch '^[a-f0-9]{40}$') { throw 'Cannot determine the Git source revision.' }
$dirty = git -C $root status --porcelain --untracked-files=normal -- . ':(exclude)HotPotato.slnx'
if ($LASTEXITCODE -ne 0 -or $dirty) { throw 'Commit source and packaging changes before building a release.' }
if (!$Version) { $Version = (Get-Content (Join-Path $root 'VERSION') -Raw).Trim() }
if ($Version -notmatch '^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$') { throw 'Invalid package version.' }
$buildVersion = "$Version+$($revision.Substring(0, 8))"
if (!$OutputDirectory) { $OutputDirectory = Join-Path $root 'dist' }
$output = [IO.Path]::GetFullPath($OutputDirectory)
$firmware = (Resolve-Path -LiteralPath $FirmwareDir).Path
foreach ($file in 'hotpotato-esp32','bootloader.bin','partition-table.bin') {
	if (!(Test-Path -LiteralPath (Join-Path $firmware $file) -PathType Leaf)) { throw "Missing firmware artifact: $file" }
}

function Invoke-Checked([string] $Program, [string[]] $Arguments) {
	& $Program @Arguments
	if ($LASTEXITCODE -ne 0) { throw "$Program exited with code $LASTEXITCODE." }
}

$cache = Join-Path $output 'cache'
$stage = Join-Path $output ('stage-' + [Guid]::NewGuid().ToString('N'))
$payload = Join-Path $stage 'payload'
$bin = Join-Path $payload 'bin'
$target = Join-Path $payload 'targets/esp32'
$vendor = Join-Path $payload 'vendor/esptool'
$null = New-Item -ItemType Directory -Force -Path $cache,$bin,$target,$vendor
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
	foreach ($name in 'esptool.exe','LICENSE','README.md') {
		$entry = $zip.GetEntry("esptool-windows-amd64/$name")
		if (!$entry) { throw "Missing vendor file: $name" }
		[IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $vendor $name))
	}
}
finally { $zip.Dispose() }

Invoke-Checked dotnet @('publish', (Join-Path $root 'src/HotPotato.Cli'), '-c', 'Release', '-r', 'win-x64', '-p:PublishAot=true', "-p:Version=$Version", "-p:InformationalVersion=$buildVersion", "-p:SourceRevisionId=$revision", '-p:IncludeSourceRevisionInInformationalVersion=false', '-o', $bin)
# Debug symbols stay in the build output; install only the runnable host tools.
Get-ChildItem -LiteralPath $bin -File -Filter '*.pdb' | ForEach-Object { Remove-Item -LiteralPath $_.FullName }
Invoke-Checked cargo @('build', '--manifest-path', (Join-Path $root 'runtime/Cargo.toml'), '--locked', '--release')
Copy-Item -LiteralPath (Join-Path $root 'runtime/target/release/hotpotato-vm.exe') -Destination $bin
Copy-Item -LiteralPath (Join-Path $firmware 'bootloader.bin') -Destination $target
Copy-Item -LiteralPath (Join-Path $firmware 'partition-table.bin') -Destination $target
Invoke-Checked (Join-Path $vendor 'esptool.exe') @('--chip', 'esp32', 'elf2image', '--flash-mode', 'dio', '--flash-size', '2MB', '--flash-freq', '40m', '--output', (Join-Path $target 'hotpotato-esp32.bin'), (Join-Path $firmware 'hotpotato-esp32'))
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Flash-Device.ps1') -Destination (Join-Path $bin 'hotpotato-flash.ps1')
Copy-Item -LiteralPath (Join-Path $root 'examples') -Destination $payload -Recurse
Copy-Item -LiteralPath (Join-Path $root 'docs/bytecode.md') -Destination $payload
Copy-Item -LiteralPath (Join-Path $root 'docs/deployment-protocol.md') -Destination $payload
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Install.ps1') -Destination $stage
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'README.md') -Destination $stage

$files = @(Get-ChildItem -LiteralPath $payload -Recurse -File | Sort-Object FullName | ForEach-Object {
	@{ path = [IO.Path]::GetRelativePath($payload, $_.FullName).Replace('\','/'); sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
})
@{ version = $Version; buildVersion = $buildVersion; sourceRevision = $revision; platform = 'win-x64'; files = $files } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $stage 'release.json') -Encoding utf8
$destination = Join-Path $output "hotpotato-$buildVersion-win-x64.zip"
if (Test-Path -LiteralPath $destination) { throw "Package already exists: $destination" }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $destination -CompressionLevel Optimal
$hash = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash
"$hash  $([IO.Path]::GetFileName($destination))" | Set-Content -LiteralPath "$destination.sha256" -Encoding ascii
Write-Host "Bundle: $destination"
