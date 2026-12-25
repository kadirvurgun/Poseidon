"""UAT deployment tooling (infra/uat): feedback trailers, membership profiles, navigation roles."""
import importlib.util
import json
import os
import re
import stat
import subprocess
import sys
import tempfile
import unittest
import uuid
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
UAT = ROOT / 'infra/uat'


def load(name: str):
    spec = importlib.util.spec_from_file_location('uat_' + name, UAT / f'{name}.py')
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


notify = load('notify_feedback')
manage = load('manage')


def capabilities() -> dict:
    out = subprocess.run([sys.executable, str(UAT / 'extract_capabilities.py')], check=True, capture_output=True, text=True)
    return json.loads(out.stdout)


class NavigationExtractionTests(unittest.TestCase):
    def test_registry_screens_are_part_of_the_uat_menu(self):
        keys = capabilities()['navigationKeys']
        self.assertEqual(len(keys), len(set(keys)))
        for key in ('master-dashboard', 'tanker-workspace', 'regulatory-library', 'psc-readiness-2026', 'people-workspace'):
            self.assertIn(key, keys)


class FeedbackTrailerTests(unittest.TestCase):
    def test_reads_only_explicit_uat_fixes_trailers(self):
        text = 'fix(x): thing\n\nUAT-Fixes: #12, #15\nRefs #99\nFixes #7\n'
        self.assertEqual(notify.referenced(text), {12, 15})

    def test_trailer_is_case_insensitive_and_multi_line(self):
        self.assertEqual(notify.referenced('uat-fixes: #3\nbody\nUAT-FIXES:#4'), {3, 4})

    def test_closing_keywords_never_count(self):
        self.assertEqual(notify.referenced('Closes kadirvurgun/Poseidon-UAT#5\nResolves #6'), set())

    def test_first_deploy_and_rollback_announce_nothing(self):
        self.assertEqual(notify.collect('', 'a' * 40, 'o/r'), set())
        with mock.patch.object(notify.subprocess, 'run', return_value=mock.Mock(returncode=1)):
            self.assertEqual(notify.collect('b' * 40, 'a' * 40, 'o/r'), set())

    def test_invalid_sha_is_rejected_before_any_call(self):
        with mock.patch.object(sys, 'argv', ['x', '--to', 'main', '--tag', 't', '--repo', 'o/r']):
            self.assertEqual(notify.main(), 2)


class CapabilityTests(unittest.TestCase):
    def test_extracts_closed_lists_from_source(self):
        caps = capabilities()
        self.assertIn('directory.read', caps['permissions'])
        self.assertIn('membership.manage', caps['permissions'])
        self.assertIn('today', caps['navigationKeys'])
        self.assertEqual(len(set(caps['permissions'])), len(caps['permissions']))

    def test_profiles_never_include_human_authority_permissions(self):
        profiles = manage.default_profiles(capabilities())
        authority = ['pilot.gate.decide', 'uat.attest', 'human.decide', 'evidence.verify', 'crew.safe_manning.decide',
                     'import.reconciliation.sign', 'departure.decide', 'record.purge.approve', 'config.approve',
                     'certificate.verify.record', 'assurance.import.accept', 'applicability.override.author',
                     'tug.owner.eligible', 'certificate.renewal.owner', 'config.reject']
        for name in ('admin', 'po', 'viewer'):
            for permission in authority:
                self.assertNotIn(permission, profiles[name], (name, permission))
        for permission in authority:
            self.assertIn(permission, profiles['excludedAuthorityPermissions'])

    def test_every_profile_can_sign_in_and_only_admin_manages_members(self):
        profiles = manage.default_profiles(capabilities())
        for name in ('admin', 'po', 'viewer'):
            self.assertIn('directory.read', profiles[name])
        self.assertIn('membership.manage', profiles['admin'])
        self.assertNotIn('membership.manage', profiles['po'])

    def test_po_defines_vessels_and_drafts_definition_lists_but_never_approves_them(self):
        # SET-01: the customer user defines vessels/companies (directory.write, tenant-wide manage) and drafts the
        # company definition lists; the approval of a list stays with a second, named approval account.
        profiles = manage.default_profiles(capabilities())
        for permission in ('directory.write', 'config.draft'):
            self.assertIn(permission, profiles['po'])
        self.assertIn('po', manage.MANAGE_PROFILES)
        self.assertNotIn('config.approve', profiles['po'])
        self.assertIn('config.approve', profiles['onay'])
        self.assertTrue(all(p.endswith('.read') or p in ('workspace.search', 'mode.tug', 'mode.cross', 'notification.acknowledge')
                            for p in profiles['viewer']))

    def test_project_screens_stay_out_of_product_profiles(self):
        # PO-UAT U-22: UAT records, pilot gate/program/overview and measured value only for the 'proje' profile.
        profiles = manage.default_profiles(capabilities())
        project = ('uat.read', 'pilot.gate.read', 'pilot.program.read')
        for name in ('admin', 'po', 'viewer', 'onay'):
            for permission in project:
                self.assertNotIn(permission, profiles[name], (name, permission))
        for permission in project:
            self.assertIn(permission, profiles['proje'])
        self.assertFalse([p for p in profiles['proje'] if manage.AUTHORITY.search(p)])

    def test_the_setup_account_sees_everything_but_release_gates_and_expert_verdicts(self):
        # PO request 13.12.2026: admin-onay is the account the application is set up with.
        caps = capabilities()
        profiles = manage.default_profiles(caps)
        closed = {p for p in caps['permissions'] if manage.never_opened(p)}
        self.assertEqual(set(caps['permissions']) - set(profiles['admin-onay']), closed)
        for permission in ('uat.read', 'pilot.gate.read', 'value.measurement.write'):
            self.assertIn(permission, profiles['admin-onay'])
        self.assertLessEqual(set(profiles['proje']), set(profiles['admin-onay']))

    def test_full_menu_profiles_read_the_measured_value_comparison_but_never_record_it(self):
        # PO-UAT2 navigation finding 3: the customer-value screen is in every lens; its comparison needs value.dashboard.read.
        profiles = manage.default_profiles(capabilities())
        for name in ('admin', 'po', 'viewer', 'proje', *manage.APPROVAL_PROFILES):
            self.assertIn('value.dashboard.read', profiles[name], name)
        for name in ('admin', 'po', 'viewer', 'onay'):
            self.assertNotIn('value.measurement.write', profiles[name], name)

    def test_approval_profiles_open_approvals_but_never_release_gates(self):
        profiles = manage.default_profiles(capabilities())
        for name in manage.APPROVAL_PROFILES:
            for permission in ('defect.verify', 'defect.close', 'workorder.release', 'departure.decide', 'hse.risk.approve', 'config.approve'):
                self.assertIn(permission, profiles[name])
            for permission in ('pilot.gate.decide', 'pilot.program.decide', 'uat.attest', 'uat.threshold.record',
                               'regulatory.review.verdict', 'regulatory.qualify', 'regulatory.facts.attest'):
                self.assertNotIn(permission, profiles[name])
            self.assertEqual(len(set(profiles[name])), len(profiles[name]))
        self.assertIn('membership.manage', profiles['admin-onay'])
        self.assertNotIn('membership.manage', profiles['onay'])

    def test_simops_review_decisions_belong_to_the_approval_profiles_only(self):
        # UAT4 (50.01 Rev3 paragraphs 831-838): preparing a SIMOPS review is everyday work; approving, returning and
        # rejecting it is an independent coordinator's decision ('return' is an authority suffix too).
        profiles = manage.default_profiles(capabilities())
        decisions = ('hse.simops.review.approve', 'hse.simops.review.return', 'hse.simops.review.reject')
        for permission in decisions:
            self.assertTrue(manage.AUTHORITY.search(permission), permission)
            self.assertIn(permission, profiles['excludedAuthorityPermissions'])
            for name in manage.APPROVAL_PROFILES:
                self.assertIn(permission, profiles[name], (name, permission))
            for name in ('admin', 'po', 'viewer', 'proje'):
                self.assertNotIn(permission, profiles[name], (name, permission))
        for permission in ('hse.simops.create', 'hse.simops.update', 'hse.simops.submit', 'hse.simops.revise', 'hse.simops.withdraw'):
            for name in ('po', *manage.APPROVAL_PROFILES):
                self.assertIn(permission, profiles[name], (name, permission))

    def test_every_profile_that_decides_can_edit_every_synthetic_vessel(self):
        # SEC-HARDENING-20261225 QA M4: PTW/MoC/risk/safety-event decisions need CanEditVessel (directory.write plus
        # TenantWideManage or a vessel grant with CanEdit). No UAT profile may hold a decision it can never take.
        caps = capabilities()
        profiles, known = manage.default_profiles(caps), set(caps['permissions'])
        vessels = (*manage.SHIPS, *manage.TUGS)

        def member(name, lists=profiles):
            return manage.membership({'username': f'u-{name}', 'profile': name, 'subject': f's-{name}',
                                      'actorId': '00000000-0000-0000-0000-0000000000b1'}, lists, known, ['r1'])

        def can_edit(m, vessel):
            return 'directory.write' in m['Permissions'] and (
                m['TenantWideManage'] or any(g['VesselId'] == vessel and g['CanEdit'] for g in m['VesselGrants']))

        for name in ('admin', 'po', 'viewer', 'proje', *manage.APPROVAL_PROFILES):
            m = member(name)
            if any(manage.AUTHORITY.search(p) for p in m['Permissions']):
                self.assertTrue(all(can_edit(m, v) for v in vessels), name)
        for name in manage.APPROVAL_PROFILES:
            self.assertIn('hse.risk.approve', member(name)['Permissions'])
        # Read-only and project profiles keep read only: no vessel grant appears for them.
        self.assertEqual(member('viewer')['VesselGrants'], [])
        self.assertEqual(member('proje')['VesselGrants'], [])
        # An operator's recorded addition of a decision permission to a non-manage profile brings edit grants on the FICTIONAL fleet.
        custom = {**profiles, 'proje': [*profiles['proje'], 'hse.risk.approve']}
        with mock.patch('builtins.print'):
            m = member('proje', custom)
        self.assertFalse(m['TenantWideManage'])
        self.assertEqual({g['VesselId'] for g in m['VesselGrants'] if g['CanEdit']}, set(vessels))
        self.assertTrue(all(can_edit(m, v) for v in vessels))

    def test_appointments_are_fictional_stable_and_bound_to_the_assigned_role(self):
        first, again = manage.appointments('a1', 'r1'), manage.appointments('a1', 'r1')
        self.assertEqual(first, again)
        rows = [r for group in first.values() for r in group]
        self.assertEqual(len({r['Id'] for r in rows}), len(rows))
        self.assertTrue(all(r['RoleId'] == 'r1' and 'KURGUSAL' in (r.get('AppointmentSource') or r['SourceReference']) for r in rows))
        self.assertNotIn('PilotGateAuthorities', first)
        self.assertNotIn('RegulatoryReviewerAuthorities', first)
        self.assertFalse({r['Id'] for r in rows} & {r['Id'] for g in manage.appointments('a2', 'r1').values() for r in g})

    def test_appointments_cover_every_synthetic_vessel_and_keep_the_earlier_ids(self):
        rows = manage.appointments('a1', 'r1')
        seed = json.loads((ROOT / 'backend/seed/synthetic-fleet.json').read_text(encoding='utf-8'))
        ships = {v['id'] for v in seed['vessels'] if v['kind'] == 'Ship'} | {manage.SHIP}
        tugs = {v['id'] for v in seed['vessels'] if v['kind'] == 'Tug'} | {manage.TUG}
        self.assertEqual({r['VesselId'] for r in rows['DepartureAuthorities']}, ships)
        self.assertEqual({r['VesselId'] for r in rows['TugOperationsAuthorities']}, tugs)
        self.assertEqual({r['VesselId'] for r in rows['DataOwnerAuthorities']}, ships | tugs)
        # Recorded acts hash their appointment: the id of an earlier duty never changes when vessels are added.
        earlier = str(uuid.uuid5(uuid.NAMESPACE_URL, f'poseidon-uat/appointment/a1/departure/{manage.SHIP}//Master'))
        self.assertIn(earlier, {r['Id'] for r in rows['DepartureAuthorities']})

    def test_navigation_roles_respect_api_budgets_and_cover_every_key(self):
        caps = capabilities()
        roles, catalog, nav = manage.navigation(caps)
        self.assertLessEqual(len(roles), 16)
        self.assertEqual(len(set(roles)), len(roles))
        self.assertTrue(all(sorted(m['Keys']) == sorted(caps['navigationKeys']) for m in nav['Mappings']))
        self.assertEqual(len(roles), 1, 'UAT shows one menu, not numbered parts')
        # IDENTITY-ADOPT: the configured lens first, then one whole-menu lens per role bundle for screen-managed users.
        self.assertEqual([r['Reference'] for r in catalog['Roles']], roles + [manage.bundle_role_id(c) for c, _, _ in manage.ROLE_BUNDLES])
        self.assertEqual([m['Reference'] for m in nav['Mappings']], [r['Reference'] for r in catalog['Roles']])
        self.assertEqual(roles, manage.navigation(caps)[0], 'role references must be stable across renders')
        self.assertIn(f"IS DISTINCT FROM '{roles[0]}'", (ROOT / 'docs/operations/uat-deployment.md').read_text(encoding='utf-8'))


class RenderTests(unittest.TestCase):
    KEYCLOAK_ERA = [
        {'username': 'po1', 'profile': 'po', 'subject': 's-1', 'actorId': '00000000-0000-0000-0000-0000000000a1'},
        {'username': 'v1', 'profile': 'viewer', 'subject': 's-2', 'actorId': '00000000-0000-0000-0000-0000000000a2'},
        {'username': 'o1', 'profile': 'onay', 'subject': 's-3', 'actorId': '00000000-0000-0000-0000-0000000000a3'}]

    def render(self, users: list) -> tuple[dict, list]:
        with tempfile.TemporaryDirectory() as tmp:
            home = Path(tmp)
            (home / '.env').write_text('UAT_DOMAIN=uat.example.com\n')
            (home / 'capabilities.json').write_text(json.dumps(capabilities()))
            (home / 'state').mkdir()
            (home / 'state/users.json').write_text(json.dumps(users))
            with mock.patch.multiple(manage, HOME=home, STATE=home / 'state', CONFIG=home / 'config'), mock.patch('builtins.print'):
                manage.render()
                config = json.loads((home / 'config/appsettings.Staging.json').read_text())
                written = json.loads((home / 'state/users.json').read_text())
                before = (home / 'state/users.json').stat().st_mtime_ns
                manage.render()   # a second render finds nothing to rewrite
                self.assertEqual(json.loads((home / 'state/users.json').read_text()), written)
                self.assertEqual((home / 'state/users.json').stat().st_mtime_ns, before)
        return config, written

    def test_render_binds_the_local_issuer_and_secret_references_only(self):
        config, _ = self.render(self.KEYCLOAK_ERA)
        oidc = config['Authentication']['Oidc']
        # IDENTITY-LOCAL-01: no external authority, client or client secret any more.
        self.assertEqual(set(oidc), {'Memberships'})
        self.assertEqual(config['RateLimiting'], {'Store': 'Postgres', 'PartitionKeyReference': 'POSEIDON_RATE_LIMIT_KEY'})
        po, viewer, approver = oidc['Memberships']
        self.assertNotIn('DepartureAuthorities', po)
        self.assertEqual(approver['DepartureAuthorities'][0]['RoleId'], approver['RoleReferences'][0])
        self.assertTrue(approver['TenantWideManage'])
        self.assertTrue(all(m['Issuer'] == 'urn:poseidon:local' for m in (po, viewer, approver)))
        self.assertTrue(po['TenantWideManage'])
        self.assertFalse(viewer['TenantWideManage'])
        self.assertTrue(1 <= len(po['RoleReferences']) <= 16)
        flat = json.dumps(config).lower()
        self.assertNotIn('"clientsecret', flat)
        self.assertNotIn('keycloak', flat)
        self.assertNotIn('/auth/realms', flat)
        self.assertNotIn('password', flat)
        self.assertNotIn('"partitionkey"', flat)

    def test_only_the_setup_account_is_the_system_administrator_and_uat_lets_it_approve_its_configuration(self):
        # SYSADMIN-01/02 (PO 13.12.2026): admin-onay is the system administrator; self-approval is a UAT preset of the identity policy.
        setup = {'username': 'a1', 'profile': 'admin-onay', 'subject': 's-4', 'actorId': '00000000-0000-0000-0000-0000000000a4'}
        config, _ = self.render([*self.KEYCLOAK_ERA, setup])
        members = config['Authentication']['Oidc']['Memberships']
        self.assertEqual([m.get('SystemAdministrator', False) for m in members], [False, False, False, True])
        self.assertTrue(all(m['ActorKind'] == 'Human' for m in members))
        self.assertEqual(config['Identity'], {'SystemAdministratorSelfApprovalDefault': True})

    def test_keycloak_subjects_become_actor_ids_once(self):
        config, written = self.render(self.KEYCLOAK_ERA)
        for member, user in zip(config['Authentication']['Oidc']['Memberships'], self.KEYCLOAK_ERA):
            self.assertEqual((member['Subject'], member['ActorId']), (user['actorId'], user['actorId']))
        self.assertEqual([(u['subject'], u['identity']) for u in written], [(u['actorId'], 'local') for u in self.KEYCLOAK_ERA])
        self.assertEqual([u['actorId'] for u in written], [u['actorId'] for u in self.KEYCLOAK_ERA], 'actor ids never change')

    def test_uat_is_single_tenant_and_mails_go_to_the_loopback_catcher(self):
        config, _ = self.render([])
        self.assertEqual(config['Platform'], {'TenancyMode': 'SingleTenant', 'DefaultTenantCode': 'DEMO-A'})
        seed = json.loads((ROOT / 'backend/seed/synthetic-demo.json').read_text(encoding='utf-8'))
        self.assertIn({'id': manage.TENANT, 'code': 'DEMO-A'}, [{'id': t['id'], 'code': t['code']} for t in seed['tenants']])
        self.assertEqual(config['InvitationDelivery'], {
            'Enabled': True, 'PublicBaseUrl': 'https://uat.example.com', 'SmtpHost': '127.0.0.1', 'SmtpPort': 1025,
            'Security': 'None', 'From': 'poseidon-uat@uat.example.com'})
        # Security=None only on loopback (InvitationDeliverySettings.Problems): the rule this relies on is still there.
        source = (ROOT / 'backend/Poseidon.Api/InvitationDelivery.cs').read_text(encoding='utf-8')
        self.assertIn('Security == "None" ? !Loopback(SmtpHost)', source)
        compose = (UAT / 'compose.uat.yaml').read_text(encoding='utf-8')
        mailpit = compose[compose.index('\n  mailpit:'):]
        mailpit = mailpit[:mailpit.index('\n\n')]
        self.assertIn('network_mode: "service:api"', mailpit)
        self.assertIn('MP_SMTP_BIND_ADDR: 127.0.0.1:1025', mailpit)
        self.assertIn('MP_WEBROOT: /mail', mailpit)
        self.assertIn('- secrets/mail.env', mailpit)
        self.assertRegex(mailpit, r'image: axllent/mailpit:v[0-9.]+@sha256:[0-9a-f]{64}')
        self.assertNotIn('ports:', mailpit)


class EvidenceFileConfigTests(unittest.TestCase):
    """PO-UAT2 blocker 3: S3 + ClamAV settings are rendered as references only, and the request signing is standard SigV4."""

    def test_signing_key_matches_the_aws_documented_example(self):
        # docs.aws.amazon.com "Examples of how to derive a signing key for Signature Version 4".
        key = manage.signing_key('wJalrXUtnFEMI/K7MDENG+bPxRfiCYEXAMPLEKEY', '20120215', 'us-east-1', 'iam')
        self.assertEqual(key.hex(), 'f4780e2d9f65fa895f9c67b32ce1baf0b0d8a43505a000a1a9e090d414db404d')

    def test_bucket_request_signs_host_date_and_payload_and_never_sends_the_secret(self):
        import datetime
        when = datetime.datetime(2026, 12, 7, 10, 0, tzinfo=datetime.timezone.utc)
        request = manage.s3_request('PUT', '/poseidon-uat-files', 'versioning=', manage.VERSIONING_ON, 'AK', 'very-secret', now=when)
        self.assertEqual(request.full_url, 'http://127.0.0.1:9000/poseidon-uat-files?versioning=')
        auth = request.get_header('Authorization')
        self.assertTrue(auth.startswith('AWS4-HMAC-SHA256 Credential=AK/20261207/us-east-1/s3/aws4_request, '))
        self.assertIn('SignedHeaders=host;x-amz-content-sha256;x-amz-date,', auth)
        self.assertEqual(request.get_header('X-amz-date'), '20261207T100000Z')
        self.assertNotIn('very-secret', json.dumps(request.header_items()))
        again = manage.s3_request('PUT', '/poseidon-uat-files', 'versioning=', manage.VERSIONING_ON, 'AK', 'very-secret', now=when)
        self.assertEqual(auth, again.get_header('Authorization'))

    def test_render_enables_s3_clamav_and_fictional_notification_routes_by_reference(self):
        with tempfile.TemporaryDirectory() as tmp:
            home = Path(tmp)
            (home / '.env').write_text('UAT_DOMAIN=uat.example.com\n')
            (home / 'capabilities.json').write_text(json.dumps(capabilities()))
            (home / 'state').mkdir()
            (home / 'state/users.json').write_text('[]')
            with mock.patch.multiple(manage, HOME=home, STATE=home / 'state', CONFIG=home / 'config'):
                manage.render()
            config = json.loads((home / 'config/appsettings.Staging.json').read_text())
        files = config['SecureFiles']
        self.assertEqual(files['Adapter'], 'S3')
        self.assertEqual(files['ClamdPort'], 3310)
        self.assertLessEqual(files['MaxBytes'], 5242880)
        self.assertTrue(set(files['AllowedTypes']) <= {'image/png', 'image/jpeg', 'application/pdf'})
        self.assertEqual(files['S3']['Endpoint'], 'https://uat.example.com:9443')
        self.assertRegex(files['S3']['Bucket'], r'^[a-z0-9-]{3,63}$')
        for ref in (files['S3']['AccessKeyReference'], files['S3']['SecretKeyReference']):
            self.assertRegex(ref, r'^[A-Z][A-Z0-9_]{0,79}$')
        self.assertTrue(files['Root'].startswith('/var/lib/poseidon/'))
        rules = config['Notifications']['Rules']
        self.assertEqual(len(rules), 2 * (len(manage.SHIPS) + len(manage.TUGS)))
        self.assertEqual(len({(r['VesselId'], r['Key']) for r in rules}), len(rules))
        for rule in rules:
            self.assertIn(rule['TriggerState'], ('Due', 'ReviewRequired'))
            self.assertIn(rule['Severity'], ('Info', 'Warning'))
            self.assertFalse(rule['Mandatory'])
            self.assertIn('KURGUSAL', rule['SourceReference'])
        flat = json.dumps(config).lower()
        self.assertNotIn('password', flat)
        self.assertNotIn('minio_root', flat)

    def test_a_new_api_container_takes_clamd_and_mailpit_with_it(self):
        calls = []
        with mock.patch.object(manage, 'compose', side_effect=lambda *cmd, **_: calls.append(cmd)):
            manage.restart_api()
        self.assertEqual([c[-1] for c in calls], ['api', 'clamav', 'mailpit'])
        self.assertTrue(all('--force-recreate' in c for c in calls))

    def test_file_secrets_are_created_once_and_never_rotated(self):
        with tempfile.TemporaryDirectory() as tmp:
            home = Path(tmp)
            with mock.patch.multiple(manage, HOME=home, STATE=home / 'state', CONFIG=home / 'config', SECRETS=home / 'secrets'):
                manage.files_secrets()
                first = {n: (home / 'secrets' / n).read_text() for n in ('s3.env', 'files.env')}
                manage.files_secrets()
                second = {n: (home / 'secrets' / n).read_text() for n in ('s3.env', 'files.env')}
                s3, api = manage.read_env(home / 'secrets/s3.env'), manage.read_env(home / 'secrets/files.env')
                (home / 'secrets/files.env').unlink()
                with self.assertRaises(SystemExit):
                    manage.files_secrets()
        self.assertEqual(first, second)
        self.assertEqual(s3['MINIO_ROOT_USER'], api[manage.FILE_ACCESS_REF])
        self.assertEqual(s3['MINIO_ROOT_PASSWORD'], api[manage.FILE_SECRET_REF])
        self.assertGreaterEqual(len(s3['MINIO_ROOT_PASSWORD']), 40)


class CrewPolicyConfigTests(unittest.TestCase):
    """UAT4 item 5: crew policies are rendered as FICTIONAL UAT settings; the crew key is created once, 0600, never printed."""

    def render(self) -> dict:
        with tempfile.TemporaryDirectory() as tmp:
            home = Path(tmp)
            (home / '.env').write_text('UAT_DOMAIN=uat.example.com\n')
            (home / 'capabilities.json').write_text(json.dumps(capabilities()))
            (home / 'state').mkdir()
            (home / 'state/users.json').write_text('[]')
            with mock.patch.multiple(manage, HOME=home, STATE=home / 'state', CONFIG=home / 'config'):
                manage.render()
            return json.loads((home / 'config/appsettings.Staging.json').read_text())

    def test_render_configures_every_crew_policy_as_uat_fictional(self):
        config = self.render()
        assignment, position = config['CrewAssignmentPolicy'], config['CrewPositionPolicy']
        identity, profile = config['CrewIdentityPolicy'], config['CrewProfilePolicy']
        for policy in (assignment, position, identity, profile):
            self.assertTrue(policy['Version'].startswith('UAT-FICTIONAL-'), policy['Version'])
            self.assertLessEqual(len(policy['Version']), 80)
        for text in (position['SourceReference'], identity['SourceReference']):
            self.assertIn('KURGUSAL', text)
            self.assertLessEqual(len(text), 512)
        # CrewAssignmentPolicy.Configured: statuses disjoint, never Draft, <= 32 characters; provenances only unverified kinds.
        self.assertFalse(set(assignment['EffectiveStatuses']) & set(assignment['PlannedStatuses']))
        for status in assignment['EffectiveStatuses'] + assignment['PlannedStatuses']:
            self.assertTrue(0 < len(status) <= 32 and status != 'Draft')
        self.assertTrue(all(p.endswith('Unverified') for p in assignment['Provenances']))
        # RAD-004: UAT runs the suitability gate as Advisory until a rest-hour rule is approved; only the two known values bind.
        self.assertEqual(assignment['SuitabilityGate'], 'Advisory')
        self.assertIn(assignment['SuitabilityGate'], ('Enforced', 'Advisory'))
        self.assertEqual(position['PeriodSemantics'], 'StartInclusiveEndExclusive')
        # CrewIdentityPolicy.Configured: the UAT tenant, both fields with the same purpose and the named capabilities.
        self.assertEqual(identity['TenantIds'], [manage.TENANT])
        self.assertIn(identity['EmployeeNumberMode'], ('MutableDeclaration', 'ImmutableAfterCapture'))
        self.assertEqual(sorted(f['Field'] for f in identity['Fields']), ['EmployeeNo', 'FullName'])
        for field in identity['Fields']:
            self.assertEqual((field['Purpose'], field['ReadCapability'], field['WriteCapability']),
                             (identity['Purpose'], 'crew.profile.identity.read', 'crew.profile.identity.write'))
        # CrewProfilePolicy.Valid: the active key is enrolled by reference only; every field once; medical has its own capability.
        self.assertRegex(profile['ActiveKeyId'], r'^[A-Za-z0-9_-]{1,40}$')
        self.assertRegex(profile['KeyReferences'][profile['ActiveKeyId']], r'^[A-Z][A-Z0-9_]{0,79}$')
        fields = {f['Field']: f for f in profile['Fields']}
        self.assertEqual(len(fields), len(profile['Fields']))
        self.assertEqual(len(fields), 16)
        self.assertEqual(fields['MedicalExpiry']['ReadCapability'], 'crew.profile.medical.read')
        self.assertTrue(all(f['Purpose'] == profile['ImportPurpose'] for f in profile['Fields']))
        for controlled in ('Nationality', 'PreferredLanguage', 'VesselTypeExperience'):
            self.assertTrue(fields[controlled]['ControlledValues'])
        known = set(capabilities()['permissions'])
        for f in profile['Fields'] + identity['Fields']:
            self.assertIn(f['ReadCapability'], known)
            self.assertIn(f['WriteCapability'], known)
        self.assertNotIn('=', json.dumps(profile['KeyReferences']))  # a reference, never key material

    def test_position_tuples_are_the_seeded_kurgusal_slots(self):
        source = (ROOT / 'backend/Poseidon.Persistence/Seeding/UatMasterDataFixtures.cs').read_text(encoding='utf-8')
        self.assertIn('"poseidon.synthetic.po-uat2.v1:" + scope.ToString("D") + ":" + slot', source)
        self.assertIn('Id(vessel.Id, "position/" + slot.Slot)', source)
        def slots(name: str) -> tuple:
            block = source[source.index(f'CrewSlot[] {name} = ['):]
            block = block[:block.index('];')]
            return tuple((s, c, r, d) for s, c, r, d, _ in re.findall(r'new\("([^"]+)", "([^"]+)", "([^"]+)", "([^"]+)", "([^"]+)"\)', block))
        self.assertEqual(slots('ShipCrew'), manage.CREW_SHIP_SLOTS)
        self.assertEqual(slots('TugCrew'), manage.CREW_TUG_SLOTS)
        positions = self.render()['CrewPositionPolicy']['Positions']
        self.assertEqual(len(positions), len(manage.SHIPS) * len(manage.CREW_SHIP_SLOTS) + len(manage.TUGS) * len(manage.CREW_TUG_SLOTS))
        self.assertEqual(len({(p['VesselId'], p['PositionId']) for p in positions}), len(positions))
        self.assertTrue(all(p['Provenance'] == 'SyntheticUnverified' and 'Capacity' not in p for p in positions))
        # .NET new Guid(span) reads the first three fields little-endian.
        import hashlib
        digest = hashlib.sha256(f'poseidon.synthetic.po-uat2.v1:{manage.SHIP}:position/master'.encode()).digest()
        d = digest[:16]
        expected = '-'.join((d[3::-1].hex(), d[5:3:-1].hex(), d[7:5:-1].hex(), d[8:10].hex(), d[10:16].hex()))
        self.assertEqual(manage.seed_id(manage.SHIP, 'position/master'), expected)

    def test_crew_key_is_created_once_private_never_printed_and_never_replaced(self):
        import base64, contextlib, io
        with tempfile.TemporaryDirectory() as tmp:
            home = Path(tmp)
            modes = []
            real_open = manage.os.open
            def spy(path, flags, mode=0o777, *a, **k):
                modes.append(mode)
                return real_open(path, flags, mode, *a, **k)
            out = io.StringIO()
            with mock.patch.multiple(manage, HOME=home, STATE=home / 'state', CONFIG=home / 'config', SECRETS=home / 'secrets'), \
                    mock.patch.object(manage.os, 'open', side_effect=spy), contextlib.redirect_stdout(out):
                manage.crew_secrets()
                first = (home / 'secrets/crew.env').read_text()
                manage.crew_secrets()
                second = (home / 'secrets/crew.env').read_text()
                (home / 'secrets/crew.env').write_text(f'{manage.CREW_KEY_REF}=not-a-key\n')
                with self.assertRaises(SystemExit):
                    manage.crew_secrets()
                damaged = (home / 'secrets/crew.env').read_text()
        name, key = first.strip().split('=', 1)
        self.assertEqual(name, manage.CREW_KEY_REF)
        self.assertEqual(first, second)
        self.assertEqual(len(base64.b64decode(key, validate=True)), 32)
        self.assertEqual(modes, [0o600])
        self.assertNotIn(key, out.getvalue())
        self.assertEqual(out.getvalue().split(), ['crew', 'key', 'created', 'crew', 'key', 'present'])
        self.assertIn('not-a-key', damaged)  # a damaged file is reported, never overwritten

    def test_deploy_creates_the_key_before_compose_and_the_api_reads_it(self):
        deploy = (UAT / 'deploy.sh').read_text(encoding='utf-8')
        step = deploy.index('quiet python3 manage.py crew-secrets < /dev/null || failed "crew key"')
        self.assertLess(step, deploy.index(' pull web api'))
        self.assertLess(step, deploy.index('python3 manage.py render'))
        compose = (UAT / 'compose.uat.yaml').read_text(encoding='utf-8')
        api = compose[compose.index('\n  api:'):compose.index('\n  postgres:\n')]
        self.assertIn('- secrets/crew.env', api)
        runbook = (ROOT / 'docs/operations/uat-deployment.md').read_text(encoding='utf-8')
        self.assertIn('secrets/crew.env', runbook)


class HomeTest(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.home = Path(tmp.name)
        (self.home / 'state').mkdir()
        (self.home / '.env').write_text('UAT_DOMAIN=uat.example.com\n')
        patch = mock.patch.multiple(manage, HOME=self.home, STATE=self.home / 'state', CONFIG=self.home / 'config', SECRETS=self.home / 'secrets')
        patch.start()
        self.addCleanup(patch.stop)

    def profiles(self) -> dict:
        return json.loads((self.home / 'state/profiles.json').read_text(encoding='utf-8'))

    def save(self, profiles: dict):
        (self.home / 'state/profiles.json').write_text(json.dumps(profiles), encoding='utf-8')


class DecisionAuthorityTests(unittest.TestCase):
    """The API's own list of human decisions (MembershipGrantPolicy.cs, HrEndpoints.cs) against the generated profiles."""
    # Decisions the API lists and an ordinary profile may hold. Empty: name one here, with its reason, to open it.
    ORDINARY_BY_DECISION: dict[str, str] = {}
    # Decisions no approval profile holds besides the eight release-gate and expert permissions.
    NOT_FOR_ONAY = {'membership.security.suspend': 'belongs to member administration, which the second account must not have'}

    def setUp(self):
        policy = (ROOT / 'backend/Poseidon.Domain/MembershipGrantPolicy.cs').read_text(encoding='utf-8')
        body = policy[policy.index('public static bool IsDecisionAuthority'):]
        body = body[:body.index(';')]
        prefixes = re.findall(r'StartsWith\("([^"]+)"', body)
        suffixes = re.findall(r'EndsWith\("([^"]+)"', body)
        excluded = re.findall(r'!= "([^"]+)"', body)
        exact = set(re.findall(r'"([^"]+)"', body)) - {*prefixes, *suffixes, *excluded}
        self.assertEqual(prefixes, ['human.'], 'the rule changed its form: read it again here')
        self.assertIn('.decide', suffixes)
        self.assertIn('membership.security.suspend', exact)
        hr = (ROOT / 'backend/Poseidon.Api/HrEndpoints.cs').read_text(encoding='utf-8')
        hr = hr[hr.index('DecisionPermissions = ['):]
        exact |= set(re.findall(r'"([^"]+)"', hr[:hr.index('];')]))
        self.permissions = capabilities()['permissions']
        self.assertFalse(exact - set(self.permissions))
        self.api = {p for p in self.permissions if p in exact or p.endswith(tuple(suffixes))
                    or (p.startswith('human.') and p not in excluded)}
        self.profiles = manage.default_profiles(capabilities())

    def test_ordinary_profiles_hold_no_decision_the_api_lists(self):
        self.assertIn('hr.contract.activate', self.api)
        self.assertIn('integration.run.activate', self.api)
        for name in ('admin', 'po', 'viewer'):
            self.assertEqual(self.api & set(self.profiles[name]), set(self.ORDINARY_BY_DECISION), name)

    def test_approval_profiles_hold_every_decision_but_the_named_ones(self):
        closed = {p for p in self.permissions if manage.never_opened(p)}
        self.assertEqual(self.api - set(self.profiles['admin-onay']), closed & self.api)
        self.assertEqual(self.api - set(self.profiles['onay']), (closed & self.api) | set(self.NOT_FOR_ONAY))

    def test_two_accounts_can_still_play_entry_and_approval(self):
        enters, approves = set(self.profiles['admin']), set(self.profiles['admin-onay'])
        for entry, decisions in ((('integration.connector.write', 'integration.mapping.write', 'integration.run.start', 'integration.run.read'),
                                  ('integration.connector.approve', 'integration.mapping.approve', 'integration.run.activate', 'integration.run.review')),
                                 (('hr.contract.write', 'hr.contract.type.write'), ('hr.contract.type.approve', 'hr.contract.verify', 'hr.contract.activate'))):
            self.assertLessEqual(set(entry), enters & approves)
            self.assertLessEqual(set(decisions), approves)
            self.assertFalse(set(decisions) & enters)


class ProfileUpdateTests(HomeTest):
    """A build that knows fewer permissions writes the file; this build must complete it and keep the operator's changes."""
    NEW_PLAIN, NEW_APPROVAL = 'zz.new.read', 'zz.new.approve'

    def setUp(self):
        super().setUp()
        self.before = capabilities()
        self.after = {**self.before, 'permissions': [*self.before['permissions'], self.NEW_PLAIN, self.NEW_APPROVAL]}

    def old_file(self) -> dict:
        return manage.default_profiles(self.before)   # the shape written before '_overrides' existed

    def render(self, caps=None) -> dict:
        with mock.patch('builtins.print'):
            manage.update_profiles(caps or self.after)
        return self.profiles()

    def test_an_untouched_file_becomes_the_defaults_of_the_new_build(self):
        self.save(self.old_file())
        result = self.render()
        for name, default in manage.profile_lists(manage.default_profiles(self.after)).items():
            self.assertEqual(result[name], default, name)
            self.assertEqual(result['_overrides']['profiles'][name], {'add': [], 'remove': []})
        self.assertIn(self.NEW_PLAIN, result['viewer'])
        self.assertIn(self.NEW_APPROVAL, result['onay'])
        self.assertNotIn(self.NEW_APPROVAL, result['admin'])
        self.assertIn(self.NEW_APPROVAL, result['excludedAuthorityPermissions'])
        self.assertTrue((self.home / 'state/profiles.json.before-overrides').exists())

    def test_additions_and_removals_of_an_old_file_survive_every_later_build(self):
        old = self.old_file()
        old['po'].remove('tug.read')
        old['po'].append('defect.verify')
        old['viewer'].append('directory.write')
        self.save(old)
        for caps in (self.after, self.after, self.before, self.after):   # also a repeated render, a rollback and the way back
            result = self.render(caps)
            self.assertNotIn('tug.read', result['po'])
            self.assertIn('defect.verify', result['po'])
            self.assertIn('directory.write', result['viewer'])
            self.assertIn('tug.read', result['admin'])
            self.assertEqual(self.NEW_PLAIN in result['po'], caps is self.after)
        self.assertEqual(result['_overrides']['profiles']['po'], {'add': ['defect.verify'], 'remove': ['tug.read']})

    def test_a_later_edit_by_hand_is_recorded_and_can_be_taken_back(self):
        self.save(self.old_file())
        edited = self.render(self.before)
        edited['admin'].remove('directory.write')
        edited['admin'].append('defect.close')
        self.save(edited)
        result = self.render()
        self.assertNotIn('directory.write', result['admin'])
        self.assertIn('defect.close', result['admin'])
        self.assertIn(self.NEW_PLAIN, result['admin'])
        result['admin'].append('directory.write')
        result['admin'].remove('defect.close')
        self.save(result)
        result = self.render()
        self.assertEqual(sorted(result['admin']), sorted(manage.default_profiles(self.after)['admin']))

    def test_a_right_removed_from_one_profile_only_stays_removed_and_is_named(self):
        old = self.old_file()
        old['admin'].remove('record.hold')   # among admin, po and viewer only admin has it
        self.save(old)
        with mock.patch('builtins.print') as printed:
            manage.update_profiles(self.after)
        lines = [c.args[0] for c in printed.call_args_list]
        self.assertNotIn('record.hold', self.profiles()['admin'])
        self.assertIn('record.hold', self.profiles()['admin-onay'])
        self.assertIn('profile admin: stays removed (recorded as your change): record.hold', lines)
        self.assertIn(f'profile admin: + {self.NEW_PLAIN}', lines)

    def test_release_gate_and_expert_permissions_never_reach_a_membership(self):
        closed = [p for p in self.before['permissions'] if manage.never_opened(p)]
        self.assertEqual(len(closed), 8)
        (self.home / 'capabilities.json').write_text(json.dumps(self.before))
        (self.home / 'state/users.json').write_text(json.dumps(
            [{'username': n, 'profile': n, 'subject': n, 'actorId': n} for n in ('admin', 'admin-onay', 'onay', 'own')]))
        old = self.old_file()
        old['own'] = ['directory.read', *closed]   # a profile an operator made is kept, without these
        for _ in range(2):
            for name in ('admin', 'admin-onay', 'onay', 'own'):
                old[name] = [*old[name], *closed]
            self.save(old)
            with mock.patch('builtins.print'):
                manage.render()
            config = json.loads((self.home / 'config/appsettings.Staging.json').read_text(encoding='utf-8'))
            for member in config['Authentication']['Oidc']['Memberships']:
                self.assertIn('directory.read', member['Permissions'])
                self.assertFalse(set(closed) & set(member['Permissions']))
            old = self.profiles()
            self.assertEqual(old['own'], ['directory.read'])

    def test_an_unknown_record_stops_instead_of_guessing(self):
        self.save({**self.old_file(), '_overrides': {'format': 99}})
        with mock.patch('sys.stderr'), self.assertRaises(SystemExit):
            manage.update_profiles(self.after)


class MailSecretTests(HomeTest):
    def run_mail(self, rotate=False, tty=False):
        import contextlib, io
        out = io.StringIO()
        out.isatty = lambda: tty
        calls = []
        with mock.patch.object(manage, 'compose', side_effect=lambda *cmd, **_: calls.append(cmd)), contextlib.redirect_stdout(out):
            manage.mail_secrets(mock.Mock(rotate=rotate))
        return out.getvalue(), calls

    def password(self):
        line = (self.home / 'secrets/mail.env').read_text(encoding='utf-8').strip()
        name, value = line.split('=', 1)
        self.assertEqual(name, 'MP_UI_AUTH')
        user, secret = value.split(':', 1)
        self.assertEqual(user, 'uat')
        self.assertGreaterEqual(len(secret), 24)
        return secret

    def test_mail_secrets_is_created_once_and_shown_once(self):
        first, calls = self.run_mail(tty=True)
        issued = self.password()
        self.assertIn('https://uat.example.com/mail/', first)
        self.assertIn(issued, first)
        again, calls2 = self.run_mail(tty=True)
        self.assertEqual(self.password(), issued, 'an existing login is never replaced')
        self.assertNotIn(issued, again)
        self.assertEqual(again.strip(), 'mail login present')
        self.assertEqual(calls + calls2, [], 'creating the file needs no container')
        if os.name != 'nt':
            self.assertEqual(stat.S_IMODE((self.home / 'secrets/mail.env').stat().st_mode), 0o600)

    def test_a_log_never_gets_the_mailbox_password(self):
        out, _ = self.run_mail(tty=False)   # deploy.sh: output goes to the run log
        self.assertNotIn(self.password(), out)
        self.assertIn('secrets/mail.env', out)

    def test_rotate_makes_a_new_password_and_recreates_mailpit(self):
        self.run_mail()
        old = self.password()
        out, calls = self.run_mail(rotate=True, tty=True)
        new = self.password()
        self.assertNotEqual(old, new)
        self.assertIn(new, out)
        self.assertEqual(calls, [('up', '-d', '--force-recreate', '--no-deps', 'mailpit')])


class AccountTests(HomeTest):
    """add-user, reset-password and migrate-local against a double of docker; every call is recorded."""

    def setUp(self):
        super().setUp()
        (self.home / 'deployed-tag').write_text('uat-1')
        (self.home / 'capabilities.json').write_text(json.dumps(capabilities()))
        self.passwords, self.calls, self.fail_at, self.adoption = [], [], None, None
        self.adopted, self.grant_roles = set(), {}
        for patch in (mock.patch.object(manage.subprocess, 'run', self.docker), mock.patch('builtins.print', self.printed)):
            patch.start()
            self.addCleanup(patch.stop)
        self.output = []

    def printed(self, *values, **_):
        self.output.append(' '.join(map(str, values)))

    def docker(self, cmd, input=None, stdout=None, **_):
        self.calls.append((cmd, input))
        if self.fail_at and self.fail_at in ' '.join(cmd):
            raise subprocess.CalledProcessError(1, cmd)
        if 'set-password' in cmd:
            self.passwords.append((cmd, input))
        if 'adopt-configured' in cmd:
            # Double of IdentityAdoptCommand: every local human entry is adopted once (appointments no longer block it); the
            # SystemAdministrator switch becomes the system-admin bundle, other managers tenant-admin. A later run reports the
            # roles of the current grant (self.grant_roles: a screen edit).
            entries = json.loads(input)
            new = [e['ActorId'] for e in entries if e['ActorId'] not in self.adopted]
            for e in entries:
                code = 'system-admin' if e.get('SystemAdministrator') else 'tenant-admin' if e['TenantWideManage'] else 'read-only'
                self.grant_roles.setdefault(e['ActorId'], [manage.bundle_role_id(code)])
            self.adopted.update(new)
            return subprocess.CompletedProcess(cmd, 0, self.adoption or json.dumps({
                'adopted': new, 'alreadyAdopted': [e['ActorId'] for e in entries if e['ActorId'] not in new],
                'roles': [{'actorId': e['ActorId'], 'roleIds': self.grant_roles[e['ActorId']]} for e in entries],
                'keptInConfiguration': [], 'skipped': []}) + '\n')
        return subprocess.CompletedProcess(cmd, 0, '')

    def add(self, profile='po', email=None, name=None):
        manage.add_user(mock.Mock(username='po.one', profile=profile, email=email, display_name=name))

    def users(self):
        return json.loads((self.home / 'state/users.json').read_text(encoding='utf-8'))

    def test_the_password_reaches_the_migrator_only_on_stdin(self):
        self.add(email='po.one@example.invalid', name='PO One')
        cmd, stdin = self.passwords[0]
        value = stdin.rstrip('\n')
        self.assertEqual(stdin, value + '\n')
        self.assertGreaterEqual(len(value), 16)
        self.assertTrue(any(value in line for line in self.output))
        arguments = ' '.join(' '.join(c) for c, _ in self.calls)
        self.assertNotIn(value, arguments)
        user = self.users()[0]
        tail = cmd[cmd.index('migrator'):]
        self.assertEqual(tail, ['migrator', 'identity', 'set-password', 'DEMO-A', user['actorId'],
                                'po.one@example.invalid', '--must-change'])
        self.assertEqual(cmd[cmd.index('run'):cmd.index('migrator')], ['run', '--rm', '-T'])
        self.assertEqual((user['subject'], user['identity'], user['email'], user['displayName']),
                         (user['actorId'], 'local', 'po.one@example.invalid', 'PO One'))

    def test_the_default_address_never_leaves_the_host(self):
        self.add()
        cmd, _ = self.passwords[0]
        self.assertEqual(cmd[cmd.index('set-password') + 3], 'po.one@uat.invalid')
        for bad in ('no-at-sign', 'a@b', 'x y@example.invalid'):
            with self.assertRaises(SystemExit), mock.patch('sys.stderr'):
                manage.add_user(mock.Mock(username='po.two', profile='po', email=bad, display_name=None))

    def test_an_interrupted_add_user_can_be_repeated_at_every_step(self):
        for step in ('--force-recreate', 'set-password'):
            with self.subTest(step):
                self.passwords, self.fail_at = [], step
                (self.home / 'state/users.json').unlink(missing_ok=True)
                with self.assertRaises(subprocess.CalledProcessError):
                    self.add()
                self.fail_at = None
                first = self.users()
                self.assertFalse(first[0].get('passwordIssued'))
                self.add()
                self.assertEqual(len(self.passwords), 1)
                again = self.users()
                self.assertTrue(again[0].pop('passwordIssued'))
                self.assertEqual(again[0].pop('managed'), 'database')
                self.assertEqual(again, first, 'the recorded identity must not change')

    def test_repeating_a_finished_add_user_keeps_the_password(self):
        self.add()
        self.add()
        self.assertEqual(len(self.passwords), 1)
        self.assertIn('keeps its password', self.output[-1])
        manage.reset_password(mock.Mock(username='po.one'))
        self.assertEqual(len(self.passwords), 2)
        self.assertNotEqual(self.passwords[0][1], self.passwords[1][1])

    def test_another_profile_or_an_unknown_account_is_refused(self):
        self.add()
        with self.assertRaises(SystemExit), mock.patch('sys.stderr'):
            self.add('admin')
        with self.assertRaises(SystemExit), mock.patch('sys.stderr'):
            manage.reset_password(mock.Mock(username='nobody'))
        self.assertEqual(len(self.passwords), 1)

    def test_migrate_local_gives_every_keycloak_era_account_one_temporary_password(self):
        era = [{'username': 'admin1', 'profile': 'admin', 'subject': 'kc-1', 'actorId': '00000000-0000-0000-0000-0000000000b1'},
               {'username': 'po1', 'profile': 'po', 'subject': 'kc-2', 'actorId': '00000000-0000-0000-0000-0000000000b2'}]
        (self.home / 'state/users.json').write_text(json.dumps(era))
        manage.migrate_local()
        self.assertEqual([c[c.index('set-password') + 2] for c, _ in self.passwords], [u['actorId'] for u in era])
        for (cmd, stdin), user in zip(self.passwords, era):
            self.assertIn('--must-change', cmd)
            self.assertIn(f"One-time temporary password of {user['username']} (change on first login): {stdin.strip()}", self.output)
            self.assertNotIn(stdin.strip(), ' '.join(cmd))
        users = self.users()
        self.assertTrue(all(u['passwordIssued'] and u['subject'] == u['actorId'] and u['identity'] == 'local' for u in users))
        self.assertEqual([u['email'] for u in users], ['admin1@uat.invalid', 'po1@uat.invalid'])
        self.assertTrue(all(u['managed'] == 'database' for u in users), 'migrate-local hands every user to the screen')
        restarts = sum('--force-recreate' in c for c, _ in self.calls)
        manage.migrate_local()   # a repeated run changes nothing
        self.assertEqual(len(self.passwords), 2)
        self.assertIn('every account already has a local password; use reset-password for a new one', self.output)
        self.assertEqual(sum('--force-recreate' in c for c, _ in self.calls), restarts, 'already adopted users change nothing')

    # IDENTITY-ADOPT (PO 13.12.2026): users move from the operator configuration to the screen.
    def seed_users(self):
        users = [{'username': 'esra', 'profile': 'admin-onay', 'subject': '00000000-0000-0000-0000-0000000000c1', 'actorId': '00000000-0000-0000-0000-0000000000c1',
                  'identity': 'local', 'passwordIssued': True},
                 {'username': 'kadir', 'profile': 'admin-onay', 'subject': '00000000-0000-0000-0000-0000000000c2', 'actorId': '00000000-0000-0000-0000-0000000000c2',
                  'identity': 'local', 'passwordIssued': True},
                 {'username': 'esra.onay', 'profile': 'onay', 'subject': '00000000-0000-0000-0000-0000000000c3', 'actorId': '00000000-0000-0000-0000-0000000000c3',
                  'identity': 'local', 'passwordIssued': True}]
        (self.home / 'state/users.json').write_text(json.dumps(users))
        (self.home / '.env').write_text('UAT_DOMAIN=uat.example.com\n')
        return users

    def rendered(self):
        config = json.loads((self.home / 'config/appsettings.Staging.json').read_text(encoding='utf-8'))
        return [m['ActorId'] for m in config['Authentication']['Oidc']['Memberships']]

    def overlays(self):
        config = json.loads((self.home / 'config/appsettings.Staging.json').read_text(encoding='utf-8'))
        return config['Authentication']['Oidc'].get('AppointmentOverlays', [])

    def test_adopt_writes_the_database_first_then_drops_only_confirmed_users_from_the_configuration(self):
        users = self.seed_users()
        manage.render()
        self.assertEqual(self.rendered(), [u['actorId'] for u in users])
        self.assertEqual(self.overlays(), [])
        manage.adopt_users()
        adopt = [i for i, (c, _) in enumerate(self.calls) if 'adopt-configured' in c]
        restart = [i for i, (c, _) in enumerate(self.calls) if '--force-recreate' in c and 'api' in c]
        self.assertEqual(len(adopt), 1)
        self.assertTrue(restart and min(restart) > adopt[0], 'the API restarts only after the database was written')
        cmd, stdin = self.calls[adopt[0]]
        self.assertEqual(cmd[cmd.index('migrator'):], ['migrator', 'identity', 'adopt-configured', 'DEMO-A'])
        sent = json.loads(stdin)
        self.assertEqual([e['ActorId'] for e in sent], [u['actorId'] for u in users])
        self.assertTrue(all(e['Issuer'] == 'urn:poseidon:local' and e['Subject'] == e['ActorId'] and e['ActorKind'] == 'Human' for e in sent))
        self.assertEqual([e.get('SystemAdministrator', False) for e in sent], [True, True, False])
        self.assertNotIn('password', stdin.lower())
        # The PO's case (13.12.2026): esra and kadir (admin-onay) and esra.onay (onay) are all managed on the screen now.
        self.assertEqual([u.get('managed') for u in self.users()], ['database'] * 3)
        self.assertEqual(self.rendered(), [])
        manage.render()   # idempotent: a later deploy renders the same set
        self.assertEqual(self.rendered(), [])
        overlays = self.overlays()
        self.assertEqual([o['ActorId'] for o in overlays], [u['actorId'] for u in users])
        for o, role in zip(overlays, ['system-admin', 'system-admin', 'tenant-admin']):
            # Duty data only: no permission, scope, role reference, company or system administrator switch.
            self.assertEqual(set(o) - set(manage.appointments(o['ActorId'], 'x')), {'Issuer', 'Subject', 'ActorId', 'TenantId', 'ActorKind'})
            self.assertEqual((o['Issuer'], o['Subject'], o['ActorKind']), ('urn:poseidon:local', o['ActorId'], 'Human'))
            # Every duty names a role of the database grant (a database actor's role context is its bundles' role ids).
            self.assertEqual({r['RoleId'] for r in o['DepartureAuthorities'] + o['CrewCatalogAuthorities']}, {manage.bundle_role_id(role)})
        self.calls.clear()
        manage.adopt_users()   # everybody is sent again (nothing is written) so a screen edit of the roles is picked up
        self.assertEqual(len(json.loads(next(i for c, i in self.calls if 'adopt-configured' in c))), 3)
        self.assertFalse([c for c, _ in self.calls if '--force-recreate' in c], 'nothing changed, so no restart')
        self.assertIn('every user is managed on the screen (Ayarlar > Organizasyon > Şirketler ve kullanıcılar)', self.output)
        # The administrator gave kadir the master bundle on the screen: the duties follow the role he holds now.
        self.grant_roles[users[1]['actorId']] = [manage.bundle_role_id('master')]
        manage.adopt_users()
        self.assertEqual(self.users()[1]['appointmentRole'], manage.bundle_role_id('master'))
        self.assertEqual({r['RoleId'] for r in self.overlays()[1]['DepartureAuthorities']}, {manage.bundle_role_id('master')})
        # A grant without a role: the duties are no longer rendered (fail closed), the user stays on the screen.
        self.grant_roles[users[1]['actorId']] = []
        manage.adopt_users()
        self.assertNotIn('appointmentRole', self.users()[1])
        self.assertEqual([o['ActorId'] for o in self.overlays()], [users[0]['actorId'], users[2]['actorId']])

    def test_appointment_role_prefers_the_administrator_roles_of_the_grant(self):
        sysadmin, tenant, master = (manage.bundle_role_id(c) for c in ('system-admin', 'tenant-admin', 'master'))
        self.assertEqual(manage.appointment_role([master, tenant, sysadmin]), sysadmin)
        self.assertEqual(manage.appointment_role([master, tenant.upper()]), tenant)
        self.assertEqual(manage.appointment_role([master]), master)
        self.assertIsNone(manage.appointment_role([]))
        self.assertIsNone(manage.appointment_role([None, 3]))

    def test_a_failed_or_unreadable_adoption_changes_nothing(self):
        users = self.seed_users()
        manage.render()
        self.fail_at = 'adopt-configured'
        with self.assertRaises(subprocess.CalledProcessError):
            manage.adopt_users()
        self.fail_at, self.adoption = None, 'Unhandled exception'
        with self.assertRaises(SystemExit), mock.patch('sys.stderr'):
            manage.adopt_users()
        self.assertEqual(self.users(), users)
        self.assertEqual(self.rendered(), [u['actorId'] for u in users])
        self.assertFalse([c for c, _ in self.calls if '--force-recreate' in c])

    def test_a_screen_managed_user_is_changed_on_the_screen_not_with_set_profile(self):
        self.seed_users()
        manage.adopt_users()
        with self.assertRaises(SystemExit):
            manage.set_profile(mock.Mock(username='kadir', profile='admin'))
        self.assertTrue(any(line.startswith('managed_on_screen') for line in self.output))
        manage.list_users(None)
        self.assertTrue(any(line.startswith('kadir') and line.endswith('screen') for line in self.output))
        self.assertTrue(any(line.startswith('esra.onay') and line.endswith('screen') for line in self.output))
        manage.reset_password(mock.Mock(username='kadir'))   # passwords stay an operator command for every user
        self.assertEqual(len(self.passwords), 1)

    def test_bundle_role_ids_are_the_api_role_ids(self):
        source = (ROOT / 'backend/Poseidon.Domain/MembershipGrantPolicy.cs').read_text(encoding='utf-8')
        self.assertEqual([c for c, _, _ in manage.ROLE_BUNDLES], re.findall(r'Bundle\("([a-z-]+)"', source) + ['system-admin'])
        self.assertIn('SystemAdministratorCode = "system-admin"', source)
        # Same vectors as ConfiguredMembershipAdoptionTests.Bundle_role_ids_match_the_uat_navigation_catalog (C#).
        self.assertEqual(manage.bundle_role_id('tenant-admin'), 'e108751f-c59e-1f4c-c168-1c26309b6c6b')
        self.assertEqual(manage.bundle_role_id('read-only'), '2cd5297a-7eef-5cea-c322-3d197ddbde94')


class AppDatabaseRoleTests(HomeTest):
    """INF-01: the API's least-privilege database login poseidon_app (app-role.sql, manage.py app-db-secrets / db-roles)."""

    def setUp(self):
        super().setUp()
        (self.home / 'app-role.sql').write_text((UAT / 'app-role.sql').read_text(encoding='utf-8'), encoding='utf-8')
        (self.home / 'deployed-tag').write_text('uat-20261225-aaaaaaa\n')

    def secrets(self):
        import contextlib, io
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            manage.app_db_secrets()
        return out.getvalue()

    def test_scram_verifier_is_the_rfc_5802_computation(self):
        import base64, hashlib, hmac
        salt = bytes(range(16))
        verifier = manage.scram_verifier('pencil', salt)
        self.assertRegex(verifier, manage.SCRAM_VERIFIER)
        method, rest = verifier.split('$', 1)
        params, keys = rest.split('$')
        iterations, salt_b64 = params.split(':')
        stored_b64, server_b64 = keys.split(':')
        self.assertEqual((method, iterations, base64.b64decode(salt_b64)), ('SCRAM-SHA-256', '4096', salt))
        salted = hashlib.pbkdf2_hmac('sha256', b'pencil', salt, 4096)
        client_key = hmac.new(salted, b'Client Key', 'sha256').digest()
        self.assertEqual(base64.b64decode(stored_b64), hashlib.sha256(client_key).digest())
        self.assertEqual(base64.b64decode(server_b64), hmac.new(salted, b'Server Key', 'sha256').digest())
        self.assertNotEqual(manage.scram_verifier('pencil'), manage.scram_verifier('pencil'), 'a fresh salt every time')

    def test_the_login_is_created_once_private_and_never_printed(self):
        first = self.secrets()
        text = (self.home / 'secrets/app-db.env').read_text(encoding='utf-8')
        self.assertRegex(text, r'^POSEIDON_DATABASE=Host=postgres;Port=5432;Database=poseidon;Username=poseidon_app;Password=[A-Za-z0-9_-]{43};')
        password = manage.app_db_password()
        self.assertNotIn(password, first)
        self.assertEqual(self.secrets().strip(), 'app database login present')
        self.assertEqual((self.home / 'secrets/app-db.env').read_text(encoding='utf-8'), text, 'never rotated')
        self.assertNotIn('Username=poseidon;', text)
        if os.name != 'nt':
            self.assertEqual(stat.S_IMODE((self.home / 'secrets/app-db.env').stat().st_mode), 0o600)
        (self.home / 'secrets/app-db.env').write_text('POSEIDON_DATABASE=Password=short\n')
        with self.assertRaises(SystemExit):
            self.secrets()

    def run_roles(self, returncode=0, stderr=''):
        calls = []

        def run(cmd, **kwargs):
            calls.append((cmd, kwargs))
            return subprocess.CompletedProcess(cmd, returncode, None, stderr)
        with mock.patch.object(manage.subprocess, 'run', side_effect=run):
            manage.db_roles()
        return calls

    def test_db_roles_sends_the_verifier_on_stdin_and_never_the_password(self):
        self.secrets()
        password = manage.app_db_password()
        [(cmd, kwargs)] = self.run_roles()
        self.assertEqual(cmd[-11:], ['exec', '-T', 'postgres', 'psql', '-X', '-q', '-v', 'ON_ERROR_STOP=1', '-U', 'poseidon', '-d', 'poseidon'][-11:])
        self.assertNotIn(password, ' '.join(cmd))
        sql = kwargs['input']
        self.assertNotIn(password, sql)
        self.assertNotIn(manage.APP_ROLE_PLACEHOLDER, sql)
        verifier = re.search(r"PASSWORD '([^']+)'", sql).group(1)
        self.assertRegex(verifier, manage.SCRAM_VERIFIER)
        self.assertEqual(kwargs['env']['POSEIDON_TAG'], 'uat-20261225-aaaaaaa')
        self.assertEqual(kwargs['stdout'], subprocess.DEVNULL)

    def test_a_failed_db_roles_passes_on_only_the_error_line(self):
        self.secrets()
        import contextlib, io
        err = io.StringIO()
        with contextlib.redirect_stderr(err), self.assertRaises(SystemExit):
            self.run_roles(1, "ERROR:  permission denied\nLINE 1: ALTER ROLE poseidon_app ... PASSWORD 'SCRAM-SHA-256$4096:abc'\n")
        self.assertIn('ERROR:  permission denied', err.getvalue())
        self.assertNotIn('SCRAM', err.getvalue())
        self.assertIn('db_roles_failed', err.getvalue())

    def test_db_roles_refuses_without_a_login_file_or_a_valid_template(self):
        with self.assertRaises((SystemExit, FileNotFoundError)):
            self.run_roles()
        self.secrets()
        (self.home / 'app-role.sql').write_text('SELECT 1;\n', encoding='utf-8')
        with self.assertRaises(SystemExit):
            self.run_roles()

    def test_the_role_script_grants_dml_only_append_only_audit_and_no_default_privileges(self):
        sql = (UAT / 'app-role.sql').read_text(encoding='utf-8')
        code = re.sub(r'(?m)^\s*--.*\n', '', sql)
        self.assertEqual(code.count(manage.APP_ROLE_PLACEHOLDER), 1)
        self.assertIn('NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS', code)
        self.assertIn("IF s.nspname = 'audit' THEN\n      EXECUTE format('GRANT SELECT, INSERT ON ALL TABLES", code)
        self.assertIn("GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA", code)
        self.assertNotRegex(code, r'(?i)GRANT[^;]*(TRUNCATE|REFERENCES|TRIGGER|CREATE ON SCHEMA|ALL PRIVILEGES)')
        self.assertNotIn('DEFAULT PRIVILEGES', code.upper())
        self.assertIn("REVOKE INSERT, UPDATE, DELETE ON TABLE %I.%I FROM poseidon_app", code)
        self.assertIn("REVOKE CONNECT, TEMPORARY ON DATABASE %I FROM PUBLIC", code)
        self.assertTrue(code.lstrip().startswith('BEGIN;') and code.rstrip().endswith('COMMIT;'))
        self.assertIn("SET LOCAL log_statement = 'none';", code)

    def test_deploy_ships_and_applies_the_role_script(self):
        deploy = (UAT / 'deploy.sh').read_text(encoding='utf-8')
        self.assertIn('app-role.sql', re.search(r'SET_FILES=\((.*?)\)', deploy).group(1))
        self.assertLess(deploy.index('manage.py app-db-secrets'), deploy.index(' pull web api'))
        roles = deploy.index('quiet python3 manage.py db-roles')
        self.assertLess(deploy.index('run --rm -T migrator || failed "migrate"'), roles)
        self.assertLess(roles, deploy.index('up "$TAG" --remove-orphans web api'))


if __name__ == '__main__':
    unittest.main()
