# Compatibility entry point. New releases go to artifacts/publish and artifacts/releases.
param(
    [string]$Version,
    [string]$Runtime = 'win-x64',
    [string]$RuntimeVersion = '10.0.15',
    [switch]$NoRestore,
    [switch]$Offline
)
& (Join-Path $PSScriptRoot 'publish-windows.ps1') @PSBoundParameters
