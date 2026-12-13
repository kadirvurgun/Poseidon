"""OFF-10-F3: pure, explicit synthetic lab supplement for the OFF-10 offline acceptance journey.

Source: docs/phases/PRODUCT-UX-18.md (OFF-10, finding F3); template
docs/examples/offline-acceptance.synthetic.json (Scopes: [] on purpose).

Only the disposable source-bundle lab writer on the fixture vessel is scoped. No
production classification/retention, verified evidence, signature, approved
safety decision, credential or secret is created here. Every value stays
SYNTHETIC-UNAPPROVED; the journey re-proves each precondition over real HTTP.
Existing operator policy sections are never overwritten or repaired.
"""
from copy import deepcopy
from datetime import datetime, timedelta, timezone
import hashlib
import json
from pathlib import Path
import uuid

import bundle_fixture_plan as base
import bundle_foundation_policy_fixture as foundation
import lab_runtime

ROOT = Path(__file__).resolve().parents[1]
TEMPLATE = ROOT / 'docs/examples/offline-acceptance.synthetic.json'
PLAN_SCHEMA = 'poseidon.offline-acceptance-fixture-plan.v1'
DESCRIPTOR_SCHEMA = 'poseidon.offline-acceptance.signed-fixture.v1'
LANES = ('desktop', 'narrow')
PLAN_KEYS = {'schemaVersion', 'runId', 'tenantId', 'vesselId', 'writerActorId', 'reviewerActorId', 'writerRoleId',
             'reviewerRoleId', 'templateSha256', 'workOrders', 'notBefore', 'expiresAt'}
# Exact backend source contracts (PermitToWorkPolicy / RiskPolicy / WorkOrderExecutionPolicy.SourceVersion).
# A drift makes the API treat the policy as unconfigured; fail here instead of silently disabling offline.
SOURCE_VERSIONS = {
    'PermitToWorkOffline': '50.01-Rev3:6eee8e317f011b1f9b4a98301230fb422e37a05e83d407fe216594eed7c83507:p20,152,468-628,660-668,856,N19-N39,PF01-PF05',
    'RiskAssessmentOffline': '50.01-Rev3:6eee8e317f011b1f9b4a98301230fb422e37a05e83d407fe216594eed7c83507:p318-430',
    'WorkOrderOffline': '18.01:row55+13.04:p91+14.02:1449-1462:v46.3',
}
PARTS = {
    'PermitToWorkOffline': {'application', 'hazards', 'team', 'gasMeasurement', 'isolationPoint'},
    'RiskAssessmentOffline': {'assessment', 'hazards', 'controls', 'participants', 'links'},
    'WorkOrderOffline': {'readings', 'spares', 'files', 'workDone', 'findings'},
}
SECTIONS = tuple(SOURCE_VERSIONS)
POLICY_KEYS = {'Version', 'SourceVersion', 'StoragePolicyReference', 'KeyPolicyReference', 'RetentionPolicyReference',
               'RetentionSeconds', 'LeaseSeconds', 'NotBefore', 'ExpiresAt', 'MaxEnrollments', 'MaxRecords',
               'MaxEncryptedBytes', 'MaxDeviceRecords', 'MaxDeviceEncryptedBytes', 'Fields', 'Scopes'}
PRIVACY_CLASS = 'RestrictedOperationalDraft'
SYNTHETIC = 'SYNTHETIC-UNAPPROVED'
# Already granted by the source-bundle genesis/foundation fixtures; never invented here.
WRITER_PREREQUISITES = ('workorder.read', 'workorder.write', 'equipment.read', 'maintenance.read', 'file.read',
                        'crew.read', 'crew.identity.read', 'daily.deck.read', 'daily.deck.write')
# Ordinary draft/execution capabilities for the synthetic writer only. No approve/verify/close/release right.
WRITER_ADDITIONS = ('hse.ptw.read', 'hse.ptw.write', 'hse.risk.read', 'hse.risk.write', 'workorder.execute',
                    'crew.certificate.read')
WRITER_FORBIDDEN = ('workorder.release', 'workorder.verify', 'workorder.close', 'hse.ptw.approve', 'hse.risk.approve')
# Separate human lab actor releases the synthetic work order (maker != checker). No verify/close right.
REVIEWER_ADDITIONS = ('workorder.read', 'equipment.read', 'maintenance.read', 'workorder.release')
REVIEWER_FORBIDDEN = ('workorder.execute', 'workorder.verify', 'workorder.close')


def invalid(code='offline_acceptance_fixture_invalid'):
    raise RuntimeError(code)


def _text(value, maximum=256):
    return (type(value) is str and 0 < len(value) <= maximum and value.strip() != ''
            and not any(ord(c) < 32 or 127 <= ord(c) <= 159 for c in value))


def _int(value, low, high):
    return type(value) is int and low <= value <= high


def canonical(value):
    return json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(',', ':')).encode('utf-8')


def template_digest(template):
    return hashlib.sha256(canonical(template)).hexdigest()


def load_template(path=TEMPLATE):
    def closed(pairs):
        value = {}
        for key, item in pairs:
            if key in value:
                invalid('offline_acceptance_template_invalid')
            value[key] = item
        return value
    path = Path(path)
    if path.is_symlink() or not path.is_file() or path.stat().st_size > 65536:
        invalid('offline_acceptance_template_invalid')
    return validate_template(json.loads(path.read_text(encoding='utf-8'), object_pairs_hook=closed))


def validate_template(template):
    """Mirror the backend Configured guards; the template itself must grant nothing (Scopes: [])."""
    bad = lambda: invalid('offline_acceptance_template_invalid')
    if type(template) is not dict or set(template) != set(SECTIONS):
        bad()
    for section in SECTIONS:
        wrapper = template[section]
        if type(wrapper) is not dict or set(wrapper) != {'Policy'} or type(wrapper['Policy']) is not dict:
            bad()
        policy = wrapper['Policy']
        expected = POLICY_KEYS | ({'AllowCompletionRequest'} if section == 'WorkOrderOffline' else set())
        if set(policy) != expected:
            bad()
        if section == 'WorkOrderOffline' and policy['AllowCompletionRequest'] is not True:
            bad()
        if (not _text(policy['Version'], 40) or not policy['Version'].startswith(SYNTHETIC + '-OFF10-')
                or policy['SourceVersion'] != SOURCE_VERSIONS[section]):
            bad()
        for key in ('StoragePolicyReference', 'KeyPolicyReference', 'RetentionPolicyReference'):
            if not _text(policy[key]) or not policy[key].startswith(SYNTHETIC):
                bad()
        # Lease below 24 h so the journey can observe expiry on the device clock; retention >= lease.
        if (not _int(policy['LeaseSeconds'], 60, 86399) or not _int(policy['RetentionSeconds'], policy['LeaseSeconds'], 2592000)
                or not _int(policy['MaxEnrollments'], 1, 32) or not _int(policy['MaxRecords'], 2, 128)
                or not _int(policy['MaxEncryptedBytes'], 131072, 4194304)
                or not _int(policy['MaxDeviceRecords'], policy['MaxRecords'], 512)
                or not _int(policy['MaxDeviceEncryptedBytes'], policy['MaxEncryptedBytes'], 16777216)):
            bad()
        if type(policy['NotBefore']) is not str or type(policy['ExpiresAt']) is not str:
            bad()
        fields = policy['Fields']
        if type(fields) is not list or len(fields) != 5:
            bad()
        for field in fields:
            if (type(field) is not dict or set(field) != {'Key', 'ClassificationReference', 'Purpose', 'PrivacyClass'}
                    or field['PrivacyClass'] != PRIVACY_CLASS or not _text(field['Purpose'])
                    or not _text(field['ClassificationReference']) or not field['ClassificationReference'].startswith('SYNTHETIC')):
                bad()
        if {field['Key'] for field in fields} != PARTS[section]:
            bad()
        if type(policy['Scopes']) is not list or policy['Scopes']:
            bad()
    return template


def lane_id(run_id, lane, purpose):
    """Deterministic per run/lane/purpose identifiers; retries replay the same audited receipts."""
    foundation.guid(run_id)
    if lane not in LANES or not isinstance(purpose, str) or not purpose:
        invalid()
    return str(uuid.uuid5(uuid.UUID(run_id), 'poseidon.offline-acceptance.v1/' + lane + '/' + purpose))


def create_plan(metadata, project, template, now=None):
    foundation.metadata_scope(metadata, project)
    validate_template(template)
    now = datetime.now(timezone.utc) if now is None else now
    if not isinstance(now, datetime) or now.tzinfo is None or now.utcoffset() != timedelta(0):
        invalid()
    copied = ('runId', 'tenantId', 'vesselId', 'writerActorId', 'reviewerActorId', 'writerRoleId', 'reviewerRoleId')
    return {'schemaVersion': PLAN_SCHEMA, **{key: metadata[key] for key in copied},
            'templateSha256': template_digest(template),
            'workOrders': {lane: lane_id(metadata['runId'], lane, 'work-order') for lane in LANES},
            'notBefore': (now-timedelta(minutes=1)).isoformat(), 'expiresAt': (now+timedelta(hours=8)).isoformat()}


def validate_plan(plan, metadata, project, template, now=None):
    foundation.metadata_scope(metadata, project)
    validate_template(template)
    if type(plan) is not dict or set(plan) != PLAN_KEYS or plan['schemaVersion'] != PLAN_SCHEMA:
        invalid()
    for key in ('runId', 'tenantId', 'vesselId', 'writerActorId', 'reviewerActorId', 'writerRoleId', 'reviewerRoleId'):
        if plan[key] != metadata.get(key):
            invalid()
    if plan['templateSha256'] != template_digest(template):
        invalid('offline_acceptance_template_changed')
    if not foundation.exact(plan['workOrders'], {lane: lane_id(plan['runId'], lane, 'work-order') for lane in LANES}):
        invalid()
    start, end = foundation.instant(plan['notBefore']), foundation.instant(plan['expiresAt'])
    now = datetime.now(timezone.utc) if now is None else now
    if (not isinstance(now, datetime) or now.tzinfo is None or now.utcoffset() != timedelta(0)
            or not timedelta(0) < end-start <= timedelta(hours=9)):
        invalid()
    if not start <= now < end:
        invalid('offline_acceptance_fixture_window_expired')
    return plan


def policies(plan, template):
    """Template values unchanged except the run-bound version, window and the single writer scope."""
    result = {}
    for section in SECTIONS:
        policy = deepcopy(template[section]['Policy'])
        policy['Version'] = policy['Version'] + '-' + plan['runId']
        policy['NotBefore'], policy['ExpiresAt'] = plan['notBefore'], plan['expiresAt']
        policy['Scopes'] = [{'TenantId': plan['tenantId'], 'ActorId': plan['writerActorId'], 'VesselId': plan['vesselId']}]
        result[section] = {'Policy': policy}
    return result


def _member(members, actor, authority):
    matches = [m for m in members if m.get('ActorId') == actor]
    if len(matches) != 1:
        invalid()
    member = matches[0]
    foundation.guid(member.get('Subject'))
    if (member.get('Issuer') != authority or member.get('TenantId') != base.TENANT or member.get('ActorKind') != 'Human'
            or sum(m.get('Issuer') == authority and m.get('Subject') == member['Subject'] for m in members) != 1):
        invalid()
    refs = member.get('RoleReferences')
    if type(refs) is not list or not refs:
        invalid()  # No write attribution without an explicit role reference.
    return member


def configure(config, metadata, plan, template, project, now=None):
    """Return a configured copy or fail without modifying any input.

    Exactly two states are accepted: all three OFF-10 sections absent (fresh) or
    all three exactly equal to this run's plan (applied). Any operator value,
    partial edit or other run is preserved and rejected, never overwritten.
    """
    validate_plan(plan, metadata, project, template, now)
    if type(config) is not dict:
        invalid()
    authentication = config.get('Authentication')
    if type(authentication) is not dict or type(authentication.get('Oidc')) is not dict:
        invalid()
    federation = authentication['Oidc']
    authority = lab_runtime.authority(config)
    if (federation.get('Authority') != authority or federation.get('Issuer') != authority
            or federation.get('ClientId') != 'poseidon-local'):
        invalid()
    members = federation.get('Memberships')
    if type(members) is not list or any(type(m) is not dict for m in members):
        invalid()
    actors = [foundation.guid(m.get('ActorId')) for m in members]
    if len(set(actors)) != len(actors):
        invalid()
    for member in members:
        permissions = member.get('Permissions')
        if type(permissions) is not list or any(not _text(p, 128) for p in permissions) or len(set(permissions)) != len(permissions):
            invalid()
    writer = _member(members, plan['writerActorId'], authority)
    reviewer = _member(members, plan['reviewerActorId'], authority)
    if writer.get('TenantWideRead') is not True or writer.get('TenantWideManage') is not True:
        invalid()
    if any(p not in writer['Permissions'] for p in WRITER_PREREQUISITES):
        invalid('offline_acceptance_writer_prerequisite_required')
    if any(p in writer['Permissions'] for p in WRITER_FORBIDDEN) or any(p in reviewer['Permissions'] for p in REVIEWER_FORBIDDEN):
        invalid('offline_acceptance_separation_preserved')
    grants = reviewer.get('VesselGrants')
    if (type(grants) is not list or [g for g in grants if type(g) is dict and g.get('VesselId') == base.SHIP] != [{'VesselId': base.SHIP, 'CanEdit': True}]
            or reviewer.get('TenantWideRead') is not True):
        invalid()
    # The DailyOffline Deck policy comes from the source-bundle genesis (bundle_fixture_plan.configure); required, not created.
    daily = config.get('DailyOffline')
    deck = [p for p in (daily.get('Policies') if type(daily) is dict and type(daily.get('Policies')) is list else []) if type(p) is dict and p.get('Kind') == 'Deck']
    scope = {'TenantId': base.TENANT, 'ActorId': plan['writerActorId'], 'VesselId': base.SHIP, 'Kind': 'Deck'}
    if (len(deck) != 1 or type(deck[0].get('Scopes')) is not list or scope not in deck[0]['Scopes']
            or [f.get('Key') for f in deck[0].get('Fields', []) if type(f) is dict] != ['handover_note']):
        invalid('offline_acceptance_daily_prerequisite_required')
    expected = policies(plan, template)
    present = [section for section in SECTIONS if section in config]
    if present and (len(present) != len(SECTIONS) or not all(foundation.exact(config[s], expected[s]) for s in SECTIONS)):
        invalid('offline_acceptance_operator_policy_preserved')
    candidate = deepcopy(config)
    for section in SECTIONS:
        candidate[section] = deepcopy(expected[section])
    copied = {m['ActorId']: m for m in candidate['Authentication']['Oidc']['Memberships']}
    for actor, additions in ((plan['writerActorId'], WRITER_ADDITIONS), (plan['reviewerActorId'], REVIEWER_ADDITIONS)):
        for permission in additions:
            if permission not in copied[actor]['Permissions']:
                copied[actor]['Permissions'].append(permission)
    return candidate


def require_applied(config, metadata, plan, template, project, now=None):
    if not foundation.exact(configure(config, metadata, plan, template, project, now), config):
        raise RuntimeError('offline_acceptance_explicit_preparation_required')


def descriptor(plan):
    """Closed shape read by register-specs/offline-acceptance-fixture.ts; it grants nothing."""
    return {'schemaVersion': DESCRIPTOR_SCHEMA, 'runId': plan['runId'], 'tenantId': plan['tenantId'],
            'vesselId': plan['vesselId'], 'writerActorId': plan['writerActorId'], 'workOrders': dict(plan['workOrders'])}


def validate_descriptor(plan, value):
    if not foundation.exact(value, descriptor(plan)) or value['workOrders']['desktop'] == value['workOrders']['narrow']:
        invalid()
    return value
