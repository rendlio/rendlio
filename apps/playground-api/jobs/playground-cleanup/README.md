# playground-cleanup

The playground's one-hour retention promise, enforced. An Azure Container Apps **Job** on cron
`*/15 * * * *`, no ingress and no queue: it opens the two FS-16 §6 blob containers, deletes every
blob older than the TTL, reports the count and exits.

**Spec of record: FS-16 (private, ops repo).** This README is the operator-facing half; where the
two disagree, FS-16 wins. The three sentences this job exists for:

> **§1** `playground-cleanup` | ACA Job, cron `*/15 * * * *` | none | Azure Storage
>
> **§6** Retention ≤ 1 h: Azure Blob lifecycle-management policies have one-day granularity, so the
> `playground-cleanup` ACA Job runs every 15 min and deletes every blob under `uploads/` and
> `results/` with `LastModified` older than 60 min.
>
> **§9** `rendlio_play_cleanup_deleted_blobs_total` — counter, no labels.

`AZURE-CI-WIRING §8` says the same thing from the infrastructure side: "the TTL is enforced by the
`playground-cleanup` job … deleting blobs older than 60 min, with a 1-day lifecycle rule as
backstop". The lifecycle rule is the backstop, not the mechanism — a one-day granularity cannot
express an hour.

---

## Layout

```
apps/playground-api/jobs/playground-cleanup/
  src/Rendlio.Playground.Cleanup/          # the console app the image runs
  tests/Rendlio.Playground.Cleanup.Tests/  # the FS-16 §13 play-ttl-cleanup row, against Azurite
  Dockerfile                               # the ACA Job image; USER 10001
  Dockerfile.dockerignore                  # so the repo-root build context stays four paths
  README.md                                # this file
```

Nested under `apps/playground-api/` rather than given a fifth top-level `apps/<x>/` directory: the
`.github/CODEOWNERS` block routes Lane B review per directory, and a new top-level one would fall
through to the engine lead. Both projects belong to `apps/apps.sln`, the B2 lane solution — **not**
to `rendlio.sln`, whose test gate takes its per-assembly floors from `spec/test-assemblies.json`
(`apps/README.md`, "[B2-OPEN-6]").

The **ops half is not here.** The ACA Job resource, its cron, its managed identity and its role
assignment are Bicep in `ops/infra/play/job-cleanup.bicep` (B2-15). This repository holds the code,
the tests and the image.

One thing that half has to get right, because nothing on this side can check it: **the account this
job sweeps must have blob soft-delete and blob versioning off.** With a `deleteRetentionPolicy` on
the blob service the delete is a soft delete — the job reports the blob gone, the counter advances,
a subsequent `GET` is a `404`, and the caller's workbook is still on the account and restorable for
the length of the retention period. With versioning on it is worse: the delete leaves the prior
version addressable by version id, which the `IncludeSnapshots` this job deletes with does not
cover. Either way FS-16 §6's "≤ 1 h" quietly stops being true while every signal the job emits says
it holds. Both are off by default in ARM, so a Bicep-deployed account starts correct — the failure
mode is a later and entirely reasonable data-protection change to the storage account turning the
retention promise into a delete marker with no gate anywhere going red. (The portal's create wizard
does enable blob soft-delete, so an account made by hand starts wrong.) The job does not check it
itself, deliberately: reading the blob service properties is an account-level operation outside the
blob-data role a delete loop is granted, and widening that role so the job could inspect its own
account would buy one log line at the cost of the smallest permission set in the lane.

---

## What it does, precisely

1. Reads its settings from the environment and refuses to start on anything malformed.
2. Takes one threshold for the whole run: `now − ttl`, floored to a whole second.
3. For each of `uploads` and `results`, in that order, lists every blob.
4. A blob whose `LastModified` is **after** the threshold is left alone without a second request.
5. A blob whose `LastModified` is **at or before** it is deleted with an `If-Unmodified-Since`
   condition set to that same threshold — so the age is re-checked **by the service, at the moment
   the delete lands**.
6. Reports per-container counts and the run total, and exits.

Steps 5 and 6 are the whole of the concurrency argument, and they are worth stating plainly:

- **Safe beside live conversions.** Listing and deleting are two round trips. If a conversion writes
  the very blob the listing called expired, the service answers `412` and the job counts it as
  retained. There is no window a client-side re-read would close that this does not.
- **Safe beside a second instance.** A blob another run removed first comes back `404` from
  `DeleteIfExistsAsync`, which is counted, not failed.
- **Idempotent by construction.** Nothing is remembered between runs. A second run over the same
  containers finds the same blobs minus the deleted ones, and deletes nothing.

`samples` and `corpus-inbox` are **never** swept, whatever the age of what is in them: `samples` is
the FS-16 §3.3 public-read gallery, seeded once and read forever, and `corpus-inbox` accumulates by
design (FAMILY-CONTRACTS). The two lists are constants in `PlaygroundContainers` and a test holds
them against each other, so a third container cannot arrive by way of a widened glob.

---

## Settings

Every name is in the `PLAY_*` namespace — `RENDLIO_*` is the engine's family (FS-00 §2), and this
lane's operational flags are ops-internal (`apps/README.md`).

| Variable | Required | Default | What it is |
|---|---|---|---|
| `PLAY_STORAGE_ACCOUNT` | one of the two | — | The storage account name. Selects the **deployed, keyless** shape: the endpoint is built from the name and authenticated with the job's managed identity. |
| `PLAY_STORAGE_CONNECTION` | one of the two | — | A full connection string. **Development only** — Azurite. The deployed account runs with `allowSharedKeyAccess: false`, so there is no key to put here. |
| `PLAY_TTL_MINUTES` | no | `60` | How old a blob must be before it is deleted. |

**Exactly one** of the two connection settings may be set. Both, or neither, fails the start rather
than picking one — a deployment carrying both has one of them by mistake, and guessing which would
decide silently whether a key is in play. A variable set to the empty string counts as unset, which
is how Container Apps hands an unconfigured value through.

`PLAY_STORAGE_CONNECTION` is parsed at start-up as well, by the SDK, which is the only thing that
can parse it. A value it refuses — `UseDevelopmentStorage=ture`, say — exits `2` like any other
unusable setting, naming the key and the kind of failure but never the value: it is the one setting
in this table that can carry a key, so neither this job nor the SDK's own message is allowed to
repeat it into the log. A connection string that parses and is merely wrong is not a start-up
failure and cannot be one — establishing that takes a request, and it arrives as exit `1`.

`PLAY_TTL_MINUTES` is validated as a whole number of minutes in `1 … 60`. The **ceiling is a reading
of the spec, and a deliberate one**: FS-16 §6 states the retention as an upper bound ("≤ 1 h"), so a
configured `120` would keep this job green while doubling the window the playground promises. It is
refused at start-up instead, loudly, and relaxing it is one edit here if FS-16 ever moves the bound.

Bicep (B2-15) seeds `PLAY_STORAGE_ACCOUNT` and `PLAY_TTL_MINUTES`. It must not seed the third.

---

## Exit codes

An ACA Job schedule can see nothing else, so all three are listed.

| Code | Meaning |
|---|---|
| `0` | The sweep ran. It may have deleted nothing, raced another instance, found no container at all, or been cut short by `SIGTERM` — those are outcomes, not failures. |
| `1` | Storage failed: the request was refused, or the managed identity could not get a token. The next quarter-hour's run tries again. |
| `2` | The job could not start — a missing, malformed or contradictory setting. It never reached storage. |

The work item asks for "non-zero only on storage errors", and the contrast it draws is with the
benign outcomes in row `0`. A configuration error is not one of those and is not a run outcome
either, so it has its own code rather than being folded into either side.

`SIGTERM` is handled rather than fatal: the token reaches the delete loop, what was already deleted
is reported, and the next run picks up the rest. That costs nothing because the predicate keeps no
state.

---

## What it logs

Counts, container names, and clock readings. **Never a blob name.** Blob names under `uploads/` and
`results/` begin with a job id, which identifies a caller's upload, so a job id is content-derived
and stays out of the log — including on the failure path, where a `RequestFailedException` is
reported by status and error code rather than by its message. A test asserts it: the end-to-end row
writes a blob under a GUID job id and requires that the id appear nowhere in the output.

```
playground-cleanup: start ttlMinutes=60 auth=managed-identity threshold=2026-08-25T21:15:00Z
playground-cleanup: uploads considered=12 deleted=9 retainedYoung=2 retainedModified=1 alreadyGone=0 undatable=0
playground-cleanup: results absent
playground-cleanup: done deleted=9 considered=12 cancelled=no rendlio_play_cleanup_deleted_blobs_total+=9
```

## The metric

`rendlio_play_cleanup_deleted_blobs_total` — a `System.Diagnostics.Metrics` counter with no labels,
advanced once per blob at the moment the delete is acknowledged. FS-16 §9's name is used verbatim
rather than an OpenTelemetry-native one that an exporter would render into it, because a dashboard
is built against the wire name.

**There is no exporter yet, and that is deliberate.** The root `Directory.Packages.props` pins both
candidates (OTLP and Azure Monitor) precisely so that choosing one stays a lane-local decision;
making it here, in the smallest component that has an opinion, would make it by accident. The
counter exists and is observable from the moment this job runs — the suite reads it through a
`MeterListener` — and wiring a sink is a later, separate edit.

## `RateLimits`, and why this job does not purge it

The work item offers an option: "also purge `RateLimits` rows older than 48 h (§8.2) **if B2-11
delegated it**". **It did not delegate it — it kept it — so this job does not sweep that table.**

B2-11 landed the purge inside the API, at
`apps/playground-api/src/Rendlio.Playground.Api/RateLimiting/RateLimitPurgeService.cs` ("FS-16 §8.2's
'rows purged after 48 h', as a timer inside the API"), and that file records the division of labour
in its own words: the rows "have no user … the only thing that has to be true of them is that they
stop existing", putting the sweep beside the code that writes them "keeps the table's whole lifecycle
in one file's worth of reading", and — explicitly — "the lane README states this so B2-12 does not
land a second sweep over the same table". This job's schedule exists for artefacts a user was made a
retention promise about; those rows are not that.

So the condition the work item attaches to the option is simply not met, and that is the whole
argument. Two smaller facts sit behind it and neither is the reason: the table is Table Storage
rather than blobs, so sweeping it here would add `Azure.Data.Tables` to a job whose entire dependency
surface is one package (the *lane* already carries it — `Rendlio.Playground.Api.csproj` — but this
job does not, and that is the surface that would grow); and a second sweeper would be a duplicate
scan of a small table, which `RateLimitPurgeService` documents as harmless rather than as damage. If
the division of labour is ever reversed, the sweep arrives here as a second listing and a second
tally, and the shape above takes it without changing.

---

## Running it locally

Against Azurite, never against a cloud account:

```bash
docker run --rm -p 10000-10002:10000-10002 mcr.microsoft.com/azure-storage/azurite:3.34.0

PLAY_STORAGE_CONNECTION='UseDevelopmentStorage=true' \
PLAY_TTL_MINUTES=60 \
dotnet run --project apps/playground-api/jobs/playground-cleanup/src/Rendlio.Playground.Cleanup
```

Build, test and format the lane the way `apps-ci.yml` does:

```bash
dotnet build apps/apps.sln -warnaserror
dotnet test  apps/apps.sln
dotnet format apps/apps.sln --verify-no-changes
```

The image, from the repository root — the context has to be the root because central package
management puts the pins there:

```bash
docker build -f apps/playground-api/jobs/playground-cleanup/Dockerfile \
    -t ghcr.io/rendlio/playground-cleanup:dev .

# What the publish then asks of it: uid 10001, and a refusal it can name.
docker run --rm --entrypoint sh ghcr.io/rendlio/playground-cleanup:dev -c 'id -u'   # 10001
docker run --rm --read-only ghcr.io/rendlio/playground-cleanup:dev; echo "exit $?"
# playground-cleanup: configuration rejected: neither PLAY_STORAGE_ACCOUNT nor
# PLAY_STORAGE_CONNECTION is set, so there is no storage to sweep. …
# exit 2
```

**On a box whose TLS is intercepted that build fails, and not because of anything in it.** The
restore inside the container is handed a nuget.org certificate reissued by a local scanning proxy
whose root only the host trusts, and dies with `NU1301: … The remote certificate is invalid …
PartialChain`. `tools/linux-gate` hits exactly this and works around it by exporting the machine's
trusted roots into its container; a build here can do the same by adding two lines to a throwaway
copy of the Dockerfile:

```dockerfile
COPY host-roots.pem /roots.pem
ENV SSL_CERT_FILE=/roots.pem
```

They stay out of the committed file deliberately — CI and GHCR have an unintercepted view of the
network, and a shipped image that trusted a developer's proxy root would be worse than an
inconvenient one.

### The suite and the emulator

The storage rows take Azurite as given rather than starting it. They run in three places with three different ideas of what a
container is — a developer's `docker run`, the `apps-ci` service container, and
`tools/linux-gate`'s SDK image, which has no Docker daemon at all — so a Testcontainers rung would
work in two of them and redden the third for a reason unrelated to the platform difference that gate
exists to find.

With no emulator answering, those rows **skip**, with the `docker run` line above in the skip
reason. Skipping is the wrong default on its own, so it is paired: `apps-ci.yml` sets
`CLEANUP_REQUIRE_STORAGE=1`, and `StorageCoverageTests` then fails the run rather than letting the
suite go green over an absent emulator. Two more rows hold the other ends of that — no test may
carry an ad-hoc `Skip`, and no storage row may be a plain `[Fact]`.

`CLEANUP_REQUIRE_STORAGE` is deliberately outside the `PLAY_*` namespace: that family is the
service's operational switches, and this is the suite's own configuration — the same category as the
conformance suite's `CLI_UNDER_TEST`.

### The lane's credential scan reads this job too

Being nested under `apps/playground-api/` is not only a CODEOWNERS arrangement. The lane's
`LaneCredentialTests` greps every committed text file beneath that root for the shapes that carry
storage key material — account keys, SAS signatures, endpoint-and-key connection strings — so this
job's files are in that walk, which is the right answer: the guard exists precisely for the work
item that lands an Azure adapter with a connection string in reach.

This job's start-up refusals, though, are refusals *about* connection strings, and a suite that
could not write a malformed one down could not test them. So the deliberately-fake shapes are
gathered in `tests/Rendlio.Playground.Cleanup.Tests/NotCredentials.cs`, and that one file is named
in the scanner's exemption list — the same treatment the scanner already gives its own source. Two
consequences worth knowing before adding a row:

- **`CleanupJobTests.cs` is still scanned**, and the lane asserts that it is. A credential-shaped
  literal belongs in `NotCredentials.cs` or nowhere.
- **The exemption is a path, not a prefix.** Widening it to `jobs/**` would silently un-guard every
  future job in this lane, so the lane has a row that fails if an entry stops naming one committed
  file. A second job that needs the same room adds its own file and its own line.

---

## Where the image is published

`.github/workflows/apps-publish.yml`'s `playground-cleanup-image` job builds this Dockerfile from
the repository root, runs the smoke above against what it built, and only then pushes
`ghcr.io/rendlio/playground-cleanup` — GHCR is the registry of record (FS-00 §2). Two tags:
`:<sha>` on every run of that workflow, and the moving `:main` tag only when the run is on `main`,
which is the tag the ops repo's `cleanupImage` parameter defaults to. The push authenticates with
the built-in `GITHUB_TOKEN` and the workflow's `packages: write` permission; **there is no secret to
provision and none is coming.**

The order is the point, and it is this workflow's standing rule: everything that can say "this image
is wrong" runs before the push, so a red smoke leaves the registry untouched. The smoke is the
unconfigured run — the only question an image with no account and no emulator can be asked — and it
requires the documented exit code and a refusal that names both connection settings, not merely a
non-zero exit. `JobImagePublishTests` holds the job to all of that, and finds it by the Dockerfile
it builds rather than by its name, so a rename cannot quietly un-pin it.

**Publishing an image is not deploying.** The ACA Job resource, its cron, its managed identity and
its role assignment are ops-repo Bicep; nothing in this repository reaches a subscription, and the
image is inert until a job resource points at it.

---

## What this job's original item could not finish, stated rather than left to be discovered

### The licence gate

`tools/licence-gate` scopes every Lane B package to an **exact list of project directories**
(`spec/dependency-policy.json`, `"restriction": "projects-only"`). The two directories above are new,
so until they are added to those lists the gate reports `DEP008` for `Azure.Storage.Blobs` and its
closure — in `build.yml`, which runs on every pull request.

Measured on this branch rather than estimated, and it is red in two places:

- `dotnet run --project tools/licence-gate -- check` reports **38 findings, all `DEP008`, and
  nothing else** — the 19 package ids the two new lock files resolve, × the 2 new project
  directories.
- `dotnet test rendlio.sln` reports **5 failures, all in `licence-gate.Tests`, and nothing else**:
  four are "the gate exits 0 against the committed repo", and the fifth is
  `RealRepositoryTests.Every_apps_only_pin_names_every_lane_project_directory_its_group_serves`,
  which is the stricter half of the same rule — **every** pin in an `apps/` group must name every
  project directory under the lane roots that group's `Label` lists, whether or not the lane has
  resolved it yet. `apps/playground-api` is one of that group's roots, so its 44 pins want the two
  new directories too.

The union is **60 policy rows** — the playground group's 44 pins plus the 16 shared ids the closure
reaches transitively and unpinned. Every one of the 60 already has a row with a recorded licence, so
the fix adds no row, resolves no new package and changes no licence decision: it appends two paths
to 60 `projects` lists.

That is the mechanism working, not a gap, and ADR-010 §Containment prescribes the fix for exactly
this case: "Its directories join these two the same way, in the lane PR's companion M1-queue item."
Rule 1 forbids this lane from editing `spec/`, and the companion cannot land first either —
`RealRepositoryTests.Every_projects_only_entry_names_a_directory_the_gate_can_see` fails on a
`projects` entry with no committed `packages.lock.json`, and until this PR lands there is none. So
the order is: this PR, then the companion item, which adds

```
apps/playground-api/jobs/playground-cleanup/src/Rendlio.Playground.Cleanup
apps/playground-api/jobs/playground-cleanup/tests/Rendlio.Playground.Cleanup.Tests
```

to the `projects` list of every row those two lock files name, and updates the two directory lists in
`apps/README.md` and ADR-010 §Containment with them.

### GHCR publish — **done**, at RE-1140

Kept as a row rather than deleted, because the reason it was open is the reason it took a second
item. That item asked for the publish "via the apps-publish workflow pattern (B2-06) if present,
else add the job image to that workflow when it exists", and when this job landed it did not exist:
`.github/workflows/` held no workflow that built an image at all. Inventing one here would have been
inventing the pattern B2-06 existed to decide — the tag scheme, the registry login, the gate order —
so this job shipped the `Dockerfile` and the build command and left the publish to whoever settled
that. B2-06 settled it, and RE-1140 added the job: see "Where the image is published" above.
