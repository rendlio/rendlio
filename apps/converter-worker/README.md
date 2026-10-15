# `apps/converter-worker/` — the FS-16 queue worker

The playground's conversion worker: it takes a message off the `conversions` queue, runs the
`rendlio` CLI **as a child process**, and publishes the job's outcome. It never links engine code —
the seam is a process boundary (FS-00 §4, FS-16 §1), which is what lets swap day replace one binary
in the image (B2-06/B2-20) instead of rebuilding this service.

Contracts of record: **FS-16** (`Rendlio/ops`, private) for the worker itself, **FS-10** for the CLI
grammar and exit codes, `schemas/compat-report.v1.schema.json` for the report, and
`apps/cli-conformance/CONFORMANCE.md` for the executable definition of the seam. Where this README
and an FS disagree, the FS governs.

```
src/Rendlio.Playground.Worker/          the host — zero NuGet packages, by design (see below)
tests/Rendlio.Playground.Worker.Tests/  the FS-16 §4/§5 contract suite
```

## What is implemented, and what is not

| FS-16 §5 | Step | Here? |
|---|---|---|
| 1 | dequeue; write `results/{jobId}/status.json` = `running` | **yes** |
| 2 | download the input to `{workRoot}/{jobId}/in.xlsx` | **yes** |
| 3 | run the CLI as a child process, 90 s hard kill | **yes** |
| 4 | exit-code mapping (0/1/2 → `done`; 3, 4, 5, hard kill → the four failures) | **yes** |
| 5 | thumbnails | B2-05 — seam: `Outputs.IJobOutputs` |
| 6 | artefact uploads · the final `status.json` | uploads B2-05; **the status document is here** |
| 7 | metrics from the report aggregates | B2-14 — seam: `Diagnostics.IMetrics` |
| 8 | the `emails` enqueue | B2-05 — seam: `Outputs.IJobOutputs` |
| 9 | delete the message; delete `{workRoot}/{jobId}` recursively | **yes**, the second half in a `finally` |
| §4 | the poison path (`dequeueCount > 3`) | **yes** |

**One thing is missing that is not a step: the storage adapters.** `Storage.IJobQueue` and
`Storage.IJobBlobStore` are ports, and the only implementation registered today is
`UnconfiguredStorage`, which fails every call with an explanation. **B2-04b** lands the
`Azure.Storage.Queues` / `Azure.Storage.Blobs` implementations, and it is blocked on an M1-queue
item — see "Dependencies" below. Until it merges this service composes and starts but converts
nothing; the whole FS-16 §4/§5 contract above runs, and is tested, against injected ports.

## Dependencies — why this project has zero NuGet packages

`apps/README.md` §Dependencies is the rule; this directory is the case it names:

> One thing still needs a companion M1-queue item: **`apps/converter-worker/` is not in any of those
> lists** — it does not exist yet, and its directories join the same way when it does, so its first
> PR to resolve a Lane B id needs one.

Every ADR-010 Lane B row in `spec/dependency-policy.json` is `restriction: "projects-only"` and
names only the two `apps/playground-api` project directories. `tools/licence-gate` fails **DEP008**
("a `projects-only` package appears in a project outside its allowed list") the moment a
`packages.lock.json` under this directory names one — and that gate runs in `build.yml`, so the
consequence is the **engine's** CI going red on every open PR, not just this lane's.

`spec/` is M1-owned under `PARALLEL-WORK-2026-10-07` rule 1, so the widening is an M1-queue
Chore and the adapters that need it are B2-04b.

**And the widening is needed before this directory can merge at all — measured, not predicted.**
Taking zero pins keeps `licence-gate check` clean, but it does not clear
`tools/licence-gate.Tests`'s `Every_apps_only_pin_names_every_lane_project_directory_its_group_serves`,
which keys off the project directories *existing with committed lock files* rather than off any
`PackageReference`. `RestorePackagesWithLockFile` is repo-wide, so both projects here contribute the
moment they exist, and the test reports 88 unwidened pairs (44 pinned ids × 2 directories). That
assertion lives in a `rendlio.sln` member declared in `spec/test-assemblies.json`, so it is
`build.yml` that goes red.

This is the tripwire working, not a surprise — the test's own comment says
"`apps/converter-worker` … **reds this test the day B2 scaffolds it without widening these rows**.
That is the reminder ADR-010 §Containment promises in prose." There is no lane-local way around it
that is not gaming a supply-chain control: dropping the lock files or weakening the root
`Directory.Build.props` for this lane would both be worse than the coupling. So the M1-queue item
lands with this PR, not after it.

So the generic host arrives as a **`FrameworkReference` on `Microsoft.AspNetCore.App`** instead —
the same zero-NuGet trick `apps/playground-api` uses as a stated rule. The 10.0.11 shared framework
carries `Microsoft.Extensions.Hosting`, `.Hosting.Abstractions`, `.DependencyInjection`,
`.Configuration.*`, `.Logging.*` and `.Options`: the whole of what `Host.CreateApplicationBuilder`
and `BackgroundService` need. Nothing here serves HTTP; the shared framework is the host library,
not a web server.

**One consequence reaches the Dockerfile (B2-06):** the image base must be
`mcr.microsoft.com/dotnet/aspnet:10.0`, **not** `mcr.microsoft.com/dotnet/runtime:10.0`, or the app
fails at startup with a missing framework.

The test project takes only `Microsoft.NET.Test.Sdk`, `xunit`, `xunit.runner.visualstudio` and
`Shouldly`, all of which are recorded `not-in-src` and so are unrestricted outside `src/**`.

## Configuration

All in the `PLAY_*` namespace — `RENDLIO_*` is the engine's family (FS-00 §2, FS-10 §7). None is a
secret and none may become one: storage access is managed identity, never a key in a setting. Read
once at boot and validated there, so a malformed value fails the revision rather than the first job.

| Variable | Default | What |
|---|---|---|
| `PLAY_CLI_CONVERT` | `rendlio` | the binary for `mode: "convert"` |
| `PLAY_CLI_DIAGNOSE` | `rendlio` | the binary for `mode: "diagnose"` |
| `PLAY_CONVERSIONS_QUEUE` | `conversions` | the queue consumed (B2-04b's adapter reads it) |
| `PLAY_POISON_DEQUEUES` | `3` | FS-16 §4's threshold; a setting because **FS-16 OPEN-5** has not settled between 3 and 5 |
| `PLAY_HARD_KILL_SECONDS` | `90` | FS-16 §5 step 3's backstop. Refused at or above the 120 s visibility timeout |
| `PLAY_WORK_ROOT` | `/tmp` | the tmpfs mount per-job directories are created under |

**Two values are deliberately NOT configurable.** The 120 s visibility timeout is a constant because
FS-16 §4's parenthetical ("> 90 s worker hard kill") is the reason for the number — a timeout at or
below the hard kill would let a message reappear while its own child is still running, so two
replicas would convert one job and race on its `status.json`. And the CLI's own `--timeout 60` has
no key at all: the invocation line is frozen (CONFORMANCE.md §1 row C1), and an ops-settable
`--timeout` is exactly the drift the conformance suite exists to prevent.

`PLAY_CLI_CONVERT` and `PLAY_CLI_DIAGNOSE` are two settings and not one because of CONFORMANCE.md
§5's progressive integration: diagnose needs parsing and reporting only, so it goes real months
before convert does, and the image points the two at different binaries for the duration. **No
worker code changes** — two config values and an image rebuild.

## Decisions worth knowing before you change something

**What deletes the message, and what does not.** A job that reached a terminal outcome — any exit
code, the hard kill, an unusable message, poison — has its message deleted, because re-running it
would produce the same outcome three more times. A job that failed for a reason *outside* the CLI
(storage unreachable, the tmpfs full) leaves the message **undeleted**, so the FS-16 §4 visibility
timeout redelivers it and the `dequeueCount` ladder retires it if the condition persists. Deleting
on every path would make that ladder unreachable and turn one bad minute into one lost job.

**Shutdown is not the hard kill,** even though both cancel the same wait. The child is terminated
either way, but a cancelled job did not fail — the replica is leaving — so nothing is written and
nothing is deleted, and another replica picks the message up. Only the deadline is FS-16 §5 step 3's
backstop, and only that becomes `failed/internal_error`.

**A malformed message is counted `failed`, not `poison`.** FS-16 §4 defines poison as the
`dequeueCount` threshold; folding a producer bug into `rendlio_play_conversions_total{status="poison"}`
would make the poison rate mean two things at once. Both are still terminal (status written, message
deleted) — the acceptance criterion's "poison-style failure with status written".

**Poison raises no ops alert.** FS-16 §5 step 4 pairs an alert with exit 5 and the hard kill; §4
gives the poison path a counter instead, and that counter is the ops signal. Raising an alert as well
would be adding to the contract rather than implementing it.

**The child's stderr is captured and never written anywhere.** FS-10 §6 puts the human summary
there, and that summary names sheets, chart titles and paths — content, which the FS-16 logging rule
keeps out of logs. It is captured because an undrained pipe fills and the child blocks forever, and
returned on `CliResult` only so the suite can prove `RENDLIO_SANDBOX=1` really crosses the process
boundary. `PrivacyTests` asserts no log line ever contains it.

**The child's environment is built, not filtered.** `RENDLIO_SANDBOX=1` plus `PATH` (plus a named
Windows bootstrap tail so the suite can run on a developer machine), and nothing else. Not the `PLAY_*` family, not a storage credential, not the managed-identity
variables the Azure SDK reads. An allow-list stays correct when someone invents a new secret-bearing
variable; a deny-list does not.

**`jobId` is round-tripped through `Guid`.** It becomes both a filesystem path segment and a blob
prefix, and it arrives on an untrusted queue message. Parsing it as a GUID and re-serialising *the
parsed value* is what makes both safe — a `jobId` of `../../etc` never reaches a path because it
never becomes a `Guid`.

**The submitter's filename never enters the process.** FS-16 §3.1 step 10 keeps it out of the report
and the API keeps it out of the message; the local copy is always `in.xlsx` whatever the blob is
called, so nothing here can leak a name it never had.

## `[OPEN]` — things FS-16 has not pinned

| # | What | The fallback implemented here |
|---|---|---|
| W-OPEN-1 | **The failure reason's property name in `status.json`.** §4 and §5 spell the outcomes `failed/internal_error`, `failed/invalid_input`, `failed/resource_limit`, `failed/timeout` — a status and a reason — but only the `running` and `done` documents appear in the FS as literal JSON. | `"error"`, the natural pairing with that spelling. One constant (`JobStatus.FailureProperty`), so an amendment is one edit. **The API's status endpoint (B2-09) has to agree with whatever it says** — worth resolving rather than leaving to two independent guesses. |
| W-OPEN-2 | **The ops alert vocabulary.** FS-16's alert vocabulary is not quoted in this work item, and inventing `ALRT-PLAY-00N` would be inventing the contract. | `IOpsAlerter` takes a free-text summary and a context map. When §12's equivalent is quoted, an `AlertCode` type lands exactly as B3's did — one parameter at the two call sites in `JobRunner`. |
| W-OPEN-3 | **The metric dimension vocabulary.** §4 quotes `rendlio_play_conversions_total{status="poison"}`; the `done` and `failed` values of that dimension are this lane's, because a poison count with no denominator cannot be read. | The `status.json` spellings, so the metric and the document agree by construction. Constants in `WorkerMetrics`; if §9 names a different vocabulary it is those that change and not their call sites. §5 step 7's report-aggregate metrics are not emitted here at all (B2-14). |
| FS-16 OPEN-5 | poison threshold 3 vs 5 | The FS text says 3, so 3 ships — as `PLAY_POISON_DEQUEUES`, so the answer is a revision setting and not a release. |
| B2-OPEN-3 | KEDA's 10 s polling vs ACA's fixed 30 s | Infrastructure (B2-15). The consumer makes **no** assumption about dequeue latency: it asks for a message, and waits a second when there is none. |

`[B2-OPEN-4]` (the T7/VBA exit-2 question, RFC-0001) does not touch this service: 0, 1 and 2 all map
to `done`.

## Building and testing

```bash
dotnet build apps/apps.sln -warnaserror
dotnet test  apps/converter-worker/tests/Rendlio.Playground.Worker.Tests --no-build
dotnet format apps/apps.sln --verify-no-changes
```

The suite runs a **real child process** against a **real binary** — the FS-16 §5 step 4 mapping is
only meaningfully tested against something that really exits 3. The binary is resolved the same way
the conformance suite resolves its own: `PLAY_CLI_CONVERT` when set, otherwise the stub's build
output beside this suite's, so `dotnet build apps/apps.sln` first and a bare `dotnet test` means
something. The exit paths that have no natural input are driven by CONFORMANCE.md §3's stub hooks
(`PLAY_STUB_EXIT`, `PLAY_STUB_SLEEP_MS`), which that document already names this suite as the
consumer of.

Those hooks are environment variables, and the worker's own environment scrubbing blocks them by
design — so `CliRunner` takes the child environment as a constructor parameter that every deployed
path leaves at its default. That the deployed path really does block them is itself a row:
`CliContractTests` exports `PLAY_STUB_EXIT=5` into the test process and shows the job still comes
back `done`/exit 1.

The suite is **serial** (`AssemblyInfo.cs`): several rows start a child process and two set
process-wide environment variables, and the whole thing runs in seconds.

Azurite-backed integration tests are **not** here. `Testcontainers.Azurite` is a Lane B pin whose
policy row does not name this directory (same DEP008 reason as above), so the round trip through a
real queue and container lands with B2-04b / B2-18.
