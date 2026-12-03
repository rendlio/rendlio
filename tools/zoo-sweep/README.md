# zoo-sweep — robustness battery over large third-party workbook populations

A dev-time tool that runs a directory full of somebody else's spreadsheets through Rendlio's
guarded parse and writes a triage report on what happened. It ships nothing, it is never
referenced from `src/`, and no gate depends on it. Two questions it exists to answer:

1. **Does the guarded parse ever crash or hang?** FS-12 §1.4's contract is refuse-gracefully,
   never-crash, and FS-12 §6 requires every stage to keep a checkpoint. Both are claims about
   arbitrary input, and the only honest way to test a claim about arbitrary input is arbitrary
   input.
2. **FS-01 OPEN-9's owed frequency scan.** That decision was settled on an Excel probe plus
   FS-13's intake rules, with its own population scan recorded as *not run — there is no corpus*.
   This tool counts, over a real population, how often a producer emits out-of-order `row/@r`,
   out-of-order `c/@r`, or omits `@r` altogether. Delivered toward **RE-43** item 3, which stays
   open for its other items.

Recorded runs: [`docs/internal/zoo-sweep/`](../../docs/internal/zoo-sweep/).

## 1. Project shape

- `tools/zoo-sweep/zoo-sweep.csproj` — console app, `net10.0`, nullable enabled,
  warnings-as-errors (inherits the repo `Directory.Build.props`). Root namespace
  `Rendlio.Tools.ZooSweep`, assembly name `zoo-sweep`.
- One project reference: `src/Rendlio.Ooxml`. The battery drives the **shipped** walk, part graph
  and worksheet reader rather than a copy of them, so a crash it finds is a crash in `src/` or it
  is nothing.
- `tools/zoo-sweep.Tests/` — the acceptance suite of §7, driven in process against a temp dataset
  directory built from committed fixtures. It mints no new binary fixtures.
- Both are members of `rendlio.sln`, so `dotnet build` covers them and they cannot rot silently.

## 2. Datasets

Third-party datasets live in **`$env:USERPROFILE\datasets\`** on the operator's machine — outside
every git checkout, deliberately. **No dataset file is ever copied into this repo.** A committed
third-party workbook is a licensing incident, and neither of these datasets can be relicensed by
us.

The table below is this tool's own two populations. Other sets live under the same convention and
are not swept by this tool — the acceptance inputs a local fidelity or column-fit run measures, for
one. Those are registered in [`docs/ops/private-inputs.md`](../../docs/ops/private-inputs.md), with
a set digest each so a restored copy can be identified rather than assumed.

| Dataset | Where | What it is | Licence position |
| --- | --- | --- | --- |
| **Apache POI** `test-data/spreadsheet` | `$env:USERPROFILE\source\repos\poi\test-data\spreadsheet`, consumed in place | 829 files, of which **351 `.xlsx` + 14 `.xlsm`** are in FS-13 scope. Hand-built Excel edge cases, regression inputs, and OSS-Fuzz minimised crashers. | Apache-2.0, on the approved list. Corpus-eligible — but that is **RE-12**'s FS-13 §1.5 intake path, not this tool's. This WI consumes it only as a parser-stress population and authors no corpus row. |
| **FUSE** `cc-binaries` | `$env:USERPROFILE\datasets\fuse-dec2014\`, extracted from `fuse-binaries-dec2014.tar.gz` (6.8 GiB → **21.3 GiB, 249 376 files**) | The FUSE research corpus (Barik et al., 2015): spreadsheets web-crawled via Common Crawl, named by GUID with **no extension**. | Web-crawled third-party files with **no per-file licence**. `corpus-public` requires an approved SPDX identifier per file (FS-13 §1.3 rule 5) and `corpus-confidential` means permissioned private files with a `permissionRef`. FUSE is neither, so it is **local-only**: never committed, never uploaded, no `meta.yaml` — and, until 2026-12-02, never fidelity-scored and no oracle export. See the amendment below. |

Extracting FUSE:

```powershell
New-Item -ItemType Directory -Force "$env:USERPROFILE\datasets\fuse-dec2014"
tar -xzf "$env:USERPROFILE\Downloads\fuse-binaries-dec2014.tar.gz" -C "$env:USERPROFILE\datasets\fuse-dec2014"
```

Budget ~22 GiB of free disk and a few minutes; xlsx is already deflated, so the tarball's
compression ratio is dominated by the `.xls` half.

**Amended 2026-12-02 (RE-1277): two of the five clauses above no longer hold, and the other three
hold harder.** FS-13 §1.8 admits a **screened slice** of this population to fidelity scoring and to an
oracle export, both on the operator's own registered confidential machine and both into the store
that machine registers — so "never fidelity-scored" and "no oracle export" are superseded, in that
section and nowhere else. What is unchanged, and is what RE-158's ruling was actually protecting:
nothing from FUSE becomes a corpus row, an index entry, a sidecar or a committed file of any kind;
nothing is uploaded, there being no container to upload to; and no file of it carries a `meta.yaml`.
§1.8 additionally puts three conditions on what may reach Excel at all — macro-free by container
inspection, `ParseOk` under FS-12 §5's default limits, and §2.2's pinned `AutomationSecurity` — and
names the residual risk in `docs/ops/oracle-rig.md` §2 rule 10. **This tool is unchanged by that**:
it authors no corpus row, drives no Excel and writes no oracle, and it is still the right instrument
for the robustness question the fidelity battery does not ask.

## 3. Running it

```
zoo-sweep sweep --root <dir> [--root <dir>]... --dataset <name> --out <dir> [options]
```

| Option | Default | What it does |
| --- | --- | --- |
| `--root <dir>` | required, repeatable | Dataset root, walked recursively. There is no default and there is no hardcoded path anywhere in the tool: a committed tool does not know an operator's directory layout. |
| `--dataset <name>` | required | Names the run and both output files. |
| `--out <dir>` | required | Where the outputs go. **Not inside the repo** — see §4. |
| `--limit <n>` | all | Consider only the first `n` enumerated files, in ordinal order. The time box. |
| `--timeout-seconds <n>` | 30 | The FS-12 §5 deadline for each file. |
| `--grace-seconds <n>` | 15 | Watchdog slack past *two* deadlines — the parse and the OPEN-9 census each arm their own governor. |
| `--max-hangs <n>` | 8 | Stop after this many hangs. |
| `--resume` | off | Read the detailed map back, skip the files it records, and report the file a previous run died on as a process-fatal crash. |

Exit codes: **0** completed with no defect, **1** completed and found a crash, a hang or a
flapper, **2** a usage error.

The two runs this work item recorded:

```powershell
# POI, the whole in-scope subset — 365 files, ~15 s.
dotnet tools/zoo-sweep/bin/Release/net10.0/zoo-sweep.dll sweep `
  --root "$env:USERPROFILE\source\repos\poi\test-data\spreadsheet" `
  --dataset poi-spreadsheet --out "$env:USERPROFILE\datasets\reports"

# FUSE, a time-boxed slice.
dotnet tools/zoo-sweep/bin/Release/net10.0/zoo-sweep.dll sweep `
  --root "$env:USERPROFILE\datasets\fuse-dec2014" `
  --dataset fuse-dec2014-slice --out "$env:USERPROFILE\datasets\reports" --limit 100000
```

**The full 249 376-file FUSE run is an operator/background action, not part of this work item.**
Drop `--limit` and budget roughly **55 minutes** and 22 GiB of reads on a 24-core Windows host
(measured: 20 000 enumerated files in 4 m 27 s, Release build, sequential). `--resume` extends
an earlier slice instead of redoing it.

The committed 100 000-file aggregate was **not** produced that way: it was re-run clean, which
is why its `Skipped as already recorded` row is 0. That matters because a resumed run is
weaker evidence than a clean one and says so — §8 of a report whose `Skipped` count is above
zero carries a banner marking its *Sheets* column a floor, because one restored map row is one
file and that column is a per-sheet sum. Every FUSE figure FS-01's OPEN-9 row cites is exact.

## 4. What it writes, and which half may be committed

Two files land under `--out`, and the split between them is the whole privacy design.

| File | Committed? | Why |
| --- | --- | --- |
| `<dataset>-outcomes.tsv` | **Never.** | One row per file *including its path*. A dataset filename is not neutral text: POI's own corpus holds names like `0-www-crossref-org.lib.rivier.edu_…xlsm`, and a FUSE GUID resolves back to a crawled URL through the corpus index. |
| `<dataset>-aggregate.md` | **Yes**, under `docs/internal/zoo-sweep/`. | Histograms, code distributions, deduped signatures, the OPEN-9 counters. A file is identified only by the first 16 hex of its SHA-256; no path, no filename, no machine name, no user name. |
| `<dataset>-inflight.txt` | Never; transient. | Names the file being parsed right now, deleted on a clean finish. See §5. |

`AT-25`..`AT-27` of the acceptance suite are the enforcement: the aggregate must not contain the
dataset root, the output directory, the temp path, the machine name, the user name, or either of
two deliberately identifiable-looking filenames — and every 16-hex identifier it *does* print
must be a prefix of a hash in the map.

## 5. How a file is classified

### 5.1 Intake

The extension decides when there is one; container magic decides when there is not. One rule for
both datasets, because POI names its files and FUSE does not.

- A named `.xlsx`/`.xlsm` is in scope whatever its bytes say — a three-byte `.xlsx` is a workbook
  claim FS-01 §1.1 should refuse, not a file to drop.
- Any other extension is `OutOfScopeExtension`.
- With no extension: OLE2 magic → `Ole2` (the `.xls` family, FS-13 scope table: OUT); ZIP magic
  plus a literal `xl/workbook.xml` entry name → in scope, split `.xlsm`/`.xlsx` on
  `xl/vbaProject.bin`; ZIP without the marker → `ZipNonSpreadsheet` (a `.docx`, a JAR); neither
  magic → `UnknownBinary`; too short → `Empty`.
- Past `MaxFileSizeBytes` → `Oversize`, and the bytes are never read, exactly as FS-12 §3.1
  step 1 refuses such a file after one stat call.

The sniff deliberately stops short of anything the engine owns: two magics and one literal byte
search, no ZIP walk. A pre-filter that shared the walk's code could not fail independently of it.

### 5.2 The battery

Per file, the stages an engine runs back to back through the front this milestone reaches:
FS-12 §3 container walk → FS-01 §2 part graph → §2.2 detect-only report → `xl/workbook.xml` →
theme → each worksheet streamed in sheet order. **FS-12 §5 defaults throughout, with one
exception: the deadline**, which `--timeout-seconds` tightens because a 300 s budget per file is
not a sweep anyone runs at population scale. Every aggregate prints both facts, so a `limit-trip`
row is always a real default being reached.

| Outcome | Meaning |
| --- | --- |
| `ParseOk` | The parse completed. Warnings may still have been raised. |
| `Refused` | `InvalidContainerException` — FS-12 §5 `invalid-input`, exit 3. **The contract**, not a fault. |
| `LimitTrip` | `ResourceLimitException` for any cap but the deadline — `resource-limit`, exit 4. Also the contract. |
| `Timeout` | `ResourceLimitException` for `LimitKind.Timeout`: the governor noticed its own deadline at a checkpoint and raised W8109. Cooperative, so also the contract. |
| `Hang` | The outer watchdog expired with the governor's deadline already past and unobserved. **A defect** — FS-12 §6 requires a checkpoint the parse did not keep. |
| `Crash` | An exception the FS does not declare escaped the guarded surface. **A defect** — FS-12 §1.4 says this cannot happen. |
| `Unreadable` | The OS would not open the file. A fact about the machine. |

Every non-`ParseOk` file is run **a second time**. The two runs must agree on
`(kind, code, signature)`; a file whose runs disagree is a **flapper** and is reported only as a
flapper, excluded from every other table. A classification that does not repeat is not a
classification.

### 5.3 Hangs, and the one crash that cannot be caught

A parse that stops observing its checkpoints cannot be stopped: .NET offers no safe thread abort,
and FS-12 §8's own answer — terminate the process — would end the sweep. So each file is parsed
on a fresh background thread; a thread that has not returned within the watchdog is abandoned
where it stands and the file recorded as `Hang`. Abandoned threads keep running, which is why
`--max-hangs` stops the run rather than letting later timings measure the earlier hangs.

A **process-fatal** crash — a stack overflow, an OOM the runtime declines to recover from — takes
the sweep down with the file and cannot be caught at all. The in-flight marker is the answer: it
names the file currently being parsed and is deleted on a clean finish, so a `--resume` that
finds one knows exactly which file was fatal and records it as
`(process-fatal) @ (no managed frames)` rather than sweeping silently past the most severe thing
the run could have found.

### 5.4 Crash signatures

Exception type plus up to three `Rendlio.*` frames, by declaring type and method name only. No
line numbers, no IL offsets, no file paths: the signature is what the aggregate deduplicates by
and what a filed work item is titled with, so it has to survive an unrelated edit to the same
file and be safe to commit. Non-engine frames are skipped until an engine frame is found — a
crash surfacing inside a BCL collection is a defect at the engine frame that called it, and
grouping every such crash under `List<T>.get_Item` would merge unrelated bugs.

A crash inside this tool's own `SheetOrderScanner` would be reported as a `Crash` too; the
signature names the type, so triage can tell the two apart at a glance.

## 6. The OPEN-9 census

A second forward pass over exactly the worksheet parts the conversion read, through the same
guarded reader but **on its own governor and its own package**. Sharing the parse's governor
would let the measurement spend the run-scoped FS-12 §5 counters — `MaxUncompressedTotal` above
all — and turn a clean file into a fabricated W8003.

It is also **timed apart from the parse**, and §7 reports the two in separate columns. The census
costs another inflate per worksheet and runs only for a file that parsed, so charging it to the
parse would make a census-heavy file read as a slow parse — the opposite of what the slowest-file
table is for. The outer watchdog still bounds the pair together, which is why it allows two
governor budgets rather than one.

It is a separate pass rather than a reading of the engine's warnings because W1030 cannot answer
the question: it conflates out-of-order rows with out-of-order cells and fires once per sheet,
and the third quantity — omitted `@r` — is by FS-01 §3's own rule never warned about, so no code
exists to count.

Three definitions are taken from FS-01 §3 rather than from `WorksheetReader`, because a census
that borrowed the reader's implementation could not disagree with it, and disagreeing is the only
way either could catch the other being wrong:

- **Out of order is strictly lower.** §3 says "a `row/@r` lower than a preceding row's"; a
  repeated index is equal, not lower (OPEN-23 (d)), and gets its own column.
- **An unaddressable index is not evidence.** A reference that is not an integer, or outside the
  `CellRef` grid, is counted as unusable and left out of the comparison. This is not theoretical:
  POI's clusterfuzz-minimised workbook carries `r="231999999999940"` immediately before `r="23"`,
  and reading it as an ordinary index invents an out-of-order finding the engine correctly does
  not report.
- **An omitted `@r` is in order by construction** — §3 makes it "previous + 1".

The aggregate prints a **cross-check**: how many files the engine raised W1030 on, beside how
many the census found an out-of-order row or cell in. The two are measured independently, so a
disagreement is a defect in one of them. It was a disagreement that produced the second rule
above.

## 7. Acceptance suite

`tools/zoo-sweep.Tests`, 49 cases, driven in process (`Program.Run`) against temp dataset
directories built from committed fixtures.

| Group | Cases | What it pins |
| --- | --- | --- |
| Intake census | AT-01..AT-07 | The extension rule, the sniff, every skip bucket, the extension tally, and that the class census accounts for every considered file. |
| Outcomes | AT-08..AT-15 | `ParseOk`/`Refused`; the confirmation run and the flapper verdict; the terminal/non-terminal code split; an unreadable file as environment rather than defect; signature shape. |
| OPEN-9 | AT-16..AT-24 | The three `PARSE/sheetdata-unordered` fixtures are the calibration — each isolates one shape. Then duplicates, unaddressable indices, columns past XFD, rows outside `sheetData`, and the implicit cursor. |
| Report split | AT-25..AT-31, AT-43 | No path, filename, machine or user in the aggregate; every identifier a real hash prefix; two runs identical apart from the timing section; the histogram reconciles; an empty dataset still reports; parse time and OPEN-9 census time are separate columns, and a refused file's census time is exactly zero. |
| Command line | AT-32..AT-42 | Every required option; a bad root; numeric validation; the watchdog arithmetic; only the deadline off its default; `--limit`; `--resume` restoring earlier rows into the aggregate; the in-flight marker; and a resume onto a map with other columns being refused rather than appended to. |
| Population sums | AT-44..AT-45 | The counters as the sum §8 publishes rather than as a per-file reading, which is what every committed one-sheet fixture can show. A census that reached only the first worksheet part, and a resume that dropped what it restored, both report *fewer* out-of-order rows — and OPEN-9 was settled on zero, so a false zero would be indistinguishable from the finding. AT-45 also pins that a restored row's *Sheets* column comes back as a floor and that the callout saying so is emitted. |
| Host culture | AT-46..AT-47 | The aggregate and the map are byte-identical under `de-DE` and `tr-TR` apart from the timing section, so the committed document FS-01 OPEN-9 quotes is a function of the population and not of the operator who swept it. A single unqualified `ToString` among the counters, timings and shares would otherwise land `1.506.431` in the repo for whoever ran it. Also pins that scope selection ignores case, so an uppercase `.XLSX` is swept rather than silently dropped. |

## 8. Rules this tool is deliberately outside

Not under `src/`, so the RENDLIO001–005 analyzers do not see it. Two things it does would be
defects inside `src/`, and both are load-bearing here:

- **It reads a wall clock** (`Stopwatch`, `Thread.Join` with a deadline). Classifying a file as
  `Timeout` or `Hang` *is* a measurement of elapsed time, so a clock-free version of this tool
  could not exist. Every other column — outcome kind, warning code, exception signature, the
  OPEN-9 counters — is a function of the input bytes, and the report keeps the two apart: §7 names
  its host and its build configuration, and splits parse time from census time so neither is read
  as the other; the rest of the report does not mention time at all.
- **It enumerates and reads arbitrary files** from a directory the operator names. The engine
  reads exactly the one input it is given.

What still holds exactly as in `src/`: **no network, no randomness, no `Process.Start`.**
Enumeration is sorted ordinally, so a slice and a resume mean the same thing on every host.

## 9. Not built: `--stage convert`

Everything above stops at the parse, because that is what exists. When FS-10's `convert` lands
(**RE-10**, not yet decomposed) the same populations become a much sharper instrument, and the
shape it should take is:

- A `--stage convert` flag, `parse` staying the default. `convert` runs the whole pipeline to a
  PDF written to a scratch directory and deleted immediately — the interesting output is the exit
  code and the compat report, not the bytes.
- Per file, assert the **exit-code ladder** rather than a bucket: FS-00 §8 fixes 0/1/2/3/4, and
  the report's `result.status` must agree with the exit code on every file. A disagreement is a
  defect in the protocol, and it is invisible to a parse-only battery because the parse never
  produces an exit code at all.
- The no-partial-output protocol (FS-12 §10) becomes assertable: after a non-zero exit the
  scratch directory must be empty. A leaked half-written PDF on any input is severe.
- The outcome kinds carry over unchanged; `Timeout` and `Hang` become far more likely, since
  layout and render are where the long tail of work lives.
- The aggregate gains a page-count distribution and a per-stage timing split, and §7's warning
  about reproducibility applies to both.

Two things must not change when that lands: FUSE files still never enter a corpus tier, and the
committed aggregate still names no file except by hash.

**Amended 2026-12-02 (RE-1277).** "or an oracle export" is struck: FS-13 §1.8's local fidelity
battery exports a screened slice of this population on the operator's registered confidential
machine, under that section's three conditions, into a store outside every checkout. The corpus-tier
half of the rule is untouched and is the half that mattered; §2's amendment states the whole of what
moved. Nothing about **this tool** changes — it exports nothing — and a `--stage convert` built
later still writes no oracle.

## 10. Coordinating work items

- **RE-12** admits the POI Apache-2.0 subset to the corpus with `meta.yaml` and an oracle. This
  tool authors no corpus row and must not start.
- **RE-43** item 3 is where the OPEN-9 counters are owed. They are delivered here; RE-43 stays
  open for its other items.
- **RE-142** is mutation fuzzing (SharpFuzz, FS-12 §14). Complementary and non-overlapping: it
  mutates seeds, this sweeps a fixed population of real files.
- **RE-140 / RE-155** maintain the Excel-verdict ledger over **committed** workbooks. Dataset
  files never enter it.
- **RE-1277** built FS-13 §1.8's local fidelity battery over the same populations, in
  `tests/Rendlio.Harness.Cli`. It is complementary and non-overlapping: this tool asks whether the
  engine's reader survives arbitrary input, and the battery asks how close the engine's *render* is
  to desktop Excel's over a sampled slice of it. It re-implements §5.1's sniff rather than
  referencing this project, for the reason §5.1 gives about its own pre-filter, and it cites this
  file where it does.
