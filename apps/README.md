# `apps/` — the converter worker and the command-line contract

The online playground is closed, and nothing here is deployed. Its own services (the HTTP API, the
e-mail job, the retention job and the sample gallery) have left the tree; their last state is in the
history. What stays is what the release and the engine's CI still use:

| Directory | What it is | Why it stays |
|---|---|---|
| `apps/converter-worker/` | the worker that runs the `rendlio` command as a child process, and its Dockerfiles | `release.yml` builds the product image `ghcr.io/rendlio/sheets` out of them |
| `apps/cli-conformance/` | the contract suite of the command line (`CONFORMANCE.md`) | `apps-ci.yml` runs it against the real command on every pull request |
| `apps/stub-cli/` | a stand-in with the same contract | the suite's second leg, and the default CLI of the worker image |
| `apps/playground-telemetry/` | the metric names and labels the worker uses | the worker references it |
| `apps/testing/` | one source file the worker's storage tests link | see its README |

**Contracts of record:** FS-10 (the command line), `schemas/compat-report.v1.schema.json` (the report)
and `apps/cli-conformance/CONFORMANCE.md`. FS-16, the specification of the playground service, was
never published; comments here still cite its sections.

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

Tests live **inside** their lane directory, not in the top-level `tests/`:
`apps/cli-conformance/Rendlio.CliConformance.Tests/`, `apps/converter-worker/tests/` and
`apps/playground-telemetry/tests/`. `apps/.editorconfig` gives them the same `Given_When_Then`
relaxation the root gives `tests/**`, and weakens nothing else.

## Dependencies — read this before adding a `PackageReference`

- Versions come from the root `Directory.Packages.props`. Project files carry **no** `Version`.
- `tools/licence-gate` reads **every** `packages.lock.json` of the repository, this tree's included,
  against `spec/dependency-policy.json`, in `build.yml` on every pull request. A package with no row
  fails the build (`DEP008` when the row does not name the project's directory).
- With `--require-nuspec` the gate also reads each package's own licence in the package cache, so
  `build.yml` restores `apps/apps.sln` too. A package that was never restored is `DEP013`, not a pass.
- A new package is therefore a pin, a policy row for it **and for everything it brings**, and a note
  under `docs/adr/`. ADR-010 is the note for what is here now.
- A new project directory under `apps/converter-worker/` must be named in every row of the
  `apps/converter-worker` group of `Directory.Packages.props`, whether or not it references anything
  (`Every_apps_only_pin_names_every_lane_project_directory_its_group_serves`).

The practical effect is a bias toward the BCL: the conformance suite's JSON-Schema validator, PDF
cross-reference reader and PNG decoder are all in this repository and use nothing else.

`apps/` inherits the root `Directory.Build.props` in full. Do not add an `apps/Directory.Build.props`
that weakens any of it, and never pass `-p:Platform=…`.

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
     `Dockerfile.conformance`, deletes `apps/stub-cli/` with its COPY and publish lines and the argument's default, and drops the second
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

## The images

`apps/converter-worker/Dockerfile` builds the worker image. `release.yml` builds it on every version tag
with `CLI_SOURCE=real` and derives the product image `ghcr.io/rendlio/sheets` from it
(`Dockerfile.sheets`). `apps-publish.yml` can publish the worker image itself, `:<sha>` always and
`:latest` from `main`; it is off until the repository variable `APPS_PUBLISH_ENABLED` is set. GHCR is
the registry of record (FS-00 §2). `Dockerfile.conformance` is a local test image and is never pushed.

`WorkerImageTests` holds three properties: the checks run before the push, a moving tag moves only from
`main`, and no secret is used beyond the built-in `GITHUB_TOKEN`.

Nothing in this repository deploys anything.
