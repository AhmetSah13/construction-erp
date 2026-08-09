# Construction ERP Master Execution Plan

This is the single execution plan for the remaining product work. Completed
capabilities are summarized in `docs/PROJECT_STATUS.md`; Git and accepted ADRs are
the historical record. Do not create package-specific roadmap files or a parallel
work log.

## Planning rules

- Execute packages in dependency order. A package may contain backend, frontend,
  migration, tests and E2E when they form one testable business outcome.
- Decision gates are settled and recorded before dependent implementation. An ADR
  is required when a gate changes an invariant, module boundary, lifecycle or
  production operating model.
- A checkpoint commit is a review boundary, not permission to commit. Commit,
  push and merge still require explicit user approval.
- Routine work inside an approved package may proceed autonomously; human-review
  stop conditions may not be bypassed.
- Completed Projects, Parties, core Finance, Financial Onboarding, supplier and
  customer reversal protections, Inventory master data/UI, INV-03 stock ledger,
  INV-04 opening stock/adjustments (UI + E2E), INV-05 purchasing A–D (backend +
  frontend, migration upgrade path), INV-06A stock value ledger and cutover,
  INV-06B project material issue/return, INV-07 material sales/customer returns,
  INV-08 product/opening-stock import, and root full-stack Docker are foundations,
  not future work. PKG-07 / PILOT-01 is the current next package; see
  `docs/ACTIVE_TASK.md`.

## Release boundaries

1. **Customer-usable pilot:** PKG-01 through PKG-07 complete. The release runs in
   staging or another supervised pilot environment and supports stock control,
   purchasing, project consumption, sales, returns, imports and operator controls.
   It is not approval for an unsupervised production deployment.
2. **Safe production v1:** PKG-08 through PKG-10 also complete. Treasury,
   documents/reporting/settings and production operations are ready; staging,
   rollback, backup/restore and migration rehearsals have passed.
3. **Post-v1:** PKG-11 and PKG-12 are separately approved expansions. They do not
   block pilot or production v1.

## Package sequence

| Order | Package | Classification | Branch group |
|---|---|---|---|
| 1 | PKG-01 / INV-03 Inventory integrity and stock ledger *(done)* | Pilot | `feature/inventory-core` |
| 2 | PKG-02 / INV-04 Stock onboarding *(opening/adj done; transfer/count deferred per ADR-011)* | Pilot | `feature/inventory-core` |
| 3 | PKG-03 / INV-05 Purchasing *(05A–D done)* | Pilot | `feature/inventory-core` |
| 4 | PKG-04 / INV-06 Project material issue and return *(06A–B done)* | Pilot | `feature/inventory-trade` |
| 5 | PKG-05 / INV-07 Material sales and customer returns *(done)* | Pilot | `feature/inventory-trade` |
| 6 | PKG-06 / INV-08 Product and opening-stock import *(done)* | Pilot | `feature/inventory-core` (see package notes) |
| 7 | PKG-07 / PILOT-01 Pilot hardening and customer UAT *(**next**)* | Pilot | `feature/pilot-readiness` |
| 8 | PKG-08 / V1-01 Treasury and negotiable instruments | Production v1 | `feature/production-v1` |
| 9 | PKG-09 / V1-02 Documents, settings and management reporting | Production v1 | `feature/production-v1` |
| 10 | PKG-10 / V1-03 Production operations and deployment | Production v1 | `feature/production-v1` |
| 11 | PKG-11 / PV1-01 Advanced inventory operations | Post-v1 | `feature/post-v1-inventory` |
| 12 | PKG-12 / PV1-02 Commercial and ERP expansion | Post-v1 | `feature/post-v1-commercial` |

---

## PKG-01 / INV-03: Inventory integrity and stock ledger

- **Status:** Completed on `feature/inventory-core` (2026-08-02). ADR-011 is
  accepted; the focused stock-ledger migration, derived read API, deterministic
  posting locks, database constraints, Inventory error contract and narrow
  `QuantityScale` master-data adjustment are implemented and verified. No opening,
  adjustment or other stock-document workflow was pulled forward.

- **Business outcome:** An authoritative, append-only stock ledger can answer
  exact on-hand quantity per product and warehouse without mutable balance state.
- **Included work:** Resolve and update ADR-011 from `Proposed` to `Accepted` or
  replace/amend it; decide quantity precision and rounding; immutable movement
  representation; source/reversal identity; negative-stock policy; concurrent
  stock-out serialization and deterministic lock ordering; rules for base-unit
  changes after movements; product/warehouse archive and restore when stock or
  open documents exist; verify the default `Ana Depo` seed; Turkish Inventory
  error contract. Then implement `StockMovement`, derived ledger/summary queries,
  read-only API, database constraints/indexes and one focused migration.
- **Exclusions:** Opening stock UI, adjustments, purchasing, sales, project issue,
  valuation, imports and general-purpose manual movement endpoints.
- **Dependencies:** Completed INV-01 and INV-02; ADR-007 ledger pattern.
- **Decision gates:** Human approval of every integrity choice above before model
  or migration generation. Recommended defaults require approval: decimal base-unit
  quantities with one documented precision; signed immutable movements with typed
  source and explicit counter-movements; block negative stock; forbid base-unit
  changes after the first movement; forbid archive when non-zero stock or an open
  stock document exists; lock all affected product/warehouse keys in sorted order.
- **Acceptance criteria:** No stored on-hand field; movements cannot be edited or
  deleted through the application; offsets create new rows; database constraints
  enforce precision/sign/source rules where possible; concurrent stock-out cannot
  oversell or deadlock under the approved policy; summaries are correct by product,
  warehouse and date; archived masters remain historically reportable; `Ana Depo`
  is seeded exactly once with stable business identity; all user-facing Inventory
  failures are Turkish and machine-mappable.
- **Required tests:** Domain invariants; PostgreSQL constraints and precision;
  simultaneous stock-outs; multi-line opposite-order lock test; reversal/source
  uniqueness; summary aggregation; archive/base-unit rules; seed idempotency; API
  authorization and Turkish problem responses.
- **Checkpoint commits:** (1) approved ADR and contracts; (2) domain/persistence
  plus migration; (3) query/API and complete tests.
- **Branch grouping:** Continue the current `feature/inventory-core` branch.
- **Recommended model/reasoning:** Strongest reasoning for all gates, concurrency
  and schema review; high-reasoning Codex for implementation and PostgreSQL tests.
- **Human-review stop conditions:** Any unresolved integrity gate; proposed mutable
  quantity; nondeterministic locking; need for unit conversion; migration drift or
  edits to an applied migration.
- **Classification:** Customer-usable pilot.

## PKG-02 / INV-04: Stock onboarding and warehouse controls

- **Status:** Opening stock and manual adjustments are **completed** on
  `feature/inventory-core` (backend, Turkish UI, Vitest and Playwright). Per the
  ADR-011 INV-04 amendment, warehouse transfers and stock-count sessions were
  **deferred** to a later warehouse-operations package and are not open work for
  the current next task.
- **Business outcome:** Operators can establish opening stock and safely perform
  adjustments (and, when later scoped, transfers/counts) without overwriting history.
- **Delivered:** Draft/Posted/Reversed opening-stock and adjustment documents;
  UI and Inventory Playwright for those two workflows.
- **Deferred (ADR-011):** Two-sided warehouse transfer; full/partial count sessions.
- **Exclusions (still):** Sale, project issue (see INV-06), costing, import and
  mobile scanning.
- **Dependencies:** PKG-01.
- **Branch grouping:** `feature/inventory-core`.
- **Classification:** Customer-usable pilot.

## PKG-03 / INV-05: Purchasing, goods receipt and supplier returns

- **Status:** INV-05A–D **completed** on `feature/inventory-core` (backend
  commits include `9d66f2d`, `457ac29`; frontend, Vitest and critical purchasing
  Playwright delivered). Legacy Expense upgrade through `AddGoodsReceiptWorkflow`
  backfills `SourceType.Manual` without volume reset. **Next package is INV-06.**
- **Business outcome:** A posted receipt increases stock and creates the correct
  supplier obligation; a supplier return reverses quantity and financial effect;
  operators run both workflows from Turkish UI.
- **Delivered:** Documents, migrations, post/reverse orchestration, permissions,
  PostgreSQL tests, Goods Receipt / Supplier Return list/form/detail UI, settlement
  summary display, Vitest and one critical Playwright journey. Rules in ADR-011
  INV-05A/B/C.
- **Exclusions:** Purchase orders/approvals, legal invoice generation, unit
  conversions, lot/serial tracking and supplier payment redesign.
- **Dependencies:** PKG-01 and delivered INV-04 opening/adj; ADR-007/008/011.
- **Branch grouping:** Delivered on `feature/inventory-core`; later INV-06+ may
  use `feature/inventory-trade` after review.
- **Classification:** Customer-usable pilot.

## PKG-04 / INV-06: Project material issue and return

- **Status:** Valuation gate **settled**; **INV-06A and INV-06B complete** on
  `feature/inventory-core`. INV-07 and INV-08 are also complete; current next
  package is PKG-07 / PILOT-01 (`docs/ACTIVE_TASK.md`).
- **Business outcome:** Warehouse material consumed by a project reduces stock and
  contributes a reproducible project cost; unused material can be returned.
- **Delivered (06A):** `StockCostEntry`, `StockValuationOpening`, cutover locking,
  post-cutover cost on existing stock paths, migration
  `20260807122120_AddStockValueLedger`, no historical cost backfill.
- **Delivered (06B):** `ProjectMaterialIssue` / `ProjectMaterialReturn` with
  Draft/Posted/Reversed; frozen issue-line cost and residual return allocation;
  `FinancialPositionType.ProjectCost` and project-cost movement kinds; additive
  project cost summary material figures and `TotalProjectCost`; Turkish UI, Vitest
  and Playwright; migration `20260807142644_AddProjectMaterialIssueReturn`. Local
  Docker upgrade without volume reset.
- **Exclusions:** Subcontractor progress payments, requisition/approval workflow,
  labour costing and per-product unit conversion.
- **Dependencies:** PKG-01 through PKG-03; INV-06A before 06B.
- **Decision gates:** **Settled** (unchanged).
- **Acceptance criteria:** Issue posting atomically records stock-out and project
  cost; historical cost never changes when later purchases arrive; return uses the
  approved original-cost rule and offsets both ledgers; insufficient stock follows
  PKG-01 policy; archived projects remain reportable but cannot receive new issues.
- **Required tests:** Valuation examples and rounding boundaries; concurrency with
  receipts/issues; atomic rollback; issue/return reversal; project cost summary
  regression; component and Playwright project issue/return journey.
- **Review boundaries:** valuation ADR *(done)*; INV-06A ledger and cutover *(done)*;
  INV-06B issue/return backend, Finance integration, UI/E2E *(done)*.
- **Branch grouping:** `feature/inventory-trade` (delivered on
  `feature/inventory-core` until an explicit branch cut).
- **Recommended model/reasoning:** Strongest reasoning for valuation and ledger
  integration; high-reasoning Codex for implementation.
- **Human-review stop conditions:** Historical values would be recomputed; Finance and
  Inventory cannot commit atomically; unit conversion becomes a real requirement.
- **Classification:** Customer-usable pilot.

## PKG-05 / INV-07: Material sales and customer returns

- **Status:** **Completed** on `feature/inventory-core` (2026-08-07). The cash-sale
  Finance composition, mixed-sale split, return-refund and idempotency/transaction-
  owner decision gates are settled: every sale raises a posted `CustomerReceivable`
  for the full total, with an immediate posted `CustomerCollection` for the cash
  portion when greater than zero, both in the same posting transaction; customer
  returns are credit-only, capped at the sale's outstanding receivable (no cash
  refund), mirroring INV-05C's supplier-side precedent. Backend domain/persistence/
  API, migration `20260807172445_AddMaterialSalesAndCustomerReturns`, Turkish UI and
  Playwright coverage are complete. Depended on completed PKG-01 through PKG-04
  (INV-06A/B).
- **Business outcome:** Operators can post cash, credit and mixed-payment material
  sales, then process customer returns, with stock and Finance always agreeing.
- **Included work:** Sales/return documents, list price and explicit per-line
  override, cash/credit/mixed terms, receivable and collection orchestration,
  external invoice/dispatch references, UI and E2E.
- **Exclusions:** Legal invoice issuance, POS hardware, campaigns, loyalty, online
  commerce and barcode scanning.
- **Dependencies:** PKG-01 through PKG-04; ADR-007/009/011.
- **Decision gates:** Cash sale representation (receivable plus collection or another
  approved Finance composition); mixed-sale split and rounding; price/tax/discount
  scope; return refund versus credit handling; idempotency and transaction owner.
- **Acceptance criteria:** Sale posting is atomic across stock, lifecycle,
  receivable and any collection; mixed terms reconcile exactly to total; retries do
  not duplicate movements; returns cannot exceed eligible sold quantity and offset
  stock, revenue/receivable and cash/credit effects per the approved decision.
- **Required tests:** Cash/credit/mixed unit and PostgreSQL integration cases;
  concurrent sales for last stock; rollback at each orchestration failure point;
  return limits/refunds; customer/account/project summary regressions; component and
  Playwright sale-to-statement and return journeys.
- **Checkpoint commits:** (1) approved sales/Finance contract; (2) credit sale;
  (3) cash/mixed sale; (4) returns; (5) UI/E2E/regression.
- **Branch grouping:** `feature/inventory-trade`.
- **Recommended model/reasoning:** Strongest reasoning for terms, returns and atomic
  Finance composition; high-reasoning Codex for implementation; economical UI work.
- **Human-review stop conditions:** Legal/tax invoice scope enters; mixed-sale
  allocation is ambiguous; refund authority is undefined; atomicity is weakened.
- **Classification:** Customer-usable pilot.

## PKG-06 / INV-08: Product and opening-stock import

- **Status:** **Done.** Implemented and verified on `feature/inventory-core`
  (continuing the same branch INV-06B/INV-07 used; the `feature/inventory-trade`
  branch-group label below predates that continuity decision and is not current).
  Depended on completed PKG-02 (opening stock) and PKG-01 (precision/archive
  decisions); INV-07 was also complete.
- **Business outcome:** A pilot customer can migrate product master data and opening
  stock through a previewed, repeatable and auditable import rather than manual entry.
- **Included work:** CSV first; Excel only if approved without a major dependency;
  row contracts, template/version, preview, validation, duplicate/idempotency policy,
  atomic commit, result report and UI. Reconsider the deferred Financial Opening
  Import boundary and record whether it joins this package, moves to production v1,
  or remains post-v1.
- **Exclusions:** Bypassing domain/application services; arbitrary spreadsheet
  mapping; background job infrastructure without demonstrated need.
- **Dependencies:** PKG-02; PKG-01 precision and archive decisions.
- **Decision gates (settled with the user before implementation):** CSV only, no new
  parsing dependency; master data referenced by an import (unit of measure, warehouse)
  must already exist — a *product* import does create products, since that is the
  package's purpose, but opening-stock rows only reference products/units/warehouses
  by code; commit is all-or-nothing at a pre-write validation pass, not per-row
  partial success; idempotency is a content-hash `ImportBatch` record (new table, no
  change to `Product`/`StockDocument`) — file-granularity for opening stock (one CSV
  becomes one multi-line `StockDocument`, matching a manual bulk entry), natural
  `Product.Code` uniqueness for product rows; warehouse resolves only by
  `Warehouse.DefaultId` or an explicit code column, never inferred (ADR-011 §7);
  opening date is one document-level field per opening-stock upload, not a CSV column;
  Financial Opening Import stays deferred (confirmed out of scope, unchanged from the
  existing `PROJECT_STATUS.md` gap).
- **Acceptance criteria — met:** Preview writes nothing (read-only service calls only);
  commit calls the same `ProductService`/`StockDocumentService` manual entry uses,
  producing identical movements; repeat upload of unchanged content is a recognised
  no-op via the `ImportBatch` content-hash index, not a duplicate; row errors are
  Turkish and point at a row/field; the commit response and the on-screen result are
  the exportable/auditable record (no separate export file format was requested).
- **Required tests — run:** `CsvDocumentTests` (parser unit tests incl. hostile/
  malformed files); `ImportEndpointTests` (Testcontainers/PostgreSQL: preview writes
  nothing, commit atomicity, row-error blocking, repeat-upload idempotency for both
  templates); `ImportPage.test.tsx` (Vitest); `inventory-import.spec.ts` (Playwright
  upload-preview-commit-retry journey for both templates).
- **Known limitation, documented rather than solved:** opening-stock idempotency is
  whole-file, not per-row — a re-upload with partially changed rows is treated as a
  new import rather than merged against the previous one. Acceptable for the pilot's
  one-time migration use case per the "no general-purpose import framework" scope
  note; revisit only if a real multi-session incremental-import need appears.
- **Branch grouping:** `feature/inventory-trade` in the original plan; implemented on
  `feature/inventory-core` instead, continuing the branch INV-06B/INV-07 already used.
- **Classification:** Customer-usable pilot.

## PKG-07 / PILOT-01: Pilot hardening and customer UAT

- **Status:** **Current next package** (`docs/ACTIVE_TASK.md`). Depends on completed
  PKG-01 through PKG-06 (including INV-08 product/opening-stock import).
- **Business outcome:** Real operators can use the completed flows safely in a
  supervised pilot, with understandable permissions, auditability and support data.
- **Included work:** User provisioning and deactivation, roles/permission matrix and
  UI; server policy consistency; append-only audit trail for authentication and all
  sensitive/financial/stock posting and reversal actions; pilot dashboard and stock/
  purchase/sales/project reports; Turkish error consistency; accessibility-critical
  fixes; Inventory and cross-module E2E; Playwright CI smoke suite; documentation
  cleanup including stale README/testing docs; customer UAT and migration rehearsal.
- **Exclusions:** Production hosting, legal accounting reports, email invitation
  until mail transport is approved, broad visual redesign.
- **Dependencies:** PKG-01 through PKG-06.
- **Decision gates:** Human-approved permission matrix and segregation of duties;
  audit retention/redaction/export policy; pilot success metrics, customer dataset,
  support ownership and go/no-go criteria.
- **Acceptance criteria:** No business endpoint relies on Administrator-only as the
  final permission model; UI reflects but does not replace server authorization;
  sensitive actions produce immutable actor/time/action/entity/correlation records
  without secrets; dashboards reconcile to ledgers; selected Playwright smoke tests
  run in CI; a clean staging migration and representative import rehearsal succeeds;
  UAT findings are triaged with all P0/P1 and pilot-blocking P2 items resolved.
- **Required tests:** Permission policy matrix integration tests; audit immutability
  and sensitive-data tests; report reconciliation; full backend/frontend suites;
  Playwright finance, inventory, purchase, project, sales, import and permission
  journeys; migration rehearsal evidence.
- **Checkpoint commits:** (1) users/roles/permissions; (2) audit trail; (3) reports
  and Turkish consistency; (4) CI/E2E/docs; (5) UAT fixes and pilot release candidate.
- **Branch grouping:** `feature/pilot-readiness`.
- **Recommended model/reasoning:** Strongest reasoning for security, audit and UAT
  risk review; high-reasoning Codex for implementation; economical docs/copy work.
- **Human-review stop conditions:** Permission matrix or audit policy unapproved;
  P0/P1 defect; unreconciled report; failed migration rehearsal; customer go/no-go
  not recorded.
- **Classification:** Customer-usable pilot boundary.

## PKG-08 / V1-01: Treasury and negotiable instruments

- **Business outcome:** Production operators can transfer funds between accounts and
  track checks/promissory notes and upcoming obligations without parallel balances.
- **Included work:** Cash/bank module-boundary ADR; atomic account transfers using
  existing financial movements; check/note lifecycle, ownership, maturity, status,
  settlement/reversal, UI and reminders/reporting.
- **Exclusions:** Direct bank integration, cheque printing, official accounting and
  automated payment execution.
- **Dependencies:** PKG-07 and existing Finance ledger.
- **Decision gates:** Keep `FinancialAccount` in Finance or create a CashAndBank
  boundary; transfer movement representation; check/note lifecycle and endorsement;
  permission/approval limits.
- **Acceptance criteria:** Transfers are balanced and atomic; retries do not double
  move funds; check/note status and financial effect are append-only/reversible;
  upcoming obligations are queryable; account summaries remain ledger-derived.
- **Required tests:** Lifecycle and permission tests; PostgreSQL atomicity,
  concurrency and rollback; account-summary regression; component and Playwright
  transfer/check/note journeys.
- **Checkpoint commits:** (1) ADR/contracts; (2) transfers; (3) checks/notes;
  (4) UI/E2E/reports.
- **Branch grouping:** `feature/production-v1`.
- **Recommended model/reasoning:** Strongest reasoning for module boundary and
  monetary lifecycle; high-reasoning Codex for implementation.
- **Human-review stop conditions:** Boundary ADR unapproved; endorsement/legal scope
  unclear; transfer is not a single transaction; approval limits undefined.
- **Classification:** Safe production v1.

## PKG-09 / V1-02: Documents, settings and management reporting

- **Business outcome:** Users can attach protected evidence to business records,
  configure approved operational settings and manage the business from reconciled
  dashboards/reports.
- **Included work:** Authorized document upload/download, storage abstraction and
  backup inclusion; validation/quarantine policy; settings with typed ownership and
  audit; final cross-module dashboards and reports with exports.
- **Exclusions:** Anonymous links, document OCR, legal invoice generation, arbitrary
  user-defined formulas and statutory accounting reports.
- **Dependencies:** PKG-07 and PKG-08.
- **Decision gates:** Storage location and retention; allowed types/size/malware
  handling; settings ownership and which changes require restart; final v1 report
  list and export formats.
- **Acceptance criteria:** Unauthorized document access is impossible; filenames and
  content are validated; document data is backed up/restorable; settings are typed,
  permissioned and audited; reports reconcile to authoritative Finance/Inventory
  ledgers and remain valid for archived entities.
- **Required tests:** Upload attack/authorization integration tests; storage failure
  handling; settings permission/audit tests; report reconciliation and archived-data
  tests; component and Playwright document/settings/report journeys.
- **Checkpoint commits:** (1) storage/security decision; (2) documents; (3) settings;
  (4) dashboards/reports and E2E.
- **Branch grouping:** `feature/production-v1`.
- **Recommended model/reasoning:** Strongest reasoning for document security and
  report integrity; high-reasoning Codex implementation; economical UI/report layout.
- **Human-review stop conditions:** Malware/storage/retention policy unapproved;
  sensitive files could escape authorization; report totals do not reconcile.
- **Classification:** Safe production v1.

## PKG-10 / V1-03: Production operations and deployment

- **Business outcome:** A versioned release can be deployed, migrated, observed,
  backed up and rolled back without relying on Development startup behavior.
- **Included work:** Production images/configuration; explicit one-shot migration
  job separate from API startup; HTTPS and reverse proxy; secret injection/rotation;
  persistent Data Protection keys; PostgreSQL and document backups; restore drills;
  structured logs, correlation IDs and error tracking; staging promotion, health
  checks, deployment runbook and rollback procedure.
- **Exclusions:** Kubernetes, microservices, multi-region/high-availability platform
  and destructive automatic rollback migrations.
- **Dependencies:** PKG-07 through PKG-09.
- **Decision gates:** Hosting/domain; secret store; key persistence location;
  RPO/RTO and backup retention; error-tracking provider/data policy; forward-fix
  versus rollback migration policy; maintenance window and release authority.
- **Acceptance criteria:** Production never auto-migrates on API startup; migration
  job runs once and fails deployment safely; TLS and secure cookies pass verification;
  keys survive restart/redeploy; encrypted backup and point-in-time/selected restore
  drill meet approved RPO/RTO; logs correlate browser/API/database failures without
  secrets; staging rehearsal and documented rollback succeed.
- **Required tests:** Production configuration validation; container health/smoke;
  migration from a production-like prior schema and rerun safety; key persistence
  session test; backup/restore drill; reverse-proxy/TLS/security-header checks;
  observability and rollback exercises.
- **Checkpoint commits:** (1) production architecture/runbooks; (2) images/proxy/
  secrets/keys; (3) migration job; (4) backups/observability; (5) staging and release
  rehearsal evidence.
- **Branch grouping:** `feature/production-v1`.
- **Recommended model/reasoning:** Strongest reasoning for security, migration and
  rollback design; high-reasoning Codex/operations execution under human supervision.
- **Human-review stop conditions:** Any production credential or customer data would
  be exposed; restore not proven; migration/rollback policy unapproved; staging is not
  representative; production deployment itself always requires explicit approval.
- **Classification:** Safe production v1 boundary.

## PKG-11 / PV1-01: Advanced inventory operations

- **Business outcome:** Validated post-v1 customers gain advanced stock handling
  without destabilizing the v1 base-unit ledger.
- **Included work:** Only after discovery: per-product unit conversions, barcode
  workflows, lot/serial/expiry traceability, advanced replenishment and valuation
  extensions.
- **Exclusions:** Automatic inclusion in v1 and retroactive rewriting of movements.
- **Dependencies:** Production v1 and customer evidence.
- **Decision gates:** Approved customer requirement and value; conversion effective
  dating; migration of historical base-unit quantities; traceability depth; hardware.
- **Acceptance criteria:** A new ADR and package slice define the selected capability;
  historical movement quantities/valuation remain reproducible; upgrade/rollback and
  performance tests pass.
- **Required tests:** Migration compatibility; conversion/rounding property tests;
  traceability and concurrency tests; relevant E2E and performance baselines.
- **Checkpoint commits:** Discovery/ADR, then one checkpoint per independently
  releasable selected capability.
- **Branch grouping:** `feature/post-v1-inventory`, created only after approval.
- **Recommended model/reasoning:** Strongest reasoning for schema/history decisions;
  implementation model based on the selected slice.
- **Human-review stop conditions:** No validated demand; historical data would be
  rewritten; scope combines unrelated advanced capabilities.
- **Classification:** Post-v1.

## PKG-12 / PV1-02: Commercial and ERP expansion

- **Business outcome:** Commercial automation grows only where production evidence
  justifies it, without turning the operational ERP into unapproved accounting scope.
- **Included work:** Separately approved slices may include campaign/discount pricing,
  legal invoice/dispatch integration, direct banking, financial-opening import if
  deferred in PKG-06, batch settlement, payroll, subcontractor progress payments,
  real-estate sales or mobile clients.
- **Exclusions:** Treating this list as committed scope; replacing official accounting
  without a new product and regulatory decision.
- **Dependencies:** Production v1 and a validated business case per slice.
- **Decision gates:** Product owner approval, regulatory/security review, build versus
  integration decision, major dependency/vendor approval and a dedicated ADR/package.
- **Acceptance criteria:** Each promoted slice has its own outcome, boundaries,
  migration/integration plan, tests and release gate before implementation begins.
- **Required tests:** Defined per promoted slice; regulatory and third-party contract
  tests are mandatory where applicable.
- **Checkpoint commits:** Discovery/ADR followed by checkpoints defined in the
  promoted slice; unrelated slices never share a commit.
- **Branch grouping:** `feature/post-v1-commercial`, or a dedicated branch only when
  one approved slice is too large to remain coherent.
- **Recommended model/reasoning:** Strongest reasoning for product, regulatory and
  integration gates; implementation routing follows the approved slice.
- **Human-review stop conditions:** No measured demand; regulatory interpretation is
  missing; major dependency/vendor not approved; scope expansion is implicit.
- **Classification:** Post-v1.

## Branch and release discipline

- Keep only one active package branch group at a time. Complete review and integration
  before creating its dependent branch group; do not maintain long-lived parallel
  product branches.
- Use the package checkpoint boundaries above for reviewable commits. Do not create a
  branch per endpoint, screen or test.
- At every package boundary run focused tests during work, then the complete affected
  backend/frontend suites, real PostgreSQL integration tests, Playwright journeys,
  migration review where applicable and `git diff --check`.
- A package is complete only when its documentation reflects current reality and
  `docs/ACTIVE_TASK.md` points to exactly one next package.
