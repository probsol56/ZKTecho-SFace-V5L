<#
.SYNOPSIS
  Builds everything the office server needs into deploy\publish\.

.DESCRIPTION
  Run on a development machine with the .NET 10 SDK, the dotnet-ef tool
  (dotnet tool install -g dotnet-ef), Node.js and pnpm. Produces:

    deploy\publish\api\         the API, self-contained win-x86 (no runtime needed on the server)
    deploy\publish\migrate.sql  an idempotent schema script - safe to run on a new or an
                                existing database; it applies only the missing migrations
    deploy\publish\web\         the web UI, a Next.js standalone build: the server needs
                                Node.js only - no pnpm, source code or package download

  dotnet ef runs 64-bit and cannot load the x86 build, so the migration script is
  generated from an AnyCPU build, and the project is rebuilt as x86 afterwards
  (see "EF Core migrations need an AnyCPU build" in CLAUDE.md).
#>
# No positional parameters: a forgotten "-" before a name must fail, not shift every
# value into the wrong parameter.
[CmdletBinding(PositionalBinding = $false)]
param()

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
$apiDir = Join-Path $repoRoot 'backend\AttendanceApi'
$frontendDir = Join-Path $repoRoot 'frontend'
$outDir = Join-Path $PSScriptRoot 'publish'
$webOut = Join-Path $outDir 'web'

function Invoke-Dotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args -join ' ') failed with exit code $LASTEXITCODE." }
}

function Invoke-Pnpm {
    & pnpm @args
    if ($LASTEXITCODE -ne 0) { throw "pnpm $($args -join ' ') failed with exit code $LASTEXITCODE." }
}

# pnpm's node_modules is built from links, and on Windows Next.js writes them into the
# standalone output as junctions with absolute targets on THIS machine - they would
# point nowhere on the server. robocopy follows junctions, so the copy holds real files.
function Copy-Resolved([string] $from, [string] $to) {
    & robocopy $from $to /E /NFL /NDL /NJH /NJS /NP | Out-Null
    # robocopy exit codes 0-7 mean success (with or without files copied).
    if ($LASTEXITCODE -ge 8) { throw "Copying $from to $to failed (robocopy exit code $LASTEXITCODE)." }
}

New-Item -ItemType Directory -Force -Path $outDir | Out-Null

Write-Host 'Generating the migration script (AnyCPU build)...'
Push-Location $apiDir
try {
    Invoke-Dotnet build -p:PlatformTarget=AnyCPU --no-incremental -v quiet
    Invoke-Dotnet ef migrations script --idempotent --no-build -o (Join-Path $outDir 'migrate.sql')
}
finally {
    # Back to x86 even when the script failed, so a later `dotnet run` is not AnyCPU.
    Invoke-Dotnet build --no-incremental -v quiet
    Pop-Location
}

Write-Host 'Publishing the API (self-contained win-x86)...'
Invoke-Dotnet publish $apiDir -p:PublishProfile=Server

Write-Host 'Building the web UI (Next.js standalone)...'
Push-Location $frontendDir
try {
    Invoke-Pnpm install --frozen-lockfile
    Invoke-Pnpm build
}
finally {
    Pop-Location
}

if (Test-Path $webOut) { Remove-Item -Path $webOut -Recurse -Force }
Copy-Resolved (Join-Path $frontendDir '.next\standalone') $webOut
# The standalone server serves these itself once they sit next to it.
Copy-Resolved (Join-Path $frontendDir '.next\static') (Join-Path $webOut '.next\static')
Copy-Resolved (Join-Path $frontendDir 'public') (Join-Path $webOut 'public')

$links = @(Get-ChildItem -Path $webOut -Recurse -Force -Attributes ReparsePoint)
if ($links.Count -gt 0) {
    throw "The web build still contains links that will not work on the server, e.g. $($links[0].FullName)."
}

Write-Host ''
Write-Host "Done. Copy the deploy folder to the server, then from it (elevated PowerShell):"
Write-Host "  publish\migrate.sql  -> run against the database BEFORE starting the new API"
Write-Host "  publish\api\         -> .\install-api-service.ps1"
Write-Host "  publish\web\         -> .\install-web.ps1"
