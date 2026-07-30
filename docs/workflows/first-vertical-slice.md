# First Vertical Slice

## Goal

Prove the financial foundation through one complete business workflow instead of
creating many disconnected CRUD screens.

## Scenario

1. An administrator signs in.
2. The administrator creates a project.
3. The administrator creates a supplier party.
4. A 100,000 TRY project expense is entered.
5. An invoice document is attached.
6. The expense is posted.
7. A 40,000 TRY bank payment is recorded for the supplier.
8. The supplier statement shows 60,000 TRY remaining liability.
9. The project cost summary shows 100,000 TRY.
10. Authorized users can access the invoice.
11. Significant operations appear in the audit history.

## Acceptance Principles

- The expense and payment are separate records.
- The payment does not reduce the historical project cost.
- All financial changes are performed atomically.
- Monetary values use exact decimal arithmetic.
- Posted transactions cannot be silently edited or deleted.
- Unauthorized users cannot access the project, party, document or financial data.
- Integration tests validate the authoritative balances.
