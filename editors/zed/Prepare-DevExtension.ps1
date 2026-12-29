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
$manifest = @"
id = "hot-potato"
name = "Hot Potato"
version = "0.1.0"
schema_version = 1
authors = ["Hot Potato contributors"]
description = "Language support for Hot Potato"
repository = "$uri"

[grammars.hot_potato]
repository = "$uri"
rev = "$revision"
path = "$grammar"

[language_servers.hot-potato]
name = "Hot Potato"
languages = ["Hot Potato"]

[language_servers.hot-potato.language_ids]
"Hot Potato" = "hot-potato"
"@
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'extension.toml'), $manifest + "`n", [Text.UTF8Encoding]::new($false))
Write-Output $PSScriptRoot
