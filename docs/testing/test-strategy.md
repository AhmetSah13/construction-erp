# Test Strategy

## Layers

| Layer | Project / location | Runner | What it covers |
|---|---|---|---|
| Backend unit | `backend/tests/ConstructionERP.UnitTests` | xUnit v3 | Domain and application rules in isolation. No database, no HTTP. |
| Backend integration | `backend/tests/ConstructionERP.IntegrationTests` | xUnit v3 + Testcontainers | The real API against a real PostgreSQL instance (ADR-004). |
| Frontend component | `frontend/src/**/*.test.tsx` | Vitest + Testing Library | Component behavior in jsdom. |
| End-to-end | `frontend/e2e` | Playwright | The application as a user experiences it in a browser. |

## Rules

- Every business rule gets a test (`CLAUDE.md` rule 23).
- Failing tests are fixed, never hidden, skipped or weakened (`CLAUDE.md` rule 21).
- Integration tests use PostgreSQL. EF Core InMemory is not an accepted substitute
  (ADR-002, ADR-004).
- Monetary assertions use `decimal`. `float` and `double` never appear in a financial
  assertion.
- Tests are named `Method_Scenario_ExpectedResult` so a failure is readable without
  opening the file. CA1707 is disabled for test projects only, in
  `backend/tests/.editorconfig`.

## Current state (bootstrap)

The suite proves the harness works; it does not yet cover business behavior.

| Test | Asserts |
|---|---|
| `HarnessSmokeTests` | Unit test discovery and execution work. Delete when the first real domain rule is tested. |
| `HealthEndpointTests.Live_ReportsHealthy_WithoutCheckingDependencies` | `/health/live` returns 200 and runs no dependency checks. |
| `HealthEndpointTests.Ready_ReportsHealthy_WhenPostgresIsReachable` | `/health/ready` returns 200 with a healthy `database` check against real PostgreSQL. |
| `HealthEndpointTests.Ready_DoesNotLeakDiagnosticDetail` | The health payload contains no credentials, host names or exception text. |
| `OpenApiDocumentTests.OpenApiDocument_IsServed_InDevelopment` | `/openapi/v1.json` is served and carries the configured title and version. |
| `frontend/src/App.test.tsx` | The application shell heading renders. |
| `frontend/e2e/smoke.spec.ts` | The shell loads in a real browser. |

## Target scenario

The critical vertical scenario in `docs/workflows/first-vertical-slice.md` — sign in,
create a project, create a supplier, post a 100,000 TRY expense, record a 40,000 TRY
payment, verify a 60,000 TRY liability and a 100,000 TRY project cost, access the invoice,
and see the audit trail — must eventually be covered by both an integration test and an
end-to-end test. **None of it is implemented yet.**

## Prerequisites

Backend integration tests require a running Docker daemon. There is no fallback.

Playwright's bundled Chromium is unsigned and is blocked by Windows App Control on some
machines. Set `PLAYWRIGHT_CHANNEL=msedge` (or `chrome`) to run E2E against an installed,
signed browser. CI and Linux use the bundled Chromium.

## CI

`.github/workflows/ci.yml` runs the backend (restore, Release build, tests) and the
frontend (`npm ci`, lint, build, component tests). Playwright is not yet part of CI: the
only E2E test covers a static shell. It joins CI with the first vertical slice.
