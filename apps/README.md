# `apps/` — Lane B services (M2)

`apps/` is the M2 service lane's own top-level directory in the engine monorepo (FS-00 §4). It
holds the playground service; it holds no engine code and never will.

**The online playground is closed, and nothing here is deployed.** Three parts are still in use: the
Dockerfiles in `converter-worker/` build the release's container image, and `cli-conformance/` with
`stub-cli/` checks the command line's contract. The rest of this page describes the service as it was
built.

**Contracts of record for everything here:** FS-16 (playground service), FS-10 (the CLI seam),
`schemas/compat-report.v1.schema.json` (the report), and `PARALLEL-WORK-2026-10-07` in
`Rendlio/ops` (the lane seams — normative).

## The lane map

| Directory | Team | Lifetime | What it is |
|---|---|---|---|
| `apps/playground-api/` | B2 (playground) | permanent | the FS-16 HTTP surface: upload, job status, artefact download |
| `apps/converter-worker/` | B2 (playground) | permanent | the queue worker that runs the `rendlio` CLI as a child process (FS-00 §4, FS-16 §1) |
| `apps/playground-email/` | B2 (playground) | permanent | the FS-16 §1 `playground-email` ACA Job: drains the §7 `emails` queue and sends the `playground-report` message through Postmark |
| `apps/playground-telemetry/` | B2 (playground) | permanent | the FS-16 §9 metric contract — names, labels and recorder — shared by the API and the worker above and by the jobs |
| `apps/stub-cli/` | B2 (playground) | **temporary — deleted at swap day** | a contract-exact stand-in for the CLI while M1 builds the real engine |
| `apps/cli-conformance/` | B2 (playground) | permanent | the CLI-seam contract suite. Outlives the stub: it is what proves swap day |
| `apps/playground-samples/` | B2 (playground) | permanent | the FS-16 §3.3 sample gallery: the public sample workbooks, and the release-time tool that converts them with the worker image's own CLI |

All seven exist today. `apps/playground-api/` is the FS-16
§3 host as of B2-07 — the error envelope, the §3.3 sample gallery, the §3.1 kill switch and the
first rung of the two POST ladders — plus the §3.2 status route as of B2-09, whose blob reads and
SAS minting sit behind two ports awaiting their Azure adapter; B2-08 landed the §3.1 ladder in full
and B2-10 the §3.4 one, which is the same ladder under a second route.
`apps/converter-worker/` is the FS-16 §4 queue consumer and the whole of §5 as of B2-05 and B2-14 —
B2-04 landed the status documents, the child-process invocation, the exit-code mapping, the hard
kill, the poison path and the tmpfs lifecycle (steps 1–4 and 9), B2-05 adds the row C3 thumbnail
run, the step 6 artefact uploads, the step 8 `emails` enqueue and the §3.1 corpus opt-in copy, and
B2-14 adds step 7's report-aggregate metrics. All of it runs against four ports —
`IJobQueue`/`IJobBlobStore`/`IEmailQueue`/`ICorpusInbox`. The first two have their
`Azure.Storage.Queues`/`Azure.Storage.Blobs` adapters as of B2-04b, exercised against a real Azurite;
the `emails` and corpus adapters are still ahead of us. The ports stayed either way: every §5 branch
is a queue or blob state, and a suite that needed a container to assert them would be run rarely and
trusted less.
`apps/playground-email/` is the FS-16 §7 consumer of that queue as of B2-13 — the message contract,
the one-email-per-job rule, the `playground-report` template, the Postmark request and the image —
behind one port, `IEmailQueue`, whose `Azure.Storage.Queues` adapter landed at RE-442 with the
policy widening the dependency paragraph below describes. It is a lane root of its own and **not** a subdirectory of
`apps/converter-worker/`, which is where the B2 plan put it; the reason is measured rather than
preferred and is in that lane's own README under "Why this is its own lane root".
`apps/playground-telemetry/` is the FS-16 §9 table as of B2-14: ten metric names, their label sets,
the `System.Diagnostics.Metrics` recorder behind them and the `PLAY_OTEL_*` settings. **It is a
sibling lane directory rather than a project under one of the two services, and that is a
supply-chain constraint rather than a preference** — a new project directory under
`apps/playground-api/` or `apps/converter-worker/` reddens
`tools/licence-gate.Tests`'s `Every_apps_only_pin_names_every_lane_project_directory_its_group_serves`
until all 44 of ADR-010's `spec/` rows name it, which is an M1-queue item. It resolves **zero** NuGet
packages, so `DEP008` has nothing to fire on either; each host wires its own OTLP exporter. That
project's README has the whole argument.
`apps/playground-samples/` is the FS-16 §3.3 sample gallery as of B2-17: the three public sample
workbooks, and the release-time tool that converts them with the **same CLI the worker image
carries** (rows C1 and C3 of `CONFORMANCE.md` §1) and writes both forms of the
gallery document — the host-free one the API embeds and the §3.3 one with absolute URLs.
`apps-publish.yml` runs it against the CLI lifted verbatim out of the image it is about to push, as
a gate, and uploads the tree as an artifact. **It is a sibling lane directory for the same
supply-chain reason `apps/playground-telemetry/` is**, and it resolves zero NuGet packages too.
**The upload is not in this repository.** Publishing the tree into the public-read `samples`
container with long-lived cache headers needs Azure data-plane access engine-repo CI does not have
and must not acquire — deploys run from `Rendlio/ops` through its own identities (`AZURE-CI-WIRING`
§8), and the CI service principal holds no role on the playground resource group until a human
grants one. So B2-17 is deliberately half a pipeline: this repository produces the artifact and
proves it is publishable, and an ops-repo workflow uploads it, resolves the gallery for that
container's origin and sets `PLAY_SAMPLES_BASE_URL` on the API revision to match. That lane's README
carries the four steps. The committed gallery document was replaced with real engine output on 2026-12-04 for the two
samples the engine converts cleanly (`apps/playground-api/README.md`, "The sample gallery"); the
release-time regeneration still waits for swap day, when the flip
is coordinated with B1.
Review routing for all seven is the block at
the end of `.github/CODEOWNERS` — per-directory lines, never a bare `/apps/` catch-all
(CODEOWNERS is last-match-wins, and a catch-all would claim directories it should not). The team
slugs in that block are placeholders, exactly like the `@rendlio-…` handles the rest of the file
carries; the real slugs are decided once at kickoff and substituted in one edit. **A GitHub team
without write access to the repo is silently ignored by CODEOWNERS**, so creating the teams is
part of substituting the slugs, not a later step.

## Rule 1 — the engine's surface is not ours

`PARALLEL-WORK-2026-10-07`, binding: the engine's `src/`, `tests/`, `spec/` and the FS-01..FS-13
texts under `docs/FS/` belong to the M1 queue **exclusively**. A Lane B PR that touches any of them
is rejected on sight, whatever it fixes.

Anything this lane needs from the engine contract — a flag, a report field, a changed exit code —
is a **spine RFC to the M1 team** (FS-00 §14), never a local patch and never an improvised
addition to the stub. That is not bureaucracy: the CLI seam is the only thing holding the two lanes
together while they are built in parallel, and a contract that either side can edit unilaterally is
not a contract.

Conversely `apps/` is ours: engine reviewers are never pulled into a PR that touches only this
tree.

## The `PLAY_*` environment namespace

`RENDLIO_*` is the **engine's** family (FS-00 §2, FS-10 §7). This lane's own switches live in
`PLAY_*` and are ops-internal: `PLAY_CLI_CONVERT`, `PLAY_CLI_DIAGNOSE`, the FS-16 kill switch, and
the stub's test hooks `PLAY_STUB_EXIT` / `PLAY_STUB_SLEEP_MS` (CONFORMANCE.md §3). The suite's own
`CLI_UNDER_TEST` / `CLI_UNDER_TEST_KIND` are in the same category.

Two consequences worth stating: a `PLAY_*` variable can never collide with an engine-defined one,
and the real CLI reads none of them — so "the hooks are inert on the real binary" needs no test.

The one `RENDLIO_*` variable this lane sets is `RENDLIO_SANDBOX=1`, which is the engine's own
playground-hardening switch (FS-10 §7, FS-12 §16) and is set on every conformance row.

## Where tests live

Tests and jobs live **inside** their lane directory, not in a top-level `tests/`:

```
apps/cli-conformance/Rendlio.CliConformance.Tests/
apps/converter-worker/tests/
apps/playground-api/tests/
apps/playground-telemetry/tests/
```

Two reasons. The repo's `tests/` tree is M1-exclusive under rule 1, so a Lane B suite could not go
there. And a fifth top-level `apps/<x>/` directory for tests would fall outside the CODEOWNERS
block above and route this lane's reviews to the engine lead.

Test suites here get the same `Given_When_Then` method-name relaxation the root `.editorconfig`
grants `tests/**` and `tools/*.Tests/**`; it is in `apps/.editorconfig`, which weakens nothing else.
Its two sections cover both layouts above — `apps/<lane>/tests/**` and `apps/<lane>/*.Tests/**` —
so a new lane needs no `.editorconfig` of its own.

## Dependencies — read this before adding a `PackageReference`

Central package management is repo-wide, and it is policed:

- Versions come from the root `Directory.Packages.props`. Project files carry **no** `Version`
  attribute (`ManagePackageVersionsCentrally`, plus transitive pinning).
- `tools/licence-gate` reads **every** `packages.lock.json` in the repo — this lane's included,
  direct dependencies and transitive alike — against `spec/dependency-policy.json`, and runs in
  `build.yml` on every PR. A package with no policy entry fails the build.
- Both of those files are in `spec/` and the repo root: **engine surface, M1-only under rule 1.**

Therefore: **this lane may reference only packages that are already pinned *and* already recorded.**
A new package is a three-part change to files we may not touch — a root pin, policy rows for the
package *and its whole transitive closure*, and an ADR under `docs/adr/` — so it goes through an
M1-queue item **before** the Lane B PR that references it. Filing the lane PR first just makes the
engine's CI red for everyone.

**Sometimes there is a fourth part, and it is easy to miss.** `--require-nuspec` cross-checks each
package's declared licence against the copy in the runner's NuGet cache, so a package named in an
`apps/` lock file but never restored is `DEP013`, not a pass. `apps/apps.sln` at first needed no
restore line of its own, and the reason was checkable rather than hopeful — every package/version pair in the conformance suite's lock file also
appears in a `rendlio.sln` project's lock file, so `dotnet restore rendlio.sln` already warms all of
them. **ADR-010 is what ends that, and `build.yml`'s restore line lands with it** rather than in the
lane PR that cannot add it: ADR-010 pins the first B2 packages the engine does not itself use
(`Azure.Storage.*`, `Microsoft.Extensions.Hosting`, `OpenTelemetry*`, `Testcontainers*`), so
`build.yml` already restores `apps/apps.sln` — inert until the first playground project references
one of those pins, and correct from that moment on. **That moment has arrived**: B2-11 gave
`apps/playground-api/src/Rendlio.Playground.Api` a `PackageReference` to `Azure.Data.Tables` for the
FS-16 §8.2 rate-limit counters, so that restore now warms a package the nuspec cross-check reads. Two consequences for this lane.
`RestoreLockedMode` is on in CI, so a drifted lock file under `apps/` fails the **engine's** restore
and not only `apps-ci.yml` — restore the lane solution and commit the lock file with any
`PackageReference` change. And the B2 set is pinned *and* recorded ahead of the services that will
use it, so referencing one of those ids is a lane-local PR; check what is available in the
`apps/playground-api + apps/converter-worker` group of the root `Directory.Packages.props` before
assuming a package needs an M1-queue item at all. The 19 shared ids ADR-010 §"What still had to
land" could not cover — `Azure.Core` and the `Microsoft.Extensions.*` abstractions — reach this lane transitively and unpinned, and their `projects-only`
rows now name the FS-16 §6 retention job's two project directories —
`apps/playground-api/jobs/playground-cleanup/src/Rendlio.Playground.Cleanup` and
`…/tests/Rendlio.Playground.Cleanup.Tests` — beside `apps/playground-api`'s own two and
`apps/converter-worker/`'s two. That is **all nineteen**, so a playground project resolving one is
no longer `DEP008`. Those directories are a floor and not the whole list, and the floor is the
durable half: **all nineteen name at least the floor, and every entry beyond it is a directory
whose lock file resolves the id.** Read the cardinals off `spec/dependency-policy.json` rather than from here,
because the next lane directory to land moves them — as of this revision three of the nineteen
carry exactly the floor, eight add `apps/playground-email`'s test directory and eight add both of
its directories, which is RE-442 below. All nineteen and not merely the sixteen the job actually
resolves, because widening only the rows a gate reports red leaves the rest short of their group.
What a companion item on this side owes is all nineteen in one change, every group alike.
B2-04b is the item that spent `apps/converter-worker/`'s share of it: the worker takes
`Azure.Storage.Blobs` and `Azure.Storage.Queues`, its suite takes those plus
`Testcontainers.Azurite`, and `licence-gate check --require-nuspec` is clean on all of it. B2-14
takes three more ids from the same widened tree — the OpenTelemetry ones the FS-16 §9 exporter needs —
and is clean through the same gate.
**What still needs a companion M1-queue item is every lane project directory no row names
yet**, and that is a wider net than it reads: RE-358 closed `apps/converter-worker/`'s two, and
RE-376 closed the retention job's two, which were a new project *directory pair under an existing
root* rather than a new lane root — the gate compares whatever under that root carries a lock file,
so both cost the same item. The first `Azure.Storage.*` reference from a directory no row names is
`DEP008`, and `build.yml` runs the gate on every PR, so filing that PR first would make the
**engine's** CI red for everyone. Widen those `projects` lists in the change that adds the
directory, never after it — and size the widening from
`Every_apps_only_pin_names_every_lane_project_directory_its_group_serves`, which wants **every** pin
in the lane's `Directory.Packages.props` group named against the new directory, not only the ids the
lane actually resolves.
**`apps/playground-email/` was the last directory in that state and no longer is** — B2-13 landed
it on zero Lane B pins, its host arriving on the same `FrameworkReference` and its queue sitting
behind a port, and RE-442 then widened 31 rows and added its `Azure.Storage.Queues` reference in one
change. Two things that change is worth remembering for: the widening is bigger than the direct
reference (`Testcontainers` alone brings `Docker.DotNet.Enhanced` and six satellites, `SSH.NET` and
`SharpZipLib`), so compute it from the regenerated lock files rather than from a reading of the
graph; and the tripwire in `tools/licence-gate.Tests` —
`Every_apps_only_pin_names_every_lane_project_directory_its_group_serves` — does **not** cover a
lane whose ids all come from another group's pins, because it derives its lane roots from the
`apps/` `ItemGroup` `Label`s. Measured on that widening: removing one entry left the assertion green
and `DEP008` caught it. For such a lane the gate is `DEP008`, which is the same `build.yml` run
either way.

One divergence inside the lane is worth knowing before it surprises someone, and it does **not**
follow the lane roots: eleven lock files resolve `Azure.Core` and they land on **two different
versions**. `1.62.0` in `apps/playground-api`'s service and suite, because `Azure.Data.Tables` 12.12.0 declares `Azure.Core [1.62.0, )` and lifts every graph
that contains it; `1.55.0` in `apps/converter-worker`'s two, `apps/playground-email`'s two **and in
the retention job under `apps/playground-api/jobs/playground-cleanup/`**, whose graphs are
storage-only and stop at the `Azure.Core [1.55.0, )` floor `Azure.Storage.Common` 12.28.0 declares.
So do not read the split off the directory tree — one lane root holds projects on both versions, and
the test is whether the project's graph reaches `Azure.Data.Tables`. All eleven are gate-clean (the
id is `projects-only` and deliberately unpinned; see the `Directory.Packages.props` note on
`NU1004`) and both versions carry `DefaultAzureCredential`, so nothing is broken — but the
credential's behaviour is a shared assumption resolving to two versions, which is worth pinning the
day a project needs it to be. Note that pinning it is not a no-op regeneration: one
`PackageVersion` moves six of the eleven lock files off the version they resolve today (ADR-010,
"What still had to land, and what did").

**What is still true, and is the trap a new shared library falls into:** `projects` lists are per
project DIRECTORY, and
`tools/licence-gate.Tests`'s `Every_apps_only_pin_names_every_lane_project_directory_its_group_serves`
requires every `apps/` pin to name every directory under its lane roots that holds a committed
`packages.lock.json` — whether or not that project references anything.
`RestorePackagesWithLockFile` is repo-wide, so a NEW project under `apps/playground-api/` or
`apps/converter-worker/` reddens the **engine's** CI on the day it is created, with 43 unwidened
pairs per directory — one for each pin of that group — and no `PackageReference` anywhere in
the diff. B2-14 put `apps/playground-telemetry/` at lane-root level for exactly that reason. A new
project under an existing lane root needs the M1-queue item **in the same merge batch**; a new lane
root does not.
And one thing needs no item at all, only knowing: a project wanting `DefaultAzureCredential` must
**not** reference `Azure.Identity` for it. `Azure.Core` 1.62.0 ships
`Azure.Identity.DefaultAzureCredential` itself and arrives with `Azure.Data.Tables`, so
referencing both makes every use of the type `CS0433` (measured).

The practical effect is a bias toward the BCL, and it is a healthy one: the conformance suite's
JSON-Schema validator, PDF cross-reference reader and PNG decoder are all in-repo and BCL-only, for
exactly this reason. `apps/cli-conformance/Rendlio.CliConformance.Tests/JsonSchemaValidator.cs` is a
copy of the engine's own test helper — copying a test helper is not linking engine code, and it
avoids coupling this solution to the engine's.

`apps/` also inherits the root `Directory.Build.props` in full: warnings-as-errors,
`AnalysisLevel latest-Recommended`, the culture analyzers as errors, `InvariantGlobalization`,
committed lock files, and the `Platform=AnyCPU` pin (**never pass `-p:Platform=…`** — it overrides
the pin and splits the output tree in two). Do not add an `apps/Directory.Build.props` that weakens
any of it.

## `[B2-OPEN-6]` — decided: a standalone `apps/apps.sln`, not a filter on `rendlio.sln`

The B2 plan names "a solution filter `apps.slnf`". A `.slnf` can only filter projects that are
already **members** of the solution it filters, so that spelling requires adding every apps project
to `rendlio.sln` — and that membership has three consequences nobody asked for:

1. every apps project joins the engine's `build-test` job (`dotnet build/test rendlio.sln`);
2. `tools/test-gate` fails with `TRN007` ("results for an assembly the manifest does not declare")
   until `spec/test-assemblies.json` — an M1 file — is edited;
3. apps lands under the engine's `dotnet format rendlio.sln` gate and its SBOM.

**Decision for this lane: `apps/apps.sln` is a real, standalone solution** listing only apps
projects, and the plan's `apps.slnf` is read as "the lane's own solution entry point". The lane's
CI is `.github/workflows/apps-ci.yml`; the engine's `build.yml` still runs on every PR, so an
apps PR is checked by both and neither workflow needs to know about the other.

**One solution per lane, not one for all of `apps/`.** `apps/apps.sln` lists the B2 projects and
nothing else. `apps-ci.yml` follows from it — one job per lane solution, added
to the shared workflow rather than forked into a second one ("add a job, do not fork the workflow",
that file's own header). So the lanes never wait on each other's restore, and a red lane names
itself in the check list.

If the M1 lead prefers `rendlio.sln` membership after all, that is an M1-queue change (it edits
`spec/test-assemblies.json` and `rendlio.sln`), not a Lane B one.

## The stub, and how it goes away

`apps/stub-cli/` compiles to a binary named **`rendlio`** (pinned `AssemblyName`, so the worker's
child-process invocation line is byte-identical against stub and real CLI) implementing exactly the
FS-10 surface the worker uses, under FS-10 §1's product-segment grammar — `rendlio sheets <command>`,
with `rendlio --version` the one form that stays top-level and anything else a usage error (exit 3).
Zero NuGet dependencies, by design.

```
dotnet run --project apps/stub-cli -- sheets convert in.xlsx -o out.pdf --report report.json
```

behaves per the FS-10 §4 exit-code table, writes a schema-valid `report.json`, emits a parseable
placeholder PDF, and acknowledges `RENDLIO_SANDBOX=1`. A clean convert reports no warnings and
exits 0.

**Rules of the stub:**

1. The stub never grows behaviour FS-10 does not define. A flag or report field the playground
   turns out to need is a spine RFC to the M1 team, never an improvised stub addition.
2. Any stub change must keep `apps/cli-conformance` green — the suite is the contract, the stub is
   just its cheapest implementation.

**Provenance.** `rendlio-stub.csproj` and `Program.cs` came from
`Rendlio/ops` `bootstrap/apps/playground/stub-cli/` and were applied without a behaviour change of
their own.
The bootstrap source predates this repo's style gate, so it needed conforming: braces on every
statement (`IDE0011`), explicit types where the type is not on the line (`IDE0008`), disposing the
stdin stream (`CA2000`), and two top-level local constants renamed to camelCase (in a top-level
program `const string StubVersion` is a *local*, so the root `.editorconfig`'s
`locals_are_camelcase` rule applies).

**The bootstrap file is where `Program.cs` began; it is not a source to re-sync it from.** Behaviour
has landed on top of it since, each change deliberate and this repository's own — taking the
bootstrap copy again would silently revert the lot. The third column is the point: what makes the
stub trustworthy is that these are asserted against the binary, not that the file still resembles
one in another repository, which nothing in this tree can check.

| Since | What moved | Held by |
|---|---|---|
| RE-484 | `engine.name` in the report, and the stderr summary banner beside it, became `Rendlio Sheets` | `SummaryLineTests` for the banner; the schema `const` and `SchemaValidatorSelfTests` for the report field |
| RE-642 | FS-10 §1's product segment — the usage text, `rendlio --version` accepted at the top level, two new usage errors, and the argument offset | row T13's `no-product-segment` case for a bare verb; `BinaryUnderTestTests`' top-level `--version` case for the flag |
| RE-1040 | an unknown `--sheets` name refuses as invalid *input* rather than invalid *usage*: same message, the other arm of exit 3 | row T15 |
| RE-1037 | FS-10 OPEN-10's refusal of a `--pages` selection naming a page the document has not got — a new exit-3 branch and its message | row T16 |
| RE-1037 | the report's `options` echo onto FS-10 §7.1's own keys: `timeoutSeconds`, and `maxMemoryBytes` in bytes with `null` for "no cap in force" | `AssertTheLimitsAreEchoedInTheFS10Spelling`, from rows T1 and T2, for the two keys and the byte unit |

Read that as a list, not as a count. A row joins it in the same commit that moves the stub's
behaviour and adds the gate holding it, so the next one to land needs a row here and nothing
re-counted anywhere.

**Swap day** (bootstrap README §3, CONFORMANCE.md §5). Two steps, and the first one is months
earlier than the second:

1. ~~When the engine lands `F-PARSE-diagnose`, point `PLAY_CLI_DIAGNOSE` at the real binary~~ —
   **done, 2026-11-12 (RE-255).** Diagnose needs parsing and reporting only, no layout or emit, so
   diagnose jobs went real long before convert can; the stub has shrunk to convert-only. It cost
   what this step said it would cost: no worker code changed, two config values
   (`PLAY_CLI_CONVERT=/opt/rendlio/rendlio`, `PLAY_CLI_DIAGNOSE=/opt/rendlio-real/rendlio`) and an
   image rebuild. `apps-ci.yml` gained the real-CLI conformance leg in the same commit —
   CONFORMANCE.md §5 records which rows it keeps and which three it declines, and why declining
   them was the only honest way to arm it.
2. Swap day itself: run `apps/cli-conformance` against the real CLI
   (`CLI_UNDER_TEST=<real binary>`, `CLI_UNDER_TEST_KIND=real`) with every CONFORMANCE.md §2 row
   green — including the `[OPEN]` rows, which must be resolved first (§4). Then flip the worker
   image to the real publish output, and **delete `apps/stub-cli/` in the same PR**, its
   CODEOWNERS line with it. A stub that lingers past swap day silently becomes the thing CI tests
   instead of the product.

   **The flip is a build argument, prepared 2026-11-23 (M2 release prep).** The worker
   Dockerfile takes `CLI_SOURCE=stub|real` (default `stub`): both the stub and the engine CLI are
   published in its build stage, and the last step of that stage copies whichever the argument
   names into the directory that lands at `/opt/rendlio`. Nothing else in the image changes with
   the value — not the path, not PATH, not the uid, not the worker — and the final stage records
   it as the label `io.rendlio.cli-source`. So:

   - `apps-publish.yml` builds with `--build-arg CLI_SOURCE=stub` today, stated on its build line;
     swap day changes that word to `real`, sets `CLI_UNDER_TEST_KIND=real` in
     `Dockerfile.conformance` and the `--kind` of the sample generator, deletes `apps/stub-cli/`
     with its COPY and publish lines and the argument's default, and drops the second
     `PLAY_CLI_*` path — all in one PR, all of it already spelled out in the Dockerfile's boxes.
   - `.github/workflows/release.yml` builds the same file with `--build-arg CLI_SOURCE=real` on
     **every version tag** — plus `RENDLIO_VERSION` and `SOURCE_DATE_EPOCH`, the two release
     stamps — refuses the result unless the label says `real`, and derives the product image
     `ghcr.io/rendlio/sheets` from it (`apps/converter-worker/Dockerfile.sheets`: `/opt/rendlio`
     lifted verbatim, the bare binary as ENTRYPOINT per DOCKER-REGISTRY-DECISION §6.4 Option A,
     SHA-256 of the CLI compared across the two images). The swap-day build is therefore
     exercised on every tag before the day it is made the default — and the product image never
     depends on swap day having happened, because the product image is built from the real CLI by
     construction.

## The images this lane publishes

Internal images are named after the app (FS-16 §1, FS-00 §2) — the product image is the only one
named after the product — and **GHCR is the registry of record** (FS-00 §2); nothing here may push
to Docker Hub. Every build context is the repository ROOT, because central package management puts
the pins in the root `Directory.Packages.props` and the SDK in the root `global.json`, and each of
these Dockerfiles keeps its own `<dockerfile>.dockerignore` beside it so the lane's ignore rules
stay in the lane's tree.

| Image | Dockerfile | Published by | Tags |
|---|---|---|---|
| `ghcr.io/rendlio/converter-worker` | `apps/converter-worker/Dockerfile` | `apps-publish.yml`, job `worker-image` | `:<sha>` always, `:latest` from `main` |
| `ghcr.io/rendlio/playground-api` | `apps/playground-api/Dockerfile` | `apps-publish.yml`, job `playground-api-image` | `:<sha>` always, `:main` from `main` |
| `ghcr.io/rendlio/playground-cleanup` | `apps/playground-api/jobs/playground-cleanup/Dockerfile` | `apps-publish.yml`, job `playground-cleanup-image` | `:<sha>` always, `:main` from `main` |
| `ghcr.io/rendlio/playground-email` | `apps/playground-email/Dockerfile` | `apps-ci.yml`, job `playground-email-image` | `:<sha>` and `:main`, from `main` |

Two Dockerfiles in this tree are deliberately **not** rows above. `Dockerfile.sheets` builds the
product image `ghcr.io/rendlio/sheets`, and `release.yml` publishes it on a version tag rather than
either lane workflow doing it. `Dockerfile.conformance` builds the CLI-conformance runner that
`apps-publish.yml` gates the worker with; it is a local tag and is never pushed anywhere.

`playground-email` publishes from the PR workflow and the other three from the publish workflow, and
that split is history rather than a rule: `apps-ci.yml`'s header introduces its publishing job as
the one thing sitting just inside its no-credentials line, "spelled out so it cannot be read as a
precedent for anything else", so the API and cleanup images went to `apps-publish.yml` when they
were armed (RE-1140). Moving the email image to join them is a separate change nobody needs yet.

**The split decides what "only from main" has to look like, so the three properties below are that
workflow's and not the lane's.** `apps-publish.yml` is started only by a push to `main` or an
operator dispatch, so a pull request cannot reach a push step there at all and the step needs no
condition of its own — which is what lets that file forbid one. `apps-ci.yml` runs on every pull
request, so its publish step carries
`if: github.event_name == 'push' && github.ref == 'refs/heads/main'`, and **that line is the only
thing standing between a pull request and a GHCR push. Do not "align" it by deleting it.** It
re-points `:main` unconditionally inside that guarded step rather than under a ref test of its own,
for the same reason. Nothing in this tree holds that job's shape, either: the one source file naming
it reads a trigger-row comment and says nothing about how the push is gated.

Three properties hold for the three images `apps-publish.yml` publishes, and each is asserted rather
than described — `WorkerImageTests`, `ApiImageTests` and `JobImagePublishTests` each hold their own
image's job:

- **The gates run before the push.** A red smoke leaves the registry untouched, so no step in a
  publishing job may carry `continue-on-error` and no push step may carry an `if:` — an `if:` there
  is how a red gate publishes anyway, and that file's trigger is what makes forbidding one safe.
- **A moving tag only ever moves from `main`.** The commit sha is the immutable handle a revision
  pins; the moving tag — `:latest` for the worker, `:main` for the two the ops repo's Bicep
  parameters default to — is re-pointed inside the push step, under a ref guard.
- **No secret, and none is coming.** GHCR authenticates with the built-in `GITHUB_TOKEN` and the
  `packages: write` permission. This one holds for the email image too: there is no cloud login in
  either workflow and there must not be one.

## Deploys

Nothing in this repo deploys anything. `apps-ci.yml` has no `azure/login`, no secrets and no vault
access, and it must stay that way — deploys run from `Rendlio/ops` under its own `gh-ops-main` /
`gh-ops-pr` identities (AZURE-CI-WIRING §8), and Bicep lives in `ops`, never in the
public-at-M2 engine repo.

**Publishing an image is not deploying**, and the paragraph above is not weakened by the table
before it: a pushed image is inert until an ops-repo resource points a revision at it. Nothing in
either workflow reaches a subscription.
