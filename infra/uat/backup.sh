#!/usr/bin/env bash
# PostgreSQL backup of the POSEIDON database (custom format), 14-day retention.
#   bash /opt/poseidon-uat/backup.sh <label>
# IDENTITY-LOCAL-01: accounts, passwords and MFA live in the POSEIDON database; there is no Keycloak database to back up.
# An old keycloak database left on the host (runbook) is not backed up any more.
# A *.dump file is always complete: it is written as *.partial, checked, and then renamed.
# Any error is printed and ends with a non-zero code. Restore: restore.sh (runbook, "Geri yükleme").
set -euo pipefail
cd "${POSEIDON_UAT_HOME:-/opt/poseidon-uat}"
LABEL="${1:-manual}"
[[ "$LABEL" =~ ^[A-Za-z0-9._-]{1,160}$ ]] || { echo "invalid label" >&2; exit 2; }
TAG="$(cat deployed-tag 2>/dev/null || echo none)"
TS="$(date -u +%Y%m%dT%H%M%SZ)"
umask 077
mkdir -p backups
pg() { POSEIDON_TAG="$TAG" docker compose -f compose.uat.yaml exec -T postgres "$@"; }
finish() {
  local code=$?
  rm -f "backups/poseidon-${TS}-${LABEL}.partial"
  if (( code )); then echo "$(date -u +%FT%TZ) backup FAILED ${TS}-${LABEL} (exit $code)" >&2; fi
}
trap finish EXIT

file="backups/poseidon-${TS}-${LABEL}.partial"
pg pg_dump -U poseidon -d poseidon -Fc < /dev/null > "$file"
# The table of contents must be readable. This does not prove that a restore works (runbook).
pg pg_restore --list < "$file" > /dev/null
mv "$file" "backups/poseidon-${TS}-${LABEL}.dump"
find backups -name '*.dump' -mtime +14 -delete
echo "$(date -u +%FT%TZ) backup ok ${TS}-${LABEL}"
