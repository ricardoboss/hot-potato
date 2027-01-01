[CmdletBinding()]
param(
	[string] $OutputDirectory,
	[string] $ExpectedTag
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$version = (Get-Content -LiteralPath (Join-Path $root 'sdk/VERSION') -Raw).Trim()
if ($version -notmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*)(?:\.(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*))*)?$') {
	throw 'Invalid SDK semantic version.'
}
if ($ExpectedTag -and $ExpectedTag -cne "sdk/v$version") { throw "SDK tag must be sdk/v$version." }
$revision = (git -C $root rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $revision -notmatch '^[a-f0-9]{40}$') { throw 'Cannot determine SDK source revision.' }

if (!$OutputDirectory) { $OutputDirectory = Join-Path $root 'dist/sdk' }
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$null = New-Item -ItemType Directory -Force -Path $output
$destination = Join-Path $output "hotpotato-sdk-$version.zip"
if (Test-Path -LiteralPath $destination) { throw "Package already exists: $destination" }
$stage = Join-Path $output ('.stage-' + [Guid]::NewGuid().ToString('N'))
$payload = Join-Path $stage 'payload'
$sdk = Join-Path $payload 'sdk'
$null = New-Item -ItemType Directory -Path $sdk
Copy-Item -LiteralPath (Join-Path $root 'sdk/VERSION') -Destination $sdk
Get-ChildItem -LiteralPath (Join-Path $root 'sdk') -File -Filter '*.hp' | Copy-Item -Destination $sdk
Copy-Item -LiteralPath (Join-Path $root 'sdk/targets') -Destination $sdk -Recurse
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Install-Sdk.ps1') -Destination $stage
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $stage

$files = @(Get-ChildItem -LiteralPath $payload -Recurse -File | Sort-Object FullName | ForEach-Object {
	@{ path = [IO.Path]::GetRelativePath($payload, $_.FullName).Replace('\','/'); sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
})
@{ kind = 'sdk'; version = $version; sourceRevision = $revision; files = $files } |
	ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $stage 'release.json') -Encoding utf8
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $destination -CompressionLevel Optimal
$hash = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash
"$hash  $([IO.Path]::GetFileName($destination))" | Set-Content -LiteralPath "$destination.sha256" -Encoding ascii
if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($stage)) -ne $output.TrimEnd('\','/')) {
	throw 'Invalid SDK package staging path.'
}
Remove-Item -LiteralPath $stage -Recurse -Force
Write-Host "SDK bundle: $destination"
