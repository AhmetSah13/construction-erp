# Active Task

_This file defines exactly one next task. The backlog and later packages live only
in `docs/ROADMAP.md`. Costing and inventory invariants remain in ADR-011 / ADR-007._

## PKG-07 / PILOT-01 — Pilot hardening and customer UAT

### Prerequisites (complete)

- PKG-01 through PKG-06 are complete: inventory integrity/ledger, stock onboarding,
  purchasing, project material issue/return, material sales/customer returns, and
  product/opening-stock import (INV-08).

### Objective

Real operators can use the completed flows safely in a supervised pilot, with
understandable permissions, auditability and support data.

### Scope

**In scope**

- User provisioning and deactivation, roles/permission matrix and UI
- Server policy consistency (no business endpoint relies on Administrator-only as the
  final permission model)
- Append-only audit trail for authentication and all sensitive/financial/stock posting
  and reversal actions
- Pilot dashboard and stock/purchase/sales/project reports
- Turkish error consistency and accessibility-critical fixes
- Inventory and cross-module E2E; Playwright CI smoke suite
- Documentation cleanup including stale README/testing docs
- Customer UAT and migration rehearsal

**Out of scope**

- Production hosting
- Legal accounting reports
- Email invitation until mail transport is approved
- Broad visual redesign

### Mandatory rules

- Settle the PKG-07 decision gates before permission-model or audit-schema
  generation: human-approved permission matrix and segregation of duties; audit
  retention/redaction/export policy; pilot success metrics, customer dataset, support
  ownership and go/no-go criteria.
- Do not edit an applied migration.
- Implement and verify; do **not** commit or push. Commit boundaries are handled
  separately after verification.

### Acceptance criteria

- No business endpoint relies on Administrator-only as the final permission model
- UI reflects but does not replace server authorization
- Sensitive actions produce immutable actor/time/action/entity/correlation records
  without secrets
- Dashboards reconcile to ledgers
- Selected Playwright smoke tests run in CI
- A clean staging migration and representative import rehearsal succeeds
- UAT findings are triaged with all P0/P1 and pilot-blocking P2 items resolved

### Required verification (order)

1. Decision-gate / contract clarity (stop for human review if unresolved)
2. Permission policy matrix integration tests
3. Audit immutability and sensitive-data tests
4. Report reconciliation tests
5. Full backend/frontend suites
6. Playwright finance, inventory, purchase, project, sales, import and permission
   journeys; migration rehearsal evidence
7. `git diff --check`

### Human-review stop conditions

- Permission matrix or segregation-of-duties model not yet approved
- Audit retention/redaction/export policy undecided
- Pilot go/no-go criteria undecided
- Migration rehearsal fails against a representative dataset
