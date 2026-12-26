# CI runners

Since the repository became private (25.12.2026), GitHub-hosted Linux runners are the smaller private-repository machines and
every minute counts against the account's Actions quota. On those machines the "Application foundation" run no longer fit its
deadlines (Api.Tests Release build 15.5 min instead of 3-4, API gate shards INTERRUPTED_DEADLINE at 4200 s, frontend `tsc -b`
out of heap). The Linux jobs therefore run on the project's own self-hosted runners at no cost.

## Routing

- Repository variable `CI_LINUX_RUNNER` (Settings > Secrets and variables > Actions > Variables) holds a JSON label list.
  `["self-hosted","poseidon"]` sends the Linux jobs of `backend-foundation.yml` and `help-screenshots.yml` to the own runners.
  Deleting the variable returns them to GitHub's `ubuntu-latest`.
- The two small Windows jobs stay on GitHub-hosted `windows-latest` (a few minutes per run).
- "Application foundation" runs once per commit (`push`). A pull request shows the push run of its head commit; the former
  extra `pull_request` run doubled every job.

## The runners

- Developer workstation, WSL 2 distro `Ubuntu-26.04` (same OS as GitHub's runner image), its own Docker Engine (`docker.io`
  inside the distro, not Docker Desktop), user `runner` (docker group, passwordless sudo for `playwright install --with-deps`).
- Three runners, `/home/runner/r1..r3`, registered as `poseidon-wsl-1..3` with labels
  `self-hosted, Linux, X64, poseidon, wsl`, each a systemd service (`actions.runner.kadirvurgun-Poseidon.poseidon-wsl-N.service`).
  Tool cache: `AGENT_TOOLSDIRECTORY=/opt/hostedtoolcache`.
- Memory: one API gate part (5 PostgreSQL shards) or the frontend job fills a 16 GB WSL VM. Only `poseidon-wsl-1` is enabled;
  r2/r3 stay registered but their services are disabled. `%UserProfile%\\.wslconfig` asks for 22 GB, which applies after the
  next full WSL restart (a reboot); then enable r2 (`sudo systemctl enable --now actions.runner.kadirvurgun-Poseidon.poseidon-wsl-2`).
- Windows scheduled task "POSEIDON CI runner (WSL keep-alive)" starts the distro at logon and keeps it running.
- When the workstation is off or asleep, jobs wait in the queue (GitHub cancels a job that waited 24 hours).
- Never install a runner on the UAT host (see docs/operations/uat-deployment.md).

## Operations

- Status: `gh api repos/kadirvurgun/Poseidon/actions/runners`.
- Shell: `wsl -d Ubuntu-26.04`; services: `sudo systemctl status 'actions.runner.*'`.
- Disk: `docker system prune -af --filter until=72h` inside the distro when the WSL disk grows.
- Remove a runner: `cd /home/runner/rN && sudo ./svc.sh uninstall && ./config.sh remove --token <removal token>`.
- The repository is private and only collaborators can push, so no untrusted pull request reaches these machines. Do not
  make the repository public while self-hosted runners are registered.
