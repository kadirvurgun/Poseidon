#!/usr/bin/env bash
# PostgreSQL backup of the POSEIDON and Keycloak databases (custom format), 14-day retention.
#   bash /opt/poseidon-uat/backup.sh <label>
# A *.dump file is always complete: both are written as *.partial, checked, and renamed together.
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
  rm -f "backups/poseidon-${TS}-${LABEL}.partial" "backups/keycloak-${TS}-${LABEL}.partial"
  if (( code )); then echo "$(date -u +%FT%TZ) backup FAILED ${TS}-${LABEL} (exit $code)" >&2; fi
}
trap finish EXIT

for db in poseidon keycloak; do
  file="backups/${db}-${TS}-${LABEL}.partial"
  pg pg_dump -U poseidon -d "$db" -Fc < /dev/null > "$file"
  # The table of contents must be readable. This does not prove that a restore works (runbook).
  pg pg_restore --list < "$file" > /dev/null
done
for db in poseidon keycloak; do
  mv "backups/${db}-${TS}-${LABEL}.partial" "backups/${db}-${TS}-${LABEL}.dump"
done
find backups -name '*.dump' -mtime +14 -delete
echo "$(date -u +%FT%TZ) backup ok ${TS}-${LABEL}"
