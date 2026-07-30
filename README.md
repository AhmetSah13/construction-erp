# Construction ERP

A web-based project, current-account and financial management system for
construction companies.

## Status

The repository bootstrap is complete: solution structure, database container, health
checks, OpenAPI, and the backend, component and end-to-end test foundations all run.

The Identity foundation is in place: cookie authentication, antiforgery protection, an
Administrator role, sign-in / sign-out / current-user endpoints and a React login page.

**No business module is implemented.** There are no projects, parties or financial
entities yet.

## Approved Stack

- ASP.NET Core Web API
- C# and .NET 10
- Entity Framework Core
- PostgreSQL
- React and TypeScript
- Vite
- Docker Compose
- xUnit
- Vitest
- Playwright
- OpenAPI

## Architecture

The application is developed as a modular monolith.

```
backend/          ASP.NET Core solution (Domain, Application, Infrastructure, Api + tests)
frontend/         React + TypeScript + Vite application, component tests and Playwright E2E
infrastructure/   Docker Compose definitions for local development
docs/             Product, architecture, decision and testing documentation
```

See:

- `CLAUDE.md`
- `docs/product/`
- `docs/architecture/`
- `docs/decisions/`
- `docs/testing/`
- `docs/workflows/`

## Prerequisites

| Tool | Version |
|---|---|
| .NET SDK | 10.0.300 (pinned in `global.json`) |
| Node.js | 24.18.1 (pinned in `.node-version`) |
| Docker | required for the database and for backend integration tests |

## Local Development

### 1. Start the database

```bash
cp infrastructure/.env.example infrastructure/.env
docker compose -f infrastructure/docker-compose.yml up -d
```

PostgreSQL listens on **localhost:5433**. Port 5433 is the default because 5432 is
frequently taken by a natively installed PostgreSQL service.

### 2. Install dependencies

```bash
dotnet restore backend/ConstructionERP.sln
dotnet tool restore
npm --prefix frontend install
npx --prefix frontend playwright install chromium
```

### 3. Configure the Development administrator

There is no public registration endpoint. In Development the API creates one administrator at
startup from configuration. **Never commit these values**; store them with user secrets:

```bash
dotnet user-secrets --project backend/src/ConstructionERP.Api set "Identity:BootstrapAdministrator:Email" "you@example.test"
```

```bash
dotnet user-secrets --project backend/src/ConstructionERP.Api set "Identity:BootstrapAdministrator:Password" "<a password of your own>"
```

```bash
dotnet user-secrets --project backend/src/ConstructionERP.Api set "Identity:BootstrapAdministrator:DisplayName" "Your Name"
```

The equivalent environment variables are `Identity__BootstrapAdministrator__Email`,
`Identity__BootstrapAdministrator__Password` and `Identity__BootstrapAdministrator__DisplayName`.
The placeholders in `backend/src/ConstructionERP.Api/appsettings.Development.json` are empty on
purpose: leave them empty and no account is created.

The password must be at least 12 characters with an upper-case letter, a lower-case letter, a
digit, a non-alphanumeric character and at least 4 distinct characters. Startup fails loudly if
it does not qualify.

Re-running startup never resets the password of an account that already exists.

### 4. Run

```bash
dotnet run --project backend/src/ConstructionERP.Api
```

```bash
npm --prefix frontend run dev
```

| Endpoint | URL |
|---|---|
| Frontend | http://localhost:5173 |
| API | http://localhost:5080 |
| API reference (Scalar) | http://localhost:5080/scalar/v1 |
| OpenAPI document | http://localhost:5080/openapi/v1.json |
| Liveness | http://localhost:5080/health/live |
| Readiness | http://localhost:5080/health/ready |

The Vite dev server proxies `/api`, `/openapi` and `/health` to the API, so the browser
only ever talks to one origin and no CORS configuration is needed.

Development runs plain HTTP. HTTPS is terminated by Nginx in production. The authentication
and antiforgery cookies are Secure-only outside Development, so no development HTTPS
certificate is needed.

In Development the API applies pending migrations at startup. Other environments are migrated
by the deployment pipeline.

## Authentication

Sessions live in an `HttpOnly` cookie; nothing is stored in `localStorage`. Every unsafe
request must carry an antiforgery request token in the `X-CSRF-TOKEN` header. See
`docs/decisions/ADR-005-authentication-and-authorization.md`.

| Endpoint | Anonymous | Purpose |
|---|---|---|
| `GET /api/auth/csrf` | yes | Issues the antiforgery cookie and returns the request token |
| `POST /api/auth/sign-in` | yes | Exchanges credentials for the authentication cookie |
| `POST /api/auth/sign-out` | no | Clears the authentication cookie |
| `GET /api/auth/me` | no | Returns the signed-in user and their roles |

Everything else requires authentication by default. There is no registration, password-reset or
user-administration endpoint.

The antiforgery token is bound to the signed-in principal, so it must be re-fetched after
signing in or out. The frontend API client does this automatically.

## Database migrations

```bash
dotnet dotnet-ef migrations add <Name> --project backend/src/ConstructionERP.Infrastructure --startup-project backend/src/ConstructionERP.Api --output-dir Persistence/Migrations
```

```bash
dotnet dotnet-ef database update --project backend/src/ConstructionERP.Infrastructure --startup-project backend/src/ConstructionERP.Api
```

`dotnet-ef` is pinned in `dotnet-tools.json`; run `dotnet tool restore` once after cloning.

## Verification

```bash
dotnet build backend/ConstructionERP.sln --configuration Release
dotnet test backend/ConstructionERP.sln --configuration Release
npm --prefix frontend run lint
npm --prefix frontend run build
npm --prefix frontend run test
npm --prefix frontend run e2e
```

**Docker must be running for the backend tests.** Integration tests start their own
throwaway PostgreSQL container through Testcontainers (ADR-004) and never touch your
development database. They fail rather than falling back to an in-memory provider.

If Playwright reports `browserType.launch: spawn UNKNOWN` on Windows, its bundled Chromium
is being blocked by App Control. Run E2E against an installed, signed browser instead:

```bash
PLAYWRIGHT_CHANNEL=msedge npm --prefix frontend run e2e
```
