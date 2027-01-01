[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ('hotpotato-upgrade-' + [Guid]::NewGuid().ToString('N'))
$install = Join-Path $root 'install'
$bundle = Join-Path $root 'bundle'
$payload = Join-Path $bundle 'payload/bin'
$null = New-Item -ItemType Directory -Path $payload -Force
$launcher = Join-Path $payload 'hotpotato.exe'
Set-Content -LiteralPath $launcher -Value 'test payload'
$hash = (Get-FileHash -LiteralPath $launcher -Algorithm SHA256).Hash
$installer = Join-Path $bundle 'Install.ps1'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Install.ps1') -Destination $installer

try {
	foreach ($build in @(
		@{ Version = '0.1.0'; Revision = 'f' * 40; Active = '0.1.0+ffffffff' }
		@{ Version = '0.1.0'; Revision = '1' * 40; Active = '0.1.0+11111111' }
		@{ Version = '0.1.0'; Revision = '1' * 40; Active = '0.1.0+11111111' }
		@{ Version = '0.0.9'; Revision = '2' * 40; Active = '0.1.0+11111111' }
	)) {
		$revision = $build.Revision
		$version = "$($build.Version)+$($revision.Substring(0, 8))"
		@{
			version = $build.Version
			buildVersion = $version
			sourceRevision = $revision
			platform = 'win-x64'
			files = @(@{ path = 'bin/hotpotato.exe'; sha256 = $hash })
		} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $bundle 'release.json')

		& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $installer -InstallRoot $install -NoPath -NoCompletion
		if ($LASTEXITCODE -ne 0) { throw 'Upgrade or reinstall failed.' }
		$current = Get-Item -LiteralPath (Join-Path $install 'current') -Force
		if ($current.LinkType -ne 'Junction' -or $current.Target -notcontains (Join-Path $install "versions/$($build.Active)")) {
			throw "Expected active build $($build.Active)."
		}
		if (Get-ChildItem -LiteralPath $install -Filter '.previous-*' -Force) { throw 'Previous junction was not removed.' }
	}

	foreach ($version in '0.1.0+ffffffff', '0.1.0+11111111') {
		$path = Join-Path $install "versions/$version/bin/hotpotato.exe"
		if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $hash) { throw 'Upgrade damaged previous payload.' }
	}
	Write-Host 'Installation, same-version upgrade, downgrade and reinstall passed.'
}
finally {
	# Remove only this test's known junctions before deleting its isolated fixture.
	if (Test-Path -LiteralPath $install) {
		foreach ($item in Get-ChildItem -LiteralPath $install -Force | Where-Object LinkType -eq 'Junction') {
			[IO.Directory]::Delete($item.FullName, $false)
		}
	}
	$resolved = (Resolve-Path -LiteralPath $root).Path
	$parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
	if (!$resolved.StartsWith($parent, [StringComparison]::OrdinalIgnoreCase) -or $resolved -ne $root) { throw 'Unexpected fixture path.' }
	Remove-Item -LiteralPath $resolved -Recurse -Force
}
