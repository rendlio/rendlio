# PARSE/cli-deterministic

**Exercises:** the FS-10 §2 rows that decide how a run reproduces, what it is allowed to spend,
and what it writes besides the document — `--deterministic` (ENG-33, FS-07 §8), `--timeout` and
`--max-memory` (FS-12 §5), `--report` (FS-09), `--emit-ir` (FS-08 §8), and the three presentation
flags `--quiet` / `--verbose` / `--log-json`. The other two thirds of the §2 table are
`PARSE/cli-exitcodes-ladder`'s subject (the exit codes themselves) and `PNG/cli-pages`' (format and
selection).

**Registered under:** `F-PARSE-cli-convert` (FS-10 — "convert command end-to-end") and
`F-PDF-ir-emit` (FS-08 — "canonical IR emission (`--emit-ir`)").

**Area, not `CLI/`:** FS-10's Fixtures table names this fixture `CLI/deterministic`, but FS-00 §7
fixes thirteen registry areas and `gen-features validate` rejects any other directory under
`spec/fixtures/` (REG013). `CLI` is not one of them, so the mapping FS-10's Fixtures table records
applies — `CLI/<name>` → `<AREA>/cli-<name>`, under the area of the feature that registers it. The
precedent is FS-09 OPEN-4's, whose own `REPORT/` rows became `PARSE/report-*`.

## The rows

| # | asserts | FS | state |
|---|---|---|---|
| 1 | `--deterministic` reaches the run's own options, so the FS-10 §7.1 echo says `"deterministic":true` | FS-10 §7.1 | **live** |
| 2 | the byte string FS-07 §8.2 hashes and the report's `options` block are the *same value* | FS-10 §7.1 | **live** |
| 3 | two `--deterministic` runs of one workbook produce byte-identical PDFs | FS-07 §8 | **live** |
| 4 | `/ID` is the first 16 bytes of `SHA-256(input ‖ canonicalizedOptionsJson)`, both entries equal | FS-07 §8.2 | **live** |
| 5 | `--emit-ir` writes canonical IR through the one serializer, `IrValidator`-clean, temp-then-rename | FS-08 §6–§8 | **live**, at the writer and through the CLI |
| 6 | an `--emit-ir` path whose directory is not there is exit 3, before the input is opened | FS-10 §4 | **live** |
| 7 | `--timeout` and `--max-memory` refuse `1.5`, `+3`, `" 3"`, `""` and `0` — exit 3 each, never a clamp | FS-12 §5 | **live** |
| 8 | a flag beats its `RENDLIO_*` variable: `RENDLIO_MAX_MEMORY=1` with `--max-memory 4096` runs | FS-10 §7, FS-12 §5 | **live** |
| 9 | `--report <path>` writes the FS-09 JSON of a run that reached a verdict; `--report -` puts it on stderr | FS-09, FS-10 §2 | **live** |
| 10 | `--report -` together with `--log-json` is refused, exit 3, naming both halves | FS-10 OPEN-11 | **live** |
| 11 | the three presentation flags parse and none of them enters the §7.1 form | FS-10 §7.1 class 3 | **live** |

### Rows 3, 4 and 5, and the workbook they run over

All three want a `DocumentIr` and a PDF, and until RE-992 this build's `convert` produced neither.
It produces both now: `ConvertCommand` hands `ConversionEngine` the pipeline `Rendlio.Engine`'s
`WorkbookConversion` composes — PARSE → MODEL → the FS-06 text stage → LAYOUT → FS-06 §11's
subsetting → FS-07 §1's emitter → FS-12 §10's write scope — so a command line reaches FS-07 §8's
guarantee rather than an emitter fixture reaching it on a hand-authored display list.

**They run over another fixture's workbook, and this one's `input.xlsx` is not a workbook at all.**
That is deliberate on both sides. Rows 8 and 9 need a run that reaches a *terminal condition* — row
8 so the FS-12 §5 precedence is observed as two different exit codes, row 9 so `--report` has a
verdict to write — and these 78 bytes of prose give it: exit **4** with the cap in force and exit
**3** with the flag overriding it. A workbook that renders would leave row 8 comparing two
successful runs that differ in nothing. Rows 3–5 need the opposite, so they read
[`spec/fixtures/PDF/workbook-to-pdf/input.xlsx`](../../PDF/workbook-to-pdf/) — the fixture whose
whole subject is that a workbook reaches the emitter. Cross-fixture reads are this suite's norm:
`PNG/cli-pages` and `PARSE/cli-stdin-stdout` both borrow bytes rather than copying them, because a
second copy owes `spec/excel-verdicts.json` a second row for a verdict already recorded.

**Row 4's `SHA-256(input ‖ canonicalizedOptionsJson)` half is this front's**, and always was:
FS-07 §8.2 hands the emitter the finished 16 bytes and puts the digest on its caller, so that half
arrived with the convert path rather than with the emitter. The test recomputes it from the two
operands rather than reading it back off the run, so a build that hashed the wrong thing fails
where a build that hashed nothing would too.

Row 5 splits no longer, but its two halves are still asserted in two places, and that is not
duplication. *Writing* canonical IR to a path is `OutputProtocol.WriteIrFile` and is asserted
directly against a hand-built `DocumentIr` — the canonical serializer is `Rendlio.Ir`'s and FS-08 §6
admits no second one, `IrValidator` runs before the write so an invalid display list leaves no file,
and the write is temp-then-rename like every other output (FS-12 §10.4). What the CLI row adds is
the *call site*: that a `--emit-ir` path on a real command line receives the display list the run
emitted, beside the document and promoted with it.

Rows 1, 2 and 6–11 need none of that. Rows 1 and 2 are about the options a run resolved, which is
settled before a single byte of the input is read; rows 6, 7, 10 and 11 are refusals or parses of
argv; and rows 8 and 9 turn on the terminal condition this fixture's own input produces.

## Intent

78 bytes of ASCII prose. The first eight are `Rendlio `, which is neither ZIP signature
(`50 4B 03 04`, `50 4B 05 06`) nor compound-file magic (`D0 CF 11 E0`), so FS-01 §1.1's sniff
classifies the file as unknown on its first read and the run ends there with **W1001** — before a
single ZIP structure is touched.

**A non-workbook is the right input for this fixture, not a concession.** Rows 8 and 9 both need a
run that reaches a *terminal condition*: row 8 so FS-12 §5's precedence shows up as two different
exit codes, and row 9 so the report it writes is one a reader can tell from the run beside it. A
workbook that renders gives neither — both arms would succeed, and row 8 would be comparing two
runs that differ in nothing observable. These bytes give row 8 exit **4** with the cap in force and
exit **3** with the flag overriding it, and row 9 a report whose `result` says which.

Rows 3, 4 and 5 need a workbook that renders and read one from `PDF/workbook-to-pdf` rather than
turning this input into one; the section above says why.

It is named `input.xlsx` like every other fixture input: the filename is the input contract, not a
claim about the content (`docs/FEATURE-REGISTRY-TOOLING.md` §6.5).

Prose rather than noise, and deliberately: the bytes are their own provenance. There is no
generator to keep in step and no seed to reproduce — `cat` explains the file. The bytes differ from
`PARSE/cli-exitcodes-ladder`'s only in naming this fixture instead of that one; they are a separate
file rather than a shared one because `tools/fixture-verdicts` pins one ledger row per committed
path, and a sentence that named the wrong fixture would be the one part of a fixture nobody
re-reads.

## What this build actually runs

`convert` renders. It resolves FS-10 §2's three destinations — `-o`, `--report`, `--emit-ir`, each
refused before the input is opened when it names somewhere this run cannot write — then the FS-12
§5 limits (defaults, then the `RENDLIO_*` variables, then `--max-memory` and `--timeout` over
them), establishes the input's FS-09 §2 identity, and hands `ConversionEngine` the FS-00 §3 pipeline
`Rendlio.Engine`'s `WorkbookConversion` composes. The process returns the report's own
`result.exitCode` whatever the run came to, and `--report` writes that report for **every** run that
reached the engine — FS-12 §10.4 makes it unconditional, and `ConvertCommand.Publish` no longer
suppresses anything.

One surface is still refused before a run begins, and it is a value rather than a command:
`--recalculate strict-v1` is milestone M4's, so FS-10 §2 gives it "not available in this build",
exit 3, no document and no report. That is the branch `A_refusal_that_swallows_a_requested_report_says_so_on_stderr`
now drives.

## Assertions

In `tests/Rendlio.Cli.Tests/ConvertDeterminismLimitsTests.cs`, except where the engine suite is
named. **Every method name below is checked to exist** by
`The_assertions_this_readme_names_are_all_real_test_methods` — a list of names is only useful if a
reader grepping one finds it, and a wrong name here is a silent zero rather than a failure.

Row 1 — `--deterministic` reaches the run's own options:

- `Deterministic_reaches_the_options_echo`
- `Without_the_flag_the_echo_says_so_rather_than_omitting_the_key` — the key is present and `false`,
  not absent, which is FS-10 §7.1's fixed key set.

Row 2 — the echo and the hashed operand are one value:

- `The_report_options_block_and_the_hashed_operand_are_one_value` — the report's own `options` block
  re-rendered through the byte form, so §7.1's "same value" claim is measured rather than assumed.

Row 3 — two `--deterministic` runs of one workbook:

- `Two_deterministic_runs_of_one_workbook_are_byte_identical`

Row 4 — the document id:

- `The_document_id_is_the_digest_of_the_input_and_the_canonical_options` — the `/ID` read off the
  produced file and compared against the digest recomputed from the two operands, both entries.

Row 5's writer half — in `tests/Rendlio.Engine.Tests/OutputProtocolIrFileTests.cs`:

- `The_bytes_written_are_the_canonical_serializer_s_own`
- `The_file_is_utf8_without_a_bom_and_ends_in_one_newline`
- `Two_writes_of_one_document_are_byte_identical`
- `A_document_that_fails_FS08_section_7_is_refused_and_leaves_no_file`
- `The_write_is_temp_then_rename_and_leaves_no_partial_behind`
- `An_existing_file_at_the_destination_is_replaced`
- `A_null_document_is_refused`
- `A_null_path_is_refused`
- `A_path_the_output_protocol_cannot_use_is_an_argument_error` — empty, whitespace, and a
  destination that already carries FS-12 §10.1's temp suffix and would therefore name its own temp
  file.
- `The_file_is_byte_identical_under_any_current_culture` — on the bytes the file has, which is the
  half the serializer's own culture suite cannot see.
- `A_temp_path_the_protocol_cannot_create_fails_as_a_write_and_leaves_no_document`

Row 6 — `--emit-ir`'s destination:

- `An_unusable_emit_ir_path_is_refused_before_the_input_is_opened`
- `An_emit_ir_path_that_is_a_directory_is_refused`
- `A_usable_emit_ir_path_writes_the_canonical_IR_beside_the_document` — row 5's CLI half, and the
  other half of the destination row, without which an up-front check that refused *every* path
  would look identical.
- `The_emit_ir_stream_token_names_a_file_and_not_a_second_stderr` — FS-10 §2 gives this row "path"
  where `--report`'s says "path or `-`", so `-` is a file name here; the writer is driven through
  `IrDestination.Write` to prove it.
- `An_ir_write_failure_is_the_two_types_a_destination_can_raise` — and an FS-08 §7 finding is not
  one of them: that is an engine bug, exit 5, and reporting it as a bad path would hide it.
- `A_run_that_asked_for_no_ir_writes_none_and_a_null_destination_is_refused`

Row 7 — an unparseable limit value:

- `An_unparseable_limit_value_is_refused_and_never_clamped` — one theory row per spelling FS-12 §5's
  parseable rule excludes, for both flags, asserting the refusal names the value and that the run
  did not proceed under a default.
- `A_timeout_above_the_watchdogs_ceiling_is_refused_rather_than_truncated`

Row 8 — a flag beats its variable, one test per arm:

- `The_environment_variable_alone_caps_the_run` — exit 4, `W8110`.
- `A_flag_beats_its_environment_variable` — the same variable plus the flag, exit 3, `W1001` and no
  `W8110`.
- `The_limits_the_flags_resolved_are_the_ones_the_echo_carries` — the same precedence read off the
  FS-10 §7.1 echo as a value rather than inferred from two exit codes, and with it the MB→bytes
  conversion the memory row crosses (`RENDLIO_MAX_MEMORY` counts bytes, `--max-memory` megabytes).
- `The_timeout_variable_alone_reaches_the_echo` — the control arm for the row above, and the reason
  it is a precedence assertion rather than "the flag is read at all".

Row 9 — `--report`:

- `A_terminal_run_writes_its_report_where_report_asked`
- `A_report_stream_token_puts_the_json_on_stderr_and_writes_no_file`
- `An_unusable_report_path_is_refused_before_the_input_is_opened`
- `A_run_that_writes_a_document_writes_its_report_too` — the report of a completed conversion,
  whose `result.exitCode` is the code the process returned and whose `pages.count` describes a file
  that is there.
- `A_refusal_that_swallows_a_requested_report_says_so_on_stderr` — and the clause is absent when no
  destination was asked for.
- `A_report_the_run_cannot_write_is_exit_3_and_names_the_path` — the destination that passes the
  up-front check and fails at write time, which is the only way into the FS-10 §4 exit-3 branch the
  other rows reach past. Over this fixture's own input, so the run wrote no document either.
- `A_report_that_fails_after_the_document_says_the_document_is_there` — the same failure over a
  workbook that renders, which is FS-10 **OPEN-23**: FS-12 §10.4 emits the report *after* the §10
  commit, so a completed conversion can lose its report and keep its document, and the remedy has to
  say so rather than "no document was written". The pair is the point — the arm is chosen from the
  report's own verdict, so both have to be driven.

Row 10 — FS-10 OPEN-11:

- `A_report_stream_and_log_json_together_are_refused`
- `A_report_path_with_log_json_is_untouched_by_that_refusal`
- `A_repeated_report_row_is_refused_with_log_json_wherever_the_stream_sits` — the stated cost of
  reading every occurrence where the destination is resolved from the last one, pinned in both
  argument orders.

Row 11 — the presentation flags:

- `Each_presentation_flag_parses_and_leaves_the_canonical_form_alone`
- `The_presentation_flags_are_read_as_typed`

Holding this file against the tree:

- `Every_option_this_front_names_is_a_row_of_the_FS10_section_2_table`
- `The_assertions_this_readme_names_are_all_real_test_methods` — this section, held against the
  tree.

## Excel verdict

`refuses-by-design`. The file is not a workbook and is not meant to be one; desktop Excel cannot
open it, which is the fixture working exactly as designed. Recorded in `spec/excel-verdicts.json`
against the bytes' SHA-256, promoted by hand from the probe's `refuses-undeclared` as
`tools/fixture-verdicts/README.md` §2 requires — only a README declares intent, and this is it.
