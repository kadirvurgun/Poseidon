"""UAT host scripts and release gate: deploy.sh, backup.sh, restore.sh against a stub docker; the workflow file; verify_release.py.
Nothing here opens a connection or starts a container."""
import importlib.util
import json
import os
import re
import shutil
import stat
import subprocess
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
UAT = ROOT / 'infra/uat'
WORKFLOW = (ROOT / '.github/workflows/uat-deploy.yml').read_text(encoding='utf-8')
BASH = r'C:\Program Files\Git\bin\bash.exe' if os.name == 'nt' else shutil.which('bash')
OLD, NEW, SHA = 'uat-20261201-aaaaaaa', 'uat-20261204-bbbbbbb', 'b' * 40
LEAK = 'container-log-line-that-must-stay-on-the-host'

# Keeps what runs in stub/running-<service>. BROKEN_TAGS: their API never starts. Files below stub/ switch single failures.
DOCKER = r'''#!/usr/bin/env bash
S="$POSEIDON_UAT_HOME/stub"
echo "${POSEIDON_TAG:-} $*" >> "$S/calls"
if [[ "$1" == inspect ]]; then cat "$S/running-${@: -1}"; exit 0; fi
[[ "$1" == compose ]] || exit 0
shift 3
[[ "$1" == --profile ]] && shift 2
cmd="$1"; shift
broken() { [[ " ${BROKEN_TAGS:-} " == *" $POSEIDON_TAG "* ]]; }
case "$cmd" in
  pull)
    for signal in KILL TERM; do if [[ -f "$S/signal-$signal" ]]; then rm "$S/signal-$signal"; kill "-$signal" "$PPID"; fi; done
    [[ ! -f "$S/fail-pull" ]] ;;
  run) echo "LEAK"; [[ ! -f "$S/fail-migrate" ]] ;;
  logs) echo "LEAK" ;;
  ps) if [[ "$1" == -q ]]; then if [[ -f "$S/running-$2" ]]; then echo "$2"; fi; elif [[ "$*" == *format* ]]; then echo "api exited  139"; else echo "LEAK"; fi ;;
  up)
    if [[ "$*" == *"--force-recreate --no-deps mailpit"* ]]; then [[ ! -f "$S/fail-mailpit-$POSEIDON_TAG" ]]; exit; fi
    if [[ " $* " == *" api "* ]]; then
      echo "registry/poseidon-api:$POSEIDON_TAG" > "$S/running-api"
      echo "registry/poseidon-web:$POSEIDON_TAG" > "$S/running-web"
      cp config/appsettings.Staging.json "$S/api-config"
      if broken; then rm "$S/running-web"; exit 1; fi
    fi ;;
  exec)
    shift 2
    echo "$*" >> "$S/pg"
    case "$1" in
      pg_dump) [[ ! -f "$S/fail-dump-$5" ]] || { echo "partial"; exit 1; }; echo "DUMP $5" ;;
      pg_restore) input="$(cat)"; if [[ "$2" == --list ]]; then [[ "$input" == DUMP* ]]; else [[ ! -f "$S/fail-restore" ]]; fi ;;
      psql) if [[ "$*" == *pg_tables* ]]; then echo 42; else cat >> "$S/sql"; [[ ! -f "$S/fail-swap" ]]; fi ;;
    esac ;;
esac
'''.replace('LEAK', LEAK)
CURL = r'''#!/usr/bin/env bash
S="$POSEIDON_UAT_HOME/stub"
tag="$(sed 's/.*://' "$S/running-api" 2>/dev/null)"
[[ -n "$tag" && " ${BROKEN_TAGS:-} " != *" $tag "* ]] || exit 7
case "${@: -1}" in
  */health/live) echo alive ;;
  */api/v1/companies) if [[ -f "$S/database-broken-$tag" ]]; then printf 503; else printf 401; fi ;;
esac
'''
# Stands in for manage.py: 'render' writes what the capabilities say, so a test sees whose set is live.
PYTHON = r'''#!/usr/bin/env bash
echo "$*" >> "$POSEIDON_UAT_HOME/stub/manage"
if [[ "$2" == render ]]; then
  [[ ! -f "$POSEIDON_UAT_HOME/stub/fail-render" ]] || { echo "LEAK" >&2; exit 1; }
  mkdir -p config; echo "config of $(cat capabilities.json)" > config/appsettings.Staging.json
  echo "profiles of $(cat capabilities.json)" > state/profiles.json
fi
'''.replace('LEAK', LEAK)
# RAD-003 stand-ins. 'age' rot13s the body under a real age header; decryption needs the stub private key.
# rclone/rsync log their arguments and print a credential-like line that must stay in the 0600 log on the host.
AGE_KEY = 'AGE-SECRET-KEY-1STUBPRIVATEKEYTHATMUSTNEVERBEPRINTED'
AGE_RECIPIENT = 'age1' + 'q' * 58
AGE = r'''#!/usr/bin/env bash
S="$POSEIDON_UAT_HOME/stub"
echo "$*" >> "$S/age"
rot() { tr 'A-Za-z' 'N-ZA-Mn-za-m'; }
if [[ "$1" == -R ]]; then
  [[ ! -f "$S/fail-age" ]] || exit 1
  echo "age-encryption.org/v1"; echo "-> X25519 stub"; rot
elif [[ "$1" == -d ]]; then
  grep -q "^KEY$" "$3" || { echo "no identity matched" >&2; exit 1; }
  [[ "$(head -n 1 "$6")" == "age-encryption.org/v1" ]] || exit 1
  tail -n +3 "$6" | rot > "$5"
fi
'''.replace('KEY', AGE_KEY)
OFFSITE = r'''#!/usr/bin/env bash
echo "$(basename "$0") $*" >> "$POSEIDON_UAT_HOME/stub/offsite"
echo "token=OFFSITE_SECRET"
[[ ! -f "$POSEIDON_UAT_HOME/stub/fail-offsite" ]]
'''
# Windows test machines have no flock. The real lock is tested below where the system has one.
FLOCK = '#!/usr/bin/env bash\n[[ "$3" == 9 && ! -f "$POSEIDON_UAT_HOME/stub/locked" ]]\n'
CRONTAB = '#!/usr/bin/env bash\nif [[ "$1" == -l ]]; then exit 1; fi\ncat > "$POSEIDON_UAT_HOME/stub/cron"\n'


def load(name: str):
    spec = importlib.util.spec_from_file_location('uat_' + name, UAT / f'{name}.py')
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


class HostTest(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.home, self.bin = Path(tmp.name) / 'home', Path(tmp.name) / 'bin'
        (self.home / 'stub').mkdir(parents=True)
        self.bin.mkdir()
        for name, text in (('docker', DOCKER), ('curl', CURL), ('python3', PYTHON), ('crontab', CRONTAB), ('flock', FLOCK),
                           ('age', AGE), ('rclone', OFFSITE), ('rsync', OFFSITE)):
            self.write(self.bin / name, text)
            (self.bin / name).chmod(0o755)
        self.write(self.home / '.env', 'UAT_DOMAIN=uat.example.invalid\n')
        self.write(self.home / 'state/initialized', 'ok\n')
        self.write(self.home / 'state/seeded', 'ok\n')
        self.files(self.home, 'old')

    @staticmethod
    def write(path: Path, text: str):
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding='utf-8', newline='\n')

    def files(self, base: Path, mark: str):
        for name in ('deploy.sh', 'backup.sh', 'restore.sh'):
            self.write(base / name, (UAT / name).read_text(encoding='utf-8') + f'# {mark}\n')
        for name in ('manage.py', 'capabilities.json', 'clamav/clamd.conf', f'clamav/only-{mark}.conf'):
            self.write(base / name, mark)
        # The services deploy.sh looks for: the old set is from before IDENTITY-LOCAL-01 (Keycloak), the new one has Mailpit.
        self.write(base / 'compose.uat.yaml', f'{mark}\nservices:\n  api:\n  clamav:\n' + ('  keycloak:\n' if mark == 'old' else '  mailpit:\n'))
        if base == self.home and mark == 'old':
            # Left by a version from before IDENTITY-LOCAL-01; a deploy never touches it (a rollback may still need it).
            self.write(base / 'keycloak/themes/poseidon/login/theme.properties', 'legacy')

    def deployed(self):
        """A host with a healthy older version, and the upload of a newer one."""
        self.write(self.home / 'deployed-tag', OLD + '\n')
        self.write(self.home / 'deployed-sha', 'a' * 40 + '\n')
        self.write(self.home / 'config/appsettings.Staging.json', 'config of old\n')
        self.write(self.home / 'state/profiles.json', 'profiles of old\n')
        self.write(self.home / 'stub/running-api', f'registry/poseidon-api:{OLD}\n')
        self.write(self.home / 'stub/running-web', f'registry/poseidon-web:{OLD}\n')
        self.files(self.home / 'incoming', 'new')

    def run_script(self, script: str, *args: str, broken: str = '', tail: str = '', extra_env=None) -> subprocess.CompletedProcess:
        env = {k: v for k, v in os.environ.items() if not k.startswith('POSEIDON_BACKUP_')}
        env.update(POSEIDON_UAT_HOME=self.home.as_posix(), BROKEN_TAGS=broken, UAT_UP_LIMIT='20',
                   UAT_HEALTH_LIMIT='0', UAT_HEALTH_PAUSE='0', STUB_BIN=self.bin.as_posix(), **(extra_env or {}))
        # cygpath exists only in Git Bash, where PATH needs /c/... entries.
        path = 'export PATH="$(cygpath "$STUB_BIN" 2>/dev/null || echo "$STUB_BIN"):$PATH"; ' + (f'bash "$0" "$@" {tail}' if tail else 'exec bash "$0" "$@"')
        return subprocess.run([BASH, '-c', path, (self.home / script).as_posix(), *args], env=env, cwd=self.home,
                              stdin=subprocess.DEVNULL, capture_output=True, text=True, encoding='utf-8', timeout=120)

    def deploy(self, broken: str = '', tail: str = '', extra_env=None) -> subprocess.CompletedProcess:
        script = 'incoming/deploy.sh' if (self.home / 'incoming').exists() else 'deploy.sh'
        result = self.run_script(script, NEW, SHA, broken=broken, tail=tail, extra_env=extra_env)
        self.assertNotIn(LEAK, result.stdout + result.stderr, 'container output must not reach the public log')
        return result

    def text(self, name: str) -> str:
        return (self.home / name).read_text(encoding='utf-8').strip()

    def assert_set(self, mark: str):
        other = 'old' if mark == 'new' else 'new'
        for name in ('manage.py', 'capabilities.json', 'clamav/clamd.conf'):
            self.assertEqual(self.text(name), mark, name)
        self.assertEqual(self.text('compose.uat.yaml').splitlines()[0], mark)
        self.assertTrue(self.text('deploy.sh').endswith('# ' + mark))
        self.assertTrue((self.home / f'clamav/only-{mark}.conf').exists())
        self.assertFalse((self.home / f'clamav/only-{other}.conf').exists())
        self.assertEqual(self.text('keycloak/themes/poseidon/login/theme.properties'), 'legacy')
        self.assertEqual(self.text('config/appsettings.Staging.json'), 'config of ' + mark)
        self.assertEqual(self.text('state/profiles.json'), 'profiles of ' + mark)


class DeployTests(HostTest):
    def test_success_installs_the_new_set_and_records_the_version(self):
        self.deployed()
        result = self.deploy()
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assert_set('new')
        self.assertEqual((self.text('deployed-tag'), self.text('deployed-sha')), (NEW, SHA))
        self.assertFalse((self.home / 'incoming').exists())
        self.assertIn('backup.log', self.text('stub/cron'))
        self.assertTrue(list((self.home / 'backups').glob(f'poseidon-*-pre-{NEW}.dump')))

    def test_failed_start_puts_files_and_images_back(self):
        self.deployed()
        result = self.deploy(broken=NEW)
        self.assertEqual(result.returncode, 1, result.stdout + result.stderr)
        self.assertIn(f'ROLLBACK OK: the previous version tag={OLD}', result.stdout)
        self.assert_set('old')
        self.assertEqual(self.text('stub/api-config'), 'config of old', 'the old API must start with its own configuration')
        self.assertIn(OLD, self.text('stub/running-api'))
        self.assertEqual(self.text('deployed-tag'), OLD)
        # The old set signs in through Keycloak: the rollback starts it again; it has no Mailpit, clamd follows its API.
        calls = self.text('stub/calls').splitlines()
        self.assertIn(f'{OLD} compose -f compose.uat.yaml up -d --remove-orphans postgres', calls)
        self.assertIn(f'{OLD} compose -f compose.uat.yaml up -d --no-deps keycloak', calls)
        self.assertIn(f'{OLD} compose -f compose.uat.yaml up -d --force-recreate --no-deps clamav', calls)
        self.assertNotIn(f'{OLD} compose -f compose.uat.yaml up -d --force-recreate --no-deps mailpit', calls)
        # The public output names the file and the container states only.
        log = next((self.home / 'logs').glob('deploy-*.log'))
        self.assertIn(log.name, result.stdout)
        self.assertIn('api exited', result.stdout)
        self.assertIn(LEAK, log.read_text(encoding='utf-8'))
        if os.name != 'nt':
            self.assertEqual(stat.S_IMODE(log.stat().st_mode), 0o600)
            self.assertEqual(stat.S_IMODE((self.home / 'previous').stat().st_mode), 0o700)

    def test_failed_rollback_is_reported_as_down(self):
        self.deployed()
        result = self.deploy(broken=f'{NEW} {OLD}')
        self.assertEqual(result.returncode, 3)
        self.assertIn('ROLLBACK FAILED', result.stdout)
        self.assertNotIn('ROLLBACK OK', result.stdout)
        self.assert_set('old')

    def test_first_deploy_has_nothing_to_roll_back_to(self):
        self.files(self.home / 'incoming', 'new')
        result = self.deploy(broken=NEW)
        self.assertEqual(result.returncode, 3)
        self.assertIn('ROLLBACK not possible', result.stdout)
        self.assertFalse((self.home / 'deployed-tag').exists())
        self.assertNotIn('pg_dump', self.text('stub/calls'))

    def test_first_deploy_succeeds_and_seeds_once(self):
        (self.home / 'state/seeded').unlink()
        self.files(self.home / 'incoming', 'new')
        self.assertEqual(self.deploy().returncode, 0)
        self.assertTrue((self.home / 'state/seeded').exists())
        self.assertIn('--demo-fixtures', self.text('stub/calls'))

    def test_evidence_file_storage_is_prepared_in_order_and_clamd_and_mailpit_follow_the_api(self):
        # PO-UAT2: secrets before any compose command, the bucket once s3 runs, clamd joined to the current API container.
        # IDENTITY-LOCAL-01: the Mailpit login exists before compose runs; Mailpit joins the API container like clamd.
        self.deployed()
        self.assertEqual(self.deploy().returncode, 0)
        manage_calls = self.text('stub/manage').split(chr(10))
        steps = [c.split()[1] for c in manage_calls if c.strip()]
        self.assertLess(steps.index('files-secrets'), steps.index('render'))
        self.assertLess(steps.index('mail-secrets'), steps.index('render'))
        self.assertLess(steps.index('render'), steps.index('storage'))
        self.assertNotIn('branding', steps)
        calls = self.text('stub/calls')
        self.assertIn('pull web api migrator s3 clamav mailpit', calls)
        start = calls.index('up -d --remove-orphans web api postgres s3 clamav mailpit')
        self.assertLess(calls.index('up -d s3'), start)
        self.assertLess(start, calls.index('--force-recreate --no-deps clamav'))
        self.assertLess(start, calls.index('--force-recreate --no-deps mailpit'))
        self.assertNotIn('keycloak', calls.replace('--no-deps keycloak', ''), 'the new set never names Keycloak')
        self.assertNotIn(f'{NEW} compose -f compose.uat.yaml up -d --no-deps keycloak', calls)

    def test_a_new_seed_set_is_loaded_once_on_an_already_seeded_host(self):
        self.deployed()
        self.assertEqual(self.deploy().returncode, 0)
        calls = self.text('stub/calls')
        self.assertIn('synthetic-fleet.json', calls)
        self.assertEqual(self.text('state/seed-set'), 'fleet-v2')
        before = calls.count('synthetic-fleet.json')
        self.files(self.home / 'incoming', 'new')
        self.assertEqual(self.deploy().returncode, 0)
        self.assertEqual(self.text('stub/calls').count('synthetic-fleet.json'), before)

    def test_mailpit_that_cannot_join_the_api_rolls_back(self):
        self.deployed()
        self.write(self.home / f'stub/fail-mailpit-{NEW}', '')
        result = self.deploy()
        self.assertEqual(result.returncode, 1, result.stdout)
        self.assertIn('step=api namespace', result.stdout)
        self.assert_set('old')

    def test_a_live_process_without_a_working_database_is_not_healthy(self):
        self.deployed()
        self.write(self.home / f'stub/database-broken-{NEW}', '')
        result = self.deploy()
        self.assertEqual(result.returncode, 1, result.stdout)
        self.assertIn('step=health check', result.stdout)
        self.assertIn('ROLLBACK OK', result.stdout)

    def test_failures_before_the_start_keep_the_running_containers(self):
        for name, step in (('fail-pull', 'pull'), ('fail-render', 'render'), ('fail-migrate', 'migrate'), ('fail-dump-poseidon', 'backup')):
            with self.subTest(step):
                self.deployed()
                (self.home / 'stub/calls').unlink(missing_ok=True)
                self.write(self.home / 'stub' / name, '')
                result = self.deploy()
                (self.home / 'stub' / name).unlink()
                self.assertEqual(result.returncode, 1, result.stdout + result.stderr)
                self.assertIn(f'step={step}', result.stdout)
                self.assert_set('old')
                self.assertNotIn('--force-recreate', self.text('stub/calls'))

    def without_reader(self, tail: str):
        self.deployed()
        result = self.deploy(broken=NEW, tail=tail)
        self.assertEqual(result.returncode, 1, self.text('deploy-history.log'))
        self.assertIn('ROLLBACK OK', self.text('deploy-history.log').splitlines()[-1])
        self.assert_set('old')
        self.assertIn(OLD, self.text('stub/running-api'))
        self.deployed()
        self.assertEqual(self.deploy(tail=tail).returncode, 0, self.text('deploy-history.log'))
        self.assert_set('new')

    def test_a_reader_that_is_gone_never_stops_a_rollback(self):   # what is left of a lost SSH session
        self.without_reader('2>&1 | true; exit "${PIPESTATUS[0]}"')

    def test_closed_descriptors_never_stop_a_rollback(self):
        self.without_reader('>&- 2>&-')

    def test_the_set_that_worked_survives_an_interrupted_deploy(self):
        self.deployed()
        self.write(self.home / 'stub/signal-KILL', '')
        self.assertNotIn(self.deploy().returncode, (0, 1, 2, 3))
        self.assertEqual(self.text('capabilities.json'), 'new', 'the interruption must fall after the installation')
        self.assertTrue((self.home / 'state/deploying').exists())
        # Started from the live directory there is nothing complete to install.
        self.assertEqual(self.run_script('deploy.sh', NEW, SHA).returncode, 2)
        self.files(self.home / 'incoming-2-1', 'new')
        result = self.run_script('incoming-2-1/deploy.sh', NEW, SHA, broken=NEW)
        self.assertEqual(result.returncode, 1, result.stdout + result.stderr)
        self.assertIn('was interrupted', result.stdout)
        self.assertIn('ROLLBACK OK', result.stdout)
        self.assert_set('old')
        self.assertFalse((self.home / 'state/deploying').exists())
        self.deployed()
        self.assertEqual(self.deploy().returncode, 0)
        self.assertFalse((self.home / 'state/deploying').exists())
        self.assertEqual(self.text('previous/capabilities.json'), 'old')

    def test_a_marker_left_after_a_complete_deploy_does_not_keep_an_outdated_set(self):
        self.deployed()
        self.assertEqual(self.deploy().returncode, 0)
        self.write(self.home / 'state/deploying', f'{NEW} {OLD}\n')
        later = 'uat-20261205-ccccccc'
        self.files(self.home / 'incoming', 'old')
        result = self.run_script('incoming/deploy.sh', later, SHA, broken=later)
        self.assertEqual(result.returncode, 1, result.stdout)
        self.assert_set('new')

    def test_a_terminated_deploy_rolls_back(self):
        self.deployed()
        self.write(self.home / 'stub/signal-TERM', '')
        self.deploy()
        self.assertIn('ROLLBACK OK', self.text('deploy-history.log').splitlines()[-1])
        self.assert_set('old')

    def test_nothing_starts_while_the_lock_is_held(self):
        self.deployed()
        self.write(self.home / 'backups/poseidon-1-manual.dump', 'DUMP poseidon\n')
        self.write(self.home / 'stub/locked', '')
        self.assertEqual(self.deploy().returncode, 2)
        self.assertEqual(self.run_script('restore.sh', 'poseidon', 'backups/poseidon-1-manual.dump', '--swap').returncode, 2)
        self.assertFalse((self.home / 'stub/calls').exists())
        self.assertTrue((self.home / 'incoming').exists())
        self.assert_set('old')

    def test_an_incomplete_upload_is_refused_without_a_change(self):
        self.deployed()
        (self.home / 'incoming/restore.sh').unlink()
        result = self.deploy()
        self.assertEqual(result.returncode, 2)
        self.assert_set('old')
        self.assertFalse((self.home / 'stub/calls').exists())


class BackupRestoreTests(HostTest):
    def dumps(self, pattern='*'):
        return sorted(p.name for p in (self.home / 'backups').glob(pattern))

    def test_backup_publishes_only_the_poseidon_database_and_only_when_complete(self):
        self.deployed()
        self.assertEqual(self.run_script('backup.sh', 'manual').returncode, 0)
        self.assertEqual(len(self.dumps('poseidon-*-manual.dump')), 1)
        self.assertEqual(self.dumps('keycloak-*'), [])
        self.assertNotIn('keycloak', self.text('stub/pg'))
        self.write(self.home / 'stub/fail-dump-poseidon', '')
        result = self.run_script('backup.sh', 'broken')
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('backup FAILED', result.stderr)
        self.assertEqual(self.dumps('*broken*'), [])

    # RAD-003: encryption at rest with the operator's offline public key, and the off-host copy.
    def recipients(self, text=None):
        self.write(self.home / 'backup-recipients.txt', text if text is not None else f'# operator key, made offline\n{AGE_RECIPIENT}\n')

    def assert_no_secret(self, result):
        out = result.stdout + result.stderr
        for secret in (AGE_KEY, 'OFFSITE_SECRET', 'vault-host'):
            self.assertNotIn(secret, out)

    def test_without_recipients_the_plaintext_backup_is_kept_with_a_warning(self):
        self.deployed()
        result = self.run_script('backup.sh', 'manual')
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn('WARNING backup_unencrypted', result.stderr)
        self.assertIn('encrypted=no', result.stdout)
        self.assertEqual(self.text('backups/encryption-status').split()[0], 'unencrypted')
        self.assertEqual(len(self.dumps('poseidon-*-manual.dump')), 1)
        self.assertEqual(self.dumps('*.age*'), [])

    def test_with_recipients_only_ciphertext_and_its_sha256_are_written(self):
        self.deployed()
        self.recipients()
        result = self.run_script('backup.sh', 'manual')
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertNotIn('backup_unencrypted', result.stderr)
        self.assertIn('encrypted=age', result.stdout)
        self.assertEqual(self.dumps('*.dump'), [])
        [cipher] = self.dumps('poseidon-*-manual.dump.age')
        data = (self.home / 'backups' / cipher).read_text(encoding='utf-8')
        self.assertTrue(data.startswith('age-encryption.org/v1\n'))
        self.assertNotIn('DUMP poseidon', data)
        self.assertEqual(self.dumps('*.sha256'), [cipher + '.sha256'])
        self.assertIn(cipher, self.text(f'backups/{cipher}.sha256'))
        self.assertEqual(self.text('backups/encryption-status').split()[0], 'age-x25519')
        self.assertIn('-R backup-recipients.txt', self.text('stub/age'))
        self.assertNotIn('pg_restore', self.text('stub/pg'))   # no key here: the TOC cannot be read on this host
        self.assertEqual(self.dumps('*.partial'), [])
        self.write(self.home / 'stub/fail-age', '')
        failed = self.run_script('backup.sh', 'broken')
        self.assertEqual(failed.returncode, 1)
        self.assertIn('backup FAILED', failed.stderr)
        self.assertEqual(self.dumps('*broken*'), [])

    def test_required_encryption_without_a_recipient_writes_nothing(self):
        self.deployed()
        result = self.run_script('backup.sh', 'manual', extra_env={'POSEIDON_BACKUP_REQUIRE_ENCRYPTION': '1'})
        self.assertEqual(result.returncode, 2)
        self.assertIn('backup_encryption_required', result.stderr)
        self.assertEqual(self.dumps('poseidon-*'), [])
        self.assertFalse((self.home / 'stub/pg').exists())

    def test_cron_and_deploy_read_the_settings_from_backup_env_without_running_it(self):
        self.deployed()
        self.write(self.home / 'backup.env', 'POSEIDON_BACKUP_REQUIRE_ENCRYPTION=1\r\nPATH=/nowhere\n$(touch stub/ran)\n')
        result = self.run_script('backup.sh', 'nightly')
        self.assertEqual(result.returncode, 2)
        self.assertIn('backup_encryption_required', result.stderr)
        self.assertFalse((self.home / 'stub/ran').exists())

    def test_a_pasted_private_key_is_refused_and_never_printed(self):
        self.deployed()
        self.recipients(f'{AGE_RECIPIENT}\n{AGE_KEY}\n')
        result = self.run_script('backup.sh', 'manual')
        self.assertEqual(result.returncode, 2)
        self.assertIn('backup_recipients_invalid', result.stderr)
        self.assert_no_secret(result)
        self.assertEqual(self.dumps('poseidon-*'), [])

    def test_offsite_never_copies_plaintext_and_keeps_the_local_backup(self):
        self.deployed()
        result = self.run_script('backup.sh', 'manual', extra_env={'POSEIDON_BACKUP_OFFSITE': 'rclone:vault-host:poseidon'})
        self.assertEqual(result.returncode, 4)
        self.assertIn('offsite_refused_plaintext', result.stderr)
        self.assertIn('offsite FAILED', result.stderr)
        self.assertEqual(len(self.dumps('poseidon-*-manual.dump')), 1)
        self.assertFalse((self.home / 'stub/offsite').exists())
        self.assert_no_secret(result)

    def test_offsite_copies_only_the_ciphertext_with_its_own_retention(self):
        self.deployed()
        self.recipients()
        result = self.run_script('backup.sh', 'manual', extra_env={'POSEIDON_BACKUP_OFFSITE': 'rclone:vault-host:poseidon'})
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn('offsite ok', result.stdout)
        calls = self.text('stub/offsite').splitlines()
        self.assertRegex(calls[0], r'^rclone copy --no-traverse backups/poseidon-\S+-manual\.dump\.age vault-host:poseidon$')
        self.assertRegex(calls[1], r'\.dump\.age\.sha256 vault-host:poseidon$')
        self.assertIn('delete --min-age 90d', calls[2])
        self.assertNotRegex(self.text('stub/offsite'), r'\.dump(\s|$)')
        self.assert_no_secret(result)
        self.assertTrue(list((self.home / 'logs').glob('backup-offsite-*.log')))

    def test_a_failed_offsite_copy_is_reported_and_the_local_backup_stays(self):
        self.deployed()
        self.recipients()
        self.write(self.home / 'stub/fail-offsite', '')
        for target in ('rclone:vault-host:poseidon', 'rsync:backup@vault-host:/srv/poseidon'):
            result = self.run_script('backup.sh', 'manual', extra_env={'POSEIDON_BACKUP_OFFSITE': target})
            self.assertEqual(result.returncode, 4, target)
            self.assertIn('offsite_copy_failed', result.stderr)
            self.assert_no_secret(result)
        self.assertTrue(self.dumps('poseidon-*-manual.dump.age'))   # the local backup stays
        bad = self.run_script('backup.sh', 'manual', extra_env={'POSEIDON_BACKUP_OFFSITE': 'rclone:vault host;rm -rf /'})
        self.assertEqual(bad.returncode, 4)
        self.assertIn('offsite_target_invalid', bad.stderr)

    def test_a_failed_offsite_copy_does_not_stop_a_deploy(self):
        self.deployed()
        self.recipients()
        self.write(self.home / 'stub/fail-offsite', '')
        result = self.deploy(extra_env={'POSEIDON_BACKUP_OFFSITE': 'rclone:vault-host:poseidon'})
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn('off-host copy failed', self.text('deploy-history.log'))
        self.assertTrue(self.dumps(f'poseidon-*-pre-{NEW}.dump.age'))
        self.assert_no_secret(result)

    def encrypted_backup(self):
        self.deployed()
        self.recipients()
        self.assertEqual(self.run_script('backup.sh', 'manual').returncode, 0)
        [cipher] = self.dumps('*.dump.age')
        self.write(self.home.parent / 'offline/key.txt', f'# created offline\n{AGE_KEY}\n')
        return 'backups/' + cipher, (self.home.parent / 'offline/key.txt').as_posix()

    def test_an_encrypted_backup_restores_with_the_operator_identity(self):
        cipher, key = self.encrypted_backup()
        result = self.run_script('restore.sh', 'poseidon', cipher, '--identity', key)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertRegex(self.text('stub/pg'), r'pg_restore -U poseidon -d poseidon_restore_\d+ --exit-on-error')
        self.assertNotIn(key, result.stdout + result.stderr)
        self.assert_no_secret(result)
        self.assertEqual(list((self.home / 'backups').glob('.restore.*')), [])   # decrypted copy removed

    def test_an_encrypted_backup_is_refused_without_the_right_identity_or_when_changed(self):
        cipher, key = self.encrypted_backup()
        self.assertEqual(self.run_script('restore.sh', 'poseidon', cipher).returncode, 2)
        self.assertEqual(self.run_script('restore.sh', 'poseidon', cipher, '--identity', key + '.missing').returncode, 2)
        self.write(self.home.parent / 'offline/other.txt', 'AGE-SECRET-KEY-1SOMEONEELSE\n')
        wrong = self.run_script('restore.sh', 'poseidon', cipher, '--identity', (self.home.parent / 'offline/other.txt').as_posix())
        self.assertEqual(wrong.returncode, 1)
        self.assertIn('could not be decrypted', wrong.stderr)
        self.assertNotIn('pg_restore', self.text('stub/pg'))
        with open(self.home / cipher, 'a', encoding='utf-8', newline='\n') as handle:
            handle.write('tampered\n')
        changed = self.run_script('restore.sh', 'poseidon', cipher, '--identity', key)
        self.assertEqual(changed.returncode, 1)
        self.assertIn('does not match its sha256', changed.stderr)
        self.assertNotIn('createdb', self.text('stub/pg'))
        self.assertEqual(list((self.home / 'backups').glob('.restore.*')), [])

    def restore(self, *options):
        self.deployed()
        self.write(self.home / 'backups/poseidon-1-manual.dump', 'DUMP poseidon\n')
        return self.run_script('restore.sh', 'poseidon', 'backups/poseidon-1-manual.dump', *options)

    def test_restore_fills_a_new_database_and_leaves_the_live_one_alone(self):
        result = self.restore()
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertRegex(self.text('stub/pg'), r'createdb -U poseidon -O poseidon -T template0 poseidon_restore_\d+')
        self.assertRegex(self.text('stub/pg'), r'pg_restore -U poseidon -d poseidon_restore_\d+ --exit-on-error')
        self.assertFalse((self.home / 'stub/sql').exists())
        self.assertNotIn(' stop ', self.text('stub/calls'))

    def test_failed_restore_removes_only_the_new_database(self):
        self.deployed()
        self.write(self.home / 'stub/fail-restore', '')
        result = self.restore('--swap')
        self.assertEqual(result.returncode, 1)
        self.assertRegex(self.text('stub/pg'), r'dropdb -U poseidon --if-exists poseidon_restore_\d+')
        self.assertNotIn(' stop ', self.text('stub/calls'))

    def test_swap_renames_in_one_transaction_and_a_failure_starts_the_application_again(self):
        result = self.restore('--swap')
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertRegex(self.text('stub/sql'), r'(?s)BEGIN;.*"poseidon" RENAME TO "poseidon_before_\d+".*RENAME TO "poseidon";.*COMMIT;')
        self.assertNotRegex(self.text('stub/calls'), r'dropdb| start ')
        self.write(self.home / 'stub/fail-swap', '')
        self.assertEqual(self.restore('--swap').returncode, 1)
        self.assertIn(' start web api', self.text('stub/calls'))

    def test_restore_refuses_the_wrong_file(self):
        self.deployed()
        self.write(self.home / 'backups/keycloak-1-manual.dump', 'DUMP keycloak\n')
        self.assertEqual(self.run_script('restore.sh', 'poseidon', 'backups/keycloak-1-manual.dump').returncode, 2)
        self.assertEqual(self.run_script('restore.sh', 'postgres', 'backups/keycloak-1-manual.dump').returncode, 2)
        result = self.run_script('restore.sh', 'keycloak', 'backups/keycloak-1-manual.dump')
        self.assertEqual(result.returncode, 2)
        self.assertIn('not restored', result.stderr)
        self.assertFalse((self.home / 'stub/pg').exists())

    def test_an_older_backup_set_with_a_keycloak_dump_still_restores_poseidon(self):
        self.write(self.home / 'backups/keycloak-1-manual.dump', 'DUMP keycloak\n')
        result = self.restore()
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertNotIn('keycloak', self.text('stub/pg'))


def job(name: str) -> str:
    return re.search(rf'(?ms)^  {name}:\n(.*?)(?=^  [a-z]+:\n|\Z)', WORKFLOW[WORKFLOW.index('\njobs:'):]).group(1)


def step(block: str, title: str) -> str:
    return re.search(rf'(?ms)^      - (?:id: \w+\n        )?name: {re.escape(title)}\n(.*?)(?=^      - |\Z)', block).group(1)


class WorkflowTests(unittest.TestCase):
    def test_every_way_passes_the_release_gate_first(self):
        gate = job('verify')
        self.assertIn("github.ref == 'refs/heads/main'", gate)
        for part in ("workflow_run.conclusion == 'success'", "workflow_run.event == 'push'", "workflow_run.head_branch == 'main'"):
            self.assertIn(part, gate)
        self.assertIn('verify_release.py "$REF"', gate)
        self.assertIn('fetch-depth: 0', gate)
        self.assertIn('needs: verify', job('build'))
        self.assertIn('needs: build', job('deploy'))
        self.assertNotIn('if:', job('deploy').split('steps:')[0], 'a condition could run the job after a refused gate')
        self.assertNotIn('if:', job('build').split('steps:')[0])
        self.assertIn('ref: ${{ needs.verify.outputs.sha }}', job('build'))
        self.assertEqual(WORKFLOW.count('inputs.ref'), 1)
        self.assertNotRegex(WORKFLOW, r'(?i)force|skip_|bypass|continue-on-error')

    def test_untrusted_values_are_never_expanded_inside_a_script(self):
        for script in re.findall(r'(?m)^        run: \|\n((?:          .*\n|\n)+)', WORKFLOW):
            for expression in re.findall(r'\$\{\{(.*?)\}\}', script):
                self.assertIn(expression.strip(), ('needs.build.outputs.tag', 'needs.build.outputs.sha', 'job.status'))

    def test_logout_runs_after_a_failure_too(self):
        self.assertIn('if: always()', step(job('build'), 'Log out of GHCR'))
        logout = step(job('deploy'), 'Log the host out of GHCR')
        self.assertIn("if: always() && steps.deploy.outcome != 'skipped'", logout)
        self.assertIn('docker logout ghcr.io', logout)

    def test_files_are_staged_and_never_copied_over_the_live_ones(self):
        upload = step(job('deploy'), 'Upload deploy files')
        self.assertNotRegex(upload, r'deploy@\$HOST:/opt|rm -rf')
        run = '/opt/poseidon-uat/incoming-$GITHUB_RUN_ID-$GITHUB_RUN_ATTEMPT'
        self.assertIn(f'dir="{run}"', upload)
        deploy = (UAT / 'deploy.sh').read_text(encoding='utf-8')
        for name in re.search(r'SET_FILES=\((.*?)\)', deploy).group(1).split():
            self.assertIn(name, upload)
        for name in re.search(r'SET_DIRS=\((.*?)\)', deploy).group(1).split():
            self.assertIn(f'infra/uat/{name}', upload)
            self.assertTrue((UAT / name).is_dir(), name)
        self.assertNotIn('keycloak', upload)
        self.assertNotIn('postgres-init', upload)
        self.assertIn(f'bash {run}/deploy.sh', step(job('deploy'), 'Deploy'))

    def test_only_an_automatic_run_is_refused_for_an_older_commit_and_before_the_upload(self):
        block = job('deploy')
        check = step(block, 'Refuse an automatic downgrade')
        self.assertIn("if: github.event_name == 'workflow_run'", check)
        self.assertIn('--deployed "$PREV"', check)
        self.assertLess(block.index('Refuse an automatic downgrade'), block.index('Upload deploy files'))


class CaddyTests(unittest.TestCase):
    def test_no_keycloak_path_and_the_mailbox_behind_its_own_login(self):
        text = re.sub(r'(?m)^\s*#.*\n', '', (UAT / 'caddy/Caddyfile').read_text(encoding='utf-8'))
        self.assertNotIn('trusted_proxies', text)
        self.assertNotIn('keycloak', text)
        self.assertNotIn('/auth', text)
        self.assertNotIn('oidc', text)
        self.assertIn('@api path /api/* /health/live\n', text)
        self.assertRegex(text, r'handle /mail/\* \{\n\s*header X-Frame-Options "SAMEORIGIN"\n\s*reverse_proxy api:8025\n\s*\}')
        self.assertLess(text.index('handle /mail/*'), text.index('root * /srv/poseidon'))


class ComposeTests(unittest.TestCase):
    def test_no_keycloak_service_secret_or_init_script(self):
        compose = (UAT / 'compose.uat.yaml').read_text(encoding='utf-8')
        body = re.sub(r'(?m)^\s*#.*\n', '', compose)
        self.assertNotIn('keycloak', body.lower())
        self.assertNotIn('postgres-init', body)
        self.assertFalse((UAT / 'keycloak').exists())
        self.assertFalse((UAT / 'postgres-init').exists())
        self.assertIn('mailpit-data:/data', body)
        self.assertIn('  mailpit-data:\n', body)


class ReleaseGateTests(unittest.TestCase):
    GOOD = {'head_sha': SHA, 'event': 'push', 'head_branch': 'main', 'status': 'completed', 'conclusion': 'success'}

    def verify(self, ref=SHA, on_main=True, runs=None, gh=0, script='echo > state/deploying'):
        gate, calls = load('verify_release'), []

        def run(*cmd):
            calls.append(cmd)
            done = lambda code, out='': subprocess.CompletedProcess(cmd, code, out, '')
            if cmd[0] == 'gh':
                return done(gh, json.dumps({'workflow_runs': [self.GOOD] if runs is None else runs}))
            return {'rev-parse': done(0, SHA + '\n'), 'merge-base': done(0 if on_main else 1), 'show': done(0, script)}[cmd[1]]
        with mock.patch.object(gate, 'run', run):
            return (*gate.verify(ref, 'o/r'), calls)

    def test_a_green_commit_of_main_is_allowed(self):
        for ref in (SHA, 'main'):
            sha, reason, calls = self.verify(ref)
            self.assertEqual((sha, reason), (SHA, ''))
            query = next(c for c in calls if c[0] == 'gh')[2]
            self.assertIn('/workflows/backend-foundation.yml/runs', query)
            self.assertIn(f'head_sha={SHA}&event=push&branch=main&status=success', query)

    def test_everything_else_is_refused(self):
        self.assertEqual(self.verify('feature/x')[:2], ('', 'ref_invalid: use "main" or a full 40-character commit SHA'))
        self.assertEqual(self.verify('--help')[0], '')
        self.assertEqual(self.verify(on_main=False)[1], 'not_on_main')
        self.assertEqual(self.verify(gh=1)[1], 'run_lookup_failed')
        self.assertTrue(self.verify(script='old')[1].startswith('predates_staged_upload'))
        for change in ({'event': 'workflow_dispatch'}, {'event': 'pull_request'}, {'head_branch': 'feature/x'},
                       {'head_sha': 'c' * 40}, {'conclusion': 'failure'}, {'status': 'in_progress', 'conclusion': None}):
            self.assertEqual(self.verify(runs=[{**self.GOOD, **change}])[:2], ('', 'no_successful_push_run_on_main'), change)
        self.assertEqual(self.verify(runs=[])[0], '')

    def test_an_older_commit_than_the_deployed_one_is_a_downgrade(self):
        gate = load('verify_release')
        with tempfile.TemporaryDirectory() as repo:
            def git(*args):
                return subprocess.run(['git', '-c', 'user.name=t', '-c', 'user.email=t@example.invalid', *args], cwd=repo, check=True,
                                      capture_output=True, text=True).stdout.strip()
            git('init', '-q')
            shas = []
            for message in ('one', 'two'):
                git('commit', '-q', '--allow-empty', '-m', message)
                shas.append(git('rev-parse', 'HEAD'))
            run = lambda *cmd: subprocess.run(cmd, cwd=repo, capture_output=True, text=True)
            with mock.patch.object(gate, 'run', run):
                self.assertTrue(gate.downgrade(shas[0], shas[1]))
                self.assertTrue(gate.downgrade(shas[0], shas[1][:7]))
                self.assertFalse(gate.downgrade(shas[1], shas[0]))
                self.assertFalse(gate.downgrade(shas[1], shas[1]), 'the same commit may be deployed again')
                for unknown in ('', 'f' * 40, 'main; rm'):   # first deploy, or a commit that was never pushed
                    self.assertFalse(gate.downgrade(shas[0], unknown))


@unittest.skipIf(os.name == 'nt', 'POSIX file locks')
class RealLockTests(unittest.TestCase):
    """flock and fcntl as on the host: a child of the holder passes, everybody else waits and gives up."""
    def test_nested_manage_passes_and_a_second_one_is_refused(self):
        with tempfile.TemporaryDirectory() as home:
            shutil.copy(UAT / 'manage.py', home)
            (Path(home) / 'state').mkdir()
            call = 'python3 -c "import manage; manage.take_lock(0); print(1)"'
            script = f'''exec 9<> state/lock; flock -w 1 9 || exit 9
POSEIDON_LOCK_FD=9 {call} || exit 8
if {call} 9<&- 2>/dev/null; then exit 7; fi
if POSEIDON_LOCK_FD=9 {call} 9</dev/null 2>/dev/null; then exit 6; fi
if bash -c 'exec 8<> state/lock; flock -n 8'; then exit 5; fi
flock -u 9; {call}'''
            done = subprocess.run([BASH, '-c', script], cwd=home, capture_output=True, text=True, timeout=60)
            self.assertEqual(done.returncode, 0, done.stderr)


if __name__ == '__main__':
    unittest.main()
