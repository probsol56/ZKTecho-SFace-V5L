<#
.SYNOPSIS
  Builds everything the office server needs into deploy\publish\.

.DESCRIPTION
  Run on a development machine with the .NET 10 SDK and the dotnet-ef tool
  (dotnet tool install -g dotnet-ef). Produces:

    deploy\publish\api\         the API, self-contained win-x86 (no runtime needed on the server)
    deploy\publish\migrate.sql  an idempotent schema script - safe to run on a new or an
                                existing database; it applies only the missing migrations

  dotnet ef runs 64-bit and cannot load the x86 build, so the migration script is
  generated from an AnyCPU build, and the project is rebuilt as x86 afterwards
  (see "EF Core migrations need an AnyCPU build" in CLAUDE.md).

  The frontend is built on the server itself (see README, "Deploying to the office server").
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
$apiDir = Join-Path $repoRoot 'backend\AttendanceApi'
$outDir = Join-Path $PSScriptRoot 'publish'

function Invoke-Dotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args -join ' ') failed with exit code $LASTEXITCODE." }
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

Write-Host ''
Write-Host "Done. Copy the deploy folder to the server:"
Write-Host "  $outDir\api\         -> run install-api-service.ps1 from the deploy folder"
Write-Host "  $outDir\migrate.sql  -> run against the database BEFORE starting the new API"
