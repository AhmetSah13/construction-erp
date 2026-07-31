# ADR-010: Financial Opening Entries

- Status: Accepted
- Date: 2026-07-31

## Context

A company adopting Construction ERP already has financial positions: amounts owed to
suppliers and subcontractors, amounts owed by customers, and cash or bank account balances.
Those positions have to exist in the system before day-to-day operation makes sense.

The obvious shortcut — writing an opening balance into a column on Party, Project or
FinancialAccount — is exactly what ADR-007 forbids. There is no mutable balance column, and
introducing one for onboarding would create a second source of truth that the movement ledger
could drift away from.

This is financial onboarding, not statutory accounting. Tax invoices, VAT, a chart of
accounts, general-ledger journals, debit/credit tables, bank synchronisation and account
reconciliation are all deliberately out of scope.

## Decision

### Opening balances are explicit ledger entries

A `FinancialOpeningEntry` is an aggregate in its own right, with an `OpeningNumber`, a type, a
target, a date, a description, an exact decimal amount and a currency. Posting one appends
exactly one authoritative `FinancialMovement`. Balances stay derived from movements.

### No mutable balance columns

Party, Project and FinancialAccount gain no balance or opening-balance column. Every opening
position is read back by summing movements, the same way every other position is.

### The three opening positions are separate concepts

- `SupplierPayable` — a party opening, requiring a party with the Supplier or Subcontractor
  role, no financial account, a positive amount, and an optional project.
- `CustomerReceivable` — a party opening, requiring a party with the Customer role, no
  financial account, a positive amount, and an optional project.
- `FinancialAccountBalance` — an account opening, requiring an active financial account whose
  currency matches, no party and no project, and a non-zero **signed** amount, because a bank
  account may begin overdrawn or in a negative operational position.

They are not interchangeable and are never summed together.

### Account positions are classified explicitly

`FinancialPositionType` gains an `Account` member. Supplier movements remain `Payable`,
customer movements remain `Receivable`, and account-only opening movements are `Account`. The
supplier and customer statements already select on `Payable` and `Receivable`, so an
account-only opening can never appear in a party statement.

A supplier payment and a customer collection still touch an account while settling a party
position, so they keep their `Payable`/`Receivable` classification. Account totals are selected
by `FinancialAccountId`, never by position type.

Because an account opening has no party at all, `FinancialMovement.PartyId` became nullable.
Two database check constraints keep that from weakening anything:

- `CK_FinancialMovements_PositionType_MatchesKind` — the account-opening kinds and the
  `Account` position imply each other, in both directions.
- `CK_FinancialMovements_PartyId_MatchesPositionType` — a party position has a party, and an
  account position does not.

`PositionType` has no database default, so a future code path that forgets to set it fails
loudly instead of silently classifying an account opening as a party position.

### Lifecycle: Draft → Posted → Reversed

A draft may be updated and has no financial effect. Posting is what creates the effect. Posted
entries are immutable and are never hard-deleted; there is no DELETE endpoint, and the
restrictive foreign key from `FinancialMovements` refuses a hard delete at the database level
too.

### Corrections use explicit reversal and replacement

Reversing marks the original `Reversed`, creates a separate immutable counter-record and
appends exactly one equal and opposite movement. A draft cannot be reversed, a counter-record
cannot itself be reversed, and an entry can be reversed only once — enforced in the service,
under a `SELECT … FOR UPDATE` row lock in the repository, and by a filtered unique index on
`ReversalOfOpeningEntryId`.

The counter-record keeps the original signed amount, exactly as expense, payment, receivable
and collection reversals do. The opposite effect lives in the reversal movement, not in a
negated amount on the record.

Each opening-entry row carries exactly one movement: the posting movement references the entry,
the reversal movement references the counter-record. A filtered unique index on
`FinancialMovements.FinancialOpeningEntryId` makes a duplicate posting or reversal effect
impossible even under a race.

### One active account opening per account and currency

A financial account may hold at most one active posted opening balance per currency. "Active"
means posted, not reversed and not itself a counter-record; drafts never count. Correcting an
account opening is therefore reverse-then-post-a-replacement.

This is protected twice: the service checks it, and the repository re-checks it inside the
posting transaction after locking the `FinancialAccounts` row, so concurrent posters serialize.
The filtered unique index `IX_FinancialOpeningEntries_ActiveAccountOpening` is the backstop, and
a unique violation is translated into a plain 409 that never exposes a constraint name.

### Account balances are application-derived, not bank-reconciled

The financial-account summary gains `OpeningBalanceAmount` and `DerivedSystemBalance`:

```
DerivedSystemBalance = OpeningBalanceAmount
                     + TotalInflow  − TotalReversedInflow
                     − TotalOutflow + TotalReversedOutflow
```

`NetMovementAmount` keeps its established meaning — operational inflow and outflow only,
excluding openings — so existing clients are not silently redefined.

`DerivedSystemBalance` is **not** a bank-confirmed balance, a reconciled balance or an official
bank balance. It is what the records entered into this application add up to.

### Opening supplier debt is not automatically project cost

A debt the company already owed is not a new project expense. Opening payable movements are
excluded from `PostedExpenseAmount`, `NetProjectCost`, `PostedExpenseCount` and the monthly
breakdown. The project cost summary instead reports:

- `OpeningSupplierPayableAmount`
- `OutstandingSupplierPosition` = opening payable + net project cost − supplier payments

### Opening customer receivable is not automatically statutory revenue

Likewise, opening receivable movements are excluded from `PostedReceivableAmount`,
`NetReceivableAmount`, `OutstandingAmount` and `ReceivableCount`. The project revenue summary
instead reports:

- `OpeningCustomerReceivableAmount`
- `OutstandingCustomerPosition` = opening receivable + net receivable − collections

The party statements are a different matter: they are current-account views, so an opening does
raise the supplier and customer balances there, contributes to `OpeningBalance` when dated
before the requested period, respects project filtering, and stays visible for archived parties
and projects.

### Opening positions are settled through the existing payment and collection workflows

A supplier opening payable is settled by an ordinary `SupplierPayment`; a customer opening
receivable is settled by an ordinary `CustomerCollection`. No parallel payment or collection
entity exists — money leaving a bank account is the same event whether it pays an invoice the
company entered last week or a debt it already carried at onboarding.

Each settlement therefore targets **exactly one** source, held as an explicit nullable
authoritative identifier:

- `SupplierPayment`: `ExpenseId` **or** `SupplierOpeningEntryId`
- `CustomerCollection`: `CustomerReceivableId` **or** `CustomerOpeningEntryId`

The rule is enforced in the aggregate, in the request validator, and by the
`CK_SupplierPayments_ExactlyOneTarget` and `CK_CustomerCollections_ExactlyOneTarget` check
constraints. The target is never inferred from a reference-number prefix.

Settlements re-use the existing movement kinds — `SupplierPaymentSettlement`,
`CustomerCollectionSettlement` and their reversals — and carry the opening entry as
`FinancialOpeningEntryId` alongside the payment or collection identifier, the account, the
party and the project. The original opening movement is never rewritten.

### Settlement rules mirror expense and receivable settlement

The target opening entry must be posted, not reversed, of the matching type, for the matching
party, and in the matching currency; the financial account must be active. Partial and multiple
settlements are supported, and the total of posted non-reversal settlements may not exceed the
opening amount. Reversing a settlement restores the outstanding position.

Outstanding is always derived — `opening amount − Σ(posted, non-reversal settlements)` — and is
served by `GET /api/financial-opening-entries/{id}/settlement-summary`. There is no mutable
`RemainingAmount`, `IsPaid` or balance column anywhere.

Posting a settlement locks the target `FinancialOpeningEntries` row with `SELECT … FOR UPDATE`
and re-checks outstanding under that lock, so concurrent settlements cannot together exceed the
opening amount.

### An opening with active settlements cannot be reversed

Reversing an opening that is already partly settled would leave those payments or collections
pointing at a position that no longer exists, so the reverse endpoint returns `409 Conflict`
while active posted settlements remain, and nothing partial is written — no counter-entry, no
reversal movement, no lifecycle change. Draft settlements have no financial effect and never
block. Once every related payment or collection is reversed, the opening reverses normally.

Opening reversal takes the same row lock the settlement posters take, so a settlement can never
post while the opening it settles is being reversed.

### Account balance openings are not settlement targets

Only `SupplierPayable` and `CustomerReceivable` openings can be settled. A
`FinancialAccountBalance` opening is a cash position, not something owed to or by anyone;
attempting to pay or collect it, or to read its settlement summary, is refused with a
validation problem rather than answered with zeroes that would imply otherwise.

### Settlement reduces outstanding position, never cost or revenue

`NetProjectCost` and `NetReceivableAmount` remain untouched by any settlement, and the
established `SupplierPaymentAmount` and `CollectedAmount` keep counting only expense payments
and receivable collections. Opening settlement is reported under its own names —
`OpeningSupplierPayableSettledAmount` and `OpeningCustomerReceivableCollectedAmount` — and
feeds the outstanding positions:

```
OutstandingSupplierPosition  = OpeningSupplierPayableAmount − OpeningSupplierPayableSettledAmount
                             + NetProjectCost − SupplierPaymentAmount

OutstandingCustomerPosition  = OpeningCustomerReceivableAmount
                             − OpeningCustomerReceivableCollectedAmount
                             + NetReceivableAmount − CollectedAmount
```

### CSV and Excel import is deliberately deferred

Onboarding a real company means loading many opening balances at once, but bulk import is a
separate concern with its own failure modes (file validation, partial success, mapping,
preview, idempotency). This package delivers the authoritative backend model and API. Import
belongs to the frontend/import package and will be built on these endpoints rather than
bypassing them.

## Consequences

### Positive

- Onboarding cannot corrupt the ledger, because it uses the same append-only mechanism as every
  other financial event.
- An account that starts overdrawn is representable without a special case.
- Cost and revenue reporting keep their meaning; opening positions are reported honestly under
  their own names.
- Correcting an opening leaves a full audit trail rather than overwriting history.

### Negative

- Fixing a wrong opening is two operations (reverse, then post a replacement), not an edit.
- Every position figure now aggregates one more class of movement.
- `FinancialMovement.PartyId` is nullable at the column level, so the check constraints — not
  the column type — are what guarantee a party position always names its party.

## Follow-up

- CSV/Excel import of opening balances, built on these endpoints.
- A frontend onboarding surface for creating, reviewing, posting, settling and reversing
  openings.
- Settling several opening positions with one payment (batch settlement) is not supported: a
  payment has exactly one target. If operators need it, it wants its own decision rather than a
  relaxation of the exactly-one-target rule.
