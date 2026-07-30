# ADR-003: Backend Solution Layout

- Status: Accepted
- Date: 2026-07-30

## Context

ADR-001 established a modular monolith with one deployment and one PostgreSQL database.
The bootstrap task had to decide how modules map onto .NET projects, and how the layers
depend on each other, before any business code exists.

## Decision

### Four source projects

```
ConstructionERP.Domain          no project references
ConstructionERP.Application     -> Domain
ConstructionERP.Infrastructure  -> Application, Domain
ConstructionERP.Api             -> Application, Infrastructure
```

Dependencies point inward only. `Domain` has no dependency on ASP.NET Core, Entity
Framework Core or any other infrastructure concern.

### Modules are folders, not assemblies

The ten modules named in `CLAUDE.md` (Identity, Projects, Parties, Finance, CashAndBank,
ChecksAndNotes, Documents, Audit, Reporting, Settings) become **folders inside** the
existing projects, for example `Domain/Finance/` and `Infrastructure/Finance/`.

One assembly per module per layer would create roughly thirty projects before a single
module boundary has been validated in practice.

### The API references Infrastructure directly

`ConstructionERP.Api` is the composition root. It references `Infrastructure` and calls a
single `AddInfrastructure(configuration)` extension method.

A stricter Clean Architecture arrangement would keep `Api` unaware of `Infrastructure` by
introducing a plugin or registration indirection. That is exactly the kind of abstraction
`CLAUDE.md` engineering rule 8 prohibits, and it buys nothing for a single-deployment
application.

### Central package management

All NuGet versions live in `backend/Directory.Packages.props`; project files reference
packages without a version. Shared compiler settings live in `backend/Directory.Build.props`,
including `TreatWarningsAsErrors`, nullable reference types and NuGet auditing.

### Solution file format

The traditional `.sln` format is used. The .NET 10 CLI defaults to `.slnx`, so the
solution is created with `dotnet new sln --format sln`.

## Consequences

### Positive

- Module boundaries are enforceable by review and analyzers without project sprawl.
- A single version source for every package.
- Warnings cannot accumulate silently.

### Negative

- Folder boundaries are weaker than assembly boundaries and rely on discipline.
- Promoting a module to its own assembly later is a refactor, not a configuration change.

## Notes

`ConstructionERP.Domain` and `ConstructionERP.Application` intentionally contain no types
after the bootstrap. Creating placeholder entities would violate the bootstrap scope.
