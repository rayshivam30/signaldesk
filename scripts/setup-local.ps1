#!/usr/bin/env pwsh
<#
.SYNOPSIS
  One-command local setup for SignalDesk.

.DESCRIPTION
  1. Generates .env from .env.example if absent (fills JWT key automatically).
  2. Starts Docker Compose dependencies (Postgres, Redis, RabbitMQ, OpenSearch).
  3. Waits for all services to become healthy.
  4. Applies EF Core migrations.
  5. Builds and starts the API and frontend Compose profile.
  6. Waits for the API health endpoint.
  7. Prints URLs and demo credentials.

.PARAMETER SkipDocker
  Skip starting Docker Compose (use when containers are already running).

.PARAMETER SkipMigrate
  Skip applying EF Core migrations.

.PARAMETER SkipSeed
  Do not seed demo data (sets SIGNALDESK_SEED_DEMO=false).

.EXAMPLE
  pwsh scripts/setup-local.ps1
  pwsh scripts/setup-local.ps1 -SkipDocker
#>
param(
    [switch]$SkipDocker,
    [switch]$SkipMigrate,
    [switch]$SkipSeed
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = Resolve-Path "$PSScriptRoot\.."

function Write-Step([string]$msg) { Write-Host "`n▶  $msg" -ForegroundColor Cyan }
function Write-OK([string]$msg)   { Write-Host "   ✓  $msg" -ForegroundColor Green }
function Write-Warn([string]$msg) { Write-Host "   ⚠  $msg" -ForegroundColor Yellow }

# ── 1. .env ─────────────────────────────────────────────────────────────────
Write-Step "Checking .env file"

$envFile     = Join-Path $RepoRoot ".env"
$envExample  = Join-Path $RepoRoot ".env.example"

if (-not (Test-Path $envFile)) {
    Write-Warn ".env not found — creating from .env.example with generated secrets"
    $content = Get-Content $envExample -Raw

    # Generate secure random passwords (32 hex chars each)
    $pgPass      = [System.Convert]::ToHexString([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(16))
    $rmqPass     = [System.Convert]::ToHexString([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(16))
    $grafanaPass = [System.Convert]::ToHexString([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(16))
    $jwtKey      = [System.Convert]::ToHexString([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))

    $content = $content -replace 'replace-with-a-unique-local-password',         $pgPass
    $content = $content -replace 'replace-with-a-different-unique-local-password', $rmqPass
    $content = $content -replace '^GRAFANA_ADMIN_PASSWORD=.*', "GRAFANA_ADMIN_PASSWORD=$grafanaPass"    -join "`n"
    $content = $content -replace '^JWT_SIGNING_KEY=$',         "JWT_SIGNING_KEY=$jwtKey"               -join "`n"
    # Simpler line-by-line replacements for the grafana and jwt lines
    $lines = $content -split "`n"
    $lines = $lines | ForEach-Object {
        if ($_ -match '^GRAFANA_ADMIN_PASSWORD=') { "GRAFANA_ADMIN_PASSWORD=$grafanaPass" }
        elseif ($_ -match '^JWT_SIGNING_KEY=') { "JWT_SIGNING_KEY=$jwtKey" }
        else { $_ }
    }
    $lines -join "`n" | Set-Content $envFile -NoNewline
    Write-OK ".env created with generated secrets"
} else {
    Write-OK ".env already exists — skipping generation"
}

# ── 2. Docker Compose ─────────────────────────────────────────────────────────
if (-not $SkipDocker) {
    Write-Step "Starting Docker Compose dependencies"
    Push-Location $RepoRoot
    try {
        docker compose up -d postgres redis rabbitmq opensearch
        if ($LASTEXITCODE -ne 0) { throw "docker compose up failed" }
        Write-OK "Compose started"
    } finally { Pop-Location }
} else {
    Write-Warn "Skipping Docker Compose (-SkipDocker)"
}

# ── 3. Wait for healthy ───────────────────────────────────────────────────────
Write-Step "Waiting for dependency health checks"
$services   = @('signaldesk-postgres', 'signaldesk-redis', 'signaldesk-rabbitmq', 'signaldesk-opensearch')
$maxWait    = 120    # seconds
$start      = [DateTime]::UtcNow

foreach ($svc in $services) {
    Write-Host "   Waiting for $svc…" -NoNewline
    $ok = $false
    while (([DateTime]::UtcNow - $start).TotalSeconds -lt $maxWait) {
        $state = docker inspect --format '{{.State.Health.Status}}' $svc 2>$null
        if ($state -eq 'healthy') { $ok = $true; break }
        Start-Sleep -Seconds 3
        Write-Host '.' -NoNewline
    }
    Write-Host ''
    if (-not $ok) { throw "$svc did not become healthy within ${maxWait}s. Check: docker compose logs $svc" }
    Write-OK "$svc is healthy"
}

# ── 4. EF Core migrations ─────────────────────────────────────────────────────
if (-not $SkipMigrate) {
    Write-Step "Applying EF Core migrations"

    # Load POSTGRES_PASSWORD from .env
    $pgPassword = (Get-Content $envFile | Where-Object { $_ -match '^POSTGRES_PASSWORD=' }) -replace '^POSTGRES_PASSWORD=', ''
    $jwtSigningKey = (Get-Content $envFile | Where-Object { $_ -match '^JWT_SIGNING_KEY=' }) -replace '^JWT_SIGNING_KEY=', ''
    if ([string]::IsNullOrWhiteSpace($jwtSigningKey) -or [Text.Encoding]::UTF8.GetByteCount($jwtSigningKey) -lt 32) {
        throw "JWT_SIGNING_KEY in .env must contain at least 32 bytes."
    }
    $env:SIGNALDESK_POSTGRES_CONNECTION = "Host=127.0.0.1;Port=5433;Database=signaldesk;Username=signaldesk;Password=$pgPassword"
    $env:Authentication__Jwt__SigningKey = $jwtSigningKey

    Push-Location $RepoRoot
    try {
        dotnet tool restore --tool-manifest backend/.config/dotnet-tools.json 2>&1 | Out-Null
        dotnet tool restore 2>&1 | Out-Null
        $efArgs = @(
            'ef', 'database', 'update',
            '--project',        'backend/SignalDesk.Infrastructure',
            '--startup-project','backend/SignalDesk.Api'
        )
        $env:ConnectionStrings__Postgres = $env:SIGNALDESK_POSTGRES_CONNECTION
        dotnet @efArgs
        if ($LASTEXITCODE -ne 0) { throw "dotnet ef database update failed" }
        Write-OK "Migrations applied"
    } finally { Pop-Location }
} else {
    Write-Warn "Skipping migrations (-SkipMigrate)"
}

# ── 5. Full application ──────────────────────────────────────────────────────
Write-Step "Building and starting the SignalDesk application"
if ($SkipSeed) {
    $env:SIGNALDESK_SEED_DEMO = 'false'
} else {
    $env:SIGNALDESK_SEED_DEMO = 'true'
}
Push-Location $RepoRoot
try {
    docker compose --profile application up -d --build
    if ($LASTEXITCODE -ne 0) { throw "docker compose application startup failed" }
} finally { Pop-Location }

Write-Step "Waiting for API health"
$healthDeadline = [DateTime]::UtcNow.AddMinutes(2)
do {
    try {
        $health = Invoke-RestMethod -Uri 'http://localhost:5141/health' -TimeoutSec 5
        if ($health.status -eq 'Healthy') { break }
    } catch { }
    Start-Sleep -Seconds 3
} while ([DateTime]::UtcNow -lt $healthDeadline)
if ($health.status -ne 'Healthy') {
    docker compose logs --tail 80 api
    throw "API did not become healthy. Check dependency credentials and existing Docker volumes."
}
Write-OK "API and dependencies are healthy"

# ── 6. Print demo credentials ─────────────────────────────────────────────────
Write-Host ""
Write-Host "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━" -ForegroundColor Magenta
Write-Host "  SignalDesk local stack is ready" -ForegroundColor White
Write-Host "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━" -ForegroundColor Magenta
Write-Host ""
Write-Host "  Frontend   http://localhost:5173" -ForegroundColor Green
Write-Host "  API        http://localhost:5141" -ForegroundColor Green
Write-Host "  Mailpit    http://localhost:8025 (local email inbox)" -ForegroundColor Green
Write-Host "  RabbitMQ   http://localhost:15672" -ForegroundColor DarkGray
Write-Host ""
Write-Host "  Demo org slug : acme-support" -ForegroundColor Yellow
Write-Host "  Admin login   : admin@acme-support.demo" -ForegroundColor Yellow
Write-Host "  Agent login   : sam@acme-support.demo" -ForegroundColor Yellow
Write-Host "  Password      : Demo@SignalDesk1!" -ForegroundColor Yellow
Write-Host ""
if (-not $SkipSeed) {
    Write-Host "  Demo data seeding : enabled (SIGNALDESK_SEED_DEMO=true)" -ForegroundColor DarkGray
    Write-Host "  Set -SkipSeed to disable." -ForegroundColor DarkGray
}
Write-Host "  Stop the application with: docker compose --profile application down" -ForegroundColor DarkGray
Write-Host ""
