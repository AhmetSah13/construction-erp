# Active Task

_This file defines exactly one next task. The backlog and later packages live only
in `docs/ROADMAP.md`._

## INV-04 / PKG-02: Stock Onboarding and Warehouse Controls

### Business outcome

Operators can establish opening stock and safely perform adjustments, warehouse
transfers and stock counts without overwriting history. Every posted change uses the
accepted ADR-011 ledger and remains reproducible from immutable movements.

### Mandatory order of work

#### 1. Settle the stock-document contract before migration generation

Amend ADR-011 or add a focused ADR that explicitly settles:

1. opening-stock cut-off, allowed historical `DocumentDate` and posting rules;
2. mandatory adjustment reason codes and evidence requirements;
3. Draft/Posted/Reversed transitions and one-level reversal behavior;
4. two-sided transfer source identity, atomicity and deterministic lock order;
5. whether stock counts freeze affected product/warehouse keys while posting;
6. full versus partial count semantics and derived variance;
7. approval behavior for large adjustments or count variances;
8. open-document archive blocking for Product and Warehouse.

Stop for human review if a choice changes ADR-011 invariants or cannot be represented
without mutable on-hand state. Generate no migration until the decisions are explicit.

#### 2. Implement the approved workflows

- Add authoritative opening-stock, adjustment, transfer and stock-count documents
  with Draft/Posted/Reversed lifecycles.
- Post ledger movements atomically through the existing stock repository. Transfers
  must create balanced out/in legs in one transaction; counts post only the variance
  between counted and derived quantity.
- Add Turkish API errors and operator UI for documents, stock ledger and on-hand
  summaries, including loading, empty, validation, conflict and retry-safe states.
- Add Inventory Playwright coverage for opening, adjustment, transfer and count
  journeys.

### Exclusions

- Purchasing, goods receipt and supplier returns
- Project material issue/return and valuation
- Sales and customer returns
- Product/opening-stock file import
- Unit conversion, mobile scanning, lots, serials and expiry

### Acceptance criteria

- No workflow writes a mutable balance or edits/deletes a posted movement.
- Posting and reversal are atomic and idempotent; PostgreSQL rejects duplicate
  authoritative sources and duplicate reversals.
- Transfers cannot partially post and use the accepted sorted lock protocol.
- Count variance equals counted quantity minus current derived stock under the
  approved concurrency policy.
- Negative stock, archived masters and open-document archive rules match ADR-011.
- All four workflows are usable in the Turkish UI and covered end to end.

### Required verification

- Domain/lifecycle unit tests.
- Real PostgreSQL atomicity, rollback, idempotency and concurrency tests.
- Transfer balance and opposite-order lock tests.
- Count reconciliation and reversal tests.
- Archive/open-document and authorization integration tests.
- Frontend lint, build and component tests.
- Playwright opening, adjustment, transfer and count journeys.
- Full backend unit/integration suites and `git diff --check`.

### Human-review stop conditions

- Opening cut-off, count freeze or large-variance approval policy remains unresolved.
- A transfer cannot be posted and reversed atomically.
- Any design introduces mutable on-hand quantity or a general-purpose movement API.
- Non-base-unit purchasing/sales requirements are pulled into this package.
- Migration drift, an applied-migration edit or an ADR-011 invariant change appears.
