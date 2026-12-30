[CmdletBinding()]
param(
	[Parameter(Mandatory)] [string] $Port,
	[Parameter(Mandatory)] [string] $ProbeCli,
	[Parameter(Mandatory)] [string] $ProbeImage,
	[string] $Variant = 'display-probe'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ProbeCli = (Resolve-Path -LiteralPath $ProbeCli).Path
$ProbeImage = (Resolve-Path -LiteralPath $ProbeImage).Path

function Invoke-Probe([string[]] $Arguments) {
	& dotnet $ProbeCli @Arguments
	if ($LASTEXITCODE -ne 0) { throw "Probe CLI exited with code $LASTEXITCODE." }
}

function Read-Counter([string] $Name) {
	$value = Invoke-Probe @('invoke', "DisplayProbe.$Name", '--port', $Port)
	return [int]$value
}

function Wait-Update([int] $Previous, [int] $ExpectedMode, [int] $Pattern) {
	$deadline = [DateTime]::UtcNow.AddSeconds(25)
	$startTicks = Read-Counter 'Ticks'
	do {
		Start-Sleep -Milliseconds 500
		if ((Read-Counter 'Errors') -gt 0) {
			throw "Display error $(Read-Counter 'LastError') at phase $(Read-Counter 'LastPhase'); elapsed $(Read-Counter 'ElapsedMs') ms."
		}
		if ((Read-Counter 'Completed') -gt $Previous) {
			$mode = Read-Counter 'LastMode'
			$elapsed = Read-Counter 'LastRefreshMs'
			$ticks = (Read-Counter 'Ticks') - $startTicks
			if ($mode -ne $ExpectedMode -or $ticks -lt 1) {
				throw "Unexpected mode $mode or no dispatcher progress."
			}
			Write-Output "$Variant pattern $Pattern mode $mode : $elapsed ms, $ticks timer callbacks"
			return
		}
	} while ([DateTime]::UtcNow -lt $deadline)
	throw 'Display update did not finish in time.'
}

Invoke-Probe @('upload', $ProbeImage, '--port', $Port, '--restart', '--trace-protocol')
Wait-Update 0 0 0
$before = Read-Counter 'Completed'
Invoke-Probe @('invoke', 'DisplayProbe.Select', '2', '--port', $Port) | Out-Null
Wait-Update $before 0 2
$before = Read-Counter 'Completed'
Invoke-Probe @('invoke', 'DisplayProbe.Select', '3', '--port', $Port) | Out-Null
Wait-Update $before 1 3
Write-Output 'Partial probe completed; inspect the shifted square for ghosting or clipping.'
