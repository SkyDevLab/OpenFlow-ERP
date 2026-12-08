#!/usr/bin/env bash
# Creates a verified PostgreSQL custom-format backup (.dump) and prunes old backups.
#
# Usage:
#   eng/backup/backup-postgres.sh [backup-dir]
#
# Environment variables (defaults match .env / docker-compose.yml):
#   POSTGRES_DB             Database name (default: openflowerp)
#   POSTGRES_USER           PostgreSQL user (default: openflowerp)
#   BACKUP_DIR              Destination directory (default: ./backups)
#   BACKUP_RETENTION_DAYS   Days to keep *.dump files (default: 14)
#   COMPOSE_FILE            Optional docker compose file path
#   PGHOST                  If set, runs pg_dump/pg_restore directly instead of `docker compose exec`
set -euo pipefail

if [ -f .env ]; then
  set -a
  # shellcheck disable=SC1091
  source .env
  set +a
fi

db_name=${POSTGRES_DB:-openflowerp}
db_user=${POSTGRES_USER:-openflowerp}
backup_dir=${1:-${BACKUP_DIR:-./backups}}
retention_days=${BACKUP_RETENTION_DAYS:-14}
timestamp=$(date -u +%Y%m%d_%H%M%S)
dump_file="$backup_dir/${db_name}_${timestamp}.dump"
tmp_file="${dump_file}.tmp"

mkdir -p "$backup_dir"

compose_cmd=(docker compose)
if [ -n "${COMPOSE_FILE:-}" ]; then
  compose_cmd+=(-f "$COMPOSE_FILE")
fi

cleanup() {
  rm -f "$tmp_file"
}
trap cleanup EXIT

echo "Starting PostgreSQL backup for database '$db_name' -> $dump_file"

if [ -n "${PGHOST:-}" ]; then
  pg_dump -Fc --no-owner --no-acl -U "$db_user" -d "$db_name" > "$tmp_file"
  pg_restore --list "$tmp_file" > /dev/null
else
  "${compose_cmd[@]}" exec -T postgres \
    pg_dump -Fc --no-owner --no-acl -U "$db_user" -d "$db_name" > "$tmp_file"
  "${compose_cmd[@]}" exec -T postgres \
    pg_restore --list < "$tmp_file" > /dev/null
fi

if [ ! -s "$tmp_file" ]; then
  echo "ERROR: Backup file is empty: $tmp_file" >&2
  exit 1
fi

mv "$tmp_file" "$dump_file"
echo "Backup created and verified with pg_restore --list: $dump_file"

if [ "$retention_days" -gt 0 ] 2>/dev/null; then
  deleted_count=$(find "$backup_dir" -maxdepth 1 -type f -name "${db_name}_*.dump" -mtime "+$retention_days" -print -delete | wc -l | tr -d ' ')
  echo "Retention cleanup ($retention_days days): removed $deleted_count old backup(s)."
fi
