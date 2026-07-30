# ADR-001: Modular Monolith

- Status: Accepted
- Date: 2026-07-30

## Context

The application is initially developed by a small team for one construction
company. Its business boundaries are still being validated.

## Decision

The system will be implemented as a modular monolith.

Business modules will have clear code boundaries while being deployed as one
application and using one PostgreSQL database.

## Consequences

### Positive

- Simpler deployment and operations
- Easier local development
- Strong transactional consistency
- Lower infrastructure cost
- Easier refactoring while requirements evolve

### Negative

- Module boundaries require discipline
- Independent module deployment is not initially available

## Rejected Alternative

Microservices were rejected because they would add distributed transactions,
network failure modes, deployment overhead and operational cost before those
costs provide business value.
