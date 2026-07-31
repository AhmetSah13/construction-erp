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
ChecksAndNotes, Documents, a dedicated Audit module, Reporting, Settings.

## Current Product Stage

MVP build-out. The core party/project/finance operational loop — expenses,
payments, receivables, collections, summaries, and now opening balances — is
implemented, tested and merged. Financial Onboarding's follow-up (bulk CSV/Excel
import of opening balances) is the active line of work; see `docs/ACTIVE_TASK.md`.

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

## Currently Active Work

Designing the contract and data model for the Financial Opening Entries import
package (CSV/Excel bulk import), before any upload, persistence or UI work begins.
See `docs/ACTIVE_TASK.md`.

## Next Three Planned Tasks

1. Design the import package's contracts (active task).
2. Implement CSV/Excel parsing and validation against those contracts.
3. Implement the preview and commit (all-or-nothing vs. partial-success) import
   endpoints.

Full breakdown and dependencies: `docs/ROADMAP.md`.
