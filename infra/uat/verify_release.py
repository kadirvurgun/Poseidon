"""Decide whether a commit may be deployed to UAT. Prints its full SHA, or a reason and exit 1.

Both ways into the UAT deploy workflow pass through here:
  1. the commit is on main (an ancestor of origin/main),
  2. backend-foundation.yml ("Application foundation") finished successfully for exactly this SHA, as a push run on main,
  3. its deploy.sh installs a staged upload under the lock, so that a failed deploy can put the old files back.
Usage (repository root, full history; GH_TOKEN with actions:read):
    python3 infra/uat/verify_release.py <main|40-hex-sha> --repo owner/name
    python3 infra/uat/verify_release.py <40-hex-sha> --deployed <sha|''>      # automatic runs: never back to an older commit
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
    if script.returncode != 0 or 'state/deploying' not in script.stdout:
        return '', 'predates_staged_upload: see "Geri dönüş" in docs/operations/uat-deployment.md'
    return sha, ''


def downgrade(sha: str, deployed: str) -> bool:
    """True when sha is older than the deployed commit. A commit Git does not know (deployed by hand) decides nothing."""
    found = run('git', 'rev-parse', '--verify', '--quiet', deployed + '^{commit}') if re.fullmatch(r'[0-9a-f]{7,40}', deployed) else None
    if found is None or found.returncode != 0:
        return False
    return found.stdout.strip() != sha and run('git', 'merge-base', '--is-ancestor', sha, found.stdout.strip()).returncode == 0


def main() -> int:
    p = argparse.ArgumentParser()
    p.add_argument('ref')
    what = p.add_mutually_exclusive_group(required=True)
    what.add_argument('--repo')
    what.add_argument('--deployed')
    a = p.parse_args()
    if a.deployed is not None:
        if not re.fullmatch(r'[0-9a-f]{40}', a.ref) or downgrade(a.ref, a.deployed):
            print('deploy refused: older_than_deployed: an automatic run never goes back; start the workflow by hand for that', file=sys.stderr)
            return 1
        return 0
    sha, reason = verify(a.ref, a.repo)
    if not sha:
        print(f'deploy refused: {reason}', file=sys.stderr)
        return 1
    print(sha)
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
