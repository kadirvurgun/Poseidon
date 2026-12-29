#!/usr/bin/env bash
# POSEIDON UAT deploy, run on the VPS as 'deploy' by the UAT deploy workflow:
#   bash /opt/poseidon-uat/incoming-<run>/deploy.sh <image-tag> <git-sha>
# The workflow uploads the deploy files of the new build to a directory of its own, never over the live ones; the script
# installs the directory it was started from when its name begins with 'incoming'.
# Steps: take the lock -> keep a copy of the live files -> install the upload -> pull exact images -> render config ->
# file secrets + crew key + mail login -> pre-migration backup -> migrate (forward-only) -> first-run synthetic seed -> file storage -> start -> health check.
# Any failure puts the old files and the previous images back and checks their health again.
# The database is NOT rolled back: it stays at the new schema (restore.sh, runbook).
# Exit: 0 deployed | 1 failed, previous version is running and healthy
#       2 refused, nothing changed | 3 failed and NO healthy version is confirmed: act by hand
# The caller prints our output in a PUBLIC Actions log: container output goes to a 0600 file here, never to stdout.
set -euo pipefail
trap '' HUP PIPE   # a lost SSH session must not stop a rollback half-way
say() { echo "$@" 2>/dev/null || true; }   # nor may output that nobody reads any more
# A closed standard descriptor would be given to the next opened file: point it at /dev/null.
{ true >&1; } 2>/dev/null || exec > /dev/null
{ true >&2; } 2>/dev/null || exec 2> /dev/null
SOURCE="$(basename "$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)")"
cd "${POSEIDON_UAT_HOME:-/opt/poseidon-uat}"

TAG="${1:?image tag required}"
SHA="${2:?git sha required}"
[[ "$TAG" =~ ^[a-z0-9][a-z0-9._-]{0,127}$ ]] || { echo "invalid tag" >&2; exit 2; }
[[ "$SHA" =~ ^[0-9a-f]{7,40}$ ]] || { echo "invalid sha" >&2; exit 2; }
[[ -f state/initialized ]] || { echo "run: python3 manage.py init ... first" >&2; exit 2; }

# One change at a time: deploy.sh, restore.sh and the changing manage.py commands share this lock. 'manage.py' started from
# here inherits descriptor 9, and with it the lock (POSEIDON_LOCK_FD).
( umask 077; : >> state/lock )
exec 9<> state/lock
flock -w "${UAT_LOCK_WAIT:-600}" 9 || { echo "refused: another deploy, restore or manage.py command holds the lock" >&2; exit 2; }
export POSEIDON_LOCK_FD=9

PREV="$(cat deployed-tag 2>/dev/null || true)"
DOMAIN="$(grep '^UAT_DOMAIN=' .env | cut -d= -f2)"
UP_LIMIT="${UAT_UP_LIMIT:-300}"           # seconds for one 'compose up', which waits for a healthy API
HEALTH_LIMIT="${UAT_HEALTH_LIMIT:-240}"   # seconds until the outside checks must pass
HEALTH_PAUSE="${UAT_HEALTH_PAUSE:-5}"

# app-role.sql (INF-01): the least-privilege API role; 'manage.py db-roles' applies it after every migration.
SET_FILES=(compose.uat.yaml deploy.sh backup.sh restore.sh manage.py app-role.sql capabilities.json)
# IDENTITY-LOCAL-01: no Keycloak (theme, realm) and no postgres-init any more. Their old copies stay on the host untouched,
# so a rollback to a version from before can still start its Keycloak.
SET_DIRS=(clamav)
# Written by 'manage.py render'. They belong to the same set: an older manage.py must get its own files back.
RENDERED=(config/appsettings.Staging.json state/profiles.json)

mkdir -p logs && chmod 700 logs
RUN_LOG="logs/deploy-$(date -u +%Y%m%dT%H%M%SZ)-${TAG}.log"
( umask 077; : >> "$RUN_LOG" )

log() { local line; line="$(date -u +%FT%TZ) $*"; { echo "$line" >> deploy-history.log; } 2>/dev/null || true; say "$line"; }
dc() { POSEIDON_TAG="$1" docker compose -f compose.uat.yaml "${@:2}"; }
quiet() { "$@" >> "$RUN_LOG" 2>&1 < /dev/null; }
up() { POSEIDON_TAG="$1" quiet timeout -k 30 "$UP_LIMIT" docker compose -f compose.uat.yaml up -d "${@:2}"; }

copy_file() { mkdir -p "$(dirname "$2")" && cp -p "$1" "$2.new" && mv -f "$2.new" "$2"; }
# Directories are bind-mounted into running containers: change the files in place, never replace the directory.
sync_dir() {
  local f
  mkdir -p "$2" && cp -a "$1/." "$2/" || return 1
  while IFS= read -r -d '' f; do
    [[ -e "$1/$f" ]] || rm -f "$2/$f"
  done < <(cd "$2" && find . -type f -print0)
}

save_live_set() {
  local p
  rm -rf previous.new && ( umask 077; mkdir previous.new ) || return 1
  for p in "${SET_FILES[@]}" "${RENDERED[@]}"; do
    if [[ -f "$p" ]]; then copy_file "$p" "previous.new/$p" || return 1; fi
  done
  for p in "${SET_DIRS[@]}"; do
    if [[ -d "$p" ]]; then sync_dir "$p" "previous.new/$p" || return 1; fi
  done
  rm -rf previous && mv previous.new previous
}
restore_live_set() {
  local p ok=0
  for p in "${SET_FILES[@]}" "${RENDERED[@]}"; do
    if [[ -f "previous/$p" ]]; then copy_file "previous/$p" "$p" || ok=1; else rm -f "$p" || ok=1; fi
  done
  for p in "${SET_DIRS[@]}"; do
    if [[ -d "previous/$p" ]]; then sync_dir "previous/$p" "$p" || ok=1; fi
  done
  return "$ok"
}
install_incoming() {
  local p
  for p in "${SET_FILES[@]}"; do copy_file "$SOURCE/$p" "$p" || return 1; done
  for p in "${SET_DIRS[@]}"; do sync_dir "$SOURCE/$p" "$p" || return 1; done
  rm -rf "$SOURCE"
}

has_service() { grep -q "^  $1:" compose.uat.yaml 2>/dev/null; }   # of the live compose file
# clamd and Mailpit live in the API container's network namespace (the API scans on 127.0.0.1:3310 and sends mail to
# 127.0.0.1:1025). A new API container leaves them in a dead namespace: recreate each one that does not point at it.
follow_api() {   # <tag> <service>...
  local api_id id s
  api_id="$(dc "$1" ps -q api 2>/dev/null || true)"
  [[ -n "$api_id" ]] || return 0
  for s in "${@:2}"; do
    has_service "$s" || continue
    id="$(dc "$1" ps -q "$s" 2>/dev/null || true)"
    if [[ -z "$id" || "$(docker inspect -f '{{.HostConfig.NetworkMode}}' "$id" 2>/dev/null)" != "container:$api_id"* ]]; then
      log "$s joins the current api container"
      up "$1" --force-recreate --no-deps "$s" || return 1
    fi
  done
}
probe() { curl -sS --max-time 10 --resolve "${DOMAIN}:443:127.0.0.1" "$@" "https://${DOMAIN}${URL}" 2>/dev/null; }
runs_image() {   # <service> <tag>: an old container that kept running must not count as the new version
  local id; id="$(dc "$2" ps -q "$1" 2>/dev/null)"
  [[ -n "$id" ]] && [[ "$(docker inspect -f '{{.Config.Image}}' "$id" 2>/dev/null)" == *"/poseidon-$1:$2" ]]
}
healthy() {
  local until=$((SECONDS + HEALTH_LIMIT))
  while :; do
    # /health/live says only that the process runs. The product has no readiness endpoint, but it must store an
    # audit record before it refuses an anonymous read: 401 = the database accepted a write, 503 = it did not.
    # Each such request leaves two audit events (the refused read and the refused access).
    if runs_image api "$1" && runs_image web "$1" \
       && [[ "$(URL=/health/live probe -f)" == *alive* ]] \
       && [[ "$(URL=/api/v1/companies probe -o /dev/null -w '%{http_code}')" == 401 ]]; then
      return 0
    fi
    (( SECONDS < until )) || return 1
    sleep "$HEALTH_PAUSE"
  done
}

STARTED=0 ACTIVE=0
# state/deploying says: the live files may be a mixture and previous/ holds the last set that worked. It is written before
# the first live file changes and removed only when one complete set is live again.
failed() {
  local recreate=()
  ACTIVE=0
  set +e   # every step below must be tried, whatever happens to the one before
  log "deploy FAILED tag=$TAG step=$1"
  { echo "--- containers"; dc "$TAG" ps -a || true
    echo "--- logs"; dc "$TAG" logs --tail 300 api mailpit web || true; } >> "$RUN_LOG" 2>&1 < /dev/null
  say "container states (service state health exit-code):"
  say "$(dc "$TAG" ps -a --format '{{.Service}} {{.State}} {{.Health}} {{.ExitCode}}' 2>/dev/null < /dev/null)"
  say "details (on the host only, mode 0600): $PWD/$RUN_LOG"
  if [[ -z "$PREV" ]]; then
    rm -f state/deploying   # there is no earlier set to protect
    log "ROLLBACK not possible: there is no previous version. Nothing healthy is running; act by hand."
    exit 3
  fi
  log "rollback to tag=$PREV (the database keeps its present schema)"
  local files=0 images=0
  restore_live_set >> "$RUN_LOG" 2>&1 || files=1
  if (( STARTED )); then recreate=(--force-recreate); fi   # new containers must read the restored configuration
  if (( ! files )); then rm -f state/deploying; fi
  # --remove-orphans: services the previous set does not know (mailpit before IDENTITY-LOCAL-01) are removed.
  up "$PREV" --remove-orphans postgres || images=1
  # A set from before IDENTITY-LOCAL-01 signs in through Keycloak: start it again (its files stayed on the host).
  if has_service keycloak; then up "$PREV" --no-deps keycloak || images=1; fi
  up "$PREV" "${recreate[@]+"${recreate[@]}"}" --no-deps api web || images=1
  if (( STARTED )); then follow_api "$PREV" clamav mailpit || images=1; fi   # only a recreated API moves them
  if healthy "$PREV"; then
    if (( files )); then
      log "ROLLBACK INCOMPLETE: tag=$PREV is healthy, but not every old file came back; compare with $PWD/previous"
      exit 3
    fi
    if (( images )); then log "WARN compose reported an error during the rollback; the health check passed"; fi
    log "ROLLBACK OK: the previous version tag=$PREV is running and healthy"
    exit 1
  fi
  log "ROLLBACK FAILED: tag=$PREV is not healthy either. UAT is down; act by hand."
  exit 3
}

INCOMING=0
if [[ "$SOURCE" == incoming* ]]; then
  for p in "${SET_FILES[@]}"; do [[ -f "$SOURCE/$p" ]] || { echo "$SOURCE/ is incomplete: $p" >&2; exit 2; }; done
  for p in "${SET_DIRS[@]}"; do [[ -d "$SOURCE/$p" ]] || { echo "$SOURCE/ is incomplete: $p" >&2; exit 2; }; done
  INCOMING=1
fi

# INF-02: the pre-deploy backup below must be able to run. Checked here, before any file changes, with the backup.sh of the
# upload (the live one may be older and would take '--check' for a label). Without an age recipient, backups are refused unless
# POSEIDON_BACKUP_ALLOW_UNENCRYPTED=1 is set on purpose (backup.env).
if [[ -n "$PREV" ]]; then
  CHECK_FROM=.; (( INCOMING )) && CHECK_FROM="$SOURCE"
  if ! check_out="$(bash "$CHECK_FROM/backup.sh" --check 2>&1 < /dev/null)"; then
    log "deploy REFUSED: backups are not configured: $(printf '%s' "$check_out" | grep -Eo '^[a-z_]+' | head -n 1)"
    log "see docs/operations/uat-deployment.md, 'Şifreli ve sunucu dışı yedek'"
    exit 2
  fi
fi

log "deploy start tag=$TAG sha=$SHA prev=${PREV:-none}"
INTERRUPTED=0
if [[ -f state/deploying ]]; then
  read -r was_tag was_prev < state/deploying || true
  # A deploy that ended after it recorded its version was complete, only its marker is left.
  if [[ "${was_tag:-}" != "$PREV" || "${was_prev:-}" == "${was_tag:-}" ]]; then INTERRUPTED=1; fi
fi
if (( INTERRUPTED )); then
  [[ -d previous ]] || { log "deploy REFUSED: an earlier deploy was interrupted and previous/ is missing; compare the files by hand"; exit 2; }
  (( INCOMING )) || { log "deploy REFUSED: an earlier deploy was interrupted; upload the files again and start the uploaded deploy.sh"; exit 2; }
  log "WARN an earlier deploy (tag=${was_tag:-unknown}) was interrupted: previous/ keeps the last set that worked"
  STARTED=1   # its containers may be running: a rollback must recreate them
else
  save_live_set || { log "deploy REFUSED: the live files could not be copied to previous/"; exit 2; }
fi
echo "$TAG ${PREV:-none}" > state/deploying.new && mv -f state/deploying.new state/deploying
ACTIVE=1
trap 'code=$?; if (( ACTIVE )); then failed "unexpected end (exit $code)"; fi' EXIT
if (( INCOMING )); then
  install_incoming || failed "install files"
else
  log "WARN not started from an incoming directory: files copied over the live ones by hand cannot be rolled back"
fi
# PO-UAT2: secrets of the evidence-file storage (MinIO root pair, the same pair for the API). Created once, never rotated.
# compose reads secrets/s3.env and secrets/files.env, so they must exist before the first compose command.
quiet python3 manage.py files-secrets < /dev/null || failed "file secrets"
# UAT4: the crew identity/profile key (AES-256, base64) in secrets/crew.env. Created once, never rotated or printed: crew names
# and personal fields written with it cannot be read without it. compose reads the file, so it must exist before compose runs.
quiet python3 manage.py crew-secrets < /dev/null || failed "crew key"
# Copilot provider settings (secrets/copilot.env): created with the test provider; an operator's stored key is kept.
quiet python3 manage.py copilot-secrets < /dev/null || failed "copilot settings"
# IDENTITY-LOCAL-01: the login of the Mailpit mailbox UI (secrets/mail.env). Created once; compose reads it.
quiet python3 manage.py mail-secrets < /dev/null || failed "mail secrets"
# INF-01: the API's least-privilege database login (secrets/app-db.env). Created once; compose reads it.
quiet python3 manage.py app-db-secrets < /dev/null || failed "app database login"
# SKIP_PULL=1: images were built locally on this host (first bring-up before the workflow is on main).
if [[ "${SKIP_PULL:-0}" != 1 ]]; then
  quiet dc "$TAG" --profile ops pull web api migrator s3 clamav mailpit || failed "pull"
fi
RENDER="$(python3 manage.py render 2>> "$RUN_LOG" < /dev/null)" || failed "render"
say "$RENDER"

# A recreated PostgreSQL (changed compose file) needs a moment: the backup below must not run before it is healthy.
up "$TAG" --wait postgres || failed "start postgres"
if [[ -n "$PREV" ]]; then
  if [[ -z "$(find backups \( -name 'poseidon-*-nightly.dump' -o -name 'poseidon-*-nightly.dump.age' \) -mtime -2 2>/dev/null | head -n 1)" ]]; then
    log "WARN no nightly backup in the last two days; see backup.log"
  fi
  # RAD-003: exit 4 = the local backup is complete but its off-host copy failed; that alone does not stop a deploy.
  backup_code=0
  quiet bash backup.sh "pre-${TAG}" || backup_code=$?
  if (( backup_code == 4 )); then log "WARN pre-deploy backup is local only: its off-host copy failed (logs/backup-offsite-*.log)"
  elif (( backup_code )); then failed "backup"; fi
fi

log "migrate"
quiet dc "$TAG" --profile ops run --rm -T migrator || failed "migrate"
# Synthetic seed switch (security hardening 25.12.2026): Staging + POSEIDON_UAT_SYNTHETIC_SEED; the migrator never runs as the Development environment.
# The migrator refuses the switch in Production and in every environment but Staging (SyntheticSeedPolicy).
UAT_SEED_ENV=(-e DOTNET_ENVIRONMENT=Staging -e POSEIDON_UAT_SYNTHETIC_SEED=synthetic-only)

if [[ ! -f state/seeded ]]; then
  # Synthetic seed + FICTIONAL demo drafts (no decisions, verifications, signatures or credentials).
  # The migrator allows these in Development/Test, and in Staging only with the explicit UAT switch (never in Production).
  log "first-run synthetic seed"
  for kind in --seed --demo-fixtures; do
    quiet dc "$TAG" --profile ops run --rm -T "${UAT_SEED_ENV[@]}" migrator "$kind" /app/backend/seed/synthetic-demo.json \
      || failed "seed"
  done
  date -u +%FT%TZ > state/seeded
fi
# U-13/U-18: a later set of FICTIONAL test data (more vessels with different flag/GT/type profiles, unverified particulars,
# incomplete module records for the dashboards). Every step is add-missing and keeps operator edits, so it runs once per
# set name, also on a database that was seeded by an older build.
SEED_SET="fleet-v2"   # v2 (PO-UAT2): Active synthetic operator, Draft people/crew, equipment, voyage, tow gear
if [[ "$(cat state/seed-set 2>/dev/null || true)" != "$SEED_SET" ]]; then
  log "synthetic seed set $SEED_SET"
  for manifest in synthetic-demo.json synthetic-fleet.json; do
    for kind in --seed --demo-fixtures; do
      quiet dc "$TAG" --profile ops run --rm -T "${UAT_SEED_ENV[@]}" migrator "$kind" "/app/backend/seed/$manifest" \
        || failed "seed set"
    done
  done
  echo "$SEED_SET" > state/seed-set
fi

# INF-01: role poseidon_app and exactly its rights, also on the tables of the migration above, before the API starts with it.
POSEIDON_TAG="$TAG" quiet python3 manage.py db-roles < /dev/null || failed "database roles"

# PO-UAT2: the versioned evidence bucket. MinIO keeps its data in the s3-data volume; 'storage' is idempotent.
up "$TAG" s3 || failed "start s3"
quiet python3 manage.py storage < /dev/null || failed "file storage"

STARTED=1
# --remove-orphans also removes the Keycloak container of a version from before IDENTITY-LOCAL-01. Its database stays
# (runbook: drop it by hand once nobody needs a rollback to such a version).
up "$TAG" --remove-orphans web api postgres s3 clamav mailpit || failed "start"
follow_api "$TAG" clamav mailpit || failed "api namespace"
healthy "$TAG" || failed "health check"

echo "$SHA" > deployed-sha
echo "$TAG" > deployed-tag
ACTIVE=0
rm -f state/deploying
log "deploy ok tag=$TAG"
# The version is live: nothing below may turn the deploy red.
quiet docker image prune -af --filter "until=168h" || true
find logs -name 'deploy-*.log' -mtime +30 -delete || true
find . -maxdepth 1 -type d -name 'incoming*' -mtime +1 -exec rm -rf {} + || true   # uploads that were never installed
# Nightly backup at 02:30 UTC (idempotent). Result and errors go to backup.log.
# (crontab -l fails when no crontab exists yet; grep -v fails on empty input.)
{ crontab -l 2>/dev/null | grep -v 'poseidon-uat/backup.sh' || true
  echo '30 2 * * * bash /opt/poseidon-uat/backup.sh nightly >> /opt/poseidon-uat/backup.log 2>&1'; } | crontab - \
  || log "WARN nightly backup is not scheduled"
exit 0
