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

## What B2-07 landed, and what it did not

This work item is the host every later endpoint plugs into: the §3 error envelope, the §3.3 sample
gallery, the §3.1 kill switch, and the first rung of the two POST ladders.

| Route | Status | Notes |
|---|---|---|
| `GET /v1/samples` | **complete** | FS-16 §3.3. Static JSON. No Turnstile, no rate limit beyond Cloudflare's, no queue. Answers with the kill switch on. |
| `POST /v1/conversions` | **step 1 only** | FS-16 §3.1. The kill-switch gate, then `501 not_implemented`. B2-08 lands Turnstile, the size limit, the upload and the queue — *below* the gate. |
| `POST /v1/diagnose` | **step 1 only** | Same shape. B2-10 lands the rest. |
| `GET /health` | **complete** | Container probe. Not FS-16; not public API; deliberately outside `/v1/*`. |

`501` rather than a fabricated `202`: the routes have to exist now — the site island and the
kill-switch drill (B2-19) need something to call, and `play-killswitch-body` is a fixture on this
path — but claiming to have accepted a conversion would be a lie the caller could not detect.

Not here yet, and not by omission: Turnstile siteverify, the storage client, the job record, the
queue, and the rate limits. Those are B2-08, B2-09 and B2-10, and they register in *this* host.

---

## Layout

```
apps/playground-api/
  src/Rendlio.Playground.Api/            # the minimal API
  src/Rendlio.Playground.Api/Samples/    #   samples.v1.json — the §3.3 gallery document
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

Nothing in the local loop touches Azure. There is no storage account, no queue and no Turnstile
secret to hold, because none of that has landed yet.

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

A malformed `PLAY_CORS_ORIGINS` or `PLAY_SAMPLES_BASE_URL` **fails the boot**, on purpose: those
shape the response and the CORS policy for the whole revision, so a bad value is a deploy mistake
and belongs in the startup log rather than in the first request.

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

## The error envelope

FS-16 §3: `{ "error": { "code": "...", "message": "..." } }`. One type produces every error response
in this service, so "the envelope, exactly" is a property of the code rather than of everyone's
diligence. The `killSwitch` member is **added** to the kill switch's 503 and to nothing else — the
island switches state on the member's presence, so an ordinary failure must not carry it.

| Code | Status | When |
|---|---|---|
| `temporarily_disabled` | 503 | FS-16 §3.1 step 1 — the kill switch. |
| `not_implemented` | 501 | A route whose ladder lands in a later work item. |
| `not_found` | 404 | No route matched. |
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

## `[OPEN]` items against FS-16

Two things this work item needed and FS-16 does not state. Both are implemented as a documented
fallback and both belong in FS-16's own table; neither was guessed silently.

1. **The API's own CORS.** §6 specifies Storage CORS ("allow origin `https://rendlio.com`, method
   GET, for the pdf.js/report fetches") and is silent on this API's, yet the island on
   `rendlio.com` POSTs to `api.rendlio.com`, which is cross-origin by construction. Fallback:
   `PLAY_CORS_ORIGINS`, defaulting to the flagship origin alone; methods GET and POST; no
   credentials; any request header, because the request headers are not the security boundary here
   and pinning them would break B2-08's preflight for no gain.
2. **Where the `samples` container is published.** §3.3 says the gallery lives in a "public-read
   `samples` blob container" but never names that container's public host. Inventing one in a
   committed file would be inventing infrastructure, so the file carries paths and
   `PLAY_SAMPLES_BASE_URL` carries the origin. The default assumes the assets are fronted on the
   flagship origin — which is also the only origin §6 already allows the site to fetch from.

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
