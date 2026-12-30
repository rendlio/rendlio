# `apps/`: the container image and the contract of the command line

| Folder | What it is |
|---|---|
| `apps/container/` | the Dockerfile of `ghcr.io/rendlio/sheets`. `build.yml` builds it on every change and converts a workbook in it; `release.yml` builds, checks, signs and publishes it |
| `apps/cli-conformance/` | the contract suite of the command line ([CONFORMANCE.md](cli-conformance/CONFORMANCE.md)). `apps-ci.yml` runs it against the published command |

`apps/apps.sln` is a solution of its own: `rendlio.sln`, its test gate and its component list cover the
engine alone. `tools/licence-gate` reads the lock files of both, so a new package here needs its row in
`spec/dependency-policy.json` too.

Neither folder is deployed anywhere.
