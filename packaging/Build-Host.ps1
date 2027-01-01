[CmdletBinding()]
param(
	[Parameter(Mandatory)] [string] $OutputDirectory,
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
$env:HOT_POTATO_BUILD_VERSION = $buildVersion
$windows = $Platform -eq 'win-x64'
$extension = if ($windows) { '.exe' } else { '' }
$hostTarget = switch ($Platform) {
	'win-x64' { 'x86_64-pc-windows-msvc' }
	'linux-x64' { 'x86_64-unknown-linux-gnu' }
	'linux-arm64' { 'aarch64-unknown-linux-gnu' }
	'linux-arm' { 'armv7-unknown-linux-gnueabihf' }
}
$stage = Initialize-ArtifactDirectory $OutputDirectory
$payload = Join-Path $stage 'payload'
$bin = Join-Path $payload 'bin'
$libexec = Join-Path $payload 'libexec'
$null = New-Item -ItemType Directory -Force -Path $bin,$libexec

Push-Location $root
try {
	Invoke-Checked dotnet @('run', '--file', 'tools/GenerateBindings.cs', '--', '--check')
} finally {
	Pop-Location
}

$publish = @('publish', (Join-Path $root 'src/HotPotato.Cli'), '-c', 'Release', '-r', $Platform, '-p:PublishAot=true', "-p:Version=$Version", "-p:InformationalVersion=$buildVersion", "-p:SourceRevisionId=$revision", '-p:IncludeSourceRevisionInInformationalVersion=false', '-o', $bin)
# Use LLVM's cross-architecture linker rather than the host BFD linker for ARM32.
if ($Platform -eq 'linux-arm') { $publish += '-p:LinkerFlavor=lld' }
Invoke-Checked dotnet $publish
# Debug symbols stay in the build output; install only the runnable host tools.
Get-ChildItem -LiteralPath $bin -File -Filter $(if ($windows) { '*.pdb' } else { '*.dbg' }) | ForEach-Object { Remove-Item -LiteralPath $_.FullName }
# Windows host utilities must work without the Visual C++ Redistributable.
$previousRustFlags = $env:RUSTFLAGS
try {
	if ($windows) { $env:RUSTFLAGS = "$previousRustFlags -C target-feature=+crt-static".Trim() }
	Invoke-Checked cargo @('build', '--manifest-path', (Join-Path $root 'runtime/Cargo.toml'), '--locked', '--release', '--target', $hostTarget)
	Copy-Item -LiteralPath (Join-Path $root "runtime/target/$hostTarget/release/hotpotato-vm$extension") -Destination $libexec
	Invoke-Checked cargo @('build', '--manifest-path', (Join-Path $root 'runtime/flasher/Cargo.toml'), '--locked', '--release', '--target', $hostTarget)
	Copy-Item -LiteralPath (Join-Path $root "runtime/flasher/target/$hostTarget/release/hotpotato-flasher$extension") -Destination $libexec
}
finally { $env:RUSTFLAGS = $previousRustFlags }
if ($windows) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'hotpotato-completion.ps1') -Destination $bin }
foreach ($tool in @((Join-Path $bin "hotpotato$extension"), (Join-Path $libexec "hotpotato-vm$extension"), (Join-Path $libexec "hotpotato-flasher$extension"))) {
	if ($Platform -in 'linux-arm64', 'linux-arm') {
		# Foreign binaries are execution-tested separately on the target architecture.
		$header = (& readelf -h $tool) -join "`n"
		$machine = if ($Platform -eq 'linux-arm64') { 'AArch64' } else { 'ARM' }
		if ($LASTEXITCODE -ne 0 -or $header -notmatch "(?m)Machine:\s+$machine\s*$" -or
			($Platform -eq 'linux-arm' -and $header -notmatch 'hard-float ABI')) {
			throw "Wrong executable architecture: $tool"
		}
	}
	else {
		$reported = & $tool --version
		if ($LASTEXITCODE -ne 0 -or $reported -ne $buildVersion) { throw "Product version mismatch: $tool" }
	}
}
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $payload
$notices = Join-Path $payload 'THIRD-PARTY-NOTICES.txt'
& (Join-Path $PSScriptRoot 'Write-ThirdPartyNotices.ps1') -RepositoryRoot $root -Destination $notices -Scope Host -HostTarget $hostTarget
$rustNotices = Join-Path $payload 'licenses'
$null = New-Item -ItemType Directory -Path $rustNotices
$hostRustSysroot = (& rustc --print sysroot).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Could not locate host Rust.' }
Copy-RustNotice $hostRustSysroot (Join-Path $rustNotices 'rust-host-COPYRIGHT-library.html')
Add-Content -LiteralPath $notices -Value 'Rust host standard library notices: licenses/rust-host-COPYRIGHT-library.html' -Encoding utf8
if ($windows) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Install.ps1') -Destination $stage }
else { Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Install.sh') -Destination $stage }

$sdk = Join-Path $payload 'sdk'
$null = New-Item -ItemType Directory -Path $sdk
Copy-Item -LiteralPath (Join-Path $root 'sdk/VERSION') -Destination $sdk
Get-ChildItem -LiteralPath (Join-Path $root 'sdk') -File -Filter '*.hp' | Copy-Item -Destination $sdk
Copy-Item -LiteralPath (Join-Path $root 'sdk/targets') -Destination $sdk -Recurse

Write-ArtifactManifest $stage $identity $(if ($windows) { 'windows-host' } else { "$Platform-host" })
