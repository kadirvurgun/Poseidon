"""Merge the evidence of a multi-runner API integration gate into one verdict.

Each runner (`api_test_gate.py --scope integration --part i --parts n`) discovers the
full integration method set, executes only its deterministic part and records value-free
evidence plus the manifest of the critical-write captures it wrote. This merge passes
only when every part ran the same discovered set, the parts are exactly the deterministic,
disjoint and complete split of it, every part passed, and critical write coverage holds
over the union of the transported captures (same audit field checks as one run).

The merged evidence is written as `.runtime/api-gate/integration.json` with the same
status/exit semantics as a single-runner gate, so existing consumers stay valid.
"""
import argparse
from collections import Counter
from datetime import datetime, timezone
import json
import re
import sys
from pathlib import Path

import api_test_gate as gate
import critical_write_coverage as coverage

PART_FILE = re.compile(r'integration-part([0-9])\.json\Z')
CAPTURE_DIRECTORY = re.compile(r'critical-write-([0-9a-f]{32})\Z')
MAX_PART_BYTES = 16 * 1024 * 1024
# Value-free per-part diagnostics carried into the merged evidence for the summary.
PART_KEYS = ('part', 'status', 'exit_code', 'interrupted_stage', 'elapsed_seconds', 'count_observations',
             'failed_static_test_names', 'failure_source_locations', 'failure_assertion_values',
             'deadline_diagnostics', 'test_markers', 'shards', 'partition', 'discovery',
             'discovered_sha256', 'critical_write_coverage')


def load_parts(parts_root):
    """{index: (directory, evidence)}; fixed error codes only, never file content."""
    found, errors = {}, []
    root = Path(parts_root)
    if not root.is_dir():
        return found, ['PART_EVIDENCE_ROOT_MISSING']
    for path in sorted(root.rglob('integration-part*.json')):
        match = PART_FILE.fullmatch(path.name)
        if not match:
            errors.append('UNEXPECTED_PART_EVIDENCE_FILE')
            continue
        index = int(match[1])
        try:
            if path.is_symlink() or not path.is_file() or path.stat().st_size > MAX_PART_BYTES:
                raise ValueError
            data = json.loads(path.read_text(encoding='utf-8'), object_pairs_hook=coverage._no_duplicate_keys)
            if not isinstance(data, dict):
                raise ValueError
        except (OSError, ValueError, coverage.CoverageInputError):
            errors.append('PART_EVIDENCE_UNREADABLE')
            continue
        if index in found:
            errors.append('DUPLICATE_PART_EVIDENCE')
            continue
        found[index] = (path.parent, data)
    return found, errors


def _strict_counts(counts, cases):
    return counts == {'total': [cases], 'failed': [0], 'succeeded': [cases], 'skipped': [0]}


def _manifest_matches(directory, manifest):
    """The transported capture directory holds exactly the files the part recorded."""
    if not isinstance(manifest, list) or any(not isinstance(item, dict) or set(item) != {'file', 'sha256'} for item in manifest):
        return False
    if not manifest:
        return not directory.exists() or not any(directory.iterdir())
    run = coverage.CoverageRun(directory.absolute(), Path('unused'), '0' * 64, '0' * 32, '0' * 40, '0' * 40, 'integration', directory)
    try:
        actual = coverage.capture_manifest(run)
    except (OSError, coverage.CoverageInputError):
        return False
    return actual == sorted(manifest, key=lambda item: item['file'])


def merge(parts_root, root=gate.ROOT, expected_parts=None):
    root = Path(root).absolute()
    evidence = {'scope': 'integration', 'status': 'FAILED_OR_UNPROVEN', 'raw_output_persisted': False,
                'mode': 'MERGED_RUNNER_PARTS', 'started_at': datetime.now(timezone.utc).isoformat(),
                'merge_errors': [], 'parts': []}
    errors = evidence['merge_errors']

    def fail(status, code=2):
        evidence['status'] = status
        evidence['exit_code'] = code
        evidence['finished_at'] = datetime.now(timezone.utc).isoformat()
        return code, evidence

    found, load_errors = load_parts(parts_root)
    errors.extend(load_errors)
    for index in sorted(found):
        directory, data = found[index]
        evidence['parts'].append({'index': index, **{key: data[key] for key in PART_KEYS if key in data}})
    counts = {data.get('part', {}).get('count') if isinstance(data.get('part'), dict) else None for _, data in found.values()}
    count = expected_parts if expected_parts is not None else (next(iter(counts)) if len(counts) == 1 else None)
    if type(count) is not int or not 2 <= count <= gate.MAX_PARTS or counts != {count}:
        errors.append('PART_COUNT_MISMATCH')
    elif set(found) != set(range(count)):
        errors.append('MISSING_PART_EVIDENCE' if set(found) < set(range(count)) else 'UNEXPECTED_PART_INDEX')
    for index, (_, data) in found.items():
        if data.get('scope') != 'integration' or data.get('raw_output_persisted') is not False or not isinstance(data.get('part'), dict) or data['part'].get('index') != index:
            errors.append('PART_EVIDENCE_BINDING_INVALID')
    evidence['part_count'] = count if type(count) is int else None
    if errors:
        return fail('PART_MERGE_FAILED')

    statuses = [found[i][1].get('status') for i in range(count)]
    if any(status != gate.PART_PASS or found[i][1].get('exit_code') != 0 for i, status in enumerate(statuses)):
        errors.append('PART_FAILED_OR_INTERRUPTED')
        return fail('INTERRUPTED_DEADLINE' if 'INTERRUPTED_DEADLINE' in statuses else 'PART_FAILED_OR_UNPROVEN')

    # Same discovered set everywhere: the recorded digest must match the recorded list.
    discovered_lists = []
    for i in range(count):
        data = found[i][1]
        listed = data.get('discovered_methods')
        if (not isinstance(listed, list) or not listed or any(not isinstance(name, str) for name in listed)
                or gate.discovered_sha256(listed) != data.get('discovered_sha256')
                or not isinstance(data.get('discovery'), dict) or data['discovery'].get('exit_code') != 0
                or data['discovery'].get('cases') != len(listed)):
            errors.append('PART_DISCOVERED_SCOPE_INVALID')
            return fail('PART_MERGE_FAILED')
        discovered_lists.append(listed)
    if len({found[i][1]['discovered_sha256'] for i in range(count)}) != 1:
        errors.append('DISCOVERED_SCOPE_MISMATCH')
        return fail('PART_MERGE_FAILED')
    discovered = discovered_lists[0]
    evidence['discovered_sha256'] = found[0][1]['discovered_sha256']

    # The parts are exactly the deterministic, disjoint and complete split of that set.
    try:
        expected = gate.part_methods(discovered, count)
    except ValueError:
        errors.append('PART_PARTITION_MISMATCH')
        return fail('PART_MERGE_FAILED')
    actual = []
    for i in range(count):
        assigned = found[i][1].get('assigned_methods')
        if not isinstance(assigned, list) or any(not isinstance(name, str) for name in assigned):
            errors.append('PART_PARTITION_MISMATCH')
            return fail('PART_MERGE_FAILED')
        actual.append(Counter(assigned))
    if not gate.valid_partition(discovered, expected, actual):
        errors.append('PART_PARTITION_MISMATCH')
        return fail('PART_MERGE_FAILED')
    for i in range(count):
        if not _strict_counts(found[i][1].get('count_observations'), actual[i].total()):
            errors.append('PART_COUNTS_NOT_EXACT')
            return fail('PART_MERGE_FAILED')
    evidence['partition'] = {'status': 'EXACT_DISJOINT_COMPLETE_MULTISET', 'parts': count,
                             'cases': [group.total() for group in actual], 'methods': [len(group) for group in actual]}
    evidence['discovery'] = {'exit_code': 0, 'cases': len(discovered)}
    evidence['count_observations'] = {'total': [len(discovered)], 'failed': [0], 'succeeded': [len(discovered)], 'skipped': [0]}

    # Critical write coverage over the union of every part's transported captures.
    runs, bindings = [], set()
    for i in range(count):
        directory, data = found[i]
        capture = data.get('critical_write_capture')
        if not isinstance(capture, dict) or not isinstance(capture.get('target'), dict):
            errors.append('PART_CAPTURE_BINDING_INVALID')
            return fail('CRITICAL_WRITE_COVERAGE_FAILED_OR_UNPROVEN')
        name = capture.get('directory')
        match = CAPTURE_DIRECTORY.fullmatch(name) if isinstance(name, str) else None
        if not match or match[1] != capture.get('run_id') or capture.get('scope') != 'integration':
            errors.append('PART_CAPTURE_BINDING_INVALID')
            return fail('CRITICAL_WRITE_COVERAGE_FAILED_OR_UNPROVEN')
        bindings.add((capture.get('contract_sha256'), json.dumps(capture['target'], sort_keys=True)))
        if not _manifest_matches(directory / name, capture.get('capture_report_hashes')):
            errors.append('PART_CAPTURE_MANIFEST_MISMATCH')
            return fail('CRITICAL_WRITE_COVERAGE_FAILED_OR_UNPROVEN')
        if capture['capture_report_hashes']:
            runs.append(coverage.CoverageRun((directory / name).absolute(), root / 'contracts/security/s1-current-scope.v1.json',
                capture.get('contract_sha256'), capture['run_id'], capture['target'].get('commit'),
                capture['target'].get('tree'), 'integration', root))
    if len(bindings) != 1:
        errors.append('PART_TARGET_OR_CONTRACT_MISMATCH')
        return fail('CRITICAL_WRITE_COVERAGE_FAILED_OR_UNPROVEN')
    if not runs:
        errors.append('MISSING_OR_EXCESSIVE_CAPTURE_REPORTS')
        return fail('CRITICAL_WRITE_COVERAGE_FAILED_OR_UNPROVEN')
    evidence['critical_write_coverage'] = coverage.evaluate_union(runs, native_scope_passed=True)
    if evidence['critical_write_coverage']['status'] != 'PASS_ACTUAL_CURRENT_CRITICAL_SCOPE':
        return fail('CRITICAL_WRITE_COVERAGE_FAILED_OR_UNPROVEN')
    evidence['status'] = 'PASS_EXACT_DISCOVERED_SCOPE'
    evidence['exit_code'] = 0
    evidence['finished_at'] = datetime.now(timezone.utc).isoformat()
    return 0, evidence


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--parts-root', type=Path, required=True, help='directory holding every downloaded part artifact')
    parser.add_argument('--parts', type=int, choices=range(2, gate.MAX_PARTS + 1), default=None,
                        help='expected part count; defaults to the count every part recorded')
    args = parser.parse_args(argv)
    code, evidence = merge(args.parts_root, expected_parts=args.parts)
    directory = gate.ROOT / '.runtime/api-gate'
    directory.mkdir(parents=True, exist_ok=True)
    (directory / 'integration.json').write_text(json.dumps(evidence, indent=2) + '\n', encoding='utf-8')
    print(json.dumps({key: evidence.get(key) for key in ('scope', 'status', 'exit_code', 'part_count', 'merge_errors')}))
    return code


if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except SystemExit:
        raise
    except Exception:
        print(json.dumps({'status': 'GATE_SETUP_OR_EVIDENCE_FAILURE', 'raw_output_persisted': False}))
        sys.exit(2)
