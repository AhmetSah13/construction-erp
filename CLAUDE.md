# CLAUDE.md

## Project

Construction ERP is a web-based construction company management system.

The initial product focuses on:

- Projects and construction sites
- Parties and current accounts
- Income and expenses
- Collections and payments
- Cash and bank accounts
- Checks and promissory notes
- Documents
- Audit history
- Project-based financial reporting

## Approved Technology Stack

- Backend: ASP.NET Core Web API
- Language: C#
- Runtime: .NET 10
- ORM: Entity Framework Core
- Database: PostgreSQL
- PostgreSQL provider: Npgsql
- Frontend: React, TypeScript and Vite
- Backend tests: xUnit
- Frontend tests: Vitest
- End-to-end tests: Playwright
- Local infrastructure: Docker Compose
- Production target: Ubuntu VPS, Docker and Nginx
- API documentation: OpenAPI

Do not change the approved stack without an explicit architecture decision.

## Architecture

The system is a modular monolith.

The initial modules are:

- Identity
- Projects
- Parties
- Finance
- CashAndBank
- ChecksAndNotes
- Documents
- Audit
- Reporting
- Settings

Do not introduce microservices.

Do not introduce distributed messaging infrastructure unless a verified requirement
makes it necessary.

Do not add Redis unless a concrete use case has been approved.

## Engineering Rules

1. Inspect the repository before making changes.
2. Explain the existing state before implementation.
3. Create a small, explicit implementation plan.
4. Stay inside the requested task scope.
5. Do not make speculative changes.
6. Do not silently refactor unrelated code.
7. Do not introduce generic repositories.
8. Do not create unnecessary interfaces or abstraction layers.
9. Do not introduce CQRS, MediatR or event buses without approval.
10. Enable nullable reference types.
11. Treat compiler warnings seriously.
12. Use async APIs where appropriate.
13. Never store secrets or real customer data in the repository.
14. Never use float or double for monetary amounts.
15. Use decimal for monetary calculations.
16. Do not hard-delete posted financial records.
17. Posted financial records must be corrected through explicit reversal operations.
18. Critical financial operations must be atomic.
19. Do not edit previously applied migrations.
20. Do not run destructive database commands.
21. Do not hide, skip or weaken failing tests.
22. Do not modify deployment files outside the requested scope.
23. Add or update tests for every business rule.
24. Report every changed file and every executed command.
25. Stop after completing the requested task.

## Financial Integrity

The application distinguishes:

- Income from collection
- Expense from payment
- Liability from cash movement
- Draft records from posted records

Balances must be derived from authoritative financial movements. Do not maintain
independent mutable balance fields unless their consistency strategy has been
explicitly approved and documented.

Financial records will use a lifecycle similar to:

Draft -> Posted -> Reversed

Posted transactions must not be edited in a way that changes their financial effect.

## Security

- Authorization must be enforced on the server.
- Hiding frontend buttons is not authorization.
- Use policy-based authorization for business permissions.
- Protect all non-public API endpoints.
- Use secure cookie-based authentication unless another model is approved.
- Record security-sensitive and financially significant actions.
- Uploaded files must be validated and protected from unauthorized access.

## Testing

The critical vertical scenario is:

1. An administrator signs in.
2. A project is created.
3. A supplier party is created.
4. A project expense of 100,000 TRY is posted.
5. A payment of 40,000 TRY is recorded.
6. The supplier statement shows 60,000 TRY remaining liability.
7. The project cost shows 100,000 TRY.
8. The attached invoice can be accessed by an authorized user.
9. All significant actions appear in the audit history.

This scenario must eventually be protected by integration and end-to-end tests.

## Required Final Report

At the end of every task, report:

1. Repository state before the change
2. Implementation plan
3. Files changed
4. Commands executed
5. Build, test and lint results
6. Architecture decisions made
7. Known risks or unresolved issues
8. Exact recommended next task

Do not begin the next task automatically.
