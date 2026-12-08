#!/usr/bin/env bash
# Generates and validates migration deployment artifacts for EVERY module DbContext that owns migrations.
#
# Contexts are discovered from their model snapshots
# (src/OpenFlowErp.Modules.*/**/Migrations/{Sqlite,Postgres}/*ModelSnapshot.cs), so adding a module
# or a provider-specific context requires no workflow changes.
#
# Usage:
#   eng/ci/migrations.sh generate <out-dir>
#       Writes <out-dir>/contexts.txt, an idempotent SQL script per PostgreSQL context and a self-contained
#       bundle per context. Requires a prior build and `dotnet tool restore`.
#       Env: CONFIGURATION (default Release), RUNTIME_ID (default linux-x64).
#   eng/ci/migrations.sh validate <out-dir>
#       Applies every script and bundle twice to fresh databases and checks that each module has its own,
#       non-empty migration history. Requires psql, python3 and PGHOST, PGUSER, PGPASSWORD (PGPORT optional).
set -euo pipefail

startup=src/OpenFlowErp.Api
configuration=${CONFIGURATION:-Release}

fail() {
  echo "::error::$*" >&2
  exit 1
}

discover() {
  local snapshots snapshot provider context project
  snapshots=$(find src -path 'src/OpenFlowErp.Modules.*' -path '*/Migrations/*' -name '*ModelSnapshot.cs' | sort)
  [ -n "$snapshots" ] || fail "No module migrations were found under src/OpenFlowErp.Modules.*."

  for snapshot in $snapshots; do
    provider=$(basename "$(dirname "$snapshot")")
    case "$provider" in
      Sqlite | Postgres) ;;
      *) fail "$snapshot must be under Migrations/Sqlite or Migrations/Postgres." ;;
    esac

    context=$(sed -n 's/.*\[DbContext(typeof(\([A-Za-z0-9_.]*\)))\].*/\1/p' "$snapshot" | head -n 1)
    [ -n "$context" ] || fail "No [DbContext(typeof(...))] attribute found in $snapshot."

    project=$(echo "$snapshot" | cut -d/ -f1-2)
    echo "$provider ${context##*.} $project"
  done
}

generate() {
  local out=$1 rid=${RUNTIME_ID:-linux-x64}
  mkdir -p "$out"
  discover > "$out/contexts.txt"
  echo "Module contexts with migrations:" && cat "$out/contexts.txt"

  while read -r -u 3 provider context project; do
    local common=(--context "$context" --project "$project" --startup-project "$startup" --configuration "$configuration")
    if [ "$provider" = Postgres ]; then
      dotnet ef migrations script --idempotent --no-build --output "$out/$context.idempotent.sql" "${common[@]}"
    fi
    dotnet ef migrations bundle --self-contained -r "$rid" --force --output "$out/$context-bundle" "${common[@]}"
  done 3< "$out/contexts.txt"
}

assert_postgres_histories() {
  local db=$1 expected=$2 actual schema rows
  actual=$(psql -d "$db" -tAX -c "SELECT count(*) FROM pg_tables WHERE tablename = '__EFMigrationsHistory'")
  [ "$actual" = "$expected" ] || fail "$db has $actual migration history tables; expected one per PostgreSQL context ($expected)."

  for schema in $(psql -d "$db" -tAX -c "SELECT schemaname FROM pg_tables WHERE tablename = '__EFMigrationsHistory'"); do
    rows=$(psql -d "$db" -tAX -c "SELECT count(*) FROM \"$schema\".\"__EFMigrationsHistory\"")
    [ "$rows" -gt 0 ] || fail "$db: $schema.__EFMigrationsHistory is empty."
  done
}

assert_sqlite_histories() {
  python3 - "$1" "$2" <<'PY'
import sqlite3, sys
path, expected = sys.argv[1], int(sys.argv[2])
db = sqlite3.connect(path)
tables = [r[0] for r in db.execute("SELECT name FROM sqlite_master WHERE type = 'table'")
          if r[0].startswith("__EFMigrationsHistory_")]
empty = [t for t in tables if db.execute(f'SELECT count(*) FROM "{t}"').fetchone()[0] == 0]
if len(tables) != expected or empty:
    sys.exit(f"::error::SQLite history tables {tables} (empty: {empty}); expected {expected} non-empty tables.")
PY
}

validate() {
  local out=$1
  : "${PGHOST:?PGHOST is required}" "${PGUSER:?PGUSER is required}" "${PGPASSWORD:?PGPASSWORD is required}"
  export PGPORT=${PGPORT:-5432}

  local suffix=${GITHUB_RUN_ID:-local}_$$
  local script_db=openerp_script_check_$suffix
  local bundle_db=openerp_bundle_check_$suffix
  local sqlite_db=${RUNNER_TEMP:-${TMPDIR:-/tmp}}/openerp_bundle_check_$suffix.db
  local pg_bundle="Host=$PGHOST;Port=$PGPORT;Database=$bundle_db;Username=$PGUSER;Password=$PGPASSWORD"
  local pg_count=0 sqlite_count=0

  # shellcheck disable=SC2064 # Expand now: the locals are out of scope when the trap runs.
  trap "psql -d postgres -qX -c 'DROP DATABASE IF EXISTS $script_db WITH (FORCE)' -c 'DROP DATABASE IF EXISTS $bundle_db WITH (FORCE)' >/dev/null 2>&1 || true; rm -f '$sqlite_db'" EXIT

  psql -d postgres -v ON_ERROR_STOP=1 -qX -c "CREATE DATABASE $script_db" -c "CREATE DATABASE $bundle_db"

  while read -r -u 3 provider context _; do
    for attempt in 1 2; do
      echo "Applying $context (attempt $attempt)"
      if [ "$provider" = Postgres ]; then
        psql -d "$script_db" -v ON_ERROR_STOP=1 -qX -f "$out/$context.idempotent.sql"
        "$out/$context-bundle" --connection "$pg_bundle"
      else
        "$out/$context-bundle" --connection "Data Source=$sqlite_db"
      fi
    done

    if [ "$provider" = Postgres ]; then pg_count=$((pg_count + 1)); else sqlite_count=$((sqlite_count + 1)); fi
  done 3< "$out/contexts.txt"

  [ $((pg_count + sqlite_count)) -gt 0 ] || fail "No migration artifacts were validated."
  if [ "$pg_count" -gt 0 ]; then
    assert_postgres_histories "$script_db" "$pg_count"
    assert_postgres_histories "$bundle_db" "$pg_count"
  fi
  if [ "$sqlite_count" -gt 0 ]; then
    assert_sqlite_histories "$sqlite_db" "$sqlite_count"
  fi

  echo "Validated $pg_count PostgreSQL and $sqlite_count SQLite module context(s)."
}

case "${1:-}" in
  generate) generate "${2:?output directory required}" ;;
  validate) validate "${2:?output directory required}" ;;
  *) fail "Usage: $0 generate|validate <out-dir>" ;;
esac
