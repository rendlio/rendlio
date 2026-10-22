# FS-16 §13 — the service integration fixture ledger

This directory is the ledger for the playground's **service integration suite**: one directory per
FS-16 §13 row, carrying the row's own text and the argument for how this suite drives it. The tests
are the files named in each row's "Where"; they live one level up, in `Integration/`.

**This suite IS the lane's fixture ledger** (the lane's fixture-debt rule). A row with no directory
here is a row nobody wrote down, and `FixtureLedgerTests` fails the build on it — in both directions,
plus on a directory that no longer matches a row, a row no test class claims, and a claiming class
that is outside the promote gate's filter or outside the collection that owns the emulator.

## Running it

The suite needs a reachable Azurite serving **blobs, queues and tables**, and the stub CLI's build
output beside this suite's (`dotnet build apps/apps.sln` puts it there).

```bash
docker run --rm -p 10000-10002:10000-10002 mcr.microsoft.com/azure-storage/azurite:3.34.0
dotnet test apps/apps.sln --filter "Suite=integration"
```

`PLAYGROUND_API_TEST_STORAGE` points the suite at an emulator on other ports;
`PLAY_CLI_CONVERT` / `PLAY_CLI_DIAGNOSE` point it at a different binary under test, which is what
swap day does. With no emulator the rows skip with the command that unskips them — except under
`GITHUB_ACTIONS`, where they never skip, because `apps-ci.yml` runs Azurite as a service container
and a job that answered a broken emulator with a skip would report green over tests that never ran.

**`PLAYGROUND_API_REQUIRE_INTEGRATION=1` turns a skipped row into a failed run.** Set it wherever
this suite is being used as a gate rather than offered to a developer. `GITHUB_ACTIONS` already
covers `apps-ci.yml`, but it does not cover the ops workflow that promotes a revision, and it does
not cover a hand-run — and the hole is not theoretical: a probe that lapsed under load once skipped
**all fifteen rows against an emulator that was answering throughout**, and the run exited `0`.
`IntegrationSuiteGuardTests` is what fails instead, naming the emulator rather than leaving fifteen
absent rows to be noticed in a count. The reachability probe's own budget is five minutes for the
same reason — three service calls (blob, queue, table) on a box that may be carrying several
solution-wide test runs at once.

## The promote gate, and its two legs

`--filter "Suite=integration"` selects exactly these rows and nothing else. That is the selection the
ops workflow uses for `play-staging` → `play-prod`: the suite is the gate, and a row that is not
inside the filter is a row the gate does not run — which `FixtureLedgerTests` is what stops happening
by accident. The ledger and both guard classes carry the trait themselves, for the same reason: a
check the gate's own filter excludes is a check the gate never makes. **Set
`PLAYGROUND_API_REQUIRE_INTEGRATION=1` on this invocation** — the filter decides which rows are
selected, and only that variable decides whether they are allowed to skip.

The gate has two questions to ask, and they need two legs.

**The in-process leg** — no `PLAY_IT_BASE_URL` — is the whole table. It boots the API and the FS-16
§4 consumer in this process against one Azurite and answers "does this build satisfy §13". It runs on
every pull request, as part of the `playground` job's whole-solution `dotnet test`.

**The deployed leg** — `PLAY_IT_BASE_URL` set to a bare `https://` authority — answers the other
question: "does the revision actually deployed to staging still answer the way §13 says". No
in-process composition can answer that at all, because a suite that boots its own host is testing the
assembly rather than the revision.

```bash
PLAY_IT_BASE_URL=https://api-staging.rendlio.com \
PLAYGROUND_API_REQUIRE_INTEGRATION=1 \
  dotnet test apps/apps.sln --filter "Suite=integration"
```

**One variable, no credential.** That is a requirement rather than a nicety: CI here has no
subscription access and must not acquire any, so a gate needing a token could not run from this
repository at all. The price is real and is stated rather than glossed — without a valid Turnstile
token no upload can be accepted at a live service, so every row below FS-16 §3.1 step 5, and every
row that reads a blob, a queue, a counter table, a SAS grant, a metric or the worker's tmpfs, is
unreachable there. Those skip, with a reason that names the variable and says what would make them
run.

What is left is the part of §13 that is a statement about the WIRE and refuses at or above step 5.
Three rows, and `StagingLegTests` checks them against the attribute in BOTH directions:

| row | why the deployed leg can ask it |
|---|---|
| `play-samples-gallery` | `GET /v1/samples` is ungated by construction — and on a promote it is the *more* interesting leg, because the URLs depend on the `PLAY_SAMPLES_BASE_URL` that revision was given rather than on the committed document alone |
| `play-oversized-11mb` | the Content-Length cap is step 2, above the rate check at step 3 and the Turnstile call at step 5, so it is reachable with no token and costs the service nothing but a header |
| `play-turnstile-invalid` | a bad token is a bad token — and here Cloudflare answers rather than a stub, which makes this the one row the deployed leg asserts MORE strongly than the in-process one |

A base that is not a bare `http(s)` authority — one carrying a path, a query, a fragment or user
information — is **refused**, not ignored: a gate that fell back to the in-process leg because
somebody mistyped a hostname would report green over the deployed question never being asked. The
leg's first act is to ask `/health` once and check whose health document came back, so a wrong base
fails saying so instead of turning every row into its own confusing refusal.

**The name is the acceptance criterion's, not this lane's convention.** Every other harness variable
here sits outside the `PLAY_*` family on purpose, because that namespace is the deployed service's
own switches and `LaneDocumentationTests` holds the lane README to exactly the keys the service
reads. `PLAY_IT_BASE_URL` is spelled the way an ops runbook will spell it. The consequence is
contained rather than ignored: it is documented **here** and never in the lane README, and
`StagingLegTests` fails the build if it ever appears there.

## Three deviations, recorded

1. **The path.** FS-16 §13 says `playground/tests/fixtures/`, which is not a directory the FS-00 §4
   monorepo layout has. This tree is the documented fallback: inside the lane directory,
   CODEOWNERS-covered, with the fixture ids kept EXACTLY.
2. **Who starts the emulator.** The plan said "Testcontainers/Azurite"; this suite takes an
   already-running emulator instead, which is the lane's standing decision and is measured rather
   than preferred — `tools/linux-gate`'s SDK container mounts no Docker socket and runs this same
   solution, so a Testcontainers rung here would paint that mandatory gate red on every future
   change in this lane. It is the same emulator either way; only who starts it differs.
3. **The deployed leg asks three rows of the table, not fifteen.** `PLAY_IT_BASE_URL` is secrets-free
   by requirement, and without a Turnstile token no upload can be accepted at a real service — so the
   twelve rows that need an accepted upload, or that read storage a caller cannot see, skip there
   rather than pretending. The section above names the three that remain and why each is reachable.
   Widening it needs a credential, which is a different decision from this one.

## The rows

| # | fixture id | what it exercises | driven in |
|---|---|---|---|
| 1 | `play-happy-basic` | Full happy path with a 3-page workbook | `HappyPathRows.cs` |
| 2 | `play-encrypted-cfb` | Password-protected xlsx (CFB wrapper) | `UploadRefusalRows.cs` |
| 3 | `play-oversized-11mb` | 11 MB upload | `UploadRefusalRows.cs` |
| 4 | `play-renamed-zip` | `.docx` bytes renamed `.xlsx` | `EngineOutcomeRows.cs` |
| 5 | `play-xlsm-with-vba` | .xlsm containing vbaProject.bin | `EngineOutcomeRows.cs` |
| 6 | `play-hostile-zipbomb` | FS-01 zip-bomb fixture | `HostileRows.cs` |
| 7 | `play-timeout-file` | Pathological layout file | `HostileRows.cs` |
| 8 | `play-turnstile-invalid` | Bad token (mocked siteverify) | `UploadRefusalRows.cs` |
| 9 | `play-rate-limit-11th` | 11th POST in one hour from one IP | `SurfaceRows.cs` |
| 10 | `play-poison-message` | Worker crash injection ×4 dequeues | `WorkerResilienceRows.cs` |
| 11 | `play-ttl-cleanup` | Blobs aged > 60 min | `RetentionRows.cs` |
| 12 | `play-email-flow` | done + email option (Postmark mocked) | `NotificationRows.cs` |
| 13 | `play-samples-gallery` | GET /v1/samples, incl. with `PLAY_ENABLED=false` | `SurfaceRows.cs` |
| 14 | `play-diagnose-privacy` | POST /v1/diagnose happy path | `SurfaceRows.cs` |
| 15 | `play-killswitch-body` | POST with `PLAY_ENABLED=false` | `UploadRefusalRows.cs` |
