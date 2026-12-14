#!/usr/bin/env bash
# Restore one backup into a NEW, empty database; with --swap also put it in the place of the live one.
#   bash /opt/poseidon-uat/restore.sh poseidon backups/poseidon-<time>-<label>.dump [--swap]
# IDENTITY-LOCAL-01: only the POSEIDON database is restored (accounts and passwords live in it). An older backup set also
# holds a keycloak-*.dump: it is ignored, and 'keycloak' is refused.
# NOT REHEARSED on a real host yet. Run it without --swap first: that never touches the live database.
# --swap stops the application, renames live -> <db>_before_<time> and restored -> live in one transaction, and
# leaves the application STOPPED (the schema may need an older version). Nothing is deleted; undo is in the runbook.
set -euo pipefail
trap '' HUP PIPE   # a lost SSH session must not stop a swap half-way
say() { echo "$@" 2>/dev/null || true; }
# A closed standard descriptor would be given to the next opened file: point it at /dev/null.
{ true >&1; } 2>/dev/null || exec > /dev/null
{ true >&2; } 2>/dev/null || exec 2> /dev/null
cd "${POSEIDON_UAT_HOME:-/opt/poseidon-uat}"
DB="${1:-}" FILE="${2:-}" MODE="${3:-}"
case "$DB" in
  poseidon) SERVICES=(web api) ;;
  keycloak) echo "Keycloak is gone (IDENTITY-LOCAL-01): a keycloak-*.dump of an older backup set is not restored" >&2; exit 2 ;;
  *) echo "usage: restore.sh poseidon <file.dump> [--swap]" >&2; exit 2 ;;
esac
[[ "$(basename "$FILE")" == "$DB"-*.dump && -s "$FILE" ]] || { echo "not a complete $DB backup file: $FILE" >&2; exit 2; }
[[ -z "$MODE" || "$MODE" == --swap ]] || { echo "unknown option: $MODE" >&2; exit 2; }
# The lock of deploy.sh and manage.py: nobody may start or change the application while a database is exchanged.
( umask 077; : >> state/lock )
exec 9<> state/lock
flock -w "${UAT_LOCK_WAIT:-10}" 9 || { echo "refused: another deploy, restore or manage.py command holds the lock" >&2; exit 2; }
TAG="$(cat deployed-tag)"
TS="$(date -u +%Y%m%d%H%M%S)"
NEW="${DB}_restore_${TS}" OLD="${DB}_before_${TS}"

dc() { POSEIDON_TAG="$TAG" docker compose -f compose.uat.yaml "$@"; }
pg() { dc exec -T postgres "$@"; }

pg pg_restore --list < "$FILE" > /dev/null || { echo "the backup file is not readable; nothing was changed" >&2; exit 1; }
pg createdb -U poseidon -O "$DB" -T template0 "$NEW" < /dev/null
if ! pg pg_restore -U poseidon -d "$NEW" --exit-on-error < "$FILE"; then
  echo "restore FAILED; the live database was not touched" >&2
  pg dropdb -U poseidon --if-exists "$NEW" < /dev/null || echo "remove $NEW by hand" >&2
  exit 1
fi
TABLES="$(pg psql -U poseidon -d "$NEW" -Atc "SELECT count(*) FROM pg_tables WHERE schemaname NOT IN ('pg_catalog','information_schema')" < /dev/null | tr -d '\r')"
[[ "$TABLES" =~ ^[1-9][0-9]*$ ]] || { echo "the restored database $NEW has no tables; the live database was not touched" >&2; exit 1; }
say "restored $FILE into $NEW ($TABLES tables)"

if [[ "$MODE" != --swap ]]; then
  say "The live database was not touched. Remove the copy with:"
  say "  POSEIDON_TAG=$TAG docker compose -f compose.uat.yaml exec -T postgres dropdb -U poseidon $NEW"
  exit 0
fi

dc stop "${SERVICES[@]}" > /dev/null
if ! pg psql -U poseidon -d postgres -v ON_ERROR_STOP=1 > /dev/null <<SQL
SELECT count(pg_terminate_backend(pid)) FROM pg_stat_activity WHERE datname IN ('$DB', '$NEW') AND pid <> pg_backend_pid();
BEGIN;
ALTER DATABASE "$DB" RENAME TO "$OLD";
ALTER DATABASE "$NEW" RENAME TO "$DB";
COMMIT;
SQL
then
  say "swap FAILED; the live database keeps its name. Starting the application again."
  dc start "${SERVICES[@]}" > /dev/null || say "the application did not start; act by hand"
  exit 1
fi
say "swapped. The former live database is kept as $OLD."
say "The application is stopped (${SERVICES[*]}). Start the version that fits this schema:"
say "  POSEIDON_TAG=$TAG docker compose -f compose.uat.yaml up -d web api postgres s3 clamav mailpit"
say "  POSEIDON_TAG=$TAG docker compose -f compose.uat.yaml up -d --force-recreate --no-deps clamav mailpit   # both follow the API container"
