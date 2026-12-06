"""Run the real API test project; retain only closed, value-free test evidence.

Owned provider environment comes from s3_gate/clamd_gate. Never substitute a
provider or suppress a test when it is missing. Raw runner/SDK output stays in
memory because failed HTTP calls can include authentication and personal data.
"""
import argparse
from collections import Counter
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone
from http import HTTPStatus
import hashlib
import json
import os
import re
import subprocess
import time

import critical_write_coverage

from oidc_lab import ROOT, root_tool
from codex_accounts import Workers
from posix_owned_tree import native_group_options


def capture(args, root, timeout, env=None):
    # Keep the live parent until its owned process tree is stopped. run(timeout)
    # can kill only dotnet and leave its test executable alive on Windows.
    groups = {'creationflags': subprocess.CREATE_NEW_PROCESS_GROUP} if os.name == 'nt' else native_group_options(env)
    process = subprocess.Popen(args, cwd=root, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=env, **groups)
    try:
        output, _ = process.communicate(timeout=timeout)
        return subprocess.CompletedProcess(args, process.returncode, output)
    except BaseException:
        if process.poll() is None:
            Workers.stop(process)
        raise
    finally:
        if process.stdout:
            process.stdout.close()


def normalized(output):
    return re.sub(r'\x1b\[[0-?]*[ -/]*[@-~]', '', output.decode('utf-8', errors='replace'))


def observations(output):
    text = normalized(output)
    return {key: [int(value) for value in re.findall(r'(?im)^\s*' + key + r'\s*:\s*(\d{1,9})\s*$', text)]
            for key in ('total', 'failed', 'succeeded', 'skipped')}


def deadline_diagnostics(output, discovered):
    """Identifiers are diagnostic occurrences, never completed/running test claims."""
    raw = output if isinstance(output, bytes) else b''
    known = set(discovered)
    seen = []
    for name in re.findall(r'\bPoseidon\.Api\.Tests\.[A-Za-z0-9_.]+', normalized(raw)):
        if name in known:
            if name in seen:
                seen.remove(name)
            seen.append(name)
    return {'output_sha256': hashlib.sha256(raw).hexdigest(),
            'static_identifier_count': len(seen), 'last_static_identifiers': seen[-8:],
            'identifier_semantics': 'diagnostic_occurrence_only',
            'partial_count_observations': observations(raw)}


MARKER_VARIABLE = 'POSEIDON_TEST_MARKER_FILE'
PERFORMANCE_TRAIT = 'Category=Performance'


def marker_path(root, scope, index):
    """Fresh per-execution marker file; the test assembly appends only static identifiers."""
    directory = root / '.runtime/api-gate/markers'
    directory.mkdir(parents=True, exist_ok=True)
    path = directory / f'{scope}-shard{index}.log'
    path.unlink(missing_ok=True)
    return path


def unfinished_tests(path, discovered):
    """Started-but-unfinished static method identifiers. Lines are re-validated against the
    discovered set, so the file can never inject a value or an unknown name into evidence."""
    known = set(discovered)
    try:
        # No file means no test reached its start marker before the deadline.
        lines = path.read_text(encoding='utf-8', errors='replace').splitlines() if path is not None and path.exists() else []
    except OSError:
        return {'status': 'MARKERS_UNREADABLE'}
    open_count, started = Counter(), []
    for line in lines:
        kind, _, name = line.partition('\t')
        if name not in known or kind not in ('S', 'E'):
            continue
        if kind == 'S':
            open_count[name] += 1
            started.append(name)
        elif open_count[name] > 0:
            open_count[name] -= 1
    return {'status': 'MARKERS_READ', 'started_markers': len(started),
            'started_unfinished_identifiers': sorted(name for name, count in open_count.items() if count > 0)[:16],
            'last_started_identifiers': started[-4:],
            'identifier_semantics': 'started_without_finish_marker_at_deadline'}


def failure_locations(output, root):
    """Only existing source filenames/line numbers; no exception or body text."""
    known = {p.name for p in (root / 'tests/Poseidon.Api.Tests').glob('*.cs')}
    locations = set()
    for name, line in re.findall(r'([A-Za-z][A-Za-z0-9_]*\.cs):(?:line\s+)?([0-9]{1,7})', normalized(output)):
        if name in known:
            locations.add((name, int(line)))
    return [{'file': name, 'line': line} for name, line in sorted(locations)][:100]


def assertion_values(output, discovered, root):
    """Expected/actual of a failed assertion, only when both are HTTP status names or listed result codes."""
    statuses = {re.sub(r'[^A-Za-z]', '', s.phrase).lower() for s in HTTPStatus} | {'unprocessableentity', 'requestentitytoolarge'}
    source = (root / 'backend/Poseidon.Persistence/SecurityEventCodes.cs').read_text(encoding='utf-8')
    codes = set(re.findall(r'"([a-z][a-z0-9_]{2,79})"', source))
    names = {name.split('.')[-1] for name in discovered}

    def closed(value):
        value = value.strip()
        if value.lower() in statuses:
            return value
        return value[1:-1] if value[:1] == value[-1:] == '"' and value[1:-1] in codes else 'UNLISTED'
    found, test, expected = [], None, None
    for line in normalized(output).splitlines():
        if re.match(r'\s*failed\b', line, re.I):
            test = next((word for word in re.findall(r'[A-Za-z0-9_]+', line) if word in names), None)
            expected = None
        elif match := re.match(r'\s*Expected:(.*)$', line):
            expected = closed(match[1])
        elif (match := re.match(r'\s*Actual:(.*)$', line)) and expected is not None:
            found.append({'test': test, 'expected': expected, 'actual': closed(match[1])})
            expected = None
    return found[:100]


def command(scope):
    args = [root_tool('dotnet'), 'test', '--project', 'tests/Poseidon.Api.Tests/Poseidon.Api.Tests.csproj',
            '--configuration', 'Release', '--no-build']
    if scope != 'all':
        args.extend(['--filter-trait' if scope == 'integration' else '--filter-not-trait', 'Category=Integration'])
    # DEV-067: opt-in measurement (scripts/perf_baseline.py) never enters a gate scope or its counts.
    args.extend(['--filter-not-trait', PERFORMANCE_TRAIT])
    return args


def discovered_methods(output):
    # Parameter values are intentionally discarded. A theory method retains its
    # complete discovery multiplicity and is never split between native runners.
    return re.findall(r'(?m)^\s*(Poseidon\.Api\.Tests\.[A-Za-z0-9_.]+)', normalized(output))


def partition_methods(discovered, shards):
    counts = Counter(discovered)
    if not counts or any(not re.fullmatch(r'Poseidon\.Api\.Tests\.[A-Za-z0-9_.]+', name) for name in counts):
        raise ValueError('invalid-discovered-method')
    groups = [Counter() for _ in range(min(shards, len(counts)))]
    for name, count in sorted(counts.items(), key=lambda item: (-item[1], item[0])):
        target = min(range(len(groups)), key=lambda i: (groups[i].total(), i))
        groups[target][name] = count
    return groups


MAX_PARTS = 4
PART_PASS = 'PASS_EXACT_PART_PENDING_MERGE'


def discovered_sha256(discovered):
    """Order-independent digest of the discovered method multiset."""
    return hashlib.sha256('\n'.join(sorted(discovered)).encode('utf-8')).hexdigest()


def part_methods(discovered, parts):
    """Deterministic split of the discovered multiset into runner parts (before shards).

    Every runner discovers the full set itself and computes the same split; a part
    then shards only its own methods. The merge recomputes and compares the split."""
    groups = partition_methods(discovered, parts)
    if len(groups) != parts:
        raise ValueError('fewer-methods-than-parts')
    return groups


def method_command(args, methods):
    result = [*args, '--filter-method', *sorted(methods)]
    # Windows CreateProcess has a 32767 UTF-16 code-unit limit including NUL.
    # Apply the same conservative bound on every platform, before any launch.
    if len(subprocess.list2cmdline([*result, '--output', 'Detailed']).encode('utf-16-le')) // 2 >= 30000:
        raise ValueError('native-command-too-long')
    return result


def valid_partition(full, expected, actual):
    if not expected or len(expected) != len(actual) or any(not group for group in expected):
        return False
    seen, combined = set(), Counter()
    for want, got in zip(expected, actual):
        if want != got or seen.intersection(got):
            return False
        seen.update(got); combined.update(got)
    return combined == Counter(full)


def execution_evidence(execution, discovered, root):
    counts = observations(execution.stdout)
    report = {'exit_code': execution.returncode, 'count_observations': counts,
              'output_sha256': hashlib.sha256(execution.stdout).hexdigest()}
    if execution.returncode:
        report['failure_source_locations'] = failure_locations(execution.stdout, root)
        report['failure_assertion_values'] = assertion_values(execution.stdout, discovered, root)
    static_names = {name.split('.')[-1] for name in discovered}
    failed_lines = [line for line in normalized(execution.stdout).splitlines()
                    if re.match(r'\s*(?:failed\b|\[FAIL\])', line, re.I)]
    report['failed_static_test_names'] = sorted(name for name in static_names
        if any(re.search(r'\b' + re.escape(name) + r'\b', line) for line in failed_lines))
    complete = (all(len(values) == 1 for values in counts.values()) and counts['failed'] == [0]
                and counts['skipped'] == [0] and counts['total'] == counts['succeeded'] == [len(discovered)])
    return report, execution.returncode == 0 and complete


def run(scope, root=ROOT, timeout=4200, shards=1, part=None, parts=1):
    if (scope not in ('all', 'unit', 'integration') or type(timeout) is not int or not 1 <= timeout <= 4200
            or type(shards) is not int or not 1 <= shards <= 5 or (shards != 1 and scope != 'integration')
            or type(parts) is not int or not 1 <= parts <= MAX_PARTS or (parts != 1 and scope != 'integration')
            or (parts == 1) != (part is None) or (part is not None and (type(part) is not int or not 0 <= part < parts))):
        raise ValueError('invalid-gate-input')
    args = command(scope)
    evidence = {'scope': scope, 'status': 'FAILED_OR_UNPROVEN', 'raw_output_persisted': False,
                'started_at': datetime.now(timezone.utc).isoformat()}
    if part is not None:
        evidence['part'] = {'index': part, 'count': parts}
    started = time.monotonic()
    deadline = started + timeout
    stage, discovered, markers = 'discovery', [], []
    def remaining(limit=None):
        left = deadline - time.monotonic()
        if left <= 0:
            raise subprocess.TimeoutExpired('owned-api-native-gate', timeout)
        return min(left, limit) if limit is not None else left
    elapsed = {}
    def parallel(commands, environments, discovery=False):
        def invoke(item):
            index, (cmd, environment) = item
            began = time.monotonic()
            try:
                return capture(cmd, root, remaining(120 if discovery else None), env=environment)
            except Exception as failure:
                # Collect every launched shard even after another shard fails.
                return failure
            finally:
                if not discovery:
                    elapsed[index] = round(time.monotonic() - began, 3)
        with ThreadPoolExecutor(max_workers=len(commands)) as pool:
            return list(pool.map(invoke, enumerate(zip(commands, environments))))
    def marked(environment, index):
        path = marker_path(root, scope, index)
        return path, {**environment, MARKER_VARIABLE: str(path)}
    try:
        child_environment = critical_write_coverage.clean_environment(os.environ)
        discovery = capture([*args, '--list-tests'], root, remaining(120), env=child_environment)
        discovered = discovered_methods(discovery.stdout)
        evidence['discovery'] = {'exit_code': discovery.returncode, 'cases': len(discovered),
                                 'output_sha256': hashlib.sha256(discovery.stdout).hexdigest()}
        if discovery.returncode or not discovered:
            evidence['status'] = 'DISCOVERY_FAILED_OR_EMPTY'
            return 2, evidence
        shard_commands = None
        groups = None
        scope_methods = discovered
        if part is not None:
            # A part always runs through the method filter, even with one shard, so a
            # part can never execute methods outside its assignment.
            stage = 'part-partition'
            evidence['discovered_sha256'] = discovered_sha256(discovered)
            evidence['discovered_methods'] = sorted(discovered)
            try:
                assigned = part_methods(discovered, parts)[part]
            except ValueError:
                evidence['status'] = 'PART_PARTITION_FAILED'
                return 2, evidence
            scope_methods = sorted(assigned.elements())
            evidence['assigned_methods'] = scope_methods
        if shards > 1 or part is not None:
            stage = 'shard-discovery'
            groups = partition_methods(scope_methods, shards)
            shard_commands = [method_command(args, group) for group in groups]
            results = parallel([[*cmd, '--list-tests'] for cmd in shard_commands], [child_environment] * len(shard_commands), True)
            evidence['shard_discovery'] = []
            actual = []
            for result in results:
                if isinstance(result, subprocess.TimeoutExpired):
                    raise result
                if isinstance(result, Exception):
                    raise RuntimeError('shard-discovery-execution-failed')
                names = discovered_methods(result.stdout)
                actual.append(Counter(names))
                evidence['shard_discovery'].append({'exit_code': result.returncode, 'cases': len(names),
                    'output_sha256': hashlib.sha256(result.stdout).hexdigest()})
            if any(r.returncode for r in results) or not valid_partition(scope_methods, groups, actual):
                evidence['status'] = 'SHARD_DISCOVERY_PARTITION_FAILED'
                return 2, evidence
            evidence['partition'] = {'status': 'EXACT_DISJOINT_COMPLETE_MULTISET', 'shards': len(groups),
                'cases': [group.total() for group in groups], 'methods': [len(group) for group in groups]}
        coverage_run = None
        if scope in ('integration', 'all'):
            stage = 'critical-write-coverage-setup'
            coverage_run = critical_write_coverage.prepare(root, scope)
            child_environment = coverage_run.environment(child_environment)
        stage = 'execution'
        markers = []
        if shard_commands is None:
            path, environment = marked(child_environment, 0); markers.append(path)
            execution = capture([*args, '--output', 'Detailed'], root, remaining(), env=environment)
            report, complete = execution_evidence(execution, scope_methods, root)
            evidence.update(report)
            native_code = execution.returncode or 2
        else:
            environments = []
            for index in range(len(shard_commands)):
                path, environment = marked(child_environment, index)
                markers.append(path); environments.append(environment)
            results = parallel([[*cmd, '--output', 'Detailed'] for cmd in shard_commands], environments)
            # DIAG ONLY (diag/foundation-race-20261206, never merged): keep DIAG lines and failing-test blocks.
            for diag_index, diag_result in enumerate(results):
                diag_text = getattr(diag_result, 'stdout', None) or getattr(diag_result, 'output', None) or b''
                if isinstance(diag_text, bytes): diag_text = diag_text.decode('utf-8', 'replace')
                diag_lines, keep = [], 0
                for line in diag_text.splitlines():
                    if 'DIAG' in line or line.lstrip().startswith('failed '): keep = 25
                    if keep > 0: diag_lines.append(line[:2000]); keep -= 1
                (root / '.runtime/api-gate' / f'diag-shard{diag_index}.log').write_text(chr(10).join(diag_lines), encoding='utf-8')
            evidence['shards'] = []
            complete, native_code = True, 2
            totals = {key: 0 for key in ('total', 'failed', 'succeeded', 'skipped')}
            interrupted = execution_error = False
            for index, (group, result) in enumerate(zip(groups, results)):
                names = list(group.elements())
                if isinstance(result, subprocess.TimeoutExpired):
                    report = {'status': 'INTERRUPTED_DEADLINE',
                              'deadline_diagnostics': deadline_diagnostics(result.output, names),
                              'test_markers': unfinished_tests(markers[index], names)}
                    interrupted = True; passed = False
                elif isinstance(result, Exception):
                    report = {'status': 'GATE_EXECUTION_FAILED'}
                    execution_error = True; passed = False
                else:
                    report, passed = execution_evidence(result, names, root)
                    report['status'] = 'PASS_EXACT_SHARD' if passed else 'FAILED_OR_UNPROVEN'
                    for key, values in report['count_observations'].items():
                        if len(values) == 1: totals[key] += values[0]
                complete = complete and passed
                if index in elapsed:
                    report['elapsed_seconds'] = elapsed[index]
                evidence['shards'].append(report)
            # Native evidence replay requires a closed aggregate exit status as
            # well as counts. Never infer native success from counts alone.
            evidence['exit_code'] = 0 if complete else 2
            native_code = evidence['exit_code'] or 2
            evidence['failed_static_test_names'] = sorted({name for report in evidence['shards']
                for name in report.get('failed_static_test_names', [])})
            evidence['failure_source_locations'] = [location for report in evidence['shards']
                for location in report.get('failure_source_locations', [])]
            # Aggregates are only final counts when EVERY shard has strict final summaries.
            if all('count_observations' in report and all(len(values) == 1 for values in report['count_observations'].values())
                   for report in evidence['shards']):
                evidence['count_observations'] = {key: [value] for key, value in totals.items()}
            if interrupted or execution_error:
                evidence['status'] = 'INTERRUPTED_DEADLINE' if interrupted else 'GATE_EXECUTION_FAILED'
                evidence['interrupted_stage'] = stage
                return 2, evidence
        if complete and part is not None:
            # The coverage verdict needs the union of every part's observations; the
            # merge (scripts/api_gate_merge.py) evaluates it. This part only proves
            # its target did not change and pins exactly which captures it wrote.
            remaining()
            stage = 'critical-write-capture-manifest'
            critical_write_coverage.verify_target(coverage_run)
            evidence['critical_write_capture'] = {
                'run_id': coverage_run.run_id, 'contract_sha256': coverage_run.contract_sha256,
                'target': {'commit': coverage_run.commit, 'tree': coverage_run.tree}, 'scope': coverage_run.scope,
                'directory': coverage_run.directory.name,
                'capture_report_hashes': critical_write_coverage.capture_manifest(coverage_run)}
            remaining()
            evidence['status'] = PART_PASS
            return 0, evidence
        if complete:
            remaining()
            if coverage_run is not None:
                stage = 'critical-write-coverage-evaluation'
                evidence['critical_write_coverage'] = critical_write_coverage.evaluate(coverage_run, native_scope_passed=True)
                remaining()
                if evidence['critical_write_coverage']['status'] != 'PASS_ACTUAL_CURRENT_CRITICAL_SCOPE':
                    evidence['status'] = 'CRITICAL_WRITE_COVERAGE_FAILED_OR_UNPROVEN'
                    return 2, evidence
            evidence['status'] = 'PASS_EXACT_DISCOVERED_SCOPE'
            return 0, evidence
        return native_code, evidence
    except subprocess.TimeoutExpired as expired:
        evidence['status'] = 'INTERRUPTED_DEADLINE'
        evidence['interrupted_stage'] = stage
        evidence['deadline_diagnostics'] = deadline_diagnostics(expired.output, discovered)
        if stage == 'execution' and len(markers) == 1:
            evidence['test_markers'] = unfinished_tests(markers[0], discovered)
        return 2, evidence
    except critical_write_coverage.CoverageInputError as failure:
        evidence['status'] = 'CRITICAL_WRITE_COVERAGE_SETUP_FAILED'
        evidence['critical_write_coverage'] = {'status': 'FAILED_OR_UNPROVEN', 'errors': [str(failure)]}
        return 2, evidence
    except Exception:
        evidence['status'] = 'GATE_EXECUTION_FAILED'
        evidence['interrupted_stage'] = stage
        return 2, evidence
    finally:
        evidence['elapsed_seconds'] = round(time.monotonic() - started, 3)
        evidence['finished_at'] = datetime.now(timezone.utc).isoformat()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--scope', choices=('all', 'unit', 'integration'), required=True)
    parser.add_argument('--shards', type=int, choices=range(1, 6), default=None)
    # Multi-runner CI: this runner executes only part --part of --parts; the merged
    # verdict comes from scripts/api_gate_merge.py over every part's evidence.
    parser.add_argument('--part', type=int, choices=range(0, MAX_PARTS), default=None)
    parser.add_argument('--parts', type=int, choices=range(1, MAX_PARTS + 1), default=1)
    args = parser.parse_args()
    shards = args.shards if args.shards is not None else int(os.environ.get('POSEIDON_API_GATE_SHARDS', '1')) if args.scope == 'integration' else 1
    part = args.part if args.parts > 1 else None
    if args.parts > 1 and args.part is None or args.parts == 1 and args.part not in (None, 0):
        parser.error('--part is required with --parts > 1')
    code, evidence = run(args.scope, shards=shards, part=part, parts=args.parts)
    directory = ROOT / '.runtime/api-gate'
    directory.mkdir(parents=True, exist_ok=True)
    name = args.scope if part is None else f'{args.scope}-part{part}'
    (directory / (name + '.json')).write_text(json.dumps(evidence, indent=2) + '\n', encoding='utf-8')
    print(json.dumps(evidence))
    return code


if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except Exception:
        print(json.dumps({'status': 'GATE_SETUP_OR_EVIDENCE_FAILURE', 'raw_output_persisted': False}))
        raise SystemExit(2) from None
