"""DEV-071 / T-S11-003 pilot backup (23.04 Backup, Restore & DR Runbook paragraph:18-39).

Takes a PostgreSQL custom-format dump plus an object/evidence snapshot with a key/size/sha256
manifest. Connection settings come ONLY from the standard libpq environment (PGHOST, PGPORT,
PGUSER, PGPASSWORD or PGPASSFILE, PGDATABASE, PGSSLMODE); they are never accepted as arguments,
written to the manifest or printed. Object bytes are read from an operator-provided snapshot
directory (a provider sync/mirror of the bucket, 23.04 paragraph:26); this script never holds
provider credentials.

RAD-003: with --recipients <file of age X25519 public keys> the database dump is encrypted with
age and only database.dump.age is kept; the manifest records 'encryption: age-x25519' and a
short sha256 fingerprint per recipient, never key material. The private key stays offline with
the operator (dr_restore.py --identity). pg_dump writes the plaintext into the 0700 backup
directory first and it is removed right after encryption. Object snapshot bytes are NOT
encrypted by this script (objectsEncrypted: false); protect that copy at the provider.

The manifest records what was copied and its hashes. It is not a restore proof (23.04
paragraph:12): only dr_rehearsal.py measures restore, RPO and RTO, and only a human signs the
rollback procedure.
"""
from __future__ import annotations

import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]
SCHEMA = 'poseidon.dr-backup.v1'
LIBPQ_ENV = ('PGHOST', 'PGPORT', 'PGUSER', 'PGPASSWORD', 'PGPASSFILE', 'PGDATABASE', 'PGSSLMODE', 'PGSSLROOTCERT', 'PGSERVICE', 'PGSERVICEFILE')
# Owning-source tables counted exactly at backup and compared after restore (23.04 paragraph:68-79).
COUNT_TABLES = ('core."Tenants"', 'core."Vessels"', 'audit."AuditEvents"', 'files."StoredFiles"', 'crew."Assignments"',
                'technical."WorkOrders"', 'tug."Jobs"', 'hse."SafetyEvents"', 'intelligence."PilotMetricBatches"')
AGE_RECIPIENT = re.compile(r'age1[0-9a-z]{20,200}\Z')
AGE_HEADER = b'age-encryption.org/v1\n'
ENCRYPTION = 'age-x25519'
OBJECT_KEY = re.compile(r'poseidon/[0-9a-f]{32}/[0-9a-f]{32}\Z')
MAX_OBJECTS = 1_000_000


class DrError(RuntimeError):
    """Fixed cause code only: never a path, connection value, command line or exception text."""


def utc_now() -> datetime:
    return datetime.now(timezone.utc)


def iso(value: datetime) -> str:
    return value.astimezone(timezone.utc).strftime('%Y-%m-%dT%H:%M:%S.%fZ')


def libpq_environment(source=None) -> dict:
    """Child environment with only PATH/system basics plus libpq variables."""
    source = os.environ if source is None else source
    keep = {k: v for k, v in source.items() if k.upper() in ('PATH', 'SYSTEMROOT', 'TEMP', 'TMP', 'HOME', 'USERPROFILE', 'LANG', 'LC_ALL')}
    keep.update({k: v for k, v in source.items() if k in LIBPQ_ENV})
    if 'PGDATABASE' not in keep:
        raise DrError('database_not_configured')
    return keep


def run(command, env, runner=subprocess.run, timeout=3600) -> str:
    # Output is captured and never echoed; a failure is reported by its fixed stage code.
    try:
        result = runner(command, env=env, capture_output=True, text=True, timeout=timeout, check=False)
    except (OSError, subprocess.TimeoutExpired):
        raise DrError(f'{Path(command[0]).name}_unavailable') from None
    if result.returncode != 0:
        raise DrError(f'{Path(command[0]).name}_failed')
    return result.stdout


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open('rb') as handle:
        for block in iter(lambda: handle.read(1024 * 1024), b''):
            digest.update(block)
    return digest.hexdigest()


def query(sql: str, env, runner=subprocess.run) -> str:
    return run(['psql', '--no-psqlrc', '--tuples-only', '--no-align', '--set', 'ON_ERROR_STOP=1', '--command', sql], env, runner).strip()


def database_facts(env, runner=subprocess.run) -> dict:
    migration = query('SELECT max("MigrationId") FROM "__EFMigrationsHistory"', env, runner) or None
    last_audit = query('SELECT to_char(max("OccurredAt") AT TIME ZONE \'UTC\', \'YYYY-MM-DD"T"HH24:MI:SS.US"Z"\') FROM audit."AuditEvents"', env, runner) or None
    counts = {}
    for table in COUNT_TABLES:
        value = query(f'SELECT count(*) FROM {table}', env, runner)
        if not value.isdigit():
            raise DrError('count_unreadable')
        counts[table] = int(value)
    return {'migration': migration, 'lastAuditAt': last_audit, 'tableCounts': counts}


def object_manifest(root: Path, destination: Path | None = None) -> list:
    """Walk the object snapshot; copy each object (when destination is given) and hash it."""
    if not root.is_dir():
        raise DrError('object_root_unavailable')
    items = []
    for path in sorted(p for p in root.rglob('*') if p.is_file()):
        if path.is_symlink():
            raise DrError('object_root_link_refused')
        key = path.relative_to(root).as_posix()
        if not OBJECT_KEY.match(key):
            raise DrError('object_key_unexpected')
        if len(items) >= MAX_OBJECTS:
            raise DrError('object_limit_exceeded')
        digest = sha256_file(path)
        if destination is not None:
            target = destination / key
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(path, target)
            if sha256_file(target) != digest:
                raise DrError('object_copy_mismatch')
        items.append({'key': key, 'size': path.stat().st_size, 'sha256': digest})
    return items


def read_recipients(path: Path) -> list:
    """age X25519 public keys, one per line; comments/blank lines ignored. Anything else is refused unprinted."""
    try:
        lines = path.read_text(encoding='utf-8').splitlines()
    except (OSError, UnicodeDecodeError):
        raise DrError('recipients_unreadable') from None
    keys = [line.strip() for line in lines if line.strip() and not line.strip().startswith('#')]
    if not keys:
        raise DrError('recipients_missing')
    if not all(AGE_RECIPIENT.match(key) for key in keys):
        raise DrError('recipients_invalid')
    return keys


def fingerprint(recipient: str) -> str:
    return 'sha256:' + hashlib.sha256(recipient.encode('ascii')).hexdigest()[:16]


def encrypt_dump(plain: Path, recipients_file: Path, env, runner=subprocess.run) -> Path:
    cipher = plain.with_name(plain.name + '.age')
    try:
        run(['age', '--encrypt', '--recipients-file', str(recipients_file), '--output', str(cipher), str(plain)], env, runner)
    finally:
        plain.unlink(missing_ok=True)   # never leave the plaintext next to the ciphertext
    if not cipher.is_file():
        raise DrError('encryption_output_invalid')
    with cipher.open('rb') as handle:
        if handle.read(len(AGE_HEADER)) != AGE_HEADER:
            raise DrError('encryption_output_invalid')
    return cipher


def backup(out_dir: Path, object_root: Path | None, env=None, runner=subprocess.run, clock=utc_now, recipients: Path | None = None) -> dict:
    env = libpq_environment(env)
    keys = read_recipients(recipients) if recipients is not None else None
    started = clock()
    stamp = started.strftime('%Y%m%dT%H%M%SZ')
    target = out_dir / f'backup-{stamp}'
    try:
        target.mkdir(parents=True, exist_ok=False)
    except FileExistsError:
        raise DrError('backup_directory_exists') from None
    os.chmod(target, 0o700)
    facts_before = database_facts(env, runner)
    dump = target / 'database.dump'
    # Custom format: compressed, selective/parallel restore; ownership/ACLs are re-applied by the target operator.
    run(['pg_dump', '--format=custom', '--no-owner', '--no-privileges', '--file', str(dump)], env, runner)
    completed = clock()
    if not dump.is_file() or dump.stat().st_size == 0:
        raise DrError('dump_missing')
    encryption = {'encryption': 'none'}
    if keys is not None:
        plain_sha = sha256_file(dump)
        dump = encrypt_dump(dump, recipients, env, runner)
        encryption = {'encryption': ENCRYPTION, 'recipientFingerprints': [fingerprint(k) for k in keys], 'plaintextSha256': plain_sha}
    objects = object_manifest(object_root, target / 'objects') if object_root is not None else None
    manifest = {
        'schemaVersion': SCHEMA,
        'createdAt': iso(started), 'dumpCompletedAt': iso(completed),
        'database': {'file': dump.name, 'format': 'custom', 'bytes': dump.stat().st_size, 'sha256': sha256_file(dump), **encryption, **facts_before},
        'objectsEncrypted': False,
        'objects': None if objects is None else {'directory': 'objects', 'count': len(objects), 'bytes': sum(o['size'] for o in objects), 'items': objects},
        'objectState': 'NOT_CAPTURED' if objects is None else 'CAPTURED',
        # Secrets are provider-managed (23.04 paragraph:31-32) and never exported by this script.
        'secretsExported': False,
        'restoreProof': 'NOT_PROVEN_BY_BACKUP',
    }
    (target / 'manifest.json').write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8')
    return {'status': 'BACKUP_WRITTEN', 'directory': target.name, 'encryption': manifest['database']['encryption'], 'databaseBytes': manifest['database']['bytes'],
            'objectCount': None if objects is None else len(objects), 'migration': facts_before['migration']}


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description='POSEIDON pilot backup (DB custom dump + object manifest).')
    parser.add_argument('--out-dir', type=Path, default=ROOT / '.runtime' / 'dr')
    parser.add_argument('--object-root', type=Path, help='Operator-provided object snapshot directory (poseidon/<tenant>/<id> layout).')
    parser.add_argument('--recipients', type=Path, help='File of age X25519 public keys (age1...); encrypts the database dump. The private key stays offline.')
    args = parser.parse_args(argv)
    try:
        print(json.dumps(backup(args.out_dir, args.object_root, recipients=args.recipients)))
        return 0
    except DrError as error:
        print(json.dumps({'status': 'FAILED', 'cause': str(error)}))
        return 1


if __name__ == '__main__':
    raise SystemExit(main())
