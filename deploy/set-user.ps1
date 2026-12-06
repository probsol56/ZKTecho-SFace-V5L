<#
.SYNOPSIS
  Creates an IT login for the web UI, or resets one's password.

.DESCRIPTION
  Run in an elevated Windows PowerShell on the server, after install-api-service.ps1.
  Use it to create the first IT user, and to get back in when nobody can sign in
  (forgotten password, locked account). Everything else - more users, resets for
  colleagues - is done on the IT users page.

  For an existing user it sets a new password, unlocks and reactivates the account,
  and signs it out everywhere. The password is prompted for, never passed on the
  command line.

  It runs the installed API with the service's own connection string, read from the
  service's registry key (readable by Administrators only).

.EXAMPLE
  .\set-user.ps1 -UserName arif

.EXAMPLE
  .\set-user.ps1 -List
#>
# No positional parameters: a forgotten "-" before a name must fail, not shift every
# value into the wrong parameter.
[CmdletBinding(PositionalBinding = $false)]
param(
    [string] $UserName,

    [string] $InstallDir = (Join-Path $env:ProgramFiles 'SFPL\AttendanceApi'),

    # Lists the existing users instead.
    [switch] $List
)

$ErrorActionPreference = 'Stop'
$ServiceName = 'SfplAttendanceApi'
$exe = Join-Path $InstallDir 'AttendanceApi.exe'

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this script from an elevated PowerShell (Run as administrator).'
}
if (-not $List -and -not $UserName) { throw 'Pass -UserName <name>, or -List to see the existing users.' }
if (-not (Test-Path $exe)) { throw "The API is not installed at $InstallDir. Run install-api-service.ps1 first." }

$environment = @((Get-ItemProperty -Path "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName" -Name 'Environment' -ErrorAction SilentlyContinue).Environment)
$connection = $environment | Where-Object { $_ -like 'ConnectionStrings__Default=*' } | Select-Object -First 1
if (-not $connection) { throw "No connection string is stored for the $ServiceName service. Re-run install-api-service.ps1." }

# Only for the child process: the variables are removed again below.
$env:ASPNETCORE_ENVIRONMENT = 'Production'
$env:ConnectionStrings__Default = $connection.Substring('ConnectionStrings__Default='.Length)
try {
    if ($List) { & $exe user list }
    else { & $exe user set $UserName }
    if ($LASTEXITCODE -ne 0) { throw "AttendanceApi.exe exited with code $LASTEXITCODE." }
}
finally {
    Remove-Item Env:ConnectionStrings__Default -ErrorAction SilentlyContinue
    Remove-Item Env:ASPNETCORE_ENVIRONMENT -ErrorAction SilentlyContinue
}
