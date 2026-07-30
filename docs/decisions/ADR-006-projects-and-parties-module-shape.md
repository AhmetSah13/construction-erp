# ADR-006: Projects and Parties Module Shape

- Status: Accepted
- Date: 2026-07-30

## Context

Projects and Parties are the first business modules. They set the pattern every later
module (Finance, CashAndBank, Documents, …) will copy, so the decisions here are about the
shape of a module, not only about these two aggregates.

## Decision

### Layer ownership

| Layer | Owns |
|---|---|
| `Domain` | `Project`, `Party`, `PartyRoleAssignment`, the enums, and the invariants. No EF Core, ASP.NET Core or Identity reference. |
| `Application` | Request/response contracts, FluentValidation validators, `IProjectRepository` / `IPartyRepository`, `ProjectService` / `PartyService`, `Permissions`. |
| `Infrastructure` | Entity configurations, the migration, and the two repository implementations. |
| `Api` | Endpoints, permission policies, the validation filter, and the problem-details mapping. |

Entities have private constructors and private setters; state changes go through named
methods (`Create`, `Update`, `Archive`, `Restore`) that enforce the invariants.
`TimeProvider` is injected rather than reading `DateTime.UtcNow` inside the domain, so
timestamps are assertable.

### One write contract per aggregate

`PUT` replaces a record in full, so `POST` and `PUT` share one request type
(`ProjectWriteRequest`, `PartyWriteRequest`) and one validator. Two identical types would
only create a second place for a rule to be forgotten.

### Specific repositories, no unit of work

Each repository exposes only the queries its use cases need, plus `SaveChangesAsync`. There
is no generic repository (rule 7) and no separate `IUnitOfWork`: a single aggregate is
written per request, so a second abstraction would carry no weight. When a use case first
needs to write two aggregates atomically, that is the moment to introduce one.

Read methods that only feed a response return the response shape, so a list page is one SQL
statement and a project's customer name is resolved by a correlated subquery rather than by
a query per row.

### Outcomes are returned, not thrown

`OperationResult<T>` carries `Validation` / `NotFound` / `Conflict`. `Api` maps those to
400 / 404 / 409 in exactly one place, so every endpoint answers the same way. Domain
exceptions remain a safety net and are mapped by `BusinessExceptionHandler`; reaching it
means a rule was not mirrored by the layers in front of the entity.

### Archiving and restore

No `DELETE` endpoint exists on either module, and the foreign key from `Projects` to
`Parties` is `ON DELETE RESTRICT`. Soft archive is the substitute for deletion:

- Archive is soft and explicit (`POST …/archive`); the row stays, with `IsArchived = true`.
- Archived records cannot be modified directly (`Update` / a second archive return
  Conflict; the domain refuses the same changes).
- Restoration uses dedicated restore endpoints (`POST …/restore`) and the matching
  `Restore` domain methods and `Projects.Restore` / `Parties.Restore` permissions.
- Restoring an already active record returns Conflict.
- No database schema change was required: restore flips the existing `IsArchived` flag.

### Case-insensitive project code

`Project.NormalizedCode` (upper-cased) carries a unique index, which is the same technique
ASP.NET Core Identity uses for user names. This keeps uniqueness enforceable by a plain
B-tree index and by the model, rather than by a raw expression index the model snapshot does
not know about. The service still checks the code first so the caller gets 409 with a useful
message; the index is what makes two concurrent requests safe.

### Roles are rows

A party's roles live in `PartyRoles` with a composite primary key of
(`PartyId`, `Role`). Duplicates are impossible in the database as well as in the entity, and
"every supplier" is an indexed join rather than a scan of a delimited column.

### Permissions, not roles, at the endpoint

Endpoints require a named policy (`Projects.Read`, `Parties.Archive`, …). Every policy is
currently satisfied by the Administrator role. Introducing narrower roles later changes the
policy registration and no endpoint.

### Enums travel as names

JSON uses `JsonStringEnumConverter`, and both `Status` and `Kind` are stored as text.
Reordering an enum member cannot silently change the meaning of stored data.

## Consequences

### Positive

- The business core is testable without a database, a host or a request.
- Constraints are enforced twice: by the entity, and by PostgreSQL.
- The list endpoints have one query each, whatever the page size.

### Negative

- The validator and the entity state some rules twice, by design; they must be changed
  together.
- `NormalizedCode` is a second column to keep in sync, done in one place in the entity.

## Follow-up

- Narrower roles once more than one kind of user exists.
- `Respawn` now resets the business tables between integration tests, closing the follow-up
  recorded in ADR-004.
