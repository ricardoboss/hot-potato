[CmdletBinding()]
param(
	[Parameter(Mandatory)] [string] $Snapshots,
	[Parameter(Mandatory)] [string] $Output
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $Snapshots).Path
$destination = [IO.Path]::GetFullPath($Output)
if (Test-Path -LiteralPath $destination) {
	if (!(Test-Path -LiteralPath $destination -PathType Container) -or
		@(Get-ChildItem -LiteralPath $destination -Force).Count -ne 0) {
		throw "Output must be an empty directory: $destination"
	}
}
else { $null = New-Item -ItemType Directory -Path $destination }

$versionPattern = '(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?'
$assetPattern = "^hotpotato-docs-(?<area>cli|sdk)-v(?<version>$versionPattern)$"
$catalog = @{ cli = @(); sdk = @() }
$bundled = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$assets = @(Get-ChildItem -LiteralPath $source -Force)
foreach ($asset in $assets) {
	$archive = $asset.Extension -eq '.zip' -and !$asset.PSIsContainer
	$name = if ($archive) { $asset.BaseName } else { $asset.Name }
	if ($name -notmatch $assetPattern) { continue }
	$area = $Matches.area
	$version = $Matches.version
	$key = "$area/v$version"
	if (!$names.Add($key)) { throw "Duplicate documentation snapshot: $key" }
	if (!$archive -and !$asset.PSIsContainer) { throw "Expected a snapshot directory or ZIP: $($asset.Name)" }

	# Validate semantic version before using it as a URL component.
	$parsed = [semver]$version
	$directory = Join-Path $destination $key
	$null = New-Item -ItemType Directory -Path $directory -Force
	if ($archive) {
		[IO.Compression.ZipFile]::ExtractToDirectory($asset.FullName, $directory)
	}
	else {
		foreach ($item in Get-ChildItem -LiteralPath $asset.FullName -Force) {
			Copy-Item -LiteralPath $item.FullName -Destination $directory -Recurse -Force
		}
	}

	$manifest = Get-Content -LiteralPath (Join-Path $directory 'snapshot.json') -Raw | ConvertFrom-Json
	if ($manifest.area -cne $area -or $manifest.version -cne $version -or
		$manifest.sdkVersion -notmatch "^$versionPattern$") {
		throw "Snapshot manifest does not match $($asset.Name)."
	}
	$index = Get-Content -LiteralPath (Join-Path $directory 'index.html') -Raw
	if (!$index.Contains("<base href=`"/$key/`"")) { throw "Snapshot has an invalid base URL: $key" }
	foreach ($file in @('search.json', 'favicon.svg', 'style.css', 'site.js', 'LICENSE')) {
		if (!(Test-Path -LiteralPath (Join-Path $directory $file) -PathType Leaf)) {
			throw "Snapshot is missing $file : $key"
		}
	}
	if ($area -eq 'cli') {
		foreach ($file in @('playground/index.html', 'vm/hotpotato_web.js')) {
			if (!(Test-Path -LiteralPath (Join-Path $directory $file) -PathType Leaf)) {
				throw "CLI snapshot is missing $file : $key"
			}
		}
		$null = $bundled.Add([string]$manifest.sdkVersion)
	}
	else {
		if ($manifest.sdkVersion -cne $version) { throw "SDK snapshot version mismatch: $key" }
		foreach ($file in @('reference/sdk/index.html', 'reference/targets/index.html')) {
			if (!(Test-Path -LiteralPath (Join-Path $directory $file) -PathType Leaf)) {
				throw "SDK snapshot is missing $file : $key"
			}
		}
	}
	$catalog[$area] += [pscustomobject]@{
		version = $version
		url = "/$key/"
		prerelease = $null -ne $parsed.PreReleaseLabel
	}
}

if ($names.Count -eq 0) { throw "No documentation snapshot assets found in $source." }
foreach ($version in $bundled) {
	if (!$names.Contains("sdk/v$version")) {
		throw "Missing SDK documentation $version required by a CLI snapshot. Supply its SDK release or bundled SDK documentation."
	}
}

$versions = [ordered]@{}
foreach ($area in @('cli', 'sdk')) {
	$list = @($catalog[$area] | Sort-Object -Property @{ Expression = { [semver]$_.version }; Descending = $true })
	$latest = $list | Where-Object { !$_.prerelease } | Select-Object -First 1
	if (!$latest) { $latest = $list | Select-Object -First 1 }
	$versions[$area] = [ordered]@{ latest = $latest; versions = $list }
}
$versions | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $destination 'versions.json') -Encoding utf8

$style = if ($versions.cli.latest) { $versions.cli.latest } else { $versions.sdk.latest }
$styleDirectory = Join-Path $destination $style.url.Trim('/')
foreach ($file in @('favicon.svg', 'style.css', 'LICENSE')) {
	Copy-Item -LiteralPath (Join-Path $styleDirectory $file) -Destination (Join-Path $destination $file)
}

function Write-Portal([string] $Page, [string[]] $Areas) {
	$cards = foreach ($area in $Areas) {
		$title = if ($area -eq 'cli') { 'CLI documentation' } else { 'SDK reference' }
		$entry = $versions[$area]
		$latest = $entry.latest
		$description = if ($area -eq 'cli') { 'Language, tutorials, installation, CLI tools, and browser playground.' } else { 'API reference and supported hardware targets.' }
		$links = foreach ($item in $entry.versions) {
			$label = $item.version + $(if ($item.prerelease) { ' (prerelease)' } else { '' })
			"<li><a href=`"$($item.url)`">$label</a></li>"
		}
		$button = if ($latest) {
			$label = if ($latest.prerelease) { 'Latest prerelease' } else { 'Latest stable' }
			"<a class=`"button primary`" href=`"$($latest.url)`">$label · $($latest.version)</a>"
		}
		else { '<p>No published versions yet.</p>' }
		"<section class=`"card`"><h2>$title</h2><p>$description</p>$button<ul>$($links -join '')</ul></section>"
	}
	$body = @"
<!doctype html>
<html lang="en">
<head>
	<meta charset="utf-8">
	<meta name="viewport" content="width=device-width, initial-scale=1">
	<title>Hot Potato documentation</title>
	<link rel="icon" href="/favicon.svg">
	<link rel="stylesheet" href="/style.css">
</head>
<body>
	<header class="topbar"><a class="brand" href="/"><img src="/favicon.svg" alt=""> Hot Potato</a></header>
	<main class="home">
		<h1>Hot Potato documentation</h1>
		<div class="cards">$($cards -join '')</div>
		<p><a href="/LICENSE">License</a></p>
	</main>
</body>
</html>
"@
	$directory = Split-Path -Parent $Page
	$null = New-Item -ItemType Directory -Path $directory -Force
	[IO.File]::WriteAllText($Page, $body)
}

Write-Portal (Join-Path $destination 'index.html') @('cli', 'sdk')
Write-Portal (Join-Path $destination 'cli/index.html') @('cli')
Write-Portal (Join-Path $destination 'sdk/index.html') @('sdk')
Write-Host "Assembled $($names.Count) documentation snapshots at $destination"
