# Active Task

_This file defines exactly one next task. The backlog and later packages live only
in `docs/ROADMAP.md`. Costing and inventory invariants remain in ADR-011 / ADR-007._

## INV-07 / PKG-05 — Material sales and customer returns

### Prerequisites (complete)

- INV-03 through INV-05 purchasing A–D are complete.
- **INV-06A is complete:** append-only stock value ledger and valuation cutover.
- **INV-06B is complete:** project material issue/return with frozen issue cost,
  residual return allocation, `FinancialPositionType.ProjectCost`, additive project
  cost summary fields, Turkish UI and Playwright coverage; migration
  `20260807142644_AddProjectMaterialIssueReturn`.

### Objective

Operators can post cash, credit and mixed-payment material sales, then process
customer returns, with stock and Finance always agreeing and historical cost of
goods sold remaining reproducible after later purchases.

### Scope

**In scope**

- Material sales and customer-return documents with `Draft -> Posted -> Reversed`
- List price plus explicit per-line override; cash / credit / mixed payment terms
- Receivable and collection orchestration consistent with ADR-007 / ADR-009
- External invoice/dispatch reference fields as required by the approved contract
- Cost-of-goods effect using the INV-06 valuation / cost-ledger rules (ADR-011)
- Turkish API errors, operator UI (list/form/detail), Playwright sale and return
  journeys
- One additive migration as required by the model

**Out of scope**

- Legal invoice issuance, POS hardware, campaigns, loyalty, online commerce
- Barcode scanning
- Warehouse transfers and stock-count sessions (still deferred per ADR-011)
- Product/opening-stock import (INV-08)
- Re-opening INV-06 valuation method or project-issue redesign

### Mandatory rules

- Settle the INV-07 decision gates (cash-sale Finance composition, mixed-sale split
  and rounding, price/tax/discount scope, return refund versus credit, idempotency
  and transaction owner) before model or migration generation when they change
  ledger or lifecycle invariants.
- Sale posting must be atomic across stock, lifecycle, receivable and any
  collection; retries must not duplicate movements.
- Returns cannot exceed eligible sold quantity and must offset stock and Finance
  per the approved decision.
- Do not edit an applied migration.
- Implement and verify; do **not** commit or push. Commit boundaries are handled
  separately after verification.

### Acceptance criteria

- Credit, cash and mixed sales post atomically and reconcile exactly to document
  total
- Concurrent last-unit sales cannot oversell under ADR-011 lock policy
- Customer returns respect eligible quantity and approved refund/credit handling
- Existing party, account, project and inventory summaries remain correct
- Turkish UI completes Draft → Post → Reverse for sale and return
- Focused Vitest and Playwright journeys cover the critical sale-to-statement and
  return paths

### Required verification (order)

1. Decision-gate / contract clarity (stop for human review if unresolved)
2. Domain/lifecycle and terms/rounding unit tests
3. Real PostgreSQL atomicity, concurrency, rollback and summary regression tests
4. Frontend lint, build, focused Vitest
5. Playwright sale and return journeys
6. Affected backend/frontend suites and `git diff --check`

### Human-review stop conditions

- Legal/tax invoice scope enters the package
- Mixed-sale allocation or refund authority remains ambiguous
- Finance and Inventory cannot commit atomically
- Scope expands into import, transfers/counts or valuation redesign
- Migration drift or an applied-migration edit
