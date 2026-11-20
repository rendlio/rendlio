# PARSE/cli-exitcodes-ladder

**Exercises:** FS-10 §4 — the exit-code table and its scripting contract — observed on the real
binary, through `rendlio sheets convert` (FS-10 §2). The codes themselves are FS-09 §4's ladder;
what this fixture adds is that the **process** returns them and that the report's own
`result.exitCode` is the same number.

**Registered under:** `F-PARSE-cli-convert` (FS-10 — "convert command end-to-end").

**Area, not `CLI/`:** FS-10's Fixtures table names this fixture `CLI/exitcodes-ladder`, but
FS-00 §7 fixes thirteen registry areas and `gen-features validate` rejects any other directory
under `spec/fixtures/` (REG013). `CLI` is not one of them. FS-09 met the same problem for its own
table and resolved it the same way — its `REPORT/` fixtures live under `PARSE/report-*`, see
FS-09 OPEN-4 — so this one lives under `PARSE/cli-*`. FS-10's Fixtures table records the mapping.
Whether a fourteenth area for cross-cutting engine behaviour (report, CLI, diagnose) is worth
having is FS-09 OPEN-4's question and belongs to the FS-00 owner; nothing here decides it.

## The ladder

One row per exit code 0–4. **Exit 5 is deliberately absent**: FS-10 §4 defines it as an internal
bug and states no trigger, which is the conformance suite's own open row T10 — a fixture cannot
pin a code nothing is specified to produce.

| exit | status | input | trigger | state |
|---|---|---|---|---|
| 0 | `success` | `clean.xlsx` — numeric cells, no style part | none | live |
| 1 | `warnings` | `calibri.xlsx` — styles requesting Calibri | W5002 metric substitution | live |
| 2 | `unsupported-content` | `charts.xlsx` — eight ChartML parts on one sheet | charts are M1S: detected → `unsupported` | live |
| 3 | `invalid-input` | `input.xlsx` | not a workbook (W1001) | live |
| 4 | `resource-limit` | `clean.xlsx` | `RENDLIO_MAX_MEMORY=1` | live |

Rows 1 and 2 both end "output written" (FS-10 §4) and so does row 0's measured value, so all three
drive FS-00 §3's pipeline whole — PARSE → MODEL → the FS-06 text stage → LAYOUT → the FS-07
back-end `--format` selects → the FS-12 §10 write scope — as `Rendlio.Engine`'s
`WorkbookConversion` composes it and `ConvertCommand` passes it through. The exit code the process
returns is the report's own `result.exitCode` for every one of those runs, which is the property
this fixture exists to hold.

Rows 3 and 4 terminate **before** layout and emit, in the guarded container walk and at the
governor's first checkpoint, so they never reach any of it.

### Why three of the inputs are copies

`clean.xlsx`, `calibri.xlsx` and `charts.xlsx` are **byte-for-byte copies** of workbooks already
committed and already probed, and each carries its source's verdict, hash and Excel build in
`spec/excel-verdicts.json`:

| file | copied from | what this ladder reads off it |
|---|---|---|
| `clean.xlsx` | `spec/fixtures/PARSE/date-1900-serial60/input.xlsx` | it declares **no style part**, so nothing on FS-06 §3's substitution table fires, and every cell in it is a **number or a date**, which FS-03 §8.8's first precondition excludes outright — so a run's `warnings` array is empty and so is its `features` array. Seven numeric cells, one page |
| `calibri.xlsx` | `spec/fixtures/LAY/pagination-basic/input.xlsx` | its styles name **Calibri**, so FS-06 §3 records W5002 at severity `info`. Seven columns over an A4 portrait sheet, two pages |
| `charts.xlsx` | `spec/fixtures/CHT/detect-families/input.xlsx` | **eight ChartML parts** whose union is the whole `F-CHT` registry, and five text cells beside them so the sheet still paginates. Only that fixture's `input.xlsx` is copied — its `dialect.xlsx` and `malformed.xlsx` are refused by design and would give this row a parse fault where it wants a chart |

Copied rather than authored because `XLV021` wants an **observed** verdict and only a probe run
against desktop Excel can write one ([`spec/fixtures/README.md`](../../README.md) §4), which this
repo's automation cannot run. `PNG/cli-pages` and `PARSE/cli-stdin-stdout` sit on the same footing, and
`spec/fuzz-seeds/OoxmlPackage/minimal-workbook.xlsx` beside `PARSE/report-locations-truncate`
before them. One SHA-256 therefore stands for two paths in the ledger, and
`The_inputs_are_the_byte_for_byte_copies_their_ledger_rows_say_they_are` compares each pair so that
regenerating either file reds a named test rather than letting a hash go stale on a file nobody
touched.

**Each copy was measured before it was chosen**, by running `convert` over it and reading the
report: a candidate carrying an entry its row does not want would have had to be authored and
probed instead.

**`clean.xlsx` has been re-selected once, by that same procedure.** It was a copy of
`spec/fixtures/TXT/metrics-default-row-height/input.xlsx`, chosen because that workbook's Normal
style names Carlito directly. FS-03 **OPEN-46** (RE-1039) then gave those bytes an `F-LAY-spill`
`approximated` entry — its three text cells are wider than column A, column A is the last column
FS-03 §4.2's trimming keeps, and §8.10 clips them at an edge that section derived — which is an
entry row 0 does not want: FS-09 §4 reads "any warning **or** any approximated", so the row would
have kept its exit code and lost the property it exists to demonstrate. The replacement was chosen
by converting **every** workbook `spec/excel-verdicts.json` records as `opens` and keeping those
whose report was `[W9001]` with an empty `features` array, no substitution and no missing font: six
of 145 qualified, and this is the one-page, `input.xlsx`-shaped one whose cleanliness is
*structural* rather than current — no style part and no text cell, so neither FS-06 §3's table nor
FS-03 §8's text rules can reach it. Row 0 is the only place the bottom rung of FS-09 §4's ladder is
measured, which is why it was worth a swap rather than a pin edit. `clean.xlsx` came back `[W9001]` and nothing else, `calibri.xlsx` `[W9001, W5002]`
with two `approximated` font entries and no `unsupported` one, `charts.xlsx` with twenty-two
`unsupported` `F-CHT-*` entries and eight W4021 sentences. Those are the values the rows assert.

### Licensing — the rider has landed, and the exit-0 row's blocker is a product event

The FS-15 licensing rider is on the convert path as of RE-675, and its half of this ladder is now
measured rather than forecast:

- **An unlicensed `convert` records `W9001`** (FS-15 §5 step 1, §9 item 7) with severity `warn`
  (§14). FS-09 §4 puts *any* warnings-array entry above `success`, so such a run **can no longer
  exit 0** — FS-15 §12's own words: "watermarked conversions exit 1 at best (never 0) — deliberate,
  so pipelines notice they are unlicensed". Every row in this fixture runs unlicensed, which is
  FS-15 §4 item 5, and it moves none of the other four: `warnings`, `unsupported-content`,
  `invalid-input` and `resource-limit` all rank at or above it.
- **`report.options.licenseMode` echoes `evaluation`** for every run in this fixture (FS-15 §12,
  FS-10 §7.1). Nothing else licence-derived reaches the report — §11 keeps the licensee's identity
  out of it entirely.
- **An invalid explicit `--license` is exit 3 before the input is opened**, with `W9002` and no
  conversion attempted (FS-15 §5 step 9, §12). That row is live and is asserted next door, in
  `tests/Rendlio.Cli.Tests/LicenseCommandTests.cs`, because it is a fact about the licence rather
  than about these bytes.

So the exit-0 row's arithmetic is complete and its remaining distance is one warning. `clean.xlsx`
converts, writes its document, and records exactly `W9001` — no `approximated` feature, no
`unsupported` one, no second warning — which FS-09 §4 resolves to `warnings` / **1**. Subtract
W9001 and the same run is `success` / 0 by that ladder's own last line. Both halves are asserted,
on the spawned binary and on the report object.

**What the literal 0 waits on is a licence this binary trusts, and that is a product event rather
than a code change.** The forward note used to say the fix was one flag — `--license <path>`
pointing at a test-key vector. **It is not, and the reason is FS-15 §3 rule 5.** Every vector under
`spec/fixtures/LIC/` is signed with the test key `test-0000`, which is visible to
`Rendlio.Licensing.Tests` alone and is in no build of `Rendlio.Licensing`; and no licence signed by
a kid in `TrustedKeys.All` exists, because FS-15 §4 records that none has ever been minted. So
`--license spec/fixtures/LIC/valid-professional/input.license` on the real binary is
`unknown-kid` → `Invalid` → **exit 3**, which is the opposite of what that row needs. What closes
it is RE-994: the `2026-01` Key Vault key minting one (FS-15 §17 OPEN-1) or FS-15 §8.2's embedded
community resource (`F-LIC-community-embedded`, M4). Injecting a trust hook into the CLI to close
the gap is not available: §11 admits "no network, no configuration file, no environment override",
and §3 rule 5 names the one assembly the test key may reach.

Even then the row is not free. A **community** licence records `W9007` at severity `info`
(FS-15 §5 step 9, §14, and §8's tier table), and FS-09 §4 does not read severity — so an exit-0
row served by §8.2's embedded community resource would still be exit 1. Only a licence at a paid
tier reaches `success`.

### Why exit 4 uses the clean workbook

`RENDLIO_MAX_MEMORY=1` is one byte, so `ResourceGovernor.CheckMemory` forces its compacting Gen2
collection, re-samples, and throws at **the first checkpoint of the first stage** — before the
input file is opened. The row is therefore load-independent and identical whichever input it names,
which is why it is written as a cap and not as a deadline: a timing-based trigger would be a race
against whatever else the machine is doing, and it flakes under load.

It names `clean.xlsx` because that makes the row assert one thing more: **the same bytes exit 1 with
a document on disk without the cap, and 4 with an empty directory with it.** That is FS-09 §4's
ladder putting `resource-limit` above `warnings` — observed rather than assumed — and it is a
stronger statement than the one this row made while it used `input.xlsx`, where a run that had
already failed for a second reason could not show that the cap aborts a conversion which would
otherwise have succeeded. The deletion claim in particular only means something over an input that
had a document to delete.

`input.xlsx` keeps row 3 and keeps it alone: a cap on those bytes would return 4 for a file that
returns 3 without one, which is the same ordering claim in a weaker place.

## Intent

`input.xlsx` is 75 bytes of ASCII prose. The first eight are `Rendlio `, which is neither ZIP
signature (`50 4B 03 04`, `50 4B 05 06`) nor compound-file magic (`D0 CF 11 E0`), so FS-01 §1.1's
sniff classifies the file as unknown on its first read and the run ends there with **W1001** —
before a single ZIP structure is touched.

It is named `input.xlsx` like every other fixture input: the filename is the input contract, not a
claim about the content (`docs/FEATURE-REGISTRY-TOOLING.md` §6.5). `SEC/not-a-zip` is the same
shape at the engine level; the difference is the subject. That fixture asserts that the **engine**
refuses these bytes with W1001 and writes nothing. This one asserts what a **user** sees:
`rendlio sheets convert` exits 3, says what is wrong and what to do about it (FS-10 §4), and puts
every character of it on stderr (FS-10 §1).

Prose rather than noise, and deliberately: the bytes are their own provenance. There is no
generator to keep in step and no seed to reproduce — `cat` explains the file.

## What this build actually runs

`convert` renders. It resolves FS-10 §2's three destinations
(`-o`, `--report`, `--emit-ir`), then the FS-12 §5 limits, establishes the input's FS-09 §2
identity, and hands `ConversionEngine` the FS-00 §3 pipeline `Rendlio.Engine`'s
`WorkbookConversion` composes. A terminal condition is the run's verdict and the process returns
the report's own `result.exitCode`; so is a clean run's, which is what makes rows 0–2 assertable.
`--report` is written for every run that reached the engine, which FS-12 §10.4 makes unconditional.

**Rows 0–2 drive the FS-06 text path to its end**, §11's subsetting included: each embedded face
is cut down to the union of gids the document draws (§11.1), and that union is accumulated by the
§6 shaper itself as `TextShaper.Usage` rather than carried on FS-03 §13's `LayoutResult`, which
publishes no glyph usage — the resolution **FS-06 OPEN-18** records. A converting row here is
therefore the shortest end-to-end check that the union survives the hand-off from the stage that
shapes to the stage that subsets, with a real document at the end of it; `ShaperGlyphUsageTests` and
`Rendlio.Layout.Tests` pin the two halves where each can fail on its own.

One surface is still refused rather than converted, and it is not a stage: `--recalculate
strict-v1` is milestone M4's, so FS-10 §2 gives it "not available in this build", exit 3, no
document and no report — FS-10 §4's exit-2 row records it as the one stated exception to the
scripting contract that exit ≤ 2 means the document exists.

## Assertions

`tests/Rendlio.Cli.Tests/CliExitCodeLadderTests.cs`. Every row of the table above is driven on the
**built binary**, so the code asserted is the one the operating system saw; the rows below marked
*in process* are the ones whose subject is the report object rather than a stream, and they call
`ConvertCommand.Run` directly.

- The exit-0 row — `clean.xlsx` exits **0** with a complete one-page document, `result.status`
  `success`, an empty `warnings` array, and no `approximated` and no `unsupported` feature entry.
- `The_exit_0_rows_arithmetic_is_the_same_on_the_report_object` — the same claim in process, on the
  `CompatibilityReport` rather than on the JSON the binary wrote, because the two are the objects
  RE-994 will have to move together.
- `The_exit_1_row_returns_1_with_a_document_and_exactly_the_substitution_and_the_watermark` —
  `calibri.xlsx` exits **1** with a complete two-page document, and its `warnings` array is exactly
  W5002 and W9001. W5002 is severity `info` and W9001 `warn`, which is the row's point: FS-09 §4
  says "severity is not an input to this ladder", so the `info` entry would have earned the 1 on
  its own.
- `The_exit_2_row_returns_2_with_a_document_and_every_chart_id_unsupported` — `charts.xlsx` exits
  **2** with a complete document, `result.status` `unsupported-content`, W4021 on stderr, and a
  `features[]` entry at `unsupported` for **every** `F-CHT-*` id — read off the generated registry
  rather than transcribed, so a row added to `spec/features.yaml` arrives here as a failure. W9001
  is in the array too and changes nothing: FS-09 §4 puts `unsupported-content` above `warnings`.
- `The_exit_3_row_returns_3_and_says_what_and_the_remedy` — exit 3, `W1001` on stderr, a remedy
  line.
- `The_exit_4_row_returns_4_under_the_memory_cap` — `clean.xlsx` with `RENDLIO_MAX_MEMORY=1` exits
  4 and names `W8110` and the override flag.
- `The_exit_4_row_leaves_no_output_and_no_partial_file` — neither the output path nor its
  `.rendlio-partial` sibling exists afterwards, and the destination directory is empty. The
  deletion mechanics themselves are pinned by `tests/Rendlio.Engine.Tests/PartialOutputScopeTests`;
  this asserts the observable absence, over an input that would otherwise have written a document.
- `No_row_puts_a_byte_on_standard_output_and_stderr_is_ASCII` — over all five rows. FS-10 §1
  reserves stdout for document bytes under `-o -`, which no row here uses, and a published apphost
  encodes redirected stderr in the console's OEM code page on Windows and UTF-8 on Linux
  (`docs/DEVELOPMENT.md` §6 row 5).
- `The_process_exit_code_is_the_reports_own_result_exitCode` — in process, over every row: the exit
  code, `result.exitCode` and `pages.count` together. Its exit-4 arm reaches the same FS-12 §7 cap
  through `--max-memory 1` rather than through the variable:
  `Environment.SetEnvironmentVariable` is process-wide, xUnit runs this class beside the others in
  its assembly, and a cap written here would hand them exit 4 for an expected 3. The spawned rows
  keep the variable, where a child process is the only thing that sees it.
- `An_accepted_workbook_reaches_the_pipeline_and_takes_the_zero_page_fallback` — in process, over
  `PARSE/workbook-sheets`: a workbook that paginates to nothing takes FS-10 **OPEN-19**'s exit-3
  fallback and still gets a report.
- `The_inputs_are_the_byte_for_byte_copies_their_ledger_rows_say_they_are` and
  `The_ledger_rows_for_the_copies_carry_their_sources_verdict_and_build` — the two halves of the
  copies' bargain, one per copy.
- `The_tables_state_column_says_which_rows_are_live_and_what_row_0_waits_on` — the table above is
  held to exactly one pending row, to that row being row 0, and to its cell naming both RE-994 and
  the value the row is asserted at. A row stops being pending only when someone edits both the
  table and the test, and the *reason* cannot go stale on its own.

## Excel verdicts

Four workbooks, four rows in [`spec/excel-verdicts.json`](../../../excel-verdicts.json), pinned to
the committed bytes by SHA-256:

- `input.xlsx` — **`refuses-by-design`**. The file is not a workbook and is not meant to be one;
  desktop Excel cannot open it, which is the fixture working exactly as designed. Probed 2026-10-27
  and refused with "the file format or file extension is not valid"; the verdict was promoted by
  hand from the probe's `refuses-undeclared` as `tools/fixture-verdicts/README.md` §2 requires —
  only a README declares intent, and this is it.
- `clean.xlsx`, `calibri.xlsx`, `charts.xlsx` — **`opens`**, each carrying its source's verdict,
  hash and Excel build for the reason "Why three of the inputs are copies" gives. No new probe was
  run and none is owed: the bytes are the probed bytes.
