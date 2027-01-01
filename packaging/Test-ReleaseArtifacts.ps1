Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReleaseArtifacts.ps1')

function Assert-Rejected([scriptblock] $Action) {
	try { & $Action | Out-Null }
	catch { return }

	throw 'Expected artifact validation to fail.'
}

$root = Join-Path ([IO.Path]::GetTempPath()) ('hotpotato-artifacts-' + [Guid]::NewGuid().ToString('N'))
try {
	$null = New-Item -ItemType Directory -Path $root
	Push-Location $root
	try {
		$artifact = Initialize-ArtifactDirectory 'nested/host'
		if ($artifact -ne (Join-Path $root 'nested/host')) { throw 'Relative artifact path ignored the current directory.' }
	}
	finally { Pop-Location }
	$identity = @{ version = '0.1.1'; buildVersion = '0.1.1+12345678'; sourceRevision = '1234567890123456789012345678901234567890' }
	$null = New-Item -ItemType Directory -Path (Join-Path $artifact 'payload')
	$file = Join-Path $artifact 'payload/tool'
	Set-Content -LiteralPath $file -Value 'binary payload'
	Write-ArtifactManifest $artifact $identity 'windows-host'
	if ((Confirm-ArtifactManifest $artifact $identity 'windows-host') -ne $artifact) { throw 'Incorrect verified directory.' }

	Assert-Rejected { Initialize-ArtifactDirectory $artifact }
	Assert-Rejected { Confirm-ArtifactManifest $artifact $identity 'esp32-firmware' }
	$otherRevision = $identity.Clone()
	$otherRevision.sourceRevision = 'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa'
	Assert-Rejected { Confirm-ArtifactManifest $artifact $otherRevision 'windows-host' }
	$extra = Join-Path $artifact 'unexpected'
	Set-Content -LiteralPath $extra -Value 'extra'
	Assert-Rejected { Confirm-ArtifactManifest $artifact $identity 'windows-host' }
	Remove-Item -LiteralPath $extra
	Set-Content -LiteralPath $file -Value 'modified payload'
	Assert-Rejected { Confirm-ArtifactManifest $artifact $identity 'windows-host' }
	$checksumFile = Join-Path $root 'payload.sha256'
	Write-ChecksumFile $checksumFile @('first checksum', 'second checksum')
	if ([IO.File]::ReadAllText($checksumFile) -cne "first checksum`nsecond checksum`n") { throw 'Checksum file must use LF.' }
	Write-Host 'Artifact integrity regressions passed.'
}
finally {
	if (Test-Path -LiteralPath $root) {
		$resolved = (Resolve-Path -LiteralPath $root).Path
		if ($resolved -ne $root -or [IO.Path]::GetFileName($resolved) -notmatch '^hotpotato-artifacts-[a-f0-9]{32}$') { throw 'Unexpected temporary test directory.' }
		Remove-Item -LiteralPath $resolved -Recurse -Force
	}
}
