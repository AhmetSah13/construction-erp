# Active Task

_Defines only the next task. Do not add a backlog here — that lives in
`docs/ROADMAP.md`._

## INV-03: Append-Only Stock Movement Ledger and Stock Summaries

### Goal

Introduce the `StockMovement` ledger and derived stock-on-hand summaries per
product/warehouse, mirroring the ADR-007 append-only pattern already used by
Finance (`FinancialMovement`): quantities are always derived from movement
rows, never stored as a mutable balance. This task's deliverable is the
ledger and its read model only — no document that produces movements
(purchase, sale, project issue) exists yet, so movements are created only
through backend/test-only paths in this task.

### Must cover

1. **StockMovement entity.** Append-only row: product, warehouse, quantity,
   movement type/direction, a reference to the source it came from, posted
   timestamp. Follow the `FinancialMovement` shape and its migration/
   configuration conventions where they transfer (no update-in-place, no
   hard delete, `CreatedAtUtc` only — a movement is never edited).
2. **Explicit negative-stock policy decision.** ADR-011 flagged this as an
   unresolved configuration decision. This task must settle it (block, warn,
   or allow a movement that would drive derived stock negative) and, since it
   changes a data-model invariant, record the decision in a new ADR rather
   than only in code. Do not default to an unstated behaviour.
3. **Derived stock summary.** A query (not a stored column) that sums
   `StockMovement` rows by product and warehouse, exposed through a
   read-only API endpoint. No mutable balance field is added to `Product` or
   `Warehouse` (CLAUDE.md "Financial Integrity", mirrored for inventory in
   ADR-011).
4. **Test-only or minimal movement creation path.** Since no purchase/sale/
   issue document exists yet, provide the narrowest path needed to post a
   movement for testing the ledger and summary (e.g. an internal service
   method or a deliberately minimal endpoint) — do not build purchasing,
   sales or project-issue flows to satisfy this; those are INV-05/06/07.
5. **Migration and tests.** One EF Core migration for the new table(s); unit
   tests for the ledger's invariants (append-only, no negative-stock policy
   violation per the decision made in step 2) and integration tests for the
   summary query against real PostgreSQL.

### Explicitly out of scope for this task

- Purchasing, goods receipt (INV-05).
- Sales (INV-07).
- Project material issue (INV-06).
- Opening stock entry and stock-count adjustments (INV-04) — this task
  provides the ledger they will post to, not their workflows.
- Pricing.
- Any frontend screen.
- CSV/Excel import.

### Relevant context

- `docs/decisions/ADR-011-inventory-and-material-sales.md` — "Stock movement
  principles", "Risks" (negative-stock policy) and "Revisit triggers"
  sections this task must resolve.
- `docs/decisions/ADR-007-operational-financial-ledger.md` — the append-only,
  derived-balance pattern this ledger mirrors.
- The INV-01 foundation: `Product`, `UnitOfMeasure`, `Warehouse` entities and
  their configurations in `backend/src/ConstructionERP.Domain/Inventory/`
  and `backend/src/ConstructionERP.Infrastructure/Persistence/Configurations/`.
- Follow existing repository conventions for entity/configuration/migration
  structure — inspect the equivalent existing Finance ledger files
  (`FinancialMovement` and its configuration/repository) when implementing,
  rather than designing a new pattern from scratch.

### Out of scope (process)

- Do not scan unrelated backend or frontend modules; read only the files
  named above and their direct dependencies.

### Acceptance criteria

- A negative-stock policy decision is recorded in a new ADR before any
  posting logic is written.
- `StockMovement` rows are append-only: no update or hard-delete path exists.
- Stock-on-hand is always computed from movement rows, never stored as a
  mutable field.
- A read-only summary endpoint returns correct on-hand quantity per
  product/warehouse from a set of posted movements, covered by an
  integration test against real PostgreSQL.
- Unit tests cover the ledger's invariants, including the negative-stock
  policy as decided.
- No purchasing, sales, project-issue, pricing, import or frontend code is
  added by this task.
