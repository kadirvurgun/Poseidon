"""Decide whether a commit may be deployed to UAT. Prints its full SHA, or a reason and exit 1.

Both ways into the UAT deploy workflow pass through here:
  1. the commit is on main (an ancestor of origin/main),
  2. backend-foundation.yml ("Application foundation") finished successfully for exactly this SHA, as a push run on main,
  3. its deploy files know the staged upload (incoming/), so that a failed deploy can put the old files back.
Usage (repository root, full history; GH_TOKEN with actions:read):
    python3 infra/uat/verify_release.py <main|40-hex-sha> --repo owner/name
"""
import argparse
import json
import re
import subprocess
import sys

WORKFLOW = 'backend-foundation.yml'


def run(*cmd: str) -> subprocess.CompletedProcess:
    return subprocess.run(cmd, capture_output=True, text=True, encoding='utf-8')


def verify(ref: str, repo: str) -> tuple[str, str]:
    """(sha, '') when allowed, ('', reason) when refused. Every unexpected answer is a refusal."""
    if ref != 'main' and not re.fullmatch(r'[0-9a-f]{40}', ref):
        return '', 'ref_invalid: use "main" or a full 40-character commit SHA'
    found = run('git', 'rev-parse', '--verify', '--quiet', ('origin/main' if ref == 'main' else ref) + '^{commit}')
    sha = found.stdout.strip()
    if found.returncode != 0 or not re.fullmatch(r'[0-9a-f]{40}', sha):
        return '', 'commit_unknown'
    if run('git', 'merge-base', '--is-ancestor', sha, 'origin/main').returncode != 0:
        return '', 'not_on_main'
    answer = run('gh', 'api', f'repos/{repo}/actions/workflows/{WORKFLOW}/runs?head_sha={sha}&event=push&branch=main&status=success&per_page=100')
    try:
        runs = json.loads(answer.stdout)['workflow_runs'] if answer.returncode == 0 else None
    except (ValueError, KeyError, TypeError):
        runs = None
    if runs is None:
        return '', 'run_lookup_failed'
    # The filter is in the query; check the answer again instead of trusting it.
    if not any(r.get('head_sha') == sha and r.get('event') == 'push' and r.get('head_branch') == 'main'
               and r.get('status') == 'completed' and r.get('conclusion') == 'success' for r in runs):
        return '', 'no_successful_push_run_on_main'
    script = run('git', 'show', f'{sha}:infra/uat/deploy.sh')
    if script.returncode != 0 or 'install_incoming' not in script.stdout:
        return '', 'predates_staged_upload: see "Geri dönüş" in docs/operations/uat-deployment.md'
    return sha, ''


def main() -> int:
    p = argparse.ArgumentParser()
    p.add_argument('ref')
    p.add_argument('--repo', required=True)
    a = p.parse_args()
    sha, reason = verify(a.ref, a.repo)
    if not sha:
        print(f'deploy refused: {reason}', file=sys.stderr)
        return 1
    print(sha)
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
