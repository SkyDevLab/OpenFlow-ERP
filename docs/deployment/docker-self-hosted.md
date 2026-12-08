# Docker Self-Hosted Deployment Guide

This guide covers deploying **OpenFlow ERP** in a self-hosted environment using Docker Compose.

## Architecture Overview

The Compose stack in `docker-compose.yml` runs four services on an isolated internal bridge network (`openflow_internal`):

| Service | Image / Build | Role |
| :--- | :--- | :--- |
| `postgres` | `postgres:17-alpine` | Primary PostgreSQL database with persistent volume `openflow_pgdata`. Not exposed on `0.0.0.0:5432`. |
| `migrator` | `Dockerfile` (`--migrate`) | One-shot job that applies pending EF Core module migrations out-of-band and exits `0`. |
| `api` | `Dockerfile` | ASP.NET Core 10 modular monolith backend running as non-root (`$APP_UID`) with `Database__AutoMigrateOnStartup=false`. |
| `frontend` | `frontend/Dockerfile` | Non-root `nginx:1.27-alpine` serving the React SPA and reverse-proxying `/api/` and `/health` to `api:8080`. |

## Prerequisites

- Docker Engine 24+ and Docker Compose v2 (`docker compose`)
- `openssl` (for generating high-entropy secrets)
- Bash (for `eng/backup/backup-postgres.sh` and `eng/backup/restore-postgres.sh`)

## Fresh Installation

### 1. Create `.env` from `.env.example`

```bash
cp .env.example .env
chmod 600 .env
```

Generate strong secrets and update `.env`:

```bash
# PostgreSQL password
openssl rand -base64 32

# JWT signing key (must be >= 32 characters)
openssl rand -base64 48
```

For initial setup, you may also enable the bootstrap administrator account in `.env`:

```dotenv
IDENTITY_BOOTSTRAP_ADMIN_ENABLED=true
IDENTITY_BOOTSTRAP_ADMIN_EMAIL=admin@yourcompany.com
IDENTITY_BOOTSTRAP_ADMIN_DISPLAY_NAME=System Administrator
IDENTITY_BOOTSTRAP_ADMIN_PASSWORD=<strong-12+-char-password-with-upper-lower-digit-symbol>
```

### 2. Build and Start the Stack

```bash
docker compose up -d --build
```

Startup order is enforced automatically:
1. `postgres` starts and passes `pg_isready`.
2. `migrator` runs `dotnet OpenFlowErp.Api.dll --migrate` and exits `0`.
3. `api` starts only after `migrator` completes successfully and passes `/health/live`.
4. `frontend` starts after `api` is healthy and binds `${FRONTEND_PORT:-8080}:8080`.

### 3. Verify Deployment

```bash
# Check container status
docker compose ps

# Check API liveness and readiness through nginx
curl -fsS http://localhost:8080/health/live
curl -fsS http://localhost:8080/health/ready
```

Open `http://localhost:8080` in your browser and sign in with the bootstrap administrator credentials.

### 4. Disable Bootstrap Admin After First Login

Once you have verified login and created any additional administrator users, disable bootstrap seeding in `.env` and recreate the `api` container:

```dotenv
IDENTITY_BOOTSTRAP_ADMIN_ENABLED=false
IDENTITY_BOOTSTRAP_ADMIN_PASSWORD=
```

```bash
docker compose up -d api
```

## Out-of-Band Migrations

In production, `Database__AutoMigrateOnStartup` is always `false`. Schema migrations are applied before the API starts by the `migrator` service (`dotnet OpenFlowErp.Api.dll --migrate`).

To run migrations manually during an upgrade:

```bash
docker compose pull || true
docker compose build migrator api frontend
docker compose run --rm migrator
docker compose up -d api frontend
```

## Reverse Proxy & TLS in Production

The bundled `frontend` container listens on HTTP (`8080`) and sets `Security__RequireHttpsRedirection=false` on the internal `api` container by default. For internet-facing or LAN production deployments:

1. Place a TLS-terminating reverse proxy (Caddy, Traefik, or host Nginx) in front of `127.0.0.1:8080`.
2. Update `CORS_ALLOWED_ORIGIN` in `.env` to your HTTPS origin (for example, `https://erp.yourcompany.com`).
3. Keep `postgres` unexposed on `0.0.0.0:5432`.

## Backup and Restore

### Creating a Backup

`eng/backup/backup-postgres.sh` uses `pg_dump -Fc` to create a compressed custom-format archive, verifies it with `pg_restore --list`, and prunes backups older than `BACKUP_RETENTION_DAYS` (default `14`):

```bash
chmod +x eng/backup/backup-postgres.sh eng/backup/restore-postgres.sh
./eng/backup/backup-postgres.sh ./backups
```

Schedule daily backups via cron:

```cron
0 2 * * * cd /opt/openflow-erp && ./eng/backup/backup-postgres.sh /var/backups/openflow-erp >> /var/log/openflow-backup.log 2>&1
```

### Restoring from a Backup

Stop the `api` service before restoring so no active connections hold locks, then run `eng/backup/restore-postgres.sh`:

```bash
docker compose stop api
./eng/backup/restore-postgres.sh ./backups/openflowerp_YYYYMMDD_HHMMSS.dump
docker compose start api
```

The restore script verifies the archive with `pg_restore --list`, requires typing `RESTORE` (or `--yes` / `CONFIRM_RESTORE=true` for automation), runs `pg_restore --clean --if-exists --no-owner --no-acl`, and verifies that module `__EFMigrationsHistory` tables are populated.

## Troubleshooting

- **Migrator fails on startup**: Check `docker compose logs migrator` and ensure `POSTGRES_PASSWORD` and `IDENTITY_JWT_SIGNING_KEY` are set in `.env`.
- **API fails healthcheck**: Check `docker compose logs api` for configuration validation errors (e.g., missing `Identity__Jwt__SigningKey` or invalid `Cors__AllowedOrigins__0`).
- **403 / CORS errors in browser**: Ensure `CORS_ALLOWED_ORIGIN` in `.env` matches the exact scheme, host, and port in your browser address bar (no trailing slash).
