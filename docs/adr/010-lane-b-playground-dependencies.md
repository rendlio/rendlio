# ADR-010 — Dependencies of the Lane B playground services (`apps/playground-api`, `apps/converter-worker`)

**Status:** accepted (pins land before the services do — see "Why this is ahead of the code")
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

`apps/playground-api/` and `apps/converter-worker/` do not exist yet; `apps/README.md` lists them as
arriving "with their own work items". The pins are here first because central package management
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

Every one of the 44 entries carries `"restriction": "not-in-src"`: none of them may appear in the
graph of a `src/**` project, and `tools/licence-gate` fails with DEP007 the moment one does. That is
the FS-00 §9 property that matters here — the engine has no network and spawns nothing, so an Azure
data-plane client or a container-orchestration library in an engine graph is a defect by
construction, whatever it was for.

`not-in-src` and not ADR-009's tighter `projects-only`, and the reason is mechanical rather than a
preference: `projects-only` requires a non-empty list of repo-relative **project directories**, and
the playground project directories do not exist yet. Naming guessed paths would be worse than not
naming them — a wrong guess is a DEP008 failure on the lane's first PR, and a `projects` entry that
matches nothing is invisible to the gate (there is no staleness check on that list). Tightening to
`projects-only` belongs to the same follow-up that has to extend the licence-service rows, below.

## What still has to land, and why it could not land here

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
   that suggests otherwise — arrives through `Azure.Core` 1.62.0, which depends on MSAL directly. A
   playground project that wants `DefaultAzureCredential` will reference `Azure.Identity` directly
   and needs a pin for it, and that pin is the follow-up's to add under mechanism 1 above; it is not
   a gap in this closure.
2. **Their policy rows are scoped away from Lane B.** ADR-009 recorded all 19 with
   `"restriction": "projects-only"` naming exactly the three licence-service project directories.
   The moment a playground lock file resolves any of them the gate fires **DEP008**, which is the
   containment mechanism working as designed. Extending each row's `projects` list is a one-line
   edit per row — but it needs the playground project directories to exist, for the same reason the
   paragraph above will not guess them.

So the first playground PR still needs a companion M1-queue item, and that item is small,
mechanical, and knowable only once the lane's project directories are real: extend the 19 shared
rows' `projects` lists, tighten these 44 from `not-in-src` to `projects-only`, and pin `Azure.Core`
(regenerating the three licence-service lock files, versions unchanged) if the lane wants it pinned
rather than floating. Filed as a follow-up work item on this one.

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
  `Directory.Packages.props`, an entry in `spec/dependency-policy.json` with the same restriction,
  and a row in the table above — as a small follow-up Chore in the M1 queue, never inside a lane PR.
- **A relicensing of anything in this set fails the build** at DEP011 rather than passing on a stale
  record — from the day a lane lock file names it, which is when the nuspec cross-check can see it.
- **Two Windows-only ids ride along:** `Microsoft.Extensions.Logging.EventLog` and
  `System.Diagnostics.EventLog` arrive with the generic host and are inert on the Linux runner. Same
  category as the App Insights Windows tail ADR-009 records.
