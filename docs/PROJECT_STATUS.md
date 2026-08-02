# Project Status

_Current-state snapshot, not a log. Update in place when state changes; do not append
dated history here — Git and the ADRs in `docs/decisions/` are the historical record._

## Completed Product Modules

- Identity: cookie authentication, antiforgery, Administrator role, sign-in/out,
  current-user (ADR-005).
- Projects and Parties: domain, API and UI (ADR-006).
- Finance — operational ledger: append-only `FinancialMovement`, no mutable balance
  columns (ADR-007).
- Finance — supplier payments and settlement (ADR-008).
- Finance — customer receivables and collections (ADR-009).
- Finance — financial opening entries and settlement (Financial Onboarding): lets a
  company entering the system record supplier, customer and account opening
  positions as explicit ledger entries; settled through the existing payment and
  collection workflows (ADR-010). Backend and frontend both complete and merged.
- Finance — derived summaries (party, project and account balances derived from
  movements, not stored).
- Shared UI design system, with Projects, Parties, Financial Accounts, Expenses,
  Supplier Payments and Customer Finance all built or redesigned on it.

- Inventory — Product, UnitOfMeasure and Warehouse domain/backend foundation
  (INV-01): entities, validation, archive/restore, unique codes, API contracts,
  the initial migration and its default "Ana Depo" warehouse seed (ADR-011).
- Inventory — Product, UnitOfMeasure and Warehouse management UI (INV-02):
  Turkish list/detail/form screens for all three, under a new "Envanter"
  sidebar group; search, archived filtering, pagination, archive/restore with
  confirmation, and a product base-unit selector sourced from active units of
  measure. Backend and frontend both complete and merged.
- Infrastructure — Local Full-Stack Docker (INF-01): `docker compose up --build`
  containerises PostgreSQL, the API and the frontend for local development, in
  addition to the pre-existing `docker compose up postgres` database-only mode.
  See "Local Development" below.

Not yet started: CashAndBank as a module boundary distinct from Finance,
ChecksAndNotes, Documents, a dedicated Audit module, Reporting, Settings, and
every inventory/material-sales capability beyond the INV-01/INV-02 foundation
(stock quantities, stock movements, purchasing, sales, project issues,
pricing, imports).

## Newly Confirmed Product Requirement

The business is now understood to be a hybrid company: it also purchases and
stores construction materials, sells them to external customers, and may
consume warehouse materials in its own projects. Scope and architecture are
recorded in ADR-011.

## Current Product Stage

MVP build-out. The core party/project/finance operational loop — expenses,
payments, receivables, collections, summaries, and opening balances — is
implemented, tested and merged. The Inventory module has its
Product/UnitOfMeasure/Warehouse backend foundation and management UI
(INV-01, INV-02); the next step is the append-only stock movement ledger
(INV-03). See `docs/ACTIVE_TASK.md`. Financial Opening Import (bulk
CSV/Excel import of opening balances) remains planned but is deferred until
it can be reconsidered alongside product and opening-stock import (see
`docs/ROADMAP.md`).

## Local Development

Two supported local startup modes, both from the repository-root `compose.yaml`
(INF-01; see `infrastructure/README.md` for the full command reference). Every
command runs from the repository root — no `-f` flag, no directory change:

- **Database-only** (pre-existing): `docker compose up postgres -d` starts
  PostgreSQL only. The API (`dotnet run`) and frontend (`npm run dev`) still run
  on the host, unchanged from before INF-01.
- **Full-stack** (new): `docker compose up --build` additionally containerises
  the API and the frontend. The frontend
  container's Nginx serves the built SPA and proxies `/api`, `/openapi`, `/health`
  and `/scalar` to the API container, so the browser stays same-origin exactly as
  it does with the Vite dev-server proxy — no CORS configuration exists anywhere in
  the repository. The containerised API runs in the Development ASP.NET Core
  environment, which is what applies pending migrations and seeds the
  Administrator role at startup; this is the same Development-only behaviour host
  development already relies on, not a new migration mechanism.

## Test Levels

Per `docs/testing/test-strategy.md`: backend unit (xUnit), backend integration
(xUnit + Testcontainers against real PostgreSQL), frontend component (Vitest),
end-to-end (Playwright). All four layers have coverage for the finance modules
listed above; see that document for the full per-layer breakdown rather than a
count duplicated here, since counts go stale immediately.

## Known Limitations and Risks

- `docs/testing/test-strategy.md`'s "Current state" and "Target scenario" sections
  still describe the bootstrap-era harness and understate what is now covered.
  Refreshing it is tracked in `docs/ROADMAP.md`.
- CSV/Excel import of opening balances is not yet built; opening positions must be
  entered one at a time today.
- Batch settlement (one payment or collection covering several opening positions)
  is explicitly not supported (ADR-010 follow-up) and is not currently planned.
- Audit history is a CLAUDE.md and MVP-scope requirement; no dedicated Audit module
  exists yet — whether/where security-sensitive actions are currently recorded
  should be confirmed before assuming coverage.
- CashAndBank, ChecksAndNotes, Documents, Reporting and Settings have no dedicated
  module code yet, so those MVP-scope items are unimplemented.
- Beyond the INV-01/INV-02 foundation and management UI, Inventory has no
  code yet: no stock quantities or movements, no purchasing, no sales, no
  project issues, no pricing. Negative-stock policy and project-issue
  cost-valuation method are explicit unresolved decisions flagged in ADR-011
  that must be settled before purchase/sale/issue posting is implemented
  (INV-05/06/07).

## Currently Active Work

INV-01 (backend foundation) and INV-02 (management UI) for
Product/UnitOfMeasure/Warehouse are complete; the next task is the
append-only stock movement ledger and stock summaries (INV-03). See
`docs/ACTIVE_TASK.md`.

Financial Opening Entries import (CSV/Excel bulk import) remains planned but is
deferred: its contract design (previously active) is paused until the import
boundary can be reconsidered alongside product and opening-stock import in the
Inventory package.

## Next Three Planned Tasks

1. INV-03: Append-only stock movement ledger and stock summaries (active task).
2. INV-04: Opening stock and stock adjustment workflow.
3. INV-05: Purchasing and goods receipt.

Full breakdown and dependencies: `docs/ROADMAP.md`.
