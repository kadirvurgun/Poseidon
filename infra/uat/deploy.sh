#!/usr/bin/env bash
# POSEIDON UAT deploy, run on the VPS as 'deploy' by the UAT deploy workflow:
#   bash /opt/poseidon-uat/incoming/deploy.sh <image-tag> <git-sha>
# The workflow uploads the deploy files of the new build to incoming/, never over the live ones.
# Steps: keep a copy of the live files -> install incoming/ -> pull exact images -> render config ->
# pre-migration backup -> migrate (forward-only) -> first-run synthetic seed -> start -> health check.
# Any failure puts the old files and the previous images back and checks their health again.
# The database is NOT rolled back: it stays at the new schema (restore.sh, runbook).
# Exit: 0 deployed | 1 failed, previous version is running and healthy
#       2 refused, nothing changed | 3 failed and NO healthy version is confirmed: act by hand
# The caller prints our output in a PUBLIC Actions log: container output goes to a 0600 file here, never to stdout.
set -euo pipefail
trap '' HUP PIPE   # a lost SSH session must not stop a rollback half-way
cd "${POSEIDON_UAT_HOME:-/opt/poseidon-uat}"

TAG="${1:?image tag required}"
SHA="${2:?git sha required}"
[[ "$TAG" =~ ^[a-z0-9][a-z0-9._-]{0,127}$ ]] || { echo "invalid tag" >&2; exit 2; }
[[ "$SHA" =~ ^[0-9a-f]{7,40}$ ]] || { echo "invalid sha" >&2; exit 2; }
[[ -f state/initialized ]] || { echo "run: python3 manage.py init ... first" >&2; exit 2; }

PREV="$(cat deployed-tag 2>/dev/null || true)"
DOMAIN="$(grep '^UAT_DOMAIN=' .env | cut -d= -f2)"
UP_LIMIT="${UAT_UP_LIMIT:-300}"           # seconds for one 'compose up', which waits for a healthy API
HEALTH_LIMIT="${UAT_HEALTH_LIMIT:-240}"   # seconds until the outside checks must pass
HEALTH_PAUSE="${UAT_HEALTH_PAUSE:-5}"

SET_FILES=(compose.uat.yaml deploy.sh backup.sh restore.sh manage.py capabilities.json)
SET_DIRS=(postgres-init keycloak/themes)
# Written by 'manage.py render'. They belong to the same set: an older manage.py must get its own files back.
RENDERED=(config/appsettings.Staging.json state/profiles.json)

mkdir -p logs && chmod 700 logs
RUN_LOG="logs/deploy-$(date -u +%Y%m%dT%H%M%SZ)-${TAG}.log"
( umask 077; : >> "$RUN_LOG" )

log() { local line; line="$(date -u +%FT%TZ) $*"; echo "$line" >> deploy-history.log; echo "$line" || true; }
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
theme_hash() { find keycloak/themes -type f -print0 2>/dev/null | sort -z | xargs -0 sha256sum 2>/dev/null | sha256sum | cut -c1-16; }

save_live_set() {
  local p
  rm -rf previous && ( umask 077; mkdir previous ) || return 1
  for p in "${SET_FILES[@]}" "${RENDERED[@]}"; do
    if [[ -f "$p" ]]; then copy_file "$p" "previous/$p" || return 1; fi
  done
  for p in "${SET_DIRS[@]}"; do
    if [[ -d "$p" ]]; then sync_dir "$p" "previous/$p" || return 1; fi
  done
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
  for p in "${SET_FILES[@]}"; do copy_file "incoming/$p" "$p" || return 1; done
  for p in "${SET_DIRS[@]}"; do sync_dir "incoming/$p" "$p" || return 1; done
  rm -rf incoming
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
    if runs_image api "$1" && runs_image web "$1" \
       && [[ "$(URL=/health/live probe -f)" == *alive* ]] \
       && URL=/auth/realms/poseidon/.well-known/openid-configuration probe -f -o /dev/null \
       && [[ "$(URL=/api/v1/companies probe -o /dev/null -w '%{http_code}')" == 401 ]]; then
      return 0
    fi
    (( SECONDS < until )) || return 1
    sleep "$HEALTH_PAUSE"
  done
}

STARTED=0 THEME_CHANGED=0
failed() {
  local recreate=()
  log "deploy FAILED tag=$TAG step=$1"
  { echo "--- containers"; dc "$TAG" ps -a || true
    echo "--- logs"; dc "$TAG" logs --tail 300 api keycloak web || true; } >> "$RUN_LOG" 2>&1 < /dev/null
  echo "container states (service state health exit-code):"
  dc "$TAG" ps -a --format '{{.Service}} {{.State}} {{.Health}} {{.ExitCode}}' 2>/dev/null || true
  echo "details (on the host only, mode 0600): $PWD/$RUN_LOG"
  if [[ -z "$PREV" ]]; then
    log "ROLLBACK not possible: there is no previous version. Nothing healthy is running; act by hand."
    exit 3
  fi
  log "rollback to tag=$PREV (the database keeps its present schema)"
  local files=0 images=0
  restore_live_set >> "$RUN_LOG" 2>&1 || files=1
  if (( STARTED )); then recreate=(--force-recreate); fi   # new containers must read the restored configuration
  up "$PREV" --remove-orphans postgres keycloak || images=1
  if (( THEME_CHANGED )); then up "$PREV" --force-recreate --no-deps keycloak || images=1; fi
  up "$PREV" "${recreate[@]+"${recreate[@]}"}" --no-deps api web || images=1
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
if [[ -d incoming ]]; then
  for p in "${SET_FILES[@]}"; do [[ -f "incoming/$p" ]] || { echo "incoming/ is incomplete: $p" >&2; exit 2; }; done
  for p in "${SET_DIRS[@]}"; do [[ -d "incoming/$p" ]] || { echo "incoming/ is incomplete: $p" >&2; exit 2; }; done
  INCOMING=1
fi

log "deploy start tag=$TAG sha=$SHA prev=${PREV:-none}"
save_live_set || { log "deploy REFUSED: the live files could not be copied to previous/"; exit 2; }
if (( INCOMING )); then
  install_incoming || failed "install files"
else
  log "WARN no incoming/ directory: files copied over the live ones by hand cannot be rolled back"
fi
# SKIP_PULL=1: images were built locally on this host (first bring-up before the workflow is on main).
if [[ "${SKIP_PULL:-0}" != 1 ]]; then
  quiet dc "$TAG" --profile ops pull web api migrator || failed "pull"
fi
python3 manage.py render 2>> "$RUN_LOG" || failed "render"

up "$TAG" postgres || failed "start postgres"
if [[ -n "$PREV" ]]; then
  if [[ -z "$(find backups -name 'poseidon-*-nightly.dump' -mtime -2 2>/dev/null | head -n 1)" ]]; then
    log "WARN no nightly backup in the last two days; see backup.log"
  fi
  quiet bash backup.sh "pre-${TAG}" || failed "backup"
fi

log "migrate"
quiet dc "$TAG" --profile ops run --rm -T migrator || failed "migrate"

if [[ ! -f state/seeded ]]; then
  # Synthetic seed + FICTIONAL demo drafts (no decisions, verifications, signatures or credentials).
  # The migrator only allows these in Development/Test; this is the documented UAT exception.
  log "first-run synthetic seed"
  for kind in --seed --demo-fixtures; do
    quiet dc "$TAG" --profile ops run --rm -T -e DOTNET_ENVIRONMENT=Development migrator "$kind" /app/backend/seed/synthetic-demo.json \
      || failed "seed"
  done
  date -u +%FT%TZ > state/seeded
fi

STARTED=1
up "$TAG" --remove-orphans web api keycloak postgres || failed "start"
# Keycloak serves theme resources from a gzip cache inside the container (data/tmp) that survives a
# restart: recreate the container only when the mounted theme files changed.
THEME_HASH="$(theme_hash)"
if [[ "$THEME_HASH" != "$(cat state/theme-hash 2>/dev/null || true)" ]]; then
  log "login theme changed: recreating keycloak"
  THEME_CHANGED=1
  up "$TAG" --force-recreate --no-deps keycloak || failed "recreate keycloak"
fi
healthy "$TAG" || failed "health check"

echo "$THEME_HASH" > state/theme-hash
echo "$TAG" > deployed-tag
echo "$SHA" > deployed-sha
log "deploy ok tag=$TAG"
# The version is live: nothing below may turn the deploy red.
quiet python3 manage.py branding || log "WARN realm branding not applied"
quiet docker image prune -af --filter "until=168h" || true
find logs -name 'deploy-*.log' -mtime +30 -delete || true
# Nightly backup at 02:30 UTC (idempotent). Result and errors go to backup.log.
# (crontab -l fails when no crontab exists yet; grep -v fails on empty input.)
{ crontab -l 2>/dev/null | grep -v 'poseidon-uat/backup.sh' || true
  echo '30 2 * * * bash /opt/poseidon-uat/backup.sh nightly >> /opt/poseidon-uat/backup.log 2>&1'; } | crontab - \
  || log "WARN nightly backup is not scheduled"
exit 0
