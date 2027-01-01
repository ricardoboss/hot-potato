[CmdletBinding()]
param(
	[Parameter(Mandatory)] [string] $Bundle,
	[string] $OutputDirectory = (Join-Path ([IO.Path]::GetTempPath()) ('hotpotato-sandbox-' + [Guid]::NewGuid().ToString('N')))
)

$ErrorActionPreference = 'Stop'
$archive = Get-Item -LiteralPath $Bundle
$checksum = "$($archive.FullName).sha256"
$expected = (Get-Content -LiteralPath $checksum -Raw).Split(' ')[0]
if ((Get-FileHash -LiteralPath $archive.FullName -Algorithm SHA256).Hash -ne $expected) { throw 'Bundle checksum mismatch.' }
$sandbox = Get-Command WindowsSandbox.exe -ErrorAction Stop
$root = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$inputDirectory = Join-Path $root 'input'
$output = Join-Path $root 'output'
if (Test-Path -LiteralPath $root) { throw "Sandbox result directory already exists: $root" }
$null = New-Item -ItemType Directory -Path $inputDirectory,$output -Force
Copy-Item -LiteralPath $archive.FullName,$checksum,(Join-Path $PSScriptRoot 'WindowsSandboxSmoke.ps1') -Destination $inputDirectory
$escapedInput = [Security.SecurityElement]::Escape($inputDirectory)
$escapedOutput = [Security.SecurityElement]::Escape($output)
$configuration = @"
<Configuration>
	<Networking>Disable</Networking>
	<VGpu>Disable</VGpu>
	<MappedFolders>
		<MappedFolder><HostFolder>$escapedInput</HostFolder><SandboxFolder>C:\HP\Input</SandboxFolder><ReadOnly>true</ReadOnly></MappedFolder>
		<MappedFolder><HostFolder>$escapedOutput</HostFolder><SandboxFolder>C:\HP\Output</SandboxFolder><ReadOnly>false</ReadOnly></MappedFolder>
	</MappedFolders>
	<LogonCommand><Command>powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\HP\Input\WindowsSandboxSmoke.ps1</Command></LogonCommand>
</Configuration>
"@
$wsb = Join-Path $root 'acceptance.wsb'
[IO.File]::WriteAllText($wsb, $configuration)
Write-Host "Sandbox results: $output"
Start-Process -FilePath $sandbox.Source -ArgumentList ('"' + $wsb + '"') -WindowStyle Hidden
$resultPath = Join-Path $output 'result.json'
$deadline = [DateTime]::UtcNow.AddMinutes(4)
while (!(Test-Path -LiteralPath $resultPath) -and [DateTime]::UtcNow -lt $deadline) { Start-Sleep -Seconds 3 }
if (!(Test-Path -LiteralPath $resultPath)) { throw "Sandbox did not complete. Inspect $output." }
$result = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json
Get-Content -LiteralPath (Join-Path $output 'smoke.log')
if (!$result.success) { throw 'Clean installation acceptance failed.' }
Write-Host "Acceptance passed: $($result.version)"
