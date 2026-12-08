# Construction ERP

[![CI](https://github.com/AhmetSah13/construction-erp/actions/workflows/ci.yml/badge.svg)](https://github.com/AhmetSah13/construction-erp/actions/workflows/ci.yml)

A web-based project, current-account, finance and inventory management system for construction
companies, built as a **portfolio project** to demonstrate backend, full-stack and test-automation
engineering. It is not a commercial product release and has not been deployed to production.

The focus is correctness of money and stock: an append-only ledger, explicit reversals instead of
deletes, PostgreSQL row locking for concurrent operations, and a test suite that runs against a real
PostgreSQL instance.

## What is implemented

| Area | Capabilities |
|---|---|
| Identity | Cookie authentication, antiforgery protection, lockout, Administrator role, sign-in/out |
| Projects & Parties | Projects, suppliers/customers (parties), archive/restore |
| Finance | Expenses, supplier payments, customer receivables and collections, financial accounts, opening positions, party/project/account summaries; Draft → Posted → Reversed lifecycle |
| Inventory | Products, units, warehouses; append-only stock movements; opening stock and adjustments; goods receipts; supplier returns; moving-average valuation; project material issue/return; material sales; customer returns |
| Import | CSV import (preview/commit) for products and opening stock, idempotent by content hash |
| UI | Turkish React interface for all of the above |

**Not implemented:** treasury, checks and promissory notes, document attachments, user/role
administration, a general audit trail, dashboards and reporting beyond the finance summaries,
production deployment. The system has a single role (`Administrator`) that satisfies every
permission; see [Known limitations](#known-limitations).

## Architecture

A layered monolith organised into business folders (Projects, Parties, Finance, Inventory). Dependency
direction is enforced by project references: the Domain depends on nothing, and the Application layer
never references Infrastructure.

```mermaid
flowchart LR
    Browser["React SPA<br/>TypeScript, TanStack Query,<br/>SignalR client (toasts)"] -->|"same-origin /api, /hubs<br/>cookie + X-CSRF-TOKEN"| Nginx
    Nginx["Nginx<br/>static files + reverse proxy"] --> Api

    subgraph Backend["ASP.NET Core 10"]
        Api["Api<br/>Minimal API endpoints, auth,<br/>SignalR hub, MassTransit consumer,<br/>Hangfire server, Serilog, OpenTelemetry"]
        App["Application<br/>use-case services,<br/>repository ports"]
        Dom["Domain<br/>entities, lifecycle rules"]
        Infra["Infrastructure<br/>EF Core, repositories,<br/>Identity, migrations, cache"]
        Api --> App --> Dom
        Api --> Infra
        Infra --> App
        Infra --> Dom
    end

    Infra -->|"Npgsql, transactions,<br/>SELECT ... FOR UPDATE"| PG[("PostgreSQL 18<br/>+ hangfire schema")]
    Infra -.->|"cache-aside, optional"| Redis[("Redis 7")]
    App -.->|"GoodsReceiptPosted<br/>after commit"| Rabbit[("RabbitMQ")]
    Rabbit -.->|"consume"| Api
    Api -.->|"traces + metrics (OTLP / console)"| Otel["OpenTelemetry<br/>collector (optional)"]
```

Decisions are recorded as ADRs in [`docs/decisions/`](docs/decisions/) (modular monolith, PostgreSQL,
authentication, the operational financial ledger, supplier/customer settlement, inventory and valuation).

## Technology

| Layer | Stack |
|---|---|
| Backend | C#, .NET 10, ASP.NET Core Minimal APIs, EF Core 10 + Npgsql, FluentValidation, OpenAPI (Scalar) |
| Database | PostgreSQL 18 |
| Caching / jobs / messaging | Redis 7 (`IDistributedCache`), Hangfire + PostgreSQL storage, MassTransit 8.5 + RabbitMQ 4, SignalR |
| Observability | Serilog (JSON console), OpenTelemetry (ASP.NET Core, HttpClient, Npgsql; console or OTLP export) |
| Frontend | React 19, TypeScript, Vite, TanStack Query, react-hook-form, Tailwind CSS |
| Tests | xUnit v3, Testcontainers, Respawn, `WebApplicationFactory`, Vitest + Testing Library, Playwright |
| Infrastructure | Docker Compose (local), Nginx, GitHub Actions |

## Integrations

All four are optional at runtime: with their settings off (the default outside Docker Compose) the API needs
only PostgreSQL, and the core test suites run without Redis or RabbitMQ.

| Use case | What it does | Where |
|---|---|---|
| **Serilog** | One JSON object per line on the console. Every request gets an `X-Correlation-Id` (a caller-supplied value is accepted only if short and `[A-Za-z0-9_-]`) and the log lines carry the OpenTelemetry trace/span ids (`@tr`, `@sp`). Request lines hold method, path, status and duration only: no query string, headers, bodies or SQL parameters. | `Api/Observability/` |
| **Redis cache** | Cache-aside for one read model, the project revenue summary (`GET /api/projects/{id}/revenue-summary`). TTL is `Caching:ProjectRevenueSummaryTtlSeconds` (default 60). An EF Core interceptor evicts a project's entry only after the transaction that added a receivable-position movement (or edited the project) has committed. Redis failures are logged and the query runs against PostgreSQL. | `Infrastructure/Caching/` |
| **Hangfire** | Recurring daily job (`BackgroundJobs:OverdueReceivablesCron`, UTC, default `0 6 * * *`) that logs a structured summary of posted, not fully collected receivables past their due date: counts and ageing buckets only, no amounts or names. Read-only, so a retry or duplicate run is harmless. Dashboard at `/hangfire`, read-only, behind the `Operations.BackgroundJobs.View` policy. | `Api/BackgroundJobs/` |
| **RabbitMQ + MassTransit + SignalR** | Posting a goods receipt publishes `GoodsReceiptPosted` (id and receipt number only) after the commit. A consumer pushes it over the authenticated `/hubs/notifications` hub (requires `Inventory.Purchasing.Read`) and the SPA shows a toast. Retries: exponential, then the `_error` queue. Duplicates: the event id is claimed atomically and a redelivery is skipped. | `Api/Notifications/`, `frontend/src/notifications/` |
| **OpenTelemetry** | Traces for ASP.NET Core, outgoing HTTP and Npgsql; `http.server.request.duration` metrics. `Telemetry:Exporter` is `none` (default), `console` or `otlp` (`Telemetry:OtlpEndpoint`). No collector is shipped. | `Api/Observability/TelemetrySetup.cs` |

Configuration keys (environment form `Section__Key`): `Caching:RedisConnectionString`, `BackgroundJobs:Enabled`,
`Messaging:Enabled|Host|Port|Username|Password`, `Telemetry:Exporter|OtlpEndpoint`. No credentials are committed;
Compose uses clearly local-only defaults for RabbitMQ that `.env` can override (`RABBITMQ_USER`, `RABBITMQ_PASSWORD`).

## Engineering highlights

- **Ledger integrity.** Balances and stock on hand are derived from append-only movements; no mutable
  balance columns. Posted records are never edited or hard-deleted: corrections are reversal counter-records,
  and filtered unique indexes allow at most one reversal per original
  ([`FinancialMovementConfiguration.cs`](backend/src/ConstructionERP.Infrastructure/Persistence/Configurations/FinancialMovementConfiguration.cs)).
- **Concurrency control in PostgreSQL.** Posting and reversal run in explicit transactions that take
  `SELECT ... FOR UPDATE` locks in a fixed order and re-validate under the lock; stock writes also use an
  advisory transaction lock
  ([`SupplierPaymentRepository.cs`](backend/src/ConstructionERP.Infrastructure/Persistence/Finance/SupplierPaymentRepository.cs),
  [`StockMovementRepository.cs`](backend/src/ConstructionERP.Infrastructure/Persistence/Inventory/StockMovementRepository.cs)).
- **Money and quantities.** `decimal` with explicit database precision; no `float`/`double` for amounts.
- **Rich domain model.** Private setters, factory methods, injected clock, lifecycle guards.
- **Security basics.** HttpOnly, SameSite=Strict cookies (`__Host-` prefixed and Secure outside Development),
  antiforgery validation on every unsafe request, generic sign-in errors, account lockout, a deny-by-default
  fallback authorization policy and one permission policy per endpoint.
- **Build quality.** Nullable reference types, warnings as errors, NuGet audit, central package management.

## Testing

Results below were measured on 2026-12-08 on Windows 11 with .NET SDK 10.0.404 and Docker 29.9.3. The
backend and the Vitest suite were last run after the Redis/Hangfire/RabbitMQ/SignalR/OpenTelemetry integrations
were added; Vitest ran on Node 24.18.1 (the version in `.node-version`).

| Suite | Executed | Passed | Failed | Skipped |
|---|---:|---:|---:|---:|
| Backend unit (xUnit v3) | 298 | 298 | 0 | 0 |
| Backend integration (Testcontainers: PostgreSQL 18, Redis 7, RabbitMQ 4) | 362 | 362 | 0 | 0 |
| Frontend component (Vitest, Node 24.18.1) | 455 | 455 | 0 | 0 |
| End-to-end (Playwright, isolated Docker stack, Edge channel, 1 worker) | 19 | 19 | 0 | 0 |
| End-to-end notification smoke (`e2e/notifications.spec.ts`, run on its own) | 1 | 1 | 0 | 0 |

- The 19 end-to-end specs were last run in full before the integrations were added; after them only the new
  notification smoke spec was run (a second session posts a goods receipt and the open session shows the toast).
- Frontend line coverage (measured before the integrations) is 80.56 % (statements 80.35 %, branches 76.96 %, functions 72.62 %, measured
  with Vitest/v8). **Backend coverage is not measured.**
- Integration tests start a throwaway PostgreSQL container per run, reset data with Respawn and never use an
  in-memory provider. They include deterministic lock-contention tests, database-constraint tests and
  migration-upgrade tests on populated data.
- **Known test-environment limitations**
  - On Node 26 the Vitest suite shows **18 failures**, all in `AppLayout.test.tsx` (`window.localStorage`
    is `undefined`). The same file passes on Node 24, which is what `package.json` requires, so this is an
    environment incompatibility rather than a product defect.
  - Playwright is **not** run in CI; run it locally against the isolated stack (see below).
  - An earlier run of the exploratory `forensic-backnav-audit.spec.ts` timed out (18/19). Cause: an unbounded
    `textContent()` call on a selector that does not exist, combined with no `actionTimeout` in the config.
    The call now has an explicit timeout and the suite passes 19/19. That spec is an exploratory
    navigation audit, not a business-rule test.
  - On Windows with App Control, Playwright's bundled Chromium may be blocked; set `PLAYWRIGHT_CHANNEL=msedge`.

## Getting started

Prerequisites: .NET SDK 10 (version pinned in `global.json`), Node.js 24.x (`.node-version`), Docker.
Backend integration tests need a running Docker daemon.

### Full stack in Docker (quickest)

```bash
cp .env.example .env     # then set BOOTSTRAP_ADMIN_EMAIL / _PASSWORD / _DISPLAY_NAME in .env
docker compose up --build
```

This also starts Redis and RabbitMQ and turns the integrations on for the API container. Open
http://localhost:8080. The API is on http://localhost:8081. To see telemetry, set `TELEMETRY_EXPORTER=console` in
`.env`. The Hangfire dashboard is at http://localhost:8080/hangfire after signing in as the administrator. No account exists until the three
`BOOTSTRAP_ADMIN_*` values are set; the password needs at least 12 characters with upper-case, lower-case, a
digit and a symbol. These containers run the **Development** environment and are for local use only.

### Host development

```bash
docker compose up postgres redis rabbitmq -d       # PostgreSQL on localhost:5433 (redis/rabbitmq optional)
dotnet restore backend/ConstructionERP.sln
dotnet tool restore
npm --prefix frontend ci

dotnet user-secrets --project backend/src/ConstructionERP.Api set "Identity:BootstrapAdministrator:Email" "you@example.test"
dotnet user-secrets --project backend/src/ConstructionERP.Api set "Identity:BootstrapAdministrator:Password" "<your own password>"
dotnet user-secrets --project backend/src/ConstructionERP.Api set "Identity:BootstrapAdministrator:DisplayName" "Your Name"

# Optional: switch the integrations on for the host-run API
#   Caching__RedisConnectionString=localhost:6379  BackgroundJobs__Enabled=true
#   Messaging__Enabled=true Messaging__Username=erp Messaging__Password=local_dev_only_change_me
dotnet run --project backend/src/ConstructionERP.Api   # http://localhost:5080
npm --prefix frontend run dev                           # http://localhost:5173
```

| Endpoint | URL |
|---|---|
| API reference (Scalar) | http://localhost:5080/scalar/v1 |
| OpenAPI document | http://localhost:5080/openapi/v1.json |
| Liveness / readiness | `/health/live`, `/health/ready` |

In Development the API applies pending migrations at startup. See [`infrastructure/README.md`](infrastructure/README.md)
for Docker details and [`docs/DEMO_RUNBOOK.md`](docs/DEMO_RUNBOOK.md) for a guided demo dataset and screen order.

### Running the tests

```bash
dotnet test backend/ConstructionERP.sln --configuration Release
npm --prefix frontend run lint
npm --prefix frontend run build
npm --prefix frontend run test
```

Playwright specs that create data must only run against the isolated stack, never the demo stack on `:8080`
(`frontend/e2e/guard.ts` enforces this):

```bash
docker compose -f compose.yaml -f compose.e2e.yaml up -d --build
# PowerShell: $env:E2E_BASE_URL = "http://localhost:8090"; $env:PLAYWRIGHT_CHANNEL = "msedge"
npm --prefix frontend run e2e:isolated
docker compose -f compose.yaml -f compose.e2e.yaml down
```

### Database migrations

```bash
dotnet dotnet-ef migrations add <Name> --project backend/src/ConstructionERP.Infrastructure --startup-project backend/src/ConstructionERP.Api --output-dir Persistence/Migrations
```

Applied migrations are never edited; add a new one instead.

## Authentication API

| Endpoint | Anonymous | Purpose |
|---|---|---|
| `GET /api/auth/csrf` | yes | Issues the antiforgery cookie and returns the request token |
| `POST /api/auth/sign-in` | yes | Exchanges credentials for the authentication cookie |
| `POST /api/auth/sign-out` | no | Clears the authentication cookie |
| `GET /api/auth/me` | no | Returns the signed-in user and roles |

Every other endpoint requires authentication, and every unsafe request must carry the token in the
`X-CSRF-TOKEN` header. There is no registration or password-reset endpoint. See ADR-005.

## Known limitations

This is a portfolio project; these are deliberate scope boundaries, not hidden defects.

- **No audit trail.** Posting and reversal do not record which user performed them.
- **Single role.** Every permission is satisfied by `Administrator`; there is no segregation of duties and no
  user administration.
- **Not production-ready.** Migrations and the first administrator are provisioned only in Development; the
  Docker images and the Nginx config have no TLS, security headers or non-root hardening.
- **Single currency in reporting.** Statements assume TRY although entities carry a currency.
- **Ledger immutability is enforced by application code and unique indexes**, not by database triggers or
  restricted database roles.
- **Frontend development dependencies** carry npm advisories (see `npm audit`); the production runtime
  dependencies report none.
- **Notifications are best effort.** There is no outbox: the event is published right after the commit, so it
  is lost if RabbitMQ is down (the publish times out after `Messaging:PublishTimeoutSeconds` and the posting still
  succeeds) or the process stops between commit and publish. Duplicate suppression is per process and in memory.
  The hub authorizes at connection time only, and only goods-receipt posting emits an event.
- **Cache staleness window.** A read that started before a commit can repopulate the cache just after the
  eviction; the TTL bounds it. The cache key has no per-user dimension because every permitted caller sees the
  same data today; it must gain one if narrower roles are introduced.
- **MassTransit is pinned to 8.5.12**, the last Apache-2.0 line; v9+ is commercially licensed.
- **Telemetry** has no bundled collector or dashboards; Hangfire's job log uses UTC dates.
- No LICENSE has been chosen yet.

## Documentation

- [`CLAUDE.md`](CLAUDE.md) — engineering rules for AI-assisted sessions
- [`docs/decisions/`](docs/decisions/) — architecture decision records
- [`docs/product/`](docs/product/) — vision, scope, glossary
- [`docs/testing/test-strategy.md`](docs/testing/test-strategy.md) — test layers and rules
- [`docs/PROJECT_STATUS.md`](docs/PROJECT_STATUS.md) and [`docs/ROADMAP.md`](docs/ROADMAP.md) — status and plan

This project was developed with AI assistance under the documented constraints in `CLAUDE.md` and
`docs/AI_WORKFLOW.md`.
