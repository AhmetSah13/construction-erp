# ADR-009: Customer Receivables and Collections

- Status: Accepted
- Date: 2026-07-30

## Context

Construction ERP needs to track amounts due from customers and cash collected against them.
This operational finance record is not a tax invoice. It must support partial collection,
preserve an auditable history, and coexist with the supplier payable ledger without changing
the meaning of existing supplier balances.

## Decision

### Receivables and collections are separate aggregates

A customer receivable records an amount owed by a customer, optionally for a project. A
customer collection records money received into a financial account against one posted
receivable. Both use Draft, Posted, and Reversed lifecycles. Posted records are immutable.

### Movements identify their financial position

Every financial movement is classified as `Payable` or `Receivable`. Existing supplier
movements are `Payable`; customer receivable and collection movements are `Receivable`.
This prevents supplier and customer statement calculations from relying on ambiguous signs.

Posting appends movements as follows:

- receivable: positive receivable position;
- receivable reversal: equal negative position;
- collection: negative receivable position and a financial-account inflow;
- collection reversal: equal positive receivable position and reversed inflow.

Balances and summaries are derived from movements. No mutable paid or balance column is kept.

### Partial collection and concurrency

Several collections may settle a receivable. A post is rejected if posted, non-reversal
collections would exceed its amount. Posting locks the receivable row with `SELECT FOR UPDATE`
and recomputes the settled total in the same transaction that appends the collection movement.

### Reversal is append-only

Reversal marks the original record Reversed and creates a posted counter-record plus an
opposite movement. A receivable cannot be reversed while an active posted collection exists;
operators must reverse those collections first.

### Historical reporting survives archival

Customer statements and project revenue summaries read the ledger and continue to include
archived parties and projects. New writes still require active customer, project, and account
references.

## Consequences

- Receivable, collection, and cash history remains traceable and internally consistent.
- Partial and concurrent collection cannot silently over-settle a receivable.
- Existing supplier payable reports retain their established semantics.
- Reversal workflows require explicit counter-records and additional aggregation queries.
