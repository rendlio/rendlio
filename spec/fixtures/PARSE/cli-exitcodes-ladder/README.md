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
| 0 | `success` | clean workbook, styles requesting Carlito directly, **plus a licence this build trusts** | none | **pending** — needs its workbook (RE-993) and a licence (RE-994; see "Licensing" below) |
| 1 | `warnings` | workbook requesting Calibri | W5002 metric substitution | **pending** — needs its workbook (RE-993) |
| 2 | `unsupported-content` | workbook containing a chart | charts are M1S: detected → `unsupported` | **pending** — needs its workbook (RE-993) |
| 3 | `invalid-input` | `input.xlsx` | not a workbook (W1001) | **live** |
| 4 | `resource-limit` | `input.xlsx` | `RENDLIO_MAX_MEMORY=1` | **live** |

### Why three rows are pending

Rows 0, 1 and 2 all end "output written" (FS-10 §4), and each needs **a workbook of its own**: a
clean one whose styles request Carlito alone, one requesting Calibri so W5002 fires, and one
carrying a chart so FS-01 §4.9's `unsupported` verdict does. That is the whole of what they wait
on, and it is **RE-993**'s: three byte-for-byte copies of already-probed fixtures, so no Excel
probe is needed, plus their `spec/excel-verdicts.json` rows. Row 0 waits on a second thing that is
a product event rather than a code change — see "Licensing" below.

**The composition they used to wait on exists.** `rendlio sheets convert <workbook> -o out.pdf`
drives FS-00 §3's pipeline whole — PARSE → MODEL → the FS-06 text stage → LAYOUT → the FS-07
back-end `--format` selects → the FS-12 §10 write scope — as `Rendlio.Engine`'s
`WorkbookConversion` composes it (RE-989 for `pdf`, RE-990 for `png`, RE-991 for `pdfa`) and
`ConvertCommand` passes it through (RE-992). The exit code the process returns is the report's own
`result.exitCode` for every one of those runs, which is the property this fixture exists to hold.
`CliExitCodeLadderTests.An_accepted_workbook_reaches_the_pipeline_and_takes_the_zero_page_fallback`
is the live row that drives it: `PARSE/workbook-sheets` is accepted, laid out, and paginates to
nothing, so FS-10 **OPEN-19**'s documented fallback answers with exit 3 and a report — which is a
statement about the whole composition and needs neither a new workbook nor a licence.

The last piece of that composition to arrive was the one no seam carried: FS-06 §11.1 subsets each
face "over the union of gids used in the whole document", the stage that shapes is LAYOUT, and
FS-03 §13's published `LayoutResult` has no glyph usage on it — nor was one reconstructible
afterwards, `IrGlyph` carrying a gid and its advances but no cluster string. **FS-06 OPEN-18**
records the resolution and RE-986 landed it: the union is accumulated by the §6 shaper itself, as
`TextShaper.Usage`, and the host that owns the shaper reads it after LAYOUT and hands it to
`FontSubsetter`. FS-03 §13's seam is unchanged.

Rows 3 and 4 terminate **before** layout and emit, in the guarded container walk and at the
governor's first checkpoint, so they were never waiting on any of it.

### Licensing — the rider has landed, and the exit-0 row has a second blocker

The FS-15 licensing rider is on the convert path as of RE-675, and its half of this ladder is now
measured rather than forecast:

- **An unlicensed `convert` records `W9001`** (FS-15 §5 step 1, §9 item 7) with severity `warn`
  (§14). FS-09 §4 puts *any* warnings-array entry above `success`, so such a run **can no longer
  exit 0** — FS-15 §12's own words: "watermarked conversions exit 1 at best (never 0) — deliberate,
  so pipelines notice they are unlicensed". Live today on both rows below, in the report object
  (`An_unlicensed_run_carries_W9001_with_severity_warn_and_echoes_evaluation`), and it does not
  move either live row's code: `invalid-input` and `resource-limit` both outrank `warnings`.
- **`report.options.licenseMode` echoes `evaluation`** for every run in this fixture (FS-15 §12,
  FS-10 §7.1). Nothing else licence-derived reaches the report — §11 keeps the licensee's identity
  out of it entirely.
- **An invalid explicit `--license` is exit 3 before the input is opened**, with `W9002` and no
  conversion attempted (FS-15 §5 step 9, §12). That row is live and is asserted next door, in
  `tests/Rendlio.Cli.Tests/LicenseCommandTests.cs`, because it is a fact about the licence rather
  than about these bytes.

The exit-0 row's forward note used to say the fix was one flag — `--license <path>` pointing at a
test-key vector. **It is not, and the reason is FS-15 §3 rule 5.** Every vector under
`spec/fixtures/LIC/` is signed with the test key `test-0000`, which is visible to
`Rendlio.Licensing.Tests` alone and is in no build of `Rendlio.Licensing`; and no licence signed by
a kid in `TrustedKeys.All` exists, because FS-15 §4 records that none has ever been minted. So
`--license spec/fixtures/LIC/valid-professional/input.license` on the real binary is
`unknown-kid` → `Invalid` → **exit 3**, which is the opposite of what that row needs. The row
therefore waits on two things rather than one, and the second is a product event, not a code
change: its clean workbook (RE-993), **and** a licence this binary trusts (RE-994) — the `2026-01`
Key Vault key minting
one (FS-15 §17 OPEN-1) or FS-15 §8.2's embedded community resource (`F-LIC-community-embedded`,
M4). Injecting a trust hook into the CLI to close the gap is not available: §11 admits "no network,
no configuration file, no environment override", and §3 rule 5 names the one assembly the test key
may reach.

### Why exit 4 uses this same input rather than a workbook

`RENDLIO_MAX_MEMORY=1` is one byte, so `ResourceGovernor.CheckMemory` forces its compacting Gen2
collection, re-samples, and throws at **the first checkpoint of the first stage** — before the
input file is opened. The row is therefore load-independent and identical whichever input it names,
which is why it is written as a cap and not as a deadline: a timing-based trigger would be a race
against whatever else the machine is doing, and it flakes under load.

Naming this input rather than a clean workbook makes the row assert one thing more: the same bytes
exit **3** without the cap and **4** with it, which is FS-09 §4's ladder putting `resource-limit`
above `invalid-input` — observed rather than assumed. When the exit-0 row lands, moving row 4 onto
the clean workbook is a one-line change and the assertions are unchanged.

## Intent

75 bytes of ASCII prose. The first eight are `Rendlio `, which is neither ZIP signature
(`50 4B 03 04`, `50 4B 05 06`) nor compound-file magic (`D0 CF 11 E0`), so FS-01 §1.1's sniff
classifies the file as unknown on its first read and the run ends there with **W1001** — before a
single ZIP structure is touched.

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
the report's own `result.exitCode`; so is a clean run's, which is what makes rows 0–2 assertable
the moment they have their workbooks. `--report` is written for every run that reached the engine,
which FS-12 §10.4 makes unconditional.

One surface is still refused rather than converted, and it is not a stage: `--recalculate
strict-v1` is milestone M4's, so FS-10 §2 gives it "not available in this build", exit 3, no
document and no report — FS-10 §4's exit-2 row records it as the one stated exception to the
scripting contract that exit ≤ 2 means the document exists.

The licence comes first because FS-15 §12 gives an invalid explicit one "exit 3 …, no conversion
attempted" — so it is resolved before the input file is opened, and the rows below therefore reach
W1001 and W8110 only when the licence did not refuse. Both rows run unlicensed, which is FS-15 §4
item 5.

## Assertions

`tests/Rendlio.Cli.Tests/CliExitCodeLadderTests.cs` — every row below spawns the built binary, so
the code asserted is the one the operating system saw:

- `The_exit_3_row_returns_3_and_says_what_and_the_remedy` — exit 3, `W1001` on stderr, a remedy
  line, and nothing on stdout.
- `The_exit_4_row_returns_4_under_the_memory_cap` — the same input with `RENDLIO_MAX_MEMORY=1`
  exits 4 and names `W8110`.
- `The_exit_4_row_leaves_no_output_and_no_partial_file` — neither the output path nor its
  `.rendlio-partial` sibling exists afterwards. The deletion mechanics themselves are pinned by
  `tests/Rendlio.Engine.Tests/PartialOutputScopeTests`; this asserts the observable absence.
- `The_process_exit_code_is_the_reports_own_result_exitCode` — in process, for both live rows. Its
  exit-4 arm reaches the same FS-12 §7 cap through `--max-memory 1` rather than through the
  variable: `Environment.SetEnvironmentVariable` is process-wide, xUnit runs this class beside the
  others in its assembly, and a cap written here would hand them exit 4 for an expected 3. The
  spawned rows keep the variable, where a child process is the only thing that sees it.
  This is the live half of the exit-0 row's second blocker: the warning that makes an unlicensed
  clean convert exit 1 rather than 0 exists and is recorded, and only the clean run is missing.
- `An_accepted_workbook_reaches_the_pipeline_and_takes_the_zero_page_fallback` — in process, over
  `PARSE/workbook-sheets`: the run reaches the end of FS-00 §3's pipeline, gets a report, and takes
  FS-10 OPEN-19's exit-3 fallback because that workbook paginates to nothing. It is the live row
  that says the composition rows 0–2 used to wait on is here.
- `The_pending_rows_wait_on_their_three_workbooks_and_not_on_the_composition` — the table above is
  held to three pending rows and to naming RE-993, so a row stops being "pending" only when someone
  edits both, and the *reason* cannot go stale on its own.

## Excel verdict

`refuses-by-design`. The file is not a workbook and is not meant to be one; desktop Excel cannot
open it, which is the fixture working exactly as designed. Recorded in `spec/excel-verdicts.json`
against the bytes' SHA-256, promoted by hand from the probe's `refuses-undeclared` as
`tools/fixture-verdicts/README.md` §2 requires — only a README declares intent, and this is it.
