<#
.SYNOPSIS
  Removes the SFPL Attendance web UI from this server.

.DESCRIPTION
  Stops and deletes its Task Scheduler task and firewall rule and, unless -KeepFiles
  is given, its program folder. The API and the database are not touched.
#>
# No positional parameters: a forgotten "-" before a name must fail, not shift every
# value into the wrong parameter.
[CmdletBinding(PositionalBinding = $false)]
param(
    [string] $InstallDir = (Join-Path $env:ProgramFiles 'SFPL\AttendanceWeb'),
    [switch] $KeepFiles
)

$ErrorActionPreference = 'Stop'
$TaskName = 'SFPL Attendance Web'
$FirewallRuleName = 'SfplAttendanceWeb'

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this script from an elevated PowerShell (Run as administrator).'
}

if (Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue) {
    Stop-ScheduledTask -TaskName $TaskName
    Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false
    Write-Host "Removed task $TaskName."
}
else {
    Write-Host "Task $TaskName is not installed."
}

Remove-NetFirewallRule -Name $FirewallRuleName -ErrorAction SilentlyContinue
Remove-NetFirewallRule -DisplayName 'SFPL Attendance Web' -ErrorAction SilentlyContinue

if (-not $KeepFiles -and (Test-Path $InstallDir)) {
    # The task may take a moment to let go of its files.
    Start-Sleep -Seconds 2
    Remove-Item -Path $InstallDir -Recurse -Force
    Write-Host "Removed $InstallDir."
}
