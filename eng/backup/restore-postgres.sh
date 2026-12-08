#!/usr/bin/env bash
# Restores a PostgreSQL custom-format backup (.dump) with safety confirmation
# and post-restore table/migration history verification.
#
# Usage:
#   eng/backup/restore-postgres.sh <dump-file> [--yes]
#
# Environment variables:
#   POSTGRES_DB       Target database name (default: openflowerp)
#   POSTGRES_USER     PostgreSQL user (default: openflowerp)
#   CONFIRM_RESTORE   Set to 'true' to skip interactive confirmation
#   COMPOSE_FILE      Optional docker compose file path
#   PGHOST            If set, runs pg_restore/psql directly instead of `docker compose exec`
set -euo pipefail

if [ $# -lt 1 ]; then
  echo "Usage: $0 <dump-file> [--yes]" >&2
  exit 1
fi

dump_file=$1
auto_confirm=${CONFIRM_RESTORE:-false}
if [ "${2:-}" = "--yes" ]; then
  auto_confirm=true
fi

if [ ! -f "$dump_file" ]; then
  echo "ERROR: Dump file not found: $dump_file" >&2
  exit 1
fi

if [ -f .env ]; then
  set -a
  # shellcheck disable=SC1091
  source .env
  set +a
fi

db_name=${POSTGRES_DB:-openflowerp}
db_user=${POSTGRES_USER:-openflowerp}

compose_cmd=(docker compose)
if [ -n "${COMPOSE_FILE:-}" ]; then
  compose_cmd+=(-f "$COMPOSE_FILE")
fi

run_psql() {
  local sql=$1
  if [ -n "${PGHOST:-}" ]; then
    psql -U "$db_user" -d "$db_name" -v ON_ERROR_STOP=1 -tAX -c "$sql"
  else
    "${compose_cmd[@]}" exec -T postgres \
      psql -U "$db_user" -d "$db_name" -v ON_ERROR_STOP=1 -tAX -c "$sql"
  fi
}

echo "Verifying archive readability: $dump_file"
if [ -n "${PGHOST:-}" ]; then
  pg_restore --list "$dump_file" > /dev/null
else
  "${compose_cmd[@]}" exec -T postgres pg_restore --list < "$dump_file" > /dev/null
fi

if [ "$auto_confirm" != "true" ]; then
  echo "WARNING: This will overwrite objects in PostgreSQL database '$db_name' from '$dump_file'."
  echo "Recommended: stop the 'api' service first ('docker compose stop api')."
  read -r -p "Type 'RESTORE' to continue: " confirmation
  if [ "$confirmation" != "RESTORE" ]; then
    echo "Restore aborted."
    exit 1
  fi
fi

echo "Restoring '$dump_file' into database '$db_name'..."
if [ -n "${PGHOST:-}" ]; then
  pg_restore --clean --if-exists --no-owner --no-acl -U "$db_user" -d "$db_name" "$dump_file"
else
  "${compose_cmd[@]}" exec -T postgres \
    pg_restore --clean --if-exists --no-owner --no-acl -U "$db_user" -d "$db_name" < "$dump_file"
fi

echo "Running post-restore verification..."
table_count=$(run_psql "SELECT count(*) FROM information_schema.tables WHERE table_schema NOT IN ('pg_catalog', 'information_schema') AND table_type = 'BASE TABLE';")
history_count=$(run_psql "SELECT count(*) FROM pg_tables WHERE tablename = '__EFMigrationsHistory';")

echo "Restored base tables: $table_count"
echo "Module __EFMigrationsHistory tables: $history_count"

if [ "${table_count:-0}" -le 0 ] || [ "${history_count:-0}" -le 0 ]; then
  echo "ERROR: Post-restore verification failed (tables=$table_count, migration_histories=$history_count)." >&2
  exit 1
fi

for schema in $(run_psql "SELECT schemaname FROM pg_tables WHERE tablename = '__EFMigrationsHistory' ORDER BY schemaname;"); do
  rows=$(run_psql "SELECT count(*) FROM \"${schema}\".\"__EFMigrationsHistory\";")
  if [ "${rows:-0}" -le 0 ]; then
    echo "ERROR: Migration history table \"$schema\".\"__EFMigrationsHistory\" is empty." >&2
    exit 1
  fi
  echo "  - $schema.__EFMigrationsHistory: $rows migration(s)"
done

echo "Restore completed and verified successfully."
