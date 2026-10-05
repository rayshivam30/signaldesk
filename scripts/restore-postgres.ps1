#!/usr/bin/env pwsh
param(
    [Parameter(Mandatory = $true)]
    [string]$Path,

    [ValidatePattern('^[a-z][a-z0-9_]{0,62}$')]
    [string]$Database = 'signaldesk_restore'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$fullPath = [System.IO.Path]::GetFullPath($Path, $repoRoot)
if (-not (Test-Path -LiteralPath $fullPath -PathType Leaf)) { throw "Backup file not found: $fullPath" }
if ($Database -eq 'signaldesk') { throw 'Restore must target a separate database. Use a new database name; this script will not overwrite the local application database.' }

Push-Location $repoRoot
try {
    $containerId = (docker compose ps -q postgres).Trim()
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($containerId)) {
        throw 'The Compose PostgreSQL container is not running. Start it with: docker compose up -d postgres'
    }
    $existing = docker compose exec -T postgres psql -U signaldesk -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname = '$Database'"
    if ($LASTEXITCODE -ne 0) { throw 'Could not check the PostgreSQL database list.' }
    if (($existing -join '').Trim() -eq '1') { throw "Database '$Database' already exists. Choose a fresh restore database name; no data was changed." }

    docker cp $fullPath "${containerId}:/tmp/signaldesk-restore.dump"
    if ($LASTEXITCODE -ne 0) { throw 'Could not copy the backup into the PostgreSQL container.' }
    docker compose exec -T postgres createdb -U signaldesk $Database
    if ($LASTEXITCODE -ne 0) { throw "Could not create the new database '$Database'." }
    docker compose exec -T postgres pg_restore -U signaldesk -d $Database --no-owner /tmp/signaldesk-restore.dump
    if ($LASTEXITCODE -ne 0) { throw "pg_restore failed. The separate database '$Database' may be incomplete; inspect it before retrying with a new database name." }
    docker compose exec -T postgres rm -f /tmp/signaldesk-restore.dump | Out-Null
    Write-Host "Backup restored into the separate database '$Database'. Original database 'signaldesk' was not modified."
} finally {
    Pop-Location
}
