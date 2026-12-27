[CmdletBinding()]
param(
	[string] $InstallRoot = (Join-Path $env:LOCALAPPDATA 'HotPotato'),
	[switch] $NoPath,
	[switch] $NoCompletion
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'release.json') -Raw | ConvertFrom-Json
if ($manifest.version -notmatch '^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$' -or $manifest.platform -ne 'win-x64') { throw 'Invalid Hot Potato release manifest.' }
if ($manifest.sourceRevision -notmatch '^[a-f0-9]{40}$' -or $manifest.buildVersion -ne "$($manifest.version)+$($manifest.sourceRevision.Substring(0, 8))") {
	throw 'Invalid Git revision in the release manifest.'
}
if ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne [Runtime.InteropServices.Architecture]::X64) { throw 'This bundle requires Windows x64.' }

function Confirm-Payload([string] $SourceRoot) {
	$prefix = [IO.Path]::GetFullPath($SourceRoot).TrimEnd('\') + '\'
	foreach ($file in $manifest.files) {
		$path = [IO.Path]::GetFullPath((Join-Path $SourceRoot $file.path))
		if (!$path.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'Invalid payload path.' }
		if (!(Test-Path -LiteralPath $path -PathType Leaf) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $file.sha256) {
			throw "Invalid or missing payload: $($file.path)"
		}
	}
}

$source = Join-Path $PSScriptRoot 'payload'
Confirm-Payload $source
$root = [IO.Path]::GetFullPath($InstallRoot)
$versions = Join-Path $root 'versions'
$version = Join-Path $versions $manifest.buildVersion
$current = Join-Path $root 'current'
$null = New-Item -ItemType Directory -Path $versions -Force
if (Test-Path -LiteralPath $version) {
	Confirm-Payload $version
}
else {
	$stage = Join-Path $versions ('.install-' + [Guid]::NewGuid().ToString('N'))
	Copy-Item -LiteralPath $source -Destination $stage -Recurse
	Confirm-Payload $stage
	Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'release.json') -Destination $stage
	Move-Item -LiteralPath $stage -Destination $version
}

if (Test-Path -LiteralPath $current) {
	$item = Get-Item -LiteralPath $current -Force
	if ($item.LinkType -ne 'Junction') { throw 'Refusing to replace a non-junction current directory.' }
	$previous = Join-Path $root ('.previous-' + [Guid]::NewGuid().ToString('N'))
	Move-Item -LiteralPath $current -Destination $previous
}
else { $previous = $null }

try {
	$null = New-Item -ItemType Junction -Path $current -Target $version
}
catch {
	if ($previous) { Move-Item -LiteralPath $previous -Destination $current }
	throw
}

if ($previous) { Remove-Item -LiteralPath $previous -Force }
$bin = Join-Path $current 'bin'
if (!$NoPath) {
	$path = [Environment]::GetEnvironmentVariable('Path', 'User')
	if (($path -split ';') -notcontains $bin) {
		[Environment]::SetEnvironmentVariable('Path', (($path, $bin | Where-Object { $_ }) -join ';'), 'User')
	}
	if (($env:Path -split ';') -notcontains $bin) { $env:Path += ";$bin" }
}
Write-Host "Hot Potato $($manifest.buildVersion) installed at $current"
Write-Host "CLI: $bin\hotpotato.exe"
if (!$NoPath -and !$NoCompletion) {
	$completion = Join-Path $bin 'hotpotato-completion.ps1'
	$quoted = $completion.Replace("'", "''")
	$line = "if (Test-Path -LiteralPath '$quoted') { . '$quoted' }"
	$profilePath = $PROFILE.CurrentUserAllHosts
	$null = New-Item -ItemType Directory -Force -Path (Split-Path -Parent $profilePath)
	$existing = if (Test-Path -LiteralPath $profilePath) { Get-Content -LiteralPath $profilePath -Raw } else { '' }
	if (!$existing -or !$existing.Contains($line)) {
		Add-Content -LiteralPath $profilePath -Value ([Environment]::NewLine + $line)
	}
	. $completion
	Write-Host "PowerShell completion registered in $profilePath"
}
