<#
.SYNOPSIS
  Removes the SFPL Site Agent service from this PC.

.DESCRIPTION
  Stops and deletes the service (which also deletes its stored API key) and, unless
  -KeepFiles is given, its program folder. The upload cursors in
  %ProgramData%\SFPL\SiteAgent are kept unless -RemoveState is given: a reinstall
  then carries on where it left off instead of re-sending the backfill window.

  Removing the agent here does not revoke its key on the server - also remove it on
  the Site agents page.
#>
# No positional parameters: a forgotten "-" before a name must fail, not shift every
# value into the wrong parameter.
[CmdletBinding(PositionalBinding = $false)]
param(
    [string] $InstallDir = (Join-Path $env:ProgramFiles 'SFPL\SiteAgent'),
    [switch] $KeepFiles,
    [switch] $RemoveState
)

$ErrorActionPreference = 'Stop'
$ServiceName = 'SfplSiteAgent'

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this script from an elevated PowerShell (Run as administrator).'
}

$service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($service) {
    if ($service.Status -ne 'Stopped') {
        Stop-Service -Name $ServiceName -Force
        (Get-Service -Name $ServiceName).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30))
    }
    & sc.exe delete $ServiceName | Out-Null
    Write-Host "Service $ServiceName removed."
} else {
    Write-Host "Service $ServiceName is not installed."
}

if (-not $KeepFiles -and (Test-Path $InstallDir)) {
    Remove-Item -Path $InstallDir -Recurse -Force
    Write-Host "Removed $InstallDir."
}

$stateDir = Join-Path $env:ProgramData 'SFPL\SiteAgent'
if ($RemoveState -and (Test-Path $stateDir)) {
    Remove-Item -Path $stateDir -Recurse -Force
    Write-Host "Removed $stateDir."
}
