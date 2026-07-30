# Local Infrastructure

Docker Compose definitions used during local development.

## Contents

| Service | Image | Purpose |
|---|---|---|
| `postgres` | `postgres:18-alpine` | The single application database (ADR-001). |

The API and frontend are **not** containerised for local development. They run on the host
so that rebuilds, hot reload and debugging stay fast.

## Usage

```bash
cp infrastructure/.env.example infrastructure/.env
docker compose -f infrastructure/docker-compose.yml up -d
```

Check status and health:

```bash
docker compose -f infrastructure/docker-compose.yml ps
```

Stop the database, keeping data:

```bash
docker compose -f infrastructure/docker-compose.yml stop
```

## Host port

`POSTGRES_HOST_PORT` defaults to **5433**, because port 5432 is frequently occupied by a
natively installed PostgreSQL service. The connection string in
`backend/src/ConstructionERP.Api/appsettings.Development.json` targets 5433 to match.

## Data

Data lives in the named volume `construction-erp-pgdata` and survives `stop` and `down`.
It is removed only by `docker compose down -v`, which is destructive and is never run as
part of an automated task.

## Integration tests

Backend integration tests do **not** use this container. They start their own throwaway
PostgreSQL container through Testcontainers on a random port (ADR-004), so running the
test suite never touches local development data.
