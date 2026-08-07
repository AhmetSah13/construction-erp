# Active Task

_This file defines exactly one next task. The backlog and later packages live only
in `docs/ROADMAP.md`. Costing and inventory invariants remain in ADR-011._

## INV-06 / PKG-04 — Project material issue and return

### Objective

Operators can issue warehouse material to a project (stock out + reproducible
project cost) and return unused material, with Inventory and Finance committed
atomically and historical cost never rewritten by later purchases.

### Mandatory order of work

#### 1. Settle the valuation gate before model or migration generation

Amend ADR-011 (or add a focused ADR) and obtain human approval for:

1. cost-valuation method (e.g. moving weighted average or FIFO);
2. rounding and negative-cost / insufficient-cost behavior;
3. how returns use original-issue cost after later receipts;
4. ownership of the project-cost financial effect on the Finance ledger;
5. Draft → Posted → Reversed lifecycle and one-level reversal;
6. open-document archive blocking for Product, Warehouse and Project.

Stop for human review if a choice changes ADR-011 invariants or cannot be
represented without mutable on-hand or recomputed historical cost. Generate no
migration until the decisions are explicit.

#### 2. Implement the approved workflows

- Project material issue and return documents with Draft/Posted/Reversed
- Atomic stock movements through the existing stock repository plus immutable
  valuation facts on posted lines and Finance/project-cost effects
- Turkish API errors and operator UI (list/form/detail, loading/empty/validation/
  conflict states)
- Playwright coverage for issue and return journeys

### Acceptance criteria

- Issue posting atomically records stock-out and project cost; posting/reversal
  are idempotent under PostgreSQL constraints
- Historical unit costs on posted lines do not change when later receipts arrive
- Returns use the approved original-cost rule and offset stock and Finance
- Negative stock and archive/open-document rules match ADR-011
- Turkish UI for issue and return is usable end to end

### Required verification (order)

1. Valuation examples and domain/lifecycle unit tests
2. Real PostgreSQL atomicity, concurrency, reversal and project-cost summary tests
3. Frontend lint, build and focused Vitest
4. Playwright issue and return journeys
5. Full affected backend/frontend suites and `git diff --check`

### Exclusions

- Warehouse transfers and stock-count sessions (still deferred)
- Material sales / customer returns (INV-07)
- Product/opening-stock import (INV-08)
- Subcontractor progress, requisition/approval, labour costing, unit conversion
- Commit, push or merge by the implementation agent

### Human-review stop conditions

- Valuation method or project-cost ownership remains unresolved
- Design would recompute historical cost or introduce mutable on-hand quantity
- Finance and Inventory cannot commit in one database transaction
- Unit conversion or unrelated INV-07 scope is pulled in
- Migration drift or an applied-migration edit appears
