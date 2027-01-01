[CmdletBinding()]
param(
	[Parameter(Mandatory)] [string] $OutputDirectory
)

$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'Build-Host.ps1') -OutputDirectory $OutputDirectory -Platform win-x64
