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

Not yet started: CashAndBank as a module boundary distinct from Finance,
ChecksAndNotes, Documents, a dedicated Audit module, Reporting, Settings,
Inventory and material sales.

## Newly Confirmed Product Requirement

The business is now understood to be a hybrid company: it also purchases and
stores construction materials, sells them to external customers, and may
consume warehouse materials in its own projects. This is a newly confirmed
product requirement, not yet implemented. Scope and architecture are recorded
in ADR-011; no inventory backend, frontend or database code exists yet.

## Current Product Stage

MVP build-out. The core party/project/finance operational loop — expenses,
payments, receivables, collections, summaries, and opening balances — is
implemented, tested and merged. Inventory and material-sales scope design
(ADR-011) is the active line of work; see `docs/ACTIVE_TASK.md`. Financial
Opening Import (bulk CSV/Excel import of opening balances) remains planned but
is deferred until it can be reconsidered alongside product and opening-stock
import (see `docs/ROADMAP.md`).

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
- Inventory and material sales have no code at all yet — only the ADR-011 scope
  decision. Negative-stock policy and project-issue cost-valuation method are
  explicit unresolved decisions flagged in ADR-011 that must be settled before
  purchase/sale/issue posting is implemented.

## Currently Active Work

Inventory and material-sales scope and architecture design (ADR-011) is
complete; the next task is the Product/UnitOfMeasure/Warehouse domain and
backend foundation. See `docs/ACTIVE_TASK.md`.

Financial Opening Entries import (CSV/Excel bulk import) remains planned but is
deferred: its contract design (previously active) is paused until the import
boundary can be reconsidered alongside product and opening-stock import in the
new Inventory package.

## Next Three Planned Tasks

1. INV-01: Product, Unit and Warehouse domain/backend foundation (active task).
2. INV-02: Product and warehouse management UI.
3. INV-03: Append-only stock movement ledger and stock summaries.

Full breakdown and dependencies: `docs/ROADMAP.md`.
