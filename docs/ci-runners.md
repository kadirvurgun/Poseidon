# CI runners

The Linux jobs of "Application foundation" (`backend-foundation.yml`) and `help-screenshots.yml` run on GitHub-hosted
`ubuntu-latest`; the two small Windows jobs run on `windows-latest`.

## History (25.12-28.12.2026)

- 25.12.2026: the repository became private. On GitHub Free the private-repository machines are smaller, every minute counts
  against the account's Actions quota and artifact storage is capped (the gate hit "Artifact storage quota has been hit").
  The run no longer fit its deadlines (Api.Tests Release build 15.5 min instead of 3-4, API gate shards at the 4200 s deadline,
  frontend `tsc -b` out of heap).
- 25.-26.12.2026: a self-hosted runner in WSL on the developer workstation was tried and removed: the workstation does not have
  the memory or disk for it. Do not install CI runners, VMs or keep-alive services on the developer workstation.
- 28.12.2026: the repository is public again for development; a paid plan (GitHub Pro or Team) is planned before it becomes
  private for sale. Re-check runner size, minutes and artifact storage at that point.

## Routing

- Optional repository variable `CI_LINUX_RUNNER` (JSON label list) overrides the Linux runner, for example a paid larger
  runner later. Unset means `ubuntu-latest`.
- "Application foundation" runs once per commit (`push`). A pull request shows the push run of its head commit.
- The API gate runs in four parts (`part: [0, 1, 2, 3]`), each with five PostgreSQL shards, so a part stays inside the 4200 s
  gate deadline also on smaller machines.

## Rules

- Never install a runner on the UAT host (see docs/operations/uat-deployment.md).
- A public repository must never use self-hosted runners (an outside pull request could run code on them).
