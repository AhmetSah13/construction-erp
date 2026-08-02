# Active Task

_Defines only the next task. Do not add a backlog here — that lives in
`docs/ROADMAP.md`._

## INV-02: Product and Warehouse Management UI

### Goal

Let an administrator create, edit, archive and restore products, units of
measure and warehouses through the UI, consuming the INV-01 backend
(`/api/inventory/products`, `/api/inventory/units-of-measure`,
`/api/inventory/warehouses`). This task's deliverable is frontend screens
only; the backend it consumes already exists and is not part of this task.

### Must cover

1. **Product list/detail/form.** List with search and archived-filter, a
   create/edit form (code, name, base unit of measure, optional barcode),
   and archive/restore actions. Follow the existing list/detail/form pattern
   already established for Projects and Parties.
2. **Warehouse list/detail/form.** Same shape as Product, without the base
   unit reference.
3. **Unit of measure list/detail/form.** Same shape as Warehouse. Needed so a
   Product form has units of measure to select from.
4. **Server-side authorization is still authoritative.** The UI hides
   actions a user's role cannot perform, but this is a convenience only —
   the backend policies (`Inventory.Products.*`, `Inventory.UnitsOfMeasure.*`,
   `Inventory.Warehouses.*`) already enforce it (CLAUDE.md "Security").
5. **Frontend tests.** Vitest component coverage for the list/form
   interactions, consistent with existing frontend test coverage depth for
   Projects/Parties.

### Explicitly out of scope for this task

- Any backend change (INV-01's contracts, validation and migration are
  already complete and merged).
- Stock quantities or stock movements (INV-03).
- Purchasing, sales, project issues, pricing (INV-05/06/07).
- Barcode scanning workflow (the barcode field is a plain text input here).
- CSV/Excel import (INV-10).
- End-to-end (Playwright) coverage — add only if a task later requires it;
  not required for this UI-only task unless existing convention says
  otherwise for a new module's first screens.

### Relevant context

- `docs/decisions/ADR-011-inventory-and-material-sales.md` — the entity and
  scope decisions this UI surfaces.
- The INV-01 backend contracts: `ProductResponse`/`ProductWriteRequest`,
  `UnitOfMeasureResponse`/`UnitOfMeasureWriteRequest`,
  `WarehouseResponse`/`WarehouseWriteRequest` in
  `backend/src/ConstructionERP.Application/Inventory/*Contracts.cs`, and the
  endpoints in `backend/src/ConstructionERP.Api/Inventory/*Endpoints.cs`.
- Follow existing frontend conventions for Projects/Parties (list, detail,
  form, archive/restore actions, shared UI design system) — inspect the
  equivalent existing frontend module before writing new screens, rather than
  designing a new pattern from scratch.

### Out of scope (process)

- Do not read backend implementation beyond the contracts/endpoints listed
  above; the backend is already built and this task does not change it.

### Acceptance criteria

- An administrator can create, edit, archive and restore a product, a unit
  of measure and a warehouse through the UI.
- A product's base-unit selector is populated from the units-of-measure
  endpoint and shows a clear error when the backend rejects an archived or
  unknown unit.
- Archived records are hidden from the default list and can be revealed via
  an "include archived" toggle, matching the backend's `includeArchived`
  query parameter.
- Frontend component tests cover the list/form interactions for all three
  screens.
- No backend code, stock movement, purchasing, sales, pricing or import code
  is added by this task.
