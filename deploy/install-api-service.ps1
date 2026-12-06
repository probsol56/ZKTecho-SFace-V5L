<#
.SYNOPSIS
  Installs (or upgrades) the SFPL Attendance API as a Windows service on the server.

.DESCRIPTION
  Run in an elevated Windows PowerShell on the server, from the deploy folder that
  build-release.ps1 filled (it expects publish\api\ next to this script).

  The connection string is stored only as a service environment variable, in a
  registry key readable by SYSTEM and Administrators alone - never in a file next to
  the exe. Re-running the script upgrades in place; pass -ConnectionString only to
  change it, otherwise the stored one is kept.

  The service runs as LocalSystem. With Windows authentication
  (Trusted_Connection=True) SQL Server then sees it as NT AUTHORITY\SYSTEM for a local
  database, or as DOMAIN\SERVERNAME$ for a remote one - grant that login access to
  the database, or use a SQL login (User Id=...;Password=...).

.EXAMPLE
  .\install-api-service.ps1
  (prompts for the connection string on first install, without echoing it)
#>
# No positional parameters: a forgotten "-" before a name must fail, not shift every
# value into the wrong parameter.
[CmdletBinding(PositionalBinding = $false)]
param(
    # Leave out to be prompted (first install) or to keep the stored one (upgrade).
    # Passing it here leaves it in the console history.
    [string] $ConnectionString,

    [string] $SourceDir = (Join-Path $PSScriptRoot 'publish\api'),

    [string] $InstallDir = (Join-Path $env:ProgramFiles 'SFPL\AttendanceApi')
)

$ErrorActionPreference = 'Stop'
$ServiceName = 'SfplAttendanceApi'
$DisplayName = 'SFPL Attendance API'
$ExeName = 'AttendanceApi.exe'
$serviceKey = "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName"

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this script from an elevated PowerShell (Run as administrator).'
}

function Read-Secret([string] $prompt) {
    $secure = Read-Host -Prompt $prompt -AsSecureString
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
}

# The service's Environment value lives under its Services key, which local users
# can read by default. Restrict it to SYSTEM (the service account) and Administrators.
function Protect-ServiceKey([string] $keyPath) {
    $acl = Get-Acl $keyPath
    $acl.SetAccessRuleProtection($true, $false)
    foreach ($rule in @($acl.Access)) { [void] $acl.RemoveAccessRule($rule) }
    foreach ($identity in 'NT AUTHORITY\SYSTEM', 'BUILTIN\Administrators') {
        $acl.AddAccessRule((New-Object Security.AccessControl.RegistryAccessRule(
            $identity, 'FullControl', 'ContainerInherit', 'None', 'Allow')))
    }
    Set-Acl -Path $keyPath -AclObject $acl
}

$sourceExe = Join-Path $SourceDir $ExeName
if (-not (Test-Path $sourceExe)) {
    throw "API build not found at $sourceExe. Run deploy\build-release.ps1 on a machine with the .NET SDK first."
}

$existing = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue

# Keep the stored connection string on upgrade unless a new one was given.
$storedEnvironment = @()
if ($existing) {
    $storedEnvironment = @((Get-ItemProperty -Path $serviceKey -Name 'Environment' -ErrorAction SilentlyContinue).Environment)
}
if (-not $ConnectionString) {
    $stored = $storedEnvironment | Where-Object { $_ -like 'ConnectionStrings__Default=*' } | Select-Object -First 1
    if ($stored) { $ConnectionString = $stored.Substring('ConnectionStrings__Default='.Length) }
    else { $ConnectionString = Read-Secret 'SQL Server connection string' }
}
if ([string]::IsNullOrWhiteSpace($ConnectionString)) { throw 'A connection string is required.' }

if (-not (Test-Path 'Registry::HKEY_CLASSES_ROOT\zkemkeeper.ZKEM\CLSID')) {
    Write-Warning ('zkemkeeper.dll is not registered on this server. Site Agent and ADMS devices work without it, ' +
        'but Direct devices and template transfer will fail. Register it with C:\Windows\SysWOW64\regsvr32.exe <path>\zkemkeeper.dll')
}

if ($existing) {
    Write-Host "Stopping existing $DisplayName..."
    if ($existing.Status -ne 'Stopped') { Stop-Service -Name $ServiceName -Force }
    (Get-Service -Name $ServiceName).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(60))
}

Write-Host "Copying API to $InstallDir..."
New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
Copy-Item -Path (Join-Path $SourceDir '*') -Destination $InstallDir -Recurse -Force

if (-not $existing) {
    Write-Host "Creating service $ServiceName..."
    New-Service -Name $ServiceName `
        -BinaryPathName ('"{0}"' -f (Join-Path $InstallDir $ExeName)) `
        -DisplayName $DisplayName `
        -Description 'SFPL attendance web API: receives Site Agent and ADMS uploads and closes each attendance day at 23:45.' `
        -StartupType Automatic | Out-Null
}

$environment = @(
    'ASPNETCORE_ENVIRONMENT=Production',
    "ConnectionStrings__Default=$ConnectionString"
)
Set-ItemProperty -Path $serviceKey -Name 'Environment' -Type MultiString -Value $environment
Protect-ServiceKey $serviceKey
$ConnectionString = $null

# Restart after a crash: 1 min, 1 min, then every 5 min; failure count resets daily.
& sc.exe failure $ServiceName reset= 86400 actions= restart/60000/restart/60000/restart/300000 | Out-Null

Write-Host "Starting $DisplayName..."
Start-Service -Name $ServiceName
Start-Sleep -Seconds 5
$status = (Get-Service -Name $ServiceName).Status
Write-Host "$DisplayName is $status, listening on ports 5098 and 8081 (see appsettings.Production.json)."
Write-Host "Logs: Event Viewer > Windows Logs > Application, source 'AttendanceApi'."
if (-not $existing) {
    Write-Host ''
    Write-Host 'Next: create the first IT login for the web UI with  .\set-user.ps1 -UserName <name>'
}
