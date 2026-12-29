[CmdletBinding()]
param(
	[Parameter(Mandatory)] [string] $Port,
	[string] $HotPotato = 'hotpotato',
	[string] $RestoreProject,
	[string] $PreviousImage,
	[string] $ReleaseMonitorImage
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$hp = (Get-Command $HotPotato -CommandType Application).Source
$sdk = ((& $hp --version) -split '\+')[0].Trim()
if ($LASTEXITCODE -ne 0) { throw 'Could not identify the SDK version.' }

$project = [IO.Directory]::CreateTempSubdirectory('hp-depth-device-').FullName
$source = Join-Path $project 'src/Main.hp'
[void][IO.Directory]::CreateDirectory((Join-Path $project 'src'))
$original = [IO.File]::ReadAllText((Join-Path $root 'runtime/tests/fixtures/DeepLifecycle.hp'))
[IO.File]::WriteAllText($source, $original)
[IO.File]::WriteAllText((Join-Path $project 'hotpotato.toml'), @"
[project]
name = "deep-lifecycle"
version = "0.1.0"
sdk = "$sdk"
type = "application"
namespace = "DeepLifecycle"
"@)

function Invoke-Checked([string[]] $Arguments) {
	& $hp @Arguments
	if ($LASTEXITCODE -ne 0) { throw "Hot Potato exited with code $LASTEXITCODE." }
}

function Read-Counter {
	$value = & $hp invoke DeepLifecycle.Leaf.Count --port $Port
	if ($LASTEXITCODE -ne 0) { throw 'Failed to read the live leaf counter.' }

	return [int]$value
}

function Expect-ReleaseInvocationDenied([string] $Name) {
	$result = & $hp invoke $Name --port $Port 2>&1
	if ($LASTEXITCODE -eq 0 -or ($result -join "`n") -notmatch 'not available for debug invocation') {
		throw "Unexpected Release invocation result: $result"
	}

	Write-Output "Release debug invocation denied: $Name"
}

Invoke-Checked @('build', $project)
Invoke-Checked @('build', $project, '--configuration', 'Release')
$debug = Join-Path $project 'build/debug/deep-lifecycle.hpbc'
$release = Join-Path $project 'build/release/deep-lifecycle.hpbc'

try {
	if ($PreviousImage) {
		Invoke-Checked @('upload', $PreviousImage, '--port', $Port, '--full', '--trace-protocol')
	}
	if ($ReleaseMonitorImage) {
		Invoke-Checked @('upload', $ReleaseMonitorImage, '--port', $Port, '--full', '--trace-protocol')
		Expect-ReleaseInvocationDenied 'EventMonitor.Sensor.Count'
	}

	Invoke-Checked @('upload', $release, '--port', $Port, '--full', '--trace-protocol')
	Start-Sleep -Seconds 1
	Expect-ReleaseInvocationDenied 'DeepLifecycle.Leaf.Count'

	Invoke-Checked @('upload', $debug, '--port', $Port, '--full', '--trace-protocol')
	$before = Read-Counter
	Start-Sleep -Seconds 2
	$after = Read-Counter
	if ($after -le $before) { throw 'The eighth-level timer did not advance.' }
	Write-Output "Eight-level Debug tree: $before -> $after"

	[IO.File]::WriteAllText($source, $original.Replace('Remaining = 5', 'Remaining = 6'))
	Invoke-Checked @('build', $project, '--configuration', 'Release')
	$failure = & $hp upload $release --port $Port --full --trace-protocol 2>&1
	$failureText = $failure -join "`n"
	if ($LASTEXITCODE -eq 0 -or $failureText -notmatch 'component tree limit exceeded' -or
		$failureText -match 'Runtime restarted|Guru Meditation|Stack canary') {
		throw "Expected a graceful ninth-level rejection, got: $failure"
	}
	Write-Output 'Ninth level rejected without a runtime reset.'

	Invoke-Checked @('upload', $debug, '--port', $Port, '--full', '--trace-protocol')
	Start-Sleep -Milliseconds 500
	if ((Read-Counter) -le 0) { throw 'The board did not recover after the rejected tree.' }
	Write-Output 'Recovered and executing timers.'
}
finally {
	if ($RestoreProject) {
		Invoke-Checked @('upload', $RestoreProject, '--port', $Port, '--restart')
	}
	Write-Output "Fixture directory: $project"
}
