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

## Package: Financial Opening Import (CSV/Excel)

Bulk-loading opening balances instead of one-by-one entry, built on the RM-01
endpoints rather than bypassing them. Broken into independently reviewable tasks;
later tasks depend on earlier ones in this package.

### RM-02: Import package design and contracts — `Active`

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
