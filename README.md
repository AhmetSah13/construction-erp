# Construction ERP

A web-based project, current-account and financial management system for
construction companies.

## Status

The repository bootstrap is complete: solution structure, database container, health
checks, OpenAPI, and the backend, component and end-to-end test foundations all run.

**No business module is implemented.** There are no entities, no migrations and no
business endpoints yet.

## Approved Stack

- ASP.NET Core Web API
- C# and .NET 10
- Entity Framework Core
- PostgreSQL
- React and TypeScript
- Vite
- Docker Compose
- xUnit
- Vitest
- Playwright
- OpenAPI

## Architecture

The application is developed as a modular monolith.

```
backend/          ASP.NET Core solution (Domain, Application, Infrastructure, Api + tests)
frontend/         React + TypeScript + Vite application, component tests and Playwright E2E
infrastructure/   Docker Compose definitions for local development
docs/             Product, architecture, decision and testing documentation
```

See:

- `CLAUDE.md`
- `docs/product/`
- `docs/architecture/`
- `docs/decisions/`
- `docs/testing/`
- `docs/workflows/`

## Prerequisites

| Tool | Version |
|---|---|
| .NET SDK | 10.0.300 (pinned in `global.json`) |
| Node.js | 24.18.1 (pinned in `.node-version`) |
| Docker | required for the database and for backend integration tests |

## Local Development

### 1. Start the database

```bash
cp infrastructure/.env.example infrastructure/.env
docker compose -f infrastructure/docker-compose.yml up -d
```

PostgreSQL listens on **localhost:5433**. Port 5433 is the default because 5432 is
frequently taken by a natively installed PostgreSQL service.

### 2. Install dependencies

```bash
dotnet restore backend/ConstructionERP.sln
npm --prefix frontend install
npx --prefix frontend playwright install chromium
```

### 3. Run

```bash
dotnet run --project backend/src/ConstructionERP.Api
```

```bash
npm --prefix frontend run dev
```

| Endpoint | URL |
|---|---|
| Frontend | http://localhost:5173 |
| API | http://localhost:5080 |
| API reference (Scalar) | http://localhost:5080/scalar/v1 |
| OpenAPI document | http://localhost:5080/openapi/v1.json |
| Liveness | http://localhost:5080/health/live |
| Readiness | http://localhost:5080/health/ready |

The Vite dev server proxies `/api`, `/openapi` and `/health` to the API, so the browser
only ever talks to one origin and no CORS configuration is needed.

Development runs plain HTTP. HTTPS is terminated by Nginx in production.

## Verification

```bash
dotnet build backend/ConstructionERP.sln --configuration Release
dotnet test backend/ConstructionERP.sln --configuration Release
npm --prefix frontend run lint
npm --prefix frontend run build
npm --prefix frontend run test
npm --prefix frontend run e2e
```

**Docker must be running for the backend tests.** Integration tests start their own
throwaway PostgreSQL container through Testcontainers (ADR-004) and never touch your
development database. They fail rather than falling back to an in-memory provider.

If Playwright reports `browserType.launch: spawn UNKNOWN` on Windows, its bundled Chromium
is being blocked by App Control. Run E2E against an installed, signed browser instead:

```bash
PLAYWRIGHT_CHANNEL=msedge npm --prefix frontend run e2e
```
