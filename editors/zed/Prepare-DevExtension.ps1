[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repository = (git -C $PSScriptRoot rev-parse --show-toplevel).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Cannot locate the Hot Potato repository.' }
$revision = (git -C $repository rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $revision -notmatch '^[a-f0-9]{40}$') { throw 'Cannot determine the grammar revision.' }
$grammar = 'editors/zed/grammar'
git -C $repository cat-file -e "${revision}:${grammar}/src/parser.c"
if ($LASTEXITCODE -ne 0) { throw 'Generate and commit the Tree-sitter parser before preparing the extension.' }
$uri = [Uri]::new([IO.Path]::GetFullPath($repository)).AbsoluteUri
$manifest = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'extension.toml'))
$manifest = $manifest -replace '(?m)^repository = ".*"$', "repository = `"$uri`""
$manifest = $manifest -replace '(?m)^rev = ".*"$', "rev = `"$revision`""

$destination = Join-Path $PSScriptRoot '.dev-extension'
$null = New-Item -ItemType Directory -Force -Path $destination
foreach ($file in 'Cargo.toml', 'Cargo.lock', 'rustfmt.toml') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $destination -Force
}
foreach ($directory in 'src', 'languages') {
    $target = Join-Path $destination $directory
    $null = New-Item -ItemType Directory -Force -Path $target
    Copy-Item -Path (Join-Path $PSScriptRoot "$directory/*") -Destination $target -Recurse -Force
}

[IO.File]::WriteAllText((Join-Path $destination 'extension.toml'), $manifest, [Text.UTF8Encoding]::new($false))
Write-Output $destination
