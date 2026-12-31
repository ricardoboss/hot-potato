[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ('hotpotato-docs-test-' + [Guid]::NewGuid().ToString('N'))
$source = Join-Path $root 'snapshots'
$null = New-Item -ItemType Directory -Path $source -Force

function New-Snapshot([string] $Area, [string] $Version, [string] $SdkVersion) {
	$folder = Join-Path $source "hotpotato-docs-$Area-v$Version"
	$null = New-Item -ItemType Directory -Path $folder
	@{ area = $Area; version = $Version; sdkVersion = $SdkVersion } | ConvertTo-Json | Set-Content (Join-Path $folder 'snapshot.json')
	Set-Content (Join-Path $folder 'index.html') "<base href=`"/$Area/v$Version/`">"
	Set-Content (Join-Path $folder 'portal.html') '<base href="/"><main class="home">Hot Potato</main>'
	@(@{title = "$Area $Version"; url = "/$Area/v$Version/"}) | ConvertTo-Json -AsArray | Set-Content (Join-Path $folder 'search.json')
	$files = @('favicon.svg', 'mark.svg', 'style.css', 'site.js', 'LICENSE')
	$files += if ($Area -eq 'cli') { @('playground/index.html', 'vm/hotpotato_web.js') } else { @('reference/sdk/index.html', 'reference/targets/index.html') }
	foreach ($file in $files) {
		$path = Join-Path $folder $file
		$null = New-Item -ItemType Directory -Path (Split-Path -Parent $path) -Force
		Set-Content -LiteralPath $path 'fixture'
	}
}

function Assert-Redirect([string] $Page, [string] $Expected) {
	$html = Get-Content -LiteralPath (Join-Path $output $Page) -Raw
	if (!$html.Contains("content=`"0; url=$Expected`"")) { throw "Wrong latest-version redirect: $Page" }
}

try {
	New-Snapshot cli 1.0.0 2.0.0
	New-Snapshot cli 1.1.0-beta.1 2.1.0-beta.1
	New-Snapshot sdk 2.0.0 2.0.0
	New-Snapshot sdk 2.0.1 2.0.1
	New-Snapshot sdk 2.1.0-beta.1 2.1.0-beta.1
	$output = Join-Path $root 'site'
	& (Join-Path $PSScriptRoot 'Assemble-Docs.ps1') -Snapshots $source -Output $output
	$landing = Get-Content -LiteralPath (Join-Path $output 'index.html') -Raw
	if (!$landing.Contains('<base href="/">') -or !$landing.Contains('class="home"') -or $landing.Contains('http-equiv="refresh"')) {
		throw 'The portal root must be a version-independent landing page.'
	}
	$search = Get-Content -LiteralPath (Join-Path $output 'search.json') -Raw | ConvertFrom-Json
	if ($search.Count -ne 2 -or 'cli 1.0.0' -notin $search.title -or 'sdk 2.0.1' -notin $search.title) {
		throw 'Portal search must use the latest stable CLI and SDK snapshots.'
	}
	Assert-Redirect 'cli/index.html' '/cli/v1.0.0/getting-started/install/'
	Assert-Redirect 'docs/index.html' '/cli/v1.0.0/getting-started/install/'
	Assert-Redirect 'playground/index.html' '/cli/v1.0.0/playground/'
	Assert-Redirect 'sdk/index.html' '/sdk/v2.0.1/'
	$versions = Get-Content -LiteralPath (Join-Path $output 'versions.json') -Raw | ConvertFrom-Json
	$pairs = @($versions.cli.versions | ForEach-Object { "{0}:{1}" -f $_.version, $_.sdkVersion })
	if ($pairs.Count -ne 2 -or '1.0.0:2.0.0' -notin $pairs -or '1.1.0-beta.1:2.1.0-beta.1' -notin $pairs) {
		throw 'Compiler/SDK pairing metadata is incorrect.'
	}
	Write-Host 'Documentation routing and toolchain catalog passed.'
}
finally {
	# Only the uniquely named fixture directory created by this test is disposable.
	$resolved = (Resolve-Path -LiteralPath $root).Path
	if ($resolved -eq [IO.Path]::GetFullPath($root) -and (Split-Path -Leaf $resolved) -like 'hotpotato-docs-test-*') {
		Remove-Item -LiteralPath $resolved -Recurse -Force
	}
}
