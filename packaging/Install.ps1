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
$root = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($InstallRoot)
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

function Compare-Release([string] $Left, [string] $Right) {
	$leftVersion = ($Left -split '\+', 2)[0] -split '-', 2
	$rightVersion = ($Right -split '\+', 2)[0] -split '-', 2
	$core = ([version]$leftVersion[0]).CompareTo([version]$rightVersion[0])
	if ($core -ne 0) { return $core }
	if ($leftVersion.Count -ne $rightVersion.Count) {
		return $rightVersion.Count.CompareTo($leftVersion.Count)
	}
	if ($leftVersion.Count -eq 2) {
		$leftParts = $leftVersion[1].Split('.')
		$rightParts = $rightVersion[1].Split('.')
		for ($i = 0; $i -lt [Math]::Min($leftParts.Count, $rightParts.Count); $i++) {
			$l = $leftParts[$i]
			$r = $rightParts[$i]
			$ln = $l -match '^\d+$'
			$rn = $r -match '^\d+$'
			if ($ln -and $rn) {
				$comparison = $l.Length.CompareTo($r.Length)
				if ($comparison -eq 0) { $comparison = [String]::CompareOrdinal($l, $r) }
			}
			elseif ($ln -ne $rn) { $comparison = $rn.CompareTo($ln) }
			else { $comparison = [String]::CompareOrdinal($l, $r) }
			if ($comparison -ne 0) { return $comparison }
		}
		$count = $leftParts.Count.CompareTo($rightParts.Count)
		if ($count -ne 0) { return $count }
	}
	return 0
}

$latest = Get-Item -LiteralPath $version
if (Test-Path -LiteralPath $current) {
	$currentItem = Get-Item -LiteralPath $current -Force
	if ($currentItem.LinkType -ne 'Junction') { throw 'Refusing to replace a non-junction current directory.' }
	$active = Get-Item -LiteralPath @($currentItem.Target)[0] -ErrorAction SilentlyContinue
	if ($active -and $active.Parent.FullName -eq $versions -and
		$active.Name -match '^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?\+[a-f0-9]{8}$' -and
		(Test-Path -LiteralPath (Join-Path $active.FullName 'release.json') -PathType Leaf) -and
		(Test-Path -LiteralPath (Join-Path $active.FullName 'bin/hotpotato.exe') -PathType Leaf) -and
		(Compare-Release $active.Name $latest.Name) -gt 0) { $latest = $active }
}
foreach ($candidate in Get-ChildItem -LiteralPath $versions -Directory) {
	if ($candidate.Name -notmatch '^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?\+[a-f0-9]{8}$' -or
		!(Test-Path -LiteralPath (Join-Path $candidate.FullName 'release.json') -PathType Leaf) -or
		!(Test-Path -LiteralPath (Join-Path $candidate.FullName 'bin\hotpotato.exe') -PathType Leaf)) { continue }
	if ((Compare-Release $candidate.Name $latest.Name) -gt 0) { $latest = $candidate }
}

if (Test-Path -LiteralPath $current) {
	$item = Get-Item -LiteralPath $current -Force
	if ($item.LinkType -ne 'Junction') { throw 'Refusing to replace a non-junction current directory.' }
	$previous = Join-Path $root ('.previous-' + [Guid]::NewGuid().ToString('N'))
	Move-Item -LiteralPath $current -Destination $previous
}
else { $previous = $null }

try {
	$null = New-Item -ItemType Junction -Path $current -Target $latest.FullName
}
catch {
	if ($previous) { Move-Item -LiteralPath $previous -Destination $current }
	throw
}

if ($previous) {
	if ((Get-Item -LiteralPath $previous -Force).LinkType -ne 'Junction') { throw 'Refusing to delete a non-junction previous directory.' }
	# Windows PowerShell 5.1 cannot reliably remove a moved junction with Remove-Item.
	[IO.Directory]::Delete($previous, $false)
}
$bin = Join-Path $current 'bin'
if (!$NoPath) {
	$path = [Environment]::GetEnvironmentVariable('Path', 'User')
	if (($path -split ';') -notcontains $bin) {
		[Environment]::SetEnvironmentVariable('Path', (($path, $bin | Where-Object { $_ }) -join ';'), 'User')
	}
	if (($env:Path -split ';') -notcontains $bin) { $env:Path += ";$bin" }
}
Write-Host "Hot Potato $($manifest.buildVersion) installed at $version"
Write-Host "Active CLI: $($latest.Name)"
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
