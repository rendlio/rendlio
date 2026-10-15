# playground-api

The public playground surface: an upload goes in, a converted PDF and a compat report come out.
An Azure Container Apps app behind Cloudflare, .NET 10 minimal API, C# — no exceptions, per the
spec.

**Spec of record: FS-16 (private, ops repo).** This README is the developer-facing half; where the
two disagree, FS-16 wins. Related specs that *are* in this repo: the CLI seam this service drives
in `docs/FS/FS-10-cli.md`, the report shape in `schemas/compat-report.v1.schema.json`, and the
architecture and dependency rules in `docs/FS/FS-00-architecture.md`.

This is Lane B. It is **not** the engine: nothing here ships inside `Rendlio` or `rendlio`, nothing
here is reachable from `src/`. A clean convert reports no warnings and exits 0.

---

## What is here, and what is not

B2-07 landed the host every later endpoint plugs into: the §3 error envelope, the §3.3 sample
gallery, the §3.1 kill switch, and the first rung of the two POST ladders. B2-09 added the §3.2
status route on top of it, and B2-11 the §8.2 app-layer rate limit as step 3 of those ladders.

| Route | Status | Notes |
|---|---|---|
| `GET /v1/samples` | **complete** | FS-16 §3.3. Static JSON. No Turnstile, no rate limit beyond Cloudflare's, no queue. Answers with the kill switch on. |
| `GET /v1/conversions/{jobId}` | **complete, needs a store** | FS-16 §3.2 and §3.4. The whole resolution, the whole body and the whole SAS policy; `501 not_implemented` until the blob adapter is registered. See below. |
| `POST /v1/conversions` | **steps 1 and 3** | FS-16 §3.1. The kill-switch gate, the §8.2 rate check, then `501 not_implemented`. B2-08 lands Turnstile (step 2, *between* those two), the size limit, the upload and the queue — all *below* the gate. |
| `POST /v1/diagnose` | **steps 1 and 3** | Same shape. B2-10 lands the rest. |
| `GET /health` | **complete** | Container probe. Not FS-16; not public API; deliberately outside `/v1/*`. |

`501` rather than a fabricated `202`: the routes have to exist now — the site island and the
kill-switch drill (B2-19) need something to call, and `play-killswitch-body` is a fixture on this
path — but claiming to have accepted a conversion would be a lie the caller could not detect.

Not here yet, and not by omission: Turnstile siteverify, the upload and artefact storage, the job
record, the queue, and the Azure blob adapter behind the status route's two ports. Those are B2-08,
B2-09 and B2-10, and they register in *this* host.

---

## Layout

```
apps/playground-api/
  src/Rendlio.Playground.Api/            # the minimal API
  src/Rendlio.Playground.Api/Samples/    #   samples.v1.json — the §3.3 gallery document
  src/Rendlio.Playground.Api/Jobs/       #   the §3.2 resolution, the job record, the two ports
  tests/Rendlio.Playground.Api.Tests/    # the fixture suite (§13 rows)
  README.md                              # this file
```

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

The repo-root `Directory.Build.props` applies: warnings are errors, analysis level is
`latest-Recommended`, lock files are committed, `Platform` is pinned to `AnyCPU` (**never** pass
`-p:Platform=…`). **Zero NuGet packages** in the service project — the ASP.NET Core shared framework
covers CORS, the status-code-pages middleware and `System.Text.Json`. That is a rule, not a
coincidence: the pins and the licence-policy rows are engine-lane files, so a package here is an
M1-queue item first (`apps/README.md`, "Dependencies").

---

## Running it locally

Nothing in the local loop has to touch Azure. There is no queue and no Turnstile secret to hold,
because neither has landed yet; the FS-16 §8.2 rate limiter does want a table, and with no storage
setting it allows every request and says so once at startup — see "Storage, locally" below for
pointing it at Azurite instead.

```bash
dotnet run --project apps/playground-api/src/Rendlio.Playground.Api
```

The app listens on **port 8080** — the Bicep seed's `targetPort`, so the container and the local
loop agree. Override with `ASPNETCORE_URLS` if 8080 is taken.

```bash
curl -s http://localhost:8080/health
# {"status":"ok","service":"playground-api","version":"1.0.0"}

curl -s http://localhost:8080/v1/samples
curl -s -X POST http://localhost:8080/v1/conversions

# 501 until the blob adapter is registered — locally there is no storage account to read.
curl -s http://localhost:8080/v1/conversions/2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90
```

`GET /health` takes no auth, reads nothing, and returns no data beyond the running build's version.
It is deliberately **not** under `/v1/` — that prefix is the versioned public API grammar on
`https://api.rendlio.com`, the one hosted-API base for the whole suite, and a liveness probe is not
public API.

There is no `appsettings.json`, and there is not meant to be one: every setting is an environment
variable, which is what an ACA revision actually supplies.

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
| `PLAY_STORAGE_ACCOUNT` | *(unset)* | Storage account **name** holding the counter table, reached with the app's managed identity. The deployed shape. |
| `PLAY_STORAGE_EMULATOR` | *(unset)* | The developer loop's Azurite connection string. Refused unless it names the emulator — see below. |
| `PLAY_RATELIMITS_TABLE` | `RateLimits` | The FS-16 §8.2 counter table. Must match what the ops Bicep provisions. |
| `PLAY_RATE_PER_HOUR` | `10` | Requests per wall-clock hour per caller, conversions and diagnoses combined. |
| `PLAY_RATE_PER_DAY` | `30` | Requests per UTC day per caller, likewise. |
| `PLAY_CLIENT_IP_HEADER` | `CF-Connecting-IP` | Header the caller's address is read from. Blank means "the socket address alone". |

A malformed value **fails the boot**, on purpose: every setting here shapes the response, the CORS
policy or an abuse-response control for the whole revision, so a bad value is a deploy mistake and
belongs in the startup log rather than in the first request. That covers `PLAY_CORS_ORIGINS` and
`PLAY_SAMPLES_BASE_URL`, a rate limit that is not a positive whole decimal number (`+10`,
` 10`, `10.0`, `0`), a `PLAY_RATELIMITS_TABLE` that is not a legal Azure table name, a
`PLAY_CLIENT_IP_HEADER` that is not an RFC 9110 token, a `PLAY_STORAGE_ACCOUNT` that is not a bare
account name, and **both** storage settings being set at once — which of the two would win is
otherwise an accident of provider order rather than a decision.

**One absence is deliberately not a boot failure.** With neither `PLAY_STORAGE_ACCOUNT` nor
`PLAY_STORAGE_EMULATOR` set there is no counter table, so the app-layer rate limit cannot run: the
service logs one warning at startup and allows every request. Refusing to boot would take
`GET /v1/samples` down as well, and that gallery is exactly what the site island falls back **to**
— FS-16 §8.1 makes Cloudflare's rule the authoritative layer and §8.2 this one defence in depth, so
the inner layer's configuration must not be able to close the outer product. It is also the normal
state of the local loop.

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

Nothing in the local loop reaches Azure. With neither storage setting the limiter allows everything
and says so once at startup, which is fine for working on anything else. To exercise the real thing,
point it at Azurite:

```bash
# Azurite's defaults; use a full connection string if 10002 is taken on your machine.
PLAY_ENABLED=true PLAY_STORAGE_EMULATOR="UseDevelopmentStorage=true"   dotnet run --project apps/playground-api/src/Rendlio.Playground.Api
```

`PLAY_STORAGE_EMULATOR` takes the **emulator only**: `UseDevelopmentStorage=true`, or a connection
string whose `AccountName` is `devstoreaccount1` (which is how you reach an Azurite on a non-default
port). Anything else fails the boot. That restriction is what makes "managed identity for table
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
| `rate_limited` | 429 | FS-16 §3.1 step 3 — the §8.2 allowance is spent. Carries a `Retry-After` in seconds. |
| `not_implemented` | 501 | A route whose ladder lands in a later work item. |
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
      "description": "PLACEHOLDER — not a real conversion.",
      "thumbnailUrl": "https://rendlio.com/samples/invoice-3p/thumbnail.png",
      "resultUrl": "https://rendlio.com/samples/invoice-3p/result.pdf",
      "reportUrl": "https://rendlio.com/samples/invoice-3p/report.json"
    }
  ]
}
```

Those six fields and no others. A `product` field in particular is rejected gold-plating, not an
omission.

**The committed document is a placeholder.** `src/Rendlio.Playground.Api/Samples/samples.v1.json` is
embedded in the assembly and served from there — the gallery is the kill-switch fallback, so an
endpoint that could fail to find its own document would take the fallback down with it. Every entry
in it today is placeholder metadata, and every `description` says so in capital letters. B2-17
regenerates the document at release time from real CLI output (watermark mode) and flips the gallery
with B1 on swap day; a test in this suite fails until the marker is removed, which is what makes
that replacement a deliberate edit rather than a silent one. **Nothing here is shown as real output
on the public site before swap day.**

The document carries asset **paths**, not URLs, and the service resolves them against
`PLAY_SAMPLES_BASE_URL`. A path may not be absolute, may not start with `/`, and may not contain
`..` — the base is the trust boundary.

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
| `mode` | no — absent means `convert` | `convert` \| `diagnose` |
| `thumbnails` | no — absent means `0` | a page count, `0`..`512`; the API mints `thumb-1.png` … `thumb-N.png` |
| `errorCode` | on `failed` | one of the four §3.2 codes; anything else, or nothing, is answered as `internal_error` **and logged** |

Anything else in the record — `exitCode`, `pages`, `startedUtc`, `finishedUtc` — is ignored, not
rejected.

Two of the four values are refused rather than guessed. A `status` outside the four would have to be
either invented on the wire or silently folded into one of them, and both tell a caller something
untrue about its job. A `mode` that is present but is neither value is refused for a sharper reason:
defaulting the unknown case to `convert` is the one direction that leaks, because it would publish
`resultUrl` and `thumbnails` for a job that may be a diagnose. `errorCode` is the single exception
and is *projected* rather than refused — the record is self-consistent, the job did fail, and that is
the fact the caller needs; a worker writing a code we do not publish is itself an internal fault.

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

### What is not wired yet

The two reads and the signing sit behind `IJobStore` and `IArtefactSasMinter`, and until an adapter
is registered the route answers `501 not_implemented` — for **every** identifier alike, so nothing
about the grammar can be read off the difference, and never a fabricated `404`, which would tell a
caller its job does not exist when the truth is that this service has not looked.

The adapter is its own work item, the shape B2-04b gives the worker's `IJobBlobStore`, and it
registers through `PlaygroundApiHost.Build`'s service seam — the same seam the fixture suite uses,
so the composition under test differs from the deployed one in the adapters alone.

**Why the split, in one measurement.** Signing a user-delegation SAS needs a storage account.
Azurite *does* implement `getUserDelegationKey` — 3.36.0's handler decodes an `oid` and a `tid` out
of the bearer token — but only in OAuth mode, which it serves over HTTPS against a real token, and
the `playground` job in `apps-ci.yml` runs no emulator at all. So the policy the signer is handed
lives above the port where every build asserts it, and the signature is proved in the staging leg
(B2-18/B2-20).

---

## `[OPEN]` items against FS-16

Eight things this lane needed and FS-16 does not state. Every one is implemented as a documented
fallback and every one belongs in FS-16's own table; none was guessed silently.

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
   the island with its actionable half missing. **The rule for the headers B2-08 and B2-10 add
   next:** a response header this API sets that the island has to read must be named on the policy
   too, one at a time. Never the `*` wildcard, which would expose every future header without
   anyone deciding to.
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
6. **How this service reaches a storage account.** §8.2 names an Azure Table and says nothing about
   the connection. Fallback: `PLAY_STORAGE_ACCOUNT` (a name, managed identity, the deployed shape)
   or `PLAY_STORAGE_EMULATOR` (Azurite, the developer loop), exactly one of the two, with the
   emulator setting refusing anything that is not the emulator. Named generically rather than after
   the rate limiter because B2-09's uploads and B2-10's job records live in the same account.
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
