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
		sdkVersion = [string]$manifest.sdkVersion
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
foreach ($file in @('favicon.svg', 'mark.svg', 'style.css', 'site.js', 'LICENSE')) {
	Copy-Item -LiteralPath (Join-Path $styleDirectory $file) -Destination (Join-Path $destination $file)
}

function Write-LatestRedirect([string] $Page, [string] $Target, [string] $Title) {
	$destinationLink = [System.Net.WebUtility]::HtmlEncode($Target)
	$body = @"
<!doctype html>
<html lang="en">
<head>
	<meta charset="utf-8">
	<meta name="viewport" content="width=device-width, initial-scale=1">
	<title>$Title | Hot Potato</title>
	<link rel="icon" href="/favicon.svg">
	<link rel="stylesheet" href="/style.css">
	<link rel="canonical" href="$destinationLink">
	<meta http-equiv="refresh" content="0; url=$destinationLink">
</head>
<body><main class="home"><p><a href="$destinationLink">Open $Title</a></p></main></body>
</html>
"@
	$directory = Split-Path -Parent $Page
	$null = New-Item -ItemType Directory -Path $directory -Force
	[IO.File]::WriteAllText($Page, $body)
}

$homeUrl = if ($versions.cli.latest) { $versions.cli.latest.url } else { $versions.sdk.latest.url }
$landing = Join-Path $styleDirectory 'portal.html'
if (!(Test-Path -LiteralPath $landing -PathType Leaf)) { throw "Latest documentation snapshot is missing its portal landing page: $($style.url)" }
Copy-Item -LiteralPath $landing -Destination (Join-Path $destination 'index.html')
$search = @(foreach ($area in @('cli', 'sdk')) {
	if ($versions[$area].latest) {
		$directory = Join-Path $destination $versions[$area].latest.url.Trim('/')
		Get-Content -LiteralPath (Join-Path $directory 'search.json') -Raw | ConvertFrom-Json
	}
})
ConvertTo-Json -InputObject $search -Depth 6 | Set-Content -LiteralPath (Join-Path $destination 'search.json') -Encoding utf8
$cli = if ($versions.cli.latest) { $versions.cli.latest.url } else { $homeUrl }
$sdk = if ($versions.sdk.latest) { $versions.sdk.latest.url } else { $homeUrl }
$docs = if ($versions.cli.latest) { $cli + 'getting-started/install/' } else { $homeUrl }
Write-LatestRedirect (Join-Path $destination 'cli/index.html') $docs 'CLI documentation'
Write-LatestRedirect (Join-Path $destination 'sdk/index.html') $sdk 'SDK reference'
if ($versions.cli.latest) {
	Write-LatestRedirect (Join-Path $destination 'docs/index.html') ($cli + 'getting-started/install/') 'Documentation'
	Write-LatestRedirect (Join-Path $destination 'playground/index.html') ($cli + 'playground/') 'Playground'
	Write-LatestRedirect (Join-Path $destination 'language/index.html') ($cli + 'language/tour/') 'Language'
	Write-LatestRedirect (Join-Path $destination 'reference/status/index.html') ($cli + 'reference/status/') 'Feature status'
	$notices = Join-Path $styleDirectory 'THIRD-PARTY-NOTICES.txt'
	if (Test-Path -LiteralPath $notices -PathType Leaf) {
		Copy-Item -LiteralPath $notices -Destination (Join-Path $destination 'THIRD-PARTY-NOTICES.txt')
	}
}
else {
	Write-LatestRedirect (Join-Path $destination 'docs/index.html') $homeUrl 'Documentation'
	Write-LatestRedirect (Join-Path $destination 'playground/index.html') $homeUrl 'Documentation'
	Write-LatestRedirect (Join-Path $destination 'language/index.html') $homeUrl 'Documentation'
	Write-LatestRedirect (Join-Path $destination 'reference/status/index.html') $homeUrl 'Documentation'
}
Write-Host "Assembled $($names.Count) documentation snapshots at $destination"
