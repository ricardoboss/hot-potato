[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

# The Windows runner provides PowerShell and Rustup; no Unix archive utilities are required.
$null = Get-Command rustup, Invoke-WebRequest, Get-FileHash, Expand-Archive -ErrorAction Stop
$cargoHome = if ($env:CARGO_HOME) { $env:CARGO_HOME } else { Join-Path $HOME '.cargo' }
$cargoBin = Join-Path $cargoHome 'bin'
$downloads = Join-Path ([IO.Path]::GetTempPath()) ('hotpotato-esp-tools-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $cargoBin, $downloads -Force

function Install-Tool([string] $Url, [string] $Checksum, [string] $Executable) {
	$archive = Join-Path $downloads ([IO.Path]::GetFileName($Url))
	Invoke-WebRequest -Uri $Url -OutFile $archive -MaximumRetryCount 3
	if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $Checksum) {
		throw "Checksum mismatch: $Url"
	}

	Expand-Archive -LiteralPath $archive -DestinationPath $cargoBin -Force
	$path = Join-Path $cargoBin $Executable
	if (!(Test-Path -LiteralPath $path -PathType Leaf)) {
		throw "Archive does not contain $Executable : $Url"
	}
}

Install-Tool `
	'https://github.com/esp-rs/embuild/releases/download/ldproxy-v0.3.2/ldproxy-x86_64-pc-windows-msvc.zip' `
	'B7BF72178C73C82D0FD3C5D17ECF5620EF40B954B228BAF75FCF6DCCD6196365' `
	'ldproxy.exe'

Install-Tool `
	'https://github.com/esp-rs/espup/releases/download/v0.19.0/espup-x86_64-pc-windows-msvc.zip' `
	'B6FFCDD229181417AC40FEDE4EB7CB4F1F1FB2DF327D25720FA1B4942390D038' `
	'espup.exe'

& (Join-Path $cargoBin 'espup.exe') install --targets esp32 --toolchain-version 1.100.0.0
rustup run esp rustc --version
