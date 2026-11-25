# ADR-010 — Dependencies of the Lane B playground services (`apps/playground-api`, `apps/converter-worker`)

**Status:** accepted (pins land before the services do — see "Why this is ahead of the code"); the
follow-up this ADR scheduled has landed — see "What still had to land, and what did"
**Context:** FS-00 §5 (dependency licence policy), FS-12 §15.6 (the gate that enforces it),
ADR-007 (`tools/licence-gate`), the house rule in `Directory.Packages.props` ("adding ANY new
package … requires an ADR under `docs/adr/` recording the licence check and the reason the package
is needed"), FS-16 (playground service, private — ops repo) and `apps/README.md` (the lane map, and
its "Dependencies — read this before adding a `PackageReference`" section).

This is one ADR for the whole
Azure-storage / generic-host / OpenTelemetry / Testcontainers family the two FS-16 services pull in.
One document rather than forty-four, for ADR-009's reason — the packages arrive as four
vendor-shaped families whose members are not chosen individually.

## Why this is ahead of the code

`apps/playground-api/` and `apps/converter-worker/` did not exist when these pins landed;
`apps/README.md` listed them as arriving "with their own work items" (both since have — see
"What still had to land, and what did"). The pins are here first because central package management
makes a `PackageVersion` **mandatory** for any `PackageReference`, and the three files that must
change — `Directory.Packages.props`, `spec/dependency-policy.json`, `docs/adr/` — are engine surface
that Lane B may not touch (`apps/README.md` rule 1). A lane PR that referenced an unpinned package
would therefore either be blocked or would have to carry an engine-surface change; filing the lane
PR first "just makes the engine's CI red for everyone", as that README puts it. So the plumbing is an
M1-queue item, reviewed by the engine team, and this is it.

A pin nothing references is still a reviewed pin, not an unchecked one: `tools/licence-gate` polices
the pins file as well as the resolved graph, so DEP003 (no policy entry), DEP004/DEP005 (licence not
allowed / banned family) and DEP006 (banned id) all fire on the pin path
(`tools/licence-gate/README.md` §2). What the pin path cannot do is the nuspec cross-check, which
needs a restored package — DEP011 and DEP013 start covering these ids the day the first lane lock
file names them. `Microsoft.CodeAnalysis.PublicApiAnalyzers` is pinned the same way for the M4
facade, so this is the established shape rather than a new one.

## Decision

Take the vendor package set for each of the four jobs the two services have, and contain it with the
policy mechanism rather than a convention.

| Direct reference | Version | Licence | Why |
| --- | --- | --- | --- |
| `Azure.Storage.Blobs` | 12.29.1 | MIT | Upload and artefact storage (FS-16 §1: upload, artefact download). |
| `Azure.Storage.Queues` | 12.27.1 | MIT | The convert-job queue between the API and the worker. |
| `Azure.Data.Tables` | 12.12.0 | MIT | Job status (FS-16 §1: job status). |
| `Microsoft.Extensions.Azure` | 1.14.1 | MIT | `AddAzureClients` — one credential and one client factory for all three data planes. |
| `Microsoft.Extensions.Hosting` | 10.0.11 | MIT | Generic host for the converter worker, which runs the CLI as a child process (FS-00 §4). |
| `OpenTelemetry` | 1.18.0 | Apache-2.0 | The tracing/metrics pipeline. |
| `OpenTelemetry.Extensions.Hosting` | 1.18.0 | Apache-2.0 | Hosted-service wiring for that pipeline. |
| `OpenTelemetry.Instrumentation.AspNetCore` | 1.18.0 | Apache-2.0 | Request instrumentation for the playground API. |
| `OpenTelemetry.Exporter.OpenTelemetryProtocol` | 1.18.0 | Apache-2.0 | Candidate sink — vendor-neutral OTLP. |
| `Azure.Monitor.OpenTelemetry.Exporter` | 1.8.3 | MIT | Candidate sink — Application Insights. |
| `Testcontainers` | 4.14.0 | MIT | Integration tests against a local container; test-only. |
| `Testcontainers.Azurite` | 4.14.0 | MIT | The Azurite module for those tests; test-only. |

`Microsoft.AspNetCore.App` arrives as a **framework** reference for the API, so — as in ADR-009 — it
contributes nothing to the NuGet graph this policy polices.

### Both OpenTelemetry exporters are pinned, and only one will be referenced

The choice of sink is Lane B's and has not been made. Pinning both costs two extra transitive ids
(`OpenTelemetry.PersistentStorage.Abstractions`, `OpenTelemetry.PersistentStorage.FileSystem` — the
Azure Monitor exporter's offline buffer) and keeps that decision inside a Lane B PR instead of
costing another engine-surface round trip.

This is **not** the case ADR-009 rejected. There, pinning App Insights 3.1.x would have added a
second, entirely unreached telemetry stack *alongside* the 2.x collector it did not replace. Here
there is one pipeline with two candidate exporters, and the one not chosen is a pin that no lock
file will ever name. If B2 picks a sink and the other pin is still unused a milestone later, drop
it: an unused pin is cheap but not free, and removing it is a two-line diff (the pin and its policy
row).

### Versions are what a scratch restore actually resolved

Every version above and in the closure below was read out of the `packages.lock.json` of a scratch
`net10.0` project referencing exactly the twelve direct packages, restored with floating versions to
pick up the latest stable of each. No prerelease. That matters for more than freshness: because the
transitive ids are pinned at the versions that resolution produced, the lane's first restore
resolves this graph rather than a drifted one, and the licence attestations recorded here are the
ones the nuspec cross-check will later verify.

## Licence check

All 44 ids — 12 direct, 32 transitive — are recorded in `spec/dependency-policy.json`, and each
`evidence` field states the SPDX expression read from that package's own `.nuspec` in the local
NuGet cache. Every one of the 44 declares an SPDX **expression** (none needed a licence-file or
`licenseUrl` fallback), and every expression is MIT or Apache-2.0.

| Family | Ids | Licence | Allowed by FS-00 §5 |
| --- | --- | --- | --- |
| `Azure.Storage.*`, `Azure.Data.Tables`, `Microsoft.Extensions.Azure`, `System.IO.Hashing` | 6 | MIT | yes |
| `Microsoft.Extensions.*` host closure + `System.Diagnostics.EventLog` | 17 | MIT | yes |
| `OpenTelemetry*` | 8 | Apache-2.0 | yes |
| `Azure.Monitor.OpenTelemetry.Exporter` | 1 | MIT | yes |
| `Testcontainers`, `Testcontainers.Azurite`, `Docker.DotNet.Enhanced*` (7), `SSH.NET`, `BouncyCastle.Cryptography`, `SharpZipLib` | 12 | MIT | yes |

Nothing in the set is GPL/AGPL/LGPL and nothing matches a banned id pattern. Two ids are worth
naming rather than waving through:

- **`SharpZipLib` 1.4.2 is MIT.** Releases before 1.0 were GPL with a linking exception, which the
  policy bans outright, so the version is part of the attestation and not incidental. It arrives
  through `SSH.NET`, itself transitive via `Testcontainers`.
- **`Docker.DotNet.Enhanced` (7 ids), not `Docker.DotNet`.** Testcontainers 4.14.0 moved to its own
  maintained fork of the Docker daemon client; the pins name what actually resolves.

## Containment

Every one of the 44 entries carries `"restriction": "projects-only"`, and **every one names at
least these six project directories** — this lane's two services, each with its src and its tests,
plus the FS-16 §6 retention job B2-12 added as a third project pair under `apps/playground-api`:

```
apps/converter-worker/src/Rendlio.Playground.Worker
apps/converter-worker/tests/Rendlio.Playground.Worker.Tests
apps/playground-api/jobs/playground-cleanup/src/Rendlio.Playground.Cleanup
apps/playground-api/jobs/playground-cleanup/tests/Rendlio.Playground.Cleanup.Tests
apps/playground-api/src/Rendlio.Playground.Api
apps/playground-api/tests/Rendlio.Playground.Api.Tests
```

**Twenty-five name exactly those six.** The other nineteen widened rather than narrowed, and
every one of them is a **superset** of the block above — a `projects` list here has only ever grown,
and each growth records a directory that actually resolves the id:

| rows | what they add | why |
| --- | --- | --- |
| 12 | `apps/playground-email/tests/Rendlio.Playground.Email.Tests` — **seven in all** | RE-442. These twelve are the whole `Testcontainers` stack — the module, its base package, `Docker.DotNet.Enhanced` (7), `SSH.NET`, `BouncyCastle.Cryptography`, `SharpZipLib` — and B2-13's suite resolves every one of them. Its `src` resolves none, which is why only the test directory joins. |
| 3 | both `apps/playground-email` directories — **eight in all** | `Azure.Storage.Queues`, `Azure.Storage.Common`, `System.IO.Hashing`: B2-13 drains the FS-16 §7 `emails` **queue**, so the queue client and its two transitives reach that service's `src` as well as its tests. No tables and no blob store, which is why `Azure.Data.Tables` and `Azure.Storage.Blobs` stay on the six. |
| 2 | seven **engine** directories — `src/Rendlio.Render.Pdf`, `src/Rendlio.Engine`, `src/Rendlio.Cli`, their three test projects and, since 2026-11-23, `tests/Rendlio.Render.Png.Tests`, whose FS-07 `PNG/pdf-raster-agreement` diff references the PDF emitter to rasterise what it writes — and, since 2026-11-12, `tools/cli-spec`, the FS-10 §8 grammar tool that references the CLI — **fourteen in all** | `Microsoft.Extensions.DependencyInjection`, `Microsoft.Extensions.Logging`: ADR-001 Addendum A §A.7, the one widening in this table that is not onto a lane; the seventh project it said would arrive as `DEP008` did, and the eighth after it; its closing note records both admissions. PdfSharp declares `Microsoft.Extensions.Logging` in all three of its nuspec dependency groups, so the M1 PDF emitter cannot be taken without it and `DependencyInjection` follows it. Both pins left this lane's group for the pins file's *PdfSharp's mandatory transitives* group in the same change; the rows stay this ADR's. |

The five Azure-storage rows also once named an earlier service's three directories; that service was
same five, as "the five ADR-010 rows this lane reaches":

| id | why B3's lane resolves it |
| --- | --- |
| `Azure.Data.Tables` | RE-260 — `Direct`, for the five FS-18 §6 tables |
| `Azure.Storage.Blobs` | ADR-009 §Containment — `Direct`, the FS-18 blob store |
| `Azure.Storage.Queues` | RE-264 — `Direct`, for the FS-18 §4 step 5 `mint-jobs` producer |
| `Azure.Storage.Common` | transitive under both `Azure.Storage.Blobs` and `Azure.Storage.Queues` |
| `System.IO.Hashing` | transitive under `Azure.Storage.Common` |

One row serves both lanes. **Read the cardinals above as of this revision, not as a constant:**
every new lane project directory that resolves one of these ids moves them, in the companion
M1-queue item that adds it — which is what RE-442 did to the "thirty-nine on six / five on nine"
this section read before B2-13 landed.

The moment one of them appears in any other project's lock file, `tools/licence-gate` fails with
DEP008. That is the FS-00 §9 property that matters here — the engine has no network and spawns
nothing, so an Azure data-plane client or a container-orchestration library in an engine graph is a
defect by construction, whatever it was for.

**Two of the 44 are named in engine directories, and that is a ruling rather than a drift.** The
last table row above is the first widening in this ADR that is not onto a lane, and the FS-00 §9
sentence just above is exactly why it needed one: a Lane B id in an engine graph is a defect by
construction *unless somebody decides otherwise on the record*, which ADR-001 Addendum A §A.7 now
does. What is admitted is a DI-and-logging stack, not a network client — the engine still reaches no
network and spawns nothing — and it is admitted because the engine's own chosen PDF library declares
it non-declinable, on a 38-error measurement §A.7 carries. Two consequences for this section:
`Microsoft.Extensions.DependencyInjection` and `Microsoft.Extensions.Logging` are no longer pinned
in this lane's `Directory.Packages.props` group (moving them is what makes the widened row legal —
`No_apps_only_pin_is_scoped_to_an_engine_directory` forbids an `apps/` group's pin from naming a
directory outside `apps/`), and this lane's group label no longer ends "never referenced from `src/`
or `tests/`". Neither weakens the containment of the other 42: they are still `projects-only`, still
named nowhere outside `apps/`, and still DEP008 on arrival anywhere else.

This ADR first shipped the 44 at `not-in-src`, and the reason was mechanical rather than a
preference: `projects-only` requires a non-empty list of repo-relative **project directories**, and
the playground project directories did not exist. Naming guessed paths would have been worse than
not naming them — a wrong guess is a DEP008 failure on the lane's first PR, and a `projects` entry
that matches nothing is invisible to the gate. B2 has since scaffolded both lane services and B2-12
added the retention job, so the paths above are read off the **six** committed lock files those six
directories now carry rather than planned, and the tightening is a narrowing: `not-in-src` still
admitted a Lane B package into a `tests/**` or `tools/**` graph
unnoticed, which `projects-only` does not.

**`apps/converter-worker/` is now named, and this is the widening this section promised.** RE-241
scaffolded the two worker project directories with committed lock files, and RE-358 — the companion
M1-queue item, because `spec/` is not Lane B's to edit — added them to the `projects` list of every
row in this closure: all 44 pinned here, and the 19 shared rows below that the closure reaches
unpinned. **Neither half is mergeable alone, in either order**, and the two assertions that say so
are the pair below: the widening on its own names directories that do not exist, which is
`Every_projects_only_entry_names_a_directory_the_gate_can_see`; the scaffold on its own adds lane
directories no row names, which is
`Every_apps_only_pin_names_every_lane_project_directory_its_group_serves` — the tripwire the
paragraph below describes, firing on 88 pairs exactly as designed. Both live in
`tools/licence-gate.Tests`, which `rendlio.sln` contains, so the red is the engine's CI on every PR
and not the lane's. They therefore have to reach `main` as one fast-forward batch.

**A new project directory under an existing lane root needs this companion item exactly as a new
lane root does.** The paragraph above reads as though the trigger were scaffolding a lane, because
`apps/converter-worker` is what triggered it the first time. B2-12 showed otherwise: it added the
FS-16 §6 retention job as a third project pair under `apps/playground-api` — no new root, no new
pin, no new package — and reddened both assertions anyway, because a lane root's project
directories are *whatever under it has a lock file*, which is the same set DEP008 compares against.
RE-376 is that companion item, and it widened **63** rows onto the job's two directories.

That 63 is the number worth carrying forward, because no one gate asks for it. **Three** things bill
this widening, and each wants strictly more rows than the one before:

- **What the lane resolves** — the job's two lock files resolve 19 ids of this closure: three pinned
  here (`Azure.Storage.Blobs`, `Azure.Storage.Common`, `System.IO.Hashing`) and 16 of the shared
  rows below. Unwidened that is DEP008 on each, in both directories — the 38 findings B2-12's branch
  actually produced.
- **What the widening assertion demands** —
  `Every_apps_only_pin_names_every_lane_project_directory_its_group_serves` holds *every* pin in an
  `apps/`-labelled group to naming *every* project directory under the roots
  that group's `Label` lists, resolved or not. `apps/playground-api` is one of this group's two
  roots, so its **43** pins want both directories — **86** pairs, and only **four** of them
  (`Azure.Storage.Common` and `System.IO.Hashing`, two directories each) are also DEP008 findings.
  **43, and not the 44 entries above**: at the time `Azure.Storage.Blobs` was pinned in another
  lane's group (an earlier service's, since removed), so the assertion did not bill it to this one.
  Its two DEP008 findings were real; they were simply not among the pairs.
- **What the shared rows' census demanded** — a census test in that other lane's own suite, outside
  `rendlio.sln`, held all **19** shared rows to their groups. It was removed with that lane.

The 44 entries and the 19 shared rows are disjoint, so their union is exactly the 63. The bill is
set by the strictest of the three and not by the gate that happens to be red — a companion item
sized from a `licence-gate -- check` run alone comes in **44 rows short**. Widen the whole closure,
then run the lane suites.

The gate has no staleness check on a `projects` entry: DEP008 fires on a project *outside* the list,
so a path matching nothing never participates, and the row reads as scoped to a lane while scoping
its package to nothing at all. That failure is silent and it loosens, so it is asserted instead —
`RealRepositoryTests.Every_projects_only_entry_names_a_directory_the_gate_can_see` fails on any
`projects` entry with no committed `packages.lock.json`, for every `projects-only` row in the policy
and not only this ADR's. Its sibling
`Every_apps_only_pin_is_scoped_to_the_lane_directories_that_may_use_it` holds every `apps/` pin at
`projects-only`, so a future lane pin cannot land at the weaker form.

One thing the tightening gives up has to be re-asserted rather than assumed. `not-in-src` fires on
`ProjectDirectory.StartsWith("src/")` and consults no list at all, so it could not admit a package
into an engine `src/**` graph however the row was edited; `projects-only` has no such floor, because
DEP008 fires only *outside* `projects` — a row that **names** an engine directory makes the gate
silent about exactly what the restriction exists for.
`No_apps_only_pin_is_scoped_to_an_engine_directory` is that floor in test form: every `projects`
entry of every `apps/` pin must be under `apps/`, with the pins read from the `apps/`-labelled item
groups of `Directory.Packages.props` rather than from a literal list, so a further lane directory
needs no edit and an engine one fails on arrival.

## What still had to land, and what did

**Landed.** B2 scaffolded `apps/playground-api`, and the companion M1-queue item this section
called for went in with it: the 19 shared rows' `projects` lists came to name the two playground
project directories alongside B3's three, and these 44 became `projects-only` on the same two — with
the five Azure-storage-family rows on all five of those directories (see "Containment"). RE-241 then
scaffolded `apps/converter-worker`, and RE-358 widened all 63 of those rows onto its two directories
in the same merge window, taking that five-directory set to seven. RE-442 then widened part of the
closure onto `apps/playground-email` and **split** the five: `Azure.Storage.Queues`,
`Azure.Storage.Common` and `System.IO.Hashing` took both of its directories, `Azure.Data.Tables` and
`Azure.Storage.Blobs` took neither. B2-12 then added the FS-16 §6 retention job under
`apps/playground-api` and RE-376 widened 63 of those rows onto *its* two — nine directories now for
that second pair and eleven for the first three, which is the split "Containment" prints. Same
companion-item shape for a new project directory as for a new lane root, which is the paragraph in
"Containment" above. What did **not** land is the pin
half, and the list at the end of this section says why — measured on the lane's committed lock files
rather than assumed.

**The closure arithmetic, re-derived against the lane's real lock files.** The 63 below were read
off a scratch restore, and the lane has since begun to resolve them — so this is no longer a
projection, and the numbers here are measured on the **six** committed lane lock files rather than
estimated, `Project`-type entries excluded. `apps/playground-api/src/Rendlio.Playground.Api`
resolves **18** NuGet ids and **all 18 are in this closure** — 6 `Direct`, 4 `CentralTransitive`,
8 `Transitive`: ADR-009's storage layer reached the API, so `Azure.Data.Tables`, the three
`Azure.Storage.*` members and the shared `Azure.Core` / MSAL chain arrive there, alongside the
three OpenTelemetry ids it references itself. Its test project resolves **36** — those same 18,
plus the engine's own 18-id xunit / Shouldly / test-SDK set. B2-12's retention job reaches **19**
in `apps/playground-api/jobs/playground-cleanup/src/Rendlio.Playground.Cleanup`, every id it
resolves, and **37** — the same 19 beside that test set — in its test project. The worker is **not**
the exception this paragraph called it for two revisions.
`apps/converter-worker/src/Rendlio.Playground.Worker` resolves **17**, every one of them in this
closure and **five of them `Direct`** (`Azure.Storage.Blobs`, `Azure.Storage.Queues`,
`OpenTelemetry`, `OpenTelemetry.Exporter.OpenTelemetryProtocol` and
`OpenTelemetry.Extensions.Hosting`); and
`apps/converter-worker/tests/Rendlio.Playground.Worker.Tests` resolves **62**, of which **44** are
in this closure and 18 are the engine's test set. Its three `Direct` closure ids are the two
storage ids plus `Testcontainers.Azurite`, and that third one is what takes the suite 27 ids past
the worker's own 17: its dependency closure in that lock file is 14 ids on its own — the whole
`Docker.DotNet.Enhanced` family, `Testcontainers`, `SSH.NET`, `BouncyCastle.Cryptography` and
`SharpZipLib` among them. `apps/README.md`'s account of what the worker references is the one that
matches the lock files; the "resolves zero" reading this paragraph carried was never measured.

So DEP008 is no longer armed-and-idle: it has fired. B2-12's two directories were **38 findings**
until RE-376 widened these rows, which makes that widening the thing holding the gate green rather
than a pre-emption of some later day. Both consequences the paragraph above once put in the future
tense have arrived. Because `--require-nuspec` cross-checks a *resolved* package, the cross-check
now covers **26** of these 44 pins — the 25 that `apps/converter-worker`'s suite resolves, plus
`Azure.Data.Tables`, which only the API side reaches — so DEP011 and DEP013 are live for those 26
and still dormant for the other **18**. And the count is now checkable against the lane rather
than only against a scratch restore: the four lock files under `apps/playground-api/` — the
service's two and the retention job's two — resolve **26** distinct ids of this closure (a
different 26 from the pins above: 10 of the 44 pinned here and 16 of the 19 shared), the **six**
under this ADR's two lane roots together reach **45** of the 63 (the 26 pins and all 19 shared),
and outside the closure they add only the 18 ids of the engine's test set — nothing this ADR would
have had to pin. There is no upstream drift to report yet, and the 18 closure ids no lane lock file
resolves are exactly the 18 pins the cross-check is dormant for: the pin is what keeps each of them
from arriving at an unreviewed version on the day something does reference it.

The closure of the twelve direct packages is **63** ids at the versions pinned above — 12 `Direct`
plus 51 transitive — so 44 of it is pinned here and the other **19** are not:
`Azure.Core`, `System.ClientModel`, `System.Memory.Data`,
`System.Security.Cryptography.ProtectedData`, `Microsoft.Bcl.AsyncInterfaces`,
`Microsoft.Identity.Client`, `Microsoft.Identity.Client.Extensions.Msal`,
`Microsoft.IdentityModel.Abstractions` and eleven shared `Microsoft.Extensions.*` members. All 19 are
were first resolved by the earlier service's lock files (that service was later removed), and they
mechanisms:

1. **Sixteen of them cannot be pinned** (the other three — `Microsoft.Extensions.Hosting.Abstractions`,
   `Microsoft.Extensions.Logging.Abstractions`, `Microsoft.Extensions.Options.ConfigurationExtensions` —
   ADR-009 already pinned, and the lane shares those as they stand).
   Pinning an id that an existing lock file resolves transitively is
   `NU1004` — *"transitive dependency `X` moved to be centrally managed invalidated the lock
   file"* — and it fails that lane's locked-mode restore. It is the management flip that invalidates
   the lock file, not the version, so there is no safe version to choose; the fix is a lock-file
   regeneration in every lane tree that resolves the id. **`Azure.Identity` itself is not in this closure**, and
   that is worth stating because it is the id one expects to find: none of the five Azure-family
   packages pinned above declares a dependency on it, and `Microsoft.Identity.Client` — the member
   that suggests otherwise — arrives through `Azure.Core`, which depends on MSAL directly at both
   the versions this tree resolves (1.55.0 declares MSAL 4.83.1, 1.62.0 declares 4.84.2).
   Nor is that a gap: a playground project that wants `DefaultAzureCredential` must **not**
   reference `Azure.Identity` for it. `Azure.Core` 1.62.0 ships
   `Azure.Identity.DefaultAzureCredential` itself, so referencing both makes every use of the type
   `CS0433` — measured on the earlier service, which tried exactly that before it was removed. The credential therefore arrives with
   this closure, unpinned, and the follow-up added no pin — see the list below.
2. ~~**Their policy rows are scoped away from Lane B.**~~ **Resolved.** ADR-009 recorded all 19 with
   `"restriction": "projects-only"` naming only the earlier service's three project directories, so
   the moment a playground lock file resolved one the gate would fire **DEP008** — the containment
   mechanism working as designed, and a one-line edit per row that needed the playground project
   directories to exist. They do, and all 19 rows now name them too. The 19 stay unpinned;
   mechanism 1 is unchanged.

So of the four things the companion M1-queue item had to weigh, two landed and two did not:

- **Widen the 19 shared rows** — done, and widened three times since. They do **not** carry one
  list: **8** name eleven directories, **8** name ten, and **3** name nine, the difference being
  which of `apps/playground-email`'s two directories resolves the id (RE-442). All 19 name B3's
  three and all six in "Containment".
- **Tighten these 44 to `projects-only`** — done, and the cardinals are "Containment"'s, which
  holds the authority: **27** on exactly the six directories there, **12** on those six plus
  `apps/playground-email`'s test directory, **2** on nine and **3** on eleven. 27 + 12 + 2 + 3 = 44.
  Two earlier revisions of this bullet — "40 ... and the four", then "39 ... and the five on all
  nine" — were each true of the tree that wrote them and falsified by the next lane directory to
  land. Re-measure this line rather than editing one digit of it.
- **Pin `Azure.Core`** — **deliberately not done, and the lane keeps it floating transitively.**
  All eight playground lock files resolve the id — `Transitive` in each, per the arithmetic above —
  but resolving an id is not the same as needing it pinned. What the pin would cost is **more than
  the NU1004 management flip**, and this is the figure to correct before anyone sizes the item from
  it: the eleven lock files that resolve `Azure.Core` do **not** agree on a version. Five land on
  **1.62.0** — `apps/playground-api`'s two — and six land on
  **1.55.0**: `apps/converter-worker`'s two, `apps/playground-email`'s two and the retention job's
  two. The mechanism is visible in the lock files themselves: `Azure.Storage.Common` 12.28.0
  declares `Azure.Core [1.55.0, )`, which is the floor every one of the eleven inherits, while
  `Azure.Data.Tables` 12.12.0 declares `Azure.Core [1.62.0, )` — so exactly the five graphs that
  contain `Azure.Data.Tables` are lifted, and the six storage-only graphs are not. A single
  `PackageVersion` at 1.62.0 would therefore **move** the worker, the email service and the
  retention job rather than serve them: the flip, plus a version change in six lock files across
  three trees, plus whoever owns those trees signing off the upgrade. Pinning at
  1.55.0 instead would move the other two downward. So the pin stays one M1-queue item with the
  lane owners' sign-off — and it has a version decision inside it, not only a
  regeneration. The same NU1004 mechanism, without the version split, is true of the other 15
  unpinned ids.
- **Pin `Azure.Identity`** — skipped, and correctly: it is not in this closure, and no playground
  project references it. `apps/playground-api/src/Rendlio.Playground.Api` does reference six
  packages — `Azure.Data.Tables`, `Azure.Storage.Blobs`, `Azure.Storage.Queues`, `OpenTelemetry`,
  `OpenTelemetry.Extensions.Hosting` and `OpenTelemetry.Exporter.OpenTelemetryProtocol`, all
  pinned here — and `Azure.Identity` is not among them. Adding the pin speculatively would buy the
  NU1004 cost for an id nothing wants — and the id is one a playground project should never
  reference anyway, because `Azure.Core` 1.62.0 already carries `DefaultAzureCredential` and
  referencing both is `CS0433` (mechanism 1 above).

## Consequences

- **`build.yml` now restores `apps/apps.sln`.** `--require-nuspec` turns "not in the local cache"
  into DEP013, so a package named in an `apps/` lock file but never restored on the runner is a
  failure and not a pass. Until this ADR every package/version pair in `apps/apps.sln` also appeared
  in a `rendlio.sln` project's lock file — `apps/README.md` says so, and says the first B2 package
  the engine does not itself use ends it. These pins are that package set, so the restore line lands
  with them rather than in the Lane B PR that cannot add it.
- **A drifted `apps/` lock file now reddens the engine's CI, not only `apps-ci.yml`.** `RestoreLockedMode`
  is on in CI repo-wide. Keeping lane lock files fresh is the lane's job; the coupling is stated in
  the `Restore` step's own comment so it is discoverable from the failure.
- **Adding a package to this lane still means three edits and no more:** a pin in the repo-root
  `Directory.Packages.props`, an entry in `spec/dependency-policy.json` with the same restriction —
  `projects-only`, naming the lane project directories that may resolve it — and a row in the table
  above, as a small follow-up Chore in the M1 queue, never inside a lane PR.
- **A relicensing of anything in this set fails the build** at DEP011 rather than passing on a stale
  record — from the day a lane lock file names it, which is when the nuspec cross-check can see it.
- **Two Windows-only ids ride along:** `Microsoft.Extensions.Logging.EventLog` and
  `System.Diagnostics.EventLog` arrive with the generic host and are inert on the Linux runner. Same
  category as the App Insights Windows tail ADR-009 records.
