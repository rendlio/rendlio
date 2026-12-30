# CLI conformance suite — the swap-day contract

**What this is.** The executable definition of the seam between the playground worker and the `rendlio` CLI. Per PARALLEL-WORK-2026-10-07 ("FS-16 stub contract", requirement 1), this suite — not folklore — is what both binaries must pass: the stub (`apps/stub-cli`) today, the real CLI at M1. Swap day is proven by replacing one binary in the worker image and re-running this suite green. Where this file and an FS disagree, the FS governs (FS-10 for the CLI contract, FS-09/schema v1 for the report, FS-16 for the worker's use of both).

**Monorepo home:** `apps/cli-conformance/` — a test project (xUnit, .NET 10) plus the fixture files below. The binary under test is selected by the `CLI_UNDER_TEST` environment variable (absolute path; deliberately NOT in the `RENDLIO_*` family — that namespace belongs to the engine, FS-00 §2 / WI-F); CI runs the suite twice at swap time, once per binary, and always at least against the binary baked into the current worker image.

## 1. The exact command matrix (FS-16 §5; syntax per FS-10 §1–§2)

These are the only invocation shapes the worker ever produces. The suite executes each shape verbatim (paths substituted):

| # | Invocation | Env | Used for |
|---|---|---|---|
| C1 | `rendlio sheets convert {in}.xlsx -o {out}.pdf --deterministic --timeout 60 --max-memory 3072 --report {report}.json` | `RENDLIO_SANDBOX=1` | every convert job (FS-16 §5 step 3) |
| C2 | C1 + `--format pdfa` | `RENDLIO_SANDBOX=1` | convert job with `options.pdfa` (there is no `--pdfa` flag — FS-16 §5) |
| C3 | `rendlio sheets convert {in}.xlsx -o {thumbs}/ --format png --dpi 96 --pages {selection} --png-pattern "thumb-{page}.png"` | `RENDLIO_SANDBOX=1` | thumbnails after a successful convert (FS-16 §5 step 5) |
| C4 | `rendlio sheets diagnose {in}.xlsx --report {report}.json` | `RENDLIO_SANDBOX=1` | diagnose-only privacy jobs (FS-16 §3.4/§5) |

**C3's `--pages` is `{selection}` and not the literal `1-3`, and that is a ruling this document owes FS-10 OPEN-10.** The row was written `--pages 1-3` after FS-16 §5 step 5, whose own "(N ≤ 3)" reads the selection as an intersection — three pages if there are three, fewer if there are not. OPEN-10 shipped the other reading: a selection naming a page the document has not got is **refused, exit 3, no document written**, with a message naming the smallest page past the end. Measured on the real binary against this lane's own two-page `valid.xlsx`: `rendlio: --pages '1-3' selects page 3, and this workbook paginates to 2 pages`, exit 3, zero images. A literal `1-3` therefore produces no thumbnail at all for any document under three pages — which is most documents — so the shape carries a value and every C3 caller computes it: **`1-N` where N = min(3, the C1 report's `pages.count`)**, and the caller has that count already because FS-16 §5 runs step 5 after the convert of step 3. The clamp is part of the invocation and not a convenience of one consumer, so the worker (`apps/converter-worker`, `CliInvocation.ThumbnailSelection`), the sample-gallery generator (`apps/playground-samples`) and this suite (`Invocations.ThumbnailPages`) each spell the same arithmetic, `SourceParityTests` holds the two copies together, and row **T16** below runs an unclamped selection against the binary so that the refusal this rule exists for is asserted rather than assumed. Where FS-16 §5's "(N ≤ 3)" and FS-10 OPEN-10 disagree, this file's own header settles it — the FS governs, FS-10 for the CLI contract — and the FS-16 amendment that catches its text up is the ops repository's to make, like the product segment below (RE-642).

**`-o` names a directory that must already exist, and the caller creates it.** The same class of ruling, from OPEN-21 rather than OPEN-10, and it is C3's because C3 is the only shape whose `-o` is a directory: an absent one is invalid input under `--format png`, refused before the input is opened — `rendlio: no directory '…' for '-o …'; create it, or name one that exists`, exit 3. The worker already creates `/tmp/{jobId}/thumbs/` because it owns that tmpfs directory, and the rows below create theirs.

**The `sheets` product segment is part of every shape, and it is FS-10 §1's, not this file's.** §1 fixes the grammar as `rendlio sheets <command>` and states that the segment is "required in the documented grammar"; the container ENTRYPOINT is the bare binary precisely so that `docker run ghcr.io/rendlio/sheets sheets convert …` is typed the same way — one grammar everywhere. This header's own rule settles the disagreement it creates: FS-16 §5 (ops repository) still quotes the pre-A2 bare verb (`rendlio convert …`), and where this file and an FS disagree the FS governs — FS-10 for the CLI contract. So the vectors above, the worker's own (`apps/converter-worker`, `CliInvocation`) and the sample-gallery generator's carry the segment today, and the FS-16 amendment that catches its text up is the ops repository's to make (RE-642). Left as it was, the day `CLI_UNDER_TEST_KIND=real` is armed against a binary implementing FS-10 §1 every row below would fail on a usage error before reaching its own assertion.

Standing assertions on every run of every row, both binaries:

1. **Schema:** if `--report` was given and exit ≤ 4 from a run that **reached input processing** (rows T1–T12, T14, T15), `report.json` exists and validates against `schemas/compat-report.v1.schema.json` (JSON Schema draft 2020-12, `additionalProperties` enforced). Usage-error invocations (T13) are **exempt**: the FS-10 exit-3 class covers both invalid input and invalid usage, and only the former produces a report — each of T13's four is decided from the command line alone, before the input is opened, so no pipeline ever ran. **T16** is exempt too, and for the other reason: it is a C3 run, and C3 asks for no report at all, so the antecedent is never met however far the pipeline got — and it got far, since the refusal names the page count and so the workbook was read. Those two are the whole of the exempt set, which is what makes the covered list above §2's rows minus them. Where that line falls is FS-10 §2's to draw and not this file's, and one case reads like usage and is not: an unknown `--sheets` name is matched against the workbook that was read, so §2 puts it on the invalid-input side and it is row **T15**, never a T13 arm. T4–T6 and T15 are the invalid-input report coverage.
2. **Consistency:** `result.exitCode` == process exit code; `result.status` matches the FS-09 §4 ladder for that code; `mode` matches the verb.
3. **Streams:** stdout carries nothing unless `-o -` (FS-10 §1); human text is on stderr only.
4. **No partial output:** on exit 3/4/5 the document output path does not exist (FS-10 §4).
5. *Retired.* There is no licence-dependent output to assert. A clean convert carries no `warn` or `error` entry and exits 0; `info` entries may be there (FS-09 §4).
6. **Filename privacy:** every report produced by the worker-shaped invocations (C1–C4) has `input.fileName` **absent** — FS-16 §3.1 step 10: "the report's optional `input.fileName` stays absent (privacy)". The field is schema-optional, so the stub simply never emits it. If the real CLI turns out to emit it for file inputs, that is a cross-FS conflict (FS-16 §3.1 vs FS-09's unpinned optionality) — file it as a spine RFC alongside OPEN-A (see OPEN-C), never solve it stub-side or by silently stripping in the worker without an FS-16 §5 amendment.

## 2. Contract table by input class

"Stub trigger" = how the fixture produces the class on the stub; "Real trigger" = on the real CLI. Rows whose two triggers are the same file are the strongest contract rows — same bytes in, same code out.

| Row | Input class | Fixture | Invocation | Exit | Report assertions | Stub trigger | Real trigger |
|---|---|---|---|---|---|---|---|
| T1 | valid xlsx | `valid.xlsx` (2 sheets) | C1 | **0** | status `success`; no `warn` or `error` in `warnings[]` (FS-09 §4 leaves room for `info` at exit 0); `pages.count` ≥ 1; `sheets[]` names `Summary`,`Data`; `input.sha256` = actual SHA-256 of fixture; `options` echoes `deterministic:true` and C1's two limits in FS-10 §7.1's own keys — `timeoutSeconds` 60, `maxMemoryBytes` 3221225472 (that table's key is bytes, not the flag's megabytes) | same file | same file |
| T2 | valid xlsx, PDF/A requested | `valid.xlsx` | C2 | **0** | as T1; `options` echoes format `pdfa` | same file | same file |
| T3 | thumbnails | `valid.xlsx` | C1, then C3 with the selection its report clamps to | **0** | exactly `thumb-1.png`..`thumb-N.png` exist, N = min(3, `pages.count`), each a valid PNG (signature + decode) | same file | same file |
| T4 | not-a-zip | `notazip.xlsx` (random bytes) | C1 | **3** | status `invalid-input`; no output file; stderr names the problem and remedy | same file (magic check) | same file (FS-01 W1001) |
| T5 | encrypted CFB | `encrypted.xlsx` (D0 CF 11 E0 A1 B1 1A E1 header) | C1 | **3** | status `invalid-input`; stderr message mentions password removal | same file (magic check) | same file (FS-01 W1002 / FS-12 SEC-encrypted-cfb) |
| T6 | ZIP but not a workbook | `renamed.xlsx` (docx bytes) | C1 | **3** | status `invalid-input`; no output — this is FS-16 §13 `play-renamed-zip`: passes the API's magic check, fails in the engine | same file (no `xl/workbook.xml`) | same file |
| T7 | xlsm with VBA | `vba.xlsm` (contains `xl/vbaProject.bin`) | C1 | **2** | output written; `features[]` has a VBA entry, `count` ≥ 1; status `unsupported-content` — per FS-16 §13 `play-xlsm-with-vba` | same file (entry detection) | same file — **but see OPEN-A** |
| T8 | oversize / hostile (resource limit) | zip bomb | C1 | **4** | status `resource-limit`; no output file; worker maps to `failed/resource_limit` (FS-16 §5 step 4) | `PLAY_STUB_EXIT=4` on `valid.xlsx` (stub hook — the stub does not inflate archives) | FS-12 `SEC-zip-bomb` fixture, once available from the engine repo's `spec/fixtures/SEC/` |
| T9 | timeout | slow conversion + `--timeout 1` | C1 with `--timeout 1` | **4** | status `resource-limit`; `warnings[]` contains `W8109` whose message names the timeout — this is what lets the worker distinguish `failed/timeout` from `failed/resource_limit` (FS-16 §5 step 4) | `PLAY_STUB_SLEEP_MS=1500` on `valid.xlsx` | **[OPEN — decide via issue]** the real CLI has no test hook; candidate: reuse the engine's generated `SEC-timeout-1m-rows` fixture (FS-12) with `--timeout 2`. Needs M1-team confirmation that the apps lane may consume generated SEC fixtures — file the issue before swap day |
| T10 | internal error | crash injection | C1 | **5** | worker maps to `failed/internal_error` + ops alert; message asks for an issue with `--verbose` | `PLAY_STUB_EXIT=5` | **[OPEN — decide via issue]** no defined way to force exit 5 on the real binary; acceptable to leave real-CLI T10 untested and rely on the worker-side poison/hard-kill integration tests (`play-poison-message`) |
| T11 | diagnose, clean file | `valid.xlsx` | C4 | **0** | mode `diagnose`; `pages.count` == 0 (FS-09 §5); `rendered` entries present (diagnose-only, FS-09 §3); **no document written anywhere**; no cell content in any string (sentinel leak check, ENG-12) | same file | same file |
| T12 | diagnose, VBA file | `vba.xlsm` | C4 | **2** | as T11 plus the VBA `unsupported` entry; still no document | same file | same file |
| T13 | usage errors | n/a | unknown command (`sheets transmogrify`); a bare verb with no `sheets` segment (`rendlio convert …`, the pre-A2 grammar); missing `-o`; `--recalculate strict-v1` | **3** each | usage/message on stderr; no output; **no report** — every one of the four is refused before the input is opened | same commands | same commands |
| T14 | sandbox acknowledgement | `valid.xlsx` | C1 (`RENDLIO_SANDBOX=1` is set on every row already) | as row | run does not fail because of the env var; real CLI additionally hard-disables fonts-dir/system fonts/strict-v1 (FS-12 §16) — asserted by the engine's own `SEC-sandbox-options` fixture, not re-tested here | acknowledge no-op | FS-12 §16 |
| T15 | option names a sheet the workbook has not got | `valid.xlsx` | C1 + `--sheets NoSuchSheet` | **3** | status `invalid-input`; a report **is** written — the name is matched against the parsed workbook, so this is an input refusal and not a T13 usage error (FS-10 §2); `pages.count` 0; no output; stderr names the name and the remedy | same command | same command |
| T16 | option names a page the document has not got | `valid.xlsx` | C3 with `--pages 1-99` | **3** | no image written into the (caller-created) output directory; **no report** — C3 asks for none; stderr names the option and the value. FS-10 OPEN-10's shipped fallback, and the reason C3's selection is clamped (§1) | same command | same command |

The API-level 10 MB cap (`413 file_too_large`) is deliberately **not** in this table: the worker never sees an oversize upload — that check is FS-16 §3.1 step 2 and is covered by the service integration tests (`play-oversized-11mb`), not by the CLI seam.

**Stub sandbox/limit fidelity notes (T8/T14 surface, written down so no deviation is silent):** the stub's forced exit-4 path emits W8110 with the FS-12 §14 normative byte template ("Memory use exceeded the {max}-byte cap", cap = `--max-memory` MB × 1048576; the "simulated" marker goes to stderr, never into the report message); and under `RENDLIO_SANDBOX=1` the stub rejects **both** `--fonts-dir` and `--use-system-fonts` with the W8112 wording, exit 3 (FS-12 §16 hard-disables the fonts directory and system-font enumeration in sandbox mode). Neither path is exercised by the four worker invocation shapes; the engine's own `SEC-sandbox-options` fixture is the authority for the real CLI (T14).

## 3. Stub-only hooks (never on the real CLI)

| Hook | Effect | Used by |
|---|---|---|
| `PLAY_STUB_EXIT=1` | force one `warn` warning → status `warnings`, exit 1 | worker tests of the exit-1 `done` path |
| `PLAY_STUB_EXIT=2` | force one `unsupported` feature entry → exit 2 | worker exit-mapping tests without an .xlsm fixture |
| `PLAY_STUB_EXIT=4` | simulate resource limit: no outputs, report `resource-limit/4` | T8; worker `failed/resource_limit` path |
| `PLAY_STUB_EXIT=5` | simulate internal error: exit 5, no report | T10; worker `failed/internal_error` + alert path |
| `PLAY_STUB_SLEEP_MS=n` | sleep n ms before finishing, so a real `--timeout` fires | T9; worker 90 s hard-kill backstop test (set sleep > 90 000) |

The hooks live in the `PLAY_*` family this lane already owns (like `PLAY_CLI_CONVERT`/`PLAY_CLI_DIAGNOSE` and the kill switch) — deliberately **not** in `RENDLIO_*`, which is the engine's namespace (FS-00 §2), same rule as `CLI_UNDER_TEST` above. They therefore cannot collide with any engine-defined variable, and asserting they are inert on the real CLI is unnecessary: the real CLI never reads `PLAY_*` vars. Conformance rows select the trigger per binary via `CLI_UNDER_TEST_KIND=stub|real`.

## 4. Open rows

| # | Issue |
|---|---|
| OPEN-A — RE-236 | **Cross-FS conflict, needs a spine RFC to the M1 team (dispatch rule 3):** FS-16 §13 (`play-xlsm-with-vba`) expects the VBA feature as `unsupported` → exit 2, but FS-09 §3 classifies a VBA project as `skipped` ("intentionally outside conversion semantics"), which per the FS-09 §4 ladder would NOT produce exit 2. The stub follows FS-16's fixture expectation for now (playground is its consumer); whichever text the RFC amends, row T7 and the stub change the same day. |
| OPEN-B — RE-236 | T9/T10 real-CLI triggers (see rows) — file the fixture-reuse issue with the M1 team before swap day. |
| OPEN-C — RE-236 | **`input.fileName` on the real CLI (standing assertion 6):** FS-16 §3.1 step 10 requires the field absent in playground reports, but FS-09 leaves the CLI's own emission behaviour for file inputs unpinned. If the real CLI emits it, assertion 6 fails at swap day by design — the resolution is a spine RFC to the M1 team (pin FS-09/FS-10 behaviour, or amend FS-16 §5 with a worker-side strip), never a local workaround. |
| OPEN-D — RE-255 | **Row T5's remedy message has no trigger on the real binary, and the fixture is why.** T5 asks stderr to "mention password removal"; FS-01 §1.1 rule 2 refines a CFB refusal by scanning the first 4 MiB for the UTF-16LE stream names `EncryptedPackage` (→ names password removal) and `Workbook`/`Book` (→ names legacy `.xls`), and this lane's `encrypted.xlsx` is the 8-byte CFB signature plus arithmetic filler (`fixtures/README.md`) — so neither name is there and the unknown-CFB message the engine emits is the **correct** refinement. The stub reaches the message from the magic bytes alone, which is what let the row's two cells sit together while only one binary was ever pointed at them. Everything T5 shares with T4 and T6 holds on both. Whether §2's fixture column gains a fixture carrying that stream (FS-01's own `PARSE/encrypted-cfb`, FS-12's `SEC-encrypted-cfb`) or its assertion column loses the claim is a contract edit, and the lane's own — not the M1 team's, and not RFC-0001's. |

The first three are carried by **RE-236**, which files them as RFC-0001
(`docs/rfc/0001-vba-status-fs16-vs-fs09.md`) in the engine repo: §2 answers OPEN-A, §3 OPEN-C,
§4 OPEN-B, and §5 states what the M1 team is asked to return. The tracker key sits in the `#`
column because RFC-0001 quotes these issue cells verbatim. OPEN-D is not one of RFC-0001's asks and
must not be added to it: no two normative texts disagree there — a row of this document and a
fixture of this lane do.

Nothing in RFC-0001 is applied yet; until each answer lands, the rows above stand exactly as
written and the suite follows them. Where each ruling lands in the suite — stated here rather than
in a third column, because those cells stay byte-identical for the RFC's quotations:

- **OPEN-A** — rows T7 and T12 state these expectations only through the suite's `VbaContract`,
  so the ruling is one edit there. Since the progressive leg was armed (§5, 2026-11-12) row T12
  also skips against `CLI_UNDER_TEST_KIND=real` naming OPEN-A, rostered like T8–T10: the real
  binary follows FS-09 §3 there — exit 1 with `W1010` — and a row rewritten in that direction ahead
  of the ruling would have made the ruling by commit.
- **OPEN-B** — RFC-0001 §4 also carries the correction that T8's cited `SEC-zip-bomb` does not
  exist. Until it is answered, rows T8–T10 skip against `CLI_UNDER_TEST_KIND=real` naming OPEN-B,
  and the skips are rostered in the suite's `RealLegRosterTests`.
- **OPEN-C** — RFC-0001 §3 corrects this row's premise: FS-09 §2's shape block and
  `src/Rendlio.Report` already pin the field *present* for file inputs, so the real leg fails here
  by default rather than by chance. Measured on the real binary when the leg was armed: rows T4,
  T5, T6 and T11 each produce a report carrying the field and are otherwise green. The decline is
  therefore at the **assertion** and not at those four rows — `FileNamePrivacyTests` states
  assertion 6 as its own subject and is the rostered skip — because declining the rows instead
  would leave the leg running no engine parsing at all, which is the whole of what §5 starts.
- **OPEN-D** — row T5's message claim is its own test for the same reason, stub-only and rostered;
  the row's class assertions stay on the leg.

## 5. Progressive integration (dispatch requirement 2)

`diagnose` needs parsing + reporting only — no layout, no emit. As soon as the engine's `F-PARSE-diagnose` lands (well before `convert`), CI adds a third suite leg: **real CLI, rows T4–T6, T11–T13** (`CLI_UNDER_TEST` → the engine build's binary). The worker image then carries the real binary for `mode: "diagnose"` queue messages and the stub for `mode: "convert"`; the worker reads `PLAY_CLI_CONVERT` / `PLAY_CLI_DIAGNOSE` (both default `rendlio`; PLAY_* like the FS-16 kill switch, never `RENDLIO_*` — that family is the engine's) so the image can point them at different binaries during the transition and back to one at swap day. That is the entire "diagnose-goes-real" path: no code change in the worker, two config values and an image rebuild.

**Done — 2026-11-12 (RE-255).** `F-PARSE-diagnose` is in `spec/features.yaml` with fixture
`PARSE/cli-diagnose`, and `src/Rendlio.Cli` carries `DiagnoseCommand.cs` behind the real
`Program.cs`. What that commit did, and what it measured:

- **The leg.** `apps-ci.yml`'s `playground-real-cli` job lost its `if: false` and runs on every
  trigger, publishing `src/Rendlio.Cli` and pointing `CLI_UNDER_TEST` at it with
  `CLI_UNDER_TEST_KIND=real`. `src/**` joined both `paths:` lists in the same commit — a leg that
  exists to catch engine drift and that no engine change can start catches none of it.
- **The rows.** T4, T5, T6, T11, T13's usage errors and T15 pass against the real binary; T12 and
  two claims inside other rows are declined and rostered, on OPEN-A, OPEN-C and OPEN-D above. No
  expectation was rewritten to match what the binary does: each row's cells still say what they
  said, the stub leg still holds every one of them, and each decline names the row that owes the
  answer — measured on both platforms. Green on this leg is therefore cases kept and cases
  declined rather than every selected case asserted, and the cardinal is
  `selected=38 kept=35 declined=3` (34/31/3 when this paragraph was written; the convert rows of
  the 2026-12-04 amendment below moved it, and the declines did not move at all). That is a count
  of what the filter selects rather than an
  invariant — a test added to any of the four always-selected trait groups moves it, as one did
  between this section being written and being read — so it is derived rather than transcribed:
  `RealLegRosterTests` recomputes all three from the leg's own `--filter` and this line is red
  when the two disagree. The span is what that test reads; the sentence around it is free.
- **The image.** The build stage publishes `src/Rendlio.Cli` to `/opt/rendlio-real/` alongside the
  stub at `/opt/rendlio/`, and the final stage pins `PLAY_CLI_CONVERT=/opt/rendlio/rendlio` and
  `PLAY_CLI_DIAGNOSE=/opt/rendlio-real/rendlio`. Exactly as this section promised: two config
  values and an image rebuild, no worker code touched. `/opt/rendlio-real` is deliberately off
  PATH, so the bare `rendlio` of FS-16 §5 step 3 keeps meaning one file; `apps-publish.yml` reads
  `PLAY_CLI_DIAGNOSE` back out of the image config and runs the binary it names.

  Eight build inputs rather than one, which a reader of "two config values" would not guess and swap
  day inherits: the image build context needs `src/` **and** seven paths outside it. Six of them
  because three engine projects embed six resources from outside their own cones, while the
  image's ignore file excludes the directories holding them. `src/Rendlio.Layout` embeds
  `spec/icons/cf-icons.json` (FS-04 §5.10's normative artefact) and, since RE-1299,
  `spec/drawing/preset-geometries.json` (the DrawingML preset-geometry catalogue — a plain include
  that stopped every worker image build from apps-publish run 35196707326 on 2026-12-04 until its
  COPY line was added) and, since RE-1890, `spec/fonts/excel-line-metrics.txt` (the heights of the
  lines Excel prints); `src/Rendlio.Cli` embeds
  `schemas/regional-profile.v1.schema.json` (FS-10 §2's schema) and `spec/regional-profiles/*.json`
  (FS-02 §16.4's presets); and `src/Rendlio.Recalc` embeds `spec/recalc-profile-v1.yaml` (FS-11
  §6's published promise), which this publish reaches because `src/Rendlio.Engine` references that
  project. Found by building the image, not by reading it — with `COPY src/` alone the publish
  stops at `CSC : error CS1566` once, and then again on the next plain include after the previous
  one is copied in: `Rendlio.Cli` reaches `Rendlio.Layout` through `Rendlio.Engine`, so Layout's
  compile fails first and the Cli diagnostic is not reachable until the Layout one is fixed. The
  three plain includes were each measured a merge apart, the last of them only after six
  consecutive landing pushes had built no worker image at all (RE-1176 in, RE-1357 out). The preset
  include is the one wildcard and stops nothing: it matches no file and the CLI ships with an empty
  preset catalogue, which is why RE-1255 taught `WorkerImageTests` to read a glob down to its
  directory rather than skip it. The sixth path outside `src/` is not an `EmbeddedResource` and
  fails louder than any of them: `src/Rendlio.Recalc` also ships the recalc shim's
  `THIRD-PARTY-NOTICES.txt` out of `native/` as a `None` item, and an absent one stops the publish
  with `MSB3030` (RE-1182). All seven COPY lines survive B2-20: only the stub publish and the second
  `PLAY_CLI_*` value go away.

  The image was then built and asked, on the transition state: `command -v rendlio` answers
  `/opt/rendlio/rendlio`; `/opt/rendlio-real` is absent from `PATH`; the two settings' binaries
  identify as `rendlio 0.0.1-stub …` and `Rendlio Sheets 1.0.0 …` respectively; uid 10001 can write
  none of the three `/opt` directories; the writable set is still `/run/lock`, `/tmp`, `/var/tmp`;
  no licence string or `*.licen[sc]e` path is in the filesystem or the config; and a real
  `sheets diagnose` of a workbook through `PLAY_CLI_DIAGNOSE`'s binary — read-only root, `/tmp` a
  tmpfs, `RENDLIO_SANDBOX=1` — exits 0, reports the `F-PARSE-*` features as rendered, writes
  nothing but the report, and does not leak the fixture's cell sentinel into it.
- **One thing this lane had to work around rather than fix.** FS-10 §1 names the command
  `rendlio`; `src/Rendlio.Cli` declares no `<AssemblyName>`, so its publish writes `Rendlio.Cli`
  (`apps/stub-cli` sets the property explicitly). Both the CI leg and the image therefore copy the
  published apphost to `rendlio` — conditionally, so the day the engine sets the property it is a
  no-op and then a deletion. The alternative was to teach three places a spelling that FS-10 §1,
  `/opt/rendlio/rendlio` and `command -v rendlio` all contradict.

**Amended — 2026-11-18 (RE-1040), and the amendment is the leg doing its job.** Row T13 had five
arms when this section was written, and all five passed: the CLI decided an unknown `--sheets` name
from the command line, before the workbook was ever opened, so it wrote no report like the other
four. RE-992's convert cutover moved that decision to the only place a real binary can make it —
after PARSE, against the workbook that was read — and the run became exit 3 *with* a report. Nothing
before this leg could see it: every row of the stub leg is green either way, because the stub had
the pre-flight the CLI had just lost. FS-10 §2 now states which arm of exit 3 the case is (invalid
input, not invalid usage), the arm left T13 for its own row **T15**, and the leg's filter gained
`Row=T15` in the same commit — a row moved out of the filter's reach would be this suite quieting
the failure it exists to raise. The stub follows the ruling rather than the row: its unknown-name
branch returns the invalid-input outcome instead of the usage one, so T15's two trigger cells are
still the same command.

**Amended — 2026-12-04 (RE-1037): the convert rows join the leg, and one of them needed a ruling
first.** RE-992 cut `rendlio sheets convert` over to the real pipeline, so T1 and T2 pass against
the real binary as written — measured: `pages.count` 2, `sheets[]` `Summary`,`Data`,
report written, PDF parseable, and `options.format` echoing `pdfa` for T2. T3 did not, for
two reasons that were both this lane's: its `-o` named a directory nothing created (FS-10 OPEN-21
refuses an absent one), and C3's literal `--pages 1-3` overran a two-page fixture (FS-10 OPEN-10
refuses that). §1 now carries the ruling for the second — the selection is clamped to the C1
report's `pages.count`, in this suite and in both production consumers of row C3 — and row **T16**
is the refusal itself, so the rule is asserted against the binary rather than trusted. The filter
gained `Row=T1|Row=T2|Row=T3|Row=T16` in the same commit; nothing joins the roster, because none of
the four is a decline.

The playground's privacy mode is now exercising real engine parsing, months before swap day. What
is left for B2-20 is the rest of the convert half: rows T7 and T14, the `selftest` rows that
convert, the `determinism` group, and the OPEN-B rows. Not all of `selftest` is waiting on a
binary — `PdfStructureSelfTests` and `VersionAnnouncementSelfTests` run none, the one reading
hand-built documents and the other synthetic streams — so like `doc` they say the same thing on
either leg, and the stub leg is where they say it. Those two are the whole of the binary-free half:
of the four `Row=selftest` classes only they carry neither `[MemberData]` nor `CliUnderTest`.
