#!/usr/bin/env pwsh
param(
    [string]$Path
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path

if ([string]::IsNullOrWhiteSpace($Path)) {
    $Path = Join-Path $repoRoot ("backups/signaldesk-{0}.dump" -f (Get-Date -Format 'yyyyMMdd-HHmmss'))
}
$fullPath = [System.IO.Path]::GetFullPath($Path, $repoRoot)
$parent = Split-Path -Parent $fullPath
New-Item -ItemType Directory -Force -Path $parent | Out-Null
if (Test-Path -LiteralPath $fullPath) { throw "Refusing to overwrite existing backup: $fullPath" }

Push-Location $repoRoot
try {
    $containerId = (docker compose ps -q postgres).Trim()
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($containerId)) {
        throw 'The Compose PostgreSQL container is not running. Start it with: docker compose up -d postgres'
    }
    docker compose exec -T postgres pg_dump -U signaldesk -d signaldesk -Fc -f /tmp/signaldesk-backup.dump
    if ($LASTEXITCODE -ne 0) { throw 'pg_dump failed; no backup was copied.' }
    docker cp "${containerId}:/tmp/signaldesk-backup.dump" $fullPath
    if ($LASTEXITCODE -ne 0) { throw 'Could not copy the PostgreSQL backup from the container.' }
    docker compose exec -T postgres rm -f /tmp/signaldesk-backup.dump | Out-Null
    Write-Host "PostgreSQL backup saved to $fullPath"
} finally {
    Pop-Location
}
