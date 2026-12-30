[CmdletBinding()]
param(
	[Parameter(Mandatory)] [string] $Port,
	[string] $HotPotato = 'hotpotato',
	[switch] $ConfirmVisual
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$hp = (Get-Command $HotPotato -CommandType Application | Select-Object -First 1).Source
$source = Join-Path $root 'examples/device/Display.hp'

function Invoke-Checked([string[]] $Arguments) {
	& $hp @Arguments
	if ($LASTEXITCODE -ne 0) { throw "Hot Potato exited with code $LASTEXITCODE." }
}

function Read-Counter([string] $Name) {
	$value = Invoke-Checked @('invoke', "DisplayDemo.$Name", '--port', $Port)
	return [int]$value
}

function Confirm-Glass([string] $Observation) {
	Write-Output $Observation
	if ($ConfirmVisual -and (Read-Host 'Did the glass visibly change as described? (y/n)') -ne 'y') {
		throw 'Physical display confirmation failed.'
	}
}

function Wait-Update([int] $Previous, [int] $ExpectedMode) {
	$deadline = [DateTime]::UtcNow.AddSeconds(25)
	$startTicks = Read-Counter 'Ticks'
	do {
		Start-Sleep -Milliseconds 500
		if ((Read-Counter 'Errors') -gt 0) {
			throw 'Display completion reported an error.'
		}
		if ((Read-Counter 'Completed') -gt $Previous) {
			$mode = Read-Counter 'LastMode'
			$elapsed = Read-Counter 'LastRefreshMs'
			$ticks = (Read-Counter 'Ticks') - $startTicks
			if ($ExpectedMode -ge 0 -and $mode -ne $ExpectedMode) {
				throw "Expected refresh mode $ExpectedMode, got $mode."
			}
			if ($mode -eq 1 -and $ticks -lt 1) {
				throw 'Dispatcher made no progress during full refresh.'
			}
			Write-Output "Mode $mode : $elapsed ms, $ticks timer callbacks"
			return
		}
	} while ([DateTime]::UtcNow -lt $deadline)
	throw 'Display update did not finish in time.'
}

Invoke-Checked @('upload', $source, '--target', 'lilygo-t5-v2-4-q299-a', '--port', $Port, '--restart', '--trace-protocol')
Wait-Update 0 -1
$previous = Read-Counter 'Completed'
Invoke-Checked @('invoke', 'DisplayDemo.ForceFull', '--port', $Port) | Out-Null
Wait-Update $previous 1

$previous = Read-Counter 'Completed'
Invoke-Checked @('invoke', 'DisplayDemo.Select', '1', '--port', $Port) | Out-Null
Wait-Update $previous 1
Confirm-Glass 'Visually confirm the checkerboard replaced the text.'

$previous = Read-Counter 'Completed'
Invoke-Checked @('invoke', 'DisplayDemo.Select', '2', '--port', $Port) | Out-Null
Wait-Update $previous 1
Confirm-Glass 'Visually confirm the small square replaced the checkerboard.'

$previous = Read-Counter 'Completed'
Invoke-Checked @('invoke', 'DisplayDemo.Select', '3', '--port', $Port) | Out-Null
Wait-Update $previous 2
Confirm-Glass 'Visually confirm the square moved and the old square disappeared.'

$previous = Read-Counter 'Completed'
Invoke-Checked @('invoke', 'DisplayDemo.Select', '2', '--port', $Port) | Out-Null
Wait-Update $previous 2
Confirm-Glass 'Visually confirm the square moved back.'

$previous = Read-Counter 'Completed'
Invoke-Checked @('invoke', 'DisplayDemo.Select', '2', '--port', $Port) | Out-Null
Wait-Update $previous 0

$previous = Read-Counter 'Completed'
Invoke-Checked @('invoke', 'DisplayDemo.ForceFull', '--port', $Port) | Out-Null
Wait-Update $previous 1
if ($ConfirmVisual) {
	Write-Output 'Protocol and physical visual checks passed.'
} else {
	Write-Output 'Protocol checks passed. Physical visual confirmation was not performed.'
}
