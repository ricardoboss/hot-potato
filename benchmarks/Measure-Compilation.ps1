[CmdletBinding()]
param(
    [string] $Cli = 'hotpotato',
    [string] $BaselineCli,
    [int[]] $FunctionCounts = @(187, 750),
    [ValidateRange(1, 20)] [int] $Repeats = 3
)

$ErrorActionPreference = 'Stop'
$hp = (Get-Command $Cli -CommandType Application).Source
$baseline = if ($BaselineCli) { (Get-Command $BaselineCli -CommandType Application).Source }
$sdk = ((& $hp --version) -split '\+')[0].Trim()
if ($LASTEXITCODE -ne 0) { throw 'Could not read the CLI SDK version.' }

$root = [IO.Directory]::CreateTempSubdirectory('hp-compilation-bench-').FullName
Write-Output "Benchmark directory: $root"

function Measure-Build([string] $Executable, [string] $Directory) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $output = & $Executable build $Directory 2>&1
    $ms = [math]::Round($watch.Elapsed.TotalMilliseconds, 1)
    if ($LASTEXITCODE -ne 0) { throw ($output -join "`n") }

    $image = Join-Path $Directory 'build/debug/bench.hpbc'
    return @{
        Milliseconds = $ms
        Hash = (Get-FileHash -LiteralPath $image).Hash
        Bytes = (Get-Item -LiteralPath $image).Length
    }
}

foreach ($count in $FunctionCounts) {
    for ($sample = 1; $sample -le $Repeats; $sample++) {
        $fixture = Join-Path $root "$count-$sample"
        $project = Join-Path $fixture 'app'
        $library = Join-Path $fixture 'math'
        $src = Join-Path $project 'src'
        [void][IO.Directory]::CreateDirectory($src)
        [void][IO.Directory]::CreateDirectory((Join-Path $library 'src'))

        [IO.File]::WriteAllText((Join-Path $project 'hotpotato.toml'), @"
[project]
name = "bench"
version = "0.1.0"
sdk = "$sdk"
type = "application"
namespace = "Bench"
[dependencies]
math = { path = "../math" }
"@)
        [IO.File]::WriteAllText((Join-Path $library 'hotpotato.toml'), @"
[project]
name = "math"
version = "0.1.0"
sdk = "$sdk"
type = "library"
namespace = "BenchMath"
"@)
        $helper = Join-Path $library 'src/Helper.hp'
        [IO.File]::WriteAllText($helper, 'public i32 Offset(i32 x) { return x * 3 + 1; }')
        $main = Join-Path $src 'Main.hp'
        $anchor = @'
import Core.Components;
class Application : StatelessComponent {}
[EntryPoint, NonBlocking]
public ComponentDescription Start() { return new Application(); }
[NonBlocking]
public i32 Answer() { return F0000(1) + 100; }
'@
        [IO.File]::WriteAllText($main, $anchor)

        $groups = 0..3 | ForEach-Object { [Text.StringBuilder]::new('import BenchMath;' + "`n") }
        for ($i = 0; $i -lt $count; $i++) {
            $name = 'F{0:D4}' -f $i
            $code = if ($i -eq 0) {
                "public i32 $name(i32 x) { return Offset(x); }"
            } else {
                "public i32 $name(i32 x) { var y = F0000(x + $i); if (y < 1000) { return y + 3; } return y - 3; }"
            }
            [void]$groups[$i % 4].AppendLine($code)
        }
        for ($i = 0; $i -lt 4; $i++) {
            [IO.File]::WriteAllText((Join-Path $src "Group$i.hp"), $groups[$i].ToString())
        }

        $clean = if ($baseline) { Measure-Build $baseline $project }
        $cold = Measure-Build $hp $project
        $warm = Measure-Build $hp $project
        if ($cold.Hash -ne $warm.Hash -or ($clean -and $clean.Hash -ne $warm.Hash)) {
            throw 'Cold and cached images differ.'
        }

        [IO.File]::WriteAllText($main, $anchor.Replace('+ 100;', '+ 101;'))
        $local = Measure-Build $hp $project

        [IO.File]::WriteAllText($helper, 'public i32 Offset(i32 x) { return x * 3 + 2; }')
        $dependencyBody = Measure-Build $hp $project

        [IO.File]::WriteAllText($helper, 'public i32 Offset(i32 value) { return value * 3 + 2; }')
        $dependencyApi = Measure-Build $hp $project
        if ($dependencyApi.Hash -ne $dependencyBody.Hash) {
            throw 'Renaming an unused parameter label changed the linked image.'
        }
        if ($baseline -and (Measure-Build $baseline $project).Hash -ne $dependencyApi.Hash) {
            throw 'Edited cached image differs from the baseline.'
        }

        [pscustomobject]@{
            functions = $count
            bytes = $warm.Bytes
            baselineMs = if ($clean) { $clean.Milliseconds }
            coldMs = $cold.Milliseconds
            warmMs = $warm.Milliseconds
            localEditMs = $local.Milliseconds
            libraryBodyMs = $dependencyBody.Milliseconds
            libraryApiMs = $dependencyApi.Milliseconds
        }
    }
}
