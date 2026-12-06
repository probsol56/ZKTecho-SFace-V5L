<#
.SYNOPSIS
  Installs (or upgrades) the SFPL Site Agent as a Windows service on a site PC.

.DESCRIPTION
  Run in an elevated Windows PowerShell on the PC that is on the same network as the
  site's attendance devices. Build the agent first, on any machine with the .NET SDK:

      dotnet publish agent/SiteAgent -c Release -o agent/publish

  then copy the agent folder (this script plus publish\) to the site PC.

  The API key is stored only as a service environment variable, in a registry key
  readable by SYSTEM and Administrators alone - never in a file next to the exe.
  Re-running the script upgrades in place and keeps the agent's upload cursors.

.EXAMPLE
  .\install-service.ps1 -ServerUrl https://attendance.example.com
  (prompts for the API key without echoing it)
#>
# No positional parameters: a forgotten "-" before a name must fail, not shift every
# value into the wrong parameter.
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter(Mandatory = $true)]
    [string] $ServerUrl,

    # Leave out to be prompted. Passing it here leaves it in the console history.
    [string] $ApiKey,

    [string] $SourceDir = (Join-Path $PSScriptRoot 'publish'),

    [string] $InstallDir = (Join-Path $env:ProgramFiles 'SFPL\SiteAgent'),

    # Only for a trusted LAN-only server without HTTPS.
    [switch] $AllowInsecureHttp,

    # Demo/test only: generated punches instead of real devices.
    [switch] $UseSimulator
)

$ErrorActionPreference = 'Stop'
$ServiceName = 'SfplSiteAgent'
$DisplayName = 'SFPL Site Agent'
$EventSource = 'SFPL Site Agent'
$ExeName = 'SfplSiteAgent.exe'

function Assert-Administrator {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Run this script from an elevated PowerShell (Run as administrator).'
    }
}

function Read-ApiKey {
    $secure = Read-Host -Prompt 'API key (from the Site agents page)' -AsSecureString
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
}

function Test-ZkemkeeperRegistered {
    return Test-Path 'Registry::HKEY_CLASSES_ROOT\zkemkeeper.ZKEM\CLSID'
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

Assert-Administrator

$uri = $null
if (-not [Uri]::TryCreate($ServerUrl, [UriKind]::Absolute, [ref] $uri) -or $uri.Scheme -notin 'http', 'https') {
    throw "ServerUrl must be an absolute http(s) URL, got '$ServerUrl'."
}
if ($uri.Scheme -eq 'http' -and -not $uri.IsLoopback -and -not $AllowInsecureHttp) {
    throw 'ServerUrl uses plain HTTP, which sends the API key unencrypted. Use https, or pass -AllowInsecureHttp for a trusted LAN-only server.'
}

if (-not $ApiKey) { $ApiKey = Read-ApiKey }
if (-not $ApiKey.StartsWith('sfpl_')) { throw 'That does not look like an agent API key (it should start with sfpl_).' }

$sourceExe = Join-Path $SourceDir $ExeName
if (-not (Test-Path $sourceExe)) {
    throw "Agent build not found at $sourceExe. Run: dotnet publish agent/SiteAgent -c Release -o agent/publish"
}

if (-not $UseSimulator -and -not (Test-ZkemkeeperRegistered)) {
    throw 'zkemkeeper.dll is not registered on this PC. Install the ZKTeco SDK, or register the 32-bit DLL with: C:\Windows\SysWOW64\regsvr32.exe <path>\zkemkeeper.dll'
}

# Upgrade: stop the running service before its files are replaced.
$existing = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($existing) {
    Write-Host "Stopping existing $DisplayName..."
    if ($existing.Status -ne 'Stopped') { Stop-Service -Name $ServiceName -Force }
    (Get-Service -Name $ServiceName).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30))
}

Write-Host "Copying agent to $InstallDir..."
New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
Copy-Item -Path (Join-Path $SourceDir '*') -Destination $InstallDir -Recurse -Force

if (-not $existing) {
    Write-Host "Creating service $ServiceName..."
    New-Service -Name $ServiceName `
        -BinaryPathName ('"{0}"' -f (Join-Path $InstallDir $ExeName)) `
        -DisplayName $DisplayName `
        -Description 'Reads the attendance devices on this site''s network and uploads them to the SFPL attendance server.' `
        -StartupType Automatic | Out-Null
}

$environment = @(
    "SiteAgent__ServerUrl=$ServerUrl",
    "SiteAgent__ApiKey=$ApiKey",
    'DOTNET_ENVIRONMENT=Production'
)
if ($AllowInsecureHttp) { $environment += 'SiteAgent__AllowInsecureHttp=true' }
if ($UseSimulator) { $environment += 'SiteAgent__UseSimulator=true' }

$serviceKey = "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName"
Set-ItemProperty -Path $serviceKey -Name 'Environment' -Type MultiString -Value $environment
Protect-ServiceKey $serviceKey
$ApiKey = $null

if (-not [Diagnostics.EventLog]::SourceExists($EventSource)) {
    New-EventLog -LogName Application -Source $EventSource
}

# Restart after a crash: 1 min, 1 min, then every 5 min; failure count resets daily.
& sc.exe failure $ServiceName reset= 86400 actions= restart/60000/restart/60000/restart/300000 | Out-Null

Write-Host "Starting $DisplayName..."
Start-Service -Name $ServiceName
Start-Sleep -Seconds 5
$status = (Get-Service -Name $ServiceName).Status
Write-Host "$DisplayName is $status."
Write-Host "Logs: Event Viewer > Windows Logs > Application, source '$EventSource'. The agent shows as Online on the Site agents page within a minute."
