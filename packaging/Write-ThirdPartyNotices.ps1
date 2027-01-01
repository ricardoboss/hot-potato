[CmdletBinding()]
param(
	[Parameter(Mandatory)] [string] $RepositoryRoot,
	[Parameter(Mandatory)] [string] $Destination,
	[Parameter(Mandatory)] [ValidateSet("Host", "Firmware")] [string] $Scope,
	[string] $HostTarget = 'x86_64-pc-windows-msvc',
	[object] $FirmwareMetadata,
	[string] $EspIdfOutput
)

$ErrorActionPreference = 'Stop'
$licenseDirectory = Join-Path $PSScriptRoot 'licenses'
$licenseName = '^(LICENSE|COPYING|NOTICE|THIRD.PARTY.NOTICES)([._-]|$)'
$seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)

function Add-Notice([string] $Title, [string] $Path) {
	$hash = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
	if ($seen.Add($hash)) {
		Add-Content -LiteralPath $Destination -Value ("=== $Title ===" + [Environment]::NewLine + (Get-Content -LiteralPath $Path -Raw)) -Encoding utf8
	}
	else {
		Add-Content -LiteralPath $Destination -Value "=== $Title (license text included above) ===" -Encoding utf8
	}
}

function Add-CargoNotices($Metadata) {
	$nodes = @{}
	foreach ($node in $Metadata.resolve.nodes) { $nodes[$node.id] = $node }
	$pending = [Collections.Generic.Queue[string]]::new()
	$visited = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
	$pending.Enqueue($Metadata.resolve.root)
	while ($pending.Count -gt 0) {
		$id = $pending.Dequeue()
		if (!$visited.Add($id)) { continue }
		foreach ($dependency in $nodes[$id].deps) {
			if (@($dependency.dep_kinds | Where-Object { $null -eq $_.kind }).Count -gt 0) { $pending.Enqueue($dependency.pkg) }
		}
	}
	foreach ($package in ($Metadata.packages | Where-Object { $_.source -and $visited.Contains($_.id) } | Sort-Object name,version)) {
		$directory = Split-Path -Parent $package.manifest_path
		$licenses = @(Get-ChildItem -LiteralPath $directory -File | Where-Object Name -Match $licenseName)
		if ($package.license_file) { $licenses += Get-Item -LiteralPath (Join-Path $directory $package.license_file) }
		if ($licenses.Count -eq 0) {
			$fallback = Join-Path $licenseDirectory "$($package.name)-$($package.version).txt"
			if (Test-Path -LiteralPath $fallback) {
				if ($Scope -eq 'Firmware') { Add-Notice "$($package.name) $($package.version)" $fallback }
				continue
			}
			# Proc-macros execute at build time rather than forming part of the installed runtime.
			if (@($package.targets | Where-Object { $_.kind -contains 'proc-macro' }).Count -gt 0) { continue }
			throw "Missing license notice for $($package.name) $($package.version) ($($package.license))."
		}
		foreach ($license in ($licenses | Sort-Object FullName -Unique)) {
			Add-Notice "$($package.name) $($package.version) / $($license.Name)" $license.FullName
		}
	}
}

if ($Scope -eq 'Host') {
	foreach ($license in (Get-ChildItem -LiteralPath $licenseDirectory -File | Sort-Object Name)) {
		Add-Notice $license.Name $license.FullName
	}

	# Preserve the license and third-party notice files distributed by NuGet, where provided.
	$assets = Get-Content -LiteralPath (Join-Path $RepositoryRoot 'src/HotPotato.Cli/obj/project.assets.json') -Raw | ConvertFrom-Json -AsHashtable
	foreach ($entry in ($assets.libraries.GetEnumerator() | Sort-Object Key)) {
		if ($entry.Value.type -ne 'package') { continue }
		$directory = $assets.packageFolders.Keys | ForEach-Object { Join-Path $_ $entry.Value.path } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
		foreach ($file in $entry.Value.files) {
			if ([IO.Path]::GetFileName($file) -match $licenseName) {
				Add-Notice "$($entry.Key) / $file" (Join-Path $directory $file)
			}
		}
	}

	foreach ($manifest in 'runtime/flasher/Cargo.toml', 'runtime/Cargo.toml') {
		$metadata = cargo metadata --manifest-path (Join-Path $RepositoryRoot $manifest) --format-version 1 --filter-platform $HostTarget --locked | ConvertFrom-Json
		if ($LASTEXITCODE -ne 0) { throw "Could not determine dependencies of $manifest." }
		Add-CargoNotices $metadata
	}
	return
}

if (!$FirmwareMetadata -or !$EspIdfOutput) { throw 'Firmware notices require the configured ESP-IDF build and Cargo metadata.' }
$panelLicense = Join-Path $RepositoryRoot 'runtime/esp32/src/epaper/LICENSE-GxEPD2-calibration.txt'
Add-Notice (Split-Path -Leaf $panelLicense) $panelLicense

Add-CargoNotices $FirmwareMetadata

# ESP-IDF component locations come from the actual configured build, not a local machine path.
$description = Get-Content -LiteralPath (Join-Path $EspIdfOutput 'build/project_description.json') -Raw | ConvertFrom-Json
$idfRoot = [IO.Path]::GetFullPath($description.idf_path)
$prefix = [IO.Path]::TrimEndingDirectorySeparator($idfRoot) + [IO.Path]::DirectorySeparatorChar
$comparison = if ($PSVersionTable.PSEdition -eq 'Desktop' -or $IsWindows) { [StringComparison]::OrdinalIgnoreCase } else { [StringComparison]::Ordinal }
Add-Notice 'ESP-IDF' (Join-Path $idfRoot 'LICENSE')
foreach ($component in ($description.build_component_paths | Where-Object { $_ } | Sort-Object -Unique)) {
	$path = [IO.Path]::GetFullPath($component)
	if (!$path.StartsWith($prefix, $comparison)) { continue }
	foreach ($license in (Get-ChildItem -LiteralPath $path -File -Recurse | Where-Object Name -Match $licenseName | Sort-Object FullName)) {
		Add-Notice "ESP-IDF / $([IO.Path]::GetRelativePath($idfRoot, $license.FullName))" $license.FullName
	}
}
