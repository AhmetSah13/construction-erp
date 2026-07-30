# ADR-002: PostgreSQL

- Status: Accepted
- Date: 2026-07-30

## Context

The application requires a reliable relational database for projects, parties,
financial movements, documents and audit records.

The production target is an Ubuntu VPS using Docker.

## Decision

PostgreSQL will be used with Entity Framework Core through Npgsql.

## Reasons

- Strong relational and transactional guarantees
- No commercial production licence cost
- Good Linux and Docker support
- Mature backup and restoration tooling
- Exact numeric types for monetary values
- Strong indexing and constraint capabilities
- Mature Entity Framework Core provider

## Consequences

- Database-specific behavior must be tested with PostgreSQL rather than an
  in-memory substitute.
- Production backup and restoration procedures will use PostgreSQL tooling.
- Raw SQL, when unavoidable, must use PostgreSQL-compatible syntax.
