<#
.SYNOPSIS
  Installs (or upgrades) the SFPL Attendance web UI on the server.

.DESCRIPTION
  Run in an elevated Windows PowerShell on the server, from the deploy folder that
  build-release.ps1 filled (it expects publish\web\ next to this script). The server
  needs Node.js (x64, version 20.9 or later - an LTS release) and nothing else.

  The web UI runs as a Task Scheduler task under SYSTEM: it starts at boot, needs
  nobody signed in, and is restarted every minute if it stops. Its settings (port,
  API address) live in web.env in the install folder and are kept on upgrade unless
  -Port or -ApiBaseUrl is passed.

  It opens the port in Windows Firewall for the Domain and Private network profiles
  only. Do not make it reachable from the internet.

.EXAMPLE
  .\install-web.ps1

.EXAMPLE
  .\install-web.ps1 -ApiBaseUrl http://127.0.0.1:5098 -Port 5000
#>
# No positional parameters: a forgotten "-" before a name must fail, not shift every
# value into the wrong parameter.
[CmdletBinding(PositionalBinding = $false)]
param(
    [int] $Port = 5000,

    # Where the web UI calls the API. The API normally runs on the same server.
    # 127.0.0.1 rather than localhost: Node.js may resolve localhost to IPv6 (::1)
    # only, and an API listening on IPv4 alone then looks unreachable.
    [string] $ApiBaseUrl = 'http://127.0.0.1:5098',

    [string] $SourceDir = (Join-Path $PSScriptRoot 'publish\web'),

    [string] $InstallDir = (Join-Path $env:ProgramFiles 'SFPL\AttendanceWeb')
)

$ErrorActionPreference = 'Stop'
$TaskName = 'SFPL Attendance Web'
$FirewallRuleName = 'SfplAttendanceWeb'
$appDir = Join-Path $InstallDir 'app'
$envFile = Join-Path $InstallDir 'web.env'

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this script from an elevated PowerShell (Run as administrator).'
}

if (-not (Test-Path (Join-Path $SourceDir 'server.js'))) {
    throw "Web build not found at $SourceDir. Run deploy\build-release.ps1 on a development machine first."
}

$nodeCommand = Get-Command node -ErrorAction SilentlyContinue
if (-not $nodeCommand) { throw 'Node.js is not installed (or not on PATH). Install the LTS release from nodejs.org, then open a new PowerShell.' }
$node = $nodeCommand.Source
$nodeVersion = [version] ((& $node -v).TrimStart('v'))
$nodeArch = & $node -p 'process.arch'
if ($nodeVersion -lt [version] '20.9.0') { throw "Node.js $nodeVersion is too old; the web UI needs 20.9 or later (install the LTS release)." }
if ($nodeArch -ne 'x64') { throw "Node.js is $nodeArch; install the x64 build (the web build includes x64-only image libraries)." }

# Stop the running copy first so its files can be replaced.
$task = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
if ($task -and $task.State -eq 'Running') {
    Write-Host "Stopping $TaskName..."
    Stop-ScheduledTask -TaskName $TaskName
    $deadline = (Get-Date).AddSeconds(30)
    while ((Get-ScheduledTask -TaskName $TaskName).State -eq 'Running' -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 1 }
    Start-Sleep -Seconds 2
}

Write-Host "Copying the web UI to $appDir..."
New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
# Replace the app folder outright: a new build has different file names, and
# leftovers from the old one would only pile up.
if (Test-Path $appDir) { Remove-Item -Path $appDir -Recurse -Force }
Copy-Item -Path $SourceDir -Destination $appDir -Recurse -Force

# Keep the stored settings on upgrade unless new ones were passed.
if (-not (Test-Path $envFile) -or $PSBoundParameters.ContainsKey('Port') -or $PSBoundParameters.ContainsKey('ApiBaseUrl')) {
    $settings = @(
        "PORT=$Port",
        'HOSTNAME=0.0.0.0',
        "API_BASE_URL=$ApiBaseUrl"
    )
    Set-Content -Path $envFile -Value $settings -Encoding ASCII
}
$Port = [int] ((Get-Content $envFile | Where-Object { $_ -like 'PORT=*' } | Select-Object -First 1).Substring('PORT='.Length))

Write-Host "Registering the $TaskName task..."
$action = New-ScheduledTaskAction -Execute $node `
    -Argument ('--env-file="{0}" server.js' -f $envFile) `
    -WorkingDirectory $appDir
$trigger = New-ScheduledTaskTrigger -AtStartup
$taskSettings = New-ScheduledTaskSettingsSet -RestartCount 999 -RestartInterval (New-TimeSpan -Minutes 1) `
    -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable
$taskPrincipal = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger -Settings $taskSettings `
    -Principal $taskPrincipal -Description 'SFPL attendance web UI (Next.js), see deploy\install-web.ps1.' -Force | Out-Null

Remove-NetFirewallRule -Name $FirewallRuleName -ErrorAction SilentlyContinue
# Also an older rule of the same name added by hand.
Remove-NetFirewallRule -DisplayName 'SFPL Attendance Web' -ErrorAction SilentlyContinue
New-NetFirewallRule -Name $FirewallRuleName -DisplayName 'SFPL Attendance Web' -Direction Inbound `
    -Protocol TCP -LocalPort $Port -Action Allow -Profile Domain, Private | Out-Null

Write-Host "Starting $TaskName..."
Start-ScheduledTask -TaskName $TaskName
$url = "http://localhost:$Port/login"
$deadline = (Get-Date).AddSeconds(30)
$ok = $false
while (-not $ok -and (Get-Date) -lt $deadline) {
    Start-Sleep -Seconds 2
    try { $ok = (Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 5).StatusCode -eq 200 }
    catch { $ok = $false }  # not listening yet; try again until the deadline
}
if (-not $ok) {
    throw ("The web UI did not answer on $url. To see why, run it by hand: " +
        "cd `"$appDir`"; node --env-file=`"$envFile`" server.js")
}

Write-Host "The web UI is running: http://$($env:COMPUTERNAME):$Port (office network only)."
