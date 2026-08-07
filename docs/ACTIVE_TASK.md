# Active Task

_This file defines exactly one next task. The backlog and later packages live only
in `docs/ROADMAP.md`. Costing and inventory invariants remain in ADR-011 / ADR-007._

## INV-08 / PKG-06 — Product and opening-stock import

### Prerequisites (complete)

- INV-01 through INV-07 are complete, including INV-06A/B valuation and project
  material issue/return, and INV-07 material sales/customer returns.
- Product/UnitOfMeasure/Warehouse master data and opening-stock documents (INV-01,
  INV-02, INV-04) are complete and are the authoritative services import must call.

### Objective

A pilot customer can migrate product master data and opening stock through a
previewed, repeatable and auditable import rather than manual entry.

### Scope

**In scope**

- CSV first; Excel only if approved without a major dependency
- Row contracts, template/version, preview, validation, duplicate/idempotency policy
- Atomic commit through the existing authoritative Product/UnitOfMeasure/Warehouse
  and opening-stock application services — never a bypass that writes rows directly
- Result report and operator UI
- Reconsider the deferred Financial Opening Import boundary and record whether it
  joins this package, moves to production v1, or remains post-v1

**Out of scope**

- Arbitrary spreadsheet mapping or a general-purpose ETL tool
- Background job infrastructure without a demonstrated need
- Bypassing domain/application services for bulk-insert performance

### Mandatory rules

- Settle the INV-08 decision gates (file formats/dependency, all-or-nothing versus
  partial success, duplicate matching, idempotency key, product/unit/warehouse
  mapping, opening date, explicit disposition of the deferred financial-opening
  import) before model or import-pipeline generation.
- Preview must write nothing. Commit must use the same authoritative services manual
  entry uses and must produce the same movements as manual opening stock.
- A repeat upload must not duplicate committed rows.
- Do not edit an applied migration.
- Implement and verify; do **not** commit or push. Commit boundaries are handled
  separately after verification.

### Acceptance criteria

- Preview writes nothing to the database
- Commit uses authoritative services and produces the same movements as manual
  opening stock
- Repeat upload cannot duplicate committed rows
- Row errors are Turkish and actionable
- Result is exportable and auditable

### Required verification (order)

1. Decision-gate / contract clarity (stop for human review if unresolved)
2. Parser/validation unit tests, including hostile/malformed file tests
3. Real PostgreSQL preview/no-write, rollback and idempotency tests
4. Frontend lint, build, focused Vitest
5. Playwright upload-preview-commit-retry journey
6. Affected backend/frontend suites and `git diff --check`

### Human-review stop conditions

- A major parsing dependency is requested
- Partial success lacks recovery semantics
- Duplicate identity is uncertain
- Financial-opening import is silently included or abandoned
- Migration drift or an applied-migration edit
