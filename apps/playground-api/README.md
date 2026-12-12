# playground-api

The public playground surface: an upload goes in, a converted PDF and a compat report come out.
An Azure Container Apps app behind Cloudflare, .NET 10 minimal API, C# — no exceptions, per the
spec.

**Spec of record: FS-16 (private, ops repo).** This README is the developer-facing half; where the
two disagree, FS-16 wins. Related specs that *are* in this repo: the CLI seam this service drives
in `docs/FS/FS-10-cli.md`, the report shape in `schemas/compat-report.v1.schema.json`, and the
architecture and dependency rules in `docs/FS/FS-00-architecture.md`.

This is Lane B. It is **not** the engine: nothing here ships inside `Rendlio.Sheets` or `rendlio`, nothing
here is reachable from `src/`. A clean convert reports no warnings and exits 0.

---

## What is here, and what is not

B2-07 landed the host every later endpoint plugs into: the §3 error envelope, the §3.3 sample
gallery, the §3.1 kill switch, and the first rung of the two POST ladders. B2-09 added the §3.2
status route on top of it, B2-11 the §8.2 app-layer rate limit as step 3 of those ladders,
B2-08 the whole of the §3.1 conversion ladder — all twelve steps, the upload, the §4 queue message
and the §9 counters — and B2-10 the §3.4 diagnose ladder, which is that same ladder. B2-09a then
landed the Azure adapters underneath the status route, so that route now serves too.

| Route | Status | Notes |
|---|---|---|
| `GET /v1/samples` | **complete** | FS-16 §3.3. Static JSON. No Turnstile, no rate limit beyond Cloudflare's, no queue. Answers with the kill switch on. |
| `GET /v1/conversions/{jobId}` | **complete** | FS-16 §3.2 and §3.4. The whole resolution, the whole body and the whole SAS policy, reading the §6 containers with the app's managed identity. Answers `501 not_implemented` only on a revision with no storage configured. See below. |
| `POST /v1/conversions` | **complete** | FS-16 §3.1, all twelve steps in §3.1's order. `501 not_implemented` on a revision with no storage account — see "The upload ladder". |
| `POST /v1/diagnose` | **complete** | FS-16 §3.4 — the *same* twelve steps, in the same order, with the same codes. Two differences and no others: `mode: "diagnose"` on the queue message, and `options.pdfa` refused. The `done` response carries `reportUrl` only, which needs the worker's `mode` on the record — see "The diagnose ladder" and `[OPEN]` 3. |
| `GET /health` | **complete** | Container probe. Not FS-16; not public API; deliberately outside `/v1/*`. |

Not here yet, and not by omission: the artefact-download side of storage. That is a follow-up, and it
registers in *this* host — through the same seam the storage adapters came in on.

---

## Layout

```
apps/playground-api/
  src/Rendlio.Playground.Api/            # the minimal API
  src/Rendlio.Playground.Api/Samples/    #   samples.v1.json — the §3.3 gallery document
  src/Rendlio.Playground.Api/Jobs/       #   the §3.2 resolution, the job record, the two ports
                                         #   and the Azure adapters behind them
  tests/Rendlio.Playground.Api.Tests/    # the fixture suite (§13 rows)
  jobs/playground-cleanup/               # the §6 retention enforcer — its own README
  Dockerfile                             # ghcr.io/rendlio/playground-api — see "The image"
  Dockerfile.dockerignore                # so the repo-root build context stays seven paths
  README.md                              # this file
```

`jobs/` holds the scheduled work that belongs to this service but is not part of its HTTP surface:
a Container Apps **Job** with its own image and its own lifetime, nested here rather than given a
fifth top-level `apps/<x>/` directory, which the `.github/CODEOWNERS` block does not cover.
`playground-cleanup` is the first — the FS-16 §6 one-hour retention sweep — and it documents its
own settings, exit codes and metric in `jobs/playground-cleanup/README.md`. Its two projects belong
to `apps/apps.sln` alongside the ones above.

The project belongs to `apps/apps.sln`, the B2 lane solution — **not** to `rendlio.sln`. The
engine's test gate derives its per-assembly floors from that solution (`spec/test-assemblies.json`),
so a lane-B test project joining it would put lane-B counts inside an engine gate and redden the
engine's own suite with `TRN007`. See `apps/README.md`, "[B2-OPEN-6]".

Tests are nested under the lane rather than in the repo's `tests/` tree, which is M1-exclusive
(`apps/README.md` rule 1). `apps/.editorconfig` grants that layout the `Given_When_Then` method-name
relaxation.

---

## Build and test

```bash
dotnet build apps/apps.sln -warnaserror
dotnet test  apps/apps.sln
dotnet format apps/apps.sln --verify-no-changes
```

`.github/workflows/apps-ci.yml` runs exactly those on every `apps/**` change, in the `playground`
job. It needs no Azure login and no secret, and it must stay that way.

The fixture suite runs on a quarter of the box, not on all of it: its `xunit.runner.json` sets
`maxParallelThreads` to `0.25x`, and the loopback client and the Kestrel it drives both run on
deadlines this lane chose rather than inherited. Almost every test there boots a real server, so at
xUnit's default of one collection per core this suite alone starts as many hosts as the box has
cores — and on a box running several such suites at once (one per worktree) the first request
of a class was queued past the framework's default timeouts and reported as this lane's correctness,
in a different set of tests every run (RE-483). Both numbers, and the measurement behind each, are
in `PlaygroundServer.RequestTimeout` and `PlaygroundServer.ServerIdleTimeout`. Expect the suite to
be slower here than on an idle box and much faster than it was on a busy one.

The repo-root `Directory.Build.props` applies: warnings are errors, analysis level is
`latest-Recommended`, lock files are committed, `Platform` is pinned to `AnyCPU` (**never** pass
`-p:Platform=…`). **Three NuGet packages** in the service project and no more —
`Azure.Data.Tables` for the §8.2 counters, `Azure.Storage.Blobs` for the §3.1 step 10 upload and
`Azure.Storage.Queues` for the §4 message. The ASP.NET Core shared framework covers everything else:
CORS, the status-code-pages middleware, `System.Text.Json`, the multipart reader
(`Microsoft.AspNetCore.WebUtilities`), `IHttpClientFactory` (`Microsoft.Extensions.Http`) and the
metrics API (`System.Diagnostics.Metrics`). That ceiling is a rule, not a coincidence: the pins and
the licence-policy rows are engine-lane files, so a package that is not already pinned *and* already
recorded for this project is an M1-queue item first (`apps/README.md`, "Dependencies"). All three of
these were, under ADR-010. `Azure.Storage.Blobs` serves the §3.2 route's §6 container
reads as well as the step 10 upload.

**`Azure.Identity` must not be added**: `Azure.Core` ships `DefaultAzureCredential` itself, and
referencing both makes every use of it `CS0433` (measured).

Regenerate and commit `packages.lock.json` with any `PackageReference` change — `RestoreLockedMode`
is on in CI, and a drifted lock file under `apps/` fails the **engine's** restore too.

### The storage-backed tests

`BlobJobStoreTests` and `JobStatusAzuriteTests` read real blobs out of a real blob service. They run
against Azurite, they are **never skipped in CI**, and they skip on a developer box that has no
emulator — with the command that fixes it in the skip reason:

```bash
azurite-blob --silent --location ./artifacts/azurite
# or:  docker run --rm -p 10000-10002:10000-10002 mcr.microsoft.com/azure-storage/azurite:3.34.0
```

`artifacts/` rather than `./.azurite`, because the root `.gitignore` already covers it — an emulator
writes its extents wherever it is pointed, and that should not be a directory `git status` reports.

`PLAYGROUND_API_TEST_STORAGE` points them at an emulator on other ports. It is deliberately outside
the `PLAY_*` namespace — it is a fact about the machine the tests run on, not a switch the service
reads — and it takes an Azurite connection string, `UseDevelopmentStorage=true` being the default.

**And it is the only storage variable the suite reads.** A `PLAY_STORAGE_EMULATOR` or
`PLAY_STORAGE_ACCOUNT` exported into your shell — which "Storage, locally" below tells you to do for
`dotnet run` — is masked out of every host the suite boots, because those two decide whether the
FS-16 §3.2 and §3.1 ports EXIST and would otherwise make `dotnet test` compose something other than
what CI composes. Measured before the mask existed, with the emulator variable exported: 53 of the
192 tests in the six affected classes went red, most of them the conversion ladder's, because the
ambient setting turned the §8.2 rate limiter real and step 3 then spent one shared table quota
across the whole class. A test that means to configure storage still names it and still wins.

The skip is bounded rather than absolute, and the reason is `tools/linux-gate`: every `apps/**` diff
has to pass `linux-gate.ps1 apps` before it is handed on, that container runs no emulator, and a
hard failure would leave every future work item's mandatory gate red for a reason none of them
caused. `apps-ci.yml`'s `playground` job runs Azurite as a service container, and `AzuriteGuardTests`
— which needs no emulator itself — fails if a CI run could ever produce a skip.

### The FS-16 §13 service integration suite

`Integration/` under this suite is the **service integration suite**: all fifteen FS-16 §13 fixture
rows, driven end to end against one real Azurite — the real API on a loopback port, the real §4
consumer beside it, the real CLI as a child process, real blobs in the §6 containers, a real message
on the §4 queue, and the §3.2 status route read back over HTTP.

```bash
docker run --rm -p 10000-10002:10000-10002 mcr.microsoft.com/azure-storage/azurite:3.34.0
dotnet test apps/apps.sln --filter "Suite=integration"
```

Three things are substituted and nothing else is: Cloudflare's siteverify (an
`HttpMessageHandler`, because §13 says "mocked siteverify"), the SAS **minter** (Azurite issues a
user-delegation key only in OAuth mode, so a real signature stays the staging leg's — B2-18/B2-20),
and the §7 `emails` port (the worker has no Azure adapter for it yet). Every other layer is the
deployed one, composed by `PlaygroundApiHost.Build` and `WorkerHost.Build` themselves.

`Integration/fixtures/<fixture-id>/README.md` is the ledger — one directory per row, carrying the
row quoted verbatim and the argument for how the suite drives it. `FixtureLedgerTests` fails the
build if a row has no directory, a directory has no row, a row has no test class, or a test class
sits outside the `Suite=integration` filter or outside the collection that owns the emulator. It
needs no emulator itself, which is the point: those are the assertions that must still hold on the
day storage is missing.

**Two deviations from the B2 plan, recorded rather than silent.** FS-16 §13 puts the fixtures at
`playground/tests/fixtures/`, a path the FS-00 §4 monorepo layout does not have — this tree is the
documented fallback, inside the lane directory and CODEOWNERS-covered, with the fixture ids kept
exactly. And the plan said "Testcontainers/Azurite" where this suite takes an **already-running**
emulator: `tools/linux-gate`'s container mounts no Docker socket and runs this same solution, so a
Testcontainers rung would paint that mandatory gate red on every later change here. Same
emulator either way; only who starts it differs. `Integration/fixtures/README.md` carries both.

**Two rows run behind a stub CLI hook until swap day** — `play-hostile-zipbomb` and
`play-timeout-file` — because the FS-01 fixtures they name live under `spec/fixtures/SEC/`, which
this lane may not read from. The hooks are the two CONFORMANCE.md §3 documents, and they are named
in those rows' own READMEs rather than here: they are the CLI's, not settings this service reads,
and `LaneDocumentationTests` holds this file to the ones it does. They reach the child through
`CliRunner`'s environment parameter and never through this process's environment: the deployed
worker scrubs `PLAY_*` out of every child by design, and its own suite asserts that it does. Each of
those two READMEs carries a `## Swap day` section, and `FixtureLedgerTests` checks that no other row
claims one.

**Sharing, and why it is not laziness.** A row's assertions share one composed stack
(`SharedStacks`), because a stack is two hosts plus a set of Azure SDK clients whose connections
live until the process ends. Building one per assertion put forty-six of them against one emulator
and the run degraded until a POST that normally answers in milliseconds stalled past the caller's
hundred-second timeout — measured: nineteen minutes and three lost rows, against two minutes for the
same forty-six assertions afterwards. What a §13 row varies is the INPUT, not the composition, so
the sharing costs no coverage; what it does cost is that anything counted has to be counted per JOB,
which is what `ServiceStack.GrantsFor` and `RecordingEmailQueue.BodiesFor` are for. Three rows keep
a stack of their own and say why: `play-rate-limit-11th` (the counter table IS its subject),
`play-killswitch-body` (it mutates a setting on a running server) and `play-poison-message` (it
drives the dequeue ladder by hand).

**The promote gate, and its two legs.** `--filter "Suite=integration"` selects exactly these rows,
which is the selection an ops workflow uses to promote `play-staging` to `play-prod`. The wiring is
the ops repo's — this repository has no subscription access and must not acquire one — and what
lives here is the suite, its selector, and the test that keeps a row from falling outside the
selector by accident.

The gate has two questions and therefore two legs. The **in-process** leg is the whole table and
answers "does this build satisfy §13"; it runs on every pull request. The **deployed** leg points the
same selector at a base URL and answers "does the revision actually on staging still answer the way
§13 says" — which no in-process composition can answer, because a suite that boots its own host is
testing the assembly rather than the revision. It takes one environment variable carrying one base
URL and **no credential**, which is a requirement rather than a nicety: CI here has no subscription
access. The price of that is real and is written down rather than glossed — without a Turnstile token
no upload can be accepted at a live service, so the deployed leg asks the three rows that refuse at
or above FS-16 §3.1 step 5 and the other twelve skip with a reason saying what would make them run.
`Integration/fixtures/README.md` carries the variable, the three rows and the argument for each; it
is deliberately not repeated here, because that variable is the SUITE's and this file documents the
ones the service reads.

---

## Running it locally

Nothing in the local loop has to touch Azure, and nothing in it needs a real secret. With no storage
setting the FS-16 §8.2 rate limiter allows every request and says so once at startup, and both POST
routes answer `501 not_implemented` because steps 10 and 11 have nowhere to go, as does
`GET /v1/conversions/{jobId}` for every identifier alike — see "Storage, locally" below for pointing
them all at one Azurite instead. The Turnstile secret is
`TURNSTILE_SECRET_KEY`; locally it takes Cloudflare's **published** always-passes test value, and
with no value at all every upload is refused `403 turnstile_failed`.

```bash
dotnet run --project apps/playground-api/src/Rendlio.Playground.Api

# The whole ladder, locally: Azurite for the blob and the queue, Cloudflare's published test secret.
PLAY_ENABLED=true \
PLAY_STORAGE_EMULATOR="UseDevelopmentStorage=true" \
TURNSTILE_SECRET_KEY=1x0000000000000000000000000000000AA \
  dotnet run --project apps/playground-api/src/Rendlio.Playground.Api
```

The app listens on **port 8080** — the Bicep seed's `targetPort`, so the container and the local
loop agree. Override with `ASPNETCORE_URLS` if 8080 is taken.

```bash
curl -s http://localhost:8080/health
# {"status":"ok","service":"playground-api","version":"1.0.0"}

curl -s http://localhost:8080/v1/samples

# The §3.1 ladder. 501 with no storage configured; 202 with the Azurite line above.
curl -s -X POST http://localhost:8080/v1/conversions \
  -F file=@book.xlsx \
  -F turnstileToken=XXXX.DUMMY.TOKEN.XXXX \
  -F 'options={"pdfa":false}'
# {"jobId":"2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90","statusUrl":"/v1/conversions/2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90"}

# The §3.4 ladder: identical fields, and a statusUrl on the CONVERSIONS path — §3.4 polls the same
# route. Swap `false` for `true` above and this one is 400 bad_options.
curl -s -X POST http://localhost:8080/v1/diagnose \
  -F file=@book.xlsx \
  -F turnstileToken=XXXX.DUMMY.TOKEN.XXXX \
  -F 'options={"pdfa":false}'

# 501 with no storage setting — locally there is no blob service to read.
curl -s http://localhost:8080/v1/conversions/2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90
```

`GET /health` takes no auth, reads nothing, and returns no data beyond the running build's version.
It is deliberately **not** under `/v1/` — that prefix is the versioned public API grammar on
`https://api.rendlio.com`, the one hosted-API base for the whole suite, and a liveness probe is not
public API.

There is no `appsettings.json`, and there is not meant to be one: every setting is an environment
variable, which is what an ACA revision actually supplies.

---

## The image — `ghcr.io/rendlio/playground-api`

The revision runs this app out of a container, and `apps/playground-api/Dockerfile` is what builds
it. Internal images are named after the app (FS-16 §1, FS-00 §2); the product image is
`ghcr.io/rendlio/sheets` and is not built here. GHCR is the registry of record.

**The build context is the repository root**, not this directory, and it has to be: central package
management puts the pins in the root `Directory.Packages.props` and the SDK in the root
`global.json`, and this project's `ProjectReference` reaches into a sibling lane directory
(`apps/playground-telemetry/`) that a context rooted here could not see at all.
`Dockerfile.dockerignore` beside the Dockerfile is what keeps that context to the seven paths the
build actually copies — BuildKit prefers `<dockerfile>.dockerignore` over the context root's, which
is how a lane keeps its ignore rules in its own tree.

```bash
# From the repository root.
docker build -f apps/playground-api/Dockerfile -t ghcr.io/rendlio/playground-api:dev .

# uid 10001, and the probe the platform will use, from outside the container.
docker run --rm --entrypoint sh ghcr.io/rendlio/playground-api:dev -c 'id -u'   # 10001
docker run -d --read-only --name api -p 127.0.0.1:18080:8080 ghcr.io/rendlio/playground-api:dev
curl -s http://127.0.0.1:18080/health
# {"status":"ok","service":"playground-api","version":"1.0.0"}
docker rm -f api
```

Four properties of the image are worth stating because each is load-bearing:

- **Both bases are pinned by digest**, and they are the same two
  `apps/converter-worker/Dockerfile` pins. A floating tag would make "the same commit produces the
  same image" untrue on the day Microsoft republishes `10.0`.
- **`USER 10001:10001`, and `EXPOSE 8080`.** The uid is what the Container Apps resource names as
  `runAsUser`, and 8080 is `PlaygroundApiHost.DefaultUrls` and the Bicep seed's `targetPort` —
  a disagreement there is an ingress that answers nothing.
- **It starts with no configuration at all.** Nothing is baked in, and nothing needs to be: with no
  storage setting the two POST ladders answer `501` and `GET /health` still answers `200`, which is
  what the publish workflow's smoke asserts. The ASP.NET base image sets `ASPNETCORE_HTTP_PORTS` to
  the same 8080, so a start logs one framework `warn` line about preferring the app's own URL — the
  binding is identical either way.
- **It needs no writable path**, so the `--read-only` above is not a trick: FS-16 §5 asks for
  `readOnlyRootFilesystem`, ACA exposes no `securityContext` for it, and the measured answer is that
  closing that gap here would cost this app nothing.

`.github/workflows/apps-publish.yml`'s `playground-api-image` job builds it, runs that same smoke,
and only then pushes `ghcr.io/rendlio/playground-api` — `:<sha>` on every run of that workflow, and
the moving `:main` tag only from `main`, which is the tag the ops repo's `apiImage` parameter
defaults to. The push uses the built-in `GITHUB_TOKEN` and `packages: write`; there is no secret to
provision. `ApiImageTests` holds the Dockerfile and that job to everything in this section.
**Publishing an image is not deploying**: the ACA app resource, its ingress and its identity are
ops-repo Bicep, and nothing in this repository reaches a subscription.

---

## Settings

All of them are in the `PLAY_*` namespace. `RENDLIO_*` is the **engine's** family (FS-00 §2), and a
service flag can never collide with an engine-defined one. **None of these is a secret and none may
become one** — a credential belongs in Key Vault, never in a service flag.

| Variable | Default | What it does |
|---|---|---|
| `PLAY_ENABLED` | *(unset — closed)* | FS-16 §3.1 kill switch. See below. |
| `PLAY_CORS_ORIGINS` | `https://rendlio.com` | Comma-separated browser origins allowed to call this API. Replaces the default rather than extending it. |
| `PLAY_SAMPLES_BASE_URL` | `https://rendlio.com/samples/` | Absolute base the gallery's asset paths resolve against. Must be https and must end in `/`. |
| `PLAY_STORAGE_ACCOUNT` | *(unset — no storage)* | Storage account **name** — 3 to 24 lowercase letters and digits — holding both the FS-16 §8.2 counter table and the two FS-16 §6 containers, reached with the app's managed identity. The containers resolve to `https://<name>.blob.core.windows.net`. The deployed shape. |
| `PLAY_STORAGE_EMULATOR` | *(unset)* | The developer loop's Azurite connection string, for the table and the containers alike. Refused unless it names the emulator — see below. |
| `PLAY_RATELIMITS_TABLE` | `RateLimits` | The FS-16 §8.2 counter table. Must match what the ops Bicep provisions. |
| `PLAY_JOBS_QUEUE` | `convert-jobs` | The FS-16 §4 queue the accepted job is enqueued onto. Likewise must match the Bicep — see `[OPEN]` 9. |
| `PLAY_RATE_PER_HOUR` | `10` | Requests per wall-clock hour per caller, conversions and diagnoses combined. |
| `PLAY_RATE_PER_DAY` | `30` | Requests per UTC day per caller, likewise. |
| `PLAY_CLIENT_IP_HEADER` | `CF-Connecting-IP` | Header the caller's address is read from. Blank means "the socket address alone". |
| `PLAY_OTEL_ENDPOINT` | *(unset — no exporter)* | The OTLP collector the FS-16 §9 metrics are exported to — its **base** address, absolute `http`/`https`. Over `http/protobuf` the `/v1/metrics` signal path is appended for you. |
| `PLAY_OTEL_PROTOCOL` | `grpc` | Which OTLP transport: `grpc` or `http/protobuf`. |

**One account, one emulator string, and two features reading the pair.** There is deliberately no
third storage variable: the account name is validated once and the blob endpoint is *composed* from
it, so the table and the containers cannot end up pointing at different accounts and an operator has
one name to get right rather than two spellings of it. An account the public-cloud suffix cannot
address — a sovereign cloud, a private endpoint — is therefore not reachable through configuration
today; widening that is a new setting with its own decision, not a second reader bolted onto this
one.

A malformed value **fails the boot**, on purpose: every setting here shapes the response, the CORS
policy, the storage or an abuse-response control for the whole revision, so a bad value is a deploy
mistake and belongs in the startup log rather than in the first request. That covers
`PLAY_CORS_ORIGINS` and `PLAY_SAMPLES_BASE_URL`, a rate limit that is not a positive whole decimal
number (`+10`, ` 10`, `10.0`, `0`), a `PLAY_RATELIMITS_TABLE` that is not a legal Azure table name, a
`PLAY_JOBS_QUEUE` that is not a legal Azure queue name, a
`PLAY_CLIENT_IP_HEADER` that is not an RFC 9110 token, a `PLAY_STORAGE_ACCOUNT` that is not a bare
account name, and **both** storage settings being set at once — which of the two would win is
otherwise an accident of provider order rather than a decision. It covers the two telemetry
settings too: an endpoint that is not an absolute `http`/`https` URI, and a protocol that is
neither of the two spellings. A revision that meant `http/protobuf` and typed `http` would
otherwise export over gRPC to a port nothing is listening on, and the failure would be an empty
dashboard rather than a message.

The last two are read by `Rendlio.Playground.Telemetry` rather than by `PlaygroundSettings`,
because the converter worker and the jobs read the same two names. They are still `PLAY_*`
settings this service reads, so they are on this table and on the roster
`LaneDocumentationTests` checks it against, in both directions.

**None of those refusals echoes the value it is refusing.** The one thing an operator plausibly
pastes into either storage setting by mistake is a connection string carrying an `AccountKey`, and a
boot failure goes to stderr, the revision's log stream and Log Analytics from there — so a guard
that rejected a credential and then printed it would have moved that credential somewhere more
widely readable than the configuration it came from. The message names the setting and says what a
legal value is; it does not repeat what was set.

**Neither setting can express a credential for a real account, and that is the point.** An account
name is a public fact about where the data is, not authority over it: the app reaches it with its
managed identity, which holds `Storage Blob Delegator` plus the data roles (the ops repo's Bicep
seed). `PLAY_STORAGE_EMULATOR` is the only shape that may carry a key at all, and it is refused
unless it names Azurite's published development account — see "Storage, locally". So no account key
and no connection string for a real account exists in this service, in its configuration, or in this
repo; `LaneCredentialTests` scans every committed file in the lane for the shapes that carry one, so
that stays true of the next PR as well as of this one.

### The one setting that is not `PLAY_*`

`TURNSTILE_SECRET_KEY` — the Cloudflare Turnstile server-side secret the FS-16 §3.1 step 5 verify
uses. It is deliberately outside the family, because `PLAY_*` is this lane's **operational-switch**
namespace and the rule above is that none of its members is a secret or may become one. This one is
a Key Vault reference (`@Microsoft.KeyVault(VaultName=kv-placeholder;SecretName=turnstile-secret-key)`)
resolved by the app's own managed identity, so the value exists in the vault and in the running
process and nowhere else — not in this repository, not in a config file, not in CI.

**Its absence is not a boot failure**, for the reason the storage settings' absence is not: refusing
to start would take `GET /v1/samples` down, and that gallery is exactly what the site island falls
back *to*. What happens instead is the opposite of the rate limiter's answer, because the control is
the opposite kind — an unverifiable challenge must refuse, an uncountable rate limit must allow. So a
revision with no secret logs a warning and answers every upload `403 turnstile_failed`, without
making an outbound request to say so.

**One absence is deliberately not a boot failure, and it degrades along two paths at once.** With
neither `PLAY_STORAGE_ACCOUNT` nor `PLAY_STORAGE_EMULATOR` set there is no counter table, so the
app-layer rate limit cannot run: the service logs one warning at startup and allows every request.
There is also no blob service, so no storage adapter is registered and
`GET /v1/conversions/{jobId}` answers `501 not_implemented` for every identifier alike — the state
B2-09 shipped, and nothing about the job-id grammar can be read off the difference. Refusing to boot
would take `GET /v1/samples` down along with both, and that gallery is exactly what the site island
falls back **to** — FS-16 §8.1 makes Cloudflare's rule the authoritative layer and §8.2 this one
defence in depth, so the inner layer's configuration must not be able to close the outer product. It
is also the normal state of the local loop.

### The kill switch

FS-16 §3.1 step 1: `PLAY_ENABLED != "true"` → `503 temporarily_disabled`, and the body
**additionally** carries top-level `killSwitch: true` so the site island can fall back to the sample
gallery (PLAY-40, FS-17 §6).

```json
{
  "error": {
    "code": "temporarily_disabled",
    "message": "The playground is temporarily disabled."
  },
  "killSwitch": true
}
```

**The comparison is the spec's, literally.** Exactly the lowercase five characters `true` open the
playground. `True`, `TRUE`, `1`, `yes`, an empty value, an unset variable and `true` with a stray
space all close it. That is fail-closed, which is the direction a kill switch should fail — §8.3
makes flipping it an abuse-response lever, and a lever that half-works because somebody typed `True`
would be worse than one that is strict and documented.

**Nothing is cached.** §8.3 wants a flip to take effect "within 30 s", so the value is re-read from
configuration on every request; this service's own cache lifetime is zero. The remaining latency is
the platform's: the environment-variable provider snapshots at process start, and changing an ACA
app's environment creates a new revision, so the flip arrives with that revision. A provider that
does support reloading is picked up on the next request with no code change, because the read goes
through the configuration root every time.

**Two things the kill switch does not reach**, both deliberate:

- `GET /v1/samples`, per §3.3 — "it keeps working when `PLAY_ENABLED=false`; the gallery is exactly
  what the site falls back to when the kill switch is on". A gallery behind the switch would leave
  the island with nothing to fall back *to*.
- `GET /health` — if the switch failed the container probe, flipping it would kill the revision and
  take the gallery down with the playground.

Operator procedure lives in `ops/runbooks/playground-abuse.md` (ops repo), and B2-19 drills it.

---

## The app-layer rate limit

FS-16 §8.2, and **not** the authoritative layer — §8.1's Cloudflare rule is (10 requests an hour per
IP on the two POST routes combined, block one hour; B2-16). This is the defence-in-depth layer
behind it, and it is what makes the limit hold when a request reaches the app some other way.

**10 an hour and 30 a UTC day, per caller, both POST routes combined.** Fixed windows, so the hour
window is the wall-clock hour and the day window is the UTC calendar day; both reset on their
boundary rather than on the caller's first request. Nothing about which route was called reaches the
counter — §8.2 counts "conversions + diagnoses combined", so six conversions and four diagnoses is
ten, and the eleventh is refused whichever route it arrives on. `GET /v1/samples` is not counted at
all (§3.3: the gallery is the kill-switch fallback and takes no rate limit beyond Cloudflare's).

**The refusal is `429 rate_limited` with `Retry-After` in seconds**, measured to the end of whichever
window is full — the day's when a caller is out for the day, the hour's otherwise — rounded up, and
never below 1. The body says nothing about which window refused, how many requests the caller has
made, or what the limits are: publishing the limits would be publishing the abuse budget. The
operator gets the window in the log line instead.

The header is also **CORS-exposed**, which is a separate fact from being sent: `Retry-After` is not
one of the seven safelisted response headers, so without `Access-Control-Expose-Headers` naming it
the island reads `null` from a response that carries it correctly. See `[OPEN]` 1.

**A refused request costs the caller nothing.** Only requests that are allowed are counted, so ten
refusals inside one hour cannot spend a third of somebody's day.

### The table

One Azure Table, `PLAY_RATELIMITS_TABLE` (`RateLimits`), holding two counters per caller per UTC
date:

| | |
|---|---|
| `PartitionKey` | `SHA-256(clientIp + "\|" + <UTC date>)`, lower-case hex — FS-16 §8.2's key |
| `RowKey` | `h-yyyyMMddHH` or `d-yyyyMMdd` — which window this counter is for |
| `count` | how many requests the window has allowed |
| `purgeAfter` | when the row may be swept: the window's start plus 48 h |

Those four and no others. **No raw IP reaches a row, a log line or a metric** (§8.2, SEC-04): the
address exists as a local variable for the length of one call, goes into the digest, and is never
written anywhere. The window is in the `RowKey` rather than in a column, which is what makes a
counter for a window that has closed a *different row* rather than a stale value — nothing checks an
expiry at request time and a boundary crossing needs no write.

**Increments are compare-and-swap, so the limit holds across replicas.** Azure Table Storage has no
server-side atomic increment, so "add one" is a read, a decision and an ETag-conditional merge; two
replicas that read the same row both try to write it, exactly one wins, and the loser re-reads and
re-decides. The retry budget is the limit plus two, and that is a bound rather than a guess: a
conditional write fails only because another one landed, and after `limit` such failures the next
read finds the window full and refuses outright.

**Not `System.Threading.RateLimiting`.** The BCL's partitioned limiters — and ASP.NET Core's
`AddRateLimiter` over them — keep their counters in the process. §8.2 says "multi-replica safe", and
an ACA app scales past one replica, so an in-process counter would multiply the effective limit by
the replica count and change it silently on every scale event.

### What the hash does, and does not do

The date salt is what makes two days of the table unjoinable: the same address hashes differently
tomorrow, so "this counter and that counter are the same caller" stops being answerable the moment
the date rolls. That, plus the 48-hour purge, is the retention story.

It is **not** an encryption of the address. IPv4 is a 32-bit space and the salt is a value anybody
holding the table already knows, so a dump could be enumerated against. FS-16 §8.2 specifies a plain
SHA-256 and its mitigation is retention rather than secrecy of the digest; this implements the FS's
rule and does not invent a stronger one. Making the digest itself non-invertible would need a
secret-keyed HMAC and therefore a Key Vault secret this service does not have — an FS-16 amendment,
not a lane decision.

### Retention — the sweep runs here, not in B2-12

Rows are deleted 48 hours after the window they count opened, by a timer inside this API that sweeps
30 seconds after startup and every 6 hours thereafter. So a row lives at most 54 hours: 48 plus one
interval, which is the slack a timer buys instead of a cron.

**The first sweep is soon after startup on purpose, and that is what keeps the retention off the ops
repo's hands.** A timer whose first tick were a full interval in would only ever fire on a replica
that lived six hours — so an app with `minReplicas: 0`, or one deployed more often than that, would
start each replica's clock at its own start, reach no tick, and accumulate rows with nothing to say
so. Sweeping shortly after startup instead means any replica that served a request also sweeps, so
**this service places no minimum-replica or always-on requirement on its ACA configuration.** The
delay is not zero only because a cold start has better things to do than scan a table.

**Here rather than in the B2-12 cleanup job, deliberately** — B2-12 should not land a second sweep
over this table. B2-12 sweeps the artefacts, whose retention is a promise made to a user; these rows
have no user, they are two integers behind an unguessable digest, and the only thing that has to be
true of them is that they stop existing. Keeping the sweep beside the code that writes the rows puts
the table's whole lifecycle in one place and costs the ops repo no second schedule.

Every replica sweeps the whole table. Nominating one would need a lease, and a lease is a thing that
can be held by a replica that has stopped; concurrent sweeps cost a duplicate scan of a small table
and nothing else, because the deletes are unconditional and a row another replica already took is a
404 the sweep counts as done. A sweep that cannot reach the table logs a warning and waits for the
next tick — it never stops the host, because one unreachable table must not take `GET /v1/samples`
down with it.

### When it cannot reach its table, it allows

A storage failure is a logged warning and an allowed request, not a 503 or a 429. §8.1's Cloudflare
rule is still counting, and closing the playground — gallery included — because a table blinked
would trade the authoritative layer's backstop for an outage. FS-16 §8.2 does not say which way this
layer fails, so this is recorded as an `[OPEN]` below.

### Storage, locally

Nothing in the local loop *has to* reach Azure. With neither storage setting the limiter allows
everything and says so once at startup, and the conversion ladder and the §3.2 status route
both answer `501` — fine for working on anything else. To exercise the real thing, point
**one** Azurite at **one** variable and all of it uses that:

```bash
# Azurite's defaults; use a full connection string if a port is taken on your machine.
PLAY_ENABLED=true PLAY_STORAGE_EMULATOR="UseDevelopmentStorage=true"   dotnet run --project apps/playground-api/src/Rendlio.Playground.Api
```

**One setting, three data planes.** The same connection carries the §8.2 counter table, the §6
`uploads` container and the §4 queue — one storage account, reached the same way by all three, and
each created on first use so the local loop needs no manual provisioning step.

**Both storage clients pin their REST API version**, and they have to: `Azure.Storage.Blobs` 12.29.1
and `Azure.Storage.Queues` 12.27.1 default to a version *no released Azurite accepts*, so an
unpinned client answers `400 InvalidHeaderValue` against the emulator this section prescribes while
working perfectly in Azure. `2025-05-05` is the ceiling of the oldest Azurite this repo names, so it
holds on that one and on every newer one, and Azure keeps accepting superseded versions
indefinitely. `Azure.Data.Tables` happens to default lower, which is why the counter table has
always worked and nothing here caught it.

**What the local loop cannot do is mint the `done` body's SAS.** Azurite implements
`getUserDelegationKey` only in OAuth mode, which it serves over HTTPS against a real bearer token,
and the local loop runs it in neither — so every read arm of the §3.2 resolution works end to end
here, and the `done` arm's signing fails at request time as a `500` on that one arm. Proving a real
signature is B2-18/B2-20's, on the staging leg, where a managed identity actually exists; what is
pinned here instead is the *policy* (`ArtefactSasPolicyTests`: read-only, one blob, one hour, minted
per GET), the *signature shape* against a fabricated key (`UserDelegationSasTests`) and the *key
cache* against a stubbed account (`UserDelegationKeyCacheTests`). None of the three needs a live
delegation key.

`PLAY_STORAGE_EMULATOR` takes the **emulator only**: `UseDevelopmentStorage=true`, or a connection
string whose `AccountName` is `devstoreaccount1` (which is how you reach an Azurite on a non-default
port). Anything else fails the boot. That restriction is what makes "managed identity for storage
access, no secrets in configuration" a property of the code rather than of everyone's diligence —
the only shape that reaches a real account is `PLAY_STORAGE_ACCOUNT`, which is a name and carries no
credential. The refusal does not echo the value it is refusing.

The check **parses** the connection string rather than searching it, which matters more than it
sounds: `devstoreaccount1prod` and `devstoreaccount123` are both legal, registrable storage account
names that contain `AccountName=devstoreaccount1`, and `XUseDevelopmentStorage=true` contains
`UseDevelopmentStorage=true`. So each `key=value` segment is split on its first `=` — an
`AccountKey` is base64 and ends in padding — and the values are compared whole. A key may travel
only beside the emulator account named in full, because that key is Azurite's published one; a key
beside the `UseDevelopmentStorage=true` shorthand, which supplies that credential itself, is
refused, and so is a `SharedAccessSignature`. The endpoint host is deliberately *not* checked — that
is what makes a non-default Azurite port reachable, and the only credential such a string may carry
is the emulator's own.

---

## The error envelope

FS-16 §3: `{ "error": { "code": "...", "message": "..." } }`. One type produces every error response
in this service, so "the envelope, exactly" is a property of the code rather than of everyone's
diligence. The `killSwitch` member is **added** to the kill switch's 503 and to nothing else — the
island switches state on the member's presence, so an ordinary failure must not carry it.

| Code | Status | When |
|---|---|---|
| `temporarily_disabled` | 503 | FS-16 §3.1 step 1 — the kill switch. |
| `file_too_large` | 413 | FS-16 §3.1 step 2 — over 10 MB, by the header or by the bytes that arrived. |
| `rate_limited` | 429 | FS-16 §3.1 step 3 — the §8.2 allowance is spent. Carries a `Retry-After` in seconds. |
| `missing_field` | 400 | FS-16 §3.1 step 4 — no `file` or no `turnstileToken`, including a body that is not a multipart form at all. |
| `turnstile_failed` | 403 | FS-16 §3.1 step 5 — siteverify did not answer success, for any reason. |
| `unsupported_type` | 415 | FS-16 §3.1 steps 6 and 7 — the extension, or the first bytes, are not a workbook this service converts. |
| `encrypted_file` | 422 | FS-16 §3.1 step 7 — a CFB wrapper. The one message on this ladder that tells the caller what to do. |
| `bad_options` | 400 | FS-16 §3.1 step 8 — the `options` JSON is not the object §3.1 specifies. On `/v1/diagnose`, also an `options.pdfa` that asked for PDF/A (§3.4). |
| `not_implemented` | 501 | A revision with no storage account (either POST route), or the status route before its blob adapter is registered. |
| `not_found` | 404 | No route matched — or, on the status route, no such job (FS-16 §3.2). One code, because there is one kind of "not found" on this API; the two carry different sentences, because "no such path" would be false about a path that exists. |
| `method_not_allowed` | 405 | The path exists; that method does not. |
| `error` | 500 | An unhandled exception. Also the fallback for any other status that would otherwise answer with an empty body. |

An error message says nothing about the request that produced it. Nothing content-derived leaves
this service, in a body or in a log.

Codes are the contract: clients switch on them, and B1 mocks them from the FS text (FS-17 Open
decision 1). A renamed code, a renamed field or an extra field is an FS-16 §3 change and therefore
an RFC — contract, client and mocked fixtures move in the same PR — never a silent drift.

---

## The sample gallery

FS-16 §3.3. `GET /v1/samples` serves static metadata for the pre-converted public-fixture gallery:

```json
{
  "samples": [
    {
      "id": "invoice-3p",
      "title": "Invoice (3 pages)",
      "description": "A three-page invoice: a header block, a line-item table that runs past one page, and a totals block. Manual page breaks fix the page count, so the title stays true of the workbook rather than of any one renderer and its row-height arithmetic.",
      "thumbnailUrl": "https://rendlio.com/samples/invoice-3p/thumb-1.png",
      "resultUrl": "https://rendlio.com/samples/invoice-3p/out.pdf",
      "reportUrl": "https://rendlio.com/samples/invoice-3p/report.json"
    }
  ]
}
```

Those six fields and no others. A `product` field in particular is rejected gold-plating, not an
omission.

**The committed document is real engine output.** `src/Rendlio.Playground.Api/Samples/samples.v1.json`
is embedded in the assembly and served from there — the gallery is the kill-switch fallback, so an
endpoint that could fail to find its own document would take the fallback down with it. Until
2026-12-04 every entry was placeholder metadata from the contract stub and every `description` said
so in capital letters; since then the document describes conversions made by the real engine (the
CLI published from engine `94198cd7`, the worker image's own commit, run with CONFORMANCE.md §1's C1
and C3 vectors), and `SampleGalleryTests` fails if the marker ever comes back. Two
of the three public samples are in it — `budget-charts` waits until the engine draws charts, because
its convert exits 2 today and the generator refuses that for a public sample. B2-17's release-time
regeneration (`--kind real`) takes over on swap day, when the worker image carries the real CLI at
`/opt/rendlio`.

The document carries asset **paths**, not URLs, and the service resolves them against
`PLAY_SAMPLES_BASE_URL`. A path may not be absolute, may not start with `/`, and may not contain
`..` — the base is the trust boundary.

---

## The upload ladder — `POST /v1/conversions` and `POST /v1/diagnose`

FS-16 §3.1, all twelve steps, **in §3.1's order**, fail fast, first failure wins. The body is
`multipart/form-data` with `file` (binary, required, ≤ 10 MB), `turnstileToken` (string, required)
and `options` (a JSON string, optional).

**One ladder serves both POST routes.** §3.4 specifies the diagnose endpoint as "identical fields and
identical validation ladder to §3.1 … same guards, same error codes", so there is one pipeline
(`Endpoints/UploadLadder.cs`) parameterised by mode rather than two copies of twelve rungs somebody
has to keep in step. Everything in this section is true of both routes; "The diagnose ladder" below
is the two places they differ.

| # | The rung | Refusal |
|---|---|---|
| 1 | Kill switch: `PLAY_ENABLED != "true"` | `503 temporarily_disabled` **+ top-level `killSwitch: true`** |
| 2 | `Content-Length` > 10 485 760, **and** the same cap on the bytes that actually arrive | `413 file_too_large` |
| 3 | The §8.2 per-caller rate check | `429 rate_limited` + `Retry-After` |
| 4 | Multipart parse; `file` or `turnstileToken` missing | `400 missing_field` |
| 5 | Turnstile siteverify, server-side | `403 turnstile_failed` |
| 6 | Filename extension ∈ {`.xlsx`, `.xlsm`}, case-insensitive | `415 unsupported_type` |
| 7 | First 4 bytes `50 4B 03 04`; first 8 bytes `D0 CF 11 E0 A1 B1 1A E1` | `422 encrypted_file` for the CFB wrapper, `415 unsupported_type` for anything else |
| 8 | `options` JSON — unknown fields rejected, `email` ≤ 254 chars and a plausible shape; on `/v1/diagnose`, also no `pdfa: true` (§3.4) | `400 bad_options` |
| 9 | `jobId = Guid.NewGuid()`, lower-case hyphenated | — |
| 10 | Upload `uploads/{jobId}/in.xlsx`, `application/octet-stream` | — |
| 11 | Enqueue the §4 message — `mode` is the route's | — |
| 12 | `202 { "jobId": "…", "statusUrl": "/v1/conversions/{jobId}" }` — the conversions path from **both** routes | — |

**The order is the contract, and it is testable.** An oversized request carrying a bad token is
`413`, not `403`; a bad token on a `.pdf` is `403`, not `415`; a password-protected workbook named
`.pdf` is `415`, not `422`. Each of those pairs has a test with both failures present, because "in
order" is only a real requirement if the earlier rung is the one that answers.

**Nothing is stored and nothing is enqueued above step 10.** The identifier is not minted until step
9, so every refusal above it leaves this service and its storage account exactly as they were — which
is the half of FS-16 §13's rows (`play-oversized-11mb`, `play-encrypted-cfb`,
`play-turnstile-invalid`) that a right status code can hide.

**The caller's filename dies at step 6.** §3.1 step 10: "the original filename is NOT persisted
anywhere and NOT passed onward — the report's optional `input.fileName` stays absent (privacy)". The
upload port takes a job identifier and bytes, so there is nowhere to put one; the §4 message has no
member for one either. Nor does anything else about the caller survive the request: not the address,
not the email, not the file's size or a hash of it. What reaches the log is the job identifier and
the rung, and nothing else.

### The 10 MB cap, both halves of it

§3.1 compares `Content-Length`, which is the **whole body** — the multipart boundaries and the other
two fields included — so the same number bounds the stream. A chunked upload declares no length at
all and is caught by the second half; a header that under-declares is caught the same way. Both
answer `413 file_too_large` with the same body, because the difference between a caller who lied and
one who did not is not theirs to read off the response.

**The server is allowed 128 KB past the cap, and that allowance is half of what turns a refusal into
an answer.** When the ladder stops reading at 10 MB and writes `413`, the caller is usually still
sending — and the server has to consume the rest of that body before it can hand the response over
on a healthy connection. Bounded at exactly the cap it cannot, so it closes the connection instead
and a caller who went a little over gets a reset socket rather than FS-16's `file_too_large`.
Measured rather than reasoned: with no allowance, a chunked upload just over the limit received the
413 about two times in three. A caller who is *megabytes* over is still cut off, which is what
refusing an upload means. The allowance bounds the socket; the app itself never holds more than the
cap.

**The other half is that the service finishes reading the body itself, and it has to (RE-549).** A
byte allowance says how much the server *may* read; it does not say *who* reads it. Left to the
framework, an unread body is drained after the response on a five-second clock that is not
configurable — Kestrel names it in its own log, `RequestBodyDrainTimedOut`, "automatic draining of
the request body timed out after taking over 5 seconds" — and then the connection is aborted. The
caller's `413` had already been delivered and the reset takes it with them: what they see is
`An existing connection was forcibly closed by the remote host`, which is not a status code and
cannot be told apart from the site being down. **Five seconds is shorter than a 10 MB upload on any
ordinary uplink**, and the header half of step 2 answers before a byte is read, so on that half the
whole declared body is what has to arrive inside those five seconds. So both halves of step 2 write
the `413`, flush it, and then read what they refused — inside the request, where the limit in force is
`MinRequestBodyDataRate`: a rate, which drops a peer that has stopped talking and cannot mistake a
slow caller for a dead one.

**How far that read goes is the body's own declaration, and NOT the 10 MB + 128 KB above.** Bounding
it at that total looks like the symmetrical thing to do and breaks the `play-oversized-11mb` row: an
11 MB upload is 900 KB past it, so the server stops reading mid-body and the connection is aborted
with the `413` undelivered. Measured on Linux by that row, which passed on Windows — whether the
caller is still writing when the abort lands is a property of the socket buffers. A declared length
therefore bounds the drain (plus the allowance, for a header that under-declared) and a chunked body,
which declares nothing, gets the cap and the allowance. **The connection's own ceiling is left exactly
as it was**: that limit is the connection's policy and a refusal is not the place to redefine it, so
anything genuinely abusive trips it and arrives as an error the drain stops on.

The order is deliberate — answer, then drain. Draining first also survives the reset, but it makes a
caller send their whole rejected upload before hearing anything, and an `Expect: 100-continue` client
that would have been refused without sending a byte is asked for all 10 MB first. Measured: with the
answer first, such a client is told `413 file_too_large` and never uploads.

That connection-level bound is also the one that actually stops an abusive body: this code stops
*buffering* at the cap, but a multipart body may carry any number of sections and the reader drains
each one it is not interested in — so without it, a body of a hundred 10 MB sections would be read
in full.

The file is held in one bounded buffer for the length of one request, never on disk and never past
that cap. That is a deliberate ceiling rather than an accident of buffering: a multipart body may
present its parts in any order, so a request whose `file` section precedes its `turnstileToken`
would otherwise be judged on its bytes (step 7) before its token (step 5), and §3.1's order would
become a property of the client's serialiser. `MultipartReader` rather than `ReadFormAsync` for the
same reason plus one more — the form reader buffers to disk past a threshold, which would put a
caller's workbook in the container's filesystem on the way to the blob it is going to anyway.

### Every refusal that leaves body on the wire answers first, then reads what it refused

The five-second window above is not step 2's problem; it belongs to every rung that **can** answer
before the body has been read to its end, and there are five of them: the kill switch, both halves of
step 2, the §8.2 rate check, the `501` below rung 3, and step 4's `missing_field`. Four of them have
read *none* of the body when they decide. Step 2's stream half has read the cap with the tail still
coming. Step 4 is the one that gets there by more than one road, and the reason the count is five
rather than four: it sits *below* the parse, so its body looks spent by the time it decides — but a
request that is not a multipart form at all is refused off its `Content-Type` alone with the whole
declared body untouched, because that header is where the boundary comes from and there is nothing to
parse without one. Each of the five writes its envelope, flushes it, and then drains what it refused
(`UploadLadder.AnswerThenDrainAsync`). Measured on all five — the four others the same way step 2
was, by posting an under-cap upload whose tail arrives after the window and watching the answer go:

```
System.Net.Http.HttpRequestException : Error while copying content to a stream.
---- System.IO.IOException : Unable to write data to the transport connection: An existing
     connection was forcibly closed by the remote host..
```

**Draining does not undo what those rungs promise, because they promise not to read the upload
*before* answering.** They still don't. A drain spends no rate-limit quota, calls no siteverify,
writes no blob, sends no message and keeps no byte — the bytes go into one reused chunk and are
dropped, so "nothing is stored and nothing is enqueued above step 10" is exactly as true as it was.
What changes is only whether the answer already on the wire survives to be read.

**Why the kill switch is drained too**, when §8.3 makes it an abuse-response lever and the cheapest
possible refusal is the obvious thing to want during an incident. The bytes cross the wire either
way: the framework reads them too, it just gives up after five seconds and resets. What the switch
closes is *new work* — the blob, the queue message, the worker, the conversion — and it has never
been a connection-count lever, which is why `GET /v1/samples` and `/health` stay open through it and
why §8.1's Cloudflare rule is the layer that sheds load. The cheap refusal is not lost either: the
answer goes out before Kestrel would emit `100 Continue`, so a client that asks before it uploads is
still refused without sending a byte. And this rung's 503 is the one carrying `killSwitch: true` —
the island's cue to fall back to the §3.3 gallery (FS-17 §6) — which a reset connection delivers to
nobody. A lever whose user-visible half only worked for callers who had already finished uploading
would be the more expensive of the two.

**On the rate check the loss was worse still**, because there the envelope is not the whole answer:
`Retry-After` says when to come back, and a caller who got a reset socket instead could not tell "out
of quota until the hour turns" from "the site is down".

**Step 4 drains on every road into it**, not only on the one that leaves body outstanding. A test of
which parse outcome had consumed the body would be a second standing claim about
`UploadForm.ReadAsync` — and that claim being wrong once is precisely why this rung went unnoticed
while the four above it were fixed: its own documentation said "its body is consumed", which was never
true of a request carrying no boundary. A body already read to its end ends the drain on its first
read, so the road is not something the drain has to know.

### Turnstile — step 5

A form POST to `https://challenges.cloudflare.com/turnstile/v0/siteverify` carrying `secret`,
`response` (the token) and `remoteip` (the caller's address, the same one step 3 hashed — resolved,
used, and never stored or logged). Only `success` is read. `error-codes` is deliberately not: it
would only ever reach a log line, and a log line naming why one caller's challenge failed is a log
line about that caller.

**Fail closed, everywhere.** A refusal, a non-2xx, a timeout, an unreachable endpoint, a body that
does not parse and a revision with no secret are all `403 turnstile_failed`. Allowing an upload
because the challenge could not be checked would turn any outage at Cloudflare into an open
playground, which is the exact condition §8's controls exist for. FS-16 sets no timeout; ten seconds
is this lane's documented fallback (`[OPEN]` 14).

### The §4 queue message

```json
{
  "schemaVersion": 1,
  "jobId": "2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90",
  "mode": "convert",
  "inputBlob": "uploads/2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90/in.xlsx",
  "options": { "pdfa": false, "email": null, "marketingOptIn": false, "corpusOptIn": false },
  "enqueuedUtc": "2026-08-19T09:15:00Z"
}
```

Those six members and no others, base64-encoded on the queue per the Azure convention — which is a
decision that has to be stated on the producing side, because `Azure.Storage.Queues` 12.x sends the
bytes as they are while a Functions queue trigger decodes base64 by default, and two halves of one
queue disagreeing about it is a message the worker cannot read. `mode` names the route the job came
in on — `convert` or `diagnose` — onto the **same** queue, which is why §4 has a
discriminator rather than two queues. Nothing else in the message varies by mode: same
`schemaVersion`, same `inputBlob` shape, same four-member `options`. The **120-second visibility
timeout is the consumer's concern** (§4 says so) and is not set here.

`corpusOptIn` is the URS COR-03 / PLAY-22 checkbox and defaults to **false** — a consent that
defaulted to true would be no consent at all. `options` is strict: an unknown member, a member of
the wrong type, a case variant of a known name, a trailing comma and a comment are each
`400 bad_options`. The FS-16 conversions *engine* discriminator is rejected gold-plating rather than
a missing feature, and the strictness is what keeps it out.

### Metrics — FS-16 §9

Two of the ten §9 metrics are this service's, on the shared `Rendlio.Playground` meter, by §9's
exact names and label values:

- `rendlio_play_uploads_total{outcome=accepted|rejected}`
- `rendlio_play_upload_rejected_total{reason=size|rate|turnstile|extension|magic|encrypted|options|disabled}`

**One pair for both POST routes, with no `mode` dimension** — a diagnose rejection counts in the same
series a conversion's does, and §3.4's own refusal counts under `options` because it *is* step 8
(`[OPEN]` 16). **No label value is ever derived from the request** — only those constants reach an
instrument, and the recorder refuses anything else rather than publishing it. A metric dimension is
as public as a log line and is retained longer. §9 gives no `reason` for step 4, so a `missing_field`
rejection counts in `rendlio_play_uploads_total` and is silent in the breakdown (`[OPEN]` 12).

The names, the labels and the recorder are `apps/playground-telemetry/` — one component for the API,
the converter worker and the jobs, so the whole §9 table is pinned by one snapshot test rather than
one per lane. What is here is the wiring: `Metrics/PlaygroundApiTelemetry.cs` registers the recorder
and, when `PLAY_OTEL_ENDPOINT` is set, an OTLP exporter that subscribes to the meter by name. With
no endpoint the instruments are still created and still recorded, so `dotnet-counters` shows both
counters in the local loop with no collector anywhere.

Every series this service publishes carries `service.name=playground-api`, which is how a dashboard
tells its metrics from the converter worker's under the same ten names. It is fixed in code rather
than configurable — a service that could be renamed per revision would break every query grouped on
it — and `OtlpExporterWiringTests` reads it back out of an exported payload, not out of the constant,
so deleting the `ConfigureResource` call fails there too.

**OTLP, and not `Azure.Monitor.OpenTelemetry.Exporter`.** §9's destination is Azure Monitor *managed
Prometheus*, which ingests over OTLP through the platform's OpenTelemetry agent; the Azure Monitor
exporter writes to Application Insights instead — a different store, queried a different way, and
not the one the §9 dashboards read. ADR-010 pinned both sinks precisely so this choice could be made
inside a Lane B PR, and says to drop the unused pin once the choice has stood; that follow-up is
filed.

**No `OpenTelemetry.Instrumentation.AspNetCore`.** §9 lists ten metrics and `http.server.*` is not
among them. Publishing metrics the FS does not name is the same gold-plating as adding a label it
does not name, and the expensive kind — request metrics carry a route dimension.

### With no storage account, the route answers 501

Steps 10 and 11 have nowhere to go, so the ladder says so rather than fabricating a `202` — checked
below rung 3, so a closed playground still answers `503` and a caller out of quota still answers
`429`, and above the parse, so a caller's 10 MB is not read only to be thrown away. That is what both
POST routes answered before their ladders landed and what the local loop still gets. A 4xx here would
tell a caller their perfectly good request was the problem.

---

## The diagnose ladder — `POST /v1/diagnose`

FS-16 §3.4. The section above is this route, in full, with **two** differences and no others. The
privacy property is the whole point of the endpoint: the report "is produced from structure only; no
PDF, no thumbnails, no cell content is ever rendered or stored" (§3.4, FS-09 diagnose mode, ENG-12) —
so this service stores `uploads/{jobId}/in.xlsx` and nothing else, and there is no code path here that
could write an artefact.

**1. The queue message carries `mode: "diagnose"`.** Same queue, same six members, same
`inputBlob` — the worker runs `rendlio sheets diagnose` instead of a conversion, and the discriminator is
the whole of how it knows.

**2. `options.pdfa` is refused — `400 bad_options`.** It is step 8's code because it is step 8's
rule, so a caller cannot tell it from an unknown-member refusal: same status, same message, same §9
`reason`. `pdfa: false` is accepted (`[OPEN]` 15).

**This API is the only place that rule is enforced**, which is why it is a rung rather than a note.
The worker carries `options.pdfa` straight into its invocation — `--format pdfa` (FS-16 §5 step 3) —
and its diagnose path has no separate guard, so a `pdfa: true` that got past step 8 would reach the
CLI as a request to *produce a document* for a job whose whole contract is that none exists.

And the three things §3.4 explicitly does **not** change, each of which would be an easy accident:

| | |
|---|---|
| `statusUrl` | `/v1/conversions/{jobId}`, from this route too. §3.4: "status is polled via the same `GET /v1/conversions/{jobId}`" — there is deliberately no `GET /v1/diagnose/{jobId}`, and no `POST /v1/diagnose/{jobId}` grammar of any kind. |
| the §8.2 allowance | One counter for both routes: "10/h and 30/day per IP (conversions + diagnoses combined)". The endpoint is not part of the rate-limit key, so nothing about which route was called reaches the limiter. |
| the §9 counters | The same two instruments and the same eight `reason` values. No `mode` label (`[OPEN]` 16). |

**What a finished diagnosis looks like** is the status route's business, and §3.4 fixes it there: a
`done` diagnose job carries `reportUrl` **only** — never `resultUrl`, never `thumbnails`, and no SAS
is minted for either. The `mode` discriminator in `status.json` is what the resolver reads to know;
see "`status.json` — the contract with the worker" below, and `[OPEN]` 3 for why that field had to
exist at all.

> **This was broken end to end until RE-424, and the fix was the producer's.** The resolver always
> did the above — *given* a record saying `mode: "diagnose"`. The converter worker's `done` record
> carried no `mode` at all (`JobStatus.DoneDocument`, "Step 6": `status`, `exitCode`, `pages`,
> `thumbnails`, `finishedUtc`), an absent `mode` is read as `convert` (`[OPEN]` 3), and a finished
> diagnosis therefore answered **with** `resultUrl` and `thumbnails` and minted a read SAS on an
> `out.pdf` that was never written. Nothing was disclosed — the blob does not exist — but §3.4's
> contract was broken and B1's result route would have rendered a download button for a 404. The
> worker now writes `mode` on its `done` record, and this lane's suite drives the row with that
> record verbatim: `DiagnoseFixtureTests`'
> `Play_diagnose_privacy_holds_with_the_record_the_worker_actually_writes` and
> `JobStatusModeSeamTests`'
> `A_done_record_in_the_shape_the_worker_actually_writes_carries_its_own_mode`. **A record with no
> `mode` is still answered as a convert** — see `[OPEN]` 3 for why that has to stay true.

The end-to-end row (`play-diagnose-privacy`) against a real `rendlio sheets diagnose` is B2-18's. This
lane's suite answers the API's own half of it, and says out loud where that half stops: the POST
writes one blob and queues one `mode: "diagnose"` message, and a poll for a job whose record is the
one the worker actually writes answers `reportUrl` alone having asked for exactly one grant. What is
still B2-18's is the other clause of the row — that the report itself is structure-only, which is a
claim about the engine and not about this service.

---

## Job status — `GET /v1/conversions/{jobId}`

FS-16 §3.2, and §3.4's "status is polled via the same `GET /v1/conversions/{jobId}`". **One route
for both ladders**; there is deliberately no `GET /v1/diagnose/{jobId}`.

### Resolution

Three cases, in this order:

| The store says | The answer |
|---|---|
| no `results/{jobId}/status.json`, no `uploads/{jobId}/in.xlsx` | `404 not_found` |
| no `status.json`, upload present | `200 {"status":"queued"}` |
| `status.json` present | it governs — see the body below |

`status.json` is read first because it outranks the upload whenever both exist. That it also makes
the common case — a caller polling a running or finished job — one round trip is a consequence, not
the reason.

**Cleanup must delete `uploads/{jobId}/` before `results/{jobId}/`.** The second row is what makes
the order matter, and this API cannot enforce it — B2-16 owns the wipe. Take the prefixes the other
way round and a poll landing between the two deletes finds no record and an upload still present,
so it answers `200 {"status":"queued"}` for a job that finished an hour ago: neither answer §3.2
allows for an expired job, and the one case where expiry stops looking identical to unknown.
Deleting the upload first makes the same window benign — a `done` body whose links are about to die,
which is what FAMILY-CONTRACTS promises regardless.

**A job identifier must be a lowercase hyphenated GUID, and anything else is a `404` — never a
`400`.** A 400 would tell a caller probing the route that its guess was the wrong *shape*, which is
the one hint that turns an unguessable 122-bit token into a search. Upper-case hex is refused with
the rest: blob names are case-sensitive, so two spellings of one job would be two lookups, one of
which always misses.

**Unknown, expired and malformed are one answer.** §3.2: "also after TTL cleanup — expiry looks
identical to unknown". The cleanup job (B2-16) removes both prefixes, so a job whose hour has passed
reaches the same two misses a job that never existed does — same status, same body, and the same two
reads, so *unknown and expired* are not separable by timing either. A malformed identifier arrives at
the same answer by a shorter road: it is refused before any round trip, and so costs **zero** reads.
That is the stronger property rather than a hole in the other one — a caller already knows the shape
of the string it sent, so a difference it could measure there tells it nothing it did not write. The
message says the ambiguity out loud rather than leaving a caller to guess which of them it hit.

### The body

```json
{
  "status": "done",
  "resultUrl": "https://…/out.pdf?…sas",
  "reportUrl": "https://…/report.json?…sas",
  "thumbnails": ["https://…/thumb-1.png?…sas"]
}
```

`status` is always there and is one of `queued`, `running`, `done`, `failed`. Everything else is
**absent** unless it applies — omitted, never `null`, the way `killSwitch` is omitted from every
error but one.

| Member | When |
|---|---|
| `resultUrl` | `done`, convert jobs only |
| `reportUrl` | `done` — and, per §3.4, the *only* URL a diagnose job carries |
| `thumbnails` | `done`, convert jobs only. Present and empty when the job produced none |
| `error` | `failed` only: `{ "code": …, "message": … }` |

`error.code` is one of four and only four: `invalid_input`, `resource_limit`, `timeout`,
`internal_error`. **`error.message` is ours, never the worker's** — a worker-authored sentence could
carry a sheet name out of a parser message or a path out of an I/O error, and nothing
content-derived leaves this lane.

A failed *job* is still a successful *request*: `200`, with `status: "failed"`. The `4xx`/`5xx`
envelope is for a request this API could not serve.

**Nothing from `status.json` is echoed.** `exitCode`, `pages`, `startedUtc` and `finishedUtc` are
the worker's and are not members of §3.2's response, so the record may carry them and this API does
not repeat them.

### The SAS URLs

§6: both containers are private, "access only via per-job read-only 1h SAS minted by
`playground-api`" — a **user-delegation** SAS signed with a key the app's managed identity asks the
account for. No account key exists in this service, in its configuration, or in this repo.

Four properties, and each one is a test:

- **Read-only.** Structural rather than asserted: `ArtefactGrant` has no permission member and
  `IArtefactSasMinter` has one method, `MintReadOnlyAsync`. There is no value this endpoint could
  pass that would ask for write or delete.
- **One blob.** Never a prefix, never the container — the results container is shared, so a
  container-scoped SAS would reach every other visitor's output.
- **One hour**, from the GET that minted it. Every URL in one response carries one expiry, so three
  links a caller is holding do not die milliseconds apart. FAMILY-CONTRACTS states the consequence
  as a promise: "result links die at 1h TTL by design".
- **Minted per GET.** Two polls mint two sets. The hour belongs to the link the caller is holding,
  not to the job.

Nothing is minted for a job that is not `done`, and no grant ever names the `uploads` container —
that one holds a caller's own workbook and §3.2 hands out no link to it.

The response carries `Cache-Control: no-store`. A SAS URL is a capability — holding one *is* the
authorisation to read that blob — and §1 puts this service behind Cloudflare, so a shared cache
handing a copy to the next visitor would be a real leak rather than a hypothetical one.

### `status.json` — the contract with the worker

The API reads four things out of `results/{jobId}/status.json`. The worker (B2-04/05) writes it; a
record outside this contract is a `500`, not a `404` — see the `[OPEN]` below.

| Field | Required | Values |
|---|---|---|
| `status` | yes | `queued` \| `running` \| `done` \| `failed` |
| `mode` | **required on a diagnose record**; optional on a convert one, where absent means `convert`. The worker writes it on every `done` record and on no other | `convert` \| `diagnose` |
| `thumbnails` | no — absent means `0` | a page count, `0`..`512`; the API mints `thumb-1.png` … `thumb-N.png` |
| `errorCode` | on `failed` | one of the four §3.2 codes; anything else, or nothing, is answered as `internal_error` **and logged** |

Anything else in the record — `exitCode`, `pages`, `startedUtc`, `finishedUtc` — is ignored, not
rejected.

**`errorCode` is the name FS-16 does not quote, and it is now settled (RE-407).** §4 and §5 quote the
`running` and `done` documents as literal JSON and not the `failed` one, so the failure reason's
property was each lane's to guess — and both did, differently: the worker wrote `error` (its
`W-OPEN-1`), this API read `errorCode`, and until the store adapters register, nobody would have seen
it. Every real failure would have arrived with the field absent, been projected to `internal_error`,
and taken the drift warning with it, so the four codes above could never reach a caller. The worker
now writes `errorCode` and its `StatusAndReportTests` reads this lane's `JobStatusDocument` off disk
to hold the two names together — rename either alone and the worker's suite goes red.

Two of the four values are refused rather than guessed. A `status` outside the four would have to be
either invented on the wire or silently folded into one of them, and both tell a caller something
untrue about its job. A `mode` that is present but is neither value is refused for a sharper reason:
defaulting the unknown case to `convert` is the one direction that leaks, because it would publish
`resultUrl` and `thumbnails` for a job that may be a diagnose. **An ABSENT `mode` is still defaulted
to `convert`, and until RE-424 that was the same leak** — the worker wrote no `mode`, so every
finished diagnosis was answered as a conversion. The fix was the producer's, not this reader's:
reading absent as `diagnose` would have withheld a real conversion's PDF from the visitor who asked
for it, and §5 step 6's list already describes a convert record. Now that the worker names the
pipeline, the records reaching that default are the ones it correctly describes — §5 step 6's list
itself, and an un-swapped replica's output for the length of a deployment. `errorCode` is the single
exception and is *projected* rather than refused — the record is self-consistent, the job did fail,
and that is the fact the caller needs; a worker writing a code we do not publish is itself an
internal fault.

**And because it is a fault, the projection is not silent.** The service writes a warning naming what
it rewrote, so a worker that starts emitting a fifth code reaches an operator rather than only a
caller — without it, every failure would quietly become `internal_error` with nothing anywhere to say
the contract had moved. The worker's own string is repeated in that warning **only** when it is a
bare lowercase token of at most 40 characters, the alphabet the four published codes are spelled in:
`disk_full` is named, because a token like that cannot be carrying a sheet name or a path. Anything
longer or otherwise punctuated is elided to `(not a code)`, and a `failed` record with no `errorCode`
at all logs `(absent)`. The signal survives either way; nothing content-derived leaves this lane, in
a log any more than in a body.

The `0..512` bound on `thumbnails` is **not** a product page limit. FS-16 has its own, and a job past
it fails with `resource_limit` long before this. It is the count past which a malformed record is
likelier than a real job, and it earns its keep because every thumbnail costs one minted URL.

### What is behind the two ports

`IJobStore` and `IArtefactSasMinter` are the seam; `BlobJobStore` and `UserDelegationSasMinter` are
what a deployed revision has on the other side of it. Both register through
`PlaygroundApiHost.Build`'s service seam — the same seam the fixture suite uses, and *before* it, so
a test's fake displaces them. The composition under test differs from the deployed one in the
adapters alone.

**The store reads and can do nothing else.** No create, no upload, no delete — not even the
create-if-absent. The containers are the ops repo's Bicep
seed to make, the POST ladder (B2-08) writes the upload, and the TTL sweep (B2-16) removes both
prefixes. A reader that made its own container would need write authority on a container holding
every visitor's workbook, which is the authority the SAS exists to avoid handing out.

**A missing blob is an answer; a missing container is not.** Both come back `404`, and only the
`x-ms-error-code` tells them apart — `BlobNotFound` is FS-16 §3.2's ordinary case, `ContainerNotFound`
is a storage account nobody seeded. The store swallows the first and lets everything else through to
the `500`, because a fabricated `404` would tell an island that a conversion still running had
expired. Both codes are measured against a real service in `BlobJobStoreTests` rather than assumed.

**The record is read with a bound.** 64 KiB, orders of magnitude above the eight fields the contract
above describes, and a record over it is refused rather than truncated — a truncated one would come
back as invalid JSON and blame the wrong component.

**The SAS is a user-delegation SAS.** The identity asks the account for a delegation key and the
minter signs with it; the key is cached (it says nothing about which blob is being signed, so
fetching one per URL would put a round trip in front of every link in every poll) while each
*signature* is computed per grant, so "minted per GET" stays a property of the link. `sp=r`, `sr=b`
and `spr=https` are asserted on the produced URL in `UserDelegationSasTests`, against a delegation
key `BlobsModelFactory` fabricates — so the policy is checked on every build with no storage account
in the loop.

**The cache is tested too, and it is the part that fails quietly.** `UserDelegationKeyCacheTests`
subclasses `BlobServiceClient` — the SDK's own mocking seam; `GetUserDelegationKeyAsync` is
`virtual` on the pin — so the four behaviours that only a concurrent caller or a bad day would
reach are executed rather than described: two polls landing together share one fetch, a *failed*
fetch is not remembered (or a transient 503 would take signing out for the life of the process), a
caller that disconnects abandons its own wait and not the shared fetch, and a key that no longer
outlasts the SAS by `KeyMargin` is re-fetched. That last one is the quiet failure: a stale key mints
a URL that looks fine here and is refused when the visitor clicks it.

**What is still the staging leg's to prove, and why.** Whether Azure *accepts* the signature. A
fabricated key cannot answer that, and neither can the emulator: Azurite implements
`getUserDelegationKey` — 3.36.0's handler decodes an `oid` and a `tid` out of the bearer token — but
only in OAuth mode, which it serves over HTTPS against a real token, and a SAS minted here carries
the SDK's current `sv`, which no released Azurite accepts either. B2-18/B2-20 is where a real
signature is exercised. The reads are not in that position: they are tested against Azurite on every
CI run.

---

## `[OPEN]` items against FS-16

Sixteen things this lane needed and FS-16 does not state. Every one is implemented as a documented
fallback and every one belongs in FS-16's own table; none was guessed silently. **One of the sixteen
is no longer a fallback** — item 6, the storage pair — and its row says what it settled to and what
is still owed. The other fifteen stand as written.

1. **The API's own CORS.** §6 specifies Storage CORS ("allow origin `https://rendlio.com`, method
   GET, for the pdf.js/report fetches") and is silent on this API's, yet the island on
   `rendlio.com` POSTs to `api.rendlio.com`, which is cross-origin by construction. Fallback:
   `PLAY_CORS_ORIGINS`, defaulting to the flagship origin alone; methods GET and POST; no
   credentials; any request header, because the request headers are not the security boundary here
   and pinning them would break B2-08's preflight for no gain; and **`Retry-After` exposed** in the
   response direction. That last one does not follow from "any request header" — it is the opposite
   direction. Cross-origin script may read only the seven CORS-safelisted response headers
   (`Cache-Control`, `Content-Language`, `Content-Length`, `Content-Type`, `Expires`,
   `Last-Modified`, `Pragma`); `Retry-After` is not among them, so an unexposed one is correct on
   the wire and `null` to `response.headers.get('Retry-After')` — the §3.1 step 3 refusal reaching
   the island with its actionable half missing. **The rule for the next header anyone
   adds:** a response header this API sets that the island has to read must be named on the policy
   too, one at a time. Never the `*` wildcard, which would expose every future header without
   anyone deciding to. B2-08 and B2-10 both landed without needing one.
2. **Where the `samples` container is published.** §3.3 says the gallery lives in a "public-read
   `samples` blob container" but never names that container's public host. Inventing one in a
   committed file would be inventing infrastructure, so the file carries paths and
   `PLAY_SAMPLES_BASE_URL` carries the origin. The default assumes the assets are fronted on the
   flagship origin — which is also the only origin §6 already allows the site to fetch from.
3. **`status.json` for diagnose jobs.** §5 step 6 lists the record's fields for the convert pipeline
   only, yet §3.4 requires `GET /v1/conversions/{jobId}` to answer a diagnose job with `reportUrl`
   alone — which it cannot do unless the record says which pipeline ran. Fallback: the `mode`
   discriminator, absent meaning `convert` (a record written to §5 step 6's list exactly *is* a
   convert job). The whole contract this API depends on is the table above, and the two other
   questions §3.2 leaves open go with it: `thumbnails` read as a page count rather than a list, and
   a record outside the contract answered as `500 error` — not `404`, which would say the job does
   not exist, and not a guessed field, which would put something untrue on the wire.

   **The absent-`mode` half of that fallback was WRONG in production between B2-10 and RE-424, and
   the producer is what closed it.** "A record written to §5 step 6's list exactly *is* a convert
   job" was true while `POST /v1/diagnose` answered `501`. B2-10 made diagnose jobs real while the
   worker was still writing §5 step 6's list for **both** modes — so every finished diagnosis matched
   the convert branch and was answered with `resultUrl` and `thumbnails`, which is the one direction
   this document says everywhere else must not be guessed. Note the asymmetry the table gave the two
   unknown cases: an *unrecognised* `mode` refused, the *absent* one handed the very default the
   refusal exists to avoid — and the absent case was the only one the deployed system produced.

   **The fix was on the producer** (`apps/converter-worker/`: `JobStatus.DoneDocument` now takes the
   job's mode and writes the member), which is why the table above types `mode` **required on a
   diagnose record**. The worker writes it on the `done` record and on no other: it is the only
   record §3.4 reaches, `running` is a shape §5 quotes as literal JSON with two members, and a
   `failed` record is written on a path — an unparseable message — that may have no mode to name.
   Nothing here reads `mode` off `running` or `failed`, so the two agree.

   **The absent case still means `convert`, and that is now load-bearing rather than residual.**
   Reversing it — absent meaning *diagnose* — was rejected twice and for the same reason both times:
   it would fail closed for a diagnosis but withhold a real conversion's own PDF from the visitor who
   asked for it, and it would put a guess where §5 step 6's list already says what a convert record
   looks like. It is also what makes a rolling deployment safe, since an un-swapped replica keeps
   writing the old five-member record until it goes. Two tests pin the pair: `DiagnoseFixtureTests`'
   `Play_diagnose_privacy_holds_with_the_record_the_worker_actually_writes` drives the row with the
   producer's record verbatim, and `JobStatusModeSeamTests`'
   `A_done_record_with_no_mode_at_all_is_still_answered_as_a_convert` holds the fallback.
4. **The kill switch and the status route.** §3.1 step 1 is the first rung of the two *POST*
   ladders; §3.2's resolution is stated as three cases and has no gate among them. Fallback: no
   gate. Gating a poll would strand every job the service had already accepted — the caller holds an
   identifier for work that is still running and has no other way to learn what became of it — and
   §8.3 makes the switch a lever against accepting *new* work, which a read of an existing job is
   not. It is one call to add if FS-16 answers otherwise.
5. **Which header carries `clientIp`.** §8.2 says "clientIp" and never names the header. §1 puts
   this service on ACA behind Cloudflare with ingress allow-listed to Cloudflare's ranges, so the
   socket peer *is* Cloudflare and the socket address alone would give every caller in the world one
   counter. Fallback: `PLAY_CLIENT_IP_HEADER`, defaulting to `CF-Connecting-IP`, falling back to the
   socket address when the header is absent or unusable, and settable to blank for a deployment that
   is not behind a proxy. **The ingress allow-list is load-bearing for this**: any caller can send
   `CF-Connecting-IP`, and what stops a spoofed one counting is that only Cloudflare's edge — which
   overwrites the header on every hop — can reach the ingress at all. An ingress opened to the
   internet turns the rate limiter into an opt-in one.
6. **How this service reaches a storage account. (SETTLED — RE-408.)** §8.2 names an Azure Table and
   says nothing about the connection; §6 names two containers and says nothing about it either. Two
   silences, and the two features that had to break them were built by different changes — which is
   how the lane briefly carried two ways in, and why this row is the one of the sixteen that had to
   be decided rather than left standing. It is decided now, to the shape the merged RE-367 × RE-240
   contract ships: **two storage variables, and no third.**

   `PLAY_STORAGE_ACCOUNT` is one account **name** — read once and validated once, 3 to 24 lowercase
   letters and digits — holding §8.2's counter table and §6's two containers together.
   `PLAY_STORAGE_EMULATOR` is the developer loop's Azurite connection string and serves the table
   client and the blob client alike, so the local loop is one emulator and one variable. **The blob
   service endpoint is a projection of the account name, not a setting of its own**: it is composed
   as `https://<name>.blob.core.windows.net` from a name that has already passed the one validator,
   so §4, §6 and §8.2 cannot end up addressing different accounts and an operator has one name to
   get right rather than two spellings of it. Both set is a boot failure — which of the two won
   would otherwise be an accident of provider order. Neither set is deliberately *not* a failure and
   degrades along two documented paths at once: the warn-once limiter, and no blob adapter, so
   `GET /v1/conversions/{jobId}` answers `501 not_implemented` for every identifier alike (item 13,
   and "One absence is deliberately not a boot failure" above).

   Named generically rather than after the rate limiter because it was never the rate limiter's
   alone: the §3.1 step 10 uploads, the §4 queue, the §6 container reads and the §3.2 job records
   all live in that one account and reach it the same way.

   **What is settled is this repository's shape, not FS-16's text.** §8.2 still names no setting, so
   the amendment that writes these two variables into FS-16's own table is still owed — and it is
   the ops repo's edit, not this lane's. What changed is that the row stopped being a fallback a
   later change may re-litigate, and it is held rather than asserted:
   `JobStorageRegistrationTests` pins the composition and both pairwise rules, and
   `LaneDocumentationTests` pins the `PLAY_*` roster in both directions and refuses a third storage
   spelling anywhere in the lane.
7. **Which way the app layer fails when it cannot reach its table.** §8.2 does not say. Fallback:
   it allows the request and logs a warning, because §8.1 makes Cloudflare's rule the authoritative
   layer — it is unaffected and still counting — while refusing here would take the playground and
   its §3.3 gallery down whenever the table blinked. Same reasoning as the missing-configuration
   case above.
8. **Whether a refused request is counted.** §8.2 gives limits and says nothing about refusals.
   Fallback: only allowed requests are counted, so a caller who is briefly too fast for the hour
   does not spend their day being told so. Under either reading the 11th request in an hour is
   refused, which is what §13's `play-rate-limit-11th` pins; the readings differ only from the 12th
   on.
9. **The queue's name.** §4 gives the message and its encoding and never names the queue it goes on;
   §1 names the worker on the other end but not what it listens to. Fallback: `PLAY_JOBS_QUEUE`,
   defaulting to `convert-jobs` — the spelling this lane's own convention gives it. A setting rather than a constant for the reason
   `PLAY_RATELIMITS_TABLE` is one, and it matters more here: a name that does not match the Bicep is
   a queue this app creates for itself beside the provisioned one and writes into forever, with the
   worker reading an empty one, every job answered `202`, and nothing failing anywhere.
10. **`email` in the §4 message when the caller gave none.** §4's example shows the member with a
    value and §3.1 types it `string?`; §4 does not say whether an absent address is `null` or an
    absent key. Fallback: always present, `null` when absent, so the `options` object is a fixed
    four-member shape the consumer can bind without an optional-member branch. Both readings carry
    the same information; only one of them is a stable shape.
11. **A body that is not a multipart form at all.** §3.1 step 4 says "multipart parse; missing
    `file` or `turnstileToken` → 400 `missing_field`" and does not say what a JSON body, a
    urlencoded one or a truncated envelope gets. Fallback: the same `400 missing_field`. The fields
    §3.1 names did not arrive, which is the same fact whether the form omitted them or there was no
    form; `415` would be the wrong code, because on this ladder it means "not a workbook" (steps 6
    and 7) and reusing it would make two different failures indistinguishable to the island.
12. **§9 has no `reason` for step 4.** The eight labels §9 lists cover rungs 1, 2, 3, 5, 6, 7
    (twice) and 8 — there is no value for `missing_field`. Fallback: the rejection counts in
    `rendlio_play_uploads_total{outcome=rejected}` and emits no `reason`. Inventing a ninth label
    would be inventing part of the metric contract B2-14 and the ops dashboards read.
13. **What a revision missing a control does.** §3.1 assumes the Turnstile secret and the storage
    account are there. Fallback, and the two directions are deliberately opposite: no secret is a
    startup warning and `403 turnstile_failed` on every upload (an unverifiable challenge must
    refuse), no storage account is a warning and `501 not_implemented` on the route (a service with
    nowhere to put an upload cannot honestly accept one). Neither is a boot failure, for the reason
    item 6's absence is not: refusing to start would take `GET /v1/samples` down, and that gallery
    is what the island falls back *to*.
14. **How long siteverify gets.** §3.1 step 5 specifies the call and no timeout. Fallback: ten
    seconds, then the fail-closed arm. It is an abuse control in front of an upload, and a caller
    waiting on a challenge check is a caller watching a spinner.
15. **Whether `options.pdfa: false` is a rejected `options.pdfa`.** §3.4 says "`options.pdfa` is
    rejected (`400 bad_options`)" and does not say whether the MEMBER or the REQUEST is what is
    rejected — the two readings differ on exactly one input, `{"pdfa": false}`. Fallback: the
    request. A diagnose run renders nothing, so there is nothing for PDF/A-2b to be a conformance
    level *of* — and a `pdfa: false` states exactly what a diagnose job does anyway, while the
    stricter reading would make the single upload form on `rendlio.com` serialise a different
    `options` object per route, which is a shape B1 has already mocked from the FS text. The
    stricter reading is one `||` away in `ConversionOptions.IsAllowedIn` if FS-16 answers otherwise.
    Either way `{"pdfa": true}` is `400 bad_options`, which is what §13's `play-diagnose-privacy`
    depends on.
16. **Whether the §9 counters distinguish the two ladders.** §9's two names and eight `reason`
    values were written against §3.1, and §3.4 — which adds a route and a refusal — adds nothing to
    them. Fallback: one pair of instruments for both routes, no `mode` dimension, and §3.4's
    `options.pdfa` refusal counted under `options` because it is step 8. A ninth label or a second
    dimension would be inventing part of the contract B2-14's exporter and the ops dashboards read.
    The cost is real and is stated rather than hidden: a dashboard cannot tell a diagnose rejection
    from a conversion's, so "uploads are being refused" will not say which endpoint. What answers
    that question instead is the accepted-job **log** line, which names the mode in §4's spelling —
    the same token the queue message carries — so an operator can correlate the two by hand. Giving
    the counters the label is an FS-16 §9 amendment, not this lane's to invent.

**Two more, adjacent, that are observations rather than fallbacks.** The digest is a plain SHA-256
over a public salt, so it pseudonymises rather than protects — see "What the hash does, and does not
do" above; a non-invertible digest would need a keyed HMAC and a Key Vault secret, which is an FS-16
amendment. And the limit is per address: an IPv6 caller with a /64 has 2^64 of them, which the same
§8.1 Cloudflare rule shares. Both are FS-16's to answer, not this lane's to invent.

---

## Rules that hold here

- **Never `src/`, `tests/`, `spec/`, or FS-01..FS-13.** Those belong to the M1 queue exclusively
  (`PARALLEL-WORK-2026-10-07`, `apps/README.md` rule 1). Anything this service needs from the
  engine contract is a spine RFC, never a local patch.
- **No secrets in the repo or in config files.**
- **Nothing content-derived in logs** — not a filename, not a cell, not a sheet name.
- **`/v1/*` only, and no engine or product token in any path.** `api.rendlio.com` is the one hosted
  API base for the whole suite; a path naming this engine would stop being reusable the moment a
  second product shipped behind it. A test in this suite enforces it against the live route table.
- **Nothing here deploys anything.** `apps-ci.yml` has no `azure/login`, no secret and no vault
  access. Deploys run from `Rendlio/ops` under its own identities, and the Bicep lives there too.
