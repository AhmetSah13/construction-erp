# Active Task

_Defines only the next task. Do not add a backlog here — that lives in
`docs/ROADMAP.md`._

## INV-01: Product, Unit and Warehouse Domain/Backend Foundation

### Goal

Define the backend/domain foundation for the Inventory module's three master
data entities — `Product`, `UnitOfMeasure`, `Warehouse` — per ADR-011:
required unique codes, validation, archive/restore behavior, API contracts,
an EF Core migration and focused tests. This task's deliverable is the domain
and backend foundation only, not any inventory workflow.

### Must cover

1. **Product entity.** Required unique product code, name, one base
   `UnitOfMeasure` reference, optional barcode field, archived flag (soft
   archive/restore, not delete). Follow the existing entity conventions used
   by comparable master-data entities in this codebase (e.g. Party/Project),
   including how uniqueness and archiving are already implemented there.
2. **UnitOfMeasure entity.** Minimal master data (code/name) that a Product
   references as its base unit. No per-product conversion factors in this
   task (deferred per ADR-011 assumption 7).
3. **Warehouse entity.** Required unique code, name, archived flag. Migration
   seeds exactly one default warehouse ("Ana Depo") so the system has a
   valid warehouse from first run, without hardcoding "single warehouse"
   anywhere in the domain model.
4. **Validation.** Mirror the validation-layer pattern already established
   for existing entities (e.g. how Party/Project or FinancialOpeningEntry
   request validators are structured) rather than inventing a new validation
   approach.
5. **API contracts.** CRUD-shaped endpoints for Product, UnitOfMeasure and
   Warehouse (create, update, archive, restore, list, get), authorization-
   protected per `CLAUDE.md`'s security rules, following the existing
   controller/contract conventions in the codebase.
6. **Migration.** A new EF Core migration adding these entities and seeding
   the default warehouse. Do not edit any previously applied migration.
7. **Tests.** Unit tests for validation rules (uniqueness, required fields)
   and integration tests (Testcontainers/PostgreSQL, per ADR-004) for
   archive/restore and uniqueness-at-the-database-level behavior.

### Explicitly out of scope for this task

- Stock quantities or any stock-on-hand concept.
- Stock movements (`StockMovement`, `StockDocument`) — INV-03 onward.
- Purchasing / goods receipt — INV-05.
- Sales — INV-07.
- Project material issue — INV-06.
- Pricing / list price / overrides — INV-07.
- Barcode scanning workflow (the `Barcode` field itself is in scope as
  optional data; scanning UI/behavior is not).
- Any frontend screens.
- CSV/Excel import of products (INV-10).

### Relevant context

- `docs/decisions/ADR-011-inventory-and-material-sales.md` — the scope and
  entity decisions this task implements (Product, UnitOfMeasure, Warehouse
  sections).
- `CLAUDE.md` — nullable reference types, async APIs, authorization,
  migration safety rules apply as they do to every other module.
- Follow existing repository conventions for entity/validator/controller/
  migration structure — inspect the equivalent existing files (e.g. for
  Party, Project, or FinancialOpeningEntry) when implementing, rather than
  designing a new pattern from scratch.

### Out of scope (process)

- Do not read backend/frontend implementation files as part of scoping this
  task (this task description was written from ADR-011 and existing
  documented conventions only); the implementing session should inspect the
  actual code before writing it.

### Acceptance criteria

- Product, UnitOfMeasure and Warehouse exist as backend entities with
  required unique codes, validation and archive/restore behavior.
- A migration adds these tables and seeds one default warehouse ("Ana
  Depo").
- API contracts exist for basic CRUD + archive/restore on all three
  entities, authorization-protected.
- Unit tests cover validation rules; integration tests cover archive/restore
  and uniqueness against real PostgreSQL.
- No stock quantity, movement, purchasing, sales, pricing or import code is
  added by this task.
