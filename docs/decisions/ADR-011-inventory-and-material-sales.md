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

## INV-06 valuation and project material amendment

This section was approved at the INV-06 valuation decision gate. It settles the
cost-valuation method that the original ADR left open (see Risks, "Warehouse-to-project
cost attribution", and Revisit triggers), and defines project material issue and return.
It supersedes the "Cost-valuation method" entry under Out of scope.

### 1. Valuation method

- Stock is valued at **moving weighted average cost per `(ProductId, WarehouseId)`**.
  A global per-product average is explicitly rejected: warehouses may be sourced
  differently, and the pair is already the grain at which ADR-011 serializes quantity.
- The average is **always derived**, never stored: it is the pair's on-hand value divided
  by its on-hand quantity, both summed from append-only rows. There is no running-average
  column on Product, Warehouse or any pair table.
- FIFO cost layers were considered and rejected for this release as disproportionate:
  this business trades fungible bulk construction material with no lot, serial or expiry
  tracking. Adopting FIFO later remains possible without rewriting history, because the
  value ledger below is append-only and its rows stay valid as opening value.

### 2. The value ledger

`StockCostEntry` is the authoritative append-only **value** fact, exactly parallel to
what `StockMovement` is for quantity.

- It stores product, warehouse, signed quantity, signed cost value, currency, a typed
  cost-entry source, the optional `StockMovementId` it accompanies, an optional
  reversal link and a server-assigned `ValuedAtUtc`.
- On-hand value for a pair is `Σ SignedCostValue`. On-hand value as of an instant sums
  only rows with `ValuedAtUtc <= instant`, mirroring how quantity already uses
  `PostedAtUtc`. Posting never inserts value into an earlier position and never
  recomputes a prior position.
- A cost entry is never edited or deleted. Corrections append an equal and opposite
  entry carrying the **persisted** original amount, never a recomputed one.
- `SignedCostValue` has the same sign as `SignedQuantity`. Currency is TRY only.

### 3. Valuation cutover and opening valuation

Legacy stock quantity exists that was posted before any cost was captured — opening
stock and adjustment documents carry no price, and pre-INV-06 movements have no cost
entry. **Those costs must not be fabricated.** Backfilling zeros would understate
project cost silently; backfilling guessed purchase prices would invent facts. The
valuation system therefore starts at an explicit, operator-authored boundary.

#### 3.1 The cutover is a document, not a timestamp column

- `StockValuationOpening` is a `Draft -> Posted -> Reversed` document, the inventory-value
  analogue of the ADR-010 financial opening entry.
- **At most one ACTIVE Posted `StockValuationOpening` may exist**, enforced by a unique
  filtered index on Posted status. It may be reversed only while no post-cutover valued
  stock movement depends on it. After such a safe reversal, a replacement valuation
  opening may be posted. The system's cutover instant is derived: it is the active
  Posted document's `PostedAtUtc`. There is no separate mutable global state row.
- Before cutover the system is *unvalued*; after it, *valued*. The two states have
  different, individually complete rules (sections 3.4 and 5).

#### 3.2 What the operator supplies

- Each line names a `(ProductId, WarehouseId)` pair and an **opening unit cost**. The
  operator never supplies a quantity: quantity is always derived from the ledger, and a
  drafted quantity would be stale by post time.
- Opening unit cost must be **greater than zero**, with at most six decimals — the same
  rule `GoodsReceiptLine.UnitPrice` already applies. A zero opening cost would create
  permanently un-issuable stock, because issuing at zero cost is refused (section 6.3).
- At post time, under lock, each line's `ValuedQuantity` is read from the ledger and
  `Value = round(ValuedQuantity * OpeningUnitCost, 2, away from zero)` is computed and
  persisted on the line. Both are audit facts of what was actually valued.
- Suggesting last purchase price in the UI as a **prefilled value the operator confirms**
  is permitted and is not fabrication: the human asserts the number. Silently deriving an
  opening cost without operator confirmation is not permitted.

#### 3.3 Coverage is complete and checked under lock

- Posting requires that the document covers **exactly** the set of pairs whose derived
  on-hand quantity is non-zero at that instant. A missing pair is refused with
  `inventory.valuation_coverage_incomplete`; a pair that is listed but has zero on-hand
  is refused with `inventory.valuation_coverage_invalid`.
- Pairs at zero on-hand are correctly left unvalued: zero quantity means zero value
  (invariant I3), so they need no row.
- One `OpeningValuation` cost entry per covered pair is appended, with a null
  `StockMovementId` — it values pre-existing quantity rather than accompanying a
  movement.
- Non-zero on-hand already forbids archiving a Product or Warehouse (section 6 of the
  INV-03 amendment), so every covered pair necessarily has active masters.

#### 3.4 Before cutover

- Stock movements continue to post exactly as they do today, with **no** cost entry.
  Pre-cutover quantity history stays quantity-only and is never rewritten.
- Project material issue and return **cannot be posted at all**, refused with
  `inventory.valuation_not_activated`. Drafts may be created, so an operator can prepare
  work before cutover.

#### 3.5 Reversing the cutover

- The valuation opening may be reversed **only while no movement-linked cost entry
  exists** — that is, only before any valued movement has posted. Otherwise reversal
  would strand cost entries computed from a value that no longer exists and could drive
  on-hand value negative. Refused with `inventory.valuation_in_use`.
- Reversal appends equal and opposite `OpeningValuationReversal` cost entries and marks
  the document `Reversed`, restoring the unvalued state so a corrected opening can be
  posted. A reversed opening does not count against the one-active-opening rule.
- After valued movements exist, a mis-stated opening cost is corrected the same way any
  other posted quantity or value error is: a new ordinary document, never an edit.

### 4. Costed inbound after cutover

Every inbound path must carry a real cost once the system is valued.

- **Goods receipt:** the line's existing rounded `LineTotal` is the inbound value. No new
  field; purchasing is unchanged apart from also writing cost entries.
- **Opening stock and positive adjustment:** `StockDocumentLine` gains a `UnitCost`. It is
  **required** for every line of a new opening-stock document and for every inbound
  adjustment line posted after cutover, and must be greater than zero with at most six
  decimals. Existing rows keep a null cost and are never backfilled.
- **Negative adjustment:** consumes value at the current average, under the same rules as
  an issue, so quantity and value cannot diverge.
- **Project return:** re-enters at the original frozen issue cost (section 7).

### 5. Post-cutover valuation invariant

The invariant proposed at the gate is revised as approved:

- Every `StockMovement` with `PostedAtUtc >= CutoverAtUtc` has **exactly one**
  `StockCostEntry`.
- Every `StockMovement` with `PostedAtUtc < CutoverAtUtc` has **none**, and this is
  correct and permanent, not a gap to be repaired.
- The starting value of the system is represented explicitly by typed `OpeningValuation`
  cost entries, which reference no movement.

Because both the cutover post and every stock post take the global valuation lock
(section 10), no movement can be committed on the wrong side of the boundary.

### 6. Project material issue

#### 6.1 Shape

`ProjectMaterialIssue` is a `Draft -> Posted -> Reversed` document with exactly one
project and one warehouse. Its lines name a product, that product's base unit and a
positive base-unit quantity. The operator never enters a cost: cost is decided by the
ledger at post time.

#### 6.2 Freezing the cost

Inside the posting transaction, after every lock in section 10 is held and quantity
availability has been re-summed, for each line in the locked pair order:

1. Re-sum the pair's on-hand quantity `Q` and on-hand value `V`.
2. `avgUnitCost = V / Q`, at full decimal precision. It is **not** rounded before use:
   rounding the average first drifts on high-quantity, low-price lines.
3. `lineCost = round(Quantity * avgUnitCost, 2, away from zero)`.
4. **Residual rule.** If this line takes the pair's on-hand quantity to exactly zero,
   `lineCost = V` — the whole remaining value. Otherwise `lineCost = min(lineCost, V)`.
5. Persist `UnitCost` (six decimals, informational) and `LineCost` (two decimals,
   **authoritative**) on the posted line. Both are null while Draft and immutable once
   Posted.

Multi-line documents evaluate pairs sequentially in the locked order, so each line sees
the effect of its predecessors within the same document.

Step 4 is what guarantees that value reaches exactly zero when quantity does, and is the
same residual discipline already accepted for supplier-return credits (INV-05C section 4).

**Later receipts never touch a posted line.** A project's material cost is the sum of
persisted `LineCost` values, never a recomputation.

#### 6.3 Insufficient stock and insufficient cost

- Insufficient stock is unchanged: the global block-negative-stock policy and
  `inventory.insufficient_stock` apply exactly as today.
- **Stock is never issued at zero cost.** If the pair has no value to draw on, posting is
  refused rather than charging the project nothing.
- `inventory.valuation_not_activated` is the ordinary refusal before cutover.
- `inventory.insufficient_cost` is a defensive floor for the case where `V` is
  insufficient for a required line cost. After cutover it should be unreachable, because
  every inbound cost is strictly positive and the section 6.2 cap bounds every outbound
  line by `V`. It exists so that the failure is a stable, Turkish, machine-readable
  refusal rather than a negative on-hand value.
- **On-hand value may never become negative**, evaluated under the same locks as the
  negative-stock rule.

### 7. Project material return

- `ProjectMaterialReturn` references **exactly one posted `ProjectMaterialIssue`** for its
  lifetime, and each return line references one authoritative `ProjectMaterialIssueLine`.
  Product, warehouse, base unit and unit cost are inherited from that line and are not
  accepted as request input; the operator enters only a positive return quantity. This
  mirrors `SupplierReturn -> GoodsReceiptLine` exactly.
- Cumulative posted return quantity per issue line may never exceed that line's issued
  quantity: advisory at draft time, authoritative under the issue-line lock at post time
  (`inventory.return_quantity_exceeded`).
- **Residual cost recovery**, decided per source issue line under that line's lock:
  1. `uncredited = max(issueLine.LineCost - Σ CreditedCost of active posted return lines
     for that issue line, 0)`. Reversed returns are excluded, so reversing a return
     returns its cost to the residual.
  2. A return that brings the cumulative returned quantity up to the issued quantity is
     credited the whole remaining `uncredited`, so a full physical return restores
     exactly the original `LineCost` — never a cent more or less, **regardless of any
     purchases posted in between**.
  3. Any other return is credited
     `min(round(Quantity * issueLine.UnitCost, 2, away from zero), uncredited)`.
- Multi-line returns evaluate the residual independently per source issue line; a
  document never pools residuals across its lines.
- The allocated amount is persisted on `ProjectMaterialReturnLine.CreditedCost`
  (`numeric(18,2)`, null while Draft). It is not derivable once other returns post or
  reverse, and reversal restores the persisted figure, never a recomputed one.
- The returned value re-enters the warehouse at the original cost and therefore moves the
  current average. This is correct: the material genuinely is back in stock.

### 8. Rounding

- Quantities are unchanged: `numeric(18,6)`, never rounded by the application.
- Unit costs are `numeric(18,6)` and informational.
- **All money is two decimals, `MidpointRounding.AwayFromZero`** — identical to
  `GoodsReceiptLine.LineTotal` and `SupplierReturnLine.IndicativeLineTotal`.
- Only the product of quantity and an unrounded average is rounded, never the average
  itself.
- The residual rules in sections 6.2 and 7 absorb all accumulated drift, so both per-pair
  value and per-issue-line cost settle exactly.
- `FinancialMovement` already enforces two decimals, so the Finance amount is the sum of
  persisted line amounts with no further rounding.

### 9. Finance ownership of project cost

- Inventory owns the value ledger and the frozen line facts. Finance owns the project-cost
  effect, and `FinancialMovement` remains the single source of financial truth.
- The effect is a `FinancialMovement` with the new party-free, account-free
  `FinancialPositionType.ProjectCost` (ADR-007 INV-06 amendment). **No `Expense` is
  created and no synthetic supplier exists.**
- Kinds: `ProjectMaterialIssueCost` and `ProjectMaterialIssueCostReversal`,
  `ProjectMaterialReturnCredit` and `ProjectMaterialReturnCreditReversal`, carrying the
  typed `ProjectMaterialIssueId` / `ProjectMaterialReturnId`. A check constraint pairs
  each kind with its identifier, mirroring
  `CK_FinancialMovements_SupplierReturn_MatchesKind`; unique filtered indexes over
  `(ProjectMaterialIssueId, Kind)` and `(ProjectMaterialReturnId, Kind)` are the final
  barrier behind the lifecycle checks.
- **Project reporting does not change meaning.** `GetProjectCostSummaryAsync` keeps
  `NetProjectCost` as net posted operational (`Manual`-sourced) supplier expense and adds
  `MaterialIssueCostAmount`, `MaterialReturnCreditAmount`, `NetMaterialCost` and an
  explicit `TotalProjectCost = NetProjectCost + NetMaterialCost`. Existing fields, the
  monthly breakdown, party statements and account summaries are untouched.
- Material cost is not a payable and not a cash event. It never creates, reduces or
  references a `FinancialAccount` movement, and it never appears in a supplier statement.

### 9.1 Purchase value and inventory carrying cost are different facts

This section was approved during INV-06A implementation. It corrects an assumption that a
document's payable effect and its stock-value effect must always be the same number.

- **Every outbound warehouse movement consumes stock value at the pair's current moving weighted
  average**, under the section 6.2 rules. This includes the negative adjustment (section 4), the
  project material issue (section 6), and — explicitly — the **supplier return**. A supplier return
  is an ordinary outbound from the warehouse; it is not valued at the price its source receipt line
  charged.
- The only outbound-side exception remains the project material **return** (section 7), which
  re-enters stock at the frozen cost of the issue line it references. That exception exists because
  the return names an authoritative issue line whose cost was frozen for that purpose; a supplier
  return names a *commercial* source, not a valuation source.
- A supplier return therefore writes two amounts that are decided independently:
  - the **payable credit**, which is the commercial return amount inherited from the source
    `GoodsReceiptLine` under the INV-05C residual rules, and
  - the **`StockCostEntry`**, which is the inventory carrying cost of the material leaving the
    warehouse, allocated from the moving average at posting time.
- **These two are not required to be equal, and after any intervening inventory movement they
  generally are not.** Stock bought at 100 and later blended with stock valued at 50 leaves the
  warehouse at the blended average; the supplier is still owed back what the receipt charged. That
  divergence is the correct behaviour of a weighted-average system, not a reconciliation defect.
  Forcing agreement would require either inventing an inventory cost from a purchase price the
  warehouse no longer carries, or distorting a payable the supplier is contractually owed.
- Nothing about INV-05C changes. The payable credit, its residual allocation, the persisted
  `SupplierReturnLine.CreditedAmount`, the liability floor and the settlement summary all behave
  exactly as they did before valuation existed.
- **Reversal restores the persisted stock cost**, never a recomputed one: the counter cost entry
  puts back exactly what the original entry took out, read from the persisted row. Recomputing at
  today's average would let a purchase posted in between change what an old correction is worth.
  The payable credit reversal likewise restores the persisted `CreditedAmount`.
- Where a reversal's exact persisted value can no longer be removed without driving on-hand value
  negative (I2) or leaving value non-zero at zero quantity (I3) — which happens when other outbound
  lines have since consumed value at a blended average — **the reversal is refused** with
  `inventory.insufficient_cost` rather than silently reshaped. The remedy is the one this ADR
  prescribes for every correction after value has moved on: a new ordinary document, which states
  its own cost.

### 10. Lock order

The valuation lock is new and is taken **first, by every path that writes stock or
value**, so cutover cannot interleave with posting:

0. Transaction-scoped global valuation advisory lock on a fixed key —
   `pg_advisory_xact_lock_shared` for ordinary posting, exclusive
   `pg_advisory_xact_lock` for posting or reversing the valuation opening. Shared holders
   do not block each other, so ordinary throughput is unaffected outside the one-time
   cutover.

Posting or reversing a **valuation opening** then needs only the master locks: under the
exclusive lock no other stock write can proceed, so the pair set is stable and per-pair
advisory locks are redundant.

Posting or reversing a **project material issue or return** continues:

1. `ProjectMaterialIssues` / `ProjectMaterialReturns` row `FOR UPDATE`, with the pre-lock
   snapshot detached and the aggregate re-read, so a concurrent draft update that
   replaced line rows cannot be acted on.
2. *(Return only)* source `ProjectMaterialIssues` row `FOR UPDATE`; must still be Posted,
   otherwise `inventory.source_issue_not_posted`.
3. *(Return only)* referenced `ProjectMaterialIssueLines`, ascending line ID,
   `FOR UPDATE`. Remaining returnable quantity and uncredited cost are recomputed only
   after this lock is held.
4. `Projects` row `FOR SHARE`; must be active, otherwise `inventory.archived_project`.
5. The existing ADR-011 stock master locks: active-master `FOR SHARE` in
   Product-then-UnitOfMeasure-then-Warehouse order, ascending by ID.
6. The transaction-scoped `(ProductId, WarehouseId)` advisory locks, ascending by
   ProductId then WarehouseId.
7. Quantity **and value** are re-summed only after step 6.

No `Expenses` and no `Parties` row is locked, because no payable is touched. Purchasing
takes document-then-receipt-then-receipt-lines-then-expense-then-stock; project material
takes document-then-issue-then-issue-lines-then-project-then-stock. The two share only
the master and pair locks, which both acquire last and in the same order, so no purchasing
and project path can deadlock against each other.

Stock movements and their cost entries are written together, before the Finance effect, so
a negative-stock or insufficient-cost refusal leaves no partial financial effect.

### 11. Invariants

- **I1** `Σ SignedQuantity >= 0` per pair at all times *(existing)*.
- **I2** `Σ SignedCostValue >= 0` per pair at all times.
- **I3** `Σ SignedQuantity = 0` if and only if `Σ SignedCostValue = 0` per pair, for every
  pair valued at or after cutover. Guaranteed by the residual rules.
- **I4a** Every `StockCostEntry` either references exactly one `StockMovement`, or is an
  `OpeningValuation` / `OpeningValuationReversal` entry with a null `StockMovementId`.
  Never both, never neither.
- **I4b** Every `StockMovement` with `PostedAtUtc >= CutoverAtUtc` has exactly one
  `StockCostEntry`; every movement before it has none.
- **I5** For a posted **project material** document, the sum of its cost entries equals the amount
  of its Finance movement. Inventory and Finance reconcile to the cent for project cost, because
  the project is charged precisely the value the warehouse gave up.
  I5 does **not** apply to a supplier return: its payable credit and its stock cost entry are
  independent facts about different things (section 9.1), and requiring them to agree would force
  the system either to invent an inventory cost or to distort a commercial credit.
- **I6** Per issue line, cumulative posted returned quantity `<=` issued quantity **and**
  cumulative `CreditedCost` `<=` frozen `LineCost`.
- **I7** Posted valuation facts — `UnitCost`, `LineCost`, `CreditedCost`, `ValuedQuantity`,
  `Value` and every cost entry — are immutable. No later document rewrites them.
- **I8** One direct reversal per movement, per cost entry and per document *(existing,
  extended to value)*.
- **I9** At most one ACTIVE Posted `StockValuationOpening` exists at any time.
  Reversed openings do not count. After a safe reversal (no post-cutover valued
  movement depends on it), a replacement opening may be posted. A filtered unique
  index enforces the active-Posted uniqueness.

### 12. Schema direction

New tables: `StockCostEntries`; `StockValuationOpenings` and `StockValuationOpeningLines`;
`ProjectMaterialIssues` and `ProjectMaterialIssueLines`; `ProjectMaterialReturns` and
`ProjectMaterialReturnLines`.

- `StockValuationOpenings` — lifecycle status; unique filtered index allowing at most one
  row with status `Posted` (I9). Reversed rows remain history and do not block a later
  replacement opening after a safe reversal.
- `StockCostEntries` — Id, nullable unique `StockMovementId` (restrict), ProductId,
  WarehouseId, `SignedQuantity numeric(18,6)`, `SignedCostValue numeric(18,2)`, Currency,
  typed source, nullable `ReversalOfStockCostEntryId`, `ValuedAtUtc`. A check constraint
  pairs a null `StockMovementId` with the opening-valuation sources and a non-null one
  with all others (I4a). Unique partial index on `StockMovementId` where not null; unique
  partial index on `(ProductId, WarehouseId)` for active opening-valuation rows; index on
  `(ProductId, WarehouseId, ValuedAtUtc)`.
- `ProjectMaterialIssueLines` — `Quantity numeric(18,6)`, `UnitCost numeric(18,6)` and
  `LineCost numeric(18,2)`, both null until Posted.
- `ProjectMaterialReturnLines` — inherited product, unit and `UnitCost`; `Quantity`; and
  `CreditedCost numeric(18,2)`, null until Posted.
- `StockValuationOpeningLines` — `(ProductId, WarehouseId)` unique per document,
  `OpeningUnitCost numeric(18,6)`, and `ValuedQuantity numeric(18,6)` / `Value
  numeric(18,2)` written at post time.
- Changed: `StockDocumentLines` gains a nullable `UnitCost numeric(18,6)`, required by the
  application for new opening-stock and post-cutover inbound adjustment lines and left
  null on all existing rows. `FinancialMovements` gains `ProjectMaterialIssueId` and
  `ProjectMaterialReturnId` with their pairing check constraint and unique filtered
  indexes.
- Foreign keys use restrict semantics throughout. Deleting valuation history is not an
  application operation.
- `StockMovementKind.ProjectIssue` / `ProjectReturn` and
  `StockMovementSourceType.ProjectIssue` / `ProjectReturn` already exist and are reused
  unchanged.

### 13. Migration and cutover behavior

- Migrations are additive only. **No previously applied migration is edited, and no
  historical cost is backfilled**, whether zero, guessed or derived from purchase history.
- Existing `StockDocumentLine` rows keep a null `UnitCost` permanently. Nullability in the
  database is what makes the legacy rows legal; the requirement for new documents is an
  application rule, because the column cannot be non-null without fabricating history.
- Deployment does not activate valuation. An operator posts the `StockValuationOpening`
  document deliberately, and until then the system runs exactly as it does today apart
  from project material issue being refused.
- The existing local Docker dataset therefore migrates without reset and without acquiring
  invented costs.

### 14. Archive, selector and lifecycle rules

- `ProjectMaterialIssue` and `ProjectMaterialReturn` own `Draft -> Posted -> Reversed`.
  Draft documents may be replaced; posted and reversed documents are immutable.
- A posted document may be reversed exactly once. A reversal cannot itself be reversed; a
  later correction requires a new ordinary document.
- An issue cannot be reversed while an active posted return references it
  (`inventory.active_project_return`), mirroring the goods-receipt rule.
- Reversal appends counter stock movements, counter cost entries carrying the **persisted**
  amounts, and the opposite Finance movement, all in one transaction.
- An open Draft issue or return blocks archiving its Project, Warehouse, Products and base
  Units, alongside the existing INV-03/INV-04/INV-05 checks.
- An archived Project remains fully reportable but is excluded from selectors for new
  documents, and posting revalidates an active Project under lock.

### 15. Turkish error codes added

- `inventory.valuation_not_activated`:
  `Stok değerleme başlatılmadı. Önce açılış değerlemesi post edilmelidir.`
- `inventory.valuation_coverage_incomplete`:
  `Açılış değerlemesi, stoğu olan tüm ürün/depo kombinasyonlarını kapsamalıdır.`
- `inventory.valuation_coverage_invalid`:
  `Açılış değerlemesi satırı stoğu olmayan bir ürün/depo kombinasyonuna ait.`
- `inventory.valuation_already_activated`:
  `Stok değerlemesi zaten başlatılmış.`
- `inventory.valuation_in_use`:
  `Değerleme kullanılmaya başlandığı için açılış değerlemesi ters çevrilemez.`
- `inventory.missing_unit_cost`:
  `Bu satır için birim maliyet zorunludur.`
- `inventory.insufficient_cost`:
  `Yetersiz stok değeri. Bu ürün için maliyet bilgisi eksik.`
- `inventory.archived_project`:
  `Arşivlenmiş proje için malzeme çıkışı oluşturulamaz.`
- `inventory.open_project_issue`:
  `Açık proje malzeme çıkışı kaydı bu kaydın arşivlenmesini engelliyor.`
- `inventory.open_project_return`:
  `Açık proje malzeme iadesi bu kaydın arşivlenmesini engelliyor.`
- `inventory.active_project_return`:
  `Post edilmiş proje malzeme iadeleri ters çevrilmeden çıkış ters çevrilemez.`
- `inventory.source_issue_not_posted`:
  `Proje malzeme iadesi yalnızca post edilmiş bir çıkışa yapılabilir.`

`inventory.return_quantity_exceeded` is reused unchanged.

### 16. Still out of scope

- Warehouse transfers and stock-count sessions remain deferred. When they arrive, a
  transfer moves value out of the source pair at that pair's average and in to the target
  pair at the same value, and a count adjustment consumes or adds value under the ordinary
  adjustment rules.
- Material sales and customer returns (INV-07) reuse the section 6 mechanism for cost of
  goods sold with a different counterparty; no valuation redesign is required.
- FIFO, standard cost and variance accounting; per-product unit conversion; inventory
  asset accounts and double-entry general ledger treatment; revaluation and write-down
  documents; landed cost, freight and tax apportionment.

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
- **Warehouse-to-project cost attribution — resolved.** The INV-06 amendment settles
  moving weighted average per `(ProductId, WarehouseId)`, with the issue cost frozen on
  the posted line and returns recovering the original frozen cost by residual
  allocation. The residual risk moved rather than disappearing: legacy quantity has no
  cost, so project material issue is refused until an operator posts an explicit
  valuation opening. That is a deliberate operational gate, not a defect.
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
- ~~Cost-valuation method (FIFO/weighted-average/last-cost)~~ — **resolved** at the
  INV-06 gate: moving weighted average per `(ProductId, WarehouseId)` over an
  append-only value ledger, started by an explicit valuation cutover. See the INV-06
  valuation and project material amendment.
- Supplier refunds and vendor-credit balances (INV-05C): a supplier return only
  credits the receipt-owned payable it references; it never produces cash
  movement or a standing vendor-credit balance a supplier could apply elsewhere.

## Revisit triggers

- Before implementing purchase/sale/project-issue posting logic (INV-05/06/07):
  the negative-stock policy must be explicitly decided and documented.
- ~~Before implementing project material issue costing (INV-06): the
  cost-valuation method must be decided.~~ Resolved at the INV-06 gate.
- If a customer requires per-purchase traceability of issued material, or statutory
  reporting demands FIFO: revisit the valuation method as its own ADR. Existing
  `StockCostEntry` rows stay valid as opening value, so the change is prospective and
  does not rewrite history.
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
