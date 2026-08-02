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
  customer reversal protections, Inventory master data/UI, and root full-stack
  Docker are foundations, not future work.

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
| 1 | PKG-01 / INV-03 Inventory integrity and stock ledger | Pilot | `feature/inventory-core` |
| 2 | PKG-02 / INV-04 Stock onboarding and warehouse controls | Pilot | `feature/inventory-core` |
| 3 | PKG-03 / INV-05 Purchasing, goods receipt and supplier returns | Pilot | `feature/inventory-trade` |
| 4 | PKG-04 / INV-06 Project material issue and return | Pilot | `feature/inventory-trade` |
| 5 | PKG-05 / INV-07 Material sales and customer returns | Pilot | `feature/inventory-trade` |
| 6 | PKG-06 / INV-08 Product and opening-stock import | Pilot | `feature/inventory-trade` |
| 7 | PKG-07 / PILOT-01 Pilot hardening and customer UAT | Pilot | `feature/pilot-readiness` |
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

- **Business outcome:** Operators can establish opening stock and safely perform
  adjustments, warehouse transfers and stock counts without overwriting history.
- **Included work:** Draft/Posted/Reversed stock documents for opening stock,
  adjustment, two-sided transfer and full/partial count; derived variance; UI for
  ledger, on-hand summaries and workflows; Turkish errors; Inventory Playwright E2E.
- **Exclusions:** Purchase, sale, project issue, costing, import and mobile scanning.
- **Dependencies:** PKG-01.
- **Decision gates:** Opening cut-off/backdating; adjustment reason requirements;
  whether counts freeze affected keys; transfer posting atomicity and lock order;
  approval rules for large variances.
- **Acceptance criteria:** Every change posts immutable movements; transfers post
  stock-out and stock-in atomically; count adjustments equal counted minus derived
  quantity; reversal restores both sides; no hidden quantity overwrite; operator
  screens expose loading, empty, validation, conflict and retry-safe error states.
- **Required tests:** Lifecycle unit tests; PostgreSQL atomicity/concurrency tests;
  transfer and count reversal tests; derived-summary reconciliation; component tests;
  Playwright opening, adjustment, transfer and count journeys.
- **Checkpoint commits:** (1) document model and decisions; (2) opening/adjustment;
  (3) transfer/count; (4) UI, E2E and package regression.
- **Branch grouping:** `feature/inventory-core`.
- **Recommended model/reasoning:** Strong reasoning for posting/count concurrency;
  high-reasoning Codex for backend; economical model for settled UI and copy.
- **Human-review stop conditions:** Unsettled freeze/approval policy; non-atomic
  transfer; any direct balance mutation; package cannot reconcile ledger to summary.
- **Classification:** Customer-usable pilot.

## PKG-03 / INV-05: Purchasing, goods receipt and supplier returns

- **Business outcome:** A posted receipt increases stock and creates the correct
  supplier obligation; a supplier return reverses quantity and financial effect.
- **Included work:** Purchase/goods-receipt and supplier-return documents, external
  invoice/dispatch references, line quantities and unit costs, UI, and explicit
  Inventory/Finance application orchestration in one database transaction.
- **Exclusions:** Purchase orders/approvals, legal invoice generation, unit
  conversions, lot/serial tracking and supplier payment redesign.
- **Dependencies:** PKG-01 and PKG-02; ADR-007/008/011.
- **Decision gates:** Whether a receipt reuses `Expense` or needs a distinct payable
  source while preserving one Finance ledger; receipt versus invoice timing;
  partial return allocation; tax/discount treatment; idempotency key and cross-module
  transaction ownership.
- **Acceptance criteria:** Posting is all-or-nothing across stock movements,
  document lifecycle, payable and financial movements; duplicate/retried posts do
  not duplicate effects; returns cannot exceed eligible received quantity and create
  explicit offsetting records; archived suppliers/products remain reportable.
- **Required tests:** Domain/lifecycle tests; PostgreSQL rollback and retry tests;
  concurrent receipt/return tests; database constraints; Finance summary regression;
  component and Playwright receipt-to-payable and return journeys.
- **Checkpoint commits:** (1) approved integration contract; (2) receipt backend and
  migration; (3) supplier returns; (4) UI/E2E/regression.
- **Branch grouping:** `feature/inventory-trade`, created only after inventory-core
  is reviewed and integrated.
- **Recommended model/reasoning:** Strongest reasoning for Finance ownership and
  atomicity; high-reasoning Codex for implementation; economical UI execution.
- **Human-review stop conditions:** Ambiguous payable source; transaction spans more
  than the modular-monolith database; return accounting is not approved; new tax
  scope appears.
- **Classification:** Customer-usable pilot.

## PKG-04 / INV-06: Project material issue and return

- **Business outcome:** Warehouse material consumed by a project reduces stock and
  contributes a reproducible project cost; unused material can be returned.
- **Included work:** Project issue/return documents, approved stock valuation,
  immutable valuation facts on posted lines, Finance/project-cost integration, UI.
- **Exclusions:** Subcontractor progress payments, requisition/approval workflow,
  labour costing and per-product unit conversion.
- **Dependencies:** PKG-01 through PKG-03.
- **Decision gates:** Human selection of valuation method (for example moving
  weighted average or FIFO), rounding and negative-cost behavior; treatment of
  returns after later receipts; ownership of the project-cost financial effect.
- **Acceptance criteria:** Issue posting atomically records stock-out and project
  cost; historical cost never changes when later purchases arrive; return uses the
  approved original-cost rule and offsets both ledgers; insufficient stock follows
  PKG-01 policy; archived projects remain reportable but cannot receive new issues.
- **Required tests:** Valuation examples and rounding boundaries; concurrency with
  receipts/issues; atomic rollback; issue/return reversal; project cost summary
  regression; component and Playwright project issue/return journey.
- **Checkpoint commits:** (1) valuation ADR; (2) issue backend/migration; (3) return
  and Finance integration; (4) UI/E2E/regression.
- **Branch grouping:** `feature/inventory-trade`.
- **Recommended model/reasoning:** Strongest reasoning for valuation and ledger
  integration; high-reasoning Codex for implementation.
- **Human-review stop conditions:** No approved valuation method; historical values
  would be recomputed; Finance and Inventory cannot commit atomically; unit conversion
  becomes a real requirement.
- **Classification:** Customer-usable pilot.

## PKG-05 / INV-07: Material sales and customer returns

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
- **Decision gates:** File formats/dependency; all-or-nothing versus partial success;
  duplicate matching; idempotency key; product/unit/warehouse mapping; opening date;
  explicit disposition of deferred financial-opening import.
- **Acceptance criteria:** Preview writes nothing; commit uses authoritative services
  and produces the same movements as manual opening stock; repeat upload cannot
  duplicate committed rows; row errors are Turkish and actionable; result is
  exportable and auditable.
- **Required tests:** Parser/validation unit tests; hostile/malformed file tests;
  PostgreSQL preview/no-write, rollback and idempotency tests; component tests;
  Playwright upload-preview-commit-retry journey.
- **Checkpoint commits:** (1) approved contracts/template; (2) parser/preview;
  (3) commit/idempotency; (4) UI/E2E and financial-import disposition.
- **Branch grouping:** `feature/inventory-trade`.
- **Recommended model/reasoning:** Strong reasoning for transactional/idempotency
  design; high-reasoning Codex for backend; economical model for UI/template work.
- **Human-review stop conditions:** Major parsing dependency requested; partial
  success lacks recovery semantics; duplicate identity is uncertain; financial
  import is silently included or abandoned.
- **Classification:** Customer-usable pilot.

## PKG-07 / PILOT-01: Pilot hardening and customer UAT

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
