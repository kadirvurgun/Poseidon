#!/usr/bin/env bash
# Restore one backup into a NEW, empty database; with --swap also put it in the place of the live one.
#   bash /opt/poseidon-uat/restore.sh poseidon backups/poseidon-<time>-<label>.dump [--swap]
#   bash /opt/poseidon-uat/restore.sh poseidon backups/poseidon-<time>-<label>.dump.age --identity <key file> [--swap]
#   bash /opt/poseidon-uat/restore.sh poseidon <file> [--identity <key file>] --verify
# INF-02 --verify (restore rehearsal): restores into a new database, checks that it holds tables and the EF migration history,
# checks the Data Protection key ring archive next to the backup (poseidon-<time>-<label>.dpkeys.tar[.age]) and then DROPS the
# rehearsal copy again. It never touches the live database or the live key ring.
# INF-01: the dump carries the grants of the least-privilege API role poseidon_app; on a host where that role does not exist yet
# (a fresh host) it is created first WITHOUT login, so the grants restore. 'python3 manage.py db-roles' gives it its login.
# RAD-003: an encrypted *.dump.age needs the operator's age identity (private key), brought to the host only for the
# restore and removed afterwards. Its *.sha256 is checked first; the dump is decrypted into a 0700 temporary directory
# that is always removed. The key path and key material are never printed.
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
DB="${1:-}" FILE="${2:-}" MODE="" IDENTITY=""
case "$DB" in
  poseidon) SERVICES=(web api) ;;
  keycloak) echo "Keycloak is gone (IDENTITY-LOCAL-01): a keycloak-*.dump of an older backup set is not restored" >&2; exit 2 ;;
  *) echo "usage: restore.sh poseidon <file.dump|file.dump.age> [--identity <key file>] [--swap|--verify]" >&2; exit 2 ;;
esac
shift 2 2>/dev/null || shift $#
while (( $# )); do
  case "$1" in
    --swap) [[ -z "$MODE" ]] || { echo "--swap and --verify exclude each other" >&2; exit 2; }; MODE=--swap; shift ;;
    --verify) [[ -z "$MODE" ]] || { echo "--swap and --verify exclude each other" >&2; exit 2; }; MODE=--verify; shift ;;
    --identity) [[ $# -ge 2 ]] || { echo "--identity needs a file" >&2; exit 2; }; IDENTITY="$2"; shift 2 ;;
    *) echo "unknown option: $1" >&2; exit 2 ;;
  esac
done
case "$(basename "$FILE")" in
  "$DB"-*.dump) ENCRYPTED=0 ;;
  "$DB"-*.dump.age) ENCRYPTED=1 ;;
  *) echo "not a complete $DB backup file: $FILE" >&2; exit 2 ;;
esac
[[ -s "$FILE" ]] || { echo "not a complete $DB backup file: $FILE" >&2; exit 2; }
if (( ENCRYPTED )); then
  [[ -n "$IDENTITY" ]] || { echo "an encrypted backup needs --identity <age key file>" >&2; exit 2; }
  [[ -f "$IDENTITY" && -r "$IDENTITY" ]] || { echo "the identity file is not readable; nothing was changed" >&2; exit 2; }
  command -v age > /dev/null || { echo "'age' is not installed; nothing was changed" >&2; exit 2; }
  if [[ -f "$FILE.sha256" ]]; then
    ( cd "$(dirname "$FILE")" && sha256sum -c --status "$(basename "$FILE").sha256" ) \
      || { echo "the backup file does not match its sha256; nothing was changed" >&2; exit 1; }
  else
    say "WARNING no $(basename "$FILE").sha256 next to the backup; the age authentication still checks every block"
  fi
elif [[ -n "$IDENTITY" ]]; then
  echo "--identity is only for *.dump.age files" >&2; exit 2
fi
# The lock of deploy.sh and manage.py: nobody may start or change the application while a database is exchanged.
( umask 077; : >> state/lock )
exec 9<> state/lock
flock -w "${UAT_LOCK_WAIT:-10}" 9 || { echo "refused: another deploy, restore or manage.py command holds the lock" >&2; exit 2; }
TAG="$(cat deployed-tag)"
TS="$(date -u +%Y%m%d%H%M%S)"
NEW="${DB}_restore_${TS}" OLD="${DB}_before_${TS}"

dc() { POSEIDON_TAG="$TAG" docker compose -f compose.uat.yaml "$@"; }
pg() { dc exec -T postgres "$@"; }

DUMP="$FILE"
if (( ENCRYPTED )); then
  # Decrypt once into a private temporary directory (pg_restore reads the file twice). age authenticates every block:
  # a changed or truncated file, or the wrong key, fails here before any database is created.
  PLAIN_DIR="$(umask 077; mktemp -d "${POSEIDON_RESTORE_TMP:-backups}/.restore.XXXXXX")"
  trap 'rm -rf "$PLAIN_DIR"' EXIT
  DUMP="$PLAIN_DIR/poseidon.dump"
  ( umask 077; age -d -i "$IDENTITY" -o "$DUMP" "$FILE" ) > /dev/null 2>&1 \
    || { echo "the backup could not be decrypted with this identity; nothing was changed" >&2; exit 1; }
fi
pg pg_restore --list < "$DUMP" > /dev/null || { echo "the backup file is not readable; nothing was changed" >&2; exit 1; }
# The grants in the dump name poseidon_app: the role must exist (NOLOGIN until 'manage.py db-roles' runs) or pg_restore stops.
pg psql -X -q -v ON_ERROR_STOP=1 -U poseidon -d postgres \
  -c "DO \$\$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'poseidon_app') THEN CREATE ROLE poseidon_app NOLOGIN; END IF; END \$\$" \
  < /dev/null > /dev/null || { echo "the role poseidon_app could not be prepared; nothing was changed" >&2; exit 1; }
pg createdb -U poseidon -O "$DB" -T template0 "$NEW" < /dev/null
if ! pg pg_restore -U poseidon -d "$NEW" --exit-on-error < "$DUMP"; then
  echo "restore FAILED; the live database was not touched" >&2
  pg dropdb -U poseidon --if-exists "$NEW" < /dev/null || echo "remove $NEW by hand" >&2
  exit 1
fi
TABLES="$(pg psql -U poseidon -d "$NEW" -Atc "SELECT count(*) FROM pg_tables WHERE schemaname NOT IN ('pg_catalog','information_schema')" < /dev/null | tr -d '\r')"
[[ "$TABLES" =~ ^[1-9][0-9]*$ ]] || { echo "the restored database $NEW has no tables; the live database was not touched" >&2; exit 1; }
say "restored $FILE into $NEW ($TABLES tables)"

if [[ "$MODE" == --verify ]]; then
  ok=1
  HISTORY="$(pg psql -U poseidon -d "$NEW" -Atc "SELECT count(*) FROM pg_tables WHERE tablename = '__EFMigrationsHistory'" < /dev/null | tr -d '\r')"
  [[ "$HISTORY" =~ ^[1-9][0-9]*$ ]] || { say "VERIFY FAILED: no EF migration history in the restored copy"; ok=0; }
  KEYS="" KEYS_ENCRYPTED=0
  case "$FILE" in
    *.dump.age) if [[ -f "${FILE%.dump.age}.dpkeys.tar.age" ]]; then KEYS="${FILE%.dump.age}.dpkeys.tar.age" KEYS_ENCRYPTED=1; fi ;;
    *.dump) if [[ -f "${FILE%.dump}.dpkeys.tar" ]]; then KEYS="${FILE%.dump}.dpkeys.tar"; fi ;;
  esac
  if [[ -z "$KEYS" ]]; then
    # QA minor 8: a rehearsal without the key ring is not a verified restore (MFA secrets and other protected values would be lost).
    say "VERIFY FAILED: no Data Protection key ring archive next to this backup (older backup set?): protected values (MFA secrets) would be unreadable"
    ok=0
  else
    if (( KEYS_ENCRYPTED )) && [[ -f "$KEYS.sha256" ]]; then
      ( cd "$(dirname "$KEYS")" && sha256sum -c --status "$(basename "$KEYS").sha256" ) || { say "VERIFY FAILED: key ring archive does not match its sha256"; ok=0; }
    fi
    if (( KEYS_ENCRYPTED )); then
      entries=0
      if ( umask 077; age -d -i "$IDENTITY" -o "$PLAIN_DIR/keys.tar" "$KEYS" ) > /dev/null 2>&1; then
        entries="$( { tar -tf "$PLAIN_DIR/keys.tar" 2>/dev/null; } | grep -cE '(^|/)key-[^/]+\.xml$' || true)"
      fi
    else
      entries="$( { tar -tf "$KEYS" 2>/dev/null; } | grep -cE '(^|/)key-[^/]+\.xml$' || true)"
    fi
    # An empty archive still lists "./": at least one Data Protection key file (key-<id>.xml) must be in it.
    [[ "$entries" =~ ^[1-9][0-9]*$ ]] || { say "VERIFY FAILED: the key ring archive cannot be read or holds no key-*.xml"; ok=0; }
  fi
  pg dropdb -U poseidon --if-exists "$NEW" < /dev/null || say "remove $NEW by hand"
  if (( ok )); then
    say "restore VERIFIED: $FILE restores ($TABLES tables, migration history present); the rehearsal copy $NEW was removed"
    exit 0
  fi
  exit 1
fi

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
say "Then re-apply the API database role (INF-01): python3 manage.py db-roles"
say "The application is stopped (${SERVICES[*]}). Start the version that fits this schema:"
say "  POSEIDON_TAG=$TAG docker compose -f compose.uat.yaml up -d web api postgres s3 clamav mailpit"
say "  POSEIDON_TAG=$TAG docker compose -f compose.uat.yaml up -d --force-recreate --no-deps clamav mailpit   # both follow the API container"
