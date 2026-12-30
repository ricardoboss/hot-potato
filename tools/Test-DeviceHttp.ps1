[CmdletBinding()]
param(
	[Parameter(Mandatory)] [string] $Port,
	[Parameter(Mandatory)] [System.Net.IPAddress] $ServerAddress,
	[ValidateRange(1024, 65535)] [int] $ServerPort = 18764,
	[string] $HotPotato = 'hotpotato',
	[string] $Python = 'python',
	[string] $RestoreProject
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($ServerAddress.AddressFamily -ne [System.Net.Sockets.AddressFamily]::InterNetwork -or
	[System.Net.IPAddress]::IsLoopback($ServerAddress) -or $ServerAddress.Equals([System.Net.IPAddress]::Any)) {
	throw 'Select a specific IPv4 LAN address reachable by the ESP32.'
}

$root = Split-Path -Parent $PSScriptRoot
$hp = (Get-Command $HotPotato -CommandType Application | Select-Object -First 1).Source
$pythonPath = (Get-Command $Python -CommandType Application | Select-Object -First 1).Source
$project = [IO.Directory]::CreateTempSubdirectory('hp-http-device-').FullName
$source = Join-Path $project 'HttpPost.hp'
$mode = Join-Path $project 'mode.txt'
$trace = Join-Path $project 'watch.err'
$serverScript = Join-Path $root 'runtime/tests/fixtures/http_server.py'
$server = $null
$watch = $null
$uploaded = $false

$original = [IO.File]::ReadAllText((Join-Path $root 'examples/device/HttpPost.hp'))
[IO.File]::WriteAllText($source, $original.Replace('http://example.com/', "http://${ServerAddress}:${ServerPort}/post"))

function Invoke-Checked([string[]] $Arguments) {
	& $hp @Arguments
	if ($LASTEXITCODE -ne 0) { throw "Hot Potato exited with code $LASTEXITCODE." }
}

function Read-Counter([string] $Name) {
	$value = & $hp invoke "HttpPostMonitor.$Name" --port $Port
	if ($LASTEXITCODE -ne 0) { throw "Could not read $Name." }
	return [int]$value
}

function Start-Fixture {
	$process = Start-Process -FilePath $pythonPath -ArgumentList @(
		'-u', ('"' + $serverScript + '"'), $ServerAddress.ToString(), $ServerPort, ('"' + $mode + '"')
	) -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $project 'server.log') -RedirectStandardError (Join-Path $project 'server.err')
	Start-Sleep -Seconds 1
	if ($process.HasExited) { throw "HTTP fixture failed to start. See $project/server.err." }
	return $process
}

function Wait-Counter([string] $Name, [int] $Previous) {
	$deadline = [DateTime]::UtcNow.AddSeconds(20)
	do {
		Start-Sleep -Milliseconds 500
		$current = Read-Counter $Name
		if ($current -gt $Previous) { return $current }
	} while ([DateTime]::UtcNow -lt $deadline)
	throw "$Name did not increase within 20 seconds."
}

function Verify-Success {
	if ((Read-Counter 'Status') -ne 201 -or (Read-Counter 'Bytes') -ne 3 -or
		(Read-Counter 'Headers') -lt 4 -or (Read-Counter 'HeaderValueBytes') -ne 1) {
		throw 'Unexpected HTTP status, body size, or response headers.'
	}
}

try {
	$wifi = & $hp device wifi status --port $Port
	if ($LASTEXITCODE -ne 0 -or $wifi -ne 'Wi-Fi connected') { throw 'Configure device Wi-Fi before running this test.' }
	[IO.File]::WriteAllText($mode, 'normal')
	$server = Start-Fixture
	$watch = Start-Process -FilePath $hp -ArgumentList @('watch', '--device-only', '--trace-protocol', '--port', $Port) -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $project 'watch.log') -RedirectStandardError $trace
	Start-Sleep -Seconds 2
	if ($watch.HasExited) { throw "Device watcher failed to start. See $trace." }
	Invoke-Checked @('upload', $source, '--target', 'lilygo-t5-v2-4-q299-a', '--port', $Port)
	$uploaded = $true
	$completed = Wait-Counter 'Completed' 0
	Verify-Success
	Write-Output "POST verified: HTTP 201, binary body, repeated and looked-up headers."
	$failures = Read-Counter 'Failures'
	Stop-Process -Id $server.Id
	$server.WaitForExit()
	$server = $null
	$failures = Wait-Counter 'Failures' $failures
	Write-Output "Refused request reported: $failures failures."
	$completed = Read-Counter 'Completed'
	$server = Start-Fixture
	$completed = Wait-Counter 'Completed' $completed
	Verify-Success
	$failures = Read-Counter 'Failures'
	[IO.File]::WriteAllText($mode, 'slow')
	$failures = Wait-Counter 'Failures' $failures
	Write-Output "Slow response reported: $failures failures."
	$completed = Read-Counter 'Completed'
	[IO.File]::WriteAllText($mode, 'normal')
	$completed = Wait-Counter 'Completed' $completed
	Verify-Success
	Write-Output "Recovered: $completed successful requests."
	if ($RestoreProject) {
		Invoke-Checked @('upload', $RestoreProject, '--port', $Port)
		$uploaded = $false
	}
	if ($watch.HasExited) { throw "Device watcher exited during the test. See $trace." }
	if (Select-String -LiteralPath $trace -Pattern 'Guru Meditation|panic.ed|Runtime restarted|stack canary' -Quiet) {
		throw "Unexpected reset in $trace."
	}
	Write-Output "Device HTTP test passed. Logs: $project"
}
finally {
	try {
		if ($uploaded -and $RestoreProject) { Invoke-Checked @('upload', $RestoreProject, '--port', $Port) }
	}
	finally {
		if ($server -and !$server.HasExited) { Stop-Process -Id $server.Id }
		if ($watch -and !$watch.HasExited) { Stop-Process -Id $watch.Id }
	}
}
