#!/usr/bin/env bash
# PostgreSQL backup of the POSEIDON database (custom format), 14-day local retention.
#   bash /opt/poseidon-uat/backup.sh <label>
# IDENTITY-LOCAL-01: accounts, passwords and MFA live in the POSEIDON database; there is no Keycloak database to back up.
# An old keycloak database left on the host (runbook) is not backed up any more.
# A finished backup file is always complete: it is written as *.partial, checked, and then renamed.
# Any error is printed and ends with a non-zero code. Restore: restore.sh (runbook, "Geri yükleme").
#
# RAD-003 encryption at rest (public-key): when backup-recipients.txt (POSEIDON_BACKUP_RECIPIENTS) holds age X25519
# public keys, the dump is streamed through 'age -R' and only *.dump.age (+ *.sha256) is written. The private key is
# kept OFFLINE by the operator; this host can make backups but cannot read them. Without recipients the old plaintext
# *.dump is written with a 'backup_unencrypted' warning; POSEIDON_BACKUP_REQUIRE_ENCRYPTION=1 makes that a failure.
# RAD-003 isolation: POSEIDON_BACKUP_OFFSITE=rclone:<remote>:<path> or rsync:<[user@]host>:<path> copies the ENCRYPTED
# file off the host (plaintext is never copied). Credentials stay in the operator's rclone/ssh configuration.
# Exit: 0 ok | 1 backup failed (no new file) | 2 refused (bad label, encryption required but not configured)
#       4 local backup ok, off-host copy FAILED or refused (the local file is kept)
set -euo pipefail
cd "${POSEIDON_UAT_HOME:-/opt/poseidon-uat}"
LABEL="${1:-manual}"
[[ "$LABEL" =~ ^[A-Za-z0-9._-]{1,160}$ ]] || { echo "invalid label" >&2; exit 2; }
TAG="$(cat deployed-tag 2>/dev/null || echo none)"
TS="$(date -u +%Y%m%dT%H%M%SZ)"
# Settings for cron and deploy runs: backup.env holds POSEIDON_BACKUP_*=value lines (read, never sourced).
# A variable already set in the environment wins.
if [[ -f backup.env ]]; then
  while IFS='=' read -r key value || [[ -n "$key" ]]; do
    [[ "$key" =~ ^POSEIDON_BACKUP_(RECIPIENTS|REQUIRE_ENCRYPTION|OFFSITE|OFFSITE_RETENTION_DAYS)$ ]] || continue
    [[ -n "${!key:-}" ]] || export "$key=${value%$'\r'}"
  done < backup.env
fi
RECIPIENTS="${POSEIDON_BACKUP_RECIPIENTS:-backup-recipients.txt}"
OFFSITE="${POSEIDON_BACKUP_OFFSITE:-}"
OFFSITE_DAYS="${POSEIDON_BACKUP_OFFSITE_RETENTION_DAYS:-90}"
AGE_HEADER='age-encryption.org/v1'
umask 077
mkdir -p backups
pg() { POSEIDON_TAG="$TAG" docker compose -f compose.uat.yaml exec -T postgres "$@"; }
BASE="backups/poseidon-${TS}-${LABEL}"
finish() {
  local code=$?
  rm -f "${BASE}.partial" "${BASE}.dump.age.partial"
  if (( code == 4 )); then echo "$(date -u +%FT%TZ) backup ok ${TS}-${LABEL}, offsite FAILED (exit 4)" >&2
  elif (( code )); then echo "$(date -u +%FT%TZ) backup FAILED ${TS}-${LABEL} (exit $code)" >&2; fi
}
trap finish EXIT

# A recipients file counts when it has at least one 'age1...' line (comments and blank lines are ignored).
recipients_configured() { [[ -f "$RECIPIENTS" ]] && grep -Eq '^[[:space:]]*age1[0-9a-z]+[[:space:]]*$' "$RECIPIENTS"; }

if recipients_configured; then
  command -v age > /dev/null || { echo "backup_encryption_unavailable: recipients are configured but 'age' is not installed" >&2; exit 1; }
  # Only well-formed X25519 recipients; anything else (ssh keys, a pasted private key) is refused, never printed.
  if grep -Ev '^[[:space:]]*(#.*)?$' "$RECIPIENTS" | grep -Evq '^[[:space:]]*age1[0-9a-z]+[[:space:]]*$'; then
    echo "backup_recipients_invalid: only age X25519 public keys (age1...) are accepted" >&2; exit 2
  fi
  file="${BASE}.dump.age.partial"
  pg pg_dump -U poseidon -d poseidon -Fc < /dev/null | age -R "$RECIPIENTS" > "$file"
  # The table of contents cannot be checked here: this host holds no private key (by design). Checked instead:
  # the file is not empty and starts with the age header. The restore rehearsal (runbook) proves the content.
  [[ -s "$file" && "$(head -n 1 "$file")" == "$AGE_HEADER" ]] || { echo "backup_encryption_output_invalid" >&2; exit 1; }
  final="${BASE}.dump.age"
  mv "$file" "$final"
  ( cd backups && sha256sum "$(basename "$final")" > "$(basename "$final").sha256" )
  echo "age-x25519 $TS" > backups/encryption-status
  ENCRYPTED=1
else
  if [[ "${POSEIDON_BACKUP_REQUIRE_ENCRYPTION:-0}" == 1 ]]; then
    echo "backup_encryption_required: no age recipient in $RECIPIENTS; no backup was written" >&2; exit 2
  fi
  echo "WARNING backup_unencrypted: no age recipient in $RECIPIENTS; the dump is stored in plaintext on this host" >&2
  file="${BASE}.partial"
  pg pg_dump -U poseidon -d poseidon -Fc < /dev/null > "$file"
  # The table of contents must be readable. This does not prove that a restore works (runbook).
  pg pg_restore --list < "$file" > /dev/null
  final="${BASE}.dump"
  mv "$file" "$final"
  echo "unencrypted $TS" > backups/encryption-status
  ENCRYPTED=0
fi
find backups \( -name '*.dump' -o -name '*.dump.age' -o -name '*.dump.age.sha256' \) -mtime +14 -delete
echo "$(date -u +%FT%TZ) backup ok ${TS}-${LABEL}$( (( ENCRYPTED )) && echo ' encrypted=age' || echo ' encrypted=no')"

[[ -n "$OFFSITE" ]] || exit 0
# Off-host copy. The target is never printed (it may name a host); tool output goes to a 0600 log on this host.
if (( ! ENCRYPTED )); then
  echo "offsite_refused_plaintext: only encrypted backups are copied off the host" >&2; exit 4
fi
[[ "$OFFSITE_DAYS" =~ ^[1-9][0-9]{0,3}$ ]] || { echo "offsite_retention_invalid" >&2; exit 4; }
mkdir -p logs
OFFSITE_LOG="logs/backup-offsite-${TS}.log"
: >> "$OFFSITE_LOG"
case "$OFFSITE" in
  rclone:*)
    dest="${OFFSITE#rclone:}"
    [[ "$dest" =~ ^[A-Za-z0-9_.-]+:[A-Za-z0-9_./-]*$ ]] || { echo "offsite_target_invalid" >&2; exit 4; }
    command -v rclone > /dev/null || { echo "offsite_tool_unavailable: rclone" >&2; exit 4; }
    if ! rclone copy --no-traverse "$final" "$dest" >> "$OFFSITE_LOG" 2>&1 < /dev/null \
      || ! rclone copy --no-traverse "${final}.sha256" "$dest" >> "$OFFSITE_LOG" 2>&1 < /dev/null; then
      echo "offsite_copy_failed (rclone); see $OFFSITE_LOG" >&2; exit 4
    fi
    # Separate off-host retention; only our own encrypted files are considered.
    rclone delete --min-age "${OFFSITE_DAYS}d" --include 'poseidon-*.dump.age' --include 'poseidon-*.dump.age.sha256' "$dest" \
      >> "$OFFSITE_LOG" 2>&1 < /dev/null || { echo "offsite_retention_failed (rclone); see $OFFSITE_LOG" >&2; exit 4; }
    ;;
  rsync:*)
    dest="${OFFSITE#rsync:}"
    [[ "$dest" =~ ^([A-Za-z0-9_.-]+@)?[A-Za-z0-9_.-]+:[A-Za-z0-9_./~-]+$ ]] || { echo "offsite_target_invalid" >&2; exit 4; }
    command -v rsync > /dev/null || { echo "offsite_tool_unavailable: rsync" >&2; exit 4; }
    # rsync cannot age files on the target: its retention is a job on the target host (runbook).
    rsync -t -e 'ssh -o BatchMode=yes' "$final" "${final}.sha256" "$dest" >> "$OFFSITE_LOG" 2>&1 < /dev/null \
      || { echo "offsite_copy_failed (rsync); see $OFFSITE_LOG" >&2; exit 4; }
    ;;
  *) echo "offsite_target_invalid: use rclone:<remote>:<path> or rsync:<host>:<path>" >&2; exit 4 ;;
esac
find logs -name 'backup-offsite-*.log' -mtime +30 -delete || true
echo "$(date -u +%FT%TZ) offsite ok ${TS}-${LABEL} (${OFFSITE%%:*})"
