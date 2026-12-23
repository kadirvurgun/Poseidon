"""OFF-10-F3 authored pure/driver regressions; no provider/HTTP/browser/Docker execution."""
from copy import deepcopy
from datetime import datetime, timedelta, timezone
import hashlib
import json
from pathlib import Path
import re
import unittest
from unittest.mock import patch
import uuid

import bundle_offline_acceptance_fixture as fixture
import bundle_foundation_policy_fixture as foundation
import bundle_fixture_plan as base
import bundle_crew_fixture as crew
import bundle_oidc_lab as driver
import oidc_lab as lab

ROOT = Path(__file__).resolve().parents[1]


def digest(value):
    return hashlib.sha256(json.dumps(value, sort_keys=True).encode('utf-8')).hexdigest()


class OfflineAcceptanceFixtureTests(unittest.TestCase):
    def setUp(self):
        self.now = datetime(2026, 12, 13, tzinfo=timezone.utc)
        realm, _, _, config = lab.make_configuration()  # Ephemeral test-only values; never printed.
        subject = str(uuid.uuid4())
        realm['users'].append({'id': subject, 'username': 'lab-foreign', 'enabled': True})
        config['Authentication']['Oidc']['Memberships'].append({'Issuer': lab.AUTHORITY, 'Subject': subject,
            'ActorId': str(uuid.uuid4()), 'TenantId': base.FOREIGN_TENANT, 'Permissions': ['directory.read'],
            'TenantWideRead': False, 'TenantWideManage': False, 'VesselGrants': [{'VesselId': base.FOREIGN_SHIP, 'CanEdit': False}]})
        config = lab.navigation_membership(config, realm)
        config = lab.catalog_membership(config, realm, lab.AUTHORITY, lab.PROJECT, self.now)
        config, self.metadata = base.configure(config, realm, lab.AUTHORITY, lab.PROJECT, str(uuid.uuid4()), self.now)
        config = crew.configure(config, self.metadata)
        writer = self.member(config, self.metadata['writerActorId'])
        for permission in ('file.read', 'file.write', 'crew.read', 'crew.identity.read'):
            if permission not in writer['Permissions']: writer['Permissions'].append(permission)
        config['TugPlanning'] = {'operatorOwned': 'untouched'}
        self.config = config
        self.template = fixture.load_template()
        self.plan = fixture.create_plan(self.metadata, lab.PROJECT, self.template, self.now)

    @staticmethod
    def member(config, actor):
        return next(m for m in config['Authentication']['Oidc']['Memberships'] if m['ActorId'] == actor)

    def configure(self, config=None, plan=None, template=None, now=None):
        return fixture.configure(self.config if config is None else config, self.metadata, self.plan if plan is None else plan,
            self.template if template is None else template, lab.PROJECT, self.now if now is None else now)

    def rejected_unchanged(self, config, code=None, **kwargs):
        before = digest(config)
        with self.assertRaises(RuntimeError) as raised: self.configure(config=config, **kwargs)
        if code: self.assertEqual(code, str(raised.exception))
        self.assertEqual(before, digest(config))

    def test_repo_template_grants_nothing_and_matches_backend_source_contracts(self):
        for section in fixture.SECTIONS:
            self.assertEqual([], self.template[section]['Policy']['Scopes'])
        for section, (path, constant) in {
                'PermitToWorkOffline': ('backend/Poseidon.Domain/PermitToWorkPolicy.cs', 'SourceVersion'),
                'RiskAssessmentOffline': ('backend/Poseidon.Domain/RiskPolicy.cs', 'SourceVersion'),
                'WorkOrderOffline': ('backend/Poseidon.Domain/WorkOrderExecution.cs', 'SourceVersion')}.items():
            source = (ROOT/path).read_text(encoding='utf-8')
            values = re.findall(r'const string ' + constant + r'\s*=\s*"([^"]+)"', source)
            self.assertIn(fixture.SOURCE_VERSIONS[section], values)
        for section, name in (('PermitToWorkOffline', 'PermitToWorkOfflinePolicy.cs'), ('RiskAssessmentOffline', 'RiskAssessmentOfflinePolicy.cs')):
            source = (ROOT/'backend/Poseidon.Api'/name).read_text(encoding='utf-8')
            parts = re.search(r'Parts = \[([^\]]+)\]', source).group(1)
            self.assertEqual(fixture.PARTS[section], set(re.findall(r'"([^"]+)"', parts)))
        source = (ROOT/'backend/Poseidon.Api/WorkOrderOfflinePolicy.cs').read_text(encoding='utf-8')
        self.assertEqual(fixture.PARTS['WorkOrderOffline'], set(re.findall(r'"([^"]+)"', re.search(r'EvidenceParts=\[([^\]]+)\]', source).group(1))))

    def test_template_validation_rejects_grants_unsynthetic_or_out_of_guard_values(self):
        mutations = [
            lambda t: t['PermitToWorkOffline']['Policy']['Scopes'].append({'TenantId': base.TENANT}),
            lambda t: t['WorkOrderOffline']['Policy'].__setitem__('AllowCompletionRequest', False),
            lambda t: t['WorkOrderOffline']['Policy'].pop('AllowCompletionRequest'),
            lambda t: t['RiskAssessmentOffline']['Policy'].__setitem__('AllowCompletionRequest', True),
            lambda t: t['RiskAssessmentOffline']['Policy'].__setitem__('StoragePolicyReference', 'Approved production store'),
            lambda t: t['RiskAssessmentOffline']['Policy']['Fields'][0].__setitem__('PrivacyClass', 'NonPersonalOperationalDraft'),
            lambda t: t['RiskAssessmentOffline']['Policy']['Fields'][0].__setitem__('ClassificationReference', 'Approved classification'),
            lambda t: t['PermitToWorkOffline']['Policy'].__setitem__('LeaseSeconds', 86400),
            lambda t: t['PermitToWorkOffline']['Policy'].__setitem__('LeaseSeconds', 3600.0),
            lambda t: t['PermitToWorkOffline']['Policy'].__setitem__('RetentionSeconds', 60),
            lambda t: t['PermitToWorkOffline']['Policy'].__setitem__('MaxRecords', 1),
            lambda t: t['PermitToWorkOffline']['Policy'].__setitem__('SourceVersion', 'other'),
            lambda t: t['PermitToWorkOffline']['Policy'].__setitem__('Version', 'PROD-v1'),
            lambda t: t['PermitToWorkOffline']['Policy']['Fields'].pop(),
            lambda t: t['PermitToWorkOffline']['Policy']['Fields'][0].__setitem__('Key', 'readings'),
            lambda t: t.__setitem__('DailyOffline', {}),
            lambda t: t['WorkOrderOffline'].__setitem__('Extra', {}),
        ]
        for mutate in mutations:
            template = deepcopy(self.template); mutate(template)
            with self.assertRaises(RuntimeError): fixture.validate_template(template)

    def test_plan_binds_bundle_run_template_digest_deterministic_distinct_work_orders_and_eight_hour_window(self):
        plan = self.plan
        self.assertEqual(fixture.PLAN_KEYS, set(plan))
        for key in ('runId', 'tenantId', 'vesselId', 'writerActorId', 'reviewerActorId', 'writerRoleId', 'reviewerRoleId'):
            self.assertEqual(self.metadata[key], plan[key])
        self.assertEqual((base.TENANT, base.SHIP), (plan['tenantId'], plan['vesselId']))
        self.assertNotEqual(plan['workOrders']['desktop'], plan['workOrders']['narrow'])
        self.assertEqual(plan, fixture.create_plan(self.metadata, lab.PROJECT, self.template, self.now))
        self.assertEqual(timedelta(hours=8, minutes=1), datetime.fromisoformat(plan['expiresAt']) - datetime.fromisoformat(plan['notBefore']))
        with self.assertRaisesRegex(RuntimeError, 'window_expired'):
            fixture.validate_plan(plan, self.metadata, lab.PROJECT, self.template, self.now + timedelta(hours=9))
        changed = deepcopy(self.template); changed['PermitToWorkOffline']['Policy']['MaxRecords'] = 8
        with self.assertRaisesRegex(RuntimeError, 'template_changed'):
            fixture.validate_plan(plan, self.metadata, lab.PROJECT, changed, self.now)
        for key, value in (('workOrders', {'desktop': plan['workOrders']['desktop'], 'narrow': plan['workOrders']['desktop']}),
                           ('writerActorId', self.metadata['reviewerActorId']), ('extra', True)):
            with self.assertRaises(RuntimeError): fixture.validate_plan({**plan, key: value}, self.metadata, lab.PROJECT, self.template, self.now)
        with self.assertRaises(RuntimeError): fixture.create_plan(self.metadata, lab.PROJECT, self.template, datetime(2026, 12, 13))

    def test_policies_scope_only_the_writer_on_the_fixture_vessel_and_keep_template_values(self):
        actual = self.configure()
        for section in fixture.SECTIONS:
            policy, source = actual[section]['Policy'], self.template[section]['Policy']
            self.assertEqual([{'TenantId': base.TENANT, 'ActorId': self.metadata['writerActorId'], 'VesselId': base.SHIP}], policy['Scopes'])
            self.assertEqual(source['Version'] + '-' + self.metadata['runId'], policy['Version'])
            self.assertLessEqual(len(policy['Version']), 80)
            self.assertEqual((self.plan['notBefore'], self.plan['expiresAt']), (policy['NotBefore'], policy['ExpiresAt']))
            for key in set(source) - {'Version', 'Scopes', 'NotBefore', 'ExpiresAt'}:
                self.assertTrue(foundation.exact(policy[key], source[key]), key)
            self.assertTrue(all(f['PrivacyClass'] == 'RestrictedOperationalDraft' for f in policy['Fields']))
            self.assertTrue(policy['StoragePolicyReference'].startswith('SYNTHETIC-UNAPPROVED'))
        self.assertIs(True, actual['WorkOrderOffline']['Policy']['AllowCompletionRequest'])
        self.assertNotIn('AllowCompletionRequest', actual['PermitToWorkOffline']['Policy'])

    def test_only_listed_permissions_change_and_every_other_section_and_member_is_preserved(self):
        before = digest(self.config)
        actual = self.configure()
        self.assertEqual(before, digest(self.config))
        for old, new in zip(self.config['Authentication']['Oidc']['Memberships'], actual['Authentication']['Oidc']['Memberships']):
            added = [p for p in new['Permissions'] if p not in old['Permissions']]
            if old['ActorId'] == self.metadata['writerActorId']:
                self.assertEqual([p for p in fixture.WRITER_ADDITIONS if p not in old['Permissions']], added)
            elif old['ActorId'] == self.metadata['reviewerActorId']:
                self.assertEqual([p for p in fixture.REVIEWER_ADDITIONS if p not in old['Permissions']], added)
                self.assertIn('workorder.release', new['Permissions'])
            else:
                self.assertTrue(foundation.exact(old, new))
            retained = deepcopy(new); retained['Permissions'] = old['Permissions']
            self.assertTrue(foundation.exact(retained, old))
        writer = self.member(actual, self.metadata['writerActorId'])
        for forbidden in fixture.WRITER_FORBIDDEN: self.assertNotIn(forbidden, writer['Permissions'])
        for key in set(self.config): self.assertTrue(foundation.exact(actual[key], self.config[key]) or key == 'Authentication', key)
        self.assertEqual(set(self.config) | set(fixture.SECTIONS), set(actual))

    def test_exact_repeat_is_read_only_and_require_applied_detects_missing_preparation(self):
        actual = self.configure()
        self.assertTrue(foundation.exact(self.configure(config=actual), actual))
        fixture.require_applied(actual, self.metadata, self.plan, self.template, lab.PROJECT, self.now)
        with self.assertRaisesRegex(RuntimeError, 'explicit_preparation_required'):
            fixture.require_applied(self.config, self.metadata, self.plan, self.template, lab.PROJECT, self.now)
        revoked = deepcopy(actual); self.member(revoked, self.metadata['writerActorId'])['Permissions'].remove('hse.ptw.write')
        with self.assertRaisesRegex(RuntimeError, 'explicit_preparation_required'):
            fixture.require_applied(revoked, self.metadata, self.plan, self.template, lab.PROJECT, self.now)

    def test_conflicting_or_partial_operator_policy_is_preserved_never_overwritten(self):
        applied = self.configure()
        operator = deepcopy(self.config); operator['WorkOrderOffline'] = {'Policy': {'Version': 'operator'}}
        self.rejected_unchanged(operator, 'offline_acceptance_operator_policy_preserved')
        empty = deepcopy(self.config); empty['PermitToWorkOffline'] = {}
        self.rejected_unchanged(empty, 'offline_acceptance_operator_policy_preserved')
        partial = deepcopy(applied); del partial['RiskAssessmentOffline']
        self.rejected_unchanged(partial, 'offline_acceptance_operator_policy_preserved')
        widened = deepcopy(applied); widened['PermitToWorkOffline']['Policy']['Scopes'].append(
            {'TenantId': base.TENANT, 'ActorId': self.metadata['reviewerActorId'], 'VesselId': base.SHIP})
        self.rejected_unchanged(widened, 'offline_acceptance_operator_policy_preserved')
        other_run = fixture.create_plan({**self.metadata, 'runId': str(uuid.uuid4())}, lab.PROJECT, self.template, self.now)
        other = fixture.configure(self.config, {**self.metadata, 'runId': other_run['runId']}, other_run, self.template, lab.PROJECT, self.now)
        self.rejected_unchanged(other, 'offline_acceptance_operator_policy_preserved')

    def test_prerequisites_and_separation_of_duties_fail_closed(self):
        cases = []
        missing = deepcopy(self.config); self.member(missing, self.metadata['writerActorId'])['Permissions'].remove('workorder.write')
        cases.append((missing, 'offline_acceptance_writer_prerequisite_required'))
        releaser = deepcopy(self.config); self.member(releaser, self.metadata['writerActorId'])['Permissions'].append('workorder.release')
        cases.append((releaser, 'offline_acceptance_separation_preserved'))
        executor = deepcopy(self.config); self.member(executor, self.metadata['reviewerActorId'])['Permissions'].append('workorder.execute')
        cases.append((executor, 'offline_acceptance_separation_preserved'))
        no_daily = deepcopy(self.config); no_daily['DailyOffline']['Policies'] = [p for p in no_daily['DailyOffline']['Policies'] if p['Kind'] != 'Deck']
        cases.append((no_daily, 'offline_acceptance_daily_prerequisite_required'))
        foreign_daily = deepcopy(self.config)
        for policy in foreign_daily['DailyOffline']['Policies']:
            for scope in policy['Scopes']: scope['ActorId'] = self.metadata['reviewerActorId']
        cases.append((foreign_daily, 'offline_acceptance_daily_prerequisite_required'))
        read_only = deepcopy(self.config); self.member(read_only, self.metadata['reviewerActorId'])['VesselGrants'] = [{'VesselId': base.SHIP, 'CanEdit': False}]
        cases.append((read_only, None))
        machine = deepcopy(self.config); self.member(machine, self.metadata['reviewerActorId'])['ActorKind'] = 'Service'
        cases.append((machine, None))
        narrowed = deepcopy(self.config); self.member(narrowed, self.metadata['writerActorId'])['TenantWideManage'] = False
        cases.append((narrowed, None))
        duplicated = deepcopy(self.config); self.member(duplicated, self.metadata['writerActorId'])['Permissions'].append('file.read')
        cases.append((duplicated, None))
        provider = deepcopy(self.config); provider['Authentication']['Oidc']['ClientId'] = 'other'
        cases.append((provider, None))
        for config, code in cases:
            self.rejected_unchanged(config, code)

    def test_descriptor_matches_the_typescript_consumer_closed_shape(self):
        value = fixture.descriptor(self.plan)
        self.assertIs(value, fixture.validate_descriptor(self.plan, value))
        consumer = (ROOT/'tests/Poseidon.Browser.Tests/register-specs/offline-acceptance-fixture.ts').read_text(encoding='utf-8')
        self.assertIn("'" + fixture.DESCRIPTOR_SCHEMA + "'", consumer)
        self.assertIn("['runId', 'tenantId', 'vesselId', 'writerActorId']", consumer)
        self.assertIn("exact(value, ['schemaVersion', ...ids, 'workOrders'])", consumer)
        self.assertEqual({'schemaVersion', 'runId', 'tenantId', 'vesselId', 'writerActorId', 'workOrders'}, set(value))
        self.assertEqual(self.plan['workOrders'], value['workOrders'])
        self.assertLess(len(json.dumps(value)), 8192)
        for bad in ({**value, 'extra': 1}, {**value, 'workOrders': {'desktop': value['workOrders']['desktop']}},
                    {**value, 'writerActorId': self.metadata['reviewerActorId']}, {**value, 'schemaVersion': 'v0'},
                    {**value, 'workOrders': {'desktop': value['workOrders']['narrow'], 'narrow': value['workOrders']['desktop']}}):
            with self.assertRaises(RuntimeError): fixture.validate_descriptor(self.plan, bad)


class OfflineAcceptanceDriverTests(unittest.TestCase):
    def test_environment_blocks_ambient_offline_policy_overrides_and_fixture(self):
        ambient = {'PermitToWorkOffline__Policy__Scopes__0__ActorId': 'x', 'RISKASSESSMENTOFFLINE__POLICY__VERSION': 'x',
                   'DOTNET_WorkOrderOffline__Policy__AllowCompletionRequest': 'true',
                   'POSEIDON_BROWSER_OFFLINE_ACCEPTANCE_FIXTURE': 'C:/elsewhere.json', 'UNRELATED_VALUE': 'kept'}
        with patch.object(driver, 'BASE_ENVIRONMENT', return_value=dict(ambient)), \
                patch.object(lab, 'PRIVATE', Path('C:/nonexistent-offline-acceptance-lab')):
            env = driver.environment()
        for key in ambient:
            if key != 'UNRELATED_VALUE': self.assertNotIn(key, env)
        self.assertEqual('kept', env['UNRELATED_VALUE'])

    def test_register_browser_rejects_unknown_manifest_before_any_run(self):
        with patch.dict('os.environ', {'POSEIDON_REGISTER_MANIFEST': 'everything'}, clear=False), \
                patch.object(driver, 'require_foundation_policy_fixtures'), patch.object(lab, 'run') as run:
            with self.assertRaisesRegex(RuntimeError, 'register_manifest_unknown'): driver.register_browser()
            run.assert_not_called()

    def test_offline_manifest_receives_only_the_validated_descriptor(self):
        with patch.dict('os.environ', {'POSEIDON_REGISTER_MANIFEST': 'offline-acceptance'}, clear=False), \
                patch.object(driver, 'require_foundation_policy_fixtures'), \
                patch.object(driver, 'environment', return_value={}), \
                patch.object(driver, 'source_fixture_environment', return_value={k: 'v' for k in range(len(driver.FIXTURE_NAMES))}), \
                patch.object(driver, 'qualified_fixture_environment', return_value={}), \
                patch.object(driver, 'offline_acceptance_environment', return_value={'POSEIDON_BROWSER_OFFLINE_ACCEPTANCE_FIXTURE': 'fixture'}) as offline, \
                patch.object(Path, 'is_symlink', return_value=False), patch.object(Path, 'is_file', return_value=True), \
                patch.object(Path, 'stat', return_value=type('S', (), {'st_size': 10, 'st_mode': 0o100600})()), \
                patch.object(lab, 'run') as run:
            driver.register_browser()
        offline.assert_called_once_with()
        self.assertEqual('fixture', run.call_args.kwargs['env']['POSEIDON_BROWSER_OFFLINE_ACCEPTANCE_FIXTURE'])
        with patch.dict('os.environ', {'POSEIDON_REGISTER_MANIFEST': 'register'}, clear=False), \
                patch.object(driver, 'require_foundation_policy_fixtures'), \
                patch.object(driver, 'environment', return_value={}), \
                patch.object(driver, 'source_fixture_environment', return_value={k: 'v' for k in range(len(driver.FIXTURE_NAMES))}), \
                patch.object(driver, 'qualified_fixture_environment', return_value={}), \
                patch.object(driver, 'offline_acceptance_environment') as offline, \
                patch.object(Path, 'is_symlink', return_value=False), patch.object(Path, 'is_file', return_value=True), \
                patch.object(Path, 'stat', return_value=type('S', (), {'st_size': 10, 'st_mode': 0o100600})()), \
                patch.object(lab, 'run') as run:
            driver.register_browser()
        offline.assert_not_called()
        self.assertNotIn('POSEIDON_BROWSER_OFFLINE_ACCEPTANCE_FIXTURE', run.call_args.kwargs['env'])

    def test_work_order_producer_requires_applied_policies_and_an_owned_running_host(self):
        with patch.object(driver, 'require_offline_acceptance_policies'), patch.object(lab, 'owned_process', return_value=False), \
                patch.object(lab, 'run') as run:
            with self.assertRaisesRegex(RuntimeError, 'owned_running_host_required'): driver.prepare_offline_acceptance_work_orders()
            run.assert_not_called()
        with patch.object(driver, 'require_offline_acceptance_policies', side_effect=RuntimeError('offline_acceptance_explicit_preparation_required')), \
                patch.object(lab, 'owned_process', return_value=True), patch.object(lab, 'run') as run:
            with self.assertRaisesRegex(RuntimeError, 'explicit_preparation_required'): driver.prepare_offline_acceptance_work_orders()
            run.assert_not_called()


if __name__ == '__main__':
    unittest.main()
