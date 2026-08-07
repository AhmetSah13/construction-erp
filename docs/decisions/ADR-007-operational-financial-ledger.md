# ADR-007: Operational Financial Ledger

- Status: Accepted
- Date: 2026-07-30

## Context

The first Finance slice introduces project expenses with Draft → Posted → Reversed
lifecycle. Later slices will add payments, collections and cash/bank accounts. The ledger
shape chosen now must keep posted expenses immutable and still allow balances and
settlements to be derived without rewriting history (CLAUDE.md financial integrity;
assumptions A-006, A-008, A-009).

## Decision

### Expense is not payment

An expense records a cost or liability incurred. A payment records money leaving a cash or
bank account. They remain separate business concepts; posting an expense does not move cash.

### Append-only movements

Authoritative financial effect lives in `FinancialMovements`, not on Party or Project rows:

- Posting an expense appends one positive supplier-liability movement (`SignedAmount` > 0).
- Posted expenses are immutable: amount, supplier, project and description are not edited.
- Corrections use an explicit reversal: a separate reversal expense plus one equal negative
  movement (`SignedAmount` < 0) that cancels the original liability.
- Party (and later project) balances are derived by summing movements. There is no mutable
  balance column.

### Operational ledger, not general accounting

This is an operational party/project ledger for construction current accounts. It is not a
chart of accounts or double-entry general ledger. Movement kinds describe operational events
(expense liability, liability reversal, and later payment settlement).

### Future payments

Payments will append settlement movements against the same ledger. They must not rewrite
posted expense rows; remaining liability is the sum of liability, reversal and settlement
movements for that party (and optionally project).

## INV-06 project-cost position amendment

This section was approved at the INV-06 valuation decision gate. It widens the ledger
shape to represent an internal cost that has no counterparty, without weakening any
existing rule.

### 1. Why a party-free position is required

Project material issue is a real project cost with no supplier and no cash movement.
It cannot be represented as an `Expense`: `Expense` requires a non-empty
`SupplierPartyId`, and a synthetic "internal" supplier would appear in every supplier
statement, because `GetPartyStatementAsync` sums every `Payable` movement for a party
regardless of kind. Creating a synthetic supplier is explicitly rejected.

### 2. FinancialPositionType.ProjectCost

`FinancialPositionType` gains `ProjectCost`: a movement that affects a project's cost
position only.

- `ProjectId` is **required**.
- `PartyId` is **required to be null**.
- `FinancialAccountId` is **required to be null**.
- `ExpenseId` is **required to be null**.

The existing constructor rule "a payable or receivable movement must name a party" is
therefore restated as three exhaustive cases, none of which is relaxed:

| PositionType | PartyId | FinancialAccountId | ProjectId |
|---|---|---|---|
| `Payable` / `Receivable` | required | optional | optional |
| `Account` | must be null | required | optional |
| `ProjectCost` | must be null | must be null | required |

`Account` already established that a movement need not name a party (ADR-010).
`ProjectCost` extends the same idea to a position that names neither party nor account.

### 3. New movement kinds

- `ProjectMaterialIssueCost` (17) — positive; a posted project material issue charged
  the project the frozen cost of the material it consumed.
- `ProjectMaterialIssueCostReversal` (18) — negative; the issue was reversed.
- `ProjectMaterialReturnCredit` (19) — negative; unused material went back to the
  warehouse and the project's cost fell by the originally frozen amount.
- `ProjectMaterialReturnCreditReversal` (20) — positive; the return was reversed.

These carry the typed identities `ProjectMaterialIssueId` / `ProjectMaterialReturnId`.
Nothing is inferred from a document number or description.

### 4. Existing read models are unaffected by construction

This amendment is additive and cannot silently change any figure already reported:

- `GetPartyStatementAsync` filters `PartyId == party AND PositionType == Payable`. A
  `ProjectCost` movement has a null party and a different position, so it is doubly
  excluded.
- `GetFinancialAccountSummaryAsync` and `GetFinancialAccountMovementsAsync` filter by
  `FinancialAccountId`, which is null on every `ProjectCost` movement.
- `GetProjectCostSummaryAsync` filters `PositionType == Payable`. Material figures are
  added as **new** fields; `NetProjectCost` keeps its current meaning of net posted
  operational (`Manual`-sourced) supplier expense, and an explicit `TotalProjectCost`
  combines the two.

Any future query that sums movements for a project without filtering `PositionType`
would change meaning. Project-scoped queries must always state the positions they mean.

### 5. What is not changed

- Movements remain append-only and immutable; corrections remain compensating records.
- No mutable balance column is introduced on Project.
- A `ProjectCost` movement never touches cash. Material consumption is a cost event,
  not a treasury event.
- This remains an operational ledger, not a double-entry general ledger. `ProjectCost`
  is an operational cost position, not an inventory asset account.

## Consequences

### Positive

- Posted history stays intact; mistakes are corrected by compensating records.
- Balances cannot drift from an independently mutable field.
- Payments and collections can be added without changing the expense posting model.

### Negative

- Reading a balance always requires aggregating movements (indexes and projections will
  matter as volume grows).
- Callers must understand that a reversed expense still exists as a Posted counter-record
  plus a Reversed original, not as a deleted row.

## Follow-up

- Payment (and later collection) movements that settle supplier liability without mutating
  posted expenses.
- Read models for party statement and project cost built only from movements.
