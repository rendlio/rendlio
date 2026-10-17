# playground-telemetry

The FS-16 §9 metric contract, in one place, for the whole playground service family: the API
(uploads), the converter worker (conversions, durations, exit codes, report aggregates, queue depth)
and — once that service exists — the jobs (emails, cleanup).

**Contract of record:** FS-16 §9 (private — ops repo), plus §5 step 7 ("Emit metrics from
report.json aggregates (§9) — counts only, never content") and URS §9.5, whose fidelity dashboard is
fed by `rendlio_play_report_feature_status_total`.

```
apps/playground-telemetry/
  src/Rendlio.Playground.Telemetry/          # the names, the labels, the recorder. ZERO packages.
  tests/Rendlio.Playground.Telemetry.Tests/  # the snapshot, the label sets, the privacy rules
```

---

## The ten metrics

| metric | type | labels |
|---|---|---|
| `rendlio_play_uploads_total` | counter | `outcome=accepted\|rejected` |
| `rendlio_play_upload_rejected_total` | counter | `reason=size\|rate\|turnstile\|extension\|magic\|encrypted\|options\|disabled` |
| `rendlio_play_conversions_total` | counter | `status=done\|invalid_input\|resource_limit\|timeout\|internal_error\|poison` |
| `rendlio_play_conversion_duration_seconds` | histogram — buckets 1, 2, 5, 10, 20, 30, 45, 60, 90 | — |
| `rendlio_play_queue_depth` | gauge | — |
| `rendlio_play_engine_exit_code_total` | counter | `code=0\|1\|2\|3\|4\|5` |
| `rendlio_play_report_feature_status_total` | counter | `feature_id`, `status=rendered\|approximated\|unsupported\|skipped` |
| `rendlio_play_report_warning_total` | counter | `code` (a W-code) |
| `rendlio_play_emails_sent_total` | counter | `template` |
| `rendlio_play_cleanup_deleted_blobs_total` | counter | — |

**Eight of the ten have a producer today; two do not.** `rendlio_play_emails_sent_total` and
`rendlio_play_cleanup_deleted_blobs_total` are called from nowhere outside the suites, because the
jobs service that would call them does not exist yet: FS-16 §5 step 8 *enqueues* a mail rather than
sending one (§9 counts mails **sent**, which is the sender's count to take), and there is no cleanup
host at all. Both are on the port, instrumented and tested, so the whole §9 table is pinned by one
snapshot rather than one per lane — but a dashboard panel built on either one today would never
fill. The converter worker's `rendlio_play_queue_depth` is a third of the same kind and its README
says so: reported, and empty until B2-04b gives the worker a queue it can read.

**Those labels and no others.** A missing label makes a dashboard empty and somebody notices within
the hour; an extra label silently re-scopes every series under that metric and nobody notices until
a rate stops adding up. The worker's own `mode` dimension on `rendlio_play_conversions_total` was
exactly that kind of addition — useful, defensible, and not in the table — and it is gone (see the
converter worker's W-OPEN-3). `MetricLabelSetTests` is what stops the next one.

`rendlio_play_report_feature_status_total` takes **one increment per `features[]` entry per
conversion**, not the entry's own `count`. §9 calls an entry a "feature occurrence aggregate", and
the dashboard question is "in how many conversions was this feature approximated" — a per-cell count
would let one pathological workbook dominate the board.

Everything is on **one meter**, `Rendlio.Playground` version `1.0.0`, so a host subscribes with a
single `AddMeter` and a metric moving between the three services is not a dashboard change.

---

## Counts, durations and codes — never content

FS-16 §9: "Counts and durations only — NEVER file names, content, hashes, IPs, or emails". PLAY-30
and SEC-04 say the same from the product side. Two mechanisms hold it, and they are different
because the values come from different places:

- **A label value that is a constant of this assembly** — an outcome, a rejection reason, a
  conversion status — is checked, and a wrong one **throws**. The only way to pass one is a bug at
  the call site.
- **A label value that arrives from outside** — a `feature_id` or a W-code out of `report.json`, an
  exit code from the operating system, a mail template — is checked against `PlaygroundLabelValues`
  and **dropped**, with one log line naming the metric and the reason and never the value. A
  malformed report must not fail the job that produced it, and a string that turned out to be
  content must not reach an instrument on its way to being rejected.

The two report patterns are `schemas/compat-report.v1.schema.json`'s own, character for character:
the schema is the contract the CLI writes to, so a value the schema would reject cannot have come
from a conforming report. `MetricPrivacyTests` holds them against the schema file and drives the
recorder from a schema-shaped report whose every optional field carries a sentinel — a sheet name, a
cell reference, a user's file name, an address, a hash, a warning message that names a chart.

`NoContentInTelemetryTests` is the grep-style half: it scans every `.cs` file under the three
services' `src/` trees and fails on a logging or metric call that also mentions `StandardError`,
`FileName`, `InputBlob`, `BlobPath`, `Sha256`, `Email`, `ClientIp`, `RemoteIpAddress` or
`UserAgent`. That proves it for the paths nobody has written yet.

**A call, not a line** — and that is the difference between a scan and a green tick. Every logging
call in this lane with more than three arguments is wrapped one argument per line, so a line filter
would need the logger token and the forbidden identifier on the same line and would never see them
together: `_logger,` sits alone on one line and `message.InputBlob,` on another, and neither is an
offender by itself. So the lines are folded back into logical statements first — comments dropped
rather than treated as boundaries, so one placed above the offending argument cannot hide it — and
both filters run over the joined text. The fixture-bites row uses the wrapped shape for the same
reason.

### Cardinality is bounded, and something enforces it

§9: "Cardinality is bounded: `feature_id` by the registry (spec/features.yaml), `code` by the W-code
tables." A pattern bounds the **shape** of a value; `CardinalityGuard` bounds the **number** of them
(1024 distinct feature ids, 64 templates), because a CLI bug that appended something per-conversion
to a registry id would pass the pattern on every job and add a series on every job. First-come, and
deliberately not an eviction policy: a gap in a chart is legible, a chart that silently re-scopes
itself is not.

`FeatureRegistryShapeTests` reads `spec/features.yaml` — read-only; that tree is M1-exclusive
(`apps/README.md` rule 1) — and fails if any registry id would be dropped, if the longest id
outgrows the label-length bound, or if the registry grows past the distinct-id ceiling.

---

## Settings

| Variable | Default | What it does |
|---|---|---|
| `PLAY_OTEL_ENDPOINT` | *(unset — no exporter)* | The OTLP collector the metrics are exported to — its **base** address, absolute `http`/`https`. |
| `PLAY_OTEL_PROTOCOL` | `grpc` | Which OTLP transport: `grpc` or `http/protobuf`. |

**A base address, and `http/protobuf` gets `/v1/metrics` appended to it.** Not a detail: assigning
`OtlpExporterOptions.Endpoint` in code turns the SDK's own signal-path append **off**, so a host that
handed the exporter the bare collector address would POST every export to the collector's root and be
refused there — a revision that boots clean, records every instrument, and leaves the §9 dashboards
empty with nothing said. gRPC carries the signal in the method name rather than the path and is
unaffected, which is why the default transport hides it. `PlaygroundTelemetrySettings.ExporterEndpoint`
is what a host passes on, so one value works under either protocol and switching `PLAY_OTEL_PROTOCOL`
alone moves a revision between transports; an address already ending in `/v1/metrics` is not given a
second one, and either spelling of it — with or without a trailing slash — derives the same URL. Both
hosts' `OtlpExporterWiringTests` assert the URL the exporter is actually given, which is the only
place it is observable — the SDK's `AppendSignalPathToEndpoint` is internal to it.

Both are in the `PLAY_*` family and **not** the OpenTelemetry SDK's own `OTEL_*` variables: those
are read by the SDK before any of this code runs, which would make the exported endpoint depend on
which of two spellings a revision happened to set. Neither is a secret and neither may become one —
an OTLP endpoint is an address, and an exporter that needed a key would take it from the platform's
managed identity.

A malformed value **fails the boot**, the same rule the rest of the lane applies to anything fixed
for the lifetime of a revision. **No endpoint means no exporter, and the instruments still record**:
that is the local loop's normal state and the reason `dotnet-counters` shows every §9 metric with no
collector anywhere.

---

## Why this is a sibling lane directory, and why it takes no packages

The obvious home for a shared library is `apps/playground-api/src/` or
`apps/converter-worker/src/`. It cannot be either, and the reason is a gate rather than a
preference.

`tools/licence-gate.Tests/RealRepositoryTests.Every_apps_only_pin_names_every_lane_project_directory_its_group_serves`
reads the lane roots out of each `apps/` `ItemGroup` `Label` in the root `Directory.Packages.props`,
takes every directory under them that holds a committed `packages.lock.json`, and requires **every**
pin in that group to name **every** one of those directories in its `spec/dependency-policy.json`
`projects` list. A new project directory under either lane root therefore reddens that assertion —
in the **engine's** own suite, on every PR — until all 44 of ADR-010's rows name it. `spec/` is
M1-owned and this lane may not edit it, so that is an M1-queue item, and "filing the lane PR first
just makes the engine's CI red for everyone" (`apps/README.md`, "Dependencies").

A sibling lane root is outside that assertion's reach. **And this project resolves no NuGet package
at all**, so `DEP008` has nothing to fire on either: everything here is the shared framework —
`System.Diagnostics.Metrics` for the instruments, and the DI / configuration / logging abstractions
for the registration helper.

**The exporter is therefore NOT here.** `OpenTelemetry`, `OpenTelemetry.Extensions.Hosting` and
`OpenTelemetry.Exporter.OpenTelemetryProtocol` are `PackageReference`s, and those rows name the four
`apps/playground-api` and `apps/converter-worker` project directories and not this one. So each host
wires its own exporter — `Rendlio.Playground.Api.Metrics.PlaygroundApiTelemetry` and
`Rendlio.Playground.Worker.Diagnostics.WorkerTelemetry` — out of the meter name, the histogram
boundaries and the settings this project publishes. Twelve lines per host, and it is the containment
mechanism working rather than a workaround for it.

An exporter subscribes to a meter **by name**, so nothing here needs an OpenTelemetry type to be
exported, and nothing here changes if the sink does.

### OTLP, and not the Azure Monitor exporter

ADR-010 pinned both sinks because "the choice of sink is Lane B's and has not been made". It is made
here, and it is OTLP: §9 names the destination as Azure Monitor **managed Prometheus**, which
ingests over OTLP through the platform's OpenTelemetry agent, while
`Azure.Monitor.OpenTelemetry.Exporter` writes to Application Insights — a different store, queried a
different way, and not the one the §9 dashboards read. ADR-010 also says the pin not chosen should
be dropped once the choice has stood a milestone; dropping it edits the root pins file and
`spec/dependency-policy.json`, so it is an M1-queue item and is filed rather than done here.

---

## `[OPEN]` items against FS-16 §9

1. **The `template` label has no roster.** Every other label in §9's table enumerates its values;
   `rendlio_play_emails_sent_total{template}` does not, and inventing one would be inventing part of
   the contract. The documented fallback is the pair of bounds §9 does imply: a short lowercase
   kebab-case identifier (`PlaygroundLabelValues.IsEmailTemplate`) and a distinct-value ceiling of
   64. A value outside either is dropped and logged, never coerced. Resolve by quoting §9's template
   roster, or by pointing this at the jobs service's own once B2 has one.
2. **FS-16 §3.1 step 4 has no `reason`.** The eight values §9 lists cover ladder steps 1, 2, 3, 5, 6,
   7 (twice) and 8 — there is none for step 4's `missing_field`. The documented fallback is that the
   rejection still counts in `rendlio_play_uploads_total{outcome=rejected}` and only the per-reason
   breakdown is silent about it. Same `[OPEN]` the API README records as its number 12.

---

## Rules that hold here

- **Counts, durations and codes only.** Never a file name, a byte, a hash, an address or an email —
  in a metric name, a label name or a label value.
- **No new label without an FS-16 §9 amendment.** A label the table does not list is rejected
  gold-plating however useful it would be.
- **Zero NuGet packages in `src/`.** The paragraph above explains what depends on it. A package here
  is not an M1-queue item, it is a redesign.
- **`spec/` is read, never written.** `apps/README.md` rule 1.
- **No clock, no network, no randomness.** The engine's analyzers do not reach this tree; the rule
  does.
