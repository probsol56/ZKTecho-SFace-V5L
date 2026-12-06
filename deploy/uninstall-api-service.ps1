<#
.SYNOPSIS
  Removes the SFPL Attendance API service from this server.

.DESCRIPTION
  Stops and deletes the service (which also deletes its stored connection string)
  and, unless -KeepFiles is given, its program folder. The database is not touched.
#>
# No positional parameters: a forgotten "-" before a name must fail, not shift every
# value into the wrong parameter.
[CmdletBinding(PositionalBinding = $false)]
param(
    [string] $InstallDir = (Join-Path $env:ProgramFiles 'SFPL\AttendanceApi'),
    [switch] $KeepFiles
)

$ErrorActionPreference = 'Stop'
$ServiceName = 'SfplAttendanceApi'

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this script from an elevated PowerShell (Run as administrator).'
}

$service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($service) {
    if ($service.Status -ne 'Stopped') {
        Stop-Service -Name $ServiceName -Force
        (Get-Service -Name $ServiceName).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(60))
    }
    & sc.exe delete $ServiceName | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "sc.exe delete $ServiceName failed with exit code $LASTEXITCODE." }
    Write-Host "Removed service $ServiceName."
}
else {
    Write-Host "Service $ServiceName is not installed."
}

if (-not $KeepFiles -and (Test-Path $InstallDir)) {
    Remove-Item -Path $InstallDir -Recurse -Force
    Write-Host "Removed $InstallDir."
}
