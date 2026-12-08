# `apps/playground-samples/` — the FS-16 §3.3 sample gallery

The release-time half of the playground's sample gallery: the public sample workbooks, and the tool
that converts them **with the same CLI the worker image carries** and writes the
gallery document the §3.3 endpoint serves.

FS-16 §3.3, quoted: *"Samples are converted at release time by CI (same CLI), stored
under a public-read `samples` blob container with long-lived cache headers; the endpoint serves a
static JSON document (no Turnstile, no rate-limit beyond Cloudflare defaults, no queue)."*

**This lane produces the tree. It does not upload it.** See "The ops half" below — that is not an
omission, it is where the boundary is.

---

## Why this is a lane directory of its own

The obvious home is `apps/playground-api/samples/`, beside the service that serves the gallery. It
cannot go there, and the reason is mechanical rather than aesthetic:

`tools/licence-gate.Tests/RealRepositoryTests.Every_apps_only_pin_names_every_lane_project_directory_its_group_serves`
reads the lane roots out of each `apps/` `ItemGroup Label` in the root `Directory.Packages.props`,
takes every directory under them holding a committed `packages.lock.json`, and requires **every** pin
in that group to name **every** one of those directories in its `spec/dependency-policy.json`
`projects` list. A new project directory under `apps/playground-api/` or `apps/converter-worker/`
therefore reddens that assertion — in the *engine's* own suite, on every PR — until all 44 of
ADR-010's rows name it. `spec/` is M1-owned and this lane may not edit it (`apps/README.md` rule 1),
so widening it is an M1-queue item, and filing the lane PR first "just makes the engine's CI red for
everyone".

`apps/playground-telemetry/` hit this first and its project file carries the same paragraph. A
sibling lane root is outside that assertion's reach, and the generator resolves **zero** NuGet
packages, so `DEP008` has nothing to fire on either.

---

## The two verbs

```bash
# The release-time build. --cli is the binary under test; CLI_UNDER_TEST is the fallback.
dotnet run --project apps/playground-samples/src/Rendlio.Playground.Samples -- \
  generate --out artifacts/samples --cli /opt/rendlio/rendlio

# The gallery document with absolute URLs, templated on the container's origin.
dotnet run --project apps/playground-samples/src/Rendlio.Playground.Samples -- \
  generate --out artifacts/samples --cli /opt/rendlio/rendlio \
  --base https://rendlio.com/samples/

# Rebuild the committed sample workbooks from their recipe (writes apps/playground-samples/fixtures).
dotnet run --project apps/playground-samples/src/Rendlio.Playground.Samples -- fixtures
```

| Option | Environment fallback | Meaning |
|---|---|---|
| `--out` | — | Where the gallery is written. Required. This directory **is** the samples container's content root. |
| `--cli` | `CLI_UNDER_TEST` | Absolute path of the binary under test. Required. |
| `--kind` | `CLI_UNDER_TEST_KIND` | `stub` or `real`. Defaults to `stub`. See "The placeholder marking". |
| `--base` | `PLAY_SAMPLES_BASE_URL` | The absolute `https` origin the §3.3 gallery's URLs are templated on. Optional. |
| `--fixtures` | — | The sample workbooks. Defaults to this lane's `fixtures/`. |
| `--schema` | — | The FS-09 report schema. Defaults to `schemas/compat-report.v1.schema.json`. |

Exit codes: `0` success, `1` a refusal (see below), `2` a usage error.

`CLI_UNDER_TEST` / `CLI_UNDER_TEST_KIND` are the CLI-conformance suite's own seam, deliberately
outside the `RENDLIO_*` family — that namespace is the engine's (FS-00 §2, `CONFORMANCE.md` §3).

---

## What a run writes

```
<out>/
  samples.v1.json          the document the service embeds — asset PATHS, no host
  samples.json             the FS-16 §3.3 gallery — absolute URLs (only with --base)
  invoice-3p/
    out.pdf                C1: convert --deterministic --timeout 60 --max-memory 3072
    report.json            the compatibility report, verbatim, schema v1
    thumb-1.png            C3: --format png --dpi 96 --pages 1-N --png-pattern thumb-{page}.png
    thumb-2.png                 N = min(3, the C1 report's pages.count) — three for this document,
    thumb-3.png                 one each for the two below
  budget-charts/…
  timesheet-wide/…
```

**`--pages 1-N`, and not the literal `1-3`.** FS-10 **OPEN-10**'s shipped fallback refuses a
selection naming a page the document has not got — exit 3, nothing written — so the generator
clamps C3's selection to the `pages.count` of the C1 report it has just parsed. `invoice-3p` is
three pages and gets `1-3`; `budget-charts` and `timesheet-wide` are one page each and get `1-1`,
where a literal `1-3` produced no `thumb-1.png` to publish at all. RE-1037 is the ruling,
`Invocations.ThumbnailPages` is the arithmetic, and `CONFORMANCE.md` row C3 states it as the rule
for the shape rather than a convenience of this tool.

**Two documents, one run.** `samples.json` is FS-16 §3.3's wire shape exactly — a `samples` array of
objects with `id`, `title`, `description`, `thumbnailUrl`, `resultUrl` and `reportUrl`, those six and
no others. `samples.v1.json` is the same entries with `thumbnailPath` / `resultPath` / `reportPath`
instead: it is the form
`apps/playground-api/src/Rendlio.Playground.Api/Samples/samples.v1.json` takes, embedded in the
service and resolved against `PLAY_SAMPLES_BASE_URL` at boot. §3.3 does not say where the samples
container is published, so that file carries **no host** and a generator that baked one in would be
inventing infrastructure in the repository. Both come out of one run, so the pair cannot disagree
about what was converted.

`--base` is therefore optional and the release pipeline does **not** pass one: the artifact it
uploads is host-free, and the origin is supplied at publish time by whoever knows it.

**The output directory is the container's content root.** Asset paths carry no `samples/` segment of
their own, because the configured base already names the container — so publishing is "copy this tree
into the container".

---

## What the generator refuses

Every refusal below is a release-blocking fact, and the tool stages into a scratch directory and only
moves it into place once every sample has passed — so a refusal leaves no half-built gallery behind
for an upload step to find.

| Refusal | Why it is not a warning |
|---|---|
| A report that does not validate against `schemas/compat-report.v1.schema.json` | The report is served verbatim from a public-read container. A consumer that cannot parse it has no fallback. |
| `result.exitCode` disagreeing with the process exit code | FS-09 §4 derives the status and the exit code from one ladder, so the pair is fixed. |
| Exit ≥ 2 on a convert | Exit 2 is `unsupported-content`: a curated sample showing off something the engine cannot render is a fixture defect. 3–5 wrote no document at all. |
| `--kind real` against a binary whose report declares `options.stub` | See below. |

---

## The placeholder marking, and swap day

Until swap day the binary in the worker image is the contract stub (`apps/stub-cli`), whose PDF is a
placeholder document honest to the byte about being one. **Nothing produced from it is ever shown as
real output on the public site.**

So `--kind` defaults to `stub`, and a stub-built gallery opens every `description` with:

> PLACEHOLDER — not a real conversion. Produced by the contract stub, not the Rendlio Sheets engine;
> nothing here is shown as real output on the public site before swap day.

**The marker is prose, not a member.** B1 mocked FS-16 §3.3's shape from the FS text (FS-17 Open
decision 1), so a `placeholder` field — on an entry or at the top level — would be a contract change
dressed up as a warning. The `description` string each entry already has is the right place, and it
is where the playground-api suite and its README row already look for the word `PLACEHOLDER`.

**What the artifact actually contains today, so nobody reads it as a broken pipeline.** Measured on
the current stub: each `out.pdf` is a three-page PDF whose only visible text is
`RENDLIO - STUB OUTPUT`, and each `thumb-N.png` is a valid 1×1-pixel image. There is
nothing to look at, and that is the honest state of the gallery before swap day — the stub renders
no workbook and never claimed to. The suite therefore asserts that each asset is a well-formed PDF
or PNG and deliberately **not** what it depicts: pinning the stub's dimensions or its banner text
would be writing an implementation detail into the contract this pipeline has to keep across the
swap.

**And the claim is checked rather than trusted.** `--kind real` is an assertion about the binary; the
stub declares itself in the report's free-form `options` echo (FS-10 §7 leaves that object
free-form, which is what makes the declaration the stub's own honesty rather than a field of the
contract). Passing `--kind real` against the stub is refused outright, so an unmarked stub gallery
cannot be produced by mistake.

**Swap day is coordinated with B1.** Three things move together: the real CLI replaces
`/opt/rendlio/rendlio` in the worker image, this pipeline runs with `--kind real`, and the flip of
the site's gallery from the committed placeholder to the published one is agreed with B1 (the island
and the `/playground/r/{jobId}` route). Replacing
`apps/playground-api/src/Rendlio.Playground.Api/Samples/samples.v1.json` with a generated document
also removes the marker its suite asserts — which is what makes that replacement a deliberate edit
rather than a silent one.

---

## Determinism, and the one thing that cannot be deterministic

Two runs against one binary produce byte-identical documents, PDFs and thumbnails. That is not
tidiness: the gallery is uploaded with long-lived cache headers, so a release that rewrote every
asset for no reason would invalidate every cached copy and re-transfer the lot — and it is the only
way to tell "the engine changed" from "the pipeline is noisy".

Everything that could make it untrue is closed: the sample order is a declaration order and never a
directory listing, C1 carries `--deterministic` (FS-00 §3 R4), the child's environment is scrubbed of
every inherited `RENDLIO_*` and `PLAY_*` variable, and both documents go through one pinned JSON
writer.

**`report.json` is the exception, and it is exactly one member wide.** FS-09 makes `timings` a
wall-clock measurement and the schema makes it required, so a byte-identical report is not a promise
the CLI contract can keep. Rewriting it to a constant is not available either — the report is served
verbatim, and invented timings would be a lie told to every visitor. The suite therefore asserts
byte-identity over the whole tree with the reports named as the only expected difference, **and**
asserts that the reports differ in nothing but `timings`.

---

## Where it runs

`.github/workflows/apps-publish.yml`, after the whole CLI-conformance suite has run against the
image's own `/opt/rendlio` and before the GHCR push — so a gallery that cannot be built stops the
release. The step lifts `/opt/rendlio` verbatim out of the gated image, runs `generate` against it,
and uploads `artifacts/samples` as a workflow artifact.

No Azure login, no secret: everything it does is local to the runner.

### Same CLI, *not* the same environment — and that is a choice, not an accident

The step does `docker create` + `docker cp /opt/rendlio/.` and runs the lifted apphost **on the
`ubuntu-latest` runner**. It does not `docker run` the CLI inside the worker image. The tracked
scope for B2-17 said "the binary inside `ghcr.io/rendlio/converter-worker` — run via `docker run`",
so the departure is written down here rather than left to be found:

- **What survives.** The bytes. `/opt/rendlio` is copied out of `$WORKER_TAG` — the image this
  workflow is about to push — and the step above it has already SHA-256-pinned that path against the
  conformance image. "Same CLI" is exact.
- **What does not.** The process environment. Fonts are the one that will matter: FS-06 resolution
  reads what is installed, and once the real engine renders workbooks, a gallery converted on the
  runner would be laid out against GitHub's font set and its served reports would carry
  `fonts.substitutions` describing the runner rather than the worker.
- **Why it is inert today, measured rather than assumed.** The worker base is
  `mcr.microsoft.com/dotnet/aspnet:10.0` and installs no font package
  (`apps/converter-worker/Dockerfile`), and the binary in it is the contract stub, which renders no
  workbook at all — its PDF is a fixed banner. There is no font resolution happening on either side
  of the comparison, so today the two environments cannot produce different bytes.
- **Why the lift rather than a `docker run` shim.** A shim means the generator building
  `docker run --rm -v …:/in -v …:/out …` argument vectors and translating every path across the
  container boundary — which puts a second, untested argument grammar in front of the frozen one the
  whole lane exists to keep byte-exact (CONFORMANCE.md §1), and makes the tool require a Docker
  daemon to run at all, including in `apps-ci` and on a developer machine. The lift keeps the
  generator a plain process runner and keeps `CLI_UNDER_TEST` the only seam.

**This has to be revisited at swap day**, and it is filed rather than left here: once the engine
resolves fonts, "converted by the image's CLI" and "converted in the image" stop being the same
claim, and the honest answer is probably to run the whole generator inside a container built on the
worker image. See the follow-up work tracked against this lane.

---

## The ops half — publishing the gallery

**Not in this repository, deliberately.** Uploading to the `samples` container needs Azure data-plane
access that engine-repo CI does not have and must not acquire: deploys run from `Rendlio/ops` through
its own identities (`AZURE-CI-WIRING` §8), and the CI service principal holds no role on the
playground resource group until a human grants one. `apps-ci.yml` and `apps-publish.yml` both say so
in their headers, and a PR that adds a cloud credential to either is rejected.

What the ops step consumes and what it has to do:

1. Take the `apps-publish` run's `samples-gallery` artifact — the host-free tree described above.
2. Upload it into the public-read `samples` blob container **at the container root**, preserving the
   directory names, with `Cache-Control: public, max-age=31536000, immutable` and the content types
   `application/json`, `application/pdf` and `image/png`.
3. Resolve the gallery document for that container's origin — either by re-running `generate` with
   `--base <origin>` or by resolving `samples.v1.json`'s paths against it — and publish the result as
   the static `samples.json` the endpoint's CDN serves.
4. Set `PLAY_SAMPLES_BASE_URL` on the playground API revision to the same origin, ending in `/`. The
   service refuses to boot on anything that is not an absolute `https` URL ending in `/`.

Step 4 is what ties the two halves together: the committed document carries paths, the container
carries the assets, and that one setting is the only place the origin is written down.

---

## Running the suite — how many copies one machine takes

**Eight**, and the budget counts every test host on the machine rather than only this suite's.

Two rows in `ColdCacheRenderTests` serve the generated tree over a local socket and fetch it back.
They used to do it over TCP loopback, and on a machine that was already saturated those fetches were
torn down mid-flight — `An existing connection was forcibly closed by the remote host`, out of a
fetch the server had already answered in full. It was not an assertion failing and it was not a
deadline; it was the connection going away. RE-894 moved the two rows off IP entirely, and the
sections below are why the budget survives that move anyway.

RE-695 swept the number of concurrent runs across two cells — ten arms in all — on a 24-core Windows
box that was also carrying 40 spinning processes and one concurrent solution-wide `dotnet test`:

| concurrent runs of this suite | arms | rows | reset | worst arm | slowest row |
|---|---|---|---|---|---|
| 1, 2, 4, 8 | 4 | 30 | **0** | 0 of 16 | 7.2 s |
| 12 | 3 | 72 | **2** | 2 of 24 | 373 s |
| **16** | 3 | 92 | **36** | **21 of 32** | 584 s |

Every arm at sixteen reddened; one arm of three at twelve did; nothing at eight or below ever has.
Sixteen also cost two whole hosts before any test ran, with
`vstest.console process failed to connect to testhost process after 90 seconds` — the same
over-subscription arriving through the runner instead of through a socket, and it reads like a
crashed assembly rather than like a busy machine.

**Why eight and not twelve.** The second cell alternates the two counts — twelve first, then
sixteen, then twelve, then sixteen — so the cliff is the number of concurrent runs and not the
machine tiring over a descending sweep. But twelve is marginal rather than safe: it reddened in one
arm of three here, and RE-602 reddened at twelve on a machine carrying twice as many `dotnet`
processes. The variable is the machine's total concurrency and not this suite's share of it, so the
documented budget sits at half the measured cliff and below every count that has ever reddened.

**This was not a defect in the fixture, and no conduct of the fixture's fixed it.** The failures
arrive in bursts: one of them ended ten rows in ten different processes within 277 ms, on rows that
had been running for anywhere between 53 s and 348 s. No change to the loopback server reaches it —
which is what six candidate fixes measured over three rounds separately found. What did reach it was
not a change to the server's conduct but a change of transport, and the next two sections are the
evidence and the remedy in that order.

**What the reset actually is.** RE-824 put an ETW session on `Microsoft-Windows-TCPIP` across a
reddening arm and read the stack's own trace of a burst. Every connection that dies dies the same
way: its sending side retransmits a segment five times on this machine's 300 ms minimum-RTO ladder,
gives up with `terminating: retransmission timeout expired`, and sends the RST the row then reports
as `An existing connection was forcibly closed by the remote host`. The segments are being dropped
one loopback hop away with the reason `Bad source address` — 49 of 52 retransmissions in an isolated
repro, where one flow is in flight at a time and attribution is unambiguous. So the burst is a
burst of dropped packets rather than of tear-downs, and no conduct of a user-mode server is
involved in the abort at all.

The ladder from the loss to the abort is 18,620–18,670 ms over 24 connections in 16 processes — a
machine constant, since the minimum RTO and the retransmission count are the machine's. It is a
rigid delay line, so losses inside one window become failures inside a window of the same width:
one arm aborted eight connections in eight distinct process ids within 47 ms, on losses that fell
within 78 ms. So an abort lands
**18.65** seconds after the loss that caused it — and a row instant lands later again, by a
teardown lag measured at 1.1 s for that burst and about 51 s for three other rows in the same arm.
**A probe that wants the causing moment has to rewind both delays**, and the row instants above are
the loosest of the three clocks: right that there was a burst, and up to a minute out about when.
`LocalAssetServer`'s remarks carry the rest, including the one field of the drop event whose meaning
is deliberately left unresolved, and the four long-lived loopback flows that were never aborted.

**What the two rows do about it.** RE-894 took the IP receive path out of them: the fixture serves
and fetches over a **Unix domain socket** — `AddressFamily.Unix`, a path under the machine's temp
directory, and a `SocketsHttpHandler.ConnectCallback` on the client so the request URI stays an
`http` origin and every response assertion is untouched. Supported on Windows 10+ and on Linux, so
the lane stays cross-platform. It keeps everything the rows mean — real HTTP, a real socket, the
whole asset tree fetched back, a fresh connection per request, which is what "from a cold cache"
requires — and it drops the TCP port. A transport with no IP receive path in it cannot meet a drop
on one. The handler consults no proxy either (`UseProxy = false`): a connect callback decides where
the bytes go, not what the request line says, and with a proxy in the path — `HTTP_PROXY` set for
the process is enough — the request goes out in absolute form and this server answers it 404, which
would report a proxied box as a hole in the asset tree. The guard suite pins the flag and its
consequence.

**What that does NOT fix, and why the budget above still stands.** The budget counts test hosts
because over-subscription reaches this lane two ways, and only one of them was a socket. The other
is `vstest.console process failed to connect to testhost process after 90 seconds` — a host the
runner never reaches, before any test of ours runs, with no connection of this fixture's involved.
Eight is a property of the machine and it is unchanged. The retry that is NOT in the fixture is
unchanged too: RE-602 closed it and RE-824 said why — in the isolated repro the bad condition lasted
about two minutes across six consecutive attempts, and each attempt costs 18.65 s before it reports.

---

## Fixtures

`fixtures/README.md`. Three workbooks, all of them ours, all reproducible from
`SampleWorkbooks` — no corpus file is ever a sample: the corpus is not redistributable and lives
outside this repository (FS-13), and the gallery is served from a public-read container.

---

## Rules that apply here

Everything in `apps/README.md`: rule 1 (the engine's `src/`, `tests/`, `spec/` and FS-01..FS-13 are
M1-exclusive), the `PLAY_*` namespace, the dependency rule (only packages already pinned **and**
already recorded), and the test layout. The generator takes no packages at all and the suite takes
the same four the CLI-conformance suite does.
