# `harness` — the FS-13 differential-harness CLI

The `harness <verb>` front end of [FS-13 §7](../../docs/FS/FS-13-corpus-oracle-harness.md). FS-13 is
the contract; this file is the build contract and the record of the choices FS-13 delegates.

```
dotnet run --project tests/Rendlio.Harness.Cli -- validate
dotnet run --project tests/Rendlio.Harness.Cli -- intake --report intake.json
dotnet run --project tests/Rendlio.Harness.Cli -- coverage --report coverage.json
dotnet run --project tests/Rendlio.Harness.Cli -- oracle-export
dotnet run --project tests/Rendlio.Harness.Cli -- rebaseline --old 16.0.19029.20144-MEC --new 16.0.20228.20190-MEC
dotnet run --project tests/Rendlio.Harness.Cli -- export-benchmarks
dotnet run --project tests/Rendlio.Harness.Cli -- --help
```

Assembly name is `harness`, so the built binary is invoked exactly the way FS-13 §7 writes it.

## 1. Project shape

- `tests/Rendlio.Harness.Cli/Rendlio.Harness.Cli.csproj` — console app, `net10.0`, nullable enabled,
  warnings-as-errors (inherits the repo `Directory.Build.props`). Root namespace
  `Rendlio.Harness.Cli`, assembly name `harness`, `IsPackable=false`.
- A member of `rendlio.sln`, so `dotnet build` covers it, `dotnet restore rendlio.sln` warms its
  packages for `tools/licence-gate`, and it cannot rot silently.
- Five references, all load-bearing:
  - **YamlDotNet** (ADR-004, the existing 18.1.2 pin) for the `meta.yaml` sidecars, the harness
    config and the redacted confidential index. `spec/dependency-policy.json` restricts it to
    `not-in-src`, which this is.
  - **`tools/gen-features`** for `RegistryLoader`, so FS-13 §1.3 rule 3 checks feature tags with the
    registry's own parser rather than a second one that could disagree with it. `tools/sec-status`
    already does this, for the same reason; the reach is confined to `FeatureRegistry.cs`.
  - **`tools/font-profiles`** for FS-13 §2.5's profile lock and the check that validates it, read
    through that project's own reader rather than a second one that could disagree with it; the
    reach is confined to `FontProfileSelection` in `HarnessConfig.cs`.
  - **`src/Rendlio.Ooxml`** for the two reads FS-13 names by name, each confined to one file. §1.5
    step 2's guarded parse is `HostileFileScreen.cs`: the engine's own guards under
    `ResourceLimits.Defaults`, not a screen with limits of its own. §3 step 4's probe regions are
    `WorkbookProbeReader.cs`, which reads chart anchors and `conditionalFormatting/@sqref` through
    the same `GuardedPackage` + `GuardedXml` factories and the engine's own relationship registry.
    RENDLIO005 makes the arrangement structural — a second OOXML reader in this repo is a build
    error — and neither file constructs a `ReportBuilder`, which `HrnTableTests` asserts over the
    emitted assembly references.
  - **`src/Rendlio.Layout`** (with `src/Rendlio.Model`, `src/Rendlio.NumberFormats` and
    `src/Rendlio.Text` beside it, for the types its signature names) for the other half of the same
    step-4 sentence: FS-03 §13.1's `LayoutProbe.Pages`, which publishes §2/§3's grid metrics and
    §6.3/§6.5's page slices and placement. `LayoutProbeGeometry.cs` is the `ISheetProbeGeometry` over
    it, confined to that one file, and it names no `Rendlio.Report` type — FS-03 §13.1 shaped the
    route so that a caller need not, and FS-01 **§3.1** closed the other end by publishing a
    report-free form of the PARSE→MODEL read that produces the model and style table the route takes.
    `ScoreRun` therefore wires `LayoutProbeGeometry.Hosted(workbookPath, render)`, whose pins all come
    off the same `CandidateRenderOptions` the argument vector is built from. The adapter is measured
    end to end in `LayoutProbeGeometryTests`.
  - **`tests/Rendlio.Harness.Pipeline`** for FS-13 §3's differential pipeline, which is what the
    `score` verb runs and where the region seam `WorkbookProbeReader.cs` feeds lives. It brings the
    pdfium chain into this project's graph, which ADR-012 records and `Adr012RasteriserPinTests`
    measures. Since RE-1099 it does **not** bring PdfPig — that reference is `PrivateAssets="all"`
    over there, so the package arrives here only through the `PackageReference` below.
- **`PdfPig`**, declared by this project directly and compiled against by no file in it. FS-13 §3
  steps 4–5 are the reader's callers and they run **in this process** whenever §7's `score` verb
  executes "Steps 1–6", so the binary that loads the reader is the one that names it;
  `PrivateAssets="all"` on the pipeline's own reference withholds the runtime asset as well as the
  compile one, which is what makes this line necessary rather than tidy.
  `Rendlio.Harness.Cli.Tests/PdfReaderReachabilityTests.The_reader_resolves_at_run_time_in_this_binarys_graph`
  is what holds it: it drives a real extraction from inside this binary's graph, and with this
  declaration removed it fails `FileNotFoundException: Could not load file or assembly
  'UglyToad.PdfPig'` at a build that is still clean at 0 warnings — measured, RE-1099.
- `tests/Rendlio.Harness.Cli.Tests` is the acceptance suite and the way `dotnet test` reaches this
  tool. It has a row of its own in `spec/test-assemblies.json`.

### Why not inside `tests/Rendlio.Harness`

That project is an xUnit assembly holding the hostile-input byte factories FS-12 names, and its
csproj records why it references no engine project. Making it also the harness executable would ship
a test suite inside a gate binary and give one assembly two jobs. Every tool in this repo is a
`tools/X` + `tools/X.Tests` pair instead, and this follows it. `dotnet test tests/Rendlio.Harness`
is untouched, and its floor in `spec/test-assemblies.json` moves only when its own suite does. (That
floor read 93 when this project was split out; it is four figures now, so the number is not quoted
here — `spec/test-assemblies.json` is the one place it lives.)

### Cluster: FAMILY-SHARED HARNESS

No COM, no Excel automation, and **no compile-time dependency on the Excel-rig cluster**
(`Rendlio.Harness.OracleRunner`, FS-13 §2.2) — ever. The dependency runs the other way, and now
does: the rig runner references this project for the §2.3 baseline tree, the `oracle.json` record,
the corpus scanner, the config pins and the HRN table, reached through `InternalsVisibleTo`. What
that anticipated — lifting them into a separate `Rendlio.Harness.<Part>` library — was not needed
*for those*, because the runner is the only consumer and a third project would have been
indirection with one caller.

**The lift did happen, for the other direction (RE-1047).** `tests/Rendlio.Harness.Pipeline` is the
FS-13 §3 differential pipeline, and this project references it: §7's `score` verb is specified to
run §3 steps 1–6, and steps 1–3 lived in an xUnit assembly no gate binary may reference. So the
`<Part>` shape is now in the tree, taken in the direction the paragraph above fixes — that library
does not reference this project, and never may. It also brings the pdfium chain into this project's
graph; see "Determinism" below for the one rail that crosses with it, and that library's README §3
for the licence closure it puts this directory inside.

The one thing this project is not is format-agnostic, and FS-13 decided that rather than this file:
§1.5 step 2's screen "runs `Rendlio.Ooxml` guarded parse with default limits", and §3 step 4's probe
regions load the workbook "in-process through `Rendlio.Ooxml` + `Rendlio.Layout`".

`Rendlio.Report` is reachable transitively through that edge, so the claim that an HRN code cannot
end up in a user's compat report stopped being a property of the reference graph. It is asserted
instead: nothing here binds a `Rendlio.Report` type, so the compiler emits no assembly reference to
it, and `HrnTableTests` reads that reference list back.

Nothing here knows what Excel is. §2.3's tree is keyed by plain build and channel strings
(`OracleBaseline`), which is what lets the scorer, the re-baseline diff and the rig runner all read
one definition of where a baseline lives.

### Determinism

Not under `src/`, so the `RENDLIO001`–`005` analyzers do not see this project. It behaves as if they
did: no network, no `Process.Start`, no randomness, and — outside the carve-outs FS-13 §4 forces and
§15 states, and the one reading §5's export needs — no clock. **The `Process.Start` half is still
literally true of this assembly's own source after RE-1047**, and it is the reason the FS-13 §3
pipeline is a library rather than part of this project: §3 step 1 calls the Rendlio Sheets CLI "the
surface under test", which is a process by construction, and the seam that crosses this line is
§6.2's `ICandidateAdapter`. A verb gets a candidate render by handing an adapter to `DiffPipeline`.
**Never add `Process.Start` here** — that would make this sentence a carve-out, and FS-13 §7 states
it normatively, not as a local preference. Directory enumeration is ordinal-sorted
and diagnostics are emitted in entry order then rule order, so two runs over one corpus produce
identical bytes — which is what makes a CI log diffable and a diagnostic reproducible on another box.
The one quantity a *scoring* run needs a date for is `referenceDate` in `spec/harness-config.yaml`,
which is data; no report this tool writes carries a timestamp, so yesterday's can be diffed against
today's.

**Three clocks, and all three are named.** The first is inside the guarded parse: `ResourceGovernor`
measures FS-12 §8's wall-clock deadline, which is one of the default limits `intake`'s screen runs
under. It is the engine's clock, it can produce a verdict, and when it does the verdict is recorded
like any other — a `W8109` limit trip — rather than silently. The second is `harness run`'s, added
by RE-650, and it is this project's own: FS-13 §4.1 budgets the smoke set in wall-clock minutes and
§4.2 gives a waiver an expiry date, and neither can be data. §15 states the carve-out, what it costs
and what it does not touch. The third is `harness export-benchmarks`'s, which the paragraph below
fences; every other verb remains a pure function of committed inputs.

**The export's clock is `Program.ExportBenchmarks`, and it is one line.** FS-13 §5.1
names the aggregate by date and §5.2 gives it a `generatedAtUtc`; no input to a run carries either,
so there is nothing to derive them from and the choice is between reading a clock and not writing
the fields the FS asks for. `TimeProvider.System` is handed to `ExportBenchmarksRun.Execute` at that
one call site — every other value in the document is a pure function of the run tree, a suite drives
the whole verb on a fixed instant, and two exports of one tree differ in that field and nowhere else
(`ExportBenchmarksVerbTests.Only_the_timestamp_differs_between_two_instants`). Keep it there: a
`DateTimeOffset.UtcNow` reached for inside the arithmetic would make the aggregate untestable byte
for byte, which is the property this fence exists to keep.

## 2. Verbs

All twelve verbs of FS-13 §7 parse, route and are implemented.

| Verb | Status |
|---|---|
| `harness validate` | implemented |
| `harness intake [--staging <dir>] [--report <path>]` | implemented |
| `harness coverage [--report <path>]` | implemented |
| `harness oracle-export [--build <b>]` | implemented |
| `harness rebaseline --old <b1> --new <b2>` | implemented — and refuses a corpus while RUBRIC §12 is unsigned (§9 below) |
| `harness score --profile <p> [--ids …] [--jobs <n>] [--table <dir>] [--against <dir>] [--no-worse]` | implemented — and refuses a corpus while RUBRIC §12 is unsigned (§10 below) |
| `harness pagecount [--ids …] [--profile <p>]` | implemented — step 1 and step 3's per-sheet compare only, and refuses a corpus while RUBRIC §12 is unsigned (§16 below) |
| `harness run (--nightly or --smoke)` | implemented — and refuses a corpus while RUBRIC §12 is unsigned, through the scoring legs it is made of (§15 below) |
| `harness competitors [--name <n>]` | implemented — and refuses while `tools/competitors.lock.json` pins nothing (§11 below) |
| `harness export-benchmarks` | implemented — and refuses a run tree while RUBRIC §12 is unsigned, and today an empty one for a reason of its own (§12 below) |
| `harness battery (--plan or --score or --aggregate) [--dir <d>] [--dataset <n>] [--sample <n>] [--seed <s>] [--run <id>] [--profile <p>] [--report <path>]` | implemented — and refuses on every machine but the registered confidential one, and refuses a score while RUBRIC §12 is unsigned (§18 below) |
| `harness pdfa-sample [--out <dir>] [--profile <p>]` | implemented — FS-07 §7's corpus half; refuses without a corpus holding all thirty-one sample ids, and takes neither RUBRIC §12's signature nor FS-13 §2.3's oracle pin (§19 below) |

Eight of the twelve answer a refusal today and that is not the same as being unimplemented: they
parse, route and carry their FS section out to the end, and what stops them is a rule or a missing
precondition rather than a gap. RUBRIC §12's blank signatures were that rule for five of them until
2026-11-27. §12 is signed now (RE-1144) and FS-13 §2.3's oracle build is pinned (RE-1143), so what
stops `score`, `pagecount` and both modes of `run` in a clone is the gate behind both — FS-13 §2.5's
font profile, whose fonts are in no clone and have to be bound or fetched first. `rebaseline` has no
gate behind the signature at all: it compares two exported oracle trees and renders nothing, so what
it needs is two of them under `oracle/`. `export-benchmarks` refuses an empty run tree for a reason
of its own (§12 below), `competitors` stops on FS-13 `OPEN-6`'s undecided competitor list, and
`battery` refuses on every machine that is not the registered confidential store — a property of the
box rather than of this tree, so on the registered machine what stops its `--score` is the same
font-profile lock (§18 below). `pdfa-sample` is the eighth, and its precondition is neither a rule
nor a lock but the corpus itself: it renders the thirty-one ids `spec/corpus-sample.json` names and
refuses a tree holding fewer, so a checkout with no `corpus/` mirror stops it before a font profile
is even selected (§19 below).

The rows above state the signature rule **conditionally**, which is why they did not go false on
2026-11-27 and are left as they are. They deliberately carry no "and today at …" suffix: which gate
answers is now different for `score` and for `rebaseline`, so one suffix could not be true of all
four rows, and four separate ones would go stale the day the `ms-fonts` lock is recorded. The
paragraph above is where that reading is kept, in one place.

**Why a verb routed before it was implemented.** The grammar is the contract a workflow and an
operator's muscle memory are written against, and FS-13 §7 settled it ahead of the implementations
it describes — so a verb whose work had not landed still parsed, routed and exited `2` naming itself
and its FS section, rather than answering "unknown verb", which reads exactly like a typo and sends
the reader looking for one. Every verb in the table above is implemented as of this change, and §7
admits a tenth "only by an edit to this table in the change that implements it", so the case does
not recur — but the `Status` column is read against a per-verb flag that still carries it.

**`run` is the only verb with two mutually exclusive modes**, and the parser enforces the count from
the grammar table rather than from a branch of its own (`Verb.ExactlyOneOf`). A line giving neither
has not said which of FS-13 §4's two gates it is; a line giving both has asked for a full-corpus run
under a ten-minute budget, which is neither of them. Both are usage errors under exit `2`.

**And why `intake` is a ninth verb rather than a private helper.** It entered by an edit to FS-13
§7's table in the change that implemented it (amendment of 2026-10-27), which is the only route into
that table. `UsageTests` reads the table back out of the FS and compares it to `Verbs.All`, so the
two cannot drift.

Two global options are not in §7's table because they are not verb-specific; FS-13 §7 records them
beside the table:

| Option | Default |
|---|---|
| `--corpus <dir>` | `paths.corpus` from `spec/harness-config.yaml` |
| `--repo-root <dir>` | the nearest ancestor directory holding `rendlio.sln` |

`--staging` is deliberately **not** a config pin. `spec/harness-config.yaml` holds repo-relative
paths and pins a run may not choose for itself; the operator's staging directory is a machine-local
folder on one box, and committing a path to it would be committing somebody's desktop layout.

`--help` (or `-h`) **anywhere** on the line writes the grammar and exits `0`, before the verb is
parsed — so `harness rebaseline --help` answers the question rather than reporting an option
`rebaseline` does not take. It is the first thing typed after one of the routing verbs exits `2`
pointing at the grammar.

## 3. Exit codes

FS-13 §4.2, and **not** the engine's ladder of FS-10 §4:

| Code | Meaning |
|---|---|
| 0 | pass |
| 1 | gate failure — the corpus, or a gate over it, said no |
| 2 | infrastructure error — nothing was judged |

The two ladders collide on `1` and `2` with different meanings, which is why the distinction is
worth stating twice: a workflow reading a harness `2` as the engine's "unsupported content present"
would treat a missing corpus as a fidelity result.

Everything upstream of the corpus having spoken is a `2`: a command line that does not parse, a
configuration that will not load, a registry that will not read, a corpus root that is not there, a
corpus root holding no entries, a verb this build cannot carry out, and any unforeseen exception.
**A run that judged nothing never exits 0** — that is the same rule `tools/test-gate` exists for, and
an empty-tree pass is worse than no gate because it produces a green line saying so.

A `warn`-severity HRN does not fail the run; an `error`-severity one does. FS-13's Warning-codes
table owns which is which.

## 4. `harness validate` — FS-13 §1.3

Enumerates every `<tier>/<id>/` directory under the corpus root (§1.2: tiers are `public/` and
`confidential/`), then applies §1.3's five rules and §1.4's size bands to each. **Every violation is
reported**, because §1.3 says "all violations are errors" — a sidecar with three problems produces
three lines. The one exception is a sidecar that will not parse: nothing after that can be read, so
it produces exactly one `HRN005` and the entry is excluded, which is §1.3's own consequence.

| Rule | Checked | Code |
|---|---|---|
| 1 | `id` matches `^(PUB\|CNF)-\d{4}$`; the prefix matches the tier; the id matches its directory (§1.1 makes the blob prefix the id); the id is unique across both tiers | `HRN005` |
| 2 | `sha256` is 64 hex characters and equals the SHA-256 of the entry's workbook — `workbook.xlsx`, or `workbook.xlsm` when the workbook is macro-enabled (§1.2, §2.2 rule 2); neither present, or both, is a violation of its own | `HRN005` |
| 3 | every `features` entry exists in `spec/features.yaml` | `HRN006` |
| 4 | `permissionRef` present, and the document exists, for `kind: contributed`; present for `kind: confidential` | `HRN005` |
| 5 | `kind: public-licence` carries `url` and an SPDX `licence` from the approved redistribution list | `HRN005` |
| §1.4 | the declared `sizeClass` agrees with the workbook's length | `HRN005` |
| §1.2 | a tier directory holds `<id>/` directories and nothing else — a file lying directly in one is named, not skipped | `HRN005` |

Rules 1, 2, 4, 5 and the §1.4 check ride on `HRN005` because FS-13's table gives them no code of
their own and HRN005's own "When" column reads "Sidecar validation failure". Rule 3 has `HRN006` by
name. **No code is invented here**: a genuinely new HRN is an edit to FS-13's Warning-codes table in
the same change.

### The sidecar shape is closed

An undeclared key is a violation, not a shrug — the rule `tools/gen-features` already applies to
`spec/features.yaml`. Every field of §1.3 changes what a run does (`smoke` selects the PR-time set,
`locale` becomes `--culture`, `features` feeds the coverage matrix), so a sidecar carrying
`smokes: true` is a file that silently left the smoke set.

### Rule 4, and what `validate` cannot see

`permissionRef` resolves against the repo root, per FS-13 §1.5's `legal/permissions/` and §1.3's own
example. That tree does not exist in this repo yet and no `kind: contributed` corpus file does
either; this is the check that makes the evidence arrive with the first one.

**Containment is asserted, not assumed** (`OPEN-11`). `Path.Combine` returns its second operand
unchanged when that operand is rooted — on Windows and on Linux both — so a reference of
`C:/Windows/win.ini` or `../../../../etc/hostname` would otherwise satisfy the rule against a file
the repo does not carry, on whichever box happened to run the gate. A reference that is rooted or
climbs out with `..` is `HRN005` under its own reason. Rooted is judged from the characters rather
than by `Path.IsPathRooted`, which answers differently on the two operating systems this repo gates
on (`docs/DEVELOPMENT.md` §6 checklist row 2): one sidecar gets one verdict everywhere.

For `kind: confidential`, §1.3 rule 4 asks a deliberately different question — the document is
"present in the confidential legal store". For an entry **in the registered store** that tree is
reachable (`<store>/legal/`), so the reference is resolved inside it and the rule means what it says.
For every other confidential entry — off the registered machine, or in a `confidential/` directory
somebody put in a git checkout, which §1.6's amendment says is not the store on any machine —
presence of the reference is all `validate` asserts. Asserting more would be a check that passes by
pretending: resolving a checkout entry's evidence inside the store would make the verdict on one tree
depend on the contents of another, and its diagnostic would be advice to file evidence for a file
that may not be where it is.

### Three things FS-13 does not state

They are `OPEN-9`, `OPEN-10` and `OPEN-11` in FS-13's Open-decisions table, implemented here as the
fallback each row documents, and all three fail the run under `HRN005` rather than passing quietly:

- **A sidecar with no workbook.** §1.3 covers the mirror case (a workbook with no sidecar) and
  not this one. Rule 2 cannot be evaluated without the bytes, so the sidecar is not valid *for that
  entry*. The reason names both of §1.2's spellings, `workbook.xlsx / workbook.xlsm`, because the
  case is that neither is there.
- **A declared `sizeClass` that disagrees with the bytes.** §1.4 defines the bands; §1.3's rule list
  does not say who checks the declaration against them. Unchecked, the field is decoration — and it
  is the field a run budget is planned from.
- **A `permissionRef` that resolves outside the repo.** §1.3's example writes it repo-relative and
  §1.5 step 1 scans permission into `legal/permissions/`, but rule 4 says only that the document
  "exists". Unconstrained, the rule is satisfied by any file on the machine running the gate, and the
  evidence never has to be committed at all.

## 5. `harness intake` — FS-13 §1.5

Runs the intake procedure's five steps, in order, over a corpus tree — or, with `--staging <dir>`,
over the operator's tree of files awaiting triage. Exit `0` when every candidate was admitted, `1`
when any was refused or rejected, `2` when nothing was screened.

| Step | What the tool does | Verdict when it says no |
|---|---|---|
| 1. Permission evidence | `synthetic` proves nothing; `public-licence` needs `url` + an approved SPDX `licence`; `contributed` needs a `permissionRef` resolving to a committed file; `confidential` needs the reference present, and for an entry in the registered store the document present in `<store>/legal/` (§1.3 rule 4) | `refuse`, step 1 |
| 2. Hostile-file screen | `Rendlio.Ooxml` guarded parse under `ResourceLimits.Defaults`: container walk, every part inflated under the FS-12 §3.1 counters, every `.xml`/`.rels` part driven through `GuardedXml` | `reject`, step 2, with the engine's warning code |
| 3. Strip nothing | Hashes the bytes before and after the screen | `reject`, step 3 |
| 4. `harness validate` | The §1.3 rules over the whole tree | `refuse`, step 4, for **every** candidate |
| 5. Queue the oracle export | Admitted ids with no baseline under the pinned build | `HRN002` (warn), and the id joins `oracleQueue` |

**It never authors evidence.** Not a permission document, not a `spec/fixtures/SEC/` fixture, not a
workbook, not a copy of one. "No evidence, no intake" is absolute and has no warning form; a tool
that could write its own evidence would be manufacturing the record that permission was obtained.

**A limit-tripper is never admitted.** §1.5 step 2 gives it two fates — refused, or kept as a limits
fixture under `spec/fixtures/SEC/` — and the second is the FS-12 front's call, because a SEC fixture
is an FS-12 §Fixtures row, a `spec/excel-verdicts.json` row and a README. The report carries the code
and a recommendation; it authors nothing.

**A part no parser can read is `OPEN-13`.** A sound container holding one malformed part trips no
limit and is not structurally hostile either, so neither of step 2's two outcomes covers it. It is
rejected at step 2 **naming the part** and the parse error, and carrying no engine code — no guard
fired, the reader simply ran out of document. The part name is the actionable half: `XmlException`
reports a line and a position, and a corpus workbook has tens of parts.

**Step 4 gates the tree, not the entry.** Rule 1's uniqueness half spans both tiers, so no entry can
be validated alone. A sound file beside a broken one is still held. A sidecar that is missing or does
not parse is found by the screen and again by step 4, in the same words; the second copy is dropped,
because stderr is where a consumer counts HRN codes.

**Step 5, and what it did while the oracle was unpinned.** `HRN002`'s message names the build a
baseline is missing *under*, so an admitted id with no oracle is queued **and** announced. Before
the rig was registered on 2026-11-27 the pin was null, and the diagnostic was withheld rather than
rendered with an invented token that would have put a build number in a log no rig ever produced —
the queue was identical either way, which is the point: the queue is a fact about the corpus, and
the diagnostic is a fact about the pin.

### The staging sweep

`--staging <dir>` reads the tree's `NOTES.md`, one `## <file>` block per file carrying `origin`,
`permissionRef`, `publishable` (`yes`/`no`), `locale` and optional `visual`. The grammar is FS-13
`OPEN-14` — the amendment of 2026-10-07 states the facts and not the spelling, and the
operator's folder did not exist when this was built — and it is documented in full in
`docs/CORPUS-INTAKE.md` §4.

`publishable: yes` is a corpus-public candidate; `publishable: no` is a confidential hold and is
**parked on every machine**, the registered store included — a sweep allocates no id and moves no
bytes, so there is nothing it could do with such a candidate except say where it has to go. What the
registered store changed is where a hold's **evidence** is looked for: on that machine its
`permissionRef` resolves inside `<store>/legal/`, which is §1.3 rule 4's confidential legal store,
and everywhere else it resolves inside the repo as before. A hold is still screened: a
hostile file is worth knowing about whichever tier it was headed for. Everything that is not an
`.xlsx`/`.xlsm` is set aside unscreened — above all the hand-exported `*.reference.pdf` companions,
which are human context and can never be stored or scored as oracle baselines (§2.2, §2.3; `HRN003`).

The sweep reports what it measured — SHA-256, size class, locale, `source.kind: contributed`, the
`permissionRef`. It cannot supply the id (the operator allocates those), the feature tags (`visual`
is prose), or `addedDate` — this project has no clock.

File names are matched **ordinally**, against the names the sweep's own enumeration produced rather
than by asking the filesystem: a note heading differing only in case would otherwise match on Windows
and not on Linux, and one staging tree would get two different reports (`docs/DEVELOPMENT.md` §6
checklist row 2). `--corpus` is a global option while `--staging` chooses the other input shape
entirely, so a run given both sweeps the staging tree and says on stderr which root it did not read.

## 6. `harness coverage` — FS-13 §1.7

The M1 row, and only it: every `milestone: M1` feature in `spec/features.yaml` tagged by at least
three corpus files, **satisfied by the public tier alone** so the scoreboard is reproducible from
public data. Exit `1` on any gap.

- `HRN006` for a tag no registry entry declares; `HRN007` for each gap.
- The confidential tier is counted through `spec/corpus-confidential-index.yaml` and reported beside
  the verdict, never as part of it. The tier *directory* is deliberately not scanned: two sources for
  one count would eventually disagree, and the disagreement would be invisible.
- `HRN007` is `warn` severity and the run still exits `1`. That is not a contradiction: severity is
  about the diagnostic, FS-13 §4.2 names coverage as a gate failure in so many words, and §1.7 has
  the check blocking every milestone gate review until it is clean.
- §1.7's M4 and M5 rows extend the rule to further milestones. They are that milestone's change —
  writing them now would mean a gate failing today for a requirement that is not due, which is how a
  gate gets switched off. `spec/gate.current` is **not** reused: it is the fixture-coverage gate of
  `docs/FEATURE-REGISTRY-TOOLING.md` §6.3, it reads `none`, and reusing it here would produce a green
  line saying the corpus is covered.
- Registry *validity* — ids, areas, the milestone vocabulary, the FS cross-references — belongs to
  `gen-features validate` and is not duplicated here.

## 7. Confidential isolation — FS-13 §1.6

A `CNF-` id or a `confidential/` path may not reach a verdict or an artefact. The check is on the way
**out**, over the bytes about to be written, and a match aborts the run with `HRN008` under exit `1`
— having written nothing, because the whole verdict and the whole report are checked before either
goes out.

- **Whether an artefact is a public one is now a question, and the destination answers it
  (`OPEN-5`, `OPEN-15`, RE-1274).** `spec/harness-config.yaml`'s optional `confidentialRunner` block
  pins the machine that IS FS-13 §1.6's registered store and the rooted path of the store itself;
  `Program.Run` and `OracleRunner.Program.Run` take the machine name and compare it, once, at
  dispatch. **Public mode** — every machine whose name is not the pin, and every run that was given
  no machine name — is what this section always described: the guard is unconditional, and an
  `intake` run over a tree holding a confidential entry stops rather than describing it.
  **Confidential mode** — the registered machine — admits a `CNF-` id to a stdout verdict, and to an
  artefact whose path is inside the store. Nowhere else: `data/benchmarks/` is not inside the store
  under any configuration, so §5's aggregate still counts confidential files and names none of them,
  by this guard rather than by a rule of its own. A config that names a machine whose store is not
  there is exit `2` on that machine — never a quiet demotion to public mode, because the corpus
  would appear to have shrunk for a reason no diagnostic named.
- **A `confidential/` directory inside a git checkout is never the tier**, on any machine. It is the
  registered store or it is `HRN008`, whose template ("referenced outside confidential runner
  paths") is literally true of it. The store is outside every checkout for the reason §1.6's KILL
  clause needs: a worktree is removed, and a clause with nothing to point at is not a clause.
- **Diagnostics on stderr are exempt, and that is `OPEN-15`'s second half — declined
  deliberately.** §1.3 requires a failing sidecar to be named, including one in the confidential
  tier — the only way a broken confidential entry can be fixed — and `HRN008`'s own template names
  the offending id. The exemption could have been withdrawn on the public side once the guard became
  conditional, and was not: a misfiled confidential entry has to be nameable to whoever must re-file
  it.
- **Matched by shape, not by a list.** The harness has no list of confidential ids; that is what the
  redacted index is for. A guard that had to be told which ids are confidential would fail open on
  the first one nobody told it about.
- **In corpus mode the abort is now *before* the screen, and the honest limit is narrower than it
  was.** A confidential entry outside the registered store stops an `intake` run at the entry, before
  its bytes are read — the refusal is keyed on the entry rather than on the text of a verdict, which
  is what makes it work in confidential mode, where a `CNF-` id in a verdict is admitted and the
  write-time guard therefore cannot fire. The diagnostic, the exit code and the empty stdout are the
  same ones the write-time guard produced. What is still outside this build's reach is §1.6's
  "processed only on the dedicated confidential runner": there is no dedicated runner, and
  `docs/CORPUS-INTAKE.md` §5 records that. A staged file named after a confidential
  id is still the write-time guard's, and still caught after the screen — staging has no tiers, so
  there is nothing else to key on. A public entry whose sidecar claims a `CNF-` id is the guard's in
  public mode only: on the registered machine a `CNF-` id in a verdict is admitted, so what names
  that entry is §1.3 rule 1 at step 4 — a sidecar id that does not match its tier — and the run ends
  at exit 1 with no HRN008 in it.
- **Which verbs read the store, and which read no store on any machine.** `validate`, `intake`,
  `coverage`, `oracle-export`, `score`, `pagecount` and `export-benchmarks` read the confidential
  tier in confidential mode. `run --nightly|--smoke`, `rebaseline` and `competitors` do not, on any
  machine: the first two gate on a band baseline and `spec/corpus-baseline.json` is committed, so a
  confidential file has no comparable row and cannot acquire one — FS-13 `OPEN-34` — and the third
  publishes what it produces (§6.4). `--corpus` overrides the PUBLIC root only; the store is a pin.
- `spec/corpus-confidential-index.yaml` carries `id`, `sizeClass`, `locale`, `features` and nothing
  else. An undeclared key is refused: the whole value of that file is that its shape is known to be
  safe. It is empty today, and that is the honest state. In confidential mode `coverage` counts the
  store's own entries instead and prints this file's row count beside the verdict, so a drift
  between the two is visible rather than silently resolved.

## 8. `harness oracle-export` — FS-13 §2.2, §2.3

Which corpus files have no oracle under the pinned build, and what to run to get them.

```
oracle/16.0.19029.20144-MEC: 2 of 3 corpus entries have no oracle under 16.0.19029.20144-MEC.
  public/PUB-0001 — no PUB-0001.pdf in 16.0.19029.20144-MEC
  public/PUB-0003 — no PUB-0003.oracle.json beside the PDF, so the export cannot be tied to a build (FS-13 §2.2 rule 3)
Export them with `oracle-runner export --build 16.0.19029.20144-MEC` on the rig (FS-13 §2.1). This verb computes the queue and never starts Excel.
```

**It builds the queue; it does not start Excel — and that is a stated deviation from §7's wording.**
§7's cell reads "drive the rig runner", and this project cannot drive anything: it holds itself to no
`Process.Start`, no clock and no Excel, so that two runs over one corpus write identical bytes and
the whole of it builds and runs on Linux CI. The rig is a licensed Windows machine with an
interactive desktop session (§2.1), which no workflow and no development worktree has. So the verb
does the half that is a pure function of the corpus and the pin, and names the invocation that does
the rest. FS-13 §7 carries the same split. The runner is `tests/Rendlio.Harness.OracleRunner`
(assembly `oracle-runner`); it recomputes this queue from this code.

| Situation | Code | Exit |
|---|---|---|
| an entry with no `<id>.pdf`, or no `<id>.oracle.json`, or a sidecar that will not parse, names another id, or records another build | `HRN002` (warn) | 0 — a backlog is work to do, not a gate failure |
| a `--build` that is not the pinned one | `HRN003` | 1 |
| a `confidential/` entry, or a `CNF-` id filed under `public/` | `HRN008` | 1 |
| no pin in `spec/harness-config.yaml`, a `--build` that is not `<build>-<channelCode>`, no corpus, or a corpus with no entries | — | 2 |

Four things FS-13 delegates, decided here:

- **`--build` takes the `<build>-<channelCode>` pair**, not a bare build number. §2.3 keys a tree on
  both halves and §2.4 moves them together; a value naming only the build could not name a
  directory. A pin whose halves are not that shape is a config error, raised by the reader rather
  than by this verb — see `OracleBaseline.IsBuild` / `IsChannel`.
- **Both artefacts, or it is queued again.** §2.2 rule 3 makes the sidecar part of the export and
  §2.3 keys the baseline on the build it records, so a PDF whose sidecar will not parse cannot be
  tied to a build and is not something a score may be measured against. Re-exporting costs one file;
  publishing a fidelity number against an unattributable one costs the number.
- **A confidential entry is refused, never queued — and confidential means the tier OR the id.**
  §1.2 places the `oracle/` tree in blob container `corpus-public` and §1.6 aborts any invocation
  that would copy a `CNF-` file outside the confidential paths. Queuing one would instruct the rig
  to write real Excel output derived from a permissioned user file into the public container.
  §1.6's sentence and HRN008's template are both about the FILE, so a `CNF-` id misfiled under
  `public/` is refused too, in any case (`cnf-0007` is the same file and the same incident):
  `validate` reports it as a rule-1 breach, but this verb does not
  validate and `docs/ops/oracle-rig.md` §7.2 exports with no `validate` in front of it. FS-13
  states no confidential oracle tree at
  all — that gap is its **OPEN-16** — and the refusal is the only behaviour that cannot cause the
  incident.
- **It does not validate.** A sidecar's rules are `validate`'s, and running them here would give one
  corpus problem two codes. The id comes from the entry directory, which §1.1 makes authoritative.

An unpinned config is exit 2 and **not** HRN003: that code's template names the baseline a run does
not match, and an unregistered rig has none. The committed config was exactly that case until the
rig was registered on 2026-11-27; it pins `16.0.20326.20144-CC` now, so the verb's answer in this
repo today is "no corpus at 'corpus'" — the corpus is fetched rather than committed (FS-13 §1.1),
and it is the next thing missing once the pin resolves.

### The two pieces of §2.4 that used to have no caller

`OracleBaseline.Retain` (§2.4 step 2's "keep the last 2 builds") and `OracleBacklog.Trees` (the
baseline trees on disk, newest first) are the retention rule and its input. They landed before their
consumer, because §2.3's tree layout and §2.4's ordering over it are one piece of reasoning — the
ordering has to be numeric per component, or the newest tree sorts below one with fewer digits and
the rule deletes the baseline every published score is measured against. `harness rebaseline` is the
caller now (§9). `Retain` still reports what *may* go and never that anything must: an oracle tree
costs a full corpus export to produce, so the decision is §2.4's review step and the caller's — and
the caller checks the pin is among the retained, which is the caveat that rule was written with.

## 9. `harness rebaseline` — FS-13 §2.4, §7

`harness rebaseline --old <b1> --new <b2>` is §2.4 step 3: the §3 pipeline run **oracle against
oracle**, old baseline as "oracle" and new baseline as "candidate", over every corpus id both
`oracle/<build>-<channelCode>/` trees hold.

```
16.0.19029.20144-MEC → 16.0.20228.20190-MEC: 3 files compared, 1 worse than band A (FS-13 §2.4 step 3).
  PUB-0002 band B — M-EDGE-DRIFT
Review report: runs/rebaseline/16.0.19029.20144-MEC__16.0.20228.20190-MEC/review.md (and review.json beside it).
FS-13 §2.4 step 5: only after review does the pin move. …
```

**Step 1 does not run, by construction.** Neither side is a render: both are PDFs desktop Excel
already produced. `DiffPipeline.RunAsync` takes a null adapter for exactly this shape — it is half of
what FS-13 asks of that pipeline, the other half being the prepared pairs of §Fixtures — so no engine
is started and nothing here is a fidelity result about Rendlio Sheets. What it measures is how far
one Excel build's output has moved from another's.

**One band per file, and there is no second one to state.** The pipeline runs once over each id, so
a file has exactly one verdict; the old build measured against itself is band A by construction, and
FS-13 §2.4 names no other measurement to put beside it.

**The step-4 columns are emitted empty.** `excel-change` or `rig-fault` is a person's judgement and
this section gives the harness no rule to make it with — the same arrangement `adjudication.json`
uses for FS-13 OPEN-4. `review.md` is the document the reviewers fill in; `review.json` is what a
later gate and the scoreboard's re-baseline row read. Both are rendered from one record, so the two
cannot disagree about what the diff found, and neither carries a timestamp: two runs over two trees
write identical bytes, which is what lets a reviewer diff a re-run against the run they were reading.

| Situation | Code | Exit |
|---|---|---|
| files worse than band A — the review list | `HRN011` (warn) | 0 — a diff that needs review is the procedure working |
| a tree that will not rasterise, a text layer the reader refuses, a page past the alignment bound | `HRN004` / `HRN015` / `HRN016` | 1 |
| a workbook probe with no workbook behind it, once per file | `HRN013` (warn) | 0 |
| an `--old`/`--new` that is not `<build>-<channelCode>`, the two being equal, a tree that is not there, no id in both trees, an unsigned rubric | — | 2 |

Five things FS-13 delegates, decided here:

- **Both artefacts, or the id is not the tree's.** §2.2 rule 3 again: a PDF whose sidecar is missing
  or names another id cannot be tied to a build, and here it would be compared against another
  build's file of the same name — the one comparison a re-baseline must not make silently. It
  surfaces in the unpaired list rather than vanishing.
- **An id only one tree holds is reported and not measured.** §2.4 step 2 re-exports the *full*
  corpus, so a short tree is an export that has not finished. It does not fail the run: refusing
  outright would withhold the review of every file that did export.
- **Two trees with no id in common are exit 2.** The rule every other verb applies to an empty
  input — a run that measured nothing must never report that nothing changed.
- **The report goes under `paths.runs`, in `rebaseline/<old>__<new>/`** (FS-13 §1.2, amended in the
  same change). Not under an engine version, because there is no engine; beside
  `runs/text-extractions/`, which is under that tree for the same kind of reason. Two underscores
  join the two names because a baseline directory carries a dash and dots and an underscore is the
  one separator that reads back.
- **No raster cache and no stored text extraction.** §1.2 pins no directory for a cache, and the
  extractions RUBRIC §1.3 asks to be kept are the evidence behind a *published* fidelity finding.
  Nothing here is published; the report carries every finding the run made, with its detail.

The rubric-signature gate is checked before a tree is opened, and refuses with exit `2`: an
oracle-vs-oracle diff over corpus trees is scoring output, because its bands are RUBRIC §6's,
computed by the classifier a `score.json` uses. The exemption is the same path-based one — a run
whose every input lies under `spec/fixtures/HARNESS/` of the repo the run resolved — and unlike
`score`, this verb *does* take that branch, on the one input shape that is entirely prepared:
FS-13 §Fixtures row 12's two committed trees.

### The pin-move guard — §2.4 step 5

Step 5 is a sentence — "only after review does the harness config pin move to the new build" — and a
rule of that shape is worthless as an instruction. So `oracle.reviewRef` in
`spec/harness-config.yaml` names the `docs/ops/rebaseline-log.md` entry that reviewed the pinned
build, and `HarnessConfigReader.Load` resolves the citation on **every** run. The configuration is
refused, and with it every verb, when:

| The pin | Why it is refused |
|---|---|
| is set and cites nothing | step 5 has an authorisation and this one has none |
| cites an entry the log does not declare | a pin no review record names is a pin nobody recorded |
| cites an entry whose `To build` is another build | the silent move: the build was edited and the citation was not |
| cites an entry whose outcome is `rejected` | §2.4 step 4 (b) fixes the rig and re-exports; the pin stays |
| is unset and cites an entry | a record of a move that did not happen |

**Every pinned build resolves to an entry, including the first.** A configuration cannot know what
the previous pin was — nothing in the repo records the pin's history but that log — so authorising
only *moves* would leave the commissioning pin, and any edit made while the log is still empty,
unrecorded. The first pin's entry is the rig's commissioning record (§2.1) and writes `—` where a
re-baseline writes the build it left. That requirement is this register's rather than §2.4's
sentence, and FS-13 §2.4's amendment of 2026-11-22 states it.

**The guard is in the configuration reader and not in this verb**, because the tree a pin names is
what `score` measures against, what `oracle-export` exports into, and what the scoreboard records
beside every published number. `harness validate` reads none of that and stops anyway: a pin nobody
reviewed must not be usable at all. What the guard does **not** check is whether the review was any
good — that is what the names in the log's `Reviewers` column are for.

`HarnessConfigReader.Read`, which is handed text, checks only that a citation has the shape of an
entry id; resolving it needs a second document and therefore a repo.

## 9a. The page-1 table — FS-13 §3.2

Every `harness score` ends with it: `page-1.md` and `page-1.json` in `runs/<engineVersion>/<profile>/`, one
line of numbers on stdout, and "before -> after" against the table in `data/benchmarks/`: the average, and every file that
fell by its name. `--against <dir>` takes the `page-1.json` of an earlier run for "before", for a change that is measured after
others have moved pages on main. `--table <dir>` writes a second copy. `--table data/benchmarks` publishes, and only from main:
it is refused where what makes the numbers is not main's (`tools/real-workbooks/from-main.ps1`, FS-13 §4.1), and for a program
built with the formula library, because the nightly measures without it. `--jobs <n>` files are measured side by side, an
eighth of the processors unless given, and what is written does not depend on it.

`--no-worse` asks one question of the exit code: 1 when a file is worse than in that table (less alike by more than 0.5, more pages or words wrong, a worse band, not measured any
more, or no longer empty where Excel prints nothing), 0 when none is, 2 when there is no such table for the profile or a file could not be measured. What
the rubric says about a single file is in the log and the table, and gives no 1. `corpus-nightly.yml` asks
this every night.

The file that `tools/real-workbooks/fetch.ps1` fetches goes without a few of the public workbooks, and `left-out.json`
in it, beside `corpus/`, names them. A run over it says that they are not compared, and holds the others against the
table; one that is missing and not named there is a 1. `--table data/benchmarks` is refused over such a folder, because
the published table keeps a row for each.

`RENDLIO_HARNESS_DATA=<dir>` takes `corpus/`, `oracle/` and `fonts/` from one place outside the checkout, so
that several checkouts measure against the same files. `runs/` stays in the checkout.

## 10. `harness score` — FS-13 §3, §7

`harness score --profile <p> [--ids …]` runs FS-13 §3's six steps over the named entries, or over
every entry of the tree, and writes §1.2's run layout:

```
runs/<engineVersion>/<profile>/<id>/
  candidate.pdf        step 1's render
  report.json          step 1's compat report, as the engine wrote it (FS-09 §2)
  score.json           step 6's document, §3.1 field for field
  adjudication.json    only where the file has a chart or CF candidate (FS-13 OPEN-4)
runs/text-extractions/<id>/
  oracle.text.json     step 5a's normalised extraction, both sides
  candidate.text.json
```

The render and the two extractions are not by-products: RUBRIC §1.3 asks every cited finding to be
reproducible "from the stored rasters and text extractions", and a `C-TEXT-NUM` whose two token
sequences were thrown away is a CRITICAL nobody can check. There is no raster cache — §1.2's pin
list has no directory for one, and a cache root invented here would be a path nobody pinned.

**The rubric-signature gate is the first thing that can stop the run.** No fidelity result over a
corpus file may be produced or circulated while RUBRIC §12 is unsigned. §12 was signed on 2026-11-27
(RE-1144), so it is no longer the gate that stops a run here — FS-13 §2.5's font-profile lock is,
with §2.3's oracle pin between them and cleared on the same date (RE-1143) — but it is still the
first one checked, and that ordering is the point rather than an accident.
So the verb checks `rubric.signedDate` and
`rubric.version` in `spec/harness-config.yaml` against the version `docs/RUBRIC.md`'s header states
**before** it looks at the oracle pin, before it verifies a font profile, and before it renders
anything — and refuses with exit `2` naming the gate. A refusal that arrived after the engine had
written a PDF into `runs/` would be a refusal to *publish*; the rule forbids *producing* the result.
`ScoreVerbTests` drives that ordering with an adapter that counts what it was asked to render and
asserts the count is zero.

The gate exempts a check whose every input lies under `spec/fixtures/HARNESS/`: a prepared pair has
no corpus file and no Excel oracle behind it. The exemption is decided by where the documents are,
under the repo the run resolved, rather than by a flag — a flag is what a nightly workflow sets by
accident. **`score` itself never takes that branch**, and that is deliberate: the input list it hands
the gate carries each entry's path under `paths.oracle` beside the entry directory, so a verb run
over a corpus tree is never wholly fixture-borne even when the tree happens to be one
(`spec/fixtures/HARNESS/harness-meta-invalid` *is* a corpus root). The exemption is the pipeline
suites', which call the gate over a pair and score it; the verb's own answer to a corpus is the
refusal.

**Everything else the verb refuses on is exit `2` as well**, because it means nothing was judged: no
pinned oracle build, an unverified font profile (FS-13 §2.5), an `--ids` value no entry carries, an
empty tree, a `spec/features.yaml` that will not read, or a corpus none of whose entries has an
oracle under the pinned build. An entry whose oracle has not been exported yet takes `HRN002` (warn)
and is skipped, not failed — that is `harness oracle-export`'s backlog. Exit `1` is a run that
judged and found an error-severity diagnostic: `HRN008` (a confidential entry), `HRN004`, `HRN015`,
`HRN016`, RUBRIC §8's `HRN012` and `HRN006` (the sub-section below), or `HRN010` — a `score.json`
that failed its own schema check after being written — which covers the file whose `ssimPerPage` is
empty because some page admitted no SSIM window, since an empty list is legal only for a run that
stopped before step 4 and the only such stop that counts a page is step 3's, which records a
`C-PAGE-COUNT` (FS-13 `OPEN-24`). The page and its window count are printed under that line,
indented, because no field of §3.1 can carry them; they are never printed alone, and never lost,
because a page can only be named when step 4 ran and a run that reached step 4 carries no
`C-PAGE-COUNT` for the guard to accept.

### The per-file budget — FS-13 §3's amendment of 2026-12-04, `OPEN-37`

**One corpus file gets fifteen minutes of wall-clock for the whole of steps 1–6** (`RunBudget.PerFile`).
Past it the run stops waiting, writes `HRN024` naming the file and the budget, does not measure the
document on either side — no band, no finding, no `score.json` — and goes on to the next id, exiting
`2` like every other file it could not measure. Every verb that scores a file against an oracle
gets it — `score`, `run --smoke`, `run --nightly` and `competitors`, which are one code path and
not four — because a cap carried by one of them would let two verbs disagree about whether a file
has a verdict.

**`battery` and `rebaseline` are NOT budgeted, and say so at their own call sites.** Both drive
the §3 pipeline directly rather than through `ScoreRun`, so the unbounded page is still reachable
through them — through `battery` in particular, whose §1.8 population is arbitrary third-party
input. What blocks the budget there is the *outcome* and not the wait: §3 answers a file it gave
up on with exit `2`, `battery` has no infrastructure arm for a scored run, and `rebaseline`'s
per-file result feeds §2.4's report counts and has no "not measured" member. FS-13 `OPEN-38`
carries both decisions; `BatteryRun.cs` and `RebaselineRun.cs` carry the same note in the tree.

**It bounds the run and not the work, and the difference is the whole of what it buys.** The
rasteriser §3 step 2 names takes no cancellation of any kind, so a pathological page cannot be
interrupted from managed code — a run that threaded a token deeper would observe it at the next step
boundary and a page that never reaches one would be exactly as unbounded as before. What the budget
can do is stop the *loop* waiting. So an abandoned file keeps its thread and its memory until the
process exits; the run contends for no path, because every artefact a scoring run writes is under
that file's own id; and the file's cancellation **is** signalled, so work that is merely slow rather
than stuck unwinds at its next step boundary instead of running to completion.

The work starts on its own `LongRunning` thread rather than on the pool. That is not an
optimisation: a budget measured from a `Task.Run` would measure the pool queue as well, so on a
saturated pool a file could be reported over budget having never started — a diagnostic about the
machine wearing a corpus file's name.

**Why fifteen minutes, and why it is not in `spec/harness-config.yaml`.** The number is an apparatus
decision, not a measurement, and `OPEN-37` carries the measurement that would set it: §2.2 rule 1
gives one Excel export 300 s, this budgets strictly more work over the same document, and a capped
pass at 420 s cut off two mirror files that scored cleanly on a quieter machine. It is a constant
rather than a config key for the reason §3 step 4's SSIM parameters are — §1.2's pin list rejects an
undeclared key, and a movable face on an unmeasured number invites the one edit a budget must not
admit, which is moving it until a run comes out. FS-13 §3's amendment names the row that settled
that for the SSIM parameters; this budget stands on the same argument.

**Step 1 is behind `ICandidateAdapter`, which is why this project still starts no process.** FS-13
§3 step 1 renders the candidate by invoking the Rendlio Sheets CLI, and §6.2's seam is what crosses
the line; `ScoreRun` takes the adapter factory as a parameter, so §11 has somewhere to hand a
competitor adapter through and a suite can drive the whole verb without the engine binary.

### RUBRIC §8 — the honest-flagging test, and the one thing a band cannot excuse

After step 6 the verb runs RUBRIC §8 over each file it scored: *O(f)* is every tag of the file whose
milestone is beyond the release under test or `OUT`, and each of those must appear in the compat
report step 1 captured, as `approximated` / `unsupported` / `skipped` with `count ≥ 1` — never
`rendered`, never absent. Under `ofl-only` the report must additionally declare every font it
substituted. The rule and its five consequences are FS-13 §3.1's amendment of 2026-11-22; the
evaluator is `HonestFlagging` in the pipeline library, and this project supplies the two inputs it
cannot fetch: `spec/features.yaml`'s milestones and the `release` pin (`HonestFlaggingPolicy`).

Each file's verdict line carries the outcome beside its band, and the verdict gains a block — §5.2's
`honestFlagging{files, pass, pct}` for the profile, then one line per failing file naming every
subject its report did not carry:

```
  PUB-0112 band A, §8 pass — runs/0.4.0/ofl-only/PUB-0112/score.json
  PUB-0113 band A, §8 fail — runs/0.4.0/ofl-only/PUB-0113/score.json
band A: 2 files
honest flagging (RUBRIC §8, beyond M1): 2 of 3 files pass — 66.7 %
  PUB-0113 fails: F-CHT-stacked, fonts.substitutions[requested=Aptos Narrow]
```

A file with no obligation gets **no** clause on its band line under a profile the substitution clause
does not run on: §8 tested it against nothing, and "pass" would claim it took a test it did not. A
failure is always stated, obligations or not.

Four things about that block are decisions rather than formatting.

- **Each miss is also an `HRN012` on stderr**, with what the report said instead under it — "status
  'rendered' count 4", or that no entry carries the id. `HRN012` is error severity, so **one miss is
  exit `1`** on an otherwise clean corpus. RUBRIC §8 makes that unconditional: "any honest-flagging
  failure is a release blocker at every gate, regardless of visual scores".
- **The percentage is not the verdict, and the failure list is.** §8's definition of "*f* passes"
  puts no *O(f)* restriction on the `ofl-only` clause, while its 100 % requirement is scoped to files
  with a non-empty *O(f)* — so a file outside the counted population can still fail, and printing
  the percentage alone would let a failing run read as 100 %. Both numbers are printed.
- **An empty population prints no percentage** ("no scored file carries a tag beyond M1"). 100 %
  over no file would assert that every file passed a test no file took.
- **A file whose run wrote no compat report is named, not judged and not counted.** §8's subject is
  the report; there is none. The file's own failure is the `C-RENDER-FAIL` beside it, and the run
  says on stderr and in the verdict that the test could not be run — a denominator that shrank
  quietly would give the same percentage as one that was measured.

A tag no registry entry declares is `HRN006` (FS-13 §1.3 rule 3) and fails the run: its milestone is
unknown, so it is neither inside *O(f)* nor outside it. A registry that will not read at all is exit
`2`, like every other refusal upstream of the corpus speaking.

**Two of the rule's edges are Open rows and are implemented as fallbacks.** `OPEN-29` — what "the
scope of the release under test" is for any release other than M1, which RUBRIC defines and the rest
of the ladder does not; the fallback reads FS-00 §7's token order as the progression it is written
as. `OPEN-30` — how a reader of a compat report establishes that a font was substituted at all,
which neither RUBRIC §8 nor FS-13 §2.5 says; the fallback is `fonts.missing` against
`fonts.substitutions`, grounded in FS-06 §1's reporting contract, and it is also where `HRN012`'s
`{featureId}` slot being handed a record path is recorded.

## 11. `harness competitors` — FS-13 §6, §7

```
harness competitors [--name <n>]
```

FS-13 §6's benchmark run: the same corpus, the same oracle and the same §3 steps 2–6, with a
competitor's adapter in step 1's place. Concretely the verb resolves a pin, builds its adapter,
checks the build's version against the pin, and then calls `ScoreRun` — the entry point `harness
score` calls, unchanged. Nothing below step 1 knows which engine it is measuring, which is FS-13 §6
rule 1 as a fact about the code rather than a claim about it.

The profile is `ms-fonts` and is not an option: FS-13 §6 rule 5 fixes competitor runs to that
profile's machine configuration, and §7's row for this verb carries `--name` alone.

**The manifest is read before the corpus root.** Every other verb resolves the corpus first, because
every other verb's work is over corpus files. This one's first question is whether it may run a
competitor at all, and that is answered by a committed file — while a corpus root is a local
checkout, so on a machine without one "no corpus" would be the only thing this verb ever said,
hiding the refusal that is the point.

### What it answers today, and why that is the answer

`tools/competitors.lock.json` is committed pinning **nothing**, and no adapter for any competitor is
implemented. So every invocation is an infrastructure error (`2`) naming which of the two it hit:

| Invocation | Answer |
|---|---|
| `harness competitors` | `tools/competitors.lock.json` pins no competitor, so there is nothing to run — FS-13 `OPEN-6` |
| `harness competitors --name <n>` for an unpinned `n` | the manifest pins no competitor called `<n>`; FS-13 §6.3 pins the version and the artefact every figure is measured from |
| `harness competitors --name <n>` for a pinned `n` | `<n>` is pinned but this build has no adapter for it, naming the operator step |

That is FS-13 §6.4's publication fence made mechanical rather than remembered: while nothing is
pinned, nothing can be run, so no competitor figure can exist to be published before the legal
review of `OPEN-6`. Lifting it needs a decided list, `legal/benchmark-clearance.md`, and then a pin
whose `licenceRef` points into it — in that order.

### The manifest

`tools/competitors.lock.json` is FS-13 §6.3's pin list. One row per competitor:

| Field | Meaning |
|---|---|
| `name` | what `--name` spells, and what `score.json`'s `engine.name` carries |
| `version` | the pinned version — what every competitor `score.json` records (§6 rule 3) |
| `distribution` | `nuget`, `docker` or `msi` |
| `artefactSha256` | 64 lower-case hex, on a `nuget` or `msi` row |
| `imageDigest` | `sha256:` + 64 lower-case hex, on a `docker` row |
| `licenceRef` | where this competitor's benchmark-publication basis is recorded |

A row carries exactly one of the two artefact names, paired with its distribution: two names identify
no artefact, and none identifies no build. The reader rejects undeclared keys, the way the font locks
and `spec/harness-config.yaml` do — a lock is a file where a typo is silent by construction, and a
figure measured from an artefact nobody can name is worse than no figure because it looks like
evidence. `notes` carries the file's own prose (JSON has no comments and this file's emptiness is a
decision), and `example` is a worked row the same validator checks and `--name` never finds.

**Version drift is `HRN009`, at start-up.** Before a competitor renders anything, the adapter is
asked what version it is; a disagreement with the pin is recorded (warn — the build is measurable, it
is just not the one the manifest asked for) and the run goes on. The document records the **pin**:
§3.1's key set is closed, so the drift could not go in `score.json` even if the rule wanted it there,
and the pair is what makes a figure attributable — the document says which build was asked for, the
log beside it says which one answered.

### Operator runbook: what an internal competitor run needs, and what may not be done here

**The boundary first.** `docs/DEVELOPMENT.md` §5 forbids installing a competitor product,
accepting its EULA, or reading its source or documentation — LibreOffice headless included. Nothing
that works in this tree may do any of it, and no change here may ask for it. That is why there is no
adapter and why the fake in `tests/Rendlio.Harness.Cli.Tests/CompetitorVerbTests.cs` — which
"converts" by copying a committed `spec/fixtures/HARNESS/` candidate — is the test double for the
whole seam. It is enough: what is under test is the seam, not anybody's rendering.

The steps below are the **operator's**, in order, and the first two are not this repository's to
take:

1. **Legal review (`OPEN-6`, URS COR-30 / GOV-03).** Decide the candidate list; for each, confirm the
   licence does not prohibit benchmark publication, or record the basis on which we proceed. Output:
   `legal/benchmark-clearance.md`, authored by that review. An uncleared competitor may be run
   internally and **never** published (FS-13 §6.4).
2. **Obtain the builds** — the step that needs an EULA accepted and a product installed, and the
   reason 1 comes first. Record each artefact's digest.
3. **Pin them.** One row per competitor in `tools/competitors.lock.json`, `licenceRef` pointing into
   the clearance record.
4. **Stand up the execution context (FS-13 §6.2).** A competitor that ships on Linux runs in a
   **network-isolated Docker container**; a Windows-only one runs on a **dedicated benchmark
   machine**. Both are configured as the `ms-fonts` profile machine (§6 rule 5) — the same font set
   the engine's `ms-fonts` column is measured under, or the two columns are not comparable. Nothing
   in this repository provisions either; this section documents what has to exist.
5. **Write the adapters.** One `ICompetitorAdapter` per pinned competitor, in
   `CompetitorRun.Adapters`. `ReportedVersionAsync` asks the build what it is; `ConvertAsync`
   produces the PDF. Everything after that is `ScoreRun`'s.

   The dictionary's factory takes the pin **and** a `CandidateRenderOptions?`, and both calls matter.
   `null` is the start-up probe, which precedes any corpus file and is asked only for `Name`,
   `Version` and `ReportedVersionAsync`; every other call carries the FS-13 §3 step 1 decisions of
   the file about to be rendered — the culture from that entry's `meta.yaml`, the reference date from
   `spec/harness-config.yaml`, the font profile and its materialised directory — and the adapter it
   returns is the one asked to convert. **Honour what the product can honour, and fold all four into
   `CacheIdentity`.** A competitor rendering a `de-DE` entry under a container's default locale while
   the engine's leg renders it under `--culture de-DE` produces a fidelity gap that is this harness's,
   not the engine's; a decision your product cannot accept is a comparability limit, and it belongs
   in that adapter's own record rather than in silence. `Name` and `Version` must be the pin's on
   every instance — the run re-checks, and a mismatch is a hard failure rather than a figure filed
   under a build nobody pinned.
6. **Re-run triggers (§6 rule 5).** Every competitor version bump, and every oracle re-baseline
   (§2.4) — the scoreboard note in §2.4 step 5 is the other half of that rule. A figure carried over
   a re-baseline is a figure measured against a different oracle.
7. **Publication stays fenced until 1 is done.** The aggregate's competitor block is empty in
   anything committed or published while `OPEN-6` is open.

## 12. `harness export-benchmarks` — FS-13 §5, §7

Walks `paths.runs` for the `runs/<engineVersion>/<profile>/<id>/score.json` documents `score` wrote,
reads the `report.json` §1.2 puts beside each and the `meta.yaml` of each entry, and writes §5.1's
two artefacts into `data/benchmarks/`: `<yyyy-MM-dd>.json` and a byte-identical `latest.json`. It writes them only over scores
that were taken on main, which the `page-1.json` of their run says, or where there is no main at all.
`data/benchmarks/schema.md` is the document's field list; this section is the choices FS-13 delegates.

**It measures nothing, and it re-judges nothing.** Every band and every acceptance is read off a
document `ScoreSchema` has just held to RUBRIC §6 and §5 over its own findings — the same `HRN010`
self-check `score` applies after it writes one — and every RUBRIC §8 verdict comes from
`HonestFlagging` in `tests/Rendlio.Harness.Pipeline`, over the same three inputs `score` hands it.
That is why §5's aggregate and `score`'s own stdout cannot disagree: there is one evaluator, and this
verb consumes it. What this file adds is arithmetic, and there is not one threshold in it.

**Its refusals are `score`'s, plus one of its own.** The rubric-signature gate runs before the corpus
root is resolved, before the registry is read and before a document is opened — an aggregate is the
public scoreboard's own input, so producing one while RUBRIC §12 is unsigned is exactly what §12
forbids, and a refusal issued after the file had been written would be a refusal to *publish*. So
while the rubric is unsigned the verb's whole answer **to a run tree that holds a score** is that
refusal, which is what
`ExportBenchmarksVerbTests.The_verb_refuses_a_run_tree_while_the_rubric_is_unsigned` asserts — over a
synthetic tree with one score in it, because that is the arrangement the sentence is about. §12 was
signed on 2026-11-27 (RE-1144), so that arm is reachable only on a repository built to have it; the
gate is unchanged and re-arms the moment `rubric.signedDate` is null again.

**What you will actually see typing it here is the other exit 2.** The one thing ahead of the gate is
the tree walk, and it has to be: the gate's own question is which documents the run would read, and
the walk is what answers it. `runs/` is git-ignored (§1.2) and absent from a checkout, so
`export-benchmarks` on this repository returns at the empty-tree branch before the gate is reached —
`'runs' holds no <engineVersion>/<profile>/<id>/score.json`, exit 2. Both refusals write nothing and
both are FS-13 §4.2's infrastructure error; they differ only in which fact they name, and a reader
who was told the gate is "first" would go looking for a bug when the corpus one answered.

**Nothing is written unless everything reads.** One `score.json` that fails its own schema check
(`HRN010`), one scored id the corpus has no sidecar for (`HRN005`), one tag no registry entry
declares (`HRN006`) or one score measured against a build that is not the pinned one (`HRN003`) and
the export writes *no* aggregate and exits 1. A percentage is a statement about a population, and one
silently short by a file is worse than none — so the diagnostics are collected over the whole tree,
every one of them, and the write happens only if none is error severity.

**A tree holding two engine versions is refused, and that is `OPEN-32`.** §1.2 keys `runs/` on the
engine version, so two runs coexist there by design, while §5.2 gives the aggregate one
`engine{version}`. Every way of choosing is wrong in a way nobody would notice — newest publishes a
partial run, union attributes one build's bands to another — so the verb names both and exits 2. Two
things are exempt from that count for reasons of their own: a competitor's rows carry its *pin*
(§6 rule 3), and the tree's other two tenants are skipped by shape — `runs/rebaseline/…` and the
text-extraction store have no §2.5 profile where a profile goes, and a walk that took every
third-level directory would aggregate a review report as a score.

**"Two engine versions" means two `runs/<engineVersion>/` directories, not two values of the
documents' `engine.version` (RE-1444).** The directory is named for the version the binary reported,
build metadata and all (`1.0.0+<sha>`); the field is the compat report's, without it (`1.0.0`). So
two builds of one release are two directories and one string, and the refusal names each directory
beside the field its documents carry. A tree holding two scores for one `(engine, profile, id)` —
one file scored into both run roots under one build, say — is refused with the same exit 2, because
every number in a profile counts documents and `perFile` would name a public id twice.

**FS-13 §1.6, twice over.** `perFile` is public-tier only, and every rendered document goes through
`HarnessReports.Write`, so a `CNF-` id anywhere in the bytes aborts the run under `HRN008` before a
byte reaches the disk. The composer's filter is the rule; the guard is what makes it not depend on
the composer being right.

**The date.** See "Determinism" in §1: `generatedAtUtc` and the dated file's stem are the one clock in
this assembly, taken at the entry point, and everything else in the document is a pure function of
the run tree.

## 13. `spec/harness-config.yaml`

The pins a run may not choose for itself: the §2.3 oracle build and channel, the §2.5 font profiles,
the §1.2 paths, the `--reference-date` candidate renders are anchored to, the `release` RUBRIC §8's
boundary is computed from, the rubric attestation, and the optional `confidentialRunner` block. A
problem with it is an infrastructure error (`2`) and never a gate failure — the corpus has not spoken
yet.

`confidentialRunner` is FS-13 §1.6's registered store: `machine`, the name of the machine that IS the
store, and `store`, the rooted path it lives at. It is the one **optional** block — a file that
declares none registers no machine, and every run it configures is a public one, which is what every
run was before 2026-11-28. `machine` is compared `OrdinalIgnoreCase`, because a NetBIOS computer name
is case-insensitive by definition and an ordinal comparison would demote the registered machine on
the strength of how somebody typed its name. `store` is checked for **shape only** on read — rooted,
judged from the characters rather than by `Path.IsPathRooted`, which answers `false` for `C:/…` on
Linux; this file is committed and Linux CI reads it (`docs/DEVELOPMENT.md` §6 checklist row 2).
Whether that directory exists is asked once, on the machine the block names, and a missing store
there is exit `2`. `machine` must equal `docs/ops/oracle-rig.md` §1's
"Machine name" — `ConfigTests` holds the two equal, so a move that touches one of them reddens.

`release` is a milestone token from `spec/features.yaml`'s own vocabulary, validated against it, and
`OUT` is refused: it names content that is out of scope forever and RUBRIC §8 puts it beyond every
release, which a release equal to it could not be. It is a pin rather than a constant in code for the
reason the file's header gives about every value in it — moving it moves every file's obligations in
one direction, so the move belongs in a reviewed diff. It reads `M1` today: RUBRIC §7 computes its
denominator for the M1 engine-alpha gate, and §7.1 is the one release whose scope the rubric states.
What a later release commits to is FS-13 `OPEN-29`.

No value in it is `null` any more, and the file still says at length why each of the two that were
null was null. The **oracle pin** was held null because the rig was not registered and FS-13's
worked example would have been a fabricated build number indistinguishable from a measured one. It
was set at the 2026-11-27 commissioning (RE-1143), to the build and channel `docs/ops/oracle-rig.md`
§1 registers, and it cites the `docs/ops/rebaseline-log.md` entry that accepted it; the reader
resolves that citation on every run, so the two move together or not at all. The **rubric
`signedDate`** was held null because RUBRIC v1.0.0 §12 carried three blank signature rows and no
scoring output may exist before the signatures. §12 was signed on 2026-11-27 (RE-1144) and the date
was recorded; the file's comment there now states the signature and what nulling it again would do.

**No secret ever goes in that file** — not a storage key, not a SAS token, not a connection string.
The public corpus is fetched without one (`tools/real-workbooks/fetch.ps1`).

## 14. Fixtures

`spec/fixtures/HARNESS/harness-meta-invalid` is FS-13's §Fixtures row 11: a broken sidecar, `HRN005`,
run fails. The fixture directory *is* a corpus root, so the whole fixture is one invocation. Its
`README.md` records why it commits no `workbook.xlsx`.

The four `harness-honesty-*` rows (§Fixtures rows 13–16) are RUBRIC §8's, and they are asserted here
too — `HonestFlaggingFixtureTests` — because this is the one assembly that can reach the sidecar
reader, the registry loader and the evaluator at once. Each holds a prepared `meta.yaml` and a
prepared `report.json` and no pair: §8 measures a report against a file's tags and never looks at a
render. `spec/fixtures/HARNESS/README.md` §5 is their contract.

`harness-worked-example` (§Fixtures row 18) is RUBRIC §10's, and it is asserted here for the same
reason — `Rubric10WorkedExampleTests` drives the real `export-benchmarks` over it. It holds three
prepared `score.json` documents for one sidecar, because §10 grades one file in three worlds, and an
`expected.benchmarks.json` rather than an `expected.score.json`: what it expects is an aggregate.
`spec/fixtures/HARNESS/README.md` §6 is its contract. The fixture ids are spelled in that suite
rather than reached for across a project reference, the way the honesty rows' are — this project does
not reference `tests/Rendlio.Harness`, and `HarnessFixtureManifestTests` is what holds the tree to
FS-13 §Fixtures' table.

`spec/fixtures/HARNESS/` is exempt from `tools/gen-features`' fixture checks by design
(`tools/gen-features/README.md` §"HARNESS"): its inputs are prepared artefacts rather than workbooks.
Do not add a required-files rule for the tree — `gen-features` has a test asserting an empty
directory under it validates clean.

## 15. `harness run` — FS-13 §4.1, §4.2, §7

FS-13 §4's two band gates, as one verb with two mutually exclusive modes. No workflow runs either: both
measure under both font profiles, and Microsoft's fonts are on no machine of GitHub's. What runs there on
every change and every night holds the pages against the published tables (FS-13 §4).

| | `--nightly` (§4.2) | `--smoke` (§4.1 rule 2) |
|---|---|---|
| files | every corpus entry | every entry whose sidecar reads `smoke: true` |
| profiles | every profile `fontProfiles` pins | the same |
| comparison | §4.2 rules 2–3 against `spec/corpus-baseline.json` | identical |
| budget | none | under 10 minutes, `HRN018` past it |
| writes back | the baseline (rule 4), `spec/merge-freeze.json`, `runs/nightly/issue.md` | nothing outside `runs/smoke/` |

**One comparison, deliberately.** A PR gate judging bands by a different rule than the nightly would
fail what the nightly passes, so `NightlyGate` is the arithmetic in both and the mode decides only
what is fed to it and what may be written afterwards. The gate measures and never redefines: RUBRIC
§6 computes the band from each file's own findings long before the gate sees it, and nothing here
carries a threshold.

### What §4.2's four rules become

| Rule | Here |
|---|---|
| 2 — key | `(fileId, profile, rubricVersion)`. A recorded band under another rubric version is **not comparable** and is treated as no baseline at all: recorded afresh, counted separately in the summary, never a regression |
| 3 — regression | the letter worsened (`A` < `B` < `C` < `D` ordinally, so a multi-letter jump needs no case of its own) **or** the CRITICAL count rose. The second disjunct only ever bites at band D — FS-13 `OPEN-31` |
| 3 — waivers | `spec/corpus-waivers.yaml`, keyed `(id, profile)`. A live one suppresses the failure and nothing else — the row is still reported, and rule 4 still leaves the baseline alone |
| 4 — ratchet | improvements, files new to the baseline, and rows re-opened by a rubric change are written through; regressions never are, waived or not |

### The baseline, and how it gets its first row

`spec/corpus-baseline.json` holds the rows of `ofl-only`. `ms-fonts` has none yet: its fonts are recorded
since 2026-12-30, and the first population is the first clean run under them — every file comes back
`Introduced`, every band is recorded, and no row is a regression. Rows are one per `(fileId, profile)`,
ordinal, so the auto-update diff a reviewer reads shows the bands that moved and not a reshuffle.

### The freeze: what enforces it, and what only signals it

`spec/merge-freeze.json` is the state FS-13 §4.2 rule 3's "freezes merges to main" is written as.

- **Enforces:** `.github/workflows/build.yml` reads it and fails while it says frozen. Any pull
  request whose checks are required is blocked, and the next build of `main` is red. The read is
  **fail-closed**: a marker that is missing, malformed or carries a non-boolean `frozen` fails the
  build too, because a freeze state nobody can parse is not a state anybody may build past. That is a
  property of *how* the value is read — jq's exit status has to reach `set -e`, which it does not
  when the read sits inside a `[` test — so `MergeFreezeStepTests` pins the shape and not merely
  the presence of the step.
- **Signals:** the marker itself in a reviewer's diff.
- **Does not touch:** a local fast-forward push. That is how `main` is merged today, and no file in
  this repository can intercept one. Written down because a freeze believed to be stronger than it
  is is worse than one nobody claims.

**A freeze lifts only for the pairs a run measured.** A nightly whose gate is clean writes the marker
back to `frozen: false` — rule 3's "until the regression is fixed", mechanised — and "fixed" means
*compared*, which is stronger than "the run came back green". A whole-run refusal never reaches the
writer, so a corpus nobody could score cannot end a freeze; but that guard is all-or-nothing, and a
run completes with a single file missing from its verdict in four ordinary ways:

| how a file goes unmeasured | what the run does | what clearing the marker would do |
|---|---|---|
| its oracle is not exported yet (`HRN002`, **warn**) | skips the file, exits **0** | the file lifts its own freeze by not being looked at |
| its render errored | fails the run, produces no band | the run fails *and* lifts the freeze |
| a step of §3 **threw** over it (RE-1432) | names the pair, produces no band, exits **2** | a file nobody could measure lifts its own freeze |
| it was still inside §3 when §3's per-file budget expired (`HRN024`, RE-1432) | names the pair, produces no band, exits **2** | a file the run gave up waiting for lifts its own freeze |

The last two rows are the newest and neither was reachable before RE-1432: a throw ended the whole
run, and a file that never finished ended it just as thoroughly by never letting it get to the end —
so there was no completed nightly for such a file to be missing from. The all-or-nothing guard above
is unchanged by them — a run that measured *nothing* still returns before the writer — and what
changed is that a run which measured most of a corpus now gates that part rather than discarding it.

So the marker's `files` is a list of `(fileId, profile)` **keys**, and `NightlyRun.Carried` carries
forward every pair a live freeze names that this run did not measure. The freeze stays on, the
carried pairs are named on stdout, in `gate.json` and in the job summary, and the reason line says
they went unmeasured rather than that they regressed. Only a regression writes `issue.md` — a freeze
held by a carried pair was already filed on the night it was recorded, and re-filing it every night
would bury the one issue somebody has to act on. The confidential count is carried whole and never
lifts by itself: §1.6 records no id behind it, so nothing can re-measure it, and clearing that freeze
is a maintainer editing the file.

### FS-13 §1.6, in every document this verb writes

`gate.json`, `summary.md`, `issue.md` and the freeze marker are all published — uploaded, printed
into a job page, filed on a repository that goes public at M2, or committed. So each carries
**public-tier rows and a confidential COUNT**, which is exactly what §1.6 admits ("aggregates may
include confidential files only as counts … never per-file rows"). `ConfidentialIsolation` is the
backstop and not the mechanism: it refuses a write that got this wrong, so a mistake is a stopped run
under `HRN008` rather than an artefact nobody can recall. Confidential ids do reach **stderr**, which
`OPEN-15` exempts, because a file nobody may name is one nobody could fix.

**Those counts are 0 by construction today, and the code says so more honestly than "a confidential
regression holds the freeze" would.** A confidential entry never reaches the gate: this verb reads
**no store on any machine**, so every `CNF-` entry it can see is one in a checkout, `OracleBacklog`
refuses it under `HRN008` before a candidate is rendered, and that fails the *leg*, so no band
exists. `BandBaseline` refuses a `CNF-` row as well — that file is committed and published — so even
a measured confidential band would find no comparable baseline and read as `Introduced`, which is not
a regression. The count fields are therefore defensive: they are the shape §1.6 admits an aggregate
may carry, and they become load-bearing the day a confidential band baseline has somewhere to live.
Since RE-1274 a confidential band **can** be measured — `harness score` on the registered store does
it — so what is missing is no longer a runner but a place to record the comparison, which is exactly
`OPEN-34`. `RunVerbTests` holds both halves — the refusal end to end, and the composition of the
three published documents over a **hand-built** confidential row, which is a defensive test and not
evidence that a run can produce one.

**On the registered machine the verb says so, on stderr, before it gates anything.** `Program` has
already announced confidential-runner mode by then, and this gate goes on to read the public tier —
so a log that stopped at the announcement would tell an operator their run was in a world it did not
measure in. The verb is handed §1.6's **mode** and not the policy: the store never reaches it, so
there is nothing here for a later edit to pass through, and the line is the whole use the mode gets.
`ConfidentialStoreTests.A_nightly_reads_…` drives that arrangement from the registered machine's
name, which is what makes its negatives statements about a run that believed it was standing on the
store.

### The one clock, and what it costs

`IRunClock` is the READ half of this project's carve-out from "no clock", and it exists because
FS-13 §4 asks for two things that cannot be data: §4.1's budget is elapsed wall-clock by
definition, and §4.2's "expired waivers fail the run again" is a comparison against the day the
run executes. `SystemRunClock` is the only production implementation and the only place
`DateTime.UtcNow` or a `Stopwatch` appears in this assembly.

**§3's per-file budget is the other half, and it is a wait rather than a reading** — §10's
subsection above. It reaches this interface nowhere, because there is no quantity to return:
`ScoreRun` races the work against a `Task.Delay` and a fixed clock could not drive that. It is
declared here anyway, because what it costs is the same currency as the two below.

What it costs, exactly, and it is two different things for the two clocks:

- **The day.** Two runs over one corpus **on one UTC day** reach the same verdict and write the same
  bytes; `asOf` is a date and not a timestamp. Across a day boundary they may legitimately differ,
  which is the rule working — an expiry date whose crossing changed nothing would be decoration.
- **The elapsed time.** No *document* carries one: not `gate.json`, not `summary.md`, not the freeze
  marker, not the baseline. It appears in exactly two places, both of them a run's own stdout — the
  smoke verdict's last line, which reports how much of §4.1's budget the set spent and is the only
  warning anybody gets that it is creeping toward ten minutes, and the `HRN018` on a run that spent
  it. So two smoke runs differ in that one line and their artefacts do not.
  `RunVerbSmokeTests.A_smoke_gates_documents_carry_no_elapsed_time` is what holds the second half.

- **The budget.** A file close to §3's per-file budget can be measured on a quiet machine and
  abandoned on a busy one, which is the one place a scoring run is not a pure function of its
  inputs. It is bounded rather than removed: the budget is set far above anything a healthy
  file costs (FS-13 `OPEN-37` carries the measurement that would tighten it), and `HRN024`
  names the budget and never an elapsed time, so two runs that both abandoned a file write the
  same line.

`NightlyGate` itself is pure — the day arrives as an argument,
which is what lets the whole of §4.2 be tested on synthetic score sets without waiting for midnight.

### What it answers today

The rubric-signature gate (§10 above) refuses every corpus file with exit 2 before anything is
rendered, so over any corpus this verb produces no band, compares nothing, touches neither the
baseline nor the marker, and says so in one line. That is the intended answer. `run --smoke`
additionally refuses a corpus in which no entry carries `smoke: true`: a gate that measured nothing
must never come back green.

## 16. `harness pagecount` — FS-13 §3 step 3, §7

`harness pagecount [--ids …] [--profile <p>]` runs step 1 and step 3's **per-sheet** half over the
named entries, or over every entry of the tree, and prints one row per compared sheet:

```
harness pagecount — FS-13 §3 step 3, per sheet (profile ms-fonts)

PUB-0001
    Summary  2/2
  ! Detail   4/1
  ? Notes    oracle only — no candidate sheets[] row with a page count
  = total  6/3 over 2 sheets compared
  C-SHEET-PAGE-COUNT: sheet 'Detail': oracle prints 4 page(s), candidate prints 1

1 file(s) compared, 1 C-SHEET-PAGE-COUNT.
```

**What it does not do.** It rasterises nothing, so it does not evaluate step 3's *document-level*
rule: that rule is defined over the two 150-dpi rasters, and a `C-PAGE-COUNT` derived from the
engine's own `pages.count` would be a different measurement wearing step 3's code. The `= total` row
is the sum of the two columns above it and is labelled as such. There is no `score.json` and no band
— what this verb emits is the finding list and an exit code.

**Where the two sides come from.** The oracle's is `sheetPages` in the pinned
`<id>.oracle.json` (FS-13 §2.2 rule 3, sidecar v2); the candidate's is `sheets[].pages` in the compat
report the render wrote (FS-09 §2, `schemaVersion` 1.1). They are paired by sheet NAME — the oracle's
ordinal is Excel's `Worksheets` position and FS-09's `index` is the workbook's, and the two differ
the moment a workbook has a chart sheet. A hidden oracle sheet is excluded rather than compared.

**What it refuses.** An unsigned RUBRIC §12, before the oracle pin and before any render — the gate
§10 describes, for the same reason: a `C-SHEET-PAGE-COUNT` is a RUBRIC §3.1 CRITICAL about a corpus
file. §12 has been signed since 2026-11-27 (RE-1144), so what this verb answers a corpus in a clone
today is the refusal two gates further on, FS-13 §2.5's font profile — `--profile` defaults to
`ms-fonts` here, whose fonts have to be bound first. A v1 sidecar (no `sheetPages`) is an `HRN005` and the file is not counted: this verb's
whole output is the per-sheet comparison, and a file with nothing on the oracle side would otherwise
print as a file whose sheets all agreed. Exit codes are FS-13 §4.2's — 0 when every compared sheet
agreed, 1 when one did not or an error-severity diagnostic was recorded, 2 for the refusals that
leave nothing measured.

**`--profile` is optional here** and required on `score`, because a page count is not a font-profile
measurement — but a render still has to be given a font directory. The default is `ms-fonts`, named
in FS-13 §7's table rather than chosen by the parser.

## 17. Definition of done for a change here

Per `CONTRIBUTING.md`, with FS-13's two adaptations: the PR names its `H-*` id (FS-13 contributes no `F-*`
ids, so there is no `spec/features.yaml` entry), and "report coverage" means HRN-table coverage —
every diagnostic comes from `Hrn`, and `Hrn.All` is asserted against FS-13's own table by
`tests/Rendlio.Harness.Cli.Tests/HrnTableTests.cs`. Removing or skipping a test lowers a floor:
refresh `spec/test-assemblies.json` with `test-gate update` from a clean run, in the same commit.

## 18. `harness battery` — FS-13 §1.8, §7

Numbered after §17 rather than before it because the sections here are numbered in the order they
landed and §17's own number is cited from elsewhere; read it beside §10 and §16, which are the other
two verbs that measure.

FS-13 §1.8 adds a **fourth population** beside §1.1's three tiers: a local directory of third-party
workbooks with no redistribution licence — the FUSE Common Crawl corpus is the case the ruling names
— or of the operator's own private business data. It is never a corpus tier, never a fixture, never
uploaded, carries no `meta.yaml` and has no id in any artefact, and the only thing a run produces
that may leave the registered confidential store is an **aggregate of counts**.

```
harness battery --plan      --dir <d> --dataset <n> --sample <n> --seed <s>
harness battery --score     --run <id> --profile <p>
harness battery --aggregate --run <id> [--report <path>]
```

### It refuses on every machine but one, and that is the first thing it does

There is no public mode. With no registered store there is nothing to read the population into and
nowhere to write a ledger, so the verb refuses before it validates an option and before it walks
anything — a refusal that arrived after the walk would have read a quarter of a million third-party
files to say so. `docs/CORPUS-INTAKE.md` §5 describes the store.

### The three modes are one run

`--plan` walks `--dir` recursively, classifies every file by FS-13 §1.8 rule 1's sniff, selects the
sample by rule 2, screens the sample under FS-12 §5's default limits, mints the `BAT-nnnn` handles
and writes `ledger.tsv` and `plan.json` under `<store>/battery/<runId>/`. It prints counts and the
`oracle-runner battery-export --run <id>` line, and **starts no process**: the export half needs
Windows, a licensed Excel and an interactive session, which is the same split `oracle-export` has.

`--sample` is bounded at both ends, and both bounds are checked before the walk. Below 1 a plan
measures nothing; above **9999** there is no handle to mint, because §1.8 rule 4's handle is four
digits. The ceiling is enforced at parse time rather than left to the handle minter's own throw: the
walk and the screen run first, so over the population §1.8 names by name the throw would arrive after
the expensive half of the verb, as a stack trace, with no ledger written. A larger population is
several runs, each with its own seed — a handle means nothing across two of them anyway.

`--score` runs FS-13 §3 steps 1–6 over every handle desktop Excel opened, under §3.1's
rubric-signature gate, §2.3's oracle pin and §2.5's font-profile lock, in that order. It goes
**through `DiffPipeline` directly and not through `ScoreRun`**: every step of that verb reads a corpus
entry — a tier directory, a `meta.yaml` for the locale and the feature tags, an `OracleBacklog` row
keyed on a path under a corpus root — and a battery handle has none of them. Routing one through it
would mean inventing a sidecar for a file this project has no licence to keep.

`--aggregate` composes counts. It renders nothing, scores nothing and re-judges nothing: every band
is read off a `score.json` the same `HRN010` self-check has just accepted, and every histogram is a
count of **files** per code.

### `BatteryLeakGuard` — HRN022, and why it is stronger than HRN008

FS-13 §1.6's guard admits a confidential id at a destination inside the store; an id is the whole
point of a corpus entry. §1.8's population has no id at all, and its aggregate is meant to be
published — `the unpublished fidelity-battery record <dataset>-<runId>.{json,md}` is a committed path. So the
rule is not "not outside the store" but **not at all**, at every destination including one inside it.
Six arms: a `BAT-` handle, a ledger relative path or file name, a run of sixteen or more hexadecimal
characters, the `--dir` root, the store root, and the machine or account name. Two values are let
through and both are named in the code: the run id, which is a digest of the population, and the
seed, which is what the operator typed.

Every text arm has a four-character floor, and that is a real limit rather than a convenience: a
one-character path segment, a root spelled `/` and a machine called `A` all occur in ordinary prose,
so an arm that searched for them would refuse every aggregate ever written.

### What the score is biased by

Every file is rendered under `--culture en-US`, because a battery file has no sidecar and its locale
is unknown. A file whose numbers Excel formatted under another locale therefore compares two regional
shapes and lands at band D through `C-TEXT-NUM`. FS-13 §1.8 rule 8 states it as a known bias of the
score and **OPEN-35** carries the measurement that would size it; a band D reached solely through it
is to be read against that row and not as a regression. RUBRIC §8's honest-flagging test is not
evaluated at all — §8 measures a report against a file's own `features` tags, and this population has
none.

### The two machine facts this binary reads

`Environment.MachineName` for FS-13 §1.6's mode, and `Environment.UserName` for the leak guard's last
arm. Both are read at the process entry point and passed down; neither is a clock, and no verdict
turns on the second. A suite that names neither gets a public run on every box, which is what keeps
the public-mode assertions the same assertions on the registered workstation and on Linux CI.

## 19. `harness pdfa-sample` — FS-07 §7, FS-13 §7

The twelfth verb, and the only one whose requirement is another module's. FS-07 §7's PDF/A-2b
checklist closes with *"CI gate: veraPDF (approved, CI only) runs on every PdfA2b fixture **and on the
corpus sample**; **zero** failed rules is the acceptance bar."* RE-690 wired the fixture half and
declined to claim the row whole, because "the corpus sample" then had no definition anywhere — the
gap FS-13's Open-decisions table held. It is ruled (RE-1155) and FS-13 §1 states the answer: the
sample is `spec/corpus-sample.json`. This verb is the emission the ruling's closing sentence said was
all that remained.

```bash
dotnet build src/Rendlio.Cli                         # the binary the adapter starts
dotnet run --project tests/Rendlio.Harness.Cli -- pdfa-sample --corpus <mirror>
pwsh -File tools/verapdf-gate/verapdf-gate.ps1 -Documents artifacts/pdf-a2b-corpus
```

### What it does, and what it deliberately does not

It reads the committed id list, refuses anything but the whole of it, selects the FS-13 §2.5 font
profile, and renders each entry through §3 step 1's argument vector with `--format pdfa` in place of
`pdf` — one document per id at `<out>/<id>/<id>.pdf`, with the engine's own compat report beside it.
Then it stops. **The verdict is veraPDF's and not this binary's:** veraPDF is GPL and Java,
`spec/dependency-policy.json` records it as never-a-dependency, FS-00 §5 admits Java in CI only, and
the last line this verb prints is the gate invocation that takes the bar. It is the same split
`oracle-export` makes — the half that is a pure function of the corpus and the pins is a verb, and
the outside instrument is a workflow step.

**It takes neither RUBRIC §12's signature gate nor FS-13 §2.3's oracle pin**, and it is the only
rendering verb that takes neither. Those two guard the production of *fidelity* results: a band, a
`score.json`, a `C-`code about a corpus file measured against Excel. This verb produces none of
that. What it asserts about a document is ISO 19005-2's and an outside validator says it, so gating
it on a signed rubric or a pinned Excel build would block a conformance bar on a rig it never reads.
It does take §2.5's font-profile lock, because a render still has to be handed a font directory.

### Why `--profile` defaults to `ofl-only` and `pagecount`'s to `ms-fonts`

PDF/A-2b conformance is a property of how a document embeds whatever faces it used, not of which
faces those were — so unlike a page count, the profile is not part of the measurement and the choice
is free. It is spent on reachability: `ofl-only` is materialised from the committed lock by
`tools/font-profiles/fetch.ps1` (ADR-014) on any machine, while `ms-fonts` holds Microsoft's faces
and exists only on the licensed rig. Defaulting to the latter would put FS-07 §7's corpus bar out of
reach of every machine that is not that one. `--profile ms-fonts` still renders the same sample under
the other set where it exists, and the documents are validated identically.

### Why `--out` defaults beside the fixture half and not inside it

`artifacts/pdf-a2b-corpus`, a sibling of `artifacts/pdf-a2b`. That tree is cleared and then asserted
*exactly* by `Fs07PdfA2bChecklistTests`, and `verapdf-gate.ps1` searches it recursively — so a corpus
document written inside it would either be deleted by that clear or counted as a fixture by that
gate, and the fixture half's document count would stop meaning what FS-07 §7 says it means. The two
halves are two directories, two gate runs and two `summary.json` artefacts, which is also what lets
a reader of the evidence tell which half passed.

This verb clears the `<id>/` directories it owns and nothing else: `--out` is a path an operator
typed, so deleting it wholesale would make a mistyped one destructive.

### Where it runs

`.github/workflows/corpus-nightly.yml`, every night, after the corpus is fetched — never `build.yml`,
which has no corpus. `NightlyWorkflowTests` replays its command line through this project's own parser, so it
is a line this build can carry out.

Two further preconditions are the runner's and are worth stating because they are invisible from
here: the job needs `pwsh` 7 and a `java` on `PATH` for the gate step. GitHub's Linux machines have both.
