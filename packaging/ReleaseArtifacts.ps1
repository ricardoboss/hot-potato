# Shared build identity, artifact integrity and standard-library notices.
function Get-ReleaseIdentity([string] $RepositoryRoot) {
	$revision = (git -C $RepositoryRoot rev-parse HEAD).Trim()
	if ($LASTEXITCODE -ne 0 -or $revision -notmatch '^[a-f0-9]{40}$') { throw 'Cannot determine the Git source revision.' }
	$dirty = git -C $RepositoryRoot status --porcelain --untracked-files=normal -- . ':(exclude)HotPotato.slnx'
	if ($LASTEXITCODE -ne 0 -or $dirty) { throw 'Commit source and packaging changes before building a release.' }
	$Version = (Get-Content (Join-Path $RepositoryRoot 'VERSION') -Raw).Trim()
	if ($Version -notmatch '^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$') { throw 'Invalid package version.' }
	$buildVersion = "$Version+$($revision.Substring(0, 8))"
	return @{ version = $Version; buildVersion = $buildVersion; sourceRevision = $revision }
}

function Invoke-Checked([string] $Program, [string[]] $Arguments) {
	& $Program @Arguments
	if ($LASTEXITCODE -ne 0) { throw "$Program exited with code $LASTEXITCODE." }
}

function Initialize-ArtifactDirectory([string] $Directory) {
	$directory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Directory)
	if (Test-Path -LiteralPath $directory) {
		if (!(Test-Path -LiteralPath $directory -PathType Container) -or
			@(Get-ChildItem -LiteralPath $directory -Force).Count -ne 0) {
			throw "Artifact directory must be empty: $directory"
		}
	}
	else { $null = New-Item -ItemType Directory -Force -Path $directory }
	return $directory
}

function Get-FileHashes([string] $Directory, [string] $Exclude = '') {
	Get-ChildItem -LiteralPath $Directory -Recurse -File -Force | Sort-Object FullName | ForEach-Object {
		$relative = [IO.Path]::GetRelativePath($Directory, $_.FullName).Replace('\','/')
		if ($relative -ne $Exclude) {
			@{ path = $relative; sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
		}
	}
}

function Write-ChecksumFile([string] $Path, [string[]] $Lines) {
	[IO.File]::WriteAllText($Path, ($Lines -join "`n") + "`n", [Text.Encoding]::ASCII)
}

function Write-ArtifactManifest([string] $Directory, [hashtable] $Identity, [string] $Kind) {
	$manifest = $Identity.Clone()
	$manifest.kind = $Kind
	$manifest.files = @(Get-FileHashes $Directory 'artifact.json')
	$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Directory 'artifact.json') -Encoding utf8
}

function Confirm-ArtifactManifest([string] $Directory, [hashtable] $Identity, [string] $Kind) {
	$directory = (Resolve-Path -LiteralPath $Directory).Path
	$manifest = Get-Content -LiteralPath (Join-Path $directory 'artifact.json') -Raw | ConvertFrom-Json -AsHashtable
	if ($manifest.kind -cne $Kind -or $manifest.sourceRevision -cne $Identity.sourceRevision -or
		$manifest.version -cne $Identity.version -or $manifest.buildVersion -cne $Identity.buildVersion) {
		throw "Wrong source revision, version or kind for artifact $directory."
	}

	$expected = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
	foreach ($entry in $manifest.files) {
		$expected.Add([string]$entry.path, [string]$entry.sha256)
	}
	$files = @(Get-FileHashes $directory 'artifact.json')
	if ($files.Count -ne $expected.Count) { throw "Unexpected file count in artifact $directory." }
	foreach ($file in $files) {
		if (!$expected.ContainsKey($file.path) -or $expected[$file.path] -cne $file.sha256) {
			throw "Integrity check failed for artifact file $($file.path)."
		}
	}
	return $directory
}

function Copy-SdkPayload([string] $RepositoryRoot, [string] $Destination) {
	$source = Join-Path $RepositoryRoot 'sdk'
	$null = New-Item -ItemType Directory -Path $Destination
	Copy-Item -LiteralPath (Join-Path $source 'VERSION') -Destination $Destination
	Get-ChildItem -LiteralPath $source -File -Filter '*.hp' | Copy-Item -Destination $Destination
	Copy-Item -LiteralPath (Join-Path $source 'targets') -Destination $Destination -Recurse
	if (Test-Path -LiteralPath (Join-Path $source 'docs')) {
		Copy-Item -LiteralPath (Join-Path $source 'docs') -Destination $Destination -Recurse
	}
}

function Copy-RustNotice([string] $Sysroot, [string] $Destination) {
	$copyright = @('share/doc/rust/COPYRIGHT-library.html', 'lib/rustlib/src/rust/COPYRIGHT-library.html') |
		ForEach-Object { Join-Path $Sysroot $_ } | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
	if (!$copyright) { throw "Missing Rust standard library notices in $Sysroot." }
	Copy-Item -LiteralPath $copyright -Destination $Destination
}
