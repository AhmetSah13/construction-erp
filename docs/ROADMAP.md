# Roadmap

Product direction: a modular-monolith construction ERP covering projects, parties,
an append-only financial ledger, cash/bank accounts, checks and notes, documents,
audit and reporting (`CLAUDE.md`, `docs/product/vision.md`,
`docs/product/mvp-scope.md`).

Completed work is recorded in `docs/PROJECT_STATUS.md` and the ADRs in
`docs/decisions/`; this file does not restate it, only what remains, as
commit-sized tasks. Mark a task's status in place when it changes; do not delete,
recreate or duplicate a task, and do not restate ADR content here.

## Task format

Each task has: ID, Status, Goal, Scope, Out of scope, Dependencies, Acceptance
criteria.

---

### RM-01: Financial Opening Entries and settlement — `Completed`

- **Goal:** Let a company onboarding onto the system record supplier, customer and
  account opening positions as explicit ledger entries.
- **Scope:** Backend domain/service/API/migrations; frontend list/detail/form
  pages; settlement via existing payment/collection workflows.
- **Out of scope:** Bulk import (see the RM-02 package below); batch settlement
  across multiple opening positions.
- **Dependencies:** None.
- **Acceptance criteria:** Met — see ADR-010 and the merged
  `feature/financial-onboarding` work.

---

## Package: Financial Opening Import (CSV/Excel) — `Deferred`

Bulk-loading opening balances instead of one-by-one entry, built on the RM-01
endpoints rather than bypassing them. Broken into independently reviewable tasks;
later tasks depend on earlier ones in this package. Deferred until the
onboarding/import boundaries are reconsidered alongside the product and
opening-stock import tasks in the new Inventory and Material Trade package
below (see INV-10); do not resume RM-02 without revisiting that boundary first.

### RM-02: Import package design and contracts — `Deferred`

- **Goal:** Define the row model, validation rules, duplicate handling,
  all-or-nothing vs. partial-success behavior, preview result contract and error
  reporting format for opening-balance import, before any upload/persistence/UI
  code exists.
- **Scope:** Design only — contracts/DTOs and/or a written specification (an ADR if
  it settles a data-model or invariant decision).
- **Out of scope:** File upload handling, CSV/Excel parsing implementation,
  database writes, UI screens.
- **Dependencies:** RM-01 (complete).
- **Acceptance criteria:** See `docs/ACTIVE_TASK.md` for the full, current
  acceptance criteria of this task.

### RM-03: CSV/Excel parsing and row validation

- **Goal:** Parse an uploaded file into the row model from RM-02 and apply its
  validation rules, without persisting anything.
- **Scope:** Backend parsing service and unit tests against the RM-02 contracts.
- **Out of scope:** Persistence, HTTP endpoints, UI.
- **Dependencies:** RM-02.
- **Acceptance criteria:** A well-formed file parses into valid rows matching the
  row model; malformed rows produce errors in the RM-02 error format; covered by
  unit tests for every validation rule.

### RM-04: Preview and commit import endpoints

- **Goal:** Expose the parse/validate step as a preview endpoint, and a commit
  endpoint that posts opening entries per the RM-02 all-or-nothing/partial-success
  decision.
- **Scope:** API endpoints, transactional commit logic, integration tests.
- **Out of scope:** UI.
- **Dependencies:** RM-03.
- **Acceptance criteria:** Preview never writes data; commit posts exactly the
  entries the chosen success-mode allows; duplicate rows are handled per RM-02;
  covered by integration tests against real PostgreSQL.

### RM-05: Import upload and preview UI

- **Goal:** Let an administrator upload a file and review the preview (valid rows,
  errors, duplicates) before committing.
- **Scope:** Frontend upload flow and preview screen consuming RM-04.
- **Out of scope:** Post-commit reporting (RM-06).
- **Dependencies:** RM-04.
- **Acceptance criteria:** A user can upload, see a row-by-row preview with errors
  surfaced per RM-02's error format, and cannot commit a file with unresolved
  blocking errors if RM-02 requires that.

### RM-06: Import result reporting and end-to-end coverage

- **Goal:** Show the outcome of a commit (posted / skipped / failed rows) and add
  end-to-end coverage of the full import flow.
- **Scope:** Result UI; one Playwright spec covering upload through commit.
- **Out of scope:** None beyond this package.
- **Dependencies:** RM-05.
- **Acceptance criteria:** The result view matches what was actually posted;
  the end-to-end spec exercises a file with at least one valid and one invalid row.

---

## Package: Infrastructure

Cross-cutting local-development and deployment infrastructure. Not part of the product
roadmap above; tasks here can be inserted ahead of a planned product task without
renumbering it.

### INF-01: Local Full-Stack Docker — `Completed`

- **Goal:** Support two valid local-development modes from one Compose file:
  `docker compose up postgres` (existing lightweight workflow: only the database
  container, API and frontend still run on the host) and
  `docker compose up --build` (full stack: PostgreSQL, the ASP.NET Core API and the
  React frontend, all containerised).
- **Scope:** `backend/src/ConstructionERP.Api/Dockerfile` (multi-stage SDK build ->
  ASP.NET Core runtime, `/health/ready` `HEALTHCHECK`), `frontend/Dockerfile`
  (multi-stage Node build -> Nginx runtime, `/healthz` `HEALTHCHECK`),
  `frontend/nginx.conf` (serves the built SPA and reverse-proxies `/api`, `/openapi`,
  `/health`, `/scalar` to the api container so the browser stays same-origin — no CORS
  configuration was added or needed), `backend/.dockerignore`,
  `frontend/.dockerignore`, `infrastructure/docker-compose.yml` (adds `api` and `web`
  services with `depends_on: condition: service_healthy` chaining
  postgres -> api -> web), `infrastructure/.env.example` (new `API_HOST_PORT`,
  `WEB_HOST_PORT`, `BOOTSTRAP_ADMIN_*` variables, empty by default), README.md and
  infrastructure/README.md (both modes documented, plus rebuild/stop/reset and
  troubleshooting commands).
- **Local migration strategy:** the containerised API runs with
  `ASPNETCORE_ENVIRONMENT=Development`, which is the existing (unmodified)
  `IdentityStartupService` gate that applies pending EF Core migrations and seeds the
  Administrator role at startup — the same thing that already happens for a host-run
  `dotnet run` in Development. No new migration mechanism was introduced, and no
  Production/CI code path was touched.
- **Out of scope:** Production deployment images, domain/HTTPS, cloud hosting, CI/CD,
  production secrets management, hot reload inside the containers, any application
  business behaviour change.
- **Dependencies:** None.
- **Acceptance criteria:** Met. `docker compose config` validates; `docker compose up
  postgres` starts only PostgreSQL (unchanged from before this task); `docker compose
  up --build` builds and starts all three containers, all reaching `healthy`; the
  frontend serves the built SPA at `/`; `/health/ready` is reachable directly on the
  api container and through the web container's proxy; a full sign-in ->
  `/api/auth/csrf` -> `/api/auth/sign-in` -> `/api/auth/me` cookie+CSRF round trip
  succeeds through the web container's origin; container logs show no startup errors;
  `docker compose stop` leaves the `construction-erp-pgdata` volume intact.

### INF-02: Root-level compose.yaml — `Completed`

- **Goal:** Let every `docker compose` command in this repository run from the
  repository root with no `-f` flag and no directory change.
- **Scope:** Moved (not duplicated) `infrastructure/docker-compose.yml` to
  `compose.yaml` at the repository root; updated its `build.context` paths
  (`../backend` -> `./backend`, `../frontend` -> `./frontend`) and its comments.
  Moved `infrastructure/.env.example` to `.env.example` at the repository root
  (Docker Compose's own convention: it loads `.env` from the project directory,
  i.e. wherever `compose.yaml` lives) and moved the local, gitignored
  `infrastructure/.env` alongside it. Updated README.md, infrastructure/README.md,
  `backend/src/ConstructionERP.Api/Dockerfile`'s comment and
  `docs/decisions/ADR-004-integration-test-database-strategy.md`'s reference to
  point at the new path. `infrastructure/README.md` remains as supporting
  documentation (service table, ports, troubleshooting); it no longer holds the
  Compose file itself.
- **Out of scope:** Any change to service definitions, healthchecks, dependency
  ordering, ports, volumes or application code — this task only relocates
  configuration.
- **Dependencies:** INF-01.
- **Acceptance criteria:** Met. `docker compose config` (run from the repository
  root, no `-f`) validates; `docker compose build`, `docker compose up -d`,
  `docker compose ps` and `docker compose down` all work from the root with no
  flag; `docker compose up postgres -d` still starts only PostgreSQL;
  `docker compose up --build` still starts and health-checks all three
  containers; the cookie+CSRF sign-in round trip through `http://localhost:8080`
  still succeeds; `construction-erp-pgdata` still persists across `stop`/`down`;
  no second Compose file remains anywhere in the repository.

---

## Package: Inventory and Material Trade

The business is a hybrid company: it also purchases and stores construction
materials, sells them to external customers, and may consume warehouse
materials in its own projects. Scope and architecture are decided in ADR-011.
Broken into independently reviewable, roughly commit-sized tasks; later tasks
depend on earlier ones in this package unless noted.

### INV-00: Scope and architecture decision — `Completed`

- **Goal:** Decide business model, module boundaries, core entities, stock
  movement principles, and finance integration for inventory and material
  sales before any code is written.
- **Scope:** Architecture decision only.
- **Out of scope:** Any implementation.
- **Dependencies:** None.
- **Acceptance criteria:** Met — see ADR-011.

### INV-01: Product, unit and warehouse domain/backend foundation — `Completed`

- **Goal:** Define the backend/domain foundation for `Product`,
  `UnitOfMeasure` and `Warehouse`: unique codes, validation, archive/restore,
  API contracts, migration and focused tests.
- **Scope:** Domain entities, EF Core migration, API contracts, unit/
  integration tests for this foundation only.
- **Out of scope:** Stock quantities, stock movements, purchasing, sales,
  project issues, pricing, barcode scanning, frontend screens, CSV/Excel
  import.
- **Dependencies:** INV-00 (ADR-011).
- **Acceptance criteria:** Met. `Product`, `UnitOfMeasure` and `Warehouse`
  entities with required unique codes, validation and archive/restore;
  migration `AddInventoryFoundation` adds their tables and seeds the default
  "Ana Depo" warehouse; CRUD + archive/restore API contracts under
  `/api/inventory/*`, authorization-protected; unit tests for entity and
  validator rules, integration tests (real PostgreSQL) for archive/restore,
  uniqueness and base-unit-of-measure reference validation.

### INV-02: Product and warehouse management UI — `Completed`

- **Goal:** Let an administrator create, edit, archive and restore products,
  units of measure and warehouses through the UI, consuming INV-01's API.
- **Scope:** Frontend list/detail/form pages for Product, UnitOfMeasure and
  Warehouse (`frontend/src/inventory/*`); a new "Envanter" sidebar group
  (`app/navigation.ts`) with three entries; routes wired in `App.tsx`.
- **Out of scope:** Stock quantities/movements, pricing, barcode scanning,
  CSV/Excel import, any backend change, Playwright coverage.
- **Dependencies:** INV-01.
- **Acceptance criteria:** Met — see `docs/ACTIVE_TASK.md`'s criteria for
  this task (list/detail/form for all three resources; search, archived
  filter and pagination; archive/restore with confirmation; the product
  base-unit selector sourced from active units of measure, with the
  currently assigned unit still shown and selectable when it is archived;
  loading/empty/error states; Vitest coverage for list rendering,
  create/edit validation, archive/restore, API error handling and the
  base-unit selection edge case — 46 new tests, full suite 341/341 passing).

### INV-03: Append-only stock movement ledger and stock summaries — `Active`

- **Goal:** Introduce the `StockMovement` ledger and derived stock-on-hand
  summaries per product/warehouse, mirroring the ADR-007 append-only pattern.
- **Scope:** Domain/backend for stock movements and derived summaries.
- **Out of scope:** Purchasing, sales, project issues, pricing (movement
  sources are stubbed/test-only in this task).
- **Dependencies:** INV-01.
- **Acceptance criteria:** To be defined at scoping time; must include the
  negative-stock policy decision flagged as a risk in ADR-011.

### INV-04: Opening stock and stock adjustment workflow

- **Goal:** Let a warehouse record an opening stock position and post
  stock-count adjustments, both as `CountAdjustment`-style movements, never a
  direct quantity overwrite.
- **Scope:** Backend + minimal UI for opening stock entry and count
  adjustment.
- **Out of scope:** Purchasing, sales, project issues.
- **Dependencies:** INV-03.
- **Acceptance criteria:** To be defined at scoping time.

### INV-05: Purchasing and goods receipt

- **Goal:** Record a purchase/goods-receipt document that posts stock-in
  movements and raises/references a supplier payable (ADR-008).
- **Scope:** Backend domain/API + UI; Finance integration for the payable.
- **Out of scope:** Legal invoice generation (external identifiers only).
- **Dependencies:** INV-03, INV-04.
- **Acceptance criteria:** To be defined at scoping time.

### INV-06: Project material issue and project return

- **Goal:** Let a project draw material from a warehouse, posting stock-out
  movements and a project cost; support returning unused material.
- **Scope:** Backend domain/API + UI; project cost integration.
- **Out of scope:** External sales.
- **Dependencies:** INV-03, INV-04.
- **Acceptance criteria:** To be defined at scoping time; must include the
  cost-valuation method decision flagged as a risk in ADR-011.

### INV-07: Material sales and finance integration

- **Goal:** Record an external sale (cash or credit) that posts stock-out
  movements and raises/references a customer receivable (ADR-009), using
  list price with manual override per line.
- **Scope:** Backend domain/API + UI; Finance integration for the
  receivable.
- **Out of scope:** Legal invoice/dispatch-note generation, campaign
  pricing engine.
- **Dependencies:** INV-03, INV-04, INV-05.
- **Acceptance criteria:** To be defined at scoping time.

### INV-08: Customer and supplier returns

- **Goal:** Support customer returns of sold material and supplier returns
  of purchased material, each as a symmetric reversal-style document with
  its Finance-side effect (receivable/payable adjustment).
- **Scope:** Backend domain/API + UI for both return types.
- **Out of scope:** Project returns (covered in INV-06).
- **Dependencies:** INV-05, INV-07.
- **Acceptance criteria:** To be defined at scoping time.

### INV-09: Warehouse transfers and stock count

- **Goal:** Support moving stock between warehouses and performing a full
  stock count that reconciles derived stock to counted stock via adjustment
  movements.
- **Scope:** Backend domain/API + UI for transfers and counts.
- **Out of scope:** None beyond this package's general scope.
- **Dependencies:** INV-03, INV-04.
- **Acceptance criteria:** To be defined at scoping time.

### INV-10: Product and opening-stock import

- **Goal:** Bulk-import products and opening stock positions via CSV/Excel,
  reusing the INV-01/INV-04 endpoints rather than bypassing them. Revisit the
  deferred Financial Opening Import (RM-02) boundary at this point, since both
  packages solve the same "bulk-load opening state" problem.
- **Scope:** Design first (contracts), then parsing/validation, then
  preview/commit endpoints and UI, following the same phased approach as the
  deferred RM-02–RM-06 package.
- **Out of scope:** None beyond this package's general scope.
- **Dependencies:** INV-01, INV-04.
- **Acceptance criteria:** To be defined at scoping time.

### INV-11: Reporting and operational dashboard

- **Goal:** Provide stock-on-hand, sales and purchase reporting for the
  Inventory module, feeding into the broader Reporting scope (RM-12).
- **Scope:** To be scoped once INV-05–INV-09 establish what data is
  available to report on.
- **Out of scope:** Official/statutory reporting.
- **Dependencies:** INV-05, INV-06, INV-07, INV-09.
- **Acceptance criteria:** To be defined at scoping time.

---

### RM-07: ChecksAndNotes module

- **Goal:** Track checks and promissory notes as MVP scope requires.
- **Scope:** Domain model, lifecycle (Draft -> Posted -> Reversed, matching the
  rest of Finance), API, UI.
- **Out of scope:** No generic repository or abstraction layer beyond what Finance
  already establishes as the pattern.
- **Dependencies:** None.
- **Acceptance criteria:** A check/note can be recorded, posted and tracked;
  covered by unit and integration tests; no mutable balance field introduced.

### RM-08: Documents module

- **Goal:** Attach and retrieve documents (e.g. invoices) with server-enforced
  access control, per MVP scope and the first-vertical-slice workflow.
- **Scope:** Upload validation, storage, authorization-gated retrieval.
- **Out of scope:** No anonymous/public access path.
- **Dependencies:** None.
- **Acceptance criteria:** Only authorized users can retrieve an attached document;
  unauthorized access is rejected server-side; covered by integration tests.

### RM-09: Audit history module

- **Goal:** Confirm or build a queryable record of security-sensitive and
  financially significant actions.
- **Scope:** First confirm what, if anything, already logs these events; then close
  any gap found.
- **Out of scope:** Changes to unrelated modules' business logic.
- **Dependencies:** None.
- **Acceptance criteria:** Sign-in, posting, reversal and settlement actions across
  implemented modules each produce a retrievable audit record.

### RM-10: Refresh `docs/testing/test-strategy.md`

- **Goal:** Bring the test-strategy document's "Current state" and "Target
  scenario" sections in line with the finance modules now implemented.
- **Scope:** Documentation only.
- **Out of scope:** Test or application code changes.
- **Dependencies:** None.
- **Acceptance criteria:** The document no longer claims the critical vertical
  scenario or business-rule coverage is unimplemented where it now is.

### RM-11: CashAndBank module-boundary decision

- **Goal:** Decide whether `FinancialAccount` (currently inside Finance) should
  split into a dedicated CashAndBank module, including account transfers (an
  MVP-scope item not yet confirmed implemented).
- **Scope:** Architecture decision first (a new ADR if a split is warranted),
  implementation second.
- **Out of scope:** No split without an approved ADR.
- **Dependencies:** None.
- **Acceptance criteria:** An ADR records the decision either way before any code
  moves.

### RM-12: Reporting and Settings modules

- **Goal:** Basic dashboard/reports and application settings, per MVP scope.
- **Scope:** To be scoped at task start, once RM-07–RM-09 establish what data is
  available to report on.
- **Out of scope:** Official/statutory reporting (explicitly excluded in MVP
  scope).
- **Dependencies:** RM-07, RM-08, RM-09.
- **Acceptance criteria:** To be defined at scoping time.
