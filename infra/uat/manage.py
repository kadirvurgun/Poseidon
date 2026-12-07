#!/usr/bin/env python3
"""POSEIDON UAT operator tool. Runs on the VPS as the 'deploy' user in /opt/poseidon-uat.

  python3 manage.py init --domain uat.example.com
  python3 manage.py add-user ayse.po --profile po        # prints a one-time temporary password
  python3 manage.py render                               # re-render config after capabilities change
  python3 manage.py set-profile ayse.po --profile onay  # change an existing account's profile
  python3 manage.py reset-password ayse.po               # prints a new one-time temporary password
  python3 manage.py list-users
  python3 manage.py files-secrets                        # S3 secrets for evidence files (once; never rotated; deploy.sh runs it)
  python3 manage.py storage                              # S3 bucket + versioning (idempotent; deploy.sh runs it)
  python3 manage.py crew-secrets                         # crew identity/profile key (once; never rotated; deploy.sh runs it)
  python3 manage.py copilot-secrets                      # secrets/copilot.env with the built-in test provider (deploy.sh runs it)
  python3 manage.py copilot-key                          # the operator types the Anthropic API key (hidden); restarts the API
  python3 manage.py copilot-key --remove                 # back to the built-in test provider; restarts the API
  python3 manage.py copilot-model claude-haiku-5-5       # the Claude model of the assistant; restarts the API

SYNTHETIC UAT ONLY. The admin/po/viewer profiles never include human-authority permissions
(verify/approve/decide/attest/sign...) and never create appointments. The admin-onay and onay
profiles add them, with FICTIONAL appointments, only for accounts an operator puts there by name
(set-profile / add-user). Nothing recorded with them is a pilot, safety or regulatory sign-off. No secret is printed except a new user's one-time temporary password.
"""
import argparse
import base64
import datetime
import hashlib
import hmac
import json
import os
import re
import secrets
import subprocess
import sys
import time
import urllib.error
import urllib.request
import uuid
from pathlib import Path

try:
    import fcntl
except ImportError:  # not a POSIX system: tests only, the tool runs on the VPS
    fcntl = None

HOME = Path(__file__).resolve().parent
SECRETS, STATE, CONFIG, REALM = HOME / 'secrets', HOME / 'state', HOME / 'config', HOME / 'keycloak/realm'
REALM_NAME, CLIENT_ID = 'poseidon', 'poseidon-uat'
TENANT = '10000000-0000-0000-0000-000000000001'   # backend/seed/synthetic-demo.json
COMPANY = '20000000-0000-0000-0000-000000000001'
ROLE_NAMESPACE = 'poseidon-uat/navigation-role/'
# Human-authority capabilities: never granted by default (AGENTS.md: no manufactured sign-offs).
AUTHORITY = re.compile(r'(\.(verify|approve|decide|attest|sign|verdict|assess|effectiveness|finalize|govern|qualify|activate|close|release|complete|publish|triage|investigate|review|authorize|apply)$)'
                       r'|\.(accept|reject|return|revoke|eligible|owner)$|\.verify\.record$|\.override\.'
                       r'|^human\.|^membership\.security\.suspend$|^uat\.(attest|threshold\.record)$|^record\.purge\.approve$|^evidence\.verify$')
# Real pilot/UAT release gates and expert verdicts: never opened, not even in the approval profiles.
RELEASE_GATES = re.compile(r'^(uat\.|pilot\.)|^regulatory\.(review\.verdict|qualify|facts\.attest)$')
# PO-UAT U-22 (05.12.2026): UAT records, pilot gate/program/overview and measured value are project screens. Product
# profiles never see them; only the separate 'proje' profile does. Decision permissions keep their own rules above.
# PO-UAT2 navigation finding 3 (06.12.2026): the "Tüm menüler (UAT)" lens shows Ölçülen değer (customer-value), whose
# Karşılaştırma section reads with value.dashboard.read, so product profiles said "Bu bölümü görme yetkiniz yok". Reading
# the comparison is opened to them; recording and confirming measurements (value.measurement.*) stay project-only.
PROJECT_SCREENS = re.compile(r'^(uat\.|pilot\.|value\.(?!dashboard\.read$))')
PROFILE_FORMAT = 1
APPROVAL_PROFILES = ('admin-onay', 'onay')
MANAGE_PROFILES = ('admin', 'po', *APPROVAL_PROFILES)
SHIP, TUG = '30000000-0000-0000-0000-000000000001', '30000000-0000-0000-0000-000000000002'
# backend/seed/synthetic-fleet.json (U-13): more FICTIONAL ships and a second tug. Users read them through TenantWideRead;
# the approval profiles get the same FICTIONAL duties on them. Ids are derived, so a re-render adds rows and changes none.
SHIPS = (SHIP, '30000000-0000-0000-0000-000000000004', '30000000-0000-0000-0000-000000000005', '30000000-0000-0000-0000-000000000006')
TUGS = (TUG, '30000000-0000-0000-0000-000000000007')
# Fixed window: recorded acts hash their appointment, so a re-render must not change it.
APPOINTED_FROM, APPOINTED_UNTIL = '2026-12-01T00:00:00+00:00', '2027-06-01T00:00:00+00:00'
APPOINTMENT_SOURCE = 'KURGUSAL UAT gorevlendirmesi'
ADMIN_ONLY = {'membership.manage', 'membership.security.suspend', 'record.hold', 'record.retention.manage',
              'record.purge.request', 'config.draft'}


def fail(code: str) -> None:
    print(code, file=sys.stderr)
    raise SystemExit(2)


def write_private(path: Path, text: str, overwrite: bool = False) -> None:
    if path.exists() and not overwrite:
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_suffix(path.suffix + '.tmp')
    fd = os.open(tmp, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600)
    with os.fdopen(fd, 'w', encoding='utf-8', newline='\n') as f:
        f.write(text)
    os.replace(tmp, path)


def read_env(path: Path) -> dict:
    out = {}
    for line in path.read_text(encoding='utf-8').splitlines():
        if '=' in line and not line.startswith('#'):
            k, v = line.split('=', 1)
            out[k] = v
    return out


def domain() -> str:
    return read_env(HOME / '.env')['UAT_DOMAIN']


def issuer() -> str:
    return f'https://{domain()}/auth/realms/{REALM_NAME}'


def capabilities() -> dict:
    path = HOME / 'capabilities.json'
    if not path.exists():
        fail('capabilities_missing: deploy copies capabilities.json from the built source')
    return json.loads(path.read_text(encoding='utf-8'))


def never_opened(permission: str) -> bool:
    return bool(AUTHORITY.search(permission) and RELEASE_GATES.search(permission))


def default_profiles(caps: dict) -> dict:
    perms = caps['permissions']
    everyday = [p for p in perms if not AUTHORITY.search(p)]
    ordinary = [p for p in everyday if not PROJECT_SCREENS.search(p)]
    approvals = [p for p in perms if AUTHORITY.search(p) and not never_opened(p)]
    return {
        '_note': 'Edit deliberately, then run "manage.py render": it keeps your additions and removals in '
                 '_overrides and adds the new permissions of each build. Authority permissions '
                 '(verify/approve/decide/...) are excluded by default; adding them here is an operator decision for '
                 'SYNTHETIC UAT only and never a real sign-off. Release-gate and expert permissions are always removed.',
        'excludedAuthorityPermissions': [p for p in perms if AUTHORITY.search(p)],
        'admin': ordinary,
        'po': [p for p in ordinary if p not in ADMIN_ONLY],
        'admin-onay': ordinary + approvals,
        # No membership.manage: the API refuses data-owner sign-off to identity administrators. No security suspension either.
        'onay': [p for p in ordinary + approvals if p not in ADMIN_ONLY],
        'viewer': [p for p in ordinary if p.endswith('.read') or p in ('workspace.search', 'mode.tug', 'mode.cross', 'notification.acknowledge')],
        # Project team only: product screens plus the UAT/pilot/value project screens, without any decision permission.
        'proje': everyday,
    }


def navigation(caps: dict) -> tuple[list, dict, dict]:
    keys = caps['navigationKeys']
    # One lens with the whole menu. It is presentation only; the server still intersects it with permissions.
    ref = str(uuid.uuid5(uuid.NAMESPACE_URL, ROLE_NAMESPACE + 'all'))
    label = {'TenantId': TENANT, 'Reference': ref, 'Tr': 'Tüm menüler (UAT)', 'En': 'All menus (UAT)'}
    mapping = {'TenantId': TENANT, 'Reference': ref, 'Modes': ['Fleet', 'Ship', 'Tug'], 'Keys': list(keys)}
    version = 'UAT-NAVIGATION-v2'
    return [ref], {'Version': version, 'Roles': [label]}, {'Version': version, 'Mappings': [mapping]}


def appointments(actor: str, role: str) -> dict:
    """FICTIONAL vessel-scoped duties for an approval profile. Record-bound ones (daily review, certificate
    assertion, evidence) need an exact record id and are not created here."""
    def duty(kind: str, vessel: str, name: str, scope: str = '') -> dict:
        row = {'Id': str(uuid.uuid5(uuid.NAMESPACE_URL, f'poseidon-uat/appointment/{actor}/{kind}/{vessel}/{scope}/{name}')),
               'VesselId': vessel, 'RoleId': role, 'Duty': name, 'AppointmentSource': APPOINTMENT_SOURCE,
               'ValidFrom': APPOINTED_FROM, 'ValidUntil': APPOINTED_UNTIL}
        return {**row, 'Scope': scope} if scope else row
    catalog = [{'Id': str(uuid.uuid5(uuid.NAMESPACE_URL, f'poseidon-uat/appointment/{actor}/catalog/{v}')), 'VesselId': v, 'RoleId': role,
                'SourceReference': APPOINTMENT_SOURCE, 'Actions': ['draft', 'review', 'adopt', 'withdraw'],
                'From': APPOINTED_FROM, 'Until': APPOINTED_UNTIL} for v in (*SHIPS, *TUGS)]
    return {
        'DepartureAuthorities': [duty('departure', v, 'Master') for v in SHIPS],
        'ShipOperationsAuthorities': [duty('shipops', v, 'Master', s) for v in SHIPS for s in ('SofFinalize', 'DowntimeReview')],
        'TugOperationsAuthorities': [duty('tug', v, d) for v in TUGS for d in ('TugMaster', 'ChiefEngineer')],
        'CrewAuthorities': [duty('crew', v, 'Master', s) for v in (*SHIPS, *TUGS)
                            for s in ('CredentialVerification', 'CompetenceAssessment', 'SafeManningDecision')],
        'DataOwnerAuthorities': [duty('data', v, 'DataOwner') for v in (*SHIPS, *TUGS)],
        'CrewCatalogAuthorities': catalog,
    }


def load_users() -> list:
    path = STATE / 'users.json'
    return json.loads(path.read_text(encoding='utf-8')) if path.exists() else []


def profile_lists(profiles: dict) -> dict:
    """Profile name -> permissions, without the notes and records in the same file."""
    return {k: v for k, v in profiles.items() if k != 'excludedAuthorityPermissions' and isinstance(v, list)}


def first_overrides(old: dict, defaults: dict, known_now: set) -> dict:
    """The operator's changes in a profiles.json written before overrides were recorded.

    Such a file names every permission its build knew, somewhere: in excludedAuthorityPermissions or in a profile.
    A default permission that is missing from a profile is therefore a removal when the file names it elsewhere,
    and a permission of a newer build when it does not. (One taken out of EVERY profile by hand looks new.) When the
    profiles come from different builds the doubt goes against the right; update_profiles prints what stays removed.
    An additional authority permission counts as the operator's only when that build excluded it."""
    lists, excluded = profile_lists(old), set(old.get('excludedAuthorityPermissions', []))
    known = excluded.union(*lists.values())
    result = {}
    for name, default in profile_lists(defaults).items():
        if name in lists:
            now = set(lists[name])
            extra = {p for p in (now - set(default)) & known_now if not AUTHORITY.search(p) or p in excluded}
            result[name] = {'add': sorted(extra), 'remove': sorted((set(default) & known) - now)}
    return result


def update_profiles(caps: dict) -> dict:
    """Defaults of this build plus the operator's recorded additions and removals.

    profiles.json stays the file an operator edits, in the shape older builds read. Its '_overrides' key records the
    differences and, as 'rendered', what was last written, so a later edit by hand is recognised and recorded."""
    path = STATE / 'profiles.json'
    defaults = default_profiles(caps)
    old = json.loads(path.read_text(encoding='utf-8')) if path.exists() else {}
    lists = profile_lists(old)
    if record := old.get('_overrides'):
        if record.get('format') != PROFILE_FORMAT:
            fail('profile_overrides_format_unknown')
        overrides, rendered = record['profiles'], record['rendered']
        for name, now in lists.items():
            if name not in rendered:
                continue
            added, removed = set(now) - set(rendered[name]), set(rendered[name]) - set(now)
            entry = overrides.setdefault(name, {'add': [], 'remove': []})
            entry['add'] = sorted((set(entry['add']) | added) - removed)
            entry['remove'] = sorted((set(entry['remove']) | removed) - added)
    else:
        overrides = first_overrides(old, defaults, set(caps['permissions']))
        if old:
            write_private(STATE / 'profiles.json.before-overrides', path.read_text(encoding='utf-8'))
    result = {**{k: v for k, v in old.items() if k not in defaults}, **defaults}
    for name, default in profile_lists(defaults).items():
        entry = overrides.get(name, {'add': [], 'remove': []})
        removed = set(entry['remove'])
        result[name] = [p for p in default if p not in removed] + [p for p in entry['add'] if p not in default]
    for name, perms in profile_lists(result).items():
        result[name] = [p for p in perms if not never_opened(p)]
        if name in lists:
            for sign, changed in (('+', set(result[name]) - set(lists[name])), ('-', set(lists[name]) - set(result[name]))):
                if changed:
                    print(f'profile {name}: {sign} {" ".join(sorted(changed))}')
            if not old.get('_overrides') and (kept := overrides.get(name, {}).get('remove')):
                print(f'profile {name}: stays removed (recorded as your change): {" ".join(kept)}')
    # One file, replaced in one step: an interruption cannot separate the lists from their record.
    result['_overrides'] = {'format': PROFILE_FORMAT, 'profiles': overrides, 'rendered': profile_lists(result)}
    write_private(path, json.dumps(result, indent=1), overwrite=True)
    return result


# PO-UAT2 (07.12.2026): evidence files. MinIO (compose service s3) behind Caddy on https://UAT_DOMAIN:9443, ClamAV in the API's
# network namespace on 127.0.0.1:3310. Only references to secrets go into the rendered config; the values stay in secrets/*.env.
S3_BUCKET = 'poseidon-uat-files'
S3_ADMIN = 'http://127.0.0.1:9000'
S3_REGION = 'us-east-1'
FILE_ACCESS_REF, FILE_SECRET_REF = 'POSEIDON_FILES_S3_ACCESS_KEY', 'POSEIDON_FILES_S3_SECRET_KEY'
# FICTIONAL in-app notification routes for the maintenance due/review states. A UAT operator setting, not a company decision.
NOTIFY_VERSION = 'UAT-NOTIFY-v1'
NOTIFY_SOURCE = 'KURGUSAL UAT bildirim kurali; sirket karari degildir'


def files_settings() -> dict:
    return {'Adapter': 'S3', 'Root': '/var/lib/poseidon/files', 'MaxBytes': 5242880, 'MaxPixels': 40000000,
            'ScanSeconds': 60, 'ClamdPort': 3310, 'CapabilitySeconds': 30,
            'RetentionReference': 'uat-synthetic-v1', 'ScannerReference': 'clamav-1.5.4',
            'AllowedTypes': ['image/png', 'image/jpeg', 'application/pdf'],
            'S3': {'Endpoint': f'https://{domain()}:9443', 'Bucket': S3_BUCKET, 'Region': S3_REGION,
                   'AccessKeyReference': FILE_ACCESS_REF, 'SecretKeyReference': FILE_SECRET_REF}}


def notification_rules() -> list:
    rules = []
    for vessel in (*SHIPS, *TUGS):
        rules.append({'TenantId': TENANT, 'VesselId': vessel, 'Key': 'uat-maintenance-due', 'Version': NOTIFY_VERSION,
                      'SourceReference': NOTIFY_SOURCE, 'TriggerState': 'Due', 'Severity': 'Warning', 'Mandatory': False})
        rules.append({'TenantId': TENANT, 'VesselId': vessel, 'Key': 'uat-maintenance-review', 'Version': NOTIFY_VERSION,
                      'SourceReference': NOTIFY_SOURCE, 'TriggerState': 'ReviewRequired', 'Severity': 'Info', 'Mandatory': False})
    return rules


# UAT4 (07.12.2026): crew policies. Without them crew assignment, watch pickers and person names stay closed (fail closed by
# design). Everything below is a FICTIONAL UAT operator setting, never an approved company catalog, lawful purpose or key custody:
# - assignment statuses/provenances and the reference time zone: a company decision (crew-full-scope-01 CFS-01/02);
# - the position tuples: the KURGUSAL seed slots of backend/Poseidon.Persistence/Seeding/UatMasterDataFixtures.cs, not a manning catalog;
# - identity/profile purposes, employee-number mode, controlled values and key custody/rotation: privacy decisions
#   (crew-identity-closure-01: "Production custody, rotation/retention and lawful purposes require separate decisions").
# The policy versions carry the marker UAT-FICTIONAL so every recorded declaration pins a version that says what it is.
# Changing any value here changes a policy fingerprint: bump the version with it (assignments pin version + fingerprint).
CREW_FICTIONAL = 'KURGUSAL UAT ayari; sirket karari veya onayli katalog degildir'
CREW_ASSIGNMENT_VERSION = 'UAT-FICTIONAL-crew-assignment-v1'
CREW_POSITION_VERSION = 'UAT-FICTIONAL-crew-position-v1'
CREW_IDENTITY_VERSION = 'UAT-FICTIONAL-crew-identity-v1'
CREW_PROFILE_VERSION = 'UAT-FICTIONAL-crew-profile-v1'
CREW_IDENTITY_PURPOSE = 'UAT-FICTIONAL-crew-identity'
CREW_PROFILE_PURPOSE = 'UAT-FICTIONAL-crew-profile'
CREW_TIME_ZONE = 'Europe/Istanbul'   # UatMasterDataFixtures.HrTimeZone
# Key material lives only in secrets/crew.env (0600). The config holds the key id and the name of the variable.
CREW_KEY_ID = 'uat-k1'
CREW_KEY_REF = 'POSEIDON_CREW_PROFILE_KEY_UAT_K1'
# UatMasterDataFixtures.ShipCrew / TugCrew: (slot, code, rank, department). test_uat_deploy checks they match the C# source.
CREW_SHIP_SLOTS = (('master', 'MASTER', 'Master', 'Deck'), ('chief-officer', 'CHIEF_OFFICER', 'Chief Officer', 'Deck'),
                   ('chief-engineer', 'CHIEF_ENGINEER', 'Chief Engineer', 'Engine'), ('second-engineer', 'SECOND_ENGINEER', 'Second Engineer', 'Engine'),
                   ('able-seafarer', 'ABLE_SEAFARER_DECK', 'Able Seafarer Deck', 'Deck'))
CREW_TUG_SLOTS = (('tug-master', 'TUG_MASTER', 'Master', 'Deck'), ('tug-engineer', 'TUG_ENGINEER', 'Chief Engineer', 'Engine'),
                  ('deckhand', 'DECKHAND', 'Able Seafarer Deck', 'Deck'))
CREW_PROFILE_GROUPS = {
    'identity': ('Nationality', 'DateOfBirth', 'PassportNo', 'PassportExpiry', 'SeamanBookNo', 'SeamanBookExpiry'),
    'employment': ('CompanyStartDate', 'SeaServiceMonths', 'TankerExperienceMonths', 'VesselTypeExperience', 'CompanyExperienceMonths'),
    'contact': ('EmergencyContact', 'PreferredLanguage', 'ContactPhone', 'Email'),
    'medical': ('MedicalExpiry',),
}
# FICTIONAL controlled lists for the three controlled fields (CrewProfilePolicy.Controlled); the company sets its own.
CREW_CONTROLLED = {
    'Nationality': ['TR', 'AZ', 'GE', 'GR', 'IN', 'PH', 'RO', 'RU', 'UA', 'GB'],
    'PreferredLanguage': ['tr', 'en'],
    'VesselTypeExperience': ['Tanker', 'Bulk carrier', 'Container', 'General cargo', 'Ro-Ro', 'Passenger', 'Tug'],
}


def seed_id(scope: str, slot: str) -> str:
    """UatMasterDataFixtures.Id: the first 16 bytes of SHA-256 read as a .NET Guid (little-endian fields)."""
    digest = hashlib.sha256(f'poseidon.synthetic.po-uat2.v1:{scope}:{slot}'.encode('utf-8')).digest()
    return str(uuid.UUID(bytes_le=digest[:16]))


def crew_settings() -> dict:
    positions = []
    for vessel in (*SHIPS, *TUGS):
        for slot, code, rank, department in (CREW_TUG_SLOTS if vessel in TUGS else CREW_SHIP_SLOTS):
            # Must equal the seeded row field by field (CrewPositionRule.Matches); Capacity is not seeded, so it stays absent (null).
            positions.append({'TenantId': TENANT, 'VesselId': vessel, 'PositionId': seed_id(vessel, 'position/' + slot), 'Code': code,
                              'Rank': rank, 'Department': department, 'Provenance': 'SyntheticUnverified'})
    capability = {field: group for group, fields in CREW_PROFILE_GROUPS.items() for field in fields}
    profile_fields = []
    for field, group in capability.items():
        rule = {'Field': field, 'Purpose': CREW_PROFILE_PURPOSE,
                'ReadCapability': f'crew.profile.{group}.read', 'WriteCapability': f'crew.profile.{group}.write'}
        if field in CREW_CONTROLLED:
            rule['ControlledValues'] = CREW_CONTROLLED[field]
        profile_fields.append(rule)
    return {
        'CrewAssignmentPolicy': {'Version': CREW_ASSIGNMENT_VERSION, 'TimeZone': CREW_TIME_ZONE,
                                 'EffectiveStatuses': ['Onboard'], 'PlannedStatuses': ['Planned'],
                                 'Provenances': ['SyntheticUnverified', 'UserDeclaredUnverified', 'ImportedDeclaredUnverified'],
                                 'RequireSourceObservation': False},
        'CrewPositionPolicy': {'Version': CREW_POSITION_VERSION, 'SourceReference': CREW_FICTIONAL + ' (UatMasterDataFixtures crew slots)',
                               'TimeZone': CREW_TIME_ZONE, 'PeriodSemantics': 'StartInclusiveEndExclusive', 'Positions': positions},
        'CrewIdentityPolicy': {'Version': CREW_IDENTITY_VERSION, 'Purpose': CREW_IDENTITY_PURPOSE, 'SourceReference': CREW_FICTIONAL,
                               'EmployeeNumberMode': 'MutableDeclaration', 'TenantIds': [TENANT],
                               'Fields': [{'Field': f, 'Purpose': CREW_IDENTITY_PURPOSE, 'ReadCapability': 'crew.profile.identity.read',
                                           'WriteCapability': 'crew.profile.identity.write'} for f in ('FullName', 'EmployeeNo')]},
        'CrewProfilePolicy': {'Version': CREW_PROFILE_VERSION, 'ImportPurpose': CREW_PROFILE_PURPOSE, 'ActiveKeyId': CREW_KEY_ID,
                              'KeyReferences': {CREW_KEY_ID: CREW_KEY_REF}, 'Fields': profile_fields},
    }


def crew_key_valid(value: str) -> bool:
    try:
        return len(base64.b64decode(value, validate=True)) == 32
    except (ValueError, TypeError):
        return False


def crew_secrets(_args=None) -> None:
    """Once per host: the AES-256 key for crew identity/profile fields (32 random bytes, base64). Never rewritten: data
    encrypted with it is unreadable without it. Never printed. secrets/crew.env must be kept with every database backup."""
    path = SECRETS / 'crew.env'
    if path.exists():
        if not crew_key_valid(read_env(path).get(CREW_KEY_REF, '')):
            fail('crew_key_invalid: secrets/crew.env exists but holds no 32-byte key; repair it by hand, never replace it')
        os.chmod(path, 0o600)
        print('crew key present')
        return
    write_private(path, f'{CREW_KEY_REF}={base64.b64encode(secrets.token_bytes(32)).decode("ascii")}\n')
    close_directories()
    print('crew key created')


COPILOT_KEY_REF = 'POSEIDON_COPILOT_API_KEY'
COPILOT_TEST = 'Copilot__Provider=TEST_EXTRACT\n'


def copilot_secrets(_args=None) -> None:
    """secrets/copilot.env must exist before compose runs. Created with the built-in TEST_EXTRACT provider (no external
    model, no key); an existing file (possibly holding an operator's key) is never rewritten here."""
    path = SECRETS / 'copilot.env'
    if path.exists():
        os.chmod(path, 0o600)
        print('copilot settings present')
        return
    write_private(path, COPILOT_TEST)
    close_directories()
    print('copilot settings created (test provider)')


def copilot_key(args) -> None:
    """The operator (a person, never an agent) types the Anthropic API key at a hidden prompt. It is written only to
    secrets/copilot.env (mode 600) under an environment name the API reads through Copilot:ApiKeyReference; it is never
    printed, logged or passed on a command line. The API container is then recreated with the current tag."""
    import getpass
    path = SECRETS / 'copilot.env'
    # A chosen model (copilot-model) survives a key change or removal.
    model = [line for line in (path.read_text(encoding='utf-8').splitlines() if path.exists() else []) if line.startswith('Copilot__Model=')]
    if args.remove:
        write_private(path, COPILOT_TEST + ''.join(m + '\n' for m in model), overwrite=True)
        print('copilot set to the built-in test provider')
    else:
        key = getpass.getpass('Anthropic API key (hidden): ').strip()
        if not re.fullmatch(r'sk-ant-[A-Za-z0-9_\-]{20,250}', key):
            fail('copilot_key_invalid: expected an Anthropic API key (sk-ant-...); nothing was written')
        write_private(path, f'Copilot__Provider=ANTHROPIC\nCopilot__ApiKeyReference={COPILOT_KEY_REF}\n{COPILOT_KEY_REF}={key}\n' + ''.join(m + '\n' for m in model), overwrite=True)
        del key
        print('copilot key stored in secrets/copilot.env (Anthropic provider)')
    restart_api()


COPILOT_MODELS = ('claude-haiku-5-5', 'claude-sonnet-5-5', 'claude-opus-5-5')


def copilot_model(args) -> None:
    """Sets Copilot:Model in secrets/copilot.env (other lines, including a stored key, are kept as they are and never
    printed), then recreates the API. Only the listed Claude models are accepted."""
    if args.model not in COPILOT_MODELS:
        fail('copilot_model_invalid: choose one of ' + ', '.join(COPILOT_MODELS))
    path = SECRETS / 'copilot.env'
    lines = path.read_text(encoding='utf-8').splitlines() if path.exists() else COPILOT_TEST.splitlines()
    kept = [line for line in lines if not line.startswith('Copilot__Model=')]
    write_private(path, '\n'.join([*kept, f'Copilot__Model={args.model}']) + '\n', overwrite=True)
    print(f'copilot model set to {args.model}')
    restart_api()


def restart_api() -> None:
    tag = (HOME / 'deployed-tag').read_text(encoding='utf-8').strip() if (HOME / 'deployed-tag').exists() else ''
    if not tag:
        print('no deployed tag: the next deploy.sh run applies it')
        return
    subprocess.run(['docker', 'compose', '-f', str(HOME / 'compose.uat.yaml'), 'up', '-d', '--no-deps', 'api'], cwd=HOME,
                   env={**os.environ, 'POSEIDON_TAG': tag}, check=True, stdout=subprocess.DEVNULL)
    print(f'api recreated with {tag}')


def files_secrets(_args=None) -> None:
    """Once per host: the MinIO root credentials and the same pair for the API. Existing files are never rewritten."""
    if (SECRETS / 's3.env').exists() and (SECRETS / 'files.env').exists():
        print('file secrets present')
        return
    if (SECRETS / 's3.env').exists() or (SECRETS / 'files.env').exists():
        fail('file_secrets_partial: compare secrets/s3.env and secrets/files.env by hand')
    user = 'poseidon' + secrets.token_hex(8)
    credential = secrets.token_urlsafe(32)
    root_pair = {'MINIO_ROOT_USER': user, 'MINIO_ROOT_PASSWORD': credential}
    write_private(SECRETS / 's3.env', ''.join(f'{name}={value}\n' for name, value in root_pair.items()))
    write_private(SECRETS / 'files.env', f'{FILE_ACCESS_REF}={user}\n{FILE_SECRET_REF}={credential}\n')
    close_directories()
    print('file secrets created')


def _sign(key: bytes, text: str) -> bytes:
    return hmac.new(key, text.encode('utf-8'), hashlib.sha256).digest()


def signing_key(secret: str, day: str, region: str, service: str = 's3') -> bytes:
    return _sign(_sign(_sign(_sign(('AWS4' + secret).encode('utf-8'), day), region), service), 'aws4_request')


def s3_request(method: str, path: str, query: str, body: bytes, access: str, secret: str, endpoint: str = S3_ADMIN,
               now: datetime.datetime | None = None) -> urllib.request.Request:
    """AWS Signature Version 4 for a path-style request. query is already canonical ('versioning=' or '')."""
    now = now or datetime.datetime.now(datetime.timezone.utc)
    stamp, day = now.strftime('%Y%m%dT%H%M%SZ'), now.strftime('%Y%m%d')
    host = endpoint.split('://', 1)[1]
    payload = hashlib.sha256(body).hexdigest()
    headers = {'host': host, 'x-amz-content-sha256': payload, 'x-amz-date': stamp}
    signed = ';'.join(sorted(headers))
    canonical = '\n'.join([method, path, query, *(f'{k}:{headers[k]}' for k in sorted(headers)), '', signed, payload])
    scope = f'{day}/{S3_REGION}/s3/aws4_request'
    to_sign = '\n'.join(['AWS4-HMAC-SHA256', stamp, scope, hashlib.sha256(canonical.encode('utf-8')).hexdigest()])
    signature = hmac.new(signing_key(secret, day, S3_REGION), to_sign.encode('utf-8'), hashlib.sha256).hexdigest()
    request = urllib.request.Request(endpoint + path + ('?' + query if query else ''), data=body if method == 'PUT' else None, method=method)
    request.add_header('x-amz-content-sha256', payload)
    request.add_header('x-amz-date', stamp)
    request.add_header('Authorization', f'AWS4-HMAC-SHA256 Credential={access}/{scope}, SignedHeaders={signed}, Signature={signature}')
    return request


VERSIONING_ON = b'<VersioningConfiguration xmlns="http://s3.amazonaws.com/doc/2006-03-01/"><Status>Enabled</Status></VersioningConfiguration>'


def storage(_args=None, wait: float = 120) -> None:
    """Idempotent: the evidence bucket exists and has versioning Enabled (the API refuses an unversioned bucket)."""
    env = read_env(SECRETS / 's3.env')
    access, secret = env['MINIO_ROOT_USER'], env['MINIO_ROOT_PASSWORD']
    until = time.monotonic() + wait
    while True:
        try:
            with urllib.request.urlopen(S3_ADMIN + '/minio/health/ready', timeout=5):
                break
        except (urllib.error.URLError, OSError):
            if time.monotonic() > until:
                fail('storage_not_ready')
            time.sleep(2)
    try:
        urllib.request.urlopen(s3_request('PUT', '/' + S3_BUCKET, '', b'', access, secret), timeout=30).close()
    except urllib.error.HTTPError as error:
        if error.code != 409:   # 409 BucketAlreadyOwnedByYou: created by an earlier run
            fail(f'storage_bucket_failed_{error.code}')
    urllib.request.urlopen(s3_request('PUT', '/' + S3_BUCKET, 'versioning=', VERSIONING_ON, access, secret), timeout=30).close()
    with urllib.request.urlopen(s3_request('GET', '/' + S3_BUCKET, 'versioning=', b'', access, secret), timeout=30) as response:
        if b'<Status>Enabled</Status>' not in response.read():
            fail('storage_versioning_not_enabled')
    print(f'storage ready: bucket {S3_BUCKET}, versioning enabled')


def close_directories() -> None:
    """Only 'deploy' may enter these. Some files inside must stay readable for another container user (see init)."""
    for path in (SECRETS, STATE, CONFIG, HOME / 'keycloak', HOME / 'backups', HOME / 'logs'):
        if path.exists():
            try:
                os.chmod(path, 0o700)
            except OSError:
                print(f'WARN cannot change the mode of {path.name}/ (owner?)', file=sys.stderr)


def render() -> None:
    caps = capabilities()
    profiles = update_profiles(caps)
    known = set(caps['permissions'])
    roles, role_catalog, nav = navigation(caps)
    memberships = []
    for user in load_users():
        perms = [p for p in profiles[user['profile']] if p in known and not never_opened(p)]
        memberships.append({
            'Issuer': issuer(), 'Subject': user['subject'], 'ActorId': user['actorId'], 'TenantId': TENANT,
            'Permissions': perms, 'TenantWideRead': True, 'TenantWideManage': user['profile'] in MANAGE_PROFILES,
            'VesselGrants': [], 'RoleReferences': roles, 'ActiveCompanyId': COMPANY, 'ActorKind': 'Human',
            **(appointments(user['actorId'], roles[0]) if user['profile'] in APPROVAL_PROFILES else {})})
    config = {
        'Logging': {'LogLevel': {'Default': 'Information', 'Microsoft.AspNetCore': 'Warning'}},
        'Authentication': {'Oidc': {'Authority': issuer(), 'Issuer': issuer(), 'ClientId': CLIENT_ID,
                                    'ClientSecretReference': 'POSEIDON_OIDC_CLIENT_SECRET', 'Memberships': memberships}},
        'DataProtection': {'KeyDirectory': '/var/lib/poseidon/keys'},
        'RateLimiting': {'Store': 'Postgres', 'PartitionKeyReference': 'POSEIDON_RATE_LIMIT_KEY'},
        # No SMTP in UAT: queued invitation e-mail is finalized as NOT_CONFIGURED; admins share links by hand.
        'InvitationDelivery': {'Mode': 'Disabled'},
        'WorkspaceContext': {'RoleCatalog': role_catalog},
        'WorkspaceNavigation': nav,
        'SecureFiles': files_settings(),
        'Notifications': {'Rules': notification_rules()},
        **crew_settings(),
    }
    write_private(CONFIG / 'appsettings.Staging.json', json.dumps(config, indent=1), overwrite=True)
    os.chmod(CONFIG / 'appsettings.Staging.json', 0o644)  # read by the non-root container user; holds no secret
    close_directories()
    print(f'rendered: {len(memberships)} membership(s), {len(roles)} navigation role(s)')


def realm(client_secret: str) -> dict:
    app = f'https://{domain()}'
    return {
        'realm': REALM_NAME, 'enabled': True, 'sslRequired': 'external',
        'displayName': 'POSEIDON', 'displayNameHtml': 'POSEIDON', 'loginTheme': 'poseidon',
        'registrationAllowed': False, 'resetPasswordAllowed': False, 'rememberMe': False,
        'bruteForceProtected': True, 'failureFactor': 10, 'passwordPolicy': 'length(12) and notUsername',
        # U-03: tokens stay short (5 min); they only prove the sign-in. The application session is the API cookie
        # (30 min sliding idle, 10 h cap; FoundationIdentity). The IdP SSO session matches it, so a return to /login
        # inside these windows does not ask for the password again and never outlives the application's cap.
        'accessTokenLifespan': 300, 'ssoSessionIdleTimeout': 1800, 'ssoSessionMaxLifespan': 36000,
        'internationalizationEnabled': True, 'supportedLocales': ['tr', 'en'], 'defaultLocale': 'tr',
        'clients': [{'clientId': CLIENT_ID, 'enabled': True, 'protocol': 'openid-connect', 'publicClient': False,
                     'secret': client_secret, 'standardFlowEnabled': True, 'directAccessGrantsEnabled': False,
                     'serviceAccountsEnabled': False, 'redirectUris': [app + '/signin-oidc'], 'webOrigins': [app],
                     'attributes': {'pkce.code.challenge.method': 'S256',
                                    'post.logout.redirect.uris': app + '/signout-callback-oidc'}}],
    }


def init(args) -> None:
    if not re.fullmatch(r'[a-z0-9.-]+\.[a-z]{2,}', args.domain):
        fail('domain_invalid')
    if (STATE / 'initialized').exists():
        fail('already_initialized: secrets are never rotated by init')
    write_private(HOME / '.env', f'UAT_DOMAIN={args.domain}\n')
    pg, kc_db = secrets.token_urlsafe(32), secrets.token_urlsafe(32)
    client = secrets.token_urlsafe(48)
    write_private(SECRETS / 'postgres-password', pg)
    write_private(SECRETS / 'keycloak-db-password', kc_db)
    write_private(SECRETS / 'db.env', f'POSEIDON_DATABASE=Host=postgres;Port=5432;Database=poseidon;Username=poseidon;Password={pg};Include Error Detail=false\n')
    write_private(SECRETS / 'api.env', f'POSEIDON_OIDC_CLIENT_SECRET={client}\nPOSEIDON_RATE_LIMIT_KEY={secrets.token_urlsafe(48)}\n')
    write_private(SECRETS / 'keycloak.env', f'KC_DB_PASSWORD={kc_db}\nKC_BOOTSTRAP_ADMIN_USERNAME=uat-bootstrap\nKC_BOOTSTRAP_ADMIN_PASSWORD={secrets.token_urlsafe(32)}\n')
    write_private(REALM / f'{REALM_NAME}-realm.json', json.dumps(realm(client), indent=1))
    # These three hold secrets and are read by other container users (keycloak, postgres), so they cannot be 0600.
    # Their parent directories are 0700 (close_directories): no other user of the host can reach them.
    os.chmod(REALM / f'{REALM_NAME}-realm.json', 0o644)
    os.chmod(SECRETS / 'postgres-password', 0o644)
    os.chmod(SECRETS / 'keycloak-db-password', 0o644)
    write_private(STATE / 'users.json', '[]')
    close_directories()
    write_private(STATE / 'initialized', 'ok\n')
    print('initialized. Next: first deploy (GitHub Actions), then: python3 manage.py add-user <name> --profile admin')


def compose(*cmd: str, stdin: str | None = None, capture: bool = False) -> str:
    tag = (HOME / 'deployed-tag').read_text().strip() if (HOME / 'deployed-tag').exists() else ''
    if not tag:
        fail('not_deployed_yet')
    env = dict(os.environ, POSEIDON_TAG=tag)
    # Never put a secret in cmd: arguments are visible to every process of the host. Use stdin.
    result = subprocess.run(['docker', 'compose', '-f', str(HOME / 'compose.uat.yaml'), *cmd], cwd=HOME, env=env,
                            input=stdin, text=True, stdout=subprocess.PIPE if capture else None, check=True)
    return result.stdout if capture else ''


KCADM = '/opt/keycloak/bin/kcadm.sh'


def kcadm(script: str, stdin: str = '', capture: bool = False) -> str:
    # kcadm reads KC_CLI_PASSWORD itself, so the administrator password is no argument either.
    login = (f'KC_CLI_PASSWORD=$KC_BOOTSTRAP_ADMIN_PASSWORD {KCADM} config credentials --server http://localhost:8080/auth '
             '--realm master --user "$KC_BOOTSTRAP_ADMIN_USERNAME" >/dev/null </dev/null && ')
    return compose('exec', '-T', 'keycloak', 'bash', '-c', login + script, stdin=stdin, capture=capture)


def keycloak_id(username: str) -> str | None:
    found = json.loads(kcadm(f'{KCADM} get users -r {REALM_NAME} -q exact=true -q username={username} --fields id,username', capture=True))
    found = [u for u in found if u['username'] == username]
    if len(found) > 1:
        fail('keycloak_user_lookup_failed')
    if found and not re.fullmatch(r'[0-9a-f-]{36}', found[0]['id']):
        fail('keycloak_user_id_unexpected')
    return found[0]['id'] if found else None


def has_password(subject: str) -> bool:
    return any(c.get('type') == 'password' for c in json.loads(kcadm(f'{KCADM} get users/{subject}/credentials -r {REALM_NAME}', capture=True)))


def new_temporary_password(username: str, subject: str) -> None:
    one_time = secrets.token_urlsafe(12)  # temporary sign-in credential, shown once
    kcadm(f'{KCADM} update users/{subject}/reset-password -r {REALM_NAME} -n -f -',
          stdin=json.dumps({'type': 'password', 'temporary': True, 'value': one_time}))
    print(f'One-time temporary password of {username} (change on first login): {one_time}')


def take_lock(wait: float = 10) -> int | None:
    """One change at a time, shared with deploy.sh and restore.sh. The lock ends with this process."""
    if fcntl is None:
        return None
    STATE.mkdir(parents=True, exist_ok=True)
    path = STATE / 'lock'
    fd = os.open(path, os.O_RDWR | os.O_CREAT, 0o600)
    inherited = os.environ.get('POSEIDON_LOCK_FD', '')
    if inherited.isdigit():  # started by deploy.sh: its open file already holds the lock and taking it again succeeds
        try:
            if os.path.samestat(os.fstat(int(inherited)), os.fstat(fd)):
                os.close(fd)
                fd = int(inherited)
        except OSError:
            pass
    end = time.monotonic() + wait
    while True:
        try:
            fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
            return fd
        except BlockingIOError:
            if time.monotonic() >= end:
                fail('busy: a deploy, a restore or another manage.py command is running; try again later')
            time.sleep(0.5)


def restart_api() -> None:
    """A new API container reads the new memberships. clamd lives in the API's network namespace (the API scans on
    127.0.0.1), so it follows the new container."""
    compose('up', '-d', '--force-recreate', '--no-deps', 'api')
    compose('up', '-d', '--force-recreate', '--no-deps', 'clamav')


def add_user(args) -> None:
    """Can be repeated after an interruption: every step that is already done is kept, the password comes last."""
    if not re.fullmatch(r'[a-z][a-z0-9._-]{2,40}', args.username):
        fail('username_invalid')
    users = load_users()
    user = next((u for u in users if u['username'] == args.username), None)
    if user and user['profile'] != args.profile:
        fail('user_exists: use set-profile to change the profile')
    subject = keycloak_id(args.username)
    if user and user['subject'] != subject:
        fail('keycloak_account_differs: the recorded account is missing in Keycloak or was replaced')
    if subject is None:
        kcadm(f'{KCADM} create users -r {REALM_NAME} -f -', stdin=json.dumps({
            'username': args.username, 'enabled': True, 'firstName': args.first_name or args.username,
            'lastName': args.last_name or 'UAT', 'email': f'{args.username}@example.invalid', 'emailVerified': True}))
        subject = keycloak_id(args.username) or fail('keycloak_user_lookup_failed')
    complete = user is not None and has_password(subject)
    if user is None:
        users.append({'username': args.username, 'profile': args.profile, 'subject': subject, 'actorId': str(uuid.uuid4())})
        write_private(STATE / 'users.json', json.dumps(users, indent=1), overwrite=True)
    render()
    restart_api()
    if complete:
        print(f'user {args.username} ({args.profile}) already exists and keeps its password; use reset-password for a new one')
        return
    print(f'user {args.username} ({args.profile}) created')
    new_temporary_password(args.username, subject)


def reset_password(args) -> None:
    user = next((u for u in load_users() if u['username'] == args.username), None)
    if user is None:
        fail('user_not_found')
    if keycloak_id(args.username) != user['subject']:
        fail('keycloak_account_differs: the recorded account is missing in Keycloak or was replaced')
    new_temporary_password(args.username, user['subject'])


def set_profile(args) -> None:
    users = load_users()
    user = next((u for u in users if u['username'] == args.username), None)
    if user is None:
        fail('user_not_found')
    user['profile'] = args.profile
    write_private(STATE / 'users.json', json.dumps(users, indent=1), overwrite=True)
    render()
    restart_api()
    print(f'user {args.username} is now {args.profile}')


def branding(_args=None) -> None:
    # Idempotent: applies the POSEIDON login theme and Turkish/English locales to an existing realm.
    kcadm(f"{KCADM} update realms/{REALM_NAME} -s loginTheme=poseidon -s displayName=POSEIDON "
          "-s displayNameHtml=POSEIDON -s internationalizationEnabled=true -s defaultLocale=tr "
          "-s 'supportedLocales=[\"tr\",\"en\"]'")
    print('branding applied')


def list_users(_args) -> None:
    for u in load_users():
        print(f"{u['username']:<24} {u['profile']}")


def main() -> None:
    parser = argparse.ArgumentParser()
    sub = parser.add_subparsers(dest='cmd', required=True)
    p = sub.add_parser('init')
    p.add_argument('--domain', required=True)
    p.set_defaults(fn=init)
    p = sub.add_parser('add-user')
    p.add_argument('username')
    p.add_argument('--profile', choices=['admin', 'po', 'viewer', 'proje', *APPROVAL_PROFILES], required=True)
    p.add_argument('--first-name')
    p.add_argument('--last-name')
    p.set_defaults(fn=add_user)
    p = sub.add_parser('set-profile')
    p.add_argument('username')
    p.add_argument('--profile', choices=['admin', 'po', 'viewer', 'proje', *APPROVAL_PROFILES], required=True)
    p.set_defaults(fn=set_profile)
    p = sub.add_parser('reset-password')
    p.add_argument('username')
    p.set_defaults(fn=reset_password)
    sub.add_parser('render').set_defaults(fn=lambda _a: render())
    sub.add_parser('list-users').set_defaults(fn=list_users)
    sub.add_parser('branding').set_defaults(fn=branding)
    sub.add_parser('files-secrets').set_defaults(fn=files_secrets)
    sub.add_parser('storage').set_defaults(fn=storage)
    sub.add_parser('crew-secrets').set_defaults(fn=crew_secrets)
    sub.add_parser('copilot-secrets').set_defaults(fn=copilot_secrets)
    p_copilot = sub.add_parser('copilot-key')
    p_copilot.add_argument('--remove', action='store_true')
    p_copilot.set_defaults(fn=copilot_key)
    p_model = sub.add_parser('copilot-model')
    p_model.add_argument('model')
    p_model.set_defaults(fn=copilot_model)
    args = parser.parse_args()
    if args.cmd != 'list-users':
        take_lock()
    args.fn(args)


if __name__ == '__main__':
    main()
