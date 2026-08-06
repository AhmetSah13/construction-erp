# Active Task

_This file defines exactly one next task. The backlog and later packages live only
in `docs/ROADMAP.md`. Business rules for purchasing remain in ADR-011._

## INV-05D — Goods Receipt and Supplier Return frontend

### Objective

Ship Turkish operator UI for goods receipts and supplier returns against the
existing INV-05B/C APIs so operators can draft, post and reverse purchasing
documents without calling the API directly.

### In scope

**Routes / screens**

- `/inventory/goods-receipts` — list, `/new`, `/:id`, `/:id/edit`
- `/inventory/supplier-returns` — list, `/new`, `/:id`, `/:id/edit`
- Navigation entries and page titles under Envanter

**Goods Receipt**

- List, form and detail for Draft / Posted / Reversed
- Draft create/update; Post and Reverse actions with confirm + error display
- Supplier, warehouse, date, external references, multi-line qty/price

**Supplier Return**

- List, form and detail for Draft / Posted / Reversed
- Select a posted goods receipt; lines bind by `goodsReceiptLineId` with
  quantity-only input (product/price inherited)
- Draft create/update; Post and Reverse actions with confirm + error display

**Money, remaining qty and settlement**

- Use authoritative remaining-returnable quantities from the API (prefer goods-
  receipt line remaining fields when creating a return)
- Posted credited totals must come from the server response (`LineTotal` /
  `TotalAmount` after post). Do not recompute posted credit as qty × unit price
- When a receipt has `ExpenseId`, show settlement summary: expense amount, posted
  payments, supplier-return credit and remaining amount
  (`GET /api/expenses/{id}/settlement-summary`)

**Implementation constraints**

- Reuse the existing design system, stock-document page shape, expense
  ConfirmDialog pattern and TanStack Query / `api/http` conventions
- No new shared abstractions unless an existing pattern genuinely cannot support
  the screen
- No backend redesign unless a confirmed API blocker is found while building the UI
- Do not implement transfers, stock counts, project issue, sales or import
- Do not commit or push; stop for human review when the package is complete

### Acceptance criteria

- Operators can complete goods-receipt and supplier-return Draft → Post → Reverse
  in Turkish UI with loading, empty, validation, conflict and retry-safe states
- Remaining returnable quantity comes from the API; over-return is prevented in UX
  and still enforced by the server
- Posted credit amounts displayed match server totals, not client recalculation
- Settlement summary on a posted receipt’s expense shows expense, payments, return
  credit and remaining
- Navigation and routes are wired; visual patterns match existing Inventory/Finance
  screens

### Required verification (order)

1. Focused Vitest for list/form/detail behaviour (status gates, remaining qty,
   credit display, settlement summary rendering)
2. Frontend lint and TypeScript/Vite build
3. One critical Playwright journey: post a goods receipt → partial supplier return
   → assert statuses, stock effect (via UI/detail) and settlement/remaining credit
4. Affected backend suites only if an API change was required (otherwise rely on
   existing INV-05B/C coverage)
5. `git diff --check`

### Exclusions

- Backend workflow redesign, new migrations, tax/PO/lot-serial scope
- Warehouse transfers and stock-count sessions (deferred per ADR-011)
- Commit, push or merge by the implementation agent

### Human-review stop conditions

- Confirmed API contract blocker that cannot be worked around in the UI
- Scope expands into INV-06/07 or deferred warehouse operations
- Agent attempts to commit or push without explicit user approval
