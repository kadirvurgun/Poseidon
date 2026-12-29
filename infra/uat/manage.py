#!/usr/bin/env python3
"""POSEIDON UAT operator tool. Runs on the VPS as the 'deploy' user in /opt/poseidon-uat.

  python3 manage.py init --domain uat.example.com
  python3 manage.py add-user ayse.po --profile po        # prints a one-time temporary password
  python3 manage.py add-user ayse.po --profile po --email ayse@example.invalid --display-name "Ayse PO"
  python3 manage.py render                               # re-render config after capabilities change
  python3 manage.py set-profile ayse.po --profile onay  # change an existing account's profile
  python3 manage.py reset-password ayse.po               # prints a new one-time temporary password
  python3 manage.py list-users
  python3 manage.py migrate-local                        # once after the Keycloak removal: a temporary password per account, then adopt-users
  python3 manage.py adopt-users                          # move users from the operator configuration into the database (screen-managed)
  python3 manage.py mail-secrets                         # Mailpit mailbox login (once; deploy.sh runs it)
  python3 manage.py mail-secrets --rotate                # a new mailbox password; recreates mailpit
  python3 manage.py files-secrets                        # S3 secrets for evidence files (once; never rotated; deploy.sh runs it)
  python3 manage.py storage                              # S3 bucket + versioning (idempotent; deploy.sh runs it)
  python3 manage.py crew-secrets                         # crew identity/profile key (once; never rotated; deploy.sh runs it)
  python3 manage.py copilot-secrets                      # secrets/copilot.env with the built-in test provider (deploy.sh runs it)
  python3 manage.py app-db-secrets                       # secrets/app-db.env: the API's least-privilege database login (once; deploy.sh runs it)
  python3 manage.py db-roles                             # (re)apply app-role.sql: role poseidon_app and its grants (idempotent; deploy.sh runs it after migrate)
  python3 manage.py copilot-key                          # the operator types the Anthropic API key (hidden); restarts the API
  python3 manage.py copilot-key --remove                 # back to the built-in test provider; restarts the API
  python3 manage.py copilot-model claude-sonnet-5-6      # the Claude model of the assistant; restarts the API

SYNTHETIC UAT ONLY. The admin/po/viewer profiles never include human-authority permissions
(verify/approve/decide/attest/sign...) and never create appointments. The admin-onay and onay
profiles add them, with FICTIONAL appointments, only for accounts an operator puts there by name
(set-profile / add-user). Nothing recorded with them is a pilot, safety or regulatory sign-off. No secret is printed except a
new user's one-time temporary password and a newly created Mailpit mailbox password (on a terminal only).

IDENTITY-LOCAL-01: POSEIDON is its own identity provider. Accounts and password hashes live in the POSEIDON database; this
tool sets passwords through the migrator image ('identity set-password', password on stdin only). There is no Keycloak.

IDENTITY-ADOPT (PO 13.12.2026): users, roles, permissions and companies are managed on the screen (Ayarlar > Organizasyon >
Şirketler ve kullanıcılar). 'adopt-users' hands every user of users.json to the database ('identity adopt-configured') and
then stops rendering it into Authentication:Oidc:Memberships ('managed': 'database' in users.json). The database is written
first and the configuration entry is removed only after the migrator confirmed the user, so an administrator always exists.
Users the database cannot take over (the approval profiles: their FICTIONAL appointments exist only in the configuration)
stay operator entries; they are listed on the screen with the "Operatör yapılandırması" badge. No break-glass entry is
rendered: an operator recovers access with 'add-user <name> --profile admin' (a new administrator, adopted the same way).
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
SECRETS, STATE, CONFIG = HOME / 'secrets', HOME / 'state', HOME / 'config'
TENANT = '10000000-0000-0000-0000-000000000001'   # backend/seed/synthetic-demo.json
TENANT_CODE = 'DEMO-A'                            # its code in the same file
# IDENTITY-LOCAL-01: the issuer of every local session (LocalIdentityPolicy.LocalIssuer); a user's subject is its actor id.
LOCAL_ISSUER = 'urn:poseidon:local'
# Mailpit (compose service mailpit) in the API's network namespace: SMTP on loopback, so Security=None is allowed.
SMTP_HOST, SMTP_PORT = '127.0.0.1', 1025
MAIL_UI_USER = 'uat'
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
SYSTEM_ADMINISTRATOR_PROFILES = ('admin-onay',)
SHIP, TUG = '30000000-0000-0000-0000-000000000001', '30000000-0000-0000-0000-000000000002'
# backend/seed/synthetic-fleet.json (U-13): more FICTIONAL ships and a second tug. Users read them through TenantWideRead;
# the approval profiles get the same FICTIONAL duties on them. Ids are derived, so a re-render adds rows and changes none.
SHIPS = (SHIP, '30000000-0000-0000-0000-000000000004', '30000000-0000-0000-0000-000000000005', '30000000-0000-0000-0000-000000000006')
TUGS = (TUG, '30000000-0000-0000-0000-000000000007')
# Fixed window: recorded acts hash their appointment, so a re-render must not change it.
APPOINTED_FROM, APPOINTED_UNTIL = '2026-12-01T00:00:00+00:00', '2027-06-01T00:00:00+00:00'
APPOINTMENT_SOURCE = 'KURGUSAL UAT gorevlendirmesi'
# SET-01 (12.12.2026): config.draft is no longer admin-only. A customer user ('po') must be able to draft the company
# definition lists (ports, suppliers, permit work types, required certificates); approving them (config.approve) is an
# authority permission and stays out of 'po', so a second named person still approves each list.
ADMIN_ONLY = {'membership.manage', 'membership.security.suspend', 'record.hold', 'record.retention.manage',
              'record.purge.request'}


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
    return LOCAL_ISSUER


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
        # PO request 13.12.2026 ("uygulamayi o hesapla kurgulayacaksin"): the setup account sees everything, the UAT/pilot/value
        # project screens included, except the release-gate and expert-verdict permissions (never_opened), which no profile holds.
        'admin-onay': everyday + approvals,
        # No membership.manage: the API refuses data-owner sign-off to identity administrators. No security suspension either.
        'onay': [p for p in ordinary + approvals if p not in ADMIN_ONLY],
        'viewer': [p for p in ordinary if p.endswith('.read') or p in ('workspace.search', 'mode.tug', 'mode.cross', 'notification.acknowledge')],
        # Project team only: product screens plus the UAT/pilot/value project screens, without any decision permission.
        'proje': everyday,
    }


# IDENTITY-ADOPT: a database-managed user's role context is the role id of its bundles (MembershipRoleBundles.RoleId), not the
# configured navigation role. Each bundle gets the same whole-menu lens, so screen-managed users keep their menu.
# test_uat_deploy checks these codes against backend/Poseidon.Domain/MembershipGrantPolicy.cs.
ROLE_BUNDLES = (('master', 'Kaptan', 'Master'), ('tug-master', 'Römorkör kaptanı', 'Tug master'), ('dpa-hseq', 'DPA / HSEQ', 'DPA / HSEQ'),
                ('chief-engineer', 'Başmühendis', 'Chief engineer'), ('crew-oow', 'Vardiya zabiti', 'Officer of the watch'),
                ('shore-ops', 'Kara operasyonları', 'Shore operations'), ('regulatory-assurance', 'Mevzuat ve güvence', 'Regulatory assurance'),
                ('tenant-admin', 'Kiracı yöneticisi', 'Tenant administrator'), ('read-only', 'Salt okunur', 'Read only'),
                ('system-admin', 'Sistem yöneticisi', 'System administrator'))


def bundle_role_id(code: str) -> str:
    """MembershipRoleBundles.RoleId: the first 16 bytes of SHA-256 read as a .NET Guid (little-endian fields)."""
    digest = hashlib.sha256(f'POSEIDON-ROLE-BUNDLE-v1:{code}'.encode('utf-8')).digest()
    return str(uuid.UUID(bytes_le=digest[:16]))


def navigation(caps: dict) -> tuple[list, dict, dict]:
    keys = caps['navigationKeys']
    # One lens with the whole menu. It is presentation only; the server still intersects it with permissions.
    ref = str(uuid.uuid5(uuid.NAMESPACE_URL, ROLE_NAMESPACE + 'all'))
    labels = [{'TenantId': TENANT, 'Reference': ref, 'Tr': 'Tüm menüler (UAT)', 'En': 'All menus (UAT)'}]
    mappings = [{'TenantId': TENANT, 'Reference': ref, 'Modes': ['Fleet', 'Ship', 'Tug'], 'Keys': list(keys)}]
    for code, tr, en in ROLE_BUNDLES:
        bundle = bundle_role_id(code)
        labels.append({'TenantId': TENANT, 'Reference': bundle, 'Tr': f'{tr} (UAT tüm menüler)', 'En': f'{en} (UAT all menus)'})
        mappings.append({'TenantId': TENANT, 'Reference': bundle, 'Modes': ['Fleet', 'Ship', 'Tug'], 'Keys': list(keys)})
    version = 'UAT-NAVIGATION-v3'
    return [ref], {'Version': version, 'Roles': labels}, {'Version': version, 'Mappings': mappings}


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


def save_users(users: list) -> None:
    write_private(STATE / 'users.json', json.dumps(users, indent=1), overwrite=True)


def default_email(username: str) -> str:
    return f'{username}@uat.invalid'   # .invalid never resolves; Mailpit catches every UAT mail anyway


def localize_users() -> list:
    """IDENTITY-LOCAL-01, once and idempotent: entries written in the Keycloak era carry a Keycloak subject. A local
    account's subject is its actor id; the actor id (and with it every recorded act) stays the same."""
    users = load_users()
    changed = False
    for user in users:
        local = {'subject': user['actorId'], 'identity': 'local'}
        if any(user.get(k) != v for k, v in local.items()):
            user.update(local)
            changed = True
    if changed:
        save_users(users)
    return users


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
                                 'RequireSourceObservation': False,
                                 # RAD-004: no approved rest-hour rule exists yet (LedgerCrewWorkRestSource keeps REST_HOURS
                                 # UNKNOWN), so an Enforced gate would refuse every onboard declaration. Until the company
                                 # approves that rule, UAT runs the gate as Advisory: the save is not refused, the result is
                                 # still evaluated, audited (crew_assignment_not_eligible_advisory) and shown with a warning.
                                 'SuitabilityGate': 'Advisory'},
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


COPILOT_MODELS = ('claude-haiku-5-5', 'claude-sonnet-5-5', 'claude-opus-5-5', 'claude-sonnet-5-6', 'claude-opus-5-6')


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


# INF-01: the API connects as poseidon_app (app-role.sql), never as the bootstrap superuser 'poseidon' of secrets/db.env, which
# stays the owner of every object and the login of the migrator, backup.sh and restore.sh only.
APP_DB_ENV = 'app-db.env'
APP_ROLE = 'poseidon_app'
APP_ROLE_SQL = 'app-role.sql'
APP_ROLE_PLACEHOLDER = '__POSEIDON_APP_VERIFIER__'
SCRAM_VERIFIER = re.compile(r'SCRAM-SHA-256\$[0-9]+:[A-Za-z0-9+/=]+\$[A-Za-z0-9+/=]+:[A-Za-z0-9+/=]+')


def scram_verifier(password: str, salt: bytes | None = None, iterations: int = 4096) -> str:
    """The SCRAM-SHA-256 verifier PostgreSQL stores for a password (RFC 5802/7677). Sending the verifier instead of the password
    keeps the password out of every server log and statement view. The password is ASCII (token_urlsafe): SASLprep keeps it."""
    salt = salt if salt is not None else secrets.token_bytes(16)
    salted = hashlib.pbkdf2_hmac('sha256', password.encode('utf-8'), salt, iterations)
    stored = hashlib.sha256(hmac.new(salted, b'Client Key', hashlib.sha256).digest()).digest()
    server = hmac.new(salted, b'Server Key', hashlib.sha256).digest()
    b64 = lambda raw: base64.b64encode(raw).decode('ascii')
    return f'SCRAM-SHA-256${iterations}:{b64(salt)}${b64(stored)}:{b64(server)}'


def app_db_password() -> str:
    found = re.search(r'Password=([^;\n]+)', (SECRETS / APP_DB_ENV).read_text(encoding='utf-8'))
    if not found or not re.fullmatch(r'[A-Za-z0-9_-]{32,}', found.group(1)):
        fail('app_db_env_invalid: compare secrets/app-db.env by hand')
    return found.group(1)


def app_db_secrets(_args=None) -> None:
    """Once per host: secrets/app-db.env, the API's connection string with the poseidon_app login. compose reads it, so it must
    exist before compose runs (deploy.sh runs this). Never rotated here, never printed."""
    path = SECRETS / APP_DB_ENV
    if path.exists():
        os.chmod(path, 0o600)
        app_db_password()
        print('app database login present')
        return
    credential = secrets.token_urlsafe(32)
    parts = {'Host': 'postgres', 'Port': '5432', 'Database': 'poseidon', 'Username': APP_ROLE, 'Password': credential,
             'Include Error Detail': 'false'}
    write_private(path, 'POSEIDON_DATABASE=' + ';'.join(f'{key}={value}' for key, value in parts.items()) + ';\n')
    close_directories()
    print('app database login created')


def app_role_sql() -> str:
    template = (HOME / APP_ROLE_SQL).read_text(encoding='utf-8')
    if template.count(APP_ROLE_PLACEHOLDER) != 1:
        fail('app_role_sql_invalid')
    verifier = scram_verifier(app_db_password())
    if not SCRAM_VERIFIER.fullmatch(verifier):
        fail('app_role_verifier_invalid')
    return template.replace(APP_ROLE_PLACEHOLDER, verifier)


def db_roles(_args=None) -> None:
    """Creates or repairs poseidon_app and grants exactly its rights (app-role.sql), as the bootstrap superuser inside the
    postgres container. Idempotent; deploy.sh runs it after every migration and before the API starts. The SQL goes on stdin;
    only psql's ERROR lines are passed on (the statement context is dropped: it would hold the verifier)."""
    sql = app_role_sql()
    tag = os.environ.get('POSEIDON_TAG') or ((HOME / 'deployed-tag').read_text().strip() if (HOME / 'deployed-tag').exists() else '')
    if not tag:
        fail('not_deployed_yet')
    result = subprocess.run(['docker', 'compose', '-f', str(HOME / 'compose.uat.yaml'), 'exec', '-T', 'postgres',
                             'psql', '-X', '-q', '-v', 'ON_ERROR_STOP=1', '-U', 'poseidon', '-d', 'poseidon'],
                            cwd=HOME, env=dict(os.environ, POSEIDON_TAG=tag), input=sql, text=True,
                            stdout=subprocess.DEVNULL, stderr=subprocess.PIPE)
    if result.returncode != 0:
        for line in (result.stderr or '').splitlines():
            if line.startswith(('ERROR:', 'psql: error:')):
                print(line[:300], file=sys.stderr)
        fail('db_roles_failed')
    print(f'database role {APP_ROLE}: rights applied')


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
    # keycloak/: left on hosts from before IDENTITY-LOCAL-01 (its realm file holds a client secret); still kept closed.
    for path in (SECRETS, STATE, CONFIG, HOME / 'keycloak', HOME / 'backups', HOME / 'logs'):
        if path.exists():
            try:
                os.chmod(path, 0o700)
            except OSError:
                print(f'WARN cannot change the mode of {path.name}/ (owner?)', file=sys.stderr)


DATABASE = 'database'   # users.json 'managed': the user was adopted; the screen manages it, the configuration no longer lists it


def database_managed(user: dict) -> bool:
    return user.get('managed') == DATABASE


def decision_vessel_grants(profile: str, perms: list) -> list:
    """SEC-HARDENING-20261225 QA M4: PTW, MoC, risk, safety-event, drydock, SIMOPS and assurance decisions now need CanEditVessel
    (directory.write plus TenantWideManage or a vessel grant with CanEdit). The manage profiles have TenantWideManage. A profile
    that is not a manage profile but holds a decision permission (an operator's recorded addition in profiles.json, SYNTHETIC
    UAT only) gets edit grants on the FICTIONAL fleet, so its decision buttons keep working; any other profile keeps read only."""
    if profile in MANAGE_PROFILES or not any(AUTHORITY.search(p) for p in perms):
        return []
    return [{'VesselId': v, 'CanEdit': True} for v in (*SHIPS, *TUGS)]


def membership(user: dict, profiles: dict, known: set, roles: list) -> dict:
    perms = [p for p in profiles[user['profile']] if p in known and not never_opened(p)]
    grants = decision_vessel_grants(user['profile'], perms)
    if grants and 'directory.write' not in perms:
        print(f"WARN user {user['username']}: profile {user['profile']} holds decision permissions without directory.write; "
              'its decisions still answer 403 (CanEditVessel)', file=sys.stderr)
    return {
        'Issuer': issuer(), 'Subject': user['subject'], 'ActorId': user['actorId'], 'TenantId': TENANT,
        'Permissions': perms, 'TenantWideRead': True, 'TenantWideManage': user['profile'] in MANAGE_PROFILES,
        'VesselGrants': grants, 'RoleReferences': roles, 'ActiveCompanyId': COMPANY, 'ActorKind': 'Human',
        # SYSADMIN-01: the setup account is the built-in system administrator (a Human ActorKind only; the API expands it from
        # its catalog without release gates or expert verdicts).
        **({'SystemAdministrator': True} if user['profile'] in SYSTEM_ADMINISTRATOR_PROFILES else {}),
        **(appointments(user['actorId'], roles[0]) if user['profile'] in APPROVAL_PROFILES else {})}


def appointment_role(role_ids: list) -> str | None:
    """The role an overlay appointment names: one the database grant holds (its bundles' role ids), the system
    administrator's first, then the tenant administrator's, then the lowest id. None when the grant reports no role."""
    ids = sorted({str(r).lower() for r in role_ids if isinstance(r, str)})
    for code in ('system-admin', 'tenant-admin'):
        if bundle_role_id(code) in ids:
            return bundle_role_id(code)
    return ids[0] if ids else None


def appointment_overlay(user: dict) -> dict:
    """IDENTITY-ADOPT follow-up: the FICTIONAL duties of an adopted approval user. Duty data only: no permission, scope,
    role reference, company or SystemAdministrator (the API refuses to start otherwise); the database grant governs the
    person, and a suspended or revoked membership makes these duties unusable."""
    return {'Issuer': issuer(), 'Subject': user['subject'], 'ActorId': user['actorId'], 'TenantId': TENANT, 'ActorKind': 'Human',
            **appointments(user['actorId'], user['appointmentRole'])}


def overlay_users(users: list) -> list:
    return [u for u in users if database_managed(u) and u['profile'] in APPROVAL_PROFILES and u.get('appointmentRole')]


def render() -> None:
    caps = capabilities()
    profiles = update_profiles(caps)
    known = set(caps['permissions'])
    roles, role_catalog, nav = navigation(caps)
    # IDENTITY-ADOPT: an adopted user is governed by its database grant; listing it here would shadow that grant again.
    users = localize_users()
    memberships = [membership(user, profiles, known, roles) for user in users if not database_managed(user)]
    overlays = [appointment_overlay(user) for user in overlay_users(users)]
    config = {
        'Logging': {'LogLevel': {'Default': 'Information', 'Microsoft.AspNetCore': 'Warning'}},
        # IDENTITY-LOCAL-01: no external authority. Operator memberships bind local accounts (issuer urn:poseidon:local).
        # IDENTITY-ADOPT: adopted approval users keep their FICTIONAL duties as appointments overlays (never an identity source).
        'Authentication': {'Oidc': {'Memberships': memberships, **({'AppointmentOverlays': overlays} if overlays else {})}},
        # SYSADMIN-02 (PO 13.12.2026): in SYNTHETIC UAT the system administrator approves its own administrative configuration
        # (role publish, identity policy, company rules, tenant definitions) until the tenant approves an identity policy of its
        # own. The product default is off; operational safety, permits, sign-offs and release gates are never covered.
        'Identity': {'SystemAdministratorSelfApprovalDefault': True},
        # UAT runs like an on-prem installation: one tenant, sign-in without an organisation code. MultiTenant is a
        # platform setting (Platform:TenancyMode), changed by the platform operator, not here.
        'Platform': {'TenancyMode': 'SingleTenant', 'DefaultTenantCode': TENANT_CODE},
        'DataProtection': {'KeyDirectory': '/var/lib/poseidon/keys'},
        'RateLimiting': {'Store': 'Postgres', 'PartitionKeyReference': 'POSEIDON_RATE_LIMIT_KEY'},
        # SYNTHETIC UAT: invitations and the identity mails (verification, password reset) go to Mailpit on loopback;
        # nothing leaves the host. Security=None is accepted for a loopback host only (InvitationDeliverySettings).
        'InvitationDelivery': {'Enabled': True, 'PublicBaseUrl': f'https://{domain()}', 'SmtpHost': SMTP_HOST,
                               'SmtpPort': SMTP_PORT, 'Security': 'None', 'From': f'poseidon-uat@{domain()}'},
        'WorkspaceContext': {'RoleCatalog': role_catalog},
        'WorkspaceNavigation': nav,
        'SecureFiles': files_settings(),
        'Notifications': {'Rules': notification_rules()},
        **crew_settings(),
    }
    write_private(CONFIG / 'appsettings.Staging.json', json.dumps(config, indent=1), overwrite=True)
    os.chmod(CONFIG / 'appsettings.Staging.json', 0o644)  # read by the non-root container user; holds no secret
    close_directories()
    print(f'rendered: {len(memberships)} membership(s), {len(overlays)} appointment overlay(s), {len(roles)} navigation role(s)')


def init(args) -> None:
    if not re.fullmatch(r'[a-z0-9.-]+\.[a-z]{2,}', args.domain):
        fail('domain_invalid')
    if (STATE / 'initialized').exists():
        fail('already_initialized: secrets are never rotated by init')
    write_private(HOME / '.env', f'UAT_DOMAIN={args.domain}\n')
    pg = secrets.token_urlsafe(32)
    write_private(SECRETS / 'postgres-password', pg)
    write_private(SECRETS / 'db.env', f'POSEIDON_DATABASE=Host=postgres;Port=5432;Database=poseidon;Username=poseidon;Password={pg};Include Error Detail=false\n')
    write_private(SECRETS / 'api.env', f'POSEIDON_RATE_LIMIT_KEY={secrets.token_urlsafe(48)}\n')
    # Read by the postgres container user, so it cannot be 0600. Its parent directory is 0700 (close_directories):
    # no other user of the host can reach it.
    os.chmod(SECRETS / 'postgres-password', 0o644)
    write_private(STATE / 'users.json', '[]')
    close_directories()
    write_private(STATE / 'initialized', 'ok\n')
    print('initialized. Next: first deploy (GitHub Actions), then: python3 manage.py add-user <name> --profile admin --email <address>')


def compose(*cmd: str, stdin: str | None = None, capture: bool = False) -> str:
    tag = (HOME / 'deployed-tag').read_text().strip() if (HOME / 'deployed-tag').exists() else ''
    if not tag:
        fail('not_deployed_yet')
    env = dict(os.environ, POSEIDON_TAG=tag)
    # Never put a secret in cmd: arguments are visible to every process of the host. Use stdin.
    result = subprocess.run(['docker', 'compose', '-f', str(HOME / 'compose.uat.yaml'), *cmd], cwd=HOME, env=env,
                            input=stdin, text=True, stdout=subprocess.PIPE if capture else None, check=True)
    return result.stdout if capture else ''


def new_temporary_password(user: dict) -> None:
    """Sets a one-time temporary password (change on first sign-in) through the migrator's operator CLI. The password is
    passed on stdin only, never as an argument (arguments are visible to every process of the host), and printed once."""
    one_time = secrets.token_urlsafe(12)  # temporary sign-in credential, shown once
    # Poseidon.DbMigrator IdentityCommand: identity set-password <tenant-code> <account-id> <login-email> [--must-change]
    compose('run', '--rm', '-T', 'migrator', 'identity', 'set-password', TENANT_CODE, user['actorId'],
            user.get('email') or default_email(user['username']), '--must-change', stdin=one_time + '\n')
    print(f"One-time temporary password of {user['username']} (change on first login): {one_time}")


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
    """A new API container reads the new memberships. clamd and Mailpit live in the API's network namespace (the API scans
    on 127.0.0.1:3310 and sends mail to 127.0.0.1:1025), so they follow the new container."""
    compose('up', '-d', '--force-recreate', '--no-deps', 'api')
    compose('up', '-d', '--force-recreate', '--no-deps', 'clamav')
    compose('up', '-d', '--force-recreate', '--no-deps', 'mailpit')


EMAIL = re.compile(r'[A-Za-z0-9._%+-]{1,64}@[A-Za-z0-9.-]{1,190}\.[A-Za-z]{2,24}')


def add_user(args) -> None:
    """Can be repeated after an interruption: every step that is already done is kept, the password comes last."""
    if not re.fullmatch(r'[a-z][a-z0-9._-]{2,40}', args.username):
        fail('username_invalid')
    email = args.email or default_email(args.username)
    if not EMAIL.fullmatch(email):
        fail('email_invalid')
    name = (args.display_name or args.username).strip()
    if not 0 < len(name) <= 100 or any(not c.isprintable() for c in name):
        fail('display_name_invalid')
    users = localize_users()
    user = next((u for u in users if u['username'] == args.username), None)
    if user and user['profile'] != args.profile:
        fail('user_exists: use set-profile to change the profile')
    if user is None:
        actor = str(uuid.uuid4())
        user = {'username': args.username, 'profile': args.profile, 'subject': actor, 'actorId': actor, 'identity': 'local',
                'email': email, 'displayName': name}
        users.append(user)
        save_users(users)
    render()
    restart_api()
    if user.get('passwordIssued'):
        print(f'user {args.username} ({args.profile}) already exists and keeps its password; use reset-password for a new one')
        return
    print(f'user {args.username} ({args.profile}) created')
    issue_password(users, user)
    # IDENTITY-ADOPT: the new user is handed to the database at once, so the screen manages it from here on.
    adopt_users()


def issue_password(users: list, user: dict) -> None:
    """A new temporary password, then the record that one was issued (an interrupted run issues it again)."""
    user.setdefault('email', default_email(user['username']))
    user.setdefault('displayName', user['username'])
    new_temporary_password(user)
    user['passwordIssued'] = True
    save_users(users)


def reset_password(args) -> None:
    users = localize_users()
    user = next((u for u in users if u['username'] == args.username), None)
    if user is None:
        fail('user_not_found')
    issue_password(users, user)


def migrate_local(_args=None) -> None:
    """Once after the deploy that removed Keycloak: every account recorded before has no local password yet. Each gets a
    temporary one (printed once). Accounts that already got one here are skipped, so a repeated run changes nothing.
    IDENTITY-ADOPT: then every user is handed to the database (adopt-users), so the screen manages it."""
    users = localize_users()
    pending = [u for u in users if not u.get('passwordIssued')]
    if not pending:
        print('every account already has a local password; use reset-password for a new one')
    else:
        render()
        restart_api()
        for user in pending:
            issue_password(users, user)
    adopt_users()


def parse_adoption(output: str) -> dict:
    """The migrator prints one JSON line (account ids and closed reason codes only). Anything else is a failure."""
    lines = [line for line in output.splitlines() if line.strip()]
    try:
        result = json.loads(lines[-1]) if lines else None
    except json.JSONDecodeError:
        result = None
    if not isinstance(result, dict) or not all(isinstance(result.get(k), list) for k in ('adopted', 'alreadyAdopted', 'keptInConfiguration', 'skipped')):
        fail('adopt_failed: the migrator gave no adoption result; nothing was changed in the configuration')
    return result


def adopt_users(_args=None) -> None:
    """IDENTITY-ADOPT. Order: (1) the configuration still lists every user and governs it; (2) the migrator writes the
    database (account, membership, grant, audited as system:operator-cli); (3) only the users it confirmed are marked
    database-managed and dropped from the configuration; (4) the API restarts and the database grant governs. An
    interruption before (3) leaves the configuration as it was; a repeated run finds the users already adopted.
    Approval users are adopted too: their duties move to an appointments overlay naming a role of their CURRENT database
    grant, so every run also sends the users adopted earlier (no write for them) to refresh that role after a screen edit."""
    users = localize_users()
    if not users:
        print('no user yet')
        return
    pending = [u for u in users if not database_managed(u)]
    caps = capabilities()
    profiles, known = update_profiles(caps), set(caps['permissions'])
    roles = navigation(caps)[0]
    entries = [membership(u, profiles, known, roles) for u in users]
    # Identity adoption: identity adopt-configured <tenant-code>, the configuration on stdin (it holds no secret).
    result = parse_adoption(compose('run', '--rm', '-T', 'migrator', 'identity', 'adopt-configured', TENANT_CODE,
                                    stdin=json.dumps(entries), capture=True))
    confirmed = {str(x).lower() for x in result['adopted'] + result['alreadyAdopted']}
    kept = {str(x.get('actorId')).lower(): x.get('reason') for x in result['keptInConfiguration'] + result['skipped'] if isinstance(x, dict)}
    granted = {str(x.get('actorId')).lower(): x.get('roleIds') for x in result.get('roles', []) if isinstance(x, dict)}
    changed = False
    for user in users:
        actor = user['actorId'].lower()
        if actor in confirmed and not database_managed(user):
            user['managed'] = DATABASE
            changed = True
            print(f"user {user['username']}: managed on the screen now")
        elif user in pending:
            print(f"user {user['username']}: stays in the operator configuration ({kept.get(actor, 'not_reported')})")
        if database_managed(user) and user['profile'] in APPROVAL_PROFILES:
            role = appointment_role(granted.get(actor) or [])
            if role != user.get('appointmentRole'):
                if role is None:
                    user.pop('appointmentRole', None)
                    print(f"user {user['username']}: its database grant has no role; its FICTIONAL duties are not rendered")
                else:
                    user['appointmentRole'] = role
                changed = True
    if not pending:
        print('every user is managed on the screen (Ayarlar > Organizasyon > Şirketler ve kullanıcılar)')
    if changed:
        save_users(users)
        render()
        restart_api()


MAIL_ENV = 'mail.env'


def mail_secrets(args=None) -> None:
    """secrets/mail.env holds the Mailpit UI login (MP_UI_AUTH=uat:<password>); compose reads it, so it must exist before
    compose runs (deploy.sh runs this). Created once; --rotate makes a new password and recreates mailpit. The password
    is printed only when it is new and only to a terminal; otherwise read it on the host from secrets/mail.env."""
    path = SECRETS / MAIL_ENV
    rotate = bool(getattr(args, 'rotate', False))
    if path.exists() and not rotate:
        os.chmod(path, 0o600)
        print('mail login present')
        return
    mailbox_secret = secrets.token_urlsafe(18)
    write_private(path, f'MP_UI_AUTH={MAIL_UI_USER}:{mailbox_secret}\n', overwrite=rotate)
    close_directories()
    if rotate:
        compose('up', '-d', '--force-recreate', '--no-deps', 'mailpit')
    print(f'mailbox (SYNTHETIC UAT, every mail is caught here): https://{domain()}/mail/ user {MAIL_UI_USER}')
    if sys.stdout.isatty():
        print(f'mailbox password (shown once): {mailbox_secret}')
    else:
        print('mailbox password: not shown in a log; read it on the host from secrets/mail.env')


def set_profile(args) -> None:
    users = load_users()
    user = next((u for u in users if u['username'] == args.username), None)
    if user is None:
        fail('user_not_found')
    if database_managed(user):
        fail('managed_on_screen: change roles and permissions in Ayarlar > Organizasyon > Şirketler ve kullanıcılar')
    user['profile'] = args.profile
    write_private(STATE / 'users.json', json.dumps(users, indent=1), overwrite=True)
    render()
    restart_api()
    print(f'user {args.username} is now {args.profile}')
    adopt_users()


def list_users(_args) -> None:
    for u in load_users():
        where = 'screen' if database_managed(u) else 'configuration'
        print(f"{u['username']:<24} {u['profile']:<12} {where}")


def main() -> None:
    parser = argparse.ArgumentParser()
    sub = parser.add_subparsers(dest='cmd', required=True)
    p = sub.add_parser('init')
    p.add_argument('--domain', required=True)
    p.set_defaults(fn=init)
    p = sub.add_parser('add-user')
    p.add_argument('username')
    p.add_argument('--profile', choices=['admin', 'po', 'viewer', 'proje', *APPROVAL_PROFILES], required=True)
    p.add_argument('--email')
    p.add_argument('--display-name')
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
    sub.add_parser('migrate-local').set_defaults(fn=migrate_local)
    sub.add_parser('adopt-users').set_defaults(fn=adopt_users)
    p_mail = sub.add_parser('mail-secrets')
    p_mail.add_argument('--rotate', action='store_true')
    p_mail.set_defaults(fn=mail_secrets)
    sub.add_parser('files-secrets').set_defaults(fn=files_secrets)
    sub.add_parser('storage').set_defaults(fn=storage)
    sub.add_parser('crew-secrets').set_defaults(fn=crew_secrets)
    sub.add_parser('copilot-secrets').set_defaults(fn=copilot_secrets)
    sub.add_parser('app-db-secrets').set_defaults(fn=app_db_secrets)
    sub.add_parser('db-roles').set_defaults(fn=db_roles)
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
