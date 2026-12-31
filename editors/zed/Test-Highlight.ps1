[CmdletBinding()]
param([string] $TreeSitter = 'tree-sitter')

$ErrorActionPreference = 'Stop'
$root = (git -C $PSScriptRoot rev-parse --show-toplevel).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Cannot locate Hot Potato.' }

function Invoke-TreeSitter([string[]] $Arguments) {
    & $TreeSitter @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Tree-sitter failed: $Arguments" }
}

$version = & $TreeSitter --version
if ($LASTEXITCODE -ne 0 -or $version -notmatch '^tree-sitter 0\.27\.3(?:\s|$)') {
    throw 'Install Tree-sitter CLI 0.27.3.'
}

Push-Location (Join-Path $PSScriptRoot 'grammar')
try {
    Invoke-TreeSitter @('generate', '--abi', '15')
    Invoke-TreeSitter @('test')
    $sources = Get-ChildItem (Join-Path $root 'sdk'), (Join-Path $root 'examples') -Recurse -Filter '*.hp' -File
    Invoke-TreeSitter (@('parse', '--grammar-path', '.', '--quiet') + $sources.FullName)
    $sample = Join-Path $root 'examples/projects/event-monitor/src/Sensor.hp'
    Invoke-TreeSitter @('highlight', '--grammar-path', '.', '--check', '--quiet', $sample) | Out-Null
    Invoke-TreeSitter @('query', '--grammar-path', '.', '../languages/hot-potato/brackets.scm', $sample, '--quiet')
    $indents = Invoke-TreeSitter @('query', '--grammar-path', '.', '../languages/hot-potato/indents.scm', $sample)
    foreach ($capture in 'indent', 'start', 'end') {
        if (-not ($indents -match (' - ' + $capture + ','))) {
            throw "Missing indentation capture: $capture"
        }
    }
    $main = Join-Path $root 'examples/projects/event-monitor/src/Main.hp'
    $captures = Invoke-TreeSitter @('query', '--grammar-path', '.', '../languages/hot-potato/highlights.scm', $main)
    $typeCaptures = $captures | Where-Object { $_ -match ' - type, ' } | Sort-Object -Unique
    foreach ($type in 'StatefulComponent', 'ApplicationState', 'ComponentState', 'List', 'ComponentDescription', 'Sensor', 'Heartbeat', 'Application') {
        $expected = [regex]::Matches([IO.File]::ReadAllText($main), "\b$([regex]::Escape($type))\b").Count
        if (@($typeCaptures -match ('text: `' + [regex]::Escape($type) + '`$')).Count -ne $expected) {
            throw "Missing type highlight: $type"
        }
    }
    foreach ($value in 'Changed', 'Period', 'OnReading', 'latest') {
        if ($typeCaptures -match ('text: `' + [regex]::Escape($value) + '`$')) {
            throw "Unexpected type highlight: $value"
        }
    }
    $docSample = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString() + '.hp')
    try {
        [IO.File]::WriteAllLines($docSample, @(
            '/// Draw [canvas] and [Timer.Create].',
            '/// Ordinary [link](https://example.com), [label][target], `[code]`, and \[escaped].',
            '// Regular [comment].',
            'public void Draw() {}'
        ))
        $docCaptures = Invoke-TreeSitter @('query', '--grammar-path', '.', '../languages/hot-potato/highlights.scm', $docSample)
        $links = @($docCaptures -match ' - link_text,')
        if ($links.Count -ne 2 -or -not ($links -match '\[canvas\]') -or -not ($links -match '\[Timer\.Create\]')) {
            throw 'Unexpected documentation identifier reference captures.'
        }
    } finally {
        Remove-Item -LiteralPath $docSample
    }
    Write-Output "Validated $($sources.Count) SDK and example files."
} finally {
    Pop-Location
}
