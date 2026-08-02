# ADR-011: Inventory and Material Sales Scope

## Status

Accepted

## INV-03 integrity amendment

This section was approved at the INV-03 decision gate. It supersedes the unresolved
negative-stock and movement-shape alternatives later in this ADR.

### 1. Quantity precision and unit rules

- All persisted stock quantities use .NET `decimal` and PostgreSQL
  `numeric(18,6)`. The absolute maximum is `999999999999.999999`; zero movements
  are invalid.
- The application never rounds a submitted stock quantity. It rejects a value that
  exceeds the allowed precision or scale before persistence; database precision,
  non-zero and range constraints are the final barrier where PostgreSQL can enforce
  them.
- `UnitOfMeasure` gains a required `QuantityScale` from 0 through 6. Scale 0 is an
  indivisible unit and accepts only whole quantities; scales 1 through 6 allow that
  many fractional digits. Existing unit rows are backfilled to 6 because no stock
  movement exists yet, then an operator can correct the scale before first use.
- A product's base unit is immutable after that product's first movement. A unit's
  `QuantityScale` is immutable after any movement exists for any product that uses
  the unit as its base unit. Changing either would reinterpret history and is refused
  rather than converted.
- This rule requires a narrow INV-03 scope adjustment: the existing UnitOfMeasure
  API contract and management form must expose `QuantityScale`. It does not add a
  stock-ledger screen or another inventory workflow.

### 2. Immutable movement representation and idempotency

- `StockMovement` is the authoritative append-only quantity fact. It stores product,
  warehouse, signed quantity, movement kind, typed source-document kind, source
  document ID, source line ID, source leg, server-assigned effective timestamp and
  creation timestamp.
- The domain posting API accepts an absolute magnitude plus a typed direction and
  derives signed quantity internally. Positive means stock-in; negative means
  stock-out. Callers cannot supply a sign that contradicts direction.
- A movement has no mutable Draft/Posted/Reversed status. The source document owns
  lifecycle; a movement exists only after its source posts successfully.
- Corrections append an equal and opposite movement with
  `ReversalOfStockMovementId`. A filtered unique index permits exactly one direct
  reversal per movement. Product, warehouse and absolute quantity must match the
  original; the original row is never updated. A reversal movement cannot itself be
  reversed. Any later correction needs a new source document and ordinary movement.
- A unique source key over source-document kind, source document ID, source line ID
  and source leg makes posting retry-safe and supports two distinct transfer legs.
  Source identity is never inferred from a reference-number prefix or display text.
- `DocumentDate` may be historical, but stock effect is ordered only by the
  server-assigned `PostedAtUtc`. Posting never inserts an effect into an earlier stock
  position or recomputes prior positions.

### 3. Negative-stock policy

- Pilot and production v1 use one global policy: **block negative stock**. Warn/allow
  modes and per-product/per-warehouse configuration are post-v1 decisions.
- Every stock-out, including a reversal of an earlier stock-in, re-reads derived
  availability inside the posting transaction after all required locks are held. It
  is rejected when the result would be below zero.
- A rejected post writes no source lifecycle change, stock movement or partial leg.
  Stock-in and reversal of stock-out remain allowed when their other invariants hold.

### 4. Concurrency and lock ordering

- Posting first takes PostgreSQL `FOR SHARE` locks on all affected active Product rows
  ordered by product ID, then their UnitOfMeasure rows ordered by unit ID, then all
  affected active Warehouse rows ordered by warehouse ID. Archive/base-unit/scale
  updates take `FOR UPDATE` on the same master row, so they cannot race a post.
- It then takes transaction-scoped PostgreSQL advisory locks for each distinct
  `(ProductId, WarehouseId)` pair, ordered by ProductId then WarehouseId. The advisory
  key is derived only from the two authoritative UUIDs; a hash collision may reduce
  concurrency but cannot corrupt quantity.
- Availability is summed again only after the pair locks are held. Every posting,
  reversal, transfer and later stock-count path must use this same master-then-pair
  order. Multi-line requests acquire all locks before writing any row.
- Real PostgreSQL tests must cover the last-stock race, stock-out versus reversal and
  two multi-key requests presented in opposite input order. Deadlock retry is not a
  substitute for deterministic ordering.

### 5. Base-unit changes after movements

- Product code, name and barcode may still be corrected, subject to ordinary rules.
- `BaseUnitOfMeasureId` may change only while no StockMovement exists for the product.
  Product update locks/revalidates the product inside its transaction before deciding.
- Converting historical quantities is not part of INV-03. A later conversion feature
  requires its own ADR and explicit migration; it may not rewrite posted movements.

### 6. Archive and restore with stock

- A Product or Warehouse with any non-zero derived on-hand quantity cannot be
  archived. Zero-stock masters with movement history may be archived, and all history
  and summaries continue to resolve them.
- A UnitOfMeasure cannot be archived while any active Product references it.
- The last active Warehouse cannot be archived, even when it has zero stock.
- Once stock documents exist, an open Draft document also blocks archive. INV-03
  establishes the rule and stock check; later document packages add their own open-
  document checks through the same application boundary.
- Posting any new movement, including a correction, requires active Product,
  Warehouse and base unit. To correct archived history, the operator restores the
  master first. Restore never changes historical movements.
- Archived masters remain available to historical queries but are excluded from all
  selectors used to create new stock documents.
- Archive takes `FOR UPDATE` on the master, re-checks derived stock under the same
  transaction and then updates lifecycle. Posting takes the compatible ordering
  defined above, so archive and posting cannot interleave incorrectly.

### 7. Default Ana Depo identity

- `Warehouse.DefaultId` (`00000000-0000-0000-0000-000000000001`) is the
  authoritative identity; `ANA-DEPO` is its stable initial business code and
  `Ana Depo` is display text. Code/name are never used to infer a movement target.
- The existing migration seed remains unchanged. Primary-key and normalized-code
  uniqueness ensure one row. Future import/onboarding code resolves the default by
  the fixed ID or requires an explicit warehouse selection.
- The PostgreSQL fixture must restore the seeded row after Respawn clears business
  data; currently Respawn deletes it. A migration/seed integration test must prove
  identity and idempotency without editing the applied inventory-foundation migration.
- The default row follows ordinary archive rules: it may be archived only at zero
  stock, and another active warehouse must exist before doing so.

### 8. Turkish Inventory error contract

- Inventory business failures use stable machine-readable codes in Problem Details
  and Turkish user messages. Internal SQL/exception text is never returned.
- Required codes/messages are:
  - `inventory.insufficient_stock`: `Yetersiz stok. Kullanılabilir miktar: {quantity} {unit}.`
  - `inventory.archived_product`: `Arşivlenmiş ürün için stok hareketi oluşturulamaz.`
  - `inventory.archived_warehouse`: `Arşivlenmiş depo için stok hareketi oluşturulamaz.`
  - `inventory.archived_unit`: `Arşivlenmiş ölçü birimi için stok hareketi oluşturulamaz.`
  - `inventory.invalid_quantity`: `Miktar sıfırdan büyük olmalıdır.`
  - `inventory.invalid_quantity_precision`: `Miktar, ölçü biriminin izin verdiği ondalık basamak sayısını aşıyor.`
  - `inventory.duplicate_source`: `Bu kaynak için stok hareketi zaten oluşturulmuş.`
  - `inventory.invalid_lifecycle`: `Stok işlemi mevcut durumda gerçekleştirilemez.`
  - `inventory.concurrent_conflict`: `Stok, eşzamanlı bir işlem nedeniyle değişti. Lütfen tekrar deneyin.`
- Existing Inventory master-data English business errors are brought under the same
  Turkish/code convention as part of INV-03; frontend copy may display the server
  message but does not infer behavior from it.

## INV-04 stock onboarding amendment

This section was approved at the INV-04 decision gate. It applies ADR-011's
append-only stock ledger to the first operator stock-document workflows without
introducing transfers, count sessions or valuation.

### 1. Approved scope

- INV-04 implements opening-stock documents and manual stock-adjustment documents.
- Manual adjustments may be positive or negative. A physical-count correction is an
  allowed adjustment reason, but full stock-count sessions, partial-count
  orchestration and warehouse-count workflows are deferred to a later warehouse-
  operations package.
- Warehouse transfers are not part of INV-04. They remain a later
  warehouse-operations task.
- Purchasing, goods receipt, supplier returns, project material issue/return,
  material sales, customer returns, valuation and import remain in later packages.

### 2. Document lifecycle and posting

- Opening-stock and adjustment documents own lifecycle: `Draft -> Posted ->
  Reversed`.
- Draft documents may be edited. Posting freezes the document effect; posted and
  reversed documents cannot be edited to change quantity, product, warehouse,
  reason or note.
- Posting is atomic across the source document lifecycle and every generated
  `StockMovement`. A multi-line post either writes all lines and marks the document
  posted, or writes no lifecycle change and no movement.
- `DocumentDate` may be historical for operator evidence, but stock effect is
  ordered only by server-assigned `PostedAtUtc`. Posting never rewrites earlier
  stock positions.
- Duplicate-source protection remains authoritative in `StockMovement`: every
  posted line uses the stock document ID, line ID and primary source leg as its
  source identity.

### 3. Reversal rules

- Reversing a posted opening-stock or adjustment document creates explicit reversal
  movements for each original movement and marks the source document `Reversed` in
  the same transaction.
- A draft document cannot be reversed. A reversed document cannot be reversed again.
- A reversal document/movement cannot itself be reversed. Later corrections use a
  new ordinary adjustment document.
- PostgreSQL's one-reversal-per-movement constraint remains the final barrier for
  duplicate reversal attempts.

### 4. Adjustment evidence

- Every manual adjustment requires a reason code and a note.
- Approved initial reason codes are `Damage`, `Loss`, `FoundStock`, `Correction`,
  `PhysicalCountCorrection` and `Other`.
- File attachments, approval workflows and variance thresholds are not implemented
  in INV-04. They are deferred to later document/security or warehouse-operations
  packages.

### 5. Archive and selector behavior

- Product and Warehouse archive is blocked while an open Draft opening-stock or
  adjustment document references the master, in addition to the INV-03 non-zero
  stock checks.
- Archived products, warehouses and units remain visible through historical
  documents, movements and summaries.
- Archived masters are excluded from selectors for new opening-stock and adjustment
  documents. Posting revalidates active Product, Warehouse and base UnitOfMeasure
  under the existing stock-ledger locks.

## INV-05A purchasing foundation amendment

This section was approved for the INV-05A domain and persistence foundation. It
defines purchasing documents without implementing their stock or Finance posting
orchestration, which belongs to INV-05B.

### 1. Direct receipt scope

- The first purchasing release starts with direct `GoodsReceipt` documents. It does
  not introduce purchase orders, ordered-versus-received state, approval workflows
  or three-way matching.
- A receipt has exactly one supplier and one warehouse. Its lines identify a
  product, that product's base unit, a positive base-unit quantity and a positive
  final unit price.
- TRY is the only supported currency. Unit price is the final payable price; tax,
  discount, freight and landed-cost breakdowns are deferred.
- Optional external invoice, dispatch and order references are evidence only. They
  are never authoritative identities or idempotency keys.

### 2. Lifecycle and immutability

- `GoodsReceipt` and `SupplierReturn` each own the lifecycle `Draft -> Posted ->
  Reversed`.
- Draft documents may be replaced. Posted and reversed documents are immutable.
- Posting and reversal timestamps are server-assigned UTC values. The document date
  may be historical, but later stock and Finance effects are ordered by their
  server-assigned posting timestamps.
- INV-05A implements lifecycle invariants and persistence only. It creates no stock
  movement, Finance movement or generated Expense.

### 3. Supplier returns and source identity

- A supplier return references one posted goods receipt. Each return line references
  one authoritative goods-receipt line; product, base unit and unit price are copied
  from that source and cannot be changed independently.
- One return document cannot reference the same receipt line twice or return more
  than that source line received. Cross-document cumulative-return enforcement is a
  posting concern for INV-05B.
- Goods-receipt and supplier-return lines expose typed source identities consisting
  of document type, document ID and line ID. Later ledger posting uses these values;
  source type is never inferred from document-number prefixes or external references.

### 4. Persistence guarantees

- PostgreSQL stores quantities and unit prices as `numeric(18,6)`, enforces positive
  values, TRY currency and lifecycle/timestamp consistency, and keeps document
  numbers unique.
- Foreign keys use restrict semantics for supplier, warehouse, product, unit and
  source receipt identities. Deleting purchasing history is not an application
  operation.
- Open-draft queries are part of the repository boundary so Party, Product,
  UnitOfMeasure and Warehouse archive checks can be completed without coupling
  master-data services to purchasing persistence details.

## INV-05B goods-receipt workflow amendment

- Goods-receipt posting is one PostgreSQL transaction. It locks the draft receipt,
  revalidates and locks its supplier and stock masters in deterministic order,
  acquires the stock-ledger advisory locks, appends inbound `Purchase` movements,
  creates one already-posted Finance `Expense` and its supplier-liability movement,
  links that Expense to the receipt, and finally marks the receipt posted.
- Quantity and final unit price are `numeric(18,6)`. Each line total is rounded to
  two decimals with midpoint values away from zero; the payable document total is
  the sum of those rounded line totals. Currency remains TRY only.
- Generated Expenses have the typed, unique source identity
  `PurchaseReceipt + GoodsReceiptId`. They are inventory-owned: ordinary Expense
  edit and reversal workflows reject them, while Finance-owned supplier payments
  may settle them normally. They have no project and are excluded from ordinary
  operational-expense lists and project-cost totals.
- Receipt reversal uses the same receipt lock and transaction, is allowed once,
  rejects any active posted supplier return or any non-reversed supplier payment,
  and appends stock and Finance counter-records. The global negative-stock rule is
  evaluated under the existing stock locks. Stable uniqueness constraints and
  lifecycle checks make duplicate and concurrent post/reversal requests retry-safe.
- Draft receipts block archiving their supplier, warehouse, products and base units.
  Posted records remain immutable and visible after their masters are archived.

## INV-05C supplier-return workflow amendment

This section was approved for the INV-05C supplier-return posting and reversal
workflow. It builds on the INV-05A domain shape and the INV-05B goods-receipt
posting pattern without changing either.

### 1. Lifecycle

- `SupplierReturn` owns `Draft -> Posted -> Reversed`, mirroring `GoodsReceipt`.
  Draft returns may be replaced; posted and reversed returns are immutable.
- A return references exactly one posted goods receipt for its lifetime; the
  reference cannot change on update. Each return line references one authoritative
  `GoodsReceiptLine`; product, warehouse, base unit and unit price are inherited
  from that line and are not accepted as request input. The operator enters only a
  positive return quantity per line.
- Multiple partial returns against the same receipt are allowed. The cumulative
  posted return quantity for a receipt line must never exceed that line's received
  quantity; this is enforced both at draft time (advisory) and again under lock at
  post time (authoritative).
- A posted return may be reversed exactly once. A reversal counter-record cannot
  itself be reversed; a later correction requires a new ordinary return document.

### 2. Payable-credit ownership and typed source identity

- Posting a supplier return credits the payable that its source receipt's Finance
  `Expense` raised. The credit is a `FinancialMovement` of kind
  `SupplierReturnCredit`, carrying the typed, non-inferred `SupplierReturnId` and
  the receipt-owned `ExpenseId` together; a reversal appends the equal and
  opposite `SupplierReturnCreditReversal`. Neither kind may exist without the
  other's paired identifier — enforced by
  `CK_FinancialMovements_SupplierReturn_MatchesKind`.
- A supplier return is a payable adjustment, not a cash event. It never creates,
  reduces or references a cash/bank `FinancialAccount` movement. Supplier refunds
  and vendor-credit balances remain out of scope (see Out of scope).
- `IX_FinancialMovements_SupplierReturnId_Kind` is a unique filtered index over
  `(SupplierReturnId, Kind)`. It is the final barrier behind the lifecycle checks:
  a duplicate or concurrent post/reversal cannot append a second payable effect
  for the same return.

### 3. Liability floor and interaction with supplier payments

- The receipt liability still outstanding is derived, never stored: the sum of
  every `FinancialMovement.SignedAmount` for the receipt's `Expense`
  (`SupplierExpenseLiability`, posted payments, and any earlier return credits).
  A return's credit amount may never exceed that outstanding sum; posting is
  refused with `inventory.insufficient_payable` when it would.
- Supplier-payment posting (`SupplierPaymentRepository.LockExpenseAndCheckRemainingAsync`
  and `GetSettlementSummaryAsync`) subtracts the net posted supplier-return credit
  for the expense from the remaining payable, alongside posted payments. A payment
  that would overpay the reduced liability is refused with the same ADR-008
  overpay rule; reversing the return restores the original headroom.
- `ExpenseSettlementSummary` exposes `SupplierReturnCreditAmount` alongside
  `PostedPaymentAmount`, so that
  `ExpenseAmount - PostedPaymentAmount - SupplierReturnCreditAmount = RemainingAmount`
  (before the zero clamp) always reconciles for a caller of
  `GET /api/expenses/{id}/settlement-summary`.
- Supplier statements (`GetPartyStatementAsync`) sum every `Payable` movement for
  the party regardless of kind, so `SupplierReturnCredit` and
  `SupplierReturnCreditReversal` rows appear in the statement and its running and
  closing balances without special-casing.
- Project-cost reporting (`GetProjectCostSummaryAsync`) restricts every total to
  `Manual`-sourced expenses. Receipt-owned expenses, their payments and their
  return credits are inventory-owned and are excluded from
  `PostedExpenseAmount`, `NetProjectCost`, `SupplierPaymentAmount` and the monthly
  breakdown, exactly as INV-05B already excluded the receipt liability itself.
  Return credits are never added to the ordinary operational-expense list.

### 4. Inherited price and rounding

- Product, base unit and unit price are copied from the source `GoodsReceiptLine`
  and are immutable on the return line; only quantity varies.
- Each return line's indicative total uses the same commercial rounding rule as
  `GoodsReceiptLine`: `Quantity * UnitPrice` rounded to two decimals with midpoint
  values away from zero.
- **Residual allocation.** The receipt line's liability was rounded once, from
  received quantity times unit price, so independently rounded partial returns do
  not add back up to it. The credit a return line receives is therefore decided
  per source `GoodsReceiptLine`, under the receipt-line lock, as follows:
  1. `receiptLineTotal = round(ReceivedQuantity * UnitPrice, 2, away from zero)`.
  2. `uncredited = max(receiptLineTotal - Σ CreditedAmount of active Posted return
     lines for that receipt line, 0)`. Reversed returns are excluded, so reversing
     a return returns its credit to the residual.
  3. A return that brings the cumulative returned quantity up to the received
     quantity is credited the whole remaining `uncredited` — a cent more or less
     than its own rounding, whichever settles the line exactly.
  4. Any other return is credited `min(indicative line total, uncredited)`.
  Net credits for a receipt line therefore never exceed its rounded total, a full
  physical return always leaves exactly zero liability for that line, and a
  legitimate final return is never rejected merely because earlier partial
  rounding consumed an extra cent — it is credited what is actually left.
- Multi-line returns evaluate the residual independently per source receipt line;
  a document never pools or redistributes residuals across its lines.
- The allocated amount is persisted on `SupplierReturnLine.CreditedAmount`
  (`numeric(18,2)`, null while Draft). It is not derivable from the line's own
  quantity and price once other returns post or reverse, and inferring it from the
  document-level `FinancialMovement` would be ambiguous for a multi-line return.
  Reversal restores the persisted `CreditedAmount`, never a recomputed figure.

### 5. Lock order

Posting and reversal take locks in one fixed order, so purchasing paths cannot
deadlock against each other:

1. `SupplierReturns` row (`FOR UPDATE`), reloaded to reject a stale Draft.
2. Source `GoodsReceipts` row (`FOR UPDATE`); must still be Posted.
3. Referenced `GoodsReceiptLines`, locked by ascending line ID (`FOR UPDATE`);
   remaining returnable quantity is recomputed from posted, non-reversed returns
   only after this lock is held.
4. The receipt-owned `Expenses` row (`FOR UPDATE`); revalidated Posted,
   `PurchaseReceipt`-sourced and linked to this receipt.
5. The existing ADR-011 stock locks: active-master `FOR SHARE` locks in
   Product-then-UnitOfMeasure-then-Warehouse order, then the transaction-scoped
   `(ProductId, WarehouseId)` advisory locks, with availability re-summed only
   after those locks are held.

Stock is appended before the payable credit is checked and written, so a
negative-stock refusal leaves no partial payable effect. Goods-receipt posting,
reversal and supplier-payment posting/reversal take the same receipt-before-
expense-before-stock relative order, so no two purchasing paths can deadlock.

### 6. Stable conflict codes

Turkish, machine-readable codes added for this workflow:

- `inventory.source_receipt_not_posted`: the return's goods receipt is not (or
  no longer) posted.
- `inventory.return_quantity_exceeded`: the return would exceed the receipt
  line's remaining returnable quantity.
- `inventory.insufficient_payable`: the return credit would exceed the receipt's
  outstanding liability.
- `inventory.open_supplier_return`: an open draft return blocks archiving its
  supplier, product, unit or warehouse.

These follow the existing Turkish Inventory error contract (see the INV-03
integrity amendment, section 8) and are returned as stable 409 Problem Details,
never as raw SQL or exception text.

### 7. Authoritative remaining-returnable quantities

- `GoodsReceiptLineResponse` and `SupplierReturnLineResponse` both expose
  `AlreadyReturnedQuantity` and `RemainingReturnableQuantity`, computed
  server-side from posted, non-reversed `SupplierReturn` lines against the same
  receipt line (a return excludes its own posted line from that sum, so it never
  counts itself against its own remainder).
- These fields are advisory display values only. The authoritative decision is
  always the one taken under the section 5 locks at post time; a client must not
  compute or trust its own derived remainder to decide whether a post will
  succeed.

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
- **Supplier-return rounding drift — resolved.** Independently rounded partial
  returns used to drift by a cent against the receipt line's own rounded total,
  which could over-credit the receipt or make a legitimate final return fail. The
  residual-allocation rule in INV-05C section 4 settles each source receipt line
  exactly; the allocated amount is persisted per return line so reversal restores
  what was actually credited.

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
- Supplier refunds and vendor-credit balances (INV-05C): a supplier return only
  credits the receipt-owned payable it references; it never produces cash
  movement or a standing vendor-credit balance a supplier could apply elsewhere.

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
