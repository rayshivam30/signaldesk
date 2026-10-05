# SignalDesk — developer convenience targets
# Requires: dotnet, node/npm, docker, docker compose
#
# Usage:
#   make setup      — first-time local setup (generates secrets, starts deps, migrates, seeds)
#   make dev        — start API (dotnet watch) and frontend (vite) in background
#   make test       — run all backend + frontend unit tests
#   make test-e2e   — run Playwright browser journeys against mock API
#   make compose    — docker compose up with application profile (API + frontend)
#   make migrate    — apply EF Core migrations to the local DB
#   make lint       — lint frontend
#   make build      — build backend (Release) + frontend
#   make clean      — remove build artefacts

.PHONY: setup dev test test-e2e test-live compose migrate lint build clean

setup:
	pwsh scripts/setup-local.ps1

dev:
	@echo "Start these in separate terminals:"
	@echo "  Backend : cd backend && dotnet watch run --project SignalDesk.Api"
	@echo "  Frontend: cd frontend && npm run dev"

migrate:
	dotnet ef database update \
	  --project backend/SignalDesk.Infrastructure \
	  --startup-project backend/SignalDesk.Api

test:
	dotnet test backend/SignalDesk.slnx --configuration Release
	cd frontend && npm run test:unit

test-e2e:
	cd frontend && npm run test:e2e

test-live:
	cd frontend && npm run test:e2e:live

compose:
	docker compose --profile application up -d --build

compose-obs:
	docker compose --profile application --profile observability up -d --build

lint:
	cd frontend && npm run lint

build:
	dotnet build backend/SignalDesk.slnx --configuration Release --no-restore
	cd frontend && npm run build

clean:
	dotnet clean backend/SignalDesk.slnx
	rm -rf frontend/dist frontend/.vite
