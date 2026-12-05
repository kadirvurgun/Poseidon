"""Print failed API gate evidence (value-free by design) to stdout and the job summary.

The owned S3 driver discards child output, so CI surfaces the gate's own evidence:
status, counts, static test names, source file:line, closed assertion values, shard
status/elapsed, started-unfinished markers, coverage causes and merge causes. Evidence of
a merged multi-runner gate carries each part's diagnostics under `parts`.
"""
import json
import os
import sys
from pathlib import Path

PASSING = {'PASS_EXACT_DISCOVERED_SCOPE', 'PASS_EXACT_PART_PENDING_MERGE'}


def render(e, label=None):
    lines = []
    head = f"### API gate `{e.get('scope')}`" + (f" {label}" if label else '') + f": {e.get('status')}"
    lines.append(head)
    lines.append(f"counts: {json.dumps(e.get('count_observations'))}")
    lines += [f"- merge cause: `{code}`" for code in e.get('merge_errors', [])]
    lines += [f"- failed: `{n}`" for n in e.get('failed_static_test_names', [])]
    lines += [f"- at: `{l['file']}:{l['line']}`" for l in e.get('failure_source_locations', [])]
    lines += [f"- values: `{v['test']}` expected `{v['expected']}`, actual `{v['actual']}`"
              for s in e.get('shards', [e]) for v in s.get('failure_assertion_values', [])]
    coverage = e.get('critical_write_coverage')
    if coverage:
        lines.append(f"critical writes: {coverage.get('status')}; observed={coverage.get('observed_operations')}, required={coverage.get('required_operations')}")
        lines += [f"- coverage cause: `{code}`" for code in coverage.get('errors', [])]
        lines += [f"- audit field violation: `{code}`" for code in coverage.get('violations', [])]
        lines += [f"- coverage observation: `{source['method']}` at `{source['file']}:{source['line']}`" for source in coverage.get('audit_observation_diagnostics', [])]
        for missing in coverage.get('missing_operation_diagnostics', []):
            lines.append(f"- unobserved critical operation: `{missing['operation_id']}` at `{missing['contract_file']}:{missing['contract_line']}`; positive HTTP audit fixture: `{missing['test_fixture_file']}`")
    if e.get('interrupted_stage'):
        lines.append(f"interrupted stage: {e['interrupted_stage']}")
    if e.get('elapsed_seconds') is not None:
        lines.append(f"elapsed: {e['elapsed_seconds']}s")
    for index, shard in enumerate(e.get('shards', [])):
        lines.append(f"shard {index}: {shard.get('status')} elapsed={shard.get('elapsed_seconds')}s")
    for index, markers in [(None, e.get('test_markers'))] + [(i, s.get('test_markers')) for i, s in enumerate(e.get('shards', []))]:
        if markers:
            lines += [f"- started, never finished (shard {index}): `{n}`" for n in markers.get('started_unfinished_identifiers', [])]
            lines += [f"- last started (shard {index}): `{n}`" for n in markers.get('last_started_identifiers', [])]
    for part in e.get('parts', []):
        lines += render({'scope': e.get('scope'), **part}, f"part {part.get('index')}")
    return lines


def collect(directory):
    lines = []
    for path in sorted(Path(directory).glob('*.json')):
        try:
            e = json.loads(path.read_text(encoding='utf-8'))
        except (OSError, ValueError):
            lines.append(f"### API gate evidence `{path.name}` is unreadable")
            continue
        if not isinstance(e, dict) or e.get('status') in PASSING:
            continue
        lines += render(e)
    return lines


def main(argv=None):
    argv = sys.argv[1:] if argv is None else argv
    directory = argv[0] if argv else '.runtime/api-gate'
    text = '\n'.join(collect(directory)) or 'No API gate evidence was written; the failure is outside api_test_gate.'
    print(text)
    summary = os.environ.get('GITHUB_STEP_SUMMARY')
    if summary:
        with open(summary, 'a', encoding='utf-8') as output:
            output.write(text + '\n')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
