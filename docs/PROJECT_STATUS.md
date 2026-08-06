# Project Status

_Current-state snapshot, not a work log. Git and ADRs are the historical record;
the remaining package sequence is authoritative in `docs/ROADMAP.md`._

## Completed and usable foundations

- **Identity:** Secure cookie authentication, antiforgery, Administrator role,
  sign-in/out and current-user endpoints/UI (ADR-005). There is no user, role or
  permission administration UI yet.
- **Projects and Parties:** Domain, PostgreSQL persistence, API, Turkish UI,
  archive/restore and tests (ADR-006).
- **Core Finance:** Append-only `FinancialMovement`; expenses and supplier payments;
  customer receivables and collections; financial accounts; party, project and
  account summaries; Draft/Posted/Reversed lifecycle (ADR-007 through ADR-009).
- **Financial Onboarding:** Supplier, customer and account opening positions,
  settlement through existing payment/collection flows, UI and tests (ADR-010).
- **Finance integrity hardening:** Supplier and customer posting/reversal paths use
  PostgreSQL transactions, row locking and revalidation. Filtered unique indexes
  prevent duplicate expense, payment, receivable and collection reversal
  counter-records. Real PostgreSQL concurrency and constraint tests cover these rules.
- **Shared UI:** The current Projects, Parties, Finance and Inventory master/stock
  flows use the common design system and have component/E2E coverage where the
  packages are UI-complete.
- **Inventory master data:** Product, UnitOfMeasure and Warehouse domain, API,
  migration, default `Ana Depo` seed, Turkish management UI, archive/restore and
  tests are complete (INV-01/INV-02).
- **Inventory integrity and ledger:** ADR-011 is accepted. Signed stock movements
  are append-only, source/reversal identities are database-constrained, on-hand is
  derived by product/warehouse and `PostedAtUtc`, and globally blocked negative
  stock is serialized with deterministic PostgreSQL locks. Base units and quantity
  scales lock after first use; archive guards preserve stock and history; the fixed
  `Ana Depo` seed is repaired idempotently in PostgreSQL test fixtures (INV-03 /
  PKG-01).
- **INV-04 opening stock and adjustments:** Opening-stock and manual adjustment
  documents (Draft → Posted → Reversed), API, Turkish UI, archive blockers and
  Playwright coverage are complete on `feature/inventory-core`. Per ADR-011,
  warehouse transfers and stock-count sessions were deferred out of this package.
- **INV-05A purchasing foundation:** Goods-receipt and supplier-return domain,
  persistence and lifecycle shape are in place (no stock/finance posting in 05A).
- **INV-05B Goods Receipt backend:** Posting/reversal atomically writes stock
  movements and purchase-receipt payable effects. Landmark commit:
  `9d66f2d` (`feat: add goods receipt posting workflow`).
- **INV-05C Supplier Return backend:** Posting/reversal atomically adjusts stock
  and supplier payable credit with residual `CreditedAmount` allocation, partial-
  return limits and concurrency protection. Landmark commit:
  `457ac29` (`feat: add supplier return workflow`).
- **Local operation:** Root `compose.yaml` supports PostgreSQL-only host development
  and full-stack local Docker with health checks and persistent database volume.

## Current product stage

The repository is on `feature/inventory-core`. Projects, Parties, core
Finance/onboarding, inventory masters, the stock ledger, opening stock/adjustments
and the purchasing **backend** (INV-05A/B/C) are implemented. Goods Receipt and
Supplier Return **frontend screens are absent** — no routes, pages, Vitest or
Playwright purchasing UI yet.

The next task is **INV-05D: Goods Receipt and Supplier Return frontend**.
`docs/ACTIVE_TASK.md` is the exact next-task contract. Business rules remain in
ADR-011.

### Prior verification evidence

Recorded from work before this documentation sync (suites were **not** re-run as
part of the doc update):

- Backend unit tests: **214/214**
- Relevant PostgreSQL integration tests for the purchasing/stock work:
  **38/38**

## Release targets

- **Customer-usable pilot:** PKG-01 through PKG-07. Includes stock controls,
  purchasing UI, project issues, sales/returns, product/opening-stock import, users/
  permissions, audit, reports, Turkish/E2E hardening and customer UAT in a supervised
  environment.
- **Safe production v1:** PKG-08 through PKG-10 additionally complete treasury,
  checks/notes, documents/settings/reporting and production deployment operations.
- **Post-v1:** Advanced inventory and commercial/ERP expansions remain separately
  approved work; they do not block v1.

## Confirmed gaps and risks

- Goods Receipt and Supplier Return have no operator UI yet (INV-05D).
- Warehouse transfers and stock-count sessions remain deferred per ADR-011; they
  are not part of the current next package.
- Sales, project material issue/return, valuation, import, treasury, checks/notes
  and typed application settings are not implemented.
- The internal stock ledger has no public general-purpose write endpoint by design;
  source documents post through its transactional repository.
- Financial-opening CSV/Excel import is deferred. PKG-06 must explicitly decide
  whether it shares the product/opening-stock import platform, moves to production
  v1 or remains post-v1.
- The current identity foundation has no user provisioning/deactivation surface,
  business permission UI or final segregation-of-duties matrix.
- There is no dedicated append-only audit trail for all sensitive financial and
  stock operations.
- Current dashboard/reporting is limited to existing Finance summaries.
- CI runs backend and frontend unit/component suites, but not a Playwright smoke
  suite. Some README/testing documentation still describes bootstrap-era state.
- Root Docker is local Development infrastructure only. Production still lacks an
  explicit migration job, HTTPS/reverse-proxy deployment, secret rotation, persistent
  Data Protection keys, backup/restore drills, structured correlation/error tracking,
  staging promotion and rollback proof.

## Verification model

- Backend: xUnit unit tests plus Testcontainers/Respawn integration tests against
  real PostgreSQL; never EF InMemory.
- Frontend: lint, TypeScript/Vite build and Vitest component tests.
- End to end: Playwright for completed business journeys; the pilot package adds a
  stable CI smoke subset.
- Package boundaries require complete affected suites, migration review when
  applicable and `git diff --check`. Live package counts belong in package reports,
  not as claims of a fresh run on this status page.

## Planning authority

- `docs/ROADMAP.md`: single master sequence, release boundaries, gates and branches.
- `docs/ACTIVE_TASK.md`: exactly one next task.
- `docs/AI_WORKFLOW.md`: how an approved package can be executed autonomously within
  its boundaries.
