# Local Infrastructure

Supporting documentation for the repository's Docker setup. The actual Compose
definition is the single authoritative `compose.yaml` at the **repository root** (not
in this directory) so every command runs from there with no `-f` flag and no
directory change. Two supported modes (INF-01) — see "Usage" below.

## Contents

| Service | Image | Purpose |
|---|---|---|
| `postgres` | `postgres:18-alpine` | The single application database (ADR-001). |
| `api` | built from `backend/src/ConstructionERP.Api/Dockerfile` | The ASP.NET Core API, containerised for the full-stack mode only. |
| `web` | built from `frontend/Dockerfile` | The built React app served by Nginx, which also reverse-proxies `/api`, `/openapi`, `/health` and `/scalar` to `api` so the browser stays same-origin. |

`api` and `web` are local-development images only (Development ASP.NET Core
environment, no hot reload, no production hardening). They exist so the whole stack
can be started and inspected without installing the .NET SDK or Node — they are not
a substitute for host development day-to-day, which still has hot reload and
debugging that containers do not.

All commands below are run from the **repository root**, where `compose.yaml` and
`.env` / `.env.example` live.

## Usage

### Database only (unchanged from before INF-01)

```bash
cp .env.example .env
docker compose up postgres -d
```

Naming the `postgres` service starts only that container — `api` and `web` are
neither built nor started, so this mode has no Docker/Node build cost and matches
exactly what ran here before INF-01. Use this when you run the API (`dotnet run`)
and frontend (`npm run dev`) on the host.

### Full stack

```bash
cp .env.example .env
docker compose up --build
```

Builds and starts PostgreSQL, the API and the frontend. `depends_on: condition:
service_healthy` chains startup on container health, not sleeps: `api` waits for
`postgres`'s `pg_isready` check, and `web` waits for `api`'s `/health/ready` check,
so a browser hitting the frontend never race-hits a database or API that is not
ready yet.

| Endpoint | URL |
|---|---|
| Frontend | http://localhost:8080 |
| API (direct) | http://localhost:8081 |
| API health (direct) | http://localhost:8081/health/ready |
| API health (via frontend proxy) | http://localhost:8080/health/ready |

Run in the background with `-d`; add `--build` again after changing backend or
frontend source (there is no hot reload inside the containers by design — see
INF-01 in `docs/ROADMAP.md`).

### Rebuild

```bash
docker compose up --build
```

### Stop (keeps data)

```bash
docker compose stop
```

### Status and health

```bash
docker compose ps
```

### Logs

```bash
docker compose logs -f api
docker compose logs -f web
docker compose logs -f postgres
```

### Reset local Docker data (destructive)

```bash
docker compose down -v
```

Drops the `construction-erp-pgdata` volume — every local project, party, financial
and inventory record is gone. Never run as part of an automated task.

## Ports

`POSTGRES_HOST_PORT` defaults to **5433**, because port 5432 is frequently occupied by a
natively installed PostgreSQL service. The connection string in
`backend/src/ConstructionERP.Api/appsettings.Development.json` targets 5433 to match.

`API_HOST_PORT` (default **8081**) and `WEB_HOST_PORT` (default **8080**) are
deliberately different from the host-run dev ports (API 5080, frontend 5173), so the
full-stack Docker mode and host development never collide if both happen to be
running at once.

## The Development administrator in full-stack mode

Same convention as `appsettings.Development.json`: the containerised API creates no
administrator account until `BOOTSTRAP_ADMIN_EMAIL`, `BOOTSTRAP_ADMIN_PASSWORD` and
`BOOTSTRAP_ADMIN_DISPLAY_NAME` are set in the repository-root `.env` (gitignored, never
committed). See README.md "Configure the Development administrator" for the password
rules.

## Data

Data lives in the named volume `construction-erp-pgdata` and survives `stop` and `down`.
It is removed only by `docker compose down -v`, which is destructive and is never run as
part of an automated task.

## Playwright E2E isolation

The employer-demo / local-dev stack stays on **http://localhost:8080**
(volume `construction-erp-pgdata`). Mutating Playwright specs must never write there.

### Isolated E2E stack (`compose.e2e.yaml`)

Runs beside the demo stack with its own project name, containers, ports and volume:

| | Demo / dev | E2E |
|---|---|---|
| Frontend | http://localhost:8080 | http://localhost:8090 |
| API | http://localhost:8081 | http://localhost:8091 |
| PostgreSQL host port | 5433 | 5434 |
| Volume | `construction-erp-pgdata` | `construction-erp-e2e-pgdata` |

```bash
# Start (build) the isolated stack — does not touch the demo volume
docker compose -f compose.yaml -f compose.e2e.yaml up -d --build

# Confirm resolved config (volume must be construction-erp-e2e-pgdata, ports 8090/8091/5434)
docker compose -f compose.yaml -f compose.e2e.yaml config

# Playwright mutating suite (PowerShell)
$env:E2E_BASE_URL = "http://localhost:8090"
$env:PLAYWRIGHT_CHANNEL = "msedge"   # Windows App Control workaround; omit on Linux/CI
npm --prefix frontend run e2e:isolated

# Read-only navigation against the demo is fine (creates nothing)
npm --prefix frontend run e2e:readonly

# Stop E2E containers; keep the E2E volume
docker compose -f compose.yaml -f compose.e2e.yaml down

# Wipe ONLY the E2E database (never use this against the demo project)
docker compose -f compose.yaml -f compose.e2e.yaml down -v
```

Mutating specs call `skipIfDemoStack()` and refuse to run unless `E2E_BASE_URL` is set
and is not `:8080` (normally `:8090`). There is no silent fallback onto the demo, and
no environment variable may authorize mutation of the demo stack.

**Never** run `docker compose down -v` on the default `construction-erp` project to
"reset tests" — that destroys the demo volume.

## Integration tests

Backend integration tests do **not** use this container. They start their own throwaway
PostgreSQL container through Testcontainers on a random port (ADR-004), so running the
test suite never touches local development data.

## Troubleshooting

- **A container is unhealthy or won't start:** `docker compose ps` shows health
  status; `docker compose logs <service>` shows why.
- **Port already in use:** another process (or a host-run `dotnet run` / `npm run dev`)
  is already using 5433, 8081 or 8080. Change the matching `*_HOST_PORT` in the
  repository-root `.env` or stop the conflicting process.
- **Stale image after a dependency change:** `docker compose build --no-cache api`
  (or `web`), then `up --build` again.
- **Sign-in fails with no administrator:** `BOOTSTRAP_ADMIN_*` is empty in the
  repository-root `.env` by default, so no account was created; set the three
  variables and `docker compose up --build` again.
- **Confirm the full authentication flow yourself:**
  `curl -c /tmp/c.txt http://localhost:8080/api/auth/csrf` to get a token, then
  `POST /api/auth/sign-in` with that token in the `X-CSRF-TOKEN` header and the
  same cookie jar, then `GET /api/auth/me` with the jar — a 200 with your account
  confirms cookie and CSRF handling work end-to-end through the frontend's proxy.
