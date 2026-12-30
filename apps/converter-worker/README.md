# `apps/converter-worker/` — the FS-16 queue worker

The online playground is closed. Where this page names `playground-api` or `playground-email`, it means
services that have left the tree; the worker stays because the release builds its image from here.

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
Dockerfile                              ghcr.io/rendlio/converter-worker — see "The image"
Dockerfile.conformance                  the CLI seam, run against the binary that image ships
Dockerfile.sheets                       ghcr.io/rendlio/sheets, the PRODUCT image: /opt/rendlio lifted out of a
                                        worker image built with CLI_SOURCE=real, ENTRYPOINT the bare binary
                                        (release.yml builds it on every tag; see "The image")
```

## What is implemented, and what is not

| FS-16 §5 | Step | Here? |
|---|---|---|
| 1 | dequeue; write `results/{jobId}/status.json` = `running` | **yes** |
| 2 | download the input to `{workRoot}/{jobId}/in.xlsx` | **yes** |
| 3 | run the CLI as a child process, 90 s hard kill | **yes** |
| 4 | exit-code mapping (0/1/2 → `done`; 3, 4, 5, hard kill → the four failures) | **yes** |
| 5 | thumbnails — the CONFORMANCE.md row C3 child process | **yes** |
| 6 | artefact uploads · the final `status.json` | **yes** |
| 7 | metrics from the report aggregates | **yes**, B2-14 — see "Metrics" below |
| 8 | the `emails` enqueue | **yes** |
| 9 | delete the message; delete `{workRoot}/{jobId}` recursively | **yes**, the second half in a `finally` |
| §3.1 | the corpus opt-in copy to `corpus-inbox/xlsx/{jobId}` | **yes**, behind a flag — see below |
| §4 | the poison path (`dequeueCount > 3`) | **yes** |

**The storage adapters are here as of B2-04b — for two of the four ports.** `Storage.IJobQueue` and
`Storage.IJobBlobStore` are still ports — every §5 branch above is a queue or blob state, and a suite
that needed a container to assert them would be run rarely and trusted less — but the implementations
the deployed worker gets are now `Storage.AzureJobQueue` and `Storage.AzureJobBlobStore`, over
`Azure.Storage.Queues` and `Azure.Storage.Blobs`. `UnconfiguredStorage` survives as the branch taken
when **no storage connection is configured**: it fails every call naming the two settings that fix
it, so a revision with no account composes, starts, logs, and says what is wrong — rather than
crash-looping with the reason buried in the platform's diagnostics.

**`Storage.IEmailQueue` and `Storage.ICorpusInbox` still resolve to `UnconfiguredStorage`, in every
configuration.** B2-05 landed those two ports and the call sites that drive them; their adapters are
not B2-04b's scope. `WorkerHost.AddStorage` registers them rather than leaving them absent because
`Outputs.JobOutputs` resolves both as required services — an absent registration would stop a
*configured* worker composing at all, where the stub makes the missing capability name itself at the
call that needs it. Steps 5, 6 and 8 therefore run in the suite and fail on a real account.

**Four ports and not two, because they are four capabilities.** `IJobBlobStore` addresses the one
FS-16 §6 container the playground wipes on the 15-minute rule; `ICorpusInbox` addresses
`corpus-inbox`, "the one FS-16 store that accumulates indefinitely" (FAMILY-CONTRACTS, frozen).
`IJobQueue` consumes `conversions`; `IEmailQueue` produces onto `emails`. Collapsing either pair
would make "nothing reaches the corpus unless the submitter opted in" and "this worker never
re-queues a job" claims a reader has to establish by auditing call sites, rather than facts about
which capability is wired in.

**One §9 metric follows the configuration:** `rendlio_play_queue_depth` is polled from
`IJobQueue.ApproximateDepthAsync`, which `Storage.AzureJobQueue` answers from the queue's own
metadata. With no storage configured `UnconfiguredStorage` answers "unknown" rather than throwing, so
the gauge stays silent. Silent and not zero, deliberately — see "Metrics".

## Dependencies — the five packages this project takes, and why it took none before

`apps/README.md` §Dependencies is the rule. This directory used to be the case it named:

> One thing still needs a companion M1-queue item: **`apps/converter-worker/` is not in any of those
> lists** — it does not exist yet, and its directories join the same way when it does, so its first
> PR to resolve a Lane B id needs one.

**RE-358 widened those rows, and B2-04b and B2-14 spent the widening.** This project now takes
`Azure.Storage.Blobs` and `Azure.Storage.Queues` for the storage adapters, and `OpenTelemetry`,
`OpenTelemetry.Extensions.Hosting` and `OpenTelemetry.Exporter.OpenTelemetryProtocol` for the FS-16
§9 exporter; the suite takes the two storage ids plus `Testcontainers.Azurite`. Every id in both
closures is a `restriction: "projects-only"` row naming this directory, and `dotnet run --project
tools/licence-gate -- check --require-nuspec` is clean on all of it.

**Measured, not assumed:** the exporter's closure is exactly five ids — those three plus
`OpenTelemetry.Api` and `OpenTelemetry.Api.ProviderBuilderExtensions` — because everything else the
OpenTelemetry packages want is already in the shared framework.

**`Azure.Core` is NOT referenced, and `Azure.Identity` must never be.** `Azure.Core` arrives
transitively under both storage packages and carries `DefaultAzureCredential` itself; referencing
`Azure.Identity` as well would define that type twice and make every use of it `CS0433` — measured in
an earlier service, since removed. Note that this
project resolves `Azure.Core` **1.55.0** while `apps/playground-api` resolves **1.62.0** (its
`Azure.Data.Tables` floor lifts it): both are gate-clean and both carry the credential, but it is one
shared assumption on two versions — see `apps/README.md` for the standing note.

The rule the widening was needed for still holds for the next id. `tools/licence-gate` fails
**DEP008** ("a `projects-only` package appears in a project outside its allowed list") the moment a
`packages.lock.json` under this directory names an id whose row does not list it — and that gate runs
in `build.yml`, so the consequence is the **engine's** CI going red on every open PR, not just this
lane's. `spec/` is M1-owned under `PARALLEL-WORK-2026-10-07` rule 1, so widening a row is an
M1-queue Chore, and it lands in the **same change** as the reference, never after it.

**Why B2-04 could not simply reference them and widen later — measured, not predicted.** Taking zero
pins kept `licence-gate check` clean, but it did not clear `tools/licence-gate.Tests`'s
`Every_apps_only_pin_names_every_lane_project_directory_its_group_serves`, which keys off the project
directories *existing with committed lock files* rather than off any `PackageReference`.
`RestorePackagesWithLockFile` is repo-wide, so both projects here contributed the moment they existed,
and the test reported 88 unwidened pairs (44 pinned ids × 2 directories). That assertion lives in a
`rendlio.sln` member declared in `spec/test-assemblies.json`, so it was `build.yml` that went red —
the tripwire working, exactly as the test's own comment promised ("`apps/converter-worker` …
**reds this test the day B2 scaffolds it without widening these rows**").

**The FS-16 §9 metric contract itself is not a package here.** It is a `ProjectReference` to
`apps/playground-telemetry/`, a sibling lane directory with **zero** packages of its own — a new
project directory *under this root* would have reddened that same
`Every_apps_only_pin_names_every_lane_project_directory_its_group_serves` with 44 unwidened pairs and
no `PackageReference` anywhere in the diff. That project's README has the whole argument.

The generic host still arrives as a **`FrameworkReference` on `Microsoft.AspNetCore.App`** rather than
as a package — the same trick `apps/playground-api` uses as a stated rule. The 10.0.11 shared framework
carries `Microsoft.Extensions.Hosting`, `.Hosting.Abstractions`, `.DependencyInjection`,
`.Configuration.*`, `.Logging.*`, `.Options` and `System.Diagnostics.DiagnosticSource`: the whole of
what `Host.CreateApplicationBuilder`, `BackgroundService` and the metrics API need. Nothing here
serves HTTP; the shared framework is the host library, not a web server.

**One consequence reaches the Dockerfile (B2-06):** the image base must be
`mcr.microsoft.com/dotnet/aspnet:10.0`, **not** `mcr.microsoft.com/dotnet/runtime:10.0`, or the app
fails at startup with a missing framework.

The test project takes `Microsoft.NET.Test.Sdk`, `xunit`, `xunit.runner.visualstudio` and `Shouldly`
— all recorded `not-in-src` and so unrestricted outside `src/**` — plus `Azure.Storage.Blobs`,
`Azure.Storage.Queues` and `Testcontainers.Azurite`, which are `projects-only` rows naming it.
`Testcontainers.Azurite` was **rejected** for an earlier service by ADR-009 (since withdrawn) (its `SSH.NET` 2024.2.0
restored with `NU1903`, and warnings are errors repo-wide); ADR-010 re-measured the closure for Lane
B at `SSH.NET` 2026.0.0, which is the pinned version and the reason it restores clean here.

## Configuration

All in the `PLAY_*` namespace — `RENDLIO_*` is the engine's family (FS-00 §2, FS-10 §7). None is a
secret and none may become one: storage access is managed identity, never a key in a setting. Read
once at boot and validated there, so a malformed value fails the revision rather than the first job.

| Variable | Default | What |
|---|---|---|
| `PLAY_CLI_CONVERT` | `rendlio` | the binary for `mode: "convert"`, and for the step 5 thumbnail run (row C3 is a `convert` invocation). **The image pins it to `/opt/rendlio/rendlio` — the stub, until swap day** |
| `PLAY_CLI_DIAGNOSE` | `rendlio` | the binary for `mode: "diagnose"`. **The image pins it to `/opt/rendlio-real/rendlio` — the real engine CLI, since 2026-11-12** |
| `PLAY_CONVERSIONS_QUEUE` | `conversions` | the queue consumed. **See W-OPEN-6 — the API's default is a different name** |
| `PLAY_EMAILS_QUEUE` | `emails` | the FS-16 §7 queue step 8 produces onto (same) |
| `PLAY_POISON_DEQUEUES` | `3` | FS-16 §4's threshold; a setting because **FS-16 OPEN-5** has not settled between 3 and 5 |
| `PLAY_HARD_KILL_SECONDS` | `90` | FS-16 §5 step 3's backstop. Refused at or above the 120 s visibility timeout |
| `PLAY_WORK_ROOT` | `/tmp` | the tmpfs mount per-job directories are created under |
| `PLAY_THUMB_PAGES` | `1-3` | the **ceiling** on step 5's `--pages`, narrowed per document to the page count step 3 reported (see below); a setting because **FS-16 OPEN-2** may retune the count. Must be `all` or a **leading contiguous range from 1** — stricter than FS-10 §2, see below |
| `PLAY_THUMB_DPI` | `96` | step 5's `--dpi`; same OPEN-2 reason. Refused outside FS-10 §2's 96…600 |
| `PLAY_CORPUS_INBOX_ENABLED` | `false` | whether the FS-16 §3.1 corpus copy runs at all (**B2-OPEN-1**) |
| `PLAY_CORPUS_COPY_FAILED` | `false` | whether it also runs for a *failed* conversion (**B2-OPEN-1**'s open half) |
| `PLAY_STORAGE_ACCOUNT` | *(unset)* | the storage account NAME holding the §4 queue and the §6 containers. Managed identity is the credential — there is no key to set |
| `PLAY_STORAGE_EMULATOR` | *(unset)* | the local loop only: an Azurite connection string. **Refused unless it names `devstoreaccount1`** |
| `PLAY_OTEL_ENDPOINT` | *(unset — no exporter)* | the OTLP collector the FS-16 §9 metrics go to — its **base** address, absolute `http`/`https`. Over `http/protobuf` the `/v1/metrics` signal path is appended for you |
| `PLAY_OTEL_PROTOCOL` | `grpc` | which OTLP transport: `grpc` or `http/protobuf` |

`PLAY_STORAGE_ACCOUNT` and `PLAY_STORAGE_EMULATOR` are mutually exclusive and both may be unset. Both
set is a boot failure — which of the two won would be an accident of provider order rather than a
decision. Neither set is **not** a failure: the host starts and every storage call fails naming these
two settings, which is a legible service rather than a crash-looping ACA revision.

`PLAY_STORAGE_EMULATOR` accepts `UseDevelopmentStorage=true`, or a connection string whose
`AccountName` is `devstoreaccount1`, **and nothing else** — parsed segment by segment, not searched,
so `AccountName=devstoreaccount1prod` and `XUseDevelopmentStorage=true` are both refused. That guard
is what makes "managed identity for storage, no secrets in config" a property of the code: a
connection string carrying a key for any account but the emulator's cannot start the worker, so the
only way to reach a real account is `PLAY_STORAGE_ACCOUNT`. The endpoint HOST is deliberately
unchecked, which is what makes an Azurite on non-default ports reachable — and is not a way for a key
to travel, because shared-key authentication signs the account name it was given.

The two `PLAY_OTEL_*` rows are read by the shared `Rendlio.Playground.Telemetry`, because the API and
the jobs read the same two names; `apps/playground-telemetry/README.md` documents them once for all
three.

The two booleans take `true` or `false` in any casing and nothing else: a revision that wrote `1` or
`yes` meaning "on" and silently got "off" would, for `PLAY_CORPUS_INBOX_ENABLED`, be the difference
between honouring a submitter's opt-in and dropping it. Refusing the boot is the visible version.

**Three values are deliberately NOT configurable.** The 120 s visibility timeout is a constant because
FS-16 §4's parenthetical ("> 90 s worker hard kill") is the reason for the number — a timeout at or
below the hard kill would let a message reappear while its own child is still running, so two
replicas would convert one job and race on its `status.json`. The CLI's own `--timeout 60` has
no key at all: the invocation line is frozen (CONFORMANCE.md §1 row C1), and an ops-settable
`--timeout` is exactly the drift the conformance suite exists to prevent. And the **step 5
thumbnail deadline** is derived, not set: `120 s − PLAY_HARD_KILL_SECONDS`, so the two child
processes of one job always fit inside one queue lease — see W-OPEN-4 below for why that needed
deciding at all.

`PLAY_CLI_CONVERT` and `PLAY_CLI_DIAGNOSE` are two settings and not one because of CONFORMANCE.md
§5's progressive integration: diagnose needs parsing and reporting only, so it goes real months
before convert does, and the image points the two at different binaries for the duration. **No
worker code changes** — two config values and an image rebuild.

**That duration started on 2026-11-12.** The engine landed `F-PARSE-diagnose`, the image now carries
both binaries, and the two settings above name different files: `mode: "diagnose"` reaches the real
engine and `mode: "convert"` stays on the stub. Nothing in this project changed for it — the reason
the two names exist is the reason nothing had to. Both are absolute paths rather than names because
only `/opt/rendlio` is on `PATH`, deliberately: the bare `rendlio` of FS-16 §5 step 3 has to keep
meaning one file. Swap day (B2-20) collapses them back to one path.

## The `emails` message — the contract B2-13 consumes

FS-16 §7 names four outer fields and four `context` keys and stops there. This is what the worker
actually enqueues, and it is written down here because a consumer in another service reads it:

```json
{
  "jobId": "9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f",
  "email": "a@b.example",
  "template": "playground-report",
  "context": {
    "pages": 12,
    "resultStatus": "unsupported-content",
    "warningCount": 3,
    "featureSummary": { "rendered": 41, "approximated": 2, "unsupported": 1, "skipped": 0 }
  }
}
```

The four outer fields are FS-16 §7's. The `context` values are this work item's, and each is a
decision rather than an obvious reading:

- **`pages`** is the number the `done` document published, not a second read of the report. One
  number in two places a submitter can see it (here and B2-09's status endpoint), so they cannot
  disagree.
- **`resultStatus`** is the *report's* `result.status` — one of the six values
  `schemas/compat-report.v1.schema.json` enumerates — and not the worker's `done`/`failed`. Step 8
  only fires on `done`, so a `resultStatus` of `done` would carry no information; what a template
  wants is which of `success` / `warnings` / `unsupported-content` it was. `null` when the run
  produced no readable report, rather than absent: a document whose keys come and go is one a
  template cannot be written against.
- **`warningCount`** is how many entries `warnings[]` had. A count, never a code and never a
  message — an FS-09 warning message names sheets and cells.
- **`featureSummary`** is keyed by the four `features[].status` values the schema enumerates, in that
  order, each carrying **how many entries** had that status — not the sum of their `count` fields. An
  entry is one kind of thing the engine could or could not do, which is what a summary sentence is
  about, and 500 instances of one unsupported chart type is still one thing to tell someone about.
  All four keys are always present, so a template never distinguishes "zero" from "missing".

Nothing content-derived is in it. The address is the point of the message; everything else is a
count, an identifier, or a value from a closed schema enum. `Outputs.EmailMessage` is the writer and
the only place the shape exists; `EmailMessageTests` pins it byte for byte, because property order is
what makes the document reproducible (FS-00 §3 R4).

**Enqueued after the terminal `status.json`, and delivered at-least-once.** The order is FS-16 §5's
own — step 8 follows step 6 — and it is what removes the large duplicate window: an e-mail sent
*before* a status write that then failed would leave the message on the queue, and the redelivery
would send a second one for every failed write.

One window it does not remove, and **B2-13 has to handle it**: the enqueue precedes step 9's queue
delete, so a crash or a shutdown-cancellation between the two redelivers the job and produces a
second, byte-identical message. A queue and a mail queue are two systems with no shared transaction,
so no ordering closes that — which is why `jobId` is a top-level field rather than only a context
value. **Two messages with the same `jobId` are one notification.** Within a single delivery the
enqueue happens exactly once; across redeliveries it is at-least-once.

A failure to enqueue is logged at error level and **not** retried; see "What fails a job among the
outputs" below.

## The corpus inbox — FS-16 §3.1, and the one store that is never wiped

`corpusOptIn` is the URS COR-03/PLAY-22 checkbox, and "only when true is the upload copied to the
access-controlled `corpus-inbox` container at path `xlsx/{jobId}` before cleanup". Three gates, and
only one of them is a setting:

| Gate | Where from | Why |
|---|---|---|
| `PLAY_CORPUS_INBOX_ENABLED` | ops | off until the container exists, so a playground deployed before it neither fails jobs nor accumulates anything |
| `options.corpusOptIn` | the submitter | **never** a setting. No configuration may turn a "no" into a copy |
| `PLAY_CORPUS_COPY_FAILED` | ops | B2-OPEN-1's open half; the proposed default is successes only |

The path is frozen and so is the container name: a revision able to move them could split one corpus
across two layouts, and this store is the one that is never wiped. The prefix is the **input
format** and not the product — FS-16 §3.1's own reason is that "a future engine's playground writes
under its own format prefix, e.g. `docx/`, so opt-in corpora never interleave". The blob is named by
job id alone and carries no extension: the prefix already states the format, and a name derived from
the upload would be the submitter's filename, which this worker never receives.

**The copy reads the local `in.xlsx`, not the `uploads/` blob.** Those are the exact bytes the CLI
was given, they are still in the job's own directory because §3.1 says the copy happens "before
cleanup", and reading them there cannot lose the race against the §6 15-minute wipe. It also keeps
the adapter a plain block-blob upload rather than a cross-container server-side copy with its own
authorisation shape.

**Not reached from the poison or unusable-message paths.** Those retire a message the worker never
ran a conversion for, so there is nothing to have opted in *about*, and B2-OPEN-1's "whether failed
conversions are copied" is about conversions that ran and failed.

## Decisions worth knowing before you change something

**What deletes the message, and what does not.** A job that reached a terminal outcome — any exit
code, the hard kill, an unusable message, poison — has its message deleted, because re-running it
would produce the same outcome three more times. A job that failed for a reason *outside* the CLI
(storage unreachable, the tmpfs full) leaves the message **undeleted**, so the FS-16 §4 visibility
timeout redelivers it and the `dequeueCount` ladder retires it if the condition persists. Deleting
on every path would make that ladder unreachable and turn one bad minute into one lost job.

**What fails a job among the outputs, and what does not.** Step 6's uploads do: they run *before* the
`done` document, so an upload that throws leaves no terminal status, leaves the message on the queue,
and gets the FS-16 §4 redelivery — because a `done` status pointing at artefacts that are not there
is worse than a job that has not answered yet. Nothing else does. Step 5 is explicitly non-fatal in
FS-16 ("a thumbnail failure does not fail the job"), and step 8 and the corpus copy run *after* the
terminal status, where the only thing an exception could achieve is converting the same workbook
again — and, for step 8, risking a second e-mail. So those three report their own failures (a log
line, at warning for thumbnails and error for a dropped notification or copy) and return. **No ops
alert for any of them:** FS-16 §5 step 4 pairs an alert with exit 5 and the hard kill, and a third
occasion would be adding to the contract rather than implementing it — the same reason the poison
path raises none.

**A missing artefact is logged, not thrown.** On `done` the CLI has written what FS-10 §4 says it
writes; if it has not, that is a CLI-contract violation and not a storage problem, and re-running it
"would produce the same outcome three more times" — which is this service's own reason for not
redelivering a terminal job. So that upload is skipped with a log line naming the job and the
artefact, the rest of step 6 still happens, and the CLI conformance suite's standing assertions are
where a binary that does this is caught.

**`-o {thumbs}` carries no trailing separator, and that is deliberate.** Row C3 writes it
`{thumbs}/`, which reads like "the path, then a slash" — but the conformance suite, which is the
executable definition of the row, reads the slash as part of the *placeholder*: its substitution table
pairs the token `{thumbs}/` with `/conformance/thumbs` and `Invocations.C3` passes that through
verbatim. A worker that appended one would send a command line one character away from the one swap
day is proven against, and neither suite would notice. `CliContractTests` has the row that says so.

**The selection is narrowed to the document before the child starts.** FS-16 §5 step 5's own
"(N ≤ 3)" reads `--pages 1-3` as an *intersection* — the CLI writing fewer than were selected
because a two-page document has no third page — and FS-10 **OPEN-10** shipped the other reading:
that selection is refused outright, exit 3, nothing written. `PLAY_THUMB_PAGES` sent verbatim would
therefore publish `"thumbnails": 0` for every one- and two-page workbook, which are the commonest
sizes there are. So the worker clamps it to the `pages.count` the step 3 convert run already
reported — `1-3` becomes `1-1` for a one-page document — and no second CLI call is needed to learn
the count, because the C1 report is already parsed. RE-1037 is the ruling;
`CliInvocation.ThumbnailSelection` carries the arithmetic, and `CONFORMANCE.md` row C3 states it as
the rule for the shape rather than a convenience of this worker.

**The count, though, is still what exists and not what was asked for.** The worker reads the
produced files back out of `{workRoot}/{jobId}/thumbs/` and the `done` document's `thumbnails` is
their count — the selection is what the worker asked for, and the count has to be what the site can
actually fetch. Read off the directory rather than probed by index, so nothing here assumes an upper
bound on `PLAY_THUMB_PAGES`; after the clamp a successful run that wrote fewer is an anomaly of the
binary rather than a consequence of the selection, and it is logged as one.

**…but only a successful run's files are read at all.** A run that was hard-killed or that exited
3/4/5 publishes nothing, whatever it left behind. The reason is the consumer: B2-09's status endpoint
mints one SAS URL per page from `1` to the `thumbnails` count, so the count is a promise that
`thumb-1` … `thumb-N` all exist *and are complete*. A child killed mid-write leaves a torn PNG that
satisfies neither, and one that exited 3 or 4 was told by FS-10 §4 to leave no partial output but had
no chance to act on it. Salvaging a subset would trade "no preview" for "a wrong preview", and a
submitter cannot tell the second one is wrong. `JobOutputsTests` has the pair of rows that pin it —
the same fake writing the same two files, differing only in the outcome it reports.

**That count is a range, which is why `PLAY_THUMB_PAGES` is validated more strictly than FS-10 §2.**
The grammar there allows gaps (`1,4-5`); this refuses them and requires `all` or a leading contiguous
range from 1. `1,4-5` is three pages, so the `done` response would advertise three thumbnails of which
two were never produced. The coupling to B2-09 is real either way — the choice is between enforcing it
at boot and writing it down in prose, and this service's doctrine is that a malformed value fails the
revision rather than every job it touches.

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

**The first path segment of a blob path is the container, and only two names are reachable.** FS-16
§6 defines `uploads` and `results`, and §4 puts `"inputBlob": "uploads/{jobId}/in.xlsx"` on the wire —
so `uploads` is a container and `{jobId}/in.xlsx` is the blob inside it, which is exactly where
`playground-api`'s own upload store writes it. `AzureJobBlobStore.Split` is that reading in one place,
and it refuses anything that is not a plain `{container}/{name}` naming one of those two. That closed
set is not invented policy, it is §6's container list — and it is load-bearing: `inputBlob` arrives on
an untrusted queue message and `JobMessageParser` constrains it only to be non-empty, so without the
guard anything that could write the queue could point the worker at any container the app's identity
can read, and have the conversion publish what it found.

**Create-if-absent is on the write path only.** The worker is the FIRST writer to `results` — the API
creates `uploads`, nothing creates `results` — so without it every job's step 1 fails against a fresh
account. The download path deliberately does not create: a container that has to be created before
the input can be read does not contain the input, and creating it would turn a missing upload into an
empty file the CLI then reports as invalid input. Both are created `PublicAccessType.None`
*explicitly*, though that is already the SDK default, because §6's "no anonymous access" is a
requirement of the container rather than a default it happens to inherit.

**The consumer does not create the queue.** The producing side does (`playground-api`
create-if-absents on first send) and FS-16 gives the worker no such step — but the load-bearing reason
is W-OPEN-6 below: a consumer that created its own queue would turn a producer/consumer name
disagreement into an empty queue polled forever in silence, where not creating it makes the first
receive a visible `QueueNotFound`.

**A body the queue client cannot base64-decode faults rather than disappearing.** No
`MessageDecodingFailed` handler is registered, so a message that is not valid base64 — a producer bug,
since FS-16 §4 fixes the encoding — throws out of `ReceiveAsync` and the consumer loop logs it. A
handler that swallowed it would hide the message behind an apparently empty queue; one that deleted it
would invent a disposition FS-16 does not describe. The cost is bounded: the message is invisible for
the visibility timeout after each attempt, so it costs one failed receive every 120 s and the queue
keeps draining around it.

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
| W-OPEN-1 **(RESOLVED — RE-407)** | **The failure reason's property name in `status.json`.** §4 and §5 spell the outcomes `failed/internal_error`, `failed/invalid_input`, `failed/resource_limit`, `failed/timeout` — a status and a reason — but only the `running` and `done` documents appear in the FS as literal JSON. | **`"errorCode"`** — the name the API's reader publishes it under (`JobStatusDocument`, `apps/playground-api/README.md`), and the accurate one: the value is a member of a closed four-code set, not a sentence, and a `failed` record carrying both a code and a human `message` reads correctly only when the code says it is one. Still one constant (`JobStatus.FailureProperty`), so an FS-16 amendment is one edit — but what holds the two lanes together now is `StatusAndReportTests`, which reads the API's reader off disk and fails when either side is renamed alone. It was not held before: this row said `"error"` while the API read `errorCode`, and every real failure would have surfaced to a caller as `internal_error`. |
| W-OPEN-2 | **The ops alert vocabulary.** FS-16's alert vocabulary is not quoted in this work item, and inventing `ALRT-PLAY-00N` would be inventing the contract. | `IOpsAlerter` takes a free-text summary and a context map. When §12's equivalent is quoted, an `AlertCode` type lands exactly as B3's did — one parameter at the two call sites in `JobRunner`. |
| ~~W-OPEN-3~~ | **RESOLVED by FS-16 §9, in B2-14.** The question was this counter's dimension vocabulary; §9 answers it in full and answers one half against what this lane had guessed. `status` takes six values — `done` and the four §5 step 4 reasons, plus §4's `poison` — so the bare `failed` is gone and the metric now carries the *reason*, which is still the `status.json` spelling. And **`mode` is not a label at all**: §9 fixes this counter's label set at `status` alone. That loses the convert/diagnose attribution W-OPEN-3 wanted, deliberately — an extra label silently re-scopes every series under a metric, and the mode is in the job's log line, which is where an operator reading a spike goes next. Constants now live in `Rendlio.Playground.Telemetry`. |
| W-OPEN-4 | **How long the step 5 child may live.** FS-16 bounds the *conversion* child at 90 s and pins the visibility timeout at 120 s so a message cannot reappear while its own child is alive — then step 5 adds a **second** child to the same lease and bounds neither. The C3 line carries no `--timeout`, so the CLI's own FS-10 §2 default of 300 s applies, and two runs at the full hard kill would take 180 s against a 120 s lease: exactly the two-replicas-one-job race the timeout exists to prevent. | Spend the lease rather than exceed it. The conversion keeps its whole FS-16 budget and the thumbnails get `VisibilityTimeout − HardKill` (30 s at the defaults, and always positive because `WorkerSettings.Read` already refuses a hard kill at or above the timeout). Not a flag on the invocation — row C3 is frozen. A thumbnail run that runs out of budget is a thumbnail failure, which FS-16 makes non-fatal. |
| W-OPEN-5 | **No `schemaVersion` on the `emails` message.** The `conversions` message has one, and its own reason applies here too: a queue is a rolling-deployment boundary, so an old consumer will see new messages. | FS-16 §7 quotes four fields and adding a fifth to a quoted contract is inventing it rather than implementing it (apps/README.md rule 1), so the message ships as §7 writes it. Worth having, and it is an FS-16 amendment: one field in `Outputs.EmailMessage` and one check in B2-13. |
| B2-OPEN-1 | **Corpus-inbox placement and copier.** §3.1 fixes the container name and the path `xlsx/{jobId}` but not which storage account hosts it (playground vs the FS-13 corpus account), which component performs the copy, or whether **failed** conversions are copied — "arguably the most valuable ones". Needs C1, the corpus owner. | The proposed default, exactly: the worker copies, after the terminal status, into the playground account, successes only. `PLAY_CORPUS_INBOX_ENABLED` is off until the container exists and `PLAY_CORPUS_COPY_FAILED` is off, so **C1's answer is a configuration flip in both directions**. If C1 rules for the FS-13 account, that is a change inside `ICorpusInbox`'s adapter and a connection setting; nothing above the port moves. |
| FS-16 OPEN-2 | thumbnail count and DPI | 3 pages at 96 dpi, the FS-16 §5 step 5 values — as `PLAY_THUMB_PAGES` / `PLAY_THUMB_DPI`, so a retune is a revision setting. **OPEN-3** (pdf.js vs PNG pages) is site-side; the worker produces thumbnails either way. |
| W-OPEN-6 | **The queue's NAME.** FS-16 §4 gives the message and never names the queue it goes on. This worker defaults `PLAY_CONVERSIONS_QUEUE` to `conversions`, the word §4 uses for the queue in prose; `playground-api` defaults `PLAY_JOBS_QUEUE` to `convert-jobs` and records the same [OPEN] from its side. **A deployment that leaves both at their defaults has a producer and a consumer on two different queues** — jobs accepted, nothing converted. | Neither default moves without an FS-16 answer, because either edit is the other lane's contract. What ships instead is the failure being loud: the consumer does **not** create its queue, so the mismatch is a `QueueNotFound` on the first receive rather than an empty queue polled in silence. B2-15's infrastructure must set **both** variables to one name explicitly, not rely on either default. |
| W-OPEN-7 | **`status.json`'s content type.** FS-16 §6 has the browser fetching the document over a per-job read-only SAS and never says what type it is stored as. | `application/json` (`AzureJobBlobStore.StatusContentType`). It is the consequential choice, not a cosmetic one: a blob stored as `application/octet-stream` is offered as a download rather than parsed. Stated once as a property of the port — which writes status documents and nothing else — rather than guessed from a path extension. |
| W-OPEN-8 | **Which pipeline a `done` record ran.** §5 step 6 lists the record's fields for the convert pipeline only, and §3.4 requires the API to answer a diagnose job with `reportUrl` alone — never `resultUrl`, never `thumbnails`. It cannot, unless the record says. The discriminator is therefore not in the FS at all. | **`"mode"`, carrying §4's own two values** (`JobStatus.ModeProperty` / `ConvertMode` / `DiagnoseMode`) — the field `apps/playground-api/README.md`'s `[OPEN]` 3 had already asked this worker for. **On the `done` record and on no other:** it is the only one §3.4 reaches (the API reads it on the `done` branch alone), `running` is a shape §5 quotes as literal JSON with exactly two members, and a `failed` record is written on a path — an unparseable message, where `mode` may be the invalid field — that has no mode to name. Held to the API by `StatusAndReportTests`, which reads that lane's `ParseMode` off disk and fails when either side respells the member **or a value**: names are matched case-insensitively there and values exactly, so a stray `"Diagnose"` is a `500` on every diagnosis rather than a near-miss. It was not held before (RE-424): this worker wrote no `mode`, an absent one reads as `convert`, and every finished diagnosis was answered with a `resultUrl` and a read SAS on an `out.pdf` nobody wrote. |
| FS-16 OPEN-5 | poison threshold 3 vs 5 | The FS text says 3, so 3 ships — as `PLAY_POISON_DEQUEUES`, so the answer is a revision setting and not a release. |
| B2-OPEN-2 | **`readOnlyRootFilesystem`.** §5 requires it; ACA exposes no `securityContext` today, so no revision setting turns it on. | The open decision's own fallback: enforce non-root uid 10001 in the image, document the deviation, revisit at ACA Sandboxes (PLAY-12, M5). Written up under "The image" below, and `WorkerImageTests` fails the PR if either half goes missing. |
| B2-OPEN-3 | KEDA's 10 s polling vs ACA's fixed 30 s | Infrastructure (B2-15). The consumer makes **no** assumption about dequeue latency: it asks for a message, and waits a second when there is none. |

`[B2-OPEN-4]` (the T7/VBA exit-2 question, RFC-0001) does not touch this service: 0, 1 and 2 all map
to `done`.

## Metrics — FS-16 §9, and §5 step 7

Six of the ten §9 metrics are this service's, on the shared `Rendlio.Playground` meter:

| metric | when |
|---|---|
| `rendlio_play_conversions_total{status}` | every job retired — `done`, one of the four §5 step 4 reasons, or §4's `poison` |
| `rendlio_play_conversion_duration_seconds` | dequeue to status document, in seconds, into §9's nine buckets |
| `rendlio_play_engine_exit_code_total{code}` | every CLI exit, by the FS-10 §4 code |
| `rendlio_play_report_feature_status_total{feature_id,status}` | one increment per `features[]` entry per conversion |
| `rendlio_play_report_warning_total{code}` | one increment per `warnings[]` entry per conversion |
| `rendlio_play_queue_depth` | polled from `IJobQueue.ApproximateDepthAsync` every 15 s |

**Step 7 is "counts only, never content", and the reader is where that is enforced first.**
`CompatReport` takes an entry's `id` and `status` and nothing else — not its `count`, not its
`detail`, not its `locations`, and from `warnings[]` the `code` and never the `message`. FS-09 puts
sheet names, cell references and chart titles in exactly those fields. `FeatureAggregate` has
nowhere to put one, which is what makes the rule a property of the type rather than of a call site.

**The exit code is not counted on the hard-kill path.** FS-16 §5 step 3 terminates the child, so
what `CliResult` carries is the operating system's number and not the CLI's — the record says so —
and §9 fixes that label at the six FS-10 §4 defines. The job itself is still counted, as
`internal_error`.

**The queue-depth gauge is a poll, not a reading taken at collection time.** An observable-gauge
callback is synchronous and runs on the exporter's collection thread; asking Azure Storage for a
message count is a network round trip. `Diagnostics.QueueDepthMonitor` is a second hosted service
that reads on its own cadence and hands the answer over; the gauge reports the last answer. A depth
that could not be read **withdraws** the gauge rather than reporting zero — zero is what an
autoscaler acts on, and a storage fault that looked like an empty queue would scale the service to
nothing at the moment the backlog is growing.

The names, the labels, the recorder and the ten-name snapshot test are `apps/playground-telemetry/`.
What is here is `Diagnostics/WorkerTelemetry.cs`: one `AddMeter` and, when `PLAY_OTEL_ENDPOINT` is
set, an OTLP exporter. With no endpoint the instruments still record, so `dotnet-counters` shows
every one of the six in the local loop.

Every series this service publishes carries `service.name=converter-worker`, which is how a dashboard
tells its metrics from `playground-api`'s under the same ten names. It is fixed in code rather than
configurable — a service that could be renamed per revision would break every query grouped on it —
and `OtlpExporterWiringTests` reads it back out of an exported payload, not out of the constant, so
deleting the `ConfigureResource` call fails there too.

## The image — `ghcr.io/rendlio/converter-worker`

Built by `.github/workflows/apps-publish.yml` on every push to `main` that touches `apps/**`, and on
`workflow_dispatch`. Tagged `:<commit sha>` always, `:latest` only from `main`. GHCR is the registry
of record (FS-00 §2); internal images are named after the app (FS-16 §1), so this is
`converter-worker` and the product image is `ghcr.io/rendlio/sheets`. **No secret is involved** —
the push authenticates with the built-in `GITHUB_TOKEN` and `permissions: packages: write`, and no
Azure login belongs in this repo's CI.

```
/opt/rendlio/rendlio       the convert CLI — the stub until swap day, and the only directory on PATH
/opt/rendlio-real/rendlio  the diagnose CLI — the real engine, off PATH, named by PLAY_CLI_DIAGNOSE
/opt/worker/               the FS-16 host — ENTRYPOINT ["dotnet", "/opt/worker/Rendlio.Playground.Worker.dll"]
/tmp                       the only path the process writes (PLAY_WORK_ROOT); ACA mounts it as a 512 MiB tmpfs
uid 10001                  no /etc/passwd entry, no home, no shell; owns nothing the image installs
```

Two CLI directories is the transition and not the destination: CONFORMANCE.md §5's progressive
integration puts `mode: "diagnose"` on the real engine months before `convert` can follow, through
the two `PLAY_CLI_*` settings above and no worker change at all. Swap day (B2-20) makes
`/opt/rendlio` the real CLI and the second directory goes away with the second setting.

**Which CLI `/opt/rendlio` carries is a build argument, `CLI_SOURCE=stub|real`** (default `stub`;
`apps/README.md` "The stub, and how it goes away" has the swap-day procedure it prepares). Both
binaries are published in the build stage either way; its last step copies the one the argument
names into the directory the final stage installs, and the final stage records the value as the
label `io.rendlio.cli-source`. `apps-publish.yml` states `stub` on its build line; `release.yml`
builds with `real` on every version tag — together with `RENDLIO_VERSION` (the semver the engine
publish carries) and `SOURCE_DATE_EPOCH` (the release date; unset means the 1970-01-01
development fallback, which is right for the playground and wrong for anything a user runs) —
and derives the product image from the result:

```
Dockerfile.sheets   ghcr.io/rendlio/sheets — FROM the same aspnet digest as the final stage below,
                    COPY --from=<that worker image> /opt/rendlio/ verbatim, WORKDIR /data, USER 10001,
                    ENTRYPOINT ["/opt/rendlio/rendlio"]  (one grammar everywhere: `… sheets convert …`)
```

release.yml refuses a worker image whose label is not `real`, hashes `/opt/rendlio/rendlio` in both
images and compares, and runs a conversion through the product image. Its digest is the worker's and is refreshed in the same commit.

Writable to that uid, and not this image's doing: `/var/tmp`, `/run/lock` (mode 1777 in the
Ubuntu 24.04 base) and `/dev/shm` (the runtime's tmpfs). That set is the size of the
`readOnlyRootFilesystem` deviation, it is enumerated on every publish, and it is tabulated under
[`[B2-OPEN-2]`](#b2-open-2--readonlyrootfilesystem-and-what-ships-instead)
below.

### Rebuilding it

```bash
# From the repo ROOT — the build context is the repo, not this directory: the Dockerfile copies
# the root MSBuild files, which is what makes the build deterministic (see its header). The formula
# library comes first: the Dockerfile copies it and stops without it.
pwsh -File tools/recalc-shim/build.ps1 -Rid linux-x64
docker build -f apps/converter-worker/Dockerfile -t ghcr.io/rendlio/converter-worker:dev .

# What CI then asks of it, in order, before anything is pushed:
docker run --rm --entrypoint sh    ghcr.io/rendlio/converter-worker:dev -c 'id -u; command -v rendlio'
docker run --rm --entrypoint rendlio ghcr.io/rendlio/converter-worker:dev sheets version

# The CLI seam, against the binary the image ships, at the path it ships it at.
docker build -f apps/converter-worker/Dockerfile.conformance \
  --build-arg WORKER_IMAGE=ghcr.io/rendlio/converter-worker:dev -t rendlio-conformance:dev .
docker run --rm rendlio-conformance:dev
```

**Both builds restore, so a TLS-intercepting developer box runs neither of them unhelped — and this
project's box is that box.** The conformance image's SDK stage restores the test project; the worker
image's build stage restores `Rendlio.Playground.Worker`, whose packages §Dependencies above
enumerates and whose lock file carries everything under them, and then `Rendlio.Cli` with the whole
engine reference closure behind it — the largest restore in this file, and the one the progressive
step (CONFORMANCE.md §5) added. The count belongs in those project files and not in this paragraph,
which carried one until a later change lengthened the list without finding it. Only the stub-CLI
publish still takes nothing, which is why the failure lands on the *later* publishes and not the
first. Behind an intercepting proxy both die with
`NU1301 … certificate chain: PartialChain` — the condition `tools/linux-gate/README.md` §4
documents, and the reason that script appends the host root bundle to its container's. Nothing
appends one to a `docker build`.

The workaround is one image and one flag, and it edits no committed file:

```bash
# 1. Export this box's trusted roots to $SCRATCH/host-roots.crt — the Cert:\LocalMachine\Root ->
#    PEM block linux-gate.ps1 runs, to a scratch directory, never into the repo.
# 2. A derivative SDK: the committed pin plus those roots, and nothing else.
PIN=$(grep -m1 '^FROM mcr.microsoft.com/dotnet/sdk' apps/converter-worker/Dockerfile | cut -d' ' -f2)
printf 'FROM %s\nCOPY host-roots.crt /usr/local/share/ca-certificates/\nRUN update-ca-certificates\n' \
  "$PIN" > "$SCRATCH/Dockerfile"
docker build -t rendlio-sdk-hostroots:10.0 "$SCRATCH"

# 3. Substitute it into either build above, keyed on that pin exactly as committed.
docker build --build-context "$PIN=docker-image://rendlio-sdk-hostroots:10.0" \
  -f apps/converter-worker/Dockerfile -t ghcr.io/rendlio/converter-worker:dev .
```

Keying on the committed `FROM` verbatim is what makes it safe to leave lying around: a refreshed pin
does not silently build something else, because an override that no longer matches is ignored and
the build fails exactly as it does with no flag at all. The substitution reaches the build stage's
certificate store and nothing else — both Dockerfiles pin the same SDK so one key serves both, and
the final stage keeps its own pin. Measured, the image this produces declares `USER 10001` on
`ubuntu 24.04`, runs the conformance suite inside itself 81/0/0, and ships a `/opt/rendlio/rendlio`
byte-identical to the one builds through the untouched digest produce — which is the next section's
property, measured again with the substitution in place.

`tools/linux-gate/linux-gate.ps1 apps` closes neither leg on its own. It never enters this image, and
as a scope it exits 1 on this box — its container has no docker socket, so the sibling Azurite rows
fail rather than skip. What it does close is the assembly: `Rendlio.CliConformance.Tests` is 81/0/0
there. Read that assembly's rows, not the scope's exit code, and let CI close the in-image leg.

Both base images are **pinned by digest** with the tag they were pulled by kept beside them. Refresh
a pin deliberately, never by editing the digest by hand:

```bash
docker pull mcr.microsoft.com/dotnet/aspnet:10.0
docker inspect --format '{{index .RepoDigests 0}}' mcr.microsoft.com/dotnet/aspnet:10.0
```

`WorkerImageTests` fails the PR if either `FROM` loses its digest.

### What "reproducibly" does and does not mean here — measured

Every publish in the build stage passes `-p:ContinuousIntegrationBuild=true` explicitly, because the
root `Directory.Build.props` turns it on only when `GITHUB_ACTIONS=true` and that variable does not
cross into a build stage. `Deterministic` is on repo-wide. Source paths inside the image are
`/src/...` whatever host built it. With that, across three independent `docker build --no-cache`
runs of the same commit:

| Artefact | Across rebuilds |
|---|---|
| `/opt/rendlio/rendlio`, `rendlio.dll`, `rendlio.pdb` | **byte-identical**, all three |
| `/opt/worker/Rendlio.Playground.Worker.dll` | differs in **72 bytes**: the PE deterministic timestamp, the MVID, and the two copies of the PDB signature. IL and metadata are byte-identical |
| `/opt/worker/Rendlio.Playground.Worker.pdb` | differs, and its **length** differs by a few bytes |
| `/opt/rendlio-real/` | **not measured.** That publish arrived with the progressive step (CONFORMANCE.md §5) after the runs above, and re-measuring means three more `--no-cache` container builds. Recorded as unmeasured rather than assumed either way: the row above it is the reproducible one because a stub CLI has almost nothing in it, which is no evidence about an engine build |

So the binary that matters most for this lane — the CLI, the one swap day replaces and the one the
conformance suite pins — is reproducible to the byte. The worker host assembly is not, and the
difference is confined to its identity fields, which follow from the PDB.

The cause is a **source generator**, and it is neither this image's doing nor this repo's. The one
input that moves between two builds of the same commit is the file
`Microsoft.Extensions.Logging.Generators.LoggerMessageGenerator` writes for the `[LoggerMessage]`
partial methods this project declares: it comes out the same length with the same lines every time —
sorted-identical as a multiset — with its `partial class` blocks **in a different order**. Different
source text is a different compilation hash, so the MVID moves. The PDB carries a *compressed* copy
of that text, so a reordering that changes not one character re-compresses to different bytes, and
often to a different length — which is the PDB length the table above calls a few bytes — and the
DLL carries that PDB's signature and checksum in its own debug directory. IL and metadata, which the
compiler emits in canonical order, do not move at all, and that is why the difference stops at the
identity fields.

The CLI the table's first row calls byte-identical declares no `[LoggerMessage]` method at all, but
declaring none is not what buys it that. `Rendlio.Playground.Telemetry.dll`, which the worker's own
publish produces, declares them and still comes out byte-identical across a forced rebuild: its all
sit in one partial class, so the generator emits a single block and there is no order to permute.
The worker's are spread across several classes, and that is the difference.

None of it needs a container, and that is where anyone picking this up should start — build the
worker twice into two directories and compare the emitted `LoggerMessage.g.cs`:

```bash
dotnet build apps/converter-worker/src/Rendlio.Playground.Worker --no-incremental \
  -p:EmitCompilerGeneratedFiles=true \
  -p:CompilerGeneratedFilesOutputPath=<a fresh directory>
```

Those two properties are the whole of it. `-p:UseSharedCompilation=false` stood here as what makes
the variation show, and it does not: four builds served by one Roslyn build server — same pid, same
start time, that process billing CPU for each — emitted four different orders. So the order moves
between *compilations* rather than between compiler processes, and keeping the build server on is
not a lever on it.

Earlier readings of this paragraph blamed SourceLink and the root props' `EmbedUntrackedSources`
instead, and the measurement that refutes them was already here: `-p:EmbedUntrackedSources=false`
does **not** remove the variation. What *does* move the order is deliberately not named above: this
paragraph has now stated two causes and measurement refuted both, and a third guess costs its reader
the cycle it was written to save. Chasing the generator further would mean changing a repo-wide
determinism setting from a Lane B PR, which rule 1 forbids and which this image is the wrong place
to decide. It is filed as its own item, **RE-413** — one that starts at the generator's emission
order and not at SourceLink.

### `[B2-OPEN-2]` — `readOnlyRootFilesystem`, and what ships instead

FS-16 §5 requires `readOnlyRootFilesystem: true`. **Azure Container Apps exposes no
`securityContext` today**, so there is no revision setting that turns it on, and the fallback the
open decision names is what ships: *enforce non-root uid 10001 in-image, document the deviation,
revisit at ACA Sandboxes (PLAY-12, M5).*

**What that buys.** `USER 10001` is baked into the image, so it holds whatever a revision forgets to
say, and the uid owns **nothing this image installs**: `/opt/rendlio` and `/opt/worker` both refuse
it, which is the whole of what this lane puts on disk. The publish asserts that and its converse —
a write to `/tmp` must succeed, a write to either `/opt` directory must fail.

**What it does not buy**, measured rather than characterised. Enumerated inside the built image
(`find / -xdev -type d -writable`, plus a by-name probe for the mounts a `-xdev` walk cannot see),
uid 10001 can write **four** paths — three mode-1777 directories the base ships and one tmpfs the
container runtime mounts. That base is **Ubuntu 24.04 (noble)**, read out of `/etc/os-release` in
the built image rather than inferred from a tag: the unsuffixed `aspnet:10.0` and `sdk:10.0` the two
`FROM`s pin are both Ubuntu, and mcr publishes no Debian-flavoured .NET 10 variant of either
(`aspnet:10.0-bookworm-slim` and `-trixie-slim` do not resolve; `aspnet:10.0-noble` does). It is
named because the three directories are a fact about *that* base rather than about this image, so
re-pinning a `FROM` is a reason to re-measure them. The enumeration below does notice such a swap —
but not as a swap. Measured on `aspnet:9.0-bookworm-slim` under this same `USER 10001`: the three
1777 directories are identical, mode and owner, and the walk returns **nine** paths, the six extras
being `/usr/share/dotnet/shared/Microsoft.AspNetCore.App` (and its version directory) and
`/usr/share/man/man{1,5,7,8}` — `drwxrwxr-x` in bookworm where noble leaves them `drwxr-xr-x`, and
reachable because uid 10001 runs with `gid=0`. That fails as *"the writable set of the image's root
filesystem is not the documented one"* followed by six `/usr/share` lines — an error whose obvious
answer is to widen the expected list and move on, leaving this paragraph naming a base the image no
longer has. Reading `/etc/os-release` names the cause instead, and fails with the sentence that asks
for the re-measurement. Measured on docker 29.5.3 against this branch's image, and alongside it what
the missing control would actually have changed (`docker run --read-only` **is**
`readOnlyRootFilesystem` at the OCI level; `--tmpfs /tmp` is the tmpfs B2-15 mounts):

| Path | Whose it is | plain `docker run` | `--read-only` | `--read-only --tmpfs /tmp` |
|---|---|---|---|---|
| `/tmp` | root fs, mode 1777 | writable | refused | **writable** |
| `/var/tmp` | root fs, mode 1777 | writable | **refused** | **refused** |
| `/run/lock` | root fs, mode 1777 | writable | **refused** | **refused** |
| `/dev/shm` | runtime tmpfs | writable | writable | writable |
| `/opt/rendlio`, `/opt/worker` | this image | refused | refused | refused |

Read the last column as the exact size of the deviation. Turning the control on closes `/var/tmp`
and `/run/lock`; it does **not** close `/dev/shm`, because that is a separate mount and
`readOnlyRootFilesystem` names the root filesystem. `/tmp` survives it only because B2-15 mounts a
tmpfs there — and that is the same reason the flag would not break this service: **measured, the
host boots unchanged under `--read-only --tmpfs /tmp`** (`conversion consumer started`,
`Application started`), so closing B2-OPEN-2 at PLAY-12 is a revision setting and not a rework.

The worker itself writes only `PLAY_WORK_ROOT` (`/tmp`, FS-16 §5 step 2); the other three are
reachable, not used. What remains missing is the kernel-enforced guarantee — a future `RUN chmod`, a
`VOLUME`, or a mount that grants the uid write access somewhere would not be refused by the
platform, only by review. `apps-publish.yml` narrows that as far as an image can: the root
filesystem's writable set is **enumerated on every publish and compared to the list above**, so a
fifth path reds the publish instead of quietly outdating this section, and `WorkerImageTests` holds
this section and that list to each other.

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

**The scratch directory is budgeted against a Windows limit rather than merely composed, and
`ScratchPaths` is the one place that does it.** A row's work root is
`{temp}/rendlio-worker-tests/{pid}-{row name}`, and the child is launched in `{workRoot}/{jobId}`
beneath it — a working directory `CreateProcess` refuses past **258** characters (measured: 258
starts, 259 does not), while `Directory.CreateDirectory` is long-path aware and creates it regardless.
What that pair produces is a `Win32Exception` "The directory name is invalid" quoting a directory
that is sitting on disk, which reads as a directory nobody created; it is not, and the launch is what
failed. Row names here run to 118 characters, so the cap is reachable: against an 87-character
`Path.GetTempPath()` — the length of a developer's own temp directory — seven rows composed a per-job
directory over it, the two that launch a child from it failed, and `AzureStorageRoundTripTests`'
headline row landed on exactly 258, red on the next six-digit process id. So an over-budget name is
cut to fit and given a digest of the whole name, which keeps two rows cut to the same prefix in two
directories; a name that fits is used verbatim, which is every row but those seven. `ScratchPathsTests`
holds the arithmetic and launches a real child under a deliberately over-length name. Setting a short
`TEMP` before measuring this lane is no longer needed.

**The publisher is opt-in per row** (`WorkerScenario.Create(publish: true)`), and the default is a
no-op `IJobOutputs`. A convert job with the real publisher starts a *second* child process for the
step 5 thumbnails, and the rows that are about steps 1–4 and 9 should not pay for one they do not
assert on. `WorkerHostTests` is what holds the **deployed** registration to the real
`Outputs.JobOutputs`, so the substitution cannot hide a host that composes the wrong one.

**`StubCli.ValidWorkbook()` is byte-stable, and it has to be told to be.** `ZipArchive` defaults an
entry's `LastWriteTime` to the current instant and writes it into the local and central headers, so
two calls either side of a second boundary returned *different bytes* — which made every row that
stored the workbook and then compared it against a freshly built one a coin flip. Measured, not
supposed: the §3.1 corpus row failed about one run in three before `StubCli.FixtureInstant` pinned it.
One row in `JobOutputsTests` asserts the fixture against itself, which is what keeps it pinned.

Two step 5 rows cannot go through the scenario at all, and the reason is worth knowing before adding
a third: the conversion and the thumbnail run **read the same setting** (`PLAY_CLI_CONVERT`, because
row C3 is a `convert` invocation), so a stub hook that made one fail would make both fail and the row
would not say which. Those rows drive `JobOutputs.PublishAsync` directly against a substituted
`ICliRunner` — see `ScratchJob` in `JobOutputsTests`.

### The Azurite-backed rows

`AzureStorageRoundTripTests` drives the FS-16 §4/§5 contract against **real** Azure Storage — the half
B2-04 could not reach. The headline row builds the deployed composition (`WorkerHost.Build`, nothing
injected), puts FS-16 §4's message on a real queue base64-encoded exactly as `playground-api` does,
and asserts that `results/{jobId}/status.json` lands with the right content type in a private
container and that the message is gone. The rest pin what only exists at the boundary: the base64
decode, the pop-receipt delete, the visibility lease, that `dequeueCount` is the *service's* count,
the `QueueNotFound` of W-OPEN-6, and — for the third verb, the one behind FS-16 §9's
`rendlio_play_queue_depth` — that the depth is the service's own count, that a message being
converted right now is still in it, and that a queue which was never created **faults** rather than
answering zero. That last one is load-bearing in the other direction: zero is the number an
autoscaler acts on, so `QueueDepthMonitor` withdraws the gauge instead (see `IJobQueue`).

**They are never skipped when storage is missing** — they hard-fail with the command that fixes it.
`AzureJobQueue` and `AzureJobBlobStore` have no other coverage, so a suite that went green without
asking the service would be reporting on nothing. `AzuriteFixture` starts its own Azurite with
`Testcontainers.Azurite` (needing a running Docker daemon), unless **`AZURITE_CONNECTION`** is set in
the environment, in which case it uses that connection and starts nothing.

**Getting to that emulator is bounded twice, and RE-540 made both bounds decisions.** Under
three concurrent solution-wide runs on Windows this assembly used to come back with thirty failures in
two runs of four, in both arms, and every one of them read as *no emulator* while an emulator was
reachable and a daemon was up with six containers on it. Two causes, neither of them visible from the
message:

| bound | was | is | why |
|---|---|---|---|
| `AzuriteFixture.ProbeDeadline` | 30 s, argued nowhere | **5 min** | the probe is two metadata GETs against loopback, so every second past the first is scheduler; 30 s is ample on an idle box and not on a contended one |
| `AzuriteFixture.StartAttempts` | *did not exist* | **6 fresh containers** | `Docker.DotNet.NPipe`'s `ConnectTimeout` gives a named-pipe connect **ten seconds**, and that is a clock no builder exposes — so the lever is another attempt, not a longer one |
| `AzuriteFixture.StartCeiling` | *did not exist* | **10 min**, backstop only | read *after* the count, so which bound is blamed is never in doubt — it can still cut a run short, and when it does the report says so in those words |

**The second bound is a count and not a clock, and that is a measured correction rather than a
preference.** It was written as a two-minute wall-clock budget first, and under three concurrent
solution-wide runs the budget was spent *entirely by the first attempt* — `StartAsync` makes many
daemon calls and each can lose its own ten seconds — so the report came back `no Docker daemon
answered in 1 attempt(s) over 120s` and a second attempt was never made. A budget one attempt can
exhaust is a single-attempt deadline wearing a retry's name.

**Which leaves the backstop able to fire first, and that is written down rather than argued away.**
Six attempts of the measured 120-plus seconds each overrun ten minutes somewhere around the fifth, so
`StartCeiling` can and does end a run with attempts still owed. What the ordering buys is not that
this cannot happen but that it is never *reported* as something else: `AzuriteFixture.AfterFailedAttempt`
is the one place either bound is read, it reads the count first, and a run the backstop truncated says
so — because `3 of 6` with nothing after it reads exactly like the wall-clock defect above. That
ordering is now a pure `internal` function precisely so a guard can drive it; when it lived inside the
private retry loop, reversing two lines reintroduced the defect with every test still green.
`StartCeiling` also bounds the teardown of a failed attempt, which goes over the same starved transport
and could otherwise spend the budget it exists to clean up after. And the two bounds together are held
against the CI job that runs them: `apps-ci.yml`'s `playground` job is `timeout-minutes: 20`, 15 of
which these two can now consume, and a job killed by its own timeout uploads no test results at all.

**And the obvious fix would have been the wrong one.** Testcontainers' own wait strategy carries
`Timeout = 01:00:00`, so an hour was never reached and lifting it would have changed nothing. Each
attempt builds a **fresh** container — once `StartAsync` has created one, Testcontainers holds its id,
so re-starting the same object asks after the same corpse for every attempt left — and nothing is
passed to `StartAsync` as a cancellation token, because a first-ever start pulls the image and killing
a cold pull would be a failure the fixture invented rather than one it survived.

A start failure is retried only when a second ask could go differently: the transport shapes
(`TimeoutException`, `OperationCanceledException`, `IOException`), plus
`DockerContainerNotFoundException` — the container was created and was gone by the time the wait
strategy read its logs. That last one is the daemon *answering*, which is why the predicate names one
exception rather than `DockerApiException` wholesale: every other daemon answer (no such image, a port
it cannot bind) says the same thing again and is reported at once.

**The probe, by contrast, is not retried at all, and RE-576 is where that was settled rather than
assumed.** One crossed probe fails every row in the collection at once — thirty of them — so *ask
again* is the obvious lever. It is already pulled one layer down: neither of the option factories the
probe's two clients are built from touches `RetryOptions`, so each GET gets `Azure.Core`'s default
policy — several tries, each under the SDK's own per-try `NetworkTimeout` — and all of them run inside
the one `ProbeDeadline` token, which is the shorter of the two clocks and therefore the one that
decides. A retry at the *fixture* level could only open a fresh token after this one expired, which is
twice the deadline wearing a retry's name — the mirror of the mistake the second bound records, and one
the CI budget above cannot take. The difference between the two bounds is what an attempt is: a fresh
container start is a fresh race against a ten-second clock this code cannot set, where two probe
attempts differ in nothing at all — same connection string, same two GETs, same loaded box. Both halves
are held by a guard, because an argument that rests on an *absent* line needs a row that can see the
line is still absent.

And the failure **reports** are five now, not one: `NoEmulator`, `TooSlow`, `NoDaemon`, `Vanished` and
`Refused` say five different things about what to go and look at, and each leads with the inner
exception's own type and message instead of burying it under a remedy for a different problem. Only
the two where there is genuinely nothing to talk to carry the *start an emulator* remedy — sending a
reader to start one that was already running is what the single message cost.

`Vanished` earned its place the hard way and is worth knowing about before you run several suites at
once: under three concurrent solution-wide runs, one run's thirty failures were entirely this shape —
a daemon reachable throughout, containers created and then removed by something that was not this
fixture. Expect it where several test hosts share one Docker daemon, since each host's Testcontainers
session reaps what it owns when it exits. The cheap answers are to run fewer at once, or to set
`AZURITE_CONNECTION` so no run has to create anything.

`AzuriteFixtureReportTests` pins all of it, carries no trait, and so runs on the `linux-gate` leg
below as well.

**`AZURITE_CONNECTION` and not `PLAY_STORAGE_EMULATOR`, deliberately.** The `PLAY_*` name is a live
configuration key for *both* Lane B services and `Host.CreateApplicationBuilder` reads environment
variables, so exporting it to point this fixture somewhere silently changes what every other row in the
lane sees — measured: one Linux run of `apps/apps.sln` with it exported reddened fourteen
`Rendlio.Playground.Api.Tests` rows whose subject is "no storage configured". A test-only variable in
no service's namespace is the fix, the same call `apps/cli-conformance` makes with `CLI_UNDER_TEST`.

CI needs no plumbing for this: `apps-ci.yml`'s `playground` job runs on `ubuntu-latest`, which has a
daemon, and it runs the whole suite. **`tools/linux-gate` is the one place that cannot** — it mounts
this checkout read-only into `mcr.microsoft.com/dotnet/sdk:10.0` with no docker socket, so nothing can
start a container there. Take the Linux leg's verdict on everything else by excluding the trait:

```bash
pwsh -File tools/linux-gate/linux-gate.ps1 apps -Filter 'Storage!=azurite'
```

To take a Linux verdict on the storage rows *as well*, run the container half by hand on a network an
Azurite is on and point `AZURITE_CONNECTION` at it — `linux-gate.ps1` passes no arbitrary environment
through, so this is a `docker run` of `run-inside.sh` rather than a gate invocation. It is what B2-04b
did before handing off; the finding above is what it found.

Container names are the real ones (`uploads`, `results`) and the fixture does not rename them — a
fixture that could would let the suite pass against names production never uses — so isolation comes
from a GUID job id per row. The queue name *is* per-run, because it is a setting the worker itself
reads: renaming it exercises that seam rather than bypassing one.

**One thing the Azurite rows do not pin: the artefact content type.** `WriteAsync` states
`application/json` for `status.json` (W-OPEN-7) because that port writes one kind of document.
`UploadAsync` carries three — `out.pdf`, `report.json` and the thumbnails — and FS-16 names a type
for none of them, so `AzureJobBlobStore` states none and the service default applies. Whether that is
right is B2-05's call to make and is tracked as a follow-up, not settled here: over the §6 read-only
SAS an `application/octet-stream` is offered as a download rather than rendered, which is the same
consideration that made the `status.json` type worth deciding.

