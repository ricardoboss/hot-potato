[CmdletBinding()]
param(
	[Parameter(Mandatory)] [string] $OutputDirectory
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
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $payload
$notices = Join-Path $payload 'THIRD-PARTY-NOTICES.txt'
& (Join-Path $PSScriptRoot 'Write-ThirdPartyNotices.ps1') -RepositoryRoot $root -Destination $notices -Scope Host
$rustNotices = Join-Path $payload 'licenses'
$null = New-Item -ItemType Directory -Path $rustNotices
$hostRustSysroot = (& rustc --print sysroot).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Could not locate host Rust.' }
Copy-RustNotice $hostRustSysroot (Join-Path $rustNotices 'rust-host-COPYRIGHT-library.html')
Add-Content -LiteralPath $notices -Value 'Rust host standard library notices: licenses/rust-host-COPYRIGHT-library.html' -Encoding utf8
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Install.ps1') -Destination $stage

$sdk = Join-Path $payload 'sdk'
$null = New-Item -ItemType Directory -Path $sdk
Copy-Item -LiteralPath (Join-Path $root 'sdk/VERSION') -Destination $sdk
Get-ChildItem -LiteralPath (Join-Path $root 'sdk') -File -Filter '*.hp' | Copy-Item -Destination $sdk
Copy-Item -LiteralPath (Join-Path $root 'sdk/targets') -Destination $sdk -Recurse

Write-ArtifactManifest $stage $identity 'windows-host'
