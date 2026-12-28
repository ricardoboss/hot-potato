[CmdletBinding()]
param(
    [string] $Cli = 'hotpotato',
    [string] $Port,
    [string] $OutputDirectory,
    [int[]] $DeviceFunctionCounts = @(6, 24, 47, 94, 141, 187),
    [int[]] $HostFunctionCounts = @(376, 565, 660, 750),
    [ValidateRange(1, 20)] [int] $Repeats = 3
)

$ErrorActionPreference = 'Stop'
$hp = (Get-Command $Cli -CommandType Application).Source
$sdk = ((& $hp --version) -split '\+')[0].Trim()
if ($LASTEXITCODE -ne 0) { throw 'Could not read the CLI SDK version.' }
if ($OutputDirectory) {
    $root = [IO.Path]::GetFullPath($OutputDirectory)
    if (Test-Path -LiteralPath $root) { throw "Output directory already exists: $root" }
    [void][IO.Directory]::CreateDirectory($root)
} else {
    $root = [IO.Directory]::CreateTempSubdirectory('hp-upload-bench-').FullName
}
Write-Output "Benchmark directory: $root"

function Make-Project([string]$name,[int]$count) {
  $dir=Join-Path $root $name
  $src=Join-Path $dir 'src'
  [void][IO.Directory]::CreateDirectory($src)
  $manifest="[project]`nname = `"bench`"`nversion = `"0.1.0`"`nsdk = `"$sdk`"`ntype = `"application`"`nnamespace = `"Bench`"`n"
  [IO.File]::WriteAllText((Join-Path $dir 'hotpotato.toml'),$manifest)
  Set-Anchor $dir 100
  $groups=0..3 | ForEach-Object { [Text.StringBuilder]::new() }
  for($i=0;$i -lt $count;$i++){
    $f='F{0:D4}' -f $i
    if($i -eq 0){ $code="public i32 $f(i32 x) { return x * 3 + 1; }" }
    else { $code="public i32 $f(i32 x) { var y = F0000(x + $i); if (y < 1000) { return y + 3; } return y - 3; }" }
    [void]$groups[$i%4].AppendLine($code)
  }
  for($i=0;$i -lt 4;$i++){[IO.File]::WriteAllText((Join-Path $src "Group$i.hp"),$groups[$i].ToString())}
  return $dir
}
function Build-Measure([string]$directory) {
  $sw=[Diagnostics.Stopwatch]::StartNew()
  $output=& $hp build $directory 2>&1
  $ms=$sw.Elapsed.TotalMilliseconds
  if($LASTEXITCODE -ne 0){throw ($output -join "`n")}
  $image=Join-Path $directory 'build/debug/bench.hpbc'
  return @{ bytes=(Get-Item -LiteralPath $image).Length; ms=[math]::Round($ms,1) }
}

$results=[Collections.Generic.List[object]]::new()
$hostResults=[Collections.Generic.List[object]]::new()
function Set-Anchor([string]$dir,[int]$value){
  [IO.File]::WriteAllText((Join-Path $dir 'src/Main.hp'), @"
import Core.Components;

class Application : StatelessComponent {
    protected override List<ComponentDescription> DescribeChildren() { return []; }
}

[EntryPoint, NonBlocking]
public ComponentDescription Start() {
    return new Application();
}

[NonBlocking]
public i32 Answer() { return F0000(1) + $value; }
"@)
}
function Run-Watch([string]$directory,[int]$functions,[long]$bytes,[bool]$full) {
  $mode=if($full){'full'}else{'patch'}
  $out=Join-Path $root "watch-$functions-$mode.out"
  $err=Join-Path $root "watch-$functions-$mode.err"
  $initial=if($full){100}else{200}
  Set-Anchor $directory $initial
  $arguments=@('watch', ('"' + $directory + '"'), '--trace-protocol','--invoke','Bench.Answer')
  if ($Port) { $arguments += @('--port', $Port) }
  if($full){$arguments+='--full'}
  $process=Start-Process -FilePath $hp -ArgumentList $arguments -RedirectStandardOutput $out -RedirectStandardError $err -WindowStyle Hidden -PassThru
  try {
    for($i=0;$i -le $Repeats;$i++) {
      if($i -gt 0){Set-Anchor $directory ($initial+$i)}
      Wait-Transfer $process $out $err ($i+1) ($initial+$i+4) $functions $bytes $mode $(if($i -eq 0){'first'}else{'small'})
    }
    if (!$full -and $functions -gt 1) {
      foreach($file in @(Get-ChildItem -LiteralPath (Join-Path $directory 'src') -Filter 'Group*.hp')){
        $text=[IO.File]::ReadAllText($file.FullName)
        [IO.File]::WriteAllText($file.FullName,$text.Replace('return y + 3;', 'return y + 4;'))
      }
      Wait-Transfer $process $out $err ($Repeats+2) ($initial+$Repeats+4) $functions $bytes $mode 'distributed'
    }
  } finally {
    if(!$process.HasExited){Stop-Process -Id $process.Id; $process.WaitForExit()}
    Start-Sleep -Milliseconds 200
  }
}
function Wait-Transfer($process,$out,$err,[int]$count,[int]$expected,[int]$functions,[long]$bytes,[string]$mode,[string]$kind) {
  $timer=[Diagnostics.Stopwatch]::StartNew()
  while ($timer.Elapsed.TotalSeconds -lt 30){
    $o=Get-Content -LiteralPath $out -Raw -ErrorAction SilentlyContinue
    $e=Get-Content -LiteralPath $err -Raw -ErrorAction SilentlyContinue
    if($null -eq $o){$o=''}
    if($null -eq $e){$e=''}
    $uploadRecords=[regex]::Matches($o,'(?m)^(Uploaded (\d+)(?:-byte patch| bytes)|Unchanged) \((\d+) ms compile \+ upload\)\r?$')
    $answers=[regex]::Matches($o,'(?m)^\d+\r?$')
    $responses=[regex]::Matches($e,'(?m)ApplicationChanged: [a-f0-9]+ · (\d+) ms')
    if($uploadRecords.Count -ge $count -and $answers.Count -ge $count){
      $m=$uploadRecords[$count-1]
      $sent=if($m.Groups[2].Success){[int]$m.Groups[2].Value}else{0}
      $transferKind=if($m.Value -match '-byte patch'){'patch'}elseif($sent -gt 0){'full'}else{'unchanged'}
      if([int]$answers[$count-1].Value.Trim() -ne $expected){throw "Unexpected invocation result: $($answers[$count-1].Value), expected $expected"}
      $responseIndex=0
      for($j=0;$j -lt $count;$j++){if($uploadRecords[$j].Groups[2].Success){$responseIndex++}}
      $wire=if($sent -gt 0 -and $responses.Count -ge $responseIndex){[int]$responses[$responseIndex-1].Groups[1].Value}else{$null}
      $record=[pscustomobject]@{functions=$functions; imageBytes=$bytes; watchMode=$mode; edit=$kind; transfer=$transferKind; sentBytes=$sent; totalMs=[int]$m.Groups[3].Value; wireMs=$wire}
      $results.Add($record)
      Write-Output ($record|ConvertTo-Json -Compress)
      return
    }
    if($process.HasExited){throw "Watch exited: $o `n $e"}
    Start-Sleep -Milliseconds 20
  }
  throw "Timed out waiting for $count uploads: $o `n $e"
}
foreach ($n in $DeviceFunctionCounts){
  $dir=Make-Project "size-$n" $n
  $cold=Build-Measure $dir
  $times=@(1..$Repeats | ForEach-Object{(Build-Measure $dir).ms})
  $hostRecord=[pscustomobject]@{functions=$n;bytes=$cold.bytes;coldMs=$cold.ms;repeatMs=$times}
  $hostResults.Add($hostRecord)
  "HOST $($hostRecord|ConvertTo-Json -Compress)"
  Run-Watch $dir $n $cold.bytes $true
  Run-Watch $dir $n $cold.bytes $false
  $results | Export-Csv -LiteralPath (Join-Path $root 'transfers.csv') -NoTypeInformation
}
foreach ($n in $HostFunctionCounts){
  $dir=Make-Project "host-$n" $n
  $cold=Build-Measure $dir
  $times=@(1..$Repeats | ForEach-Object{(Build-Measure $dir).ms})
  $hostRecord=[pscustomobject]@{functions=$n;bytes=$cold.bytes;coldMs=$cold.ms;repeatMs=$times}
  $hostResults.Add($hostRecord)
  "HOST $($hostRecord|ConvertTo-Json -Compress)"
}
$hostResults | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $root 'host.json')
"Benchmark complete: $root"
