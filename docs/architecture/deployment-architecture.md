# Deployment Architecture — OpenFlow ERP

OpenFlow ERP is packaged for self-hosted deployment via **Docker Compose**.

## 1. Container Topology

```mermaid
flowchart TB
    User["Browser / API Client"] -->|":80 / :443 (via external TLS proxy or host port)"| Web["openflow-web (Nginx + React SPA)"]
    Web -->|"/api/* proxy_pass"| Api["openflow-api (ASP.NET Core 10 :8080)"]
    Api -->|"TCP :5432"| Db["openflow-db (PostgreSQL 17-alpine)"]
    Migrate["openflow-migrator (one-shot profile/init)"] -.->|"Applies EF Migrations"| Db
```

| Service | Image / Base | Responsibilities |
|---|---|---|
| **`openflow-db`** | `postgres:17-alpine` | Primary relational database (`openflow` DB, 8 module schemas). Persistent volume `pgdata`. |
| **`openflow-api`** | Multi-stage `mcr.microsoft.com/dotnet/sdk:10.0` -> `aspnet:10.0` | Runs non-root user, exposes `:8080`, connects to `openflow-db`, serves `/api/*` and `/health/*`. |
| **`openflow-web`** | Multi-stage `node:22-alpine` -> `nginx:alpine` | Serves built Vite/React static assets and reverse-proxies `/api/*` to `openflow-api:8080` with SPA fallback (`try_files $uri /index.html`). |

## 2. Persistent Volumes & Environment Configuration

- **Volumes**:
  - `openflow_pgdata:/var/lib/postgresql/data` — PostgreSQL data directory (mandatory).
  - `openflow_backups:/backups` (optional) — target directory for `pg_dump` backups.
- **Environment Configuration (`.env` / Docker Secrets)**:
  - `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD`
  - `Database__Provider=PostgreSQL`
  - `Database__ConnectionString=Host=openflow-db;Port=5432;Database=openflow;Username=...;Password=...`
  - `Database__AutoMigrateOnStartup=false` (production default)
  - `Identity__Jwt__SigningKey` (>= 32 bytes random secret, or mounted at `/run/secrets/Identity__Jwt__SigningKey`)
  - `ReverseProxy__UseForwardedHeaders=true` (when behind TLS reverse proxy such as Traefik, Caddy, or Nginx)
  - `Cors__AllowedOrigins__0=https://erp.example.com`

## 3. Health Checks

- **`openflow-db`**: `pg_isready -U $POSTGRES_USER -d $POSTGRES_DB`
- **`openflow-api`**:
  - Liveness: `GET /health/live` (process alive, no DB dependency).
  - Readiness: `GET /health/ready` (verifies PostgreSQL connectivity AND zero pending EF Core migrations across all 8 modules).
- **`openflow-web`**: `wget -qO- http://127.0.0.1/healthz` (Nginx static health endpoint).

## 4. Initial Setup & Database Migrations

1. Copy `.env.example` to `.env` and generate strong `POSTGRES_PASSWORD` and `Identity__Jwt__SigningKey`.
2. Run database migrations before starting traffic:
   - Either via dedicated one-shot migrator service/command (`docker compose run --rm openflow-api --migrate` or EF migration bundle) that executes `ModuleDatabaseMigrator.MigrateAsync()` and exits.
3. Start stack: `docker compose up -d`.
4. Bootstrap initial admin user (via `Identity:Bootstrap` env vars on first boot or setup CLI/endpoint) and complete **Organization** setup wizard (Company Profile, Base Currency, Fiscal Year, Default Chart of Accounts).

## 5. Backup, Restore & Upgrade Strategy

- **Backup**:
  - Logical consistent dump: `docker compose exec -T openflow-db pg_dump -U $POSTGRES_USER -Fc openflow > openflow_$(date +%F_%H%M).dump`
  - Automate nightly via host cron/systemd timer; store encrypted off-host.
- **Restore**:
  - Stop `openflow-api`, restore into target DB with `pg_restore -U $POSTGRES_USER -d openflow --clean --if-exists < dumpfile`, start `openflow-api`, verify `/health/ready`.
- **Upgrades**:
  1. Take a pre-upgrade `pg_dump` backup.
  2. Pull new container images (`docker compose pull`).
  3. Stop `openflow-api`, run the migration step against `openflow-db`.
  4. Bring up updated `openflow-api` and `openflow-web`, verify `/health/ready` returns `200 Healthy`.

## 6. Production Security Checklist

- Run `openflow-api` as non-root UID (`app` user in .NET 10 container).
- Bind `openflow-db` only to internal Docker network (never publish `5432` to `0.0.0.0` in production).
- Terminate TLS at an external reverse proxy (Caddy/Traefik/Nginx) in front of `openflow-web`, forwarding `X-Forwarded-Proto` and `X-Forwarded-For` from trusted proxy IPs only.
- Disable Swagger/OpenAPI UI in `Production` (`app.Environment.IsDevelopment()` guard already present in `OpenERPBuilderKit`).
