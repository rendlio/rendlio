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
| 0 | `success` | clean workbook, styles requesting Carlito directly | none | **pending** — needs LAYOUT + EMIT |
| 1 | `warnings` | workbook requesting Calibri | W5002 metric substitution | **pending** — needs LAYOUT + EMIT |
| 2 | `unsupported-content` | workbook containing a chart | charts are M1S: detected → `unsupported` | **pending** — needs LAYOUT + EMIT |
| 3 | `invalid-input` | `input.xlsx` | not a workbook (W1001) | **live** |
| 4 | `resource-limit` | `input.xlsx` | `RENDLIO_MAX_MEMORY=1` | **live** |

### Why three rows are pending

Rows 0, 1 and 2 all end "output written" (FS-10 §4), and this tree has nothing that writes one:
`src/Rendlio.Layout` publishes `ILayoutEngine` with **no implementation**, and
`src/Rendlio.Render.Pdf` publishes FS-07 §1's `IPdfEmitter` and the `IrPlayback` driver that walks a
`DocumentIr` into it — also with **no implementation** of the seam. Asserting them today would mean
stubbing an emitter, which is the one thing a ladder fixture must not do — the code the row returns
would then be a property of the stub. They arrive with the fronts that make them true, together with their
inputs and those inputs' `spec/excel-verdicts.json` rows.

Rows 3 and 4 terminate **before** layout and emit, in the guarded container walk and at the
governor's first checkpoint, so they are true of the engine that exists.

**Forward note.** When the FS-15 licensing rider lands, an unlicensed `convert` gains `W9001`
(severity `warn`) and can no longer exit 0 — FS-09 §4 puts *any* warnings-array entry at exit 1,
whatever its severity. The exit-0 row must then pass a valid test-key licence. It is structured so
that is one flag: `--license <path>` on that row's command line and nothing else moves.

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

`convert` does not render in this build. It resolves the FS-12 §5 limits, establishes the input's
FS-09 §2 identity, and runs the FS-12 §10 output protocol over an **input-acceptance** body — the
guarded container walk plus the workbook part. A terminal condition is the run's verdict and the
process returns the report's own `result.exitCode`. An input the engine *accepts* still produces no
document, so the invocation is then refused with FS-10 §2's "not available in this build" (exit 3)
and **no report is emitted**: a report claiming `success` for a run that wrote nothing would break
FS-10 §4's scripting contract, which is that exit ≤ 2 means the document exists.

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
- `The_pending_rows_are_exactly_the_ones_this_build_cannot_write` — the table above is held against
  the tree, so a row stops being "pending" only when someone edits both.

## Excel verdict

`refuses-by-design`. The file is not a workbook and is not meant to be one; desktop Excel cannot
open it, which is the fixture working exactly as designed. Recorded in `spec/excel-verdicts.json`
against the bytes' SHA-256, promoted by hand from the probe's `refuses-undeclared` as
`tools/fixture-verdicts/README.md` §2 requires — only a README declares intent, and this is it.
