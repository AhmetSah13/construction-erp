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
