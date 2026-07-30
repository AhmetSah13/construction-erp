# ADR-004: Integration Test Database Strategy

- Status: Accepted
- Date: 2026-07-30

## Context

ADR-002 states that database-specific behavior must be tested with PostgreSQL rather than
an in-memory substitute.

The financial rules this system depends on are precisely the ones an in-memory provider
gets wrong: `decimal` precision and scale, transaction isolation, unique and check
constraints, foreign keys, and `timestamptz` handling. A test suite that passes against
EF Core InMemory proves nothing about those.

## Decision

Backend integration tests run against a **real PostgreSQL instance started by
Testcontainers** (`Testcontainers.PostgreSql`, image `postgres:18-alpine`).

- One container is started per test run and shared through an xUnit collection fixture
  (`PostgresDatabaseFixture` + `ApiCollectionDefinition`). Container startup is a few
  seconds and must not be paid per test class.
- The container is separate from the local development database in
  `infrastructure/docker-compose.yml` and listens on a random port. Running the test suite
  never touches development data.
- `ApiFactory` hosts the real API through `WebApplicationFactory<Program>` and overrides
  **only** the connection string. The dependency-injection graph, middleware pipeline and
  EF Core provider under test are the production ones.

### EF Core InMemory is not used

Not as a substitute, not as a fallback, not for "fast" tests.

### Docker is a hard requirement

If Docker is unavailable the integration tests **fail**. They are not skipped and they do
not silently switch providers. This follows `CLAUDE.md` engineering rule 21.

## Consequences

### Positive

- Constraints, transactions and exact decimal arithmetic are genuinely exercised.
- The tested composition matches the deployed composition.
- The same strategy runs unchanged on the GitHub Actions Ubuntu runner.

### Negative

- Docker must be running to test the backend locally.
- Roughly 3-6 seconds of container startup per test run.

## Follow-up

`PostgresDatabaseFixture.InitializeAsync` applies the migrations with `Database.MigrateAsync()`
as of the Identity foundation (ADR-005).

`Respawn` was adopted with the Projects and Parties modules (ADR-006).
`PostgresDatabaseFixture.ResetApplicationDataAsync` deletes every business row before each
test that writes data. The `__EFMigrationsHistory` and `AspNet*` tables are excluded, so the
schema and the single seeded administrator survive; the whole assembly shares one xUnit
collection, so no reset ever races a test running in parallel.
