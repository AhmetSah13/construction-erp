# ADR-011: Inventory and Material Sales Scope

## Status

Proposed

## Context

The business has been discovered to operate as a hybrid company, not a pure
construction contractor:

- it manages construction projects (existing scope, ADR-006),
- it purchases and stores construction materials in one or more warehouses,
- it sells materials to external customers (wholesale-first, with retail also
  possible),
- it may consume warehouse materials in its own projects instead of selling them.

This is a new product requirement, not an extension of an existing module. It
introduces a new business domain (inventory/stock) and a new revenue stream
(material sales) that must integrate with, but not be absorbed into, the
existing Finance module (ADR-007 append-only ledger, ADR-008 supplier
payments, ADR-009 customer receivables, ADR-010 opening entries).

This ADR defines the scope, module boundaries and core entities for the first
inventory/material-sales release. It does not implement anything; implementation
is broken into the INV-* roadmap package.

## Decision

### Business model

The company is treated as a hybrid entity with two connected but distinct
flows:

1. **Contracting**: projects consume materials and services, tracked through
   the existing Projects and Finance modules.
2. **Trading**: the company buys materials into a warehouse and either sells
   them to external customers or issues them to its own projects.

A purchased unit of material has exactly one of two eventual destinations:
sold externally, or issued to a project. Both destinations are stock-out
movements from the same warehouse ledger; only the counterparty and the
financial effect differ.

### Module boundaries

A new **Inventory** module owns:

- Product, UnitOfMeasure, Warehouse master data.
- Stock movements and derived stock levels.
- Purchase (goods receipt), material sale, project material issue, returns,
  transfers and stock counts as inventory-side operations.

Inventory does **not** own money movement. Every inventory event that has a
financial effect (a purchase, a sale, a project issue with cost impact)
raises or references a Finance-module record (payable, receivable, or
project cost), the same way existing Finance sub-areas already do. This
keeps the append-only `FinancialMovement` model (ADR-007) as the single
source of financial truth; Inventory is the single source of stock-quantity
truth.

No generic repository, no event bus, no CQRS/MediatR is introduced to wire
Inventory to Finance. Cross-module calls happen through explicit application
services, consistent with the modular-monolith boundary rationale in
ADR-001.

### Proposed core entities (first release)

- **Product** — required unique product code, name, one base `UnitOfMeasure`,
  optional barcode, archived flag. No lot/serial/expiry fields.
- **UnitOfMeasure** — base unit per product; per-product conversion factors
  are an explicit later extension, not built now.
- **Warehouse** — supports multiple warehouses; initial data seeds one default
  ("Ana Depo"). Archived flag, not hard delete.
- **StockMovement** — append-only ledger row: product, warehouse, quantity
  (signed or typed direction), movement type (Purchase, Sale, ProjectIssue,
  ProjectReturn, CustomerReturn, SupplierReturn, Transfer, CountAdjustment),
  source document reference, timestamp, posted/reversed state.
- **StockDocument** (purchase receipt, sales issue, project issue, transfer,
  count) — the Draft → Posted → Reversed header that produces one or more
  `StockMovement` rows when posted. Mirrors the existing Finance lifecycle
  pattern rather than inventing a new one.
- **Price** — list price per product (and optionally per customer segment
  later); manual override captured per sales document line with the override
  value stored, not silently applied.

Quantities on hand are never stored as a mutable field on `Product` or
`Warehouse`; they are always derived by summing `StockMovement` rows, mirroring
the ADR-007 rule against independent mutable balance fields.

### Stock movement principles

- All quantity change happens through `StockMovement` rows created by posting
  a `StockDocument`. Nothing updates a quantity column directly.
- A posted `StockDocument` is corrected by posting a reversal document that
  generates offsetting movements, never by editing or deleting the original
  rows. This matches the Financial Integrity rule in `CLAUDE.md` and the
  existing Draft → Posted → Reversed lifecycle.
- Stock counts do not overwrite a stored quantity; a count produces a
  `CountAdjustment` movement equal to the counted-vs-derived difference.
- Whether a movement that would drive derived stock negative is blocked,
  warned, or allowed is an explicit **unresolved configuration decision**
  (see Risks) — the first release must not silently pick a default.

### Relationship with existing Finance modules

- A posted purchase (goods receipt) creates/references a supplier payable,
  reusing the existing supplier-payable shape from ADR-008 rather than
  inventing a parallel payable concept.
- A posted material sale creates/references a customer receivable, reusing
  the existing customer-receivable shape from ADR-009.
- A posted project material issue records a project cost, integrating with
  the existing project-based financial reporting rather than a separate
  inventory-only cost view.
- Cash/credit sale terms reuse the existing payment/collection and account
  concepts; Inventory does not introduce its own cash handling.
- Inventory references Finance records by ID; it does not duplicate financial
  fields (amounts owed, paid status) on inventory entities.

### Purchase flow

1. Create a Draft purchase/goods-receipt `StockDocument` against a supplier
   and a warehouse, with product/quantity/unit-cost lines.
2. Post it: this creates `StockMovement` (Purchase, quantity in) rows and
   raises/references a supplier payable per the existing Finance flow.
3. External invoice/dispatch-note generation is out of scope; an external
   invoice or dispatch identifier field may be stored on the document for
   reference/reconciliation only.

### External sale flow

1. Create a Draft sales `StockDocument` against a customer and a warehouse,
   with product/quantity/unit-price lines (list price, with an explicit
   manual override captured per line).
2. Post it: this creates `StockMovement` (Sale, quantity out) rows and
   raises/references a customer receivable, cash or credit per the existing
   Finance flow.
3. Legal invoice/dispatch-note generation remains outside this release;
   external invoice/dispatch identifiers may be stored for reference.

### Project material issue flow

1. Create a Draft project-issue `StockDocument` against a project and a
   warehouse, with product/quantity lines.
2. Post it: this creates `StockMovement` (ProjectIssue, quantity out) rows
   and records the corresponding cost against the project, feeding the
   existing project-based financial reporting.
3. A project may return unused material via a `ProjectReturn` document,
   symmetric with the issue.

### Return and reversal principles

- Every stock-affecting document type has a symmetric reversal or return
  path (`CustomerReturn`, `SupplierReturn`, `ProjectReturn`, or a generic
  reversal of the original document) that produces new offsetting
  `StockMovement` rows.
- A posted document is never edited to change its financial or quantity
  effect; corrections are always a new document.
- A return that has a financial effect (customer/supplier return) creates or
  adjusts the corresponding Finance record through the existing
  payable/receivable mechanisms, not a separate inventory-only credit note.

## Assumptions

1. Sales are mainly B2B/wholesale; retail sales may also exist and share the
   same sales flow.
2. Both cash and credit sales must eventually be supported, reusing existing
   payment/collection mechanisms.
3. Multiple warehouses are supported architecturally; initial data has one
   default warehouse ("Ana Depo").
4. Every product has a required, unique product code.
5. Barcode support is optional metadata, not a required identifier.
6. Each product has exactly one base unit of measure in this release.
7. Per-product unit conversions (e.g. box-to-piece) are a later, explicitly
   separate extension.
8. Purchased material's only two destinations are external sale or project
   consumption.
9. Inventory quantities are always derived from append-only stock movements,
   never stored as a mutable balance.
10. Posted stock documents are corrected only through reversal/return
    documents, never destructive edits.
11. Legal invoice and dispatch-note generation are out of scope; only
    external identifiers are stored.
12. Lot, serial-number and expiry tracking are optional and excluded from the
    first inventory implementation.
13. First-release pricing supports list prices and controlled manual
    overrides per line, not a campaign/promotion engine.
14. Stock counts always produce adjustment movements, never a direct
    overwrite.
15. Negative-stock policy (block / warn / allow) is an explicit open
    configuration decision, not assumed.

## Risks

- **Negative-stock policy is unresolved.** Until INV-03/INV-04 settle it,
  no document-posting logic should assume a default; this must be revisited
  before purchase/sale/issue posting is implemented (see Revisit triggers).
- **Pricing evolution.** Starting with list price + manual override is
  simple but manual overrides used heavily in practice may signal the need
  for a real pricing/discount model sooner than planned; watch for override
  frequency once sales flow exists.
- **Unit conversion deferral.** Deferring per-product conversions to "later"
  risks being requested early by real purchase/sale units differing from the
  base unit (e.g. buying by pallet, selling by piece); if this surfaces
  during INV-05/INV-07, it becomes a scope decision, not a bug.
- **Warehouse-to-project cost attribution.** Project material issue valuation
  (which unit cost is used when a product was purchased at different prices
  over time — FIFO, weighted-average, last-cost) is not decided in this ADR
  and must be resolved before INV-06 is implemented, or project cost
  reporting will be inconsistent.
- **Finance/Inventory coupling risk.** Because every financially-relevant
  stock document must reference a Finance record, a design mistake here could
  either duplicate financial state in Inventory (violating ADR-007) or create
  a circular dependency between modules; the integration contract must be
  reviewed carefully at INV-07.

## Out of scope (first release)

- Legal/statutory invoice and dispatch-note generation.
- Lot, serial-number and expiry tracking.
- Campaign/promotion pricing engine.
- Per-product unit conversions.
- Barcode scanning workflows (barcode as a data field only).
- CSV/Excel import of products or opening stock (tracked separately in the
  roadmap, alongside the existing Financial Opening Import package).
- Automatic negative-stock resolution policy (must be explicitly decided,
  not defaulted).
- Cost-valuation method (FIFO/weighted-average/last-cost) — must be decided
  before project-issue costing is implemented.

## Revisit triggers

- Before implementing purchase/sale/project-issue posting logic (INV-05/06/07):
  the negative-stock policy must be explicitly decided and documented.
- Before implementing project material issue costing (INV-06): the
  cost-valuation method must be decided.
- If manual price overrides become frequent or complex in practice: revisit
  the pricing model before adding a campaign engine ad hoc.
- If a real purchase or sale requires a non-base unit before per-product
  conversions are built: revisit the unit-of-measure scope rather than
  working around it in application code.
- If lot/serial/expiry tracking is requested by a real customer or regulatory
  need: revisit as a dedicated scope addition, not folded into an unrelated
  task.

## Consequences

- A new Inventory module is added to the modular monolith, with its own
  domain entities and a stock-movement ledger mirroring the append-only,
  Draft → Posted → Reversed discipline already established in Finance.
- Finance modules gain new callers (purchase receipts, material sales,
  project issues) but no new financial concepts; payables, receivables and
  project costs are reused, not duplicated.
- The roadmap gains a new INV-* package (see `docs/ROADMAP.md`), starting
  with domain/backend foundation (INV-01) before any stock movement,
  purchasing, sales or UI work begins.
