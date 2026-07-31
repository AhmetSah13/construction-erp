# Active Task

_Defines only the next task. Do not add a backlog here — that lives in
`docs/ROADMAP.md`._

## RM-02: Financial Opening Import — design and contracts

### Goal

Define the data model and rules for bulk CSV/Excel import of opening balances,
before any upload handling, parsing implementation, persistence or UI exists. This
task's deliverable is a design: contract types (and/or a written specification),
not a working import feature.

### Must cover

1. **Supported CSV template.** Column set and header names for each opening type
   (`SupplierPayable`, `CustomerReceivable`, `FinancialAccountBalance` per
   ADR-010) — one unified template with a type column, or one template per type.
   State which, and why.
2. **Row model.** The parsed representation of one row, mapped onto the existing
   `FinancialOpeningEntry` aggregate and its three position types.
3. **Validation rules.** Mirror the rules `FinancialOpeningEntryWriteRequestValidator`
   already enforces for single-entry creation (party role, party/account
   existence and active status, currency match, sign rules per type, project
   optionality) so a bulk-imported entry is never held to a looser standard than a
   manually created one.
4. **Duplicate handling.** How a re-imported or repeated row is detected and what
   happens to it (rejected, skipped, or flagged for review) — `OpeningNumber` is
   assigned by the system, so this needs an explicit dedupe key, not an assumed
   one.
5. **All-or-nothing vs. partial-success decision.** Whether committing an import
   posts every valid row and reports the rest as skipped, or refuses the whole
   file if any row fails. Record the decision and its reasoning; if it changes an
   invariant or the data model, write it up as a new ADR rather than only in code
   comments.
6. **Preview result contract.** The shape returned before commit: total rows,
   valid rows ready to post, invalid rows with reasons, duplicates flagged —
   enough for a future UI to render a review screen without a second contract
   change.
7. **Error reporting format.** A consistent per-row error shape (row number,
   field/column, message, machine-readable code) reused by both the preview
   contract and any commit-time failure reporting.

### Relevant files to inspect

- `docs/decisions/ADR-010-financial-opening-entries.md` — authoritative model and
  invariants the import must not weaken.
- `backend/src/ConstructionERP.Application/Finance/FinancialOpeningEntryContracts.cs`
  — existing request/response shapes to stay consistent with.
- `backend/src/ConstructionERP.Application/Finance/FinancialOpeningEntryWriteRequestValidator.cs`
  — existing validation rules to mirror.
- `backend/src/ConstructionERP.Domain/Finance/FinancialOpeningEntry.cs`,
  `FinancialOpeningEntryType.cs` — the aggregate and type enum the row model must
  map onto.
- `frontend/src/finance/openingEntryCopy.ts` — established Turkish copy/wording,
  for consistent error and confirmation messages.
- `docs/product/glossary.md` — shared terminology.

Do not read beyond these unless a direct dependency is discovered while working.

### Out of scope

- File upload handling (multipart, storage, size limits).
- CSV/Excel parsing implementation.
- Any database write or new endpoint.
- Any UI screen.
- Batch settlement (already excluded by ADR-010's follow-up notes).

### Acceptance criteria

- Each of the seven items above is answered concretely, not left open.
- The row model and validation rules are traceable to specific existing
  `FinancialOpeningEntry` rules — no new business rule is invented without calling
  it out explicitly.
- If any decision changes a data-model invariant, it is written up as a new ADR;
  otherwise the design lives as contract types/doc comments in the Application
  layer, consistent with how `FinancialOpeningEntryContracts.cs` is structured.
- No upload, parsing, persistence or UI code is added by this task.
