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
- **Shared UI:** Projects, Parties, Finance and Inventory (masters, stock documents,
  purchasing, project material) use the common design system with component/E2E
  coverage where packages are UI-complete.
- **Inventory master data:** Product, UnitOfMeasure and Warehouse domain, API,
  migration, default `Ana Depo` seed, Turkish management UI, archive/restore and
  tests are complete (INV-01/INV-02).
- **Inventory integrity and ledger:** ADR-011 is accepted. Signed stock movements
  are append-only, source/reversal identities are database-constrained, on-hand is
  derived by product/warehouse and `PostedAtUtc`, and globally blocked negative
  stock is serialized with deterministic PostgreSQL locks (INV-03 / PKG-01).
- **INV-04 opening stock and adjustments:** Opening-stock and manual adjustment
  documents (Draft → Posted → Reversed), API, Turkish UI, archive blockers and
  Playwright coverage are complete. Warehouse transfers and stock-count sessions
  remain deferred per ADR-011.
- **INV-05 purchasing (A–D):** Foundation, Goods Receipt backend, Supplier Return
  backend, and Goods Receipt / Supplier Return Turkish frontend are complete on
  `feature/inventory-core`. Settlement summary surfaces expense, payments, return
  credit and remaining. The `AddGoodsReceiptWorkflow` upgrade path backfills
  legacy expenses as `SourceType.Manual` so existing Docker data migrates without
  reset while `CK_Expenses_SourceIdentity` stays enforced.
- **INV-06A stock value ledger and cutover:** Append-only `StockCostEntry` ledger,
  `StockValuationOpening` cutover, global valuation lock, cost entries on post-cutover
  stock writes, nullable `StockDocumentLine.UnitCost` for new opening/inbound
  adjustments, value/average read API, migration `20260807122120_AddStockValueLedger`.
  Legacy movements receive no fabricated cost. Local Docker upgrade preserved existing
  business data without volume reset.
- **INV-06B project material issue and return:** `ProjectMaterialIssue` /
  `ProjectMaterialReturn` documents (Draft → Posted → Reversed), frozen issue-line
  cost with residual return allocation, `FinancialPositionType.ProjectCost` and the
  four project-cost movement kinds, additive project cost summary material figures
  and `TotalProjectCost` (`NetProjectCost` meaning unchanged), archive blockers,
  Turkish list/form/detail UI, Vitest and Playwright coverage. Migration
  `20260807142644_AddProjectMaterialIssueReturn`. Local Docker rebuilt without volume
  reset; migration applied on existing data.
- **INV-07 material sales and customer returns:** `MaterialSale` / `CustomerReturn`
  documents (Draft → Posted → Reversed). Every posted sale raises a posted
  `CustomerReceivable` for the full total; a cash or mixed sale additionally posts
  an immediate `CustomerCollection` for the cash portion in the same transaction
  (both marked inventory-owned via new `CustomerReceivableSourceType`, mirroring how
  `Expense.SourceType` marks purchase-receipt expenses). Cost of goods sold reuses the
  ADR-011 INV-06 moving-average mechanism unchanged. Customer returns are
  credit-only, capped at the sale's outstanding receivable (no cash refund path) —
  the settled INV-07 return-refund decision gate, mirroring INV-05C's supplier-side
  precedent — and re-enter stock at the frozen sale-line cost, mirroring
  `ProjectMaterialReturn`. New `FinancialMovementKind.CustomerReturnCredit` /
  `CustomerReturnCreditReversal` and `FinancialMovement.CustomerReturnId`. Reversal
  refuses while an active posted `CustomerReturn` references the sale, or while a
  posted collection the sale did not create still targets its receivable; the sale's
  own immediate collection reverses automatically as part of sale reversal. Turkish
  list/form/detail UI, Vitest and Playwright coverage. Migration
  `20260807172445_AddMaterialSalesAndCustomerReturns`. Local Docker rebuilt without
  volume reset; migration applied on existing data.
- **INV-08 product and opening-stock import:** CSV-only preview/commit for two
  templates. Product import (`Code,Name,UnitCode,Barcode`) creates products through
  the existing `ProductService`; unit of measure must already exist. Opening-stock
  import (`ProductCode,WarehouseCode,Quantity,UnitCost`, plus a document-level
  opening date and note) builds one multi-line `StockDocument` and posts it through
  the existing `StockDocumentService`, producing the same movements manual bulk
  entry would. Preview never writes. Commit re-validates the whole file and refuses
  it entirely if any row is still invalid (all-or-nothing at the validation
  boundary); once writing starts, a new append-only `ImportBatch` audit/idempotency
  record (keyed by import kind plus a content hash of the normalised rows) is
  written only after a full success, so a repeat upload of unchanged content is
  recognised as already imported rather than duplicated — file granularity for
  opening stock, natural `Product.Code` uniqueness for products. Warehouse resolves
  only by the fixed default ID or an explicit code column, never inferred (ADR-011
  §7). New `ImportEndpoints` (`/api/inventory/import/{products,opening-stock}/
  {preview,commit}`, multipart upload, `Inventory.Import.Read`/`.Create`
  permissions), a `FindIdByCodeAsync` lookup added to the Product/UnitOfMeasure/
  Warehouse repositories, migration `20260807185844_AddImportBatches`. Financial
  Opening Import remains deferred, unchanged. Turkish UI at `/inventory/import`
  (upload, preview table with row errors, commit, result summary), Vitest and
  Playwright coverage. Local Docker rebuilt without volume reset; migration applied
  on existing data.
- **Local operation:** Root `compose.yaml` supports PostgreSQL-only host development
  and full-stack local Docker with health checks and persistent database volume.

## Current product stage

The repository is on `feature/inventory-core`. Projects, Parties, Finance/
onboarding, inventory masters, ledger, opening/adjustments, purchasing, the stock
**value ledger / cutover** (INV-06A), **project material issue/return** (INV-06B),
**material sales / customer returns** (INV-07) and **product/opening-stock import**
(INV-08) are implemented. Transfers/counts and treasury are not implemented.

The INV-06 valuation gate remains **settled** (ADR-011 / ADR-007). INV-06A, INV-06B,
INV-07 and INV-08 are **complete**. Until an operator posts a valuation opening the
system stays quantity-only; project material issue and material sale both continue to
refuse until cutover. Opening-stock import is unaffected by that gate: it always
carries a unit cost, the same as manual opening-stock entry.

The next task is **PKG-07 / PILOT-01: Pilot hardening and customer UAT**.
`docs/ACTIVE_TASK.md` is the exact next-task contract.

### Prior verification evidence

Recorded from the completed INV-08 implementation session:

- Backend: xUnit unit **298/298** (14 new `CsvDocumentTests`, including hostile/
  malformed-file cases: unterminated quote, empty file, oversized row count),
  Testcontainers/PostgreSQL integration **351/351** (11 new `ImportEndpointTests`:
  preview writes nothing for both templates; commit creates products/posts one
  opening-stock document through the existing services; a row error blocks the whole
  file with per-row Turkish messages; a malformed CSV returns a Turkish file-level
  error; a repeat upload of unchanged content is recognised as already imported
  without duplicating products or the stock document; unauthenticated requests
  rejected)
- Backend test execution note: the sandboxed dev container's Windows Application
  Control policy blocks the xUnit v3 apphost `.exe` directly; both suites were run
  inside a throwaway `mcr.microsoft.com/dotnet/sdk:10.0` container instead (unit
  tests standalone; integration tests with the host Docker socket mounted so
  Testcontainers could still reach the real Docker engine). Pre-existing limitation
  of this environment, not something the import feature introduced.
- Frontend: lint **0 errors** (same pre-existing unrelated warning only); `tsc -b`
  clean (including `e2e/`); build passed; Vitest **400/400** (7 new `ImportPage`
  component tests: preview/commit gating, row-error display, already-imported
  messaging, commit-time server row errors)
- Playwright `inventory-import.spec.ts` **2/2** (product upload-preview-commit-
  retry; opening-stock upload-preview-commit-retry, including on-hand quantity
  reconciliation); regression-checked `inventory-purchasing.spec.ts`,
  `inventory-project-material.spec.ts`, `inventory-material-sales.spec.ts` **3/3**
  after the Docker rebuild
- Manual live verification beyond the automated suites: signed in as the seeded
  administrator against the running local Docker stack and drove both
  preview→commit→repeat-upload flows end to end over the real HTTP API (multipart
  upload, antiforgery, cookie auth), confirming the posted `StockDocument`,
  `StockMovement` and product rows in PostgreSQL directly
- Local Docker rebuild (`docker compose build api web` +
  `docker compose up -d --no-deps api web`) without volume reset; migration
  `20260807185844_AddImportBatches` applied on existing data
- `git diff --check` clean (only the same benign CRLF-normalization warnings seen in
  prior sessions on Windows-checked-out files, not whitespace errors)

Recorded from the completed INV-07 implementation session (not re-run this session):

- Backend: xUnit unit **284/284**, Testcontainers/PostgreSQL integration **340/340**
  (including the new `MaterialSaleCustomerReturnWorkflowIntegrationTests`: cash,
  credit and mixed sale reconciliation; concurrent last-unit sale race; return-refund
  decision-gate refusal on a fully-collected cash sale; atomic reversal of stock,
  receivable and the sale's own collection; foreign-collection and active-return
  reversal guards; full return recovering the frozen sale-line cost after an
  intervening purchase)
- Frontend: lint **0 errors** (known unrelated warning only); `tsc -b` clean
  (including `e2e/`); build passed; Vitest **393/393** (12 new MaterialSale/
  CustomerReturn component tests)
- Playwright `inventory-material-sales.spec.ts` **1/1**; regression-checked
  `inventory-project-material.spec.ts` and `inventory-purchasing.spec.ts` **2/2**
  after the Docker rebuild
- Local Docker rebuild (`docker compose build api web` +
  `docker compose up -d --no-deps api web`) without volume reset; migration
  `20260807172445_AddMaterialSalesAndCustomerReturns` applied on existing data
- `git diff --check` clean (one benign CRLF-normalization warning on the EF model
  snapshot, not a whitespace error)

Earlier INV-06B evidence (not re-run in this session): Vitest **15/15** for
ProjectMaterial; Playwright `inventory-project-material.spec.ts` **1/1**; migration
`20260807142644_AddProjectMaterialIssueReturn` applied without volume reset.

Earlier INV-06A evidence (also not re-run here): local Docker upgrade applied
`20260807122120_AddStockValueLedger` without volume reset; zero fabricated
`StockCostEntries` on pre-cutover movements.

Earlier INV-05D evidence (also not re-run here): Vitest **361/361**; purchasing
Playwright **1/1**; goods-receipt Expense upgrade to Manual.

## Release targets

- **Customer-usable pilot:** PKG-01 through PKG-07. Includes stock controls,
  purchasing, project issues, sales/returns, product/opening-stock import, users/
  permissions, audit, reports, Turkish/E2E hardening and customer UAT in a supervised
  environment.
- **Safe production v1:** PKG-08 through PKG-10 additionally complete treasury,
  checks/notes, documents/settings/reporting and production deployment operations.
- **Post-v1:** Advanced inventory and commercial/ERP expansions remain separately
  approved work; they do not block v1.

## Confirmed gaps and risks

- Opening-stock import idempotency is whole-file, not per-row: re-uploading a file
  with some rows changed is treated as a new import rather than merged against the
  previous one. Documented, accepted limitation for the pilot's one-time migration
  use case (INV-08); not a general-purpose incremental-import tool.
- No cash-refund path exists for a customer return against a fully-collected cash
  sale; the return-refund decision gate settled this as out of scope for INV-07,
  mirroring the supplier-side precedent (INV-05C).
- Warehouse transfers and stock-count sessions remain deferred per ADR-011.
- Treasury, checks/notes and typed application settings are not implemented.
- The internal stock ledger has no public general-purpose write endpoint by design.
- Financial-opening CSV/Excel import stays deferred: confirmed, not part of INV-08,
  disposition unchanged (product/opening-stock import is implemented; financial
  opening positions are still entered manually per PKG-06's decision gate).
- No user provisioning/permission administration UI or full SoD matrix yet.
- No dedicated append-only audit trail for all sensitive financial and stock ops.
- Dashboard/reporting limited to existing Finance summaries.
- CI runs backend and frontend unit/component suites, but not a Playwright smoke
  suite.
- Root Docker is local Development only; production operations remain open (PKG-10).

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
