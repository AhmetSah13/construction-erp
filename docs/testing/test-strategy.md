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

## Current state

Verified on 2026-12-08 (Windows 11, .NET SDK 10.0.404, Docker 29.9.3, Node 24.18.1 for the
frontend):

| Suite | Executed | Passed | Failed | Skipped |
|---|---:|---:|---:|---:|
| Backend unit (xUnit v3) | 298 | 298 | 0 | 0 |
| Backend integration (Testcontainers: PostgreSQL 18, Redis 7, RabbitMQ 4) | 362 | 362 | 0 | 0 |
| Frontend component (Vitest) | 455 | 455 | 0 | 0 |
| End-to-end (Playwright, isolated stack, Edge channel) | 19 | 19 | 0 | 0 |

Frontend line coverage (Vitest, v8): 80.56 %. Backend coverage is not measured. See the root
`README.md` "Testing" section for environment notes and known limitations.

## Prerequisites

Backend integration tests require a running Docker daemon. There is no fallback.

Playwright's bundled Chromium is unsigned and is blocked by Windows App Control on some
machines. Set `PLAYWRIGHT_CHANNEL=msedge` (or `chrome`) to run E2E against an installed,
signed browser. CI and Linux use the bundled Chromium.

## CI

`.github/workflows/ci.yml` runs the backend (restore, Release build, tests) and the frontend
(`npm ci`, lint, build, component tests). Playwright is **not** part of CI; it runs locally against
the isolated stack from `compose.e2e.yaml`.
