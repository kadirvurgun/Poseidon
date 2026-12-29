"""Multi-runner API integration gate: part split, part execution and evidence merge.

Native runner output is mocked; the REAL partition, gate, merge and coverage evaluator run
over explicit synthetic temp captures (never production evidence)."""
from collections import Counter
import json
from pathlib import Path
import random
import shutil
import subprocess
import unittest
from unittest.mock import patch
import uuid

import api_gate_merge as merge
import api_test_gate as gate
import critical_write_coverage as coverage
import show_api_gate_evidence as show
from test_critical_write_coverage import CoverageFixture

FULL = ['Poseidon.Api.Tests.Cases.Theory', 'Poseidon.Api.Tests.Cases.Theory', 'Poseidon.Api.Tests.Cases.Theory',
        'Poseidon.Api.Tests.Cases.A', 'Poseidon.Api.Tests.Cases.B', 'Poseidon.Api.Tests.Cases.C',
        'Poseidon.Api.Tests.Cases.D', 'Poseidon.Api.Tests.Other.E', 'Poseidon.Api.Tests.Other.F']


def listed(names):
    return ('\n'.join(names) + '\n').encode()


def summary(count):
    return f'total: {count}\nfailed: 0\nsucceeded: {count}\nskipped: 0\n'.encode()


def filtered(args):
    """The cases a native method filter selects: each named method with its full theory multiplicity."""
    if '--filter-method' not in args:
        return None
    methods = args[args.index('--filter-method') + 1:]
    methods = set(methods[:next((i for i, name in enumerate(methods) if name.startswith('--')), len(methods))])
    return [name for name in FULL if name in methods]


class PartPartitionTests(unittest.TestCase):
    def test_part_split_is_deterministic_disjoint_complete_and_input_order_independent(self):
        names = [f'Poseidon.Api.Tests.Cases.M{i}' for i in range(200)] + ['Poseidon.Api.Tests.Cases.Theory'] * 7
        for parts in (2, 3, 4):
            with self.subTest(parts=parts):
                groups = gate.part_methods(names, parts)
                self.assertEqual(parts, len(groups))
                shuffled = list(names); random.Random(parts).shuffle(shuffled)
                self.assertEqual(groups, gate.part_methods(shuffled, parts))
                self.assertTrue(gate.valid_partition(names, groups, groups))
                self.assertEqual(Counter(names), sum(groups, Counter()))
                seen = set()
                for group in groups:
                    self.assertFalse(seen & set(group)); seen |= set(group)
                # A theory keeps its whole multiplicity in exactly one part.
                self.assertEqual(1, sum(1 for group in groups if 'Poseidon.Api.Tests.Cases.Theory' in group))
                totals = [group.total() for group in groups]
                self.assertLessEqual(max(totals) - min(totals), 7)

    def test_discovered_digest_is_multiset_and_order_independent(self):
        self.assertEqual(gate.discovered_sha256(FULL), gate.discovered_sha256(list(reversed(FULL))))
        self.assertNotEqual(gate.discovered_sha256(FULL), gate.discovered_sha256(FULL[1:]))

    def test_fewer_methods_than_parts_cannot_produce_an_empty_part(self):
        with self.assertRaises(ValueError):
            gate.part_methods(['Poseidon.Api.Tests.Cases.A'], 2)

    def test_invalid_part_configuration_cannot_launch(self):
        with patch.object(gate, 'capture') as capture:
            for kwargs in ({'part': 0}, {'parts': 2}, {'part': 2, 'parts': 2}, {'part': -1, 'parts': 2},
                           {'part': True, 'parts': 2}, {'part': 0, 'parts': 5}, {'part': 0, 'parts': 1}):
                with self.subTest(kwargs=kwargs), self.assertRaises(ValueError):
                    gate.run('integration', **kwargs)
            for scope in ('unit', 'all'):
                with self.assertRaises(ValueError):
                    gate.run(scope, part=0, parts=2)
            capture.assert_not_called()


class MergeFixture:
    """Two real gate part runs with separate capture directories laid out like downloaded artifacts."""

    def __init__(self, case, parts=2, captures=None, outputs=None):
        self.case = case
        self.coverage = CoverageFixture()
        case.addCleanup(self.coverage.close)
        self.root = self.coverage.root
        contract = self.root / 'contracts/security/s1-current-scope.v1.json'
        contract.parent.mkdir(parents=True)
        contract.write_bytes(self.coverage.contract.read_bytes())
        self.parts_root = self.root / 'parts'
        self.parts = parts
        captures = captures or [['SyntheticCreate'], ['SyntheticRenew', 'SyntheticRevoke']] + [[]] * (parts - 2)
        self.results = [self.run_part(index, captures[index], (outputs or {}).get(index)) for index in range(parts)]

    def run_part(self, index, operations, output=None):
        run_id = uuid.uuid4().hex
        artifact = self.parts_root / f'api-gate-part-{index}'
        directory = artifact / ('critical-write-' + run_id); directory.mkdir(parents=True)
        run = coverage.CoverageRun(directory, self.coverage.contract, self.coverage.run.contract_sha256, run_id,
                                   'a' * 40, 'b' * 40, 'integration', self.root)
        if operations:
            self.capture(directory, run_id, operations)
        executed = []

        def capture(args, root, timeout, env=None):
            methods = filtered(args)
            if '--list-tests' in args:
                return subprocess.CompletedProcess([], 0, listed(FULL if methods is None else methods))
            self.case.assertIsNotNone(methods)  # a part never runs the unfiltered scope
            executed.extend(methods)
            if output is not None:
                result = output(env) if callable(output) else output
                if isinstance(result, Exception): raise result
                return result
            return subprocess.CompletedProcess([], 0, summary(len(methods)))
        with patch.object(gate, 'root_tool', return_value='dotnet'), \
                patch.object(gate.critical_write_coverage, 'prepare', return_value=run), \
                patch.object(gate.critical_write_coverage, 'evaluate') as evaluate, \
                patch.object(gate.critical_write_coverage, 'verify_target'), \
                patch.object(gate, 'capture', side_effect=capture):
            code, evidence = gate.run('integration', shards=2, part=index, parts=self.parts)
        evaluate.assert_not_called()
        self.write(index, evidence)
        return code, evidence, executed

    def capture(self, directory, run_id, operations, violations=()):
        report = self.coverage.report(operations)
        report.update(runId=run_id, violations=list(violations))
        if violations:
            for item in report['observations']:
                item['validRows'] = item['validSuccessfulHttpRows'] = 0
        path = directory / (report['instanceId'] + '.json')
        path.write_bytes((json.dumps(report, indent=2) + '\n').encode())
        return path

    def path(self, index):
        return self.parts_root / f'api-gate-part-{index}' / f'integration-part{index}.json'

    def read(self, index):
        return json.loads(self.path(index).read_text(encoding='utf-8'))

    def write(self, index, evidence):
        self.path(index).parent.mkdir(parents=True, exist_ok=True)
        self.path(index).write_text(json.dumps(evidence, indent=2) + '\n', encoding='utf-8')

    def edit(self, index, change):
        evidence = self.read(index); change(evidence); self.write(index, evidence)

    def merge(self, expected_parts=None):
        with patch.object(coverage, 'verify_target'):
            return merge.merge(self.parts_root, root=self.root, expected_parts=expected_parts)


class ApiGateMergeTests(unittest.TestCase):
    def assert_fails(self, result, status, cause=None):
        code, evidence = result
        self.assertEqual(2, code); self.assertEqual(2, evidence['exit_code'])
        self.assertEqual(status, evidence['status'])
        if cause: self.assertIn(cause, evidence['merge_errors'])
        return evidence

    def test_each_part_runs_only_its_deterministic_share_and_pins_its_captures(self):
        fixture = MergeFixture(self)
        expected = gate.part_methods(FULL, 2)
        for index, (code, evidence, executed) in enumerate(fixture.results):
            self.assertEqual(0, code); self.assertEqual(gate.PART_PASS, evidence['status'])
            self.assertEqual(Counter(executed), expected[index])
            self.assertEqual(sorted(expected[index].elements()), evidence['assigned_methods'])
            self.assertEqual(sorted(FULL), evidence['discovered_methods'])
            self.assertEqual(gate.discovered_sha256(FULL), evidence['discovered_sha256'])
            self.assertEqual({'index': index, 'count': 2}, evidence['part'])
            self.assertEqual('EXACT_DISJOINT_COMPLETE_MULTISET', evidence['partition']['status'])
            capture = evidence['critical_write_capture']
            self.assertEqual('critical-write-' + capture['run_id'], capture['directory'])
            self.assertEqual(1, len(capture['capture_report_hashes']))
            self.assertNotIn('critical_write_coverage', evidence)

    def test_part_with_one_shard_still_runs_only_its_method_filter(self):
        fixture = MergeFixture(self)
        run = coverage.CoverageRun(fixture.root / 'one', fixture.coverage.contract, fixture.coverage.run.contract_sha256,
                                   uuid.uuid4().hex, 'a' * 40, 'b' * 40, 'integration', fixture.root)
        run.directory.mkdir()
        calls = []
        def capture(args, root, timeout, env=None):
            calls.append(args)
            methods = filtered(args)
            if '--list-tests' in args:
                return subprocess.CompletedProcess([], 0, listed(FULL if methods is None else methods))
            return subprocess.CompletedProcess([], 0, summary(len(methods)))
        with patch.object(gate, 'root_tool', return_value='dotnet'), \
                patch.object(gate.critical_write_coverage, 'prepare', return_value=run), \
                patch.object(gate.critical_write_coverage, 'verify_target'), \
                patch.object(gate, 'capture', side_effect=capture):
            code, evidence = gate.run('integration', shards=1, part=1, parts=2)
        self.assertEqual(0, code)
        executions = [args for args in calls if '--list-tests' not in args]
        self.assertEqual(1, len(executions))
        self.assertEqual(gate.part_methods(FULL, 2)[1], Counter(filtered(executions[0])))
        self.assertEqual([], evidence['critical_write_capture']['capture_report_hashes'])

    def test_complete_parts_merge_into_the_single_runner_pass_contract(self):
        code, evidence = MergeFixture(self).merge(expected_parts=2)
        self.assertEqual(0, code, evidence)
        self.assertEqual('PASS_EXACT_DISCOVERED_SCOPE', evidence['status'])
        self.assertEqual(0, evidence['exit_code']); self.assertEqual('integration', evidence['scope'])
        self.assertEqual({'total': [9], 'failed': [0], 'succeeded': [9], 'skipped': [0]}, evidence['count_observations'])
        self.assertEqual('EXACT_DISJOINT_COMPLETE_MULTISET', evidence['partition']['status'])
        self.assertEqual(9, sum(evidence['partition']['cases']))
        result = evidence['critical_write_coverage']
        self.assertEqual('PASS_ACTUAL_CURRENT_CRITICAL_SCOPE', result['status'])
        self.assertEqual(2, len(result['run_ids'])); self.assertEqual(3, result['observed_operations'])
        self.assertNotIn('discovered_methods', json.dumps(evidence['parts']))

    def test_coverage_satisfied_only_by_the_union_is_not_satisfied_by_any_single_part(self):
        fixture = MergeFixture(self)
        for index in range(2):
            capture = fixture.read(index)['critical_write_capture']
            run = coverage.CoverageRun((fixture.parts_root / f'api-gate-part-{index}' / capture['directory']).absolute(),
                fixture.root / 'contracts/security/s1-current-scope.v1.json', capture['contract_sha256'], capture['run_id'],
                'a' * 40, 'b' * 40, 'integration', fixture.root)
            with patch.object(coverage, 'verify_target'):
                single = coverage.evaluate(run, True)
            self.assertIn('CRITICAL_OPERATIONS_UNOBSERVED', single['errors'])
        self.assertEqual(0, fixture.merge()[0])

    def test_union_that_misses_an_operation_fails_with_the_missing_cause(self):
        fixture = MergeFixture(self, captures=[['SyntheticCreate'], ['SyntheticRenew']])
        evidence = self.assert_fails(fixture.merge(), 'CRITICAL_WRITE_COVERAGE_FAILED_OR_UNPROVEN')
        self.assertEqual(['SyntheticRevoke'], evidence['critical_write_coverage']['missing_operation_ids'])
        self.assertIn('CRITICAL_OPERATIONS_UNOBSERVED', evidence['critical_write_coverage']['errors'])

    def test_audit_field_violation_in_one_part_fails_the_union(self):
        fixture = MergeFixture(self)
        capture = fixture.read(1)['critical_write_capture']
        directory = fixture.parts_root / 'api-gate-part-1' / capture['directory']
        fixture.capture(directory, capture['run_id'], ['SyntheticCreate'], violations=['AUDIT_ACTOR_INVALID'])
        # Re-pin the manifest as the part itself would have.
        run = coverage.CoverageRun(directory.absolute(), Path('x'), '0' * 64, capture['run_id'], 'a' * 40, 'b' * 40, 'integration', fixture.root)
        fixture.edit(1, lambda e: e['critical_write_capture'].update(capture_report_hashes=coverage.capture_manifest(run)))
        evidence = self.assert_fails(fixture.merge(), 'CRITICAL_WRITE_COVERAGE_FAILED_OR_UNPROVEN')
        self.assertIn('AUDIT_CONTEXT_OR_BEFORE_AFTER_INVALID', evidence['critical_write_coverage']['errors'])
        self.assertEqual(['AUDIT_ACTOR_INVALID'], evidence['critical_write_coverage']['violations'])

    def test_missing_part_fails(self):
        fixture = MergeFixture(self)
        fixture.path(1).unlink()
        self.assert_fails(fixture.merge(), 'PART_MERGE_FAILED', 'MISSING_PART_EVIDENCE')
        self.assert_fails(fixture.merge(expected_parts=2), 'PART_MERGE_FAILED', 'MISSING_PART_EVIDENCE')

    def test_no_part_or_fewer_parts_than_expected_fails(self):
        fixture = MergeFixture(self)
        self.assert_fails(fixture.merge(expected_parts=3), 'PART_MERGE_FAILED', 'PART_COUNT_MISMATCH')
        shutil.rmtree(fixture.parts_root)
        self.assert_fails(fixture.merge(), 'PART_MERGE_FAILED', 'PART_EVIDENCE_ROOT_MISSING')
        fixture.parts_root.mkdir()
        self.assert_fails(fixture.merge(), 'PART_MERGE_FAILED', 'PART_COUNT_MISMATCH')

    def test_duplicated_part_evidence_fails(self):
        fixture = MergeFixture(self)
        copy = fixture.parts_root / 'api-gate-part-copy'; copy.mkdir()
        shutil.copy(fixture.path(0), copy / 'integration-part0.json')
        self.assert_fails(fixture.merge(), 'PART_MERGE_FAILED', 'DUPLICATE_PART_EVIDENCE')

    def test_duplicated_or_moved_method_fails_the_partition(self):
        fixture = MergeFixture(self)
        other = fixture.read(0)['assigned_methods'][0]
        fixture.edit(1, lambda e: e.update(assigned_methods=sorted(e['assigned_methods'] + [other])))
        self.assert_fails(fixture.merge(), 'PART_MERGE_FAILED', 'PART_PARTITION_MISMATCH')

    def test_swapped_or_dropped_assignment_fails_the_deterministic_split(self):
        for change in ('swap', 'drop'):
            with self.subTest(change=change):
                fixture = MergeFixture(self)
                first, second = fixture.read(0), fixture.read(1)
                if change == 'swap':
                    first['assigned_methods'], second['assigned_methods'] = second['assigned_methods'], first['assigned_methods']
                else:
                    second['assigned_methods'] = second['assigned_methods'][1:]
                fixture.write(0, first); fixture.write(1, second)
                self.assert_fails(fixture.merge(), 'PART_MERGE_FAILED', 'PART_PARTITION_MISMATCH')

    def test_different_discovered_set_fails(self):
        fixture = MergeFixture(self)
        def other_scope(e):
            e['discovered_methods'] = sorted(e['discovered_methods'] + ['Poseidon.Api.Tests.Cases.Extra'])
            e['discovered_sha256'] = gate.discovered_sha256(e['discovered_methods'])
            e['discovery']['cases'] += 1
        fixture.edit(1, other_scope)
        self.assert_fails(fixture.merge(), 'PART_MERGE_FAILED', 'DISCOVERED_SCOPE_MISMATCH')

    def test_discovered_digest_that_does_not_match_its_list_fails(self):
        fixture = MergeFixture(self)
        fixture.edit(0, lambda e: e.update(discovered_sha256='0' * 64))
        self.assert_fails(fixture.merge(), 'PART_MERGE_FAILED', 'PART_DISCOVERED_SCOPE_INVALID')

    def test_failed_part_fails_and_keeps_its_diagnostics(self):
        failed = subprocess.CompletedProcess([], 1, b'failed Poseidon.Api.Tests.Cases.A (1s)\n'
                                             b'total: 1\nfailed: 1\nsucceeded: 0\nskipped: 0\n')
        fixture = MergeFixture(self, outputs={1: failed})
        self.assertNotEqual(0, fixture.results[1][0])
        evidence = self.assert_fails(fixture.merge(), 'PART_FAILED_OR_UNPROVEN', 'PART_FAILED_OR_INTERRUPTED')
        self.assertNotIn('critical_write_coverage', evidence)
        text = '\n'.join(show.render(evidence))
        self.assertIn('part 1', text)

    def test_interrupted_part_fails_and_surfaces_shard_status_and_markers(self):
        hung = sorted(gate.part_methods(FULL, 2)[1])[0]
        def timeout(env):
            with open(env[gate.MARKER_VARIABLE], 'w', encoding='utf-8') as markers:
                markers.write(f'S\t{hung}\n')
            return subprocess.TimeoutExpired('dotnet', 1, output=b'private-parameter')
        fixture = MergeFixture(self, outputs={1: timeout})
        evidence = self.assert_fails(fixture.merge(), 'INTERRUPTED_DEADLINE', 'PART_FAILED_OR_INTERRUPTED')
        part = evidence['parts'][1]
        self.assertEqual('INTERRUPTED_DEADLINE', part['status'])
        self.assertIn('elapsed_seconds', part['shards'][0])
        text = '\n'.join(show.render(evidence))
        self.assertIn('shard 0: INTERRUPTED_DEADLINE', text)
        self.assertRegex(text, r'started, never finished \(shard [01]\): `' + hung.replace('.', r'\.') + '`')
        self.assertNotIn('private-parameter', json.dumps(evidence))

    def test_changed_lost_or_added_capture_fails_the_manifest(self):
        for change in ('remove', 'add', 'alter'):
            with self.subTest(change=change):
                fixture = MergeFixture(self)
                capture = fixture.read(1)['critical_write_capture']
                directory = fixture.parts_root / 'api-gate-part-1' / capture['directory']
                path = next(directory.iterdir())
                if change == 'remove': path.unlink()
                elif change == 'add': fixture.capture(directory, capture['run_id'], ['SyntheticCreate'])
                else: path.write_bytes(path.read_bytes() + b' ')
                self.assert_fails(fixture.merge(), 'CRITICAL_WRITE_COVERAGE_FAILED_OR_UNPROVEN', 'PART_CAPTURE_MANIFEST_MISMATCH')

    def test_parts_bound_to_different_targets_fail(self):
        fixture = MergeFixture(self)
        fixture.edit(1, lambda e: e['critical_write_capture'].update(target={'commit': 'c' * 40, 'tree': 'b' * 40}))
        self.assert_fails(fixture.merge(), 'CRITICAL_WRITE_COVERAGE_FAILED_OR_UNPROVEN', 'PART_TARGET_OR_CONTRACT_MISMATCH')

    def test_part_with_wrong_index_or_scope_binding_fails(self):
        fixture = MergeFixture(self)
        fixture.edit(1, lambda e: e.update(part={'index': 0, 'count': 2}))
        self.assert_fails(fixture.merge(), 'PART_MERGE_FAILED', 'PART_EVIDENCE_BINDING_INVALID')

    def test_main_writes_the_merged_integration_evidence(self):
        fixture = MergeFixture(self)
        out = fixture.root / 'repo'
        original = merge.merge
        def bound(parts_root, expected_parts=None):
            return original(parts_root, root=fixture.root, expected_parts=expected_parts)
        with patch.object(gate, 'ROOT', out), patch.object(coverage, 'verify_target'), \
                patch.object(merge, 'merge', side_effect=bound):
            code = merge.main(['--parts-root', str(fixture.parts_root), '--parts', '2'])
        self.assertEqual(0, code)
        written = json.loads((out / '.runtime/api-gate/integration.json').read_text(encoding='utf-8'))
        self.assertEqual('PASS_EXACT_DISCOVERED_SCOPE', written['status'])


class WorkflowWiringTests(unittest.TestCase):
    workflow = (gate.ROOT / '.github/workflows/backend-foundation.yml').read_text(encoding='utf-8')

    def job(self, name, following):
        return self.workflow.split(f'\n  {name}:\n', 1)[1].split(f'\n  {following}:\n', 1)[0]

    def test_each_part_runs_owned_s3_and_clamav_and_uploads_its_evidence(self):
        part = self.job('api-gate-part', 'persistence-and-security')
        self.assertIn('part: [0, 1, 2, 3]', part)
        self.assertIn('fail-fast: false', part)
        for step in ('docker build --iidfile .runtime/s3-gate-image-id', 'python3 scripts/clamd_gate.py start',
                     'python3 scripts/clamd_gate.py stop', 'POSEIDON_API_GATE_SHARDS: 5',
                     'python3 scripts/s3_gate.py --image "$(cat .runtime/s3-gate-image-id)" --child-timeout 4380 -- '
                     'python3 scripts/api_test_gate.py --scope integration --part ${{ matrix.part }} --parts ${{ strategy.job-total }}',
                     'name: api-gate-part-${{ matrix.part }}', '.runtime/api-gate/critical-write-*/*.json',
                     'python3 scripts/show_api_gate_evidence.py'):
            self.assertIn(step, part)
        self.assertLess(part.index('clamd_gate.py start'), part.index('scripts/s3_gate.py'))
        self.assertNotIn('continue-on-error', part)

    def test_required_job_merges_every_part_and_keeps_its_own_gates(self):
        backend = self.job('persistence-and-security', 'frontend-and-browser')
        parts = self.job('api-gate-part', 'persistence-and-security')
        matrix = parts.split('part: [', 1)[1].split(']', 1)[0].split(',')
        self.assertIn(f'python3 scripts/api_gate_merge.py --parts-root .runtime/api-gate-parts --parts {len(matrix)}', backend)
        self.assertIn('test "${{ needs.api-gate-part.result }}" = success', backend)
        self.assertIn('pattern: api-gate-part-*', backend)
        self.assertIn('--filter-trait "Category=Integration"', backend)
        self.assertIn('python3 scripts/api_test_gate.py --scope unit', backend)
        self.assertLess(backend.index('download-artifact'), backend.index('api_gate_merge.py'))
        self.assertNotIn('continue-on-error', backend)
        self.assertNotIn('api_test_gate.py --scope integration', backend)
        # Required checks on main stay exactly these job names.
        for name in ('  persistence-and-security:\n', '  frontend-and-browser:\n', '  windows-automation:\n'):
            self.assertIn(name, self.workflow)
        self.assertIn("cancel-in-progress: true", self.workflow)


if __name__ == '__main__':
    unittest.main()
