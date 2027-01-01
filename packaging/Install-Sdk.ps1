[CmdletBinding()]
param(
	[string] $InstallRoot = (Join-Path $env:LOCALAPPDATA 'HotPotato')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$manifestPath = Join-Path $PSScriptRoot 'release.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if ($manifest.kind -ne 'sdk' -or
	$manifest.version -notmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*)(?:\.(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*))*)?$' -or
	$manifest.sourceRevision -notmatch '^[a-f0-9]{40}$') {
	throw 'Invalid Hot Potato SDK release manifest.'
}

function Confirm-SdkPayload([string] $SourceRoot) {
	$prefix = [IO.Path]::GetFullPath($SourceRoot).TrimEnd('\','/') + [IO.Path]::DirectorySeparatorChar
	$paths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
	$core = $false
	foreach ($file in $manifest.files) {
		if ($file.path -notmatch '^sdk/(?:VERSION|[A-Za-z0-9_.-]+\.hp|targets/[A-Za-z0-9_.-]+\.json|targets/[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+\.hp|docs/project\.md|docs/namespaces/[A-Za-z0-9_.-]+\.md)$' -or
			($file.path.Split('/') -contains '..') -or !$paths.Add($file.path) -or $file.sha256 -notmatch '^[a-f0-9A-F]{64}$') {
			throw "Invalid or duplicate SDK payload path: $($file.path)"
		}
		$path = [IO.Path]::GetFullPath((Join-Path $SourceRoot $file.path))
		if (!$path.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) -or
			!(Test-Path -LiteralPath $path -PathType Leaf) -or
			(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $file.sha256) {
			throw "Invalid or missing SDK payload: $($file.path)"
		}
		if ($file.path -match '^sdk/[^/]+\.hp$') { $core = $true }
	}
	if (!$paths.Contains('sdk/VERSION') -or !$core -or
		(Get-Content -LiteralPath (Join-Path $SourceRoot 'sdk/VERSION') -Raw).Trim() -cne $manifest.version) {
		throw 'SDK payload version or core declarations are missing.'
	}
}

$source = Join-Path $PSScriptRoot 'payload'
Confirm-SdkPayload $source
$sdks = Join-Path ($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($InstallRoot)) 'sdks'
$destination = Join-Path $sdks $manifest.version
$null = New-Item -ItemType Directory -Path $sdks -Force
if (Test-Path -LiteralPath $destination) {
	Confirm-SdkPayload $destination
	$existing = Get-Content -LiteralPath (Join-Path $destination 'release.json') -Raw | ConvertFrom-Json
	$expectedFiles = @($manifest.files | ForEach-Object { "$($_.path):$($_.sha256)" } | Sort-Object)
	$existingFiles = @($existing.files | ForEach-Object { "$($_.path):$($_.sha256)" } | Sort-Object)
	if ($existing.kind -ne 'sdk' -or $existing.version -cne $manifest.version -or
		(Compare-Object $expectedFiles $existingFiles -CaseSensitive)) {
		throw "SDK $($manifest.version) is already installed with different contents."
	}
}
else {
	$stage = Join-Path $sdks ('.install-' + [Guid]::NewGuid().ToString('N'))
	foreach ($file in $manifest.files) {
		$path = Join-Path $stage $file.path
		$null = New-Item -ItemType Directory -Path (Split-Path -Parent $path) -Force
		Copy-Item -LiteralPath (Join-Path $source $file.path) -Destination $path
	}
	Confirm-SdkPayload $stage
	Copy-Item -LiteralPath $manifestPath -Destination $stage
	Move-Item -LiteralPath $stage -Destination $destination
}

Write-Host "Hot Potato SDK $($manifest.version) installed at $destination"
