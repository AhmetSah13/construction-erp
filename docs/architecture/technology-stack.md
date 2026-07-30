# Technology Stack

## Backend

- ASP.NET Core Web API
- C#
- .NET 10
- Entity Framework Core
- Npgsql
- ASP.NET Core Identity with Entity Framework Core stores
- Cookie authentication with antiforgery protection (ADR-005)
- ASP.NET Core authentication and policy-based authorization
- OpenAPI
- xUnit

## Database

- PostgreSQL
- Relational constraints
- Database transactions
- Explicit indexes
- Exact decimal monetary values
- UTC timestamps at persistence boundaries

## Frontend

- React
- TypeScript
- Vite
- Strict TypeScript configuration
- A typed API client
- Responsive administration interface
- Vitest
- Playwright

## Infrastructure

- Docker Compose for local development
- Ubuntu VPS for production
- Nginx as reverse proxy
- HTTPS
- Automated database and file backups
- Separate local, staging and production environments

## Deliberately Deferred

- Redis
- Background-message brokers
- Kubernetes
- Microservices
- Native mobile applications
