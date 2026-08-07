# Active Task

_This file defines exactly one next task. The backlog and later packages live only
in `docs/ROADMAP.md`. Costing and inventory invariants remain in ADR-011 / ADR-007._

## INV-06B / PKG-04 — Project material issue and return

### Prerequisites (complete)

- INV-06 valuation gate is settled (ADR-011 INV-06, ADR-007 INV-06).
- **INV-06A is complete:** append-only stock value ledger, valuation cutover
  (`StockValuationOpening`), existing posting paths write cost entries after cutover,
  migration `20260807122120_AddStockValueLedger`, no historical cost backfill.
- Local Docker upgrade of existing data succeeded without volume reset.

### Objective

Operators can issue warehouse material to a project (stock out + reproducible
project cost) and return unused material, with Inventory and Finance committed
atomically and historical issue cost never rewritten by later purchases.

### Scope

**In scope**

- `ProjectMaterialIssue` / `ProjectMaterialReturn` documents with
  `Draft -> Posted -> Reversed`
- Cost freezing on posted issue lines; returns recover frozen cost by residual
  allocation (ADR-011 INV-06 sections 6–7)
- `FinancialPositionType.ProjectCost` and the four new financial movement kinds
  (ADR-007 INV-06 amendment); no `Expense`, no synthetic supplier
- Additive `GetProjectCostSummaryAsync` material figures and `TotalProjectCost`
  (`NetProjectCost` meaning unchanged)
- Turkish API errors, operator UI (list/form/detail), Playwright issue and return
  journeys
- One additive migration as required by the model

**Out of scope**

- Re-opening valuation method or INV-06A ledger/cutover redesign
- Warehouse transfers, stock-count sessions, material sales, customer returns, import
- FIFO / standard cost / revaluation / write-down documents
- Subcontractor progress, requisition/approval, labour costing, unit conversion

### Mandatory rules

- Never fabricate cost; never issue at zero cost; insufficient cost is a hard refusal.
- Issue line costs are immutable after post; later receipts do not rewrite them.
- Returns reference the original posted issue line and use residual credit allocation.
- Stock movements, cost entries and Finance movements commit in one transaction.
- Lock order follows ADR-011 INV-06.
- Do not edit an applied migration.
- Implement and verify; do **not** commit or push. Commit boundaries are handled
  separately after verification.

### Acceptance criteria

- Issue posting atomically records stock-out, cost entry and project-cost Finance
  effect; reversal restores all three symmetrically
- Return posting recovers frozen cost within residual limits and offsets stock and
  Finance
- Before cutover, project material issue cannot post
  (`inventory.valuation_not_activated`)
- Project cost summaries expose material figures alongside unchanged `NetProjectCost`
  plus `TotalProjectCost`
- Turkish UI completes Draft → Post → Reverse for issue and return
- Existing purchasing and stock regression suites remain green

### Required verification (order)

1. Domain/lifecycle and residual-allocation unit tests
2. Real PostgreSQL atomicity, concurrency, reversal and project-cost summary tests
3. Frontend lint, build, focused Vitest
4. Playwright issue and return journeys
5. Affected backend/frontend suites and `git diff --check`

### Human-review stop conditions

- Design would recompute historical issue cost or introduce mutable on-hand/value
- Inventory and Finance cannot commit atomically
- Scope expands into sales, transfers, counts or valuation redesign
- Migration drift or an applied-migration edit
