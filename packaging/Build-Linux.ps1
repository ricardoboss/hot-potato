[CmdletBinding()]
param(
	[string] $OutputDirectory,
	[string] $HostArtifacts,
	[string] $FirmwareArtifacts,
	[string] $AssemblyHostArtifacts,
	[ValidateSet("linux-x64", "linux-arm64", "linux-arm")] [string] $Platform = 'linux-x64'
)

$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'Build-Distribution.ps1') -OutputDirectory $OutputDirectory -HostArtifacts $HostArtifacts -FirmwareArtifacts $FirmwareArtifacts -AssemblyHostArtifacts $AssemblyHostArtifacts -Platform $Platform
