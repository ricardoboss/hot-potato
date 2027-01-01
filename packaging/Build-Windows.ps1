[CmdletBinding()]
param(
	[string] $OutputDirectory,
	[string] $HostArtifacts,
	[string] $FirmwareArtifacts
)

$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'Build-Distribution.ps1') @PSBoundParameters -Platform win-x64
