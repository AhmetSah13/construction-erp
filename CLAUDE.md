# CLAUDE.md

## Project

Construction ERP is a web-based construction company management system.

The initial product focuses on:

- Projects and construction sites
- Parties and current accounts
- Income and expenses
- Collections and payments
- Cash and bank accounts
- Checks and promissory notes
- Documents
- Audit history
- Project-based financial reporting

## Approved Technology Stack

- Backend: ASP.NET Core Web API
- Language: C#
- Runtime: .NET 10
- ORM: Entity Framework Core
- Database: PostgreSQL
- PostgreSQL provider: Npgsql
- Frontend: React, TypeScript and Vite
- Backend tests: xUnit
- Frontend tests: Vitest
- End-to-end tests: Playwright
- Local infrastructure: Docker Compose
- Production target: Ubuntu VPS, Docker and Nginx
- API documentation: OpenAPI

Do not change the approved stack without an explicit architecture decision.

## Architecture

The system is a modular monolith, organized into bounded business modules (see
ADR-001 in `docs/decisions/` for the module boundary rationale).

Do not introduce microservices.

Do not introduce distributed messaging infrastructure unless a verified requirement
makes it necessary.

Do not add Redis unless a concrete use case has been approved.

Do not introduce generic repositories, unnecessary interfaces or abstraction layers,
or CQRS/MediatR/event buses without an explicit architecture decision.

## Engineering Rules

1. Inspect the repository before making changes; explain the existing state before
   implementing.
2. Create a small, explicit implementation plan before writing code.
3. Stay inside the requested task scope. Do not make speculative changes or silently
   refactor unrelated code.
4. Enable nullable reference types; treat compiler warnings seriously.
5. Use async APIs where appropriate.
6. Never store secrets or real customer data in the repository.
7. Do not hide, skip or weaken failing tests.
8. Add or update tests for every business rule.
9. Do not modify deployment files outside the requested scope.

## Financial Integrity

The application distinguishes:

- Income from collection
- Expense from payment
- Liability from cash movement
- Draft records from posted records

Rules:

- Never use `float` or `double` for monetary amounts; use `decimal`.
- Balances must be derived from authoritative financial movements. Do not maintain
  independent mutable balance fields unless their consistency strategy has been
  explicitly approved and documented (see ADR-007).
- Financial records follow a lifecycle: Draft -> Posted -> Reversed.
- Posted transactions must not be edited in a way that changes their financial
  effect. Corrections are explicit reversal operations, never hard deletes.
- Critical financial operations (posting, reversal, settlement) must be atomic.

## Migration and Database Safety

- Do not edit previously applied migrations; add a new migration instead.
- Do not run destructive database commands (drops, truncates, manual data deletion)
  against any shared or persistent database.
- Do not hard-delete posted financial records at the database level.
- Integration tests run against a real, isolated PostgreSQL instance (Testcontainers
  per ADR-004), never a shared development database and never an in-memory
  substitute.

## Security

- Authorization must be enforced on the server. Hiding frontend buttons is not
  authorization.
- Use policy-based authorization for business permissions.
- Protect all non-public API endpoints.
- Use secure cookie-based authentication unless another model is approved.
- Record security-sensitive and financially significant actions.
- Uploaded files must be validated and protected from unauthorized access.

## Working Rules for AI-Assisted Sessions

- One main task per session. Finish, verify and report before starting an unrelated
  task.
- Read only the files the current task needs. Do not scan the whole repository or
  unrelated modules for context; search for what you need instead.
- Do not commit or push unless the user explicitly asks for it in that session.
- Report every changed file and every command executed; stop after completing the
  requested task rather than starting the next one automatically.

See `docs/AI_WORKFLOW.md` for the full session workflow and model routing guidance,
`docs/PROJECT_STATUS.md` for current state, and `docs/ACTIVE_TASK.md` for the task in
progress.
