# ADR-008: Supplier Payments and Settlement

- Status: Accepted
- Date: 2026-07-30

## Context

Expenses record supplier liability (ADR-007). Cash leaving a cash or bank account is a
separate event. Settlement must reduce outstanding liability without mutating posted expense
rows, support partial payments, and keep concurrent posts from overpaying. Expense reversal
must not leave orphan settlement history or invent a net credit against a still-active
payment.

## Decision

### Expenses and payments remain separate

An expense is the cost/liability incurred. A supplier payment is money paid from a financial
account against that expense. Posting an expense does not move cash; posting a payment does
not rewrite the expense amount, supplier, project or description.

### Partial payments are supported

Multiple payments may settle one posted expense until the sum of posted, non-reversal payment
amounts equals the expense amount. Creating or posting a payment that would exceed remaining
outstanding is refused.

### Outstanding amount is derived

Remaining liability is:

`expense.Amount − Σ(posted, non-reversal payment amounts for that expense)`

There is no independently mutable “paid” or “balance” column on the expense.

### SELECT FOR UPDATE protects against concurrent overpayment

Payment posting locks the related expense row (`SELECT … FOR UPDATE`) in the same transaction
that inserts the payment settlement movement, so two concurrent posts cannot both succeed
when together they would overpay.

### Payment posting and reversal append movements

- Posting a payment appends a supplier-payment settlement movement (reduces liability).
- Reversing a payment appends an equal opposite settlement-reversal movement and creates a
  posted reversal payment counter-record.
- History is append-only; posted payments are not edited in place.

### Active posted payments block expense reversal

A posted expense cannot be reversed while it has one or more posted, non-reversed supplier
payments. The reverse endpoint returns `409 Conflict` and instructs the caller to reverse
those payments first. Draft payments have no financial effect and do not block expense
reversal. After every active posted payment is reversed, the expense may be reversed
normally (original → Reversed, plus liability-reversal movement).

## Consequences

### Positive

- Liability, cash movement and settlement stay distinct and auditable.
- Partial settlement is natural; outstanding always matches the ledger.
- Concurrent posts cannot silently overpay.
- Expense reversal cannot erase or contradict active payment history.

### Negative

- Operators must reverse payments before reversing a paid (or partially paid) expense.
- Outstanding and settlement reads require aggregation (and, for posts, row locking).

## Follow-up

- Party statement and project cost read models from movements.
- Collections (customer side) using the same settlement patterns.
