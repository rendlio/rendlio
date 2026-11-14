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
| 3 | two `--deterministic` runs of one workbook produce byte-identical PDFs | FS-07 §8 | **pending** — needs LAYOUT + EMIT |
| 4 | `/ID` is the first 16 bytes of `SHA-256(input ‖ canonicalizedOptionsJson)`, both entries equal | FS-07 §8.2 | **pending** — needs LAYOUT + EMIT |
| 5 | `--emit-ir` writes canonical IR through the one serializer, `IrValidator`-clean, temp-then-rename | FS-08 §6–§8 | **live at the writer**, pending through the CLI |
| 6 | an `--emit-ir` path whose directory is not there is exit 3, before the input is opened | FS-10 §4 | **live** |
| 7 | `--timeout` and `--max-memory` refuse `1.5`, `+3`, `" 3"`, `""` and `0` — exit 3 each, never a clamp | FS-12 §5 | **live** |
| 8 | a flag beats its `RENDLIO_*` variable: `RENDLIO_MAX_MEMORY=1` with `--max-memory 4096` runs | FS-10 §7, FS-12 §5 | **live** |
| 9 | `--report <path>` writes the FS-09 JSON of a run that reached a verdict; `--report -` puts it on stderr | FS-09, FS-10 §2 | **live** |
| 10 | `--report -` together with `--log-json` is refused, exit 3, naming both halves | FS-10 OPEN-11 | **live** |
| 11 | the three presentation flags parse and none of them enters the §7.1 form | FS-10 §7.1 class 3 | **live** |

### Why rows 3 and 4 are pending, and row 5 is half of one

All three want a `DocumentIr` and a PDF, and this build's `convert` path produces neither: a workbook
it accepts is refused with FS-10 §2's "not available in this build" before any document exists, which
is the fact the rows rest on and is measured on the binary (`ConvertPathProbe.ConvertWritesNoDocument`)
rather than read off the source tree. As of the revision that wrote this, both stages exist and
neither is composed: `Rendlio.Layout.LayoutEngine` (FS-03 §6, RE-616) can produce a `DocumentIr` —
FS-03 §12's layer 1 and the body clip per page — and `src/Rendlio.Render.Pdf/PdfSharpEmitter.cs`
(FS-07 §8, RE-689) implements FS-07 §1's `IPdfEmitter` behind the `IrPlayback` driver that walks a
`DocumentIr` into it, while nothing under `src/Rendlio.Cli` or `src/Rendlio.Engine` composes either.
Asserting byte-identity today would mean stubbing that composition, and the bytes compared would
then be a property of the stub rather than of FS-07 §8. **Row 4's
`SHA-256(input ‖ canonicalizedOptionsJson)` half is still nobody's here**: FS-07 §8.2 hands the
emitter the finished 16 bytes and puts the digest on its caller, so that half arrives with the
convert path and not with the emitter.

Row 5 splits because only half of it depends on that. *Writing* canonical IR to a path is
`OutputProtocol.WriteIrFile` and is asserted directly, against a hand-built `DocumentIr` — the
canonical serializer is `Rendlio.Ir`'s and FS-08 §6 admits no second one, `IrValidator` runs before
the write so an invalid display list leaves no file, and the write is temp-then-rename like every
other output (FS-12 §10.4). What is pending is only the *call site*: the convert path has no display
list to hand it. Its destination is still validated up front (row 6), because a path that was never
going to work is wrong whatever the input turns out to be.

Rows 1, 2 and 6–11 need none of that. Rows 1 and 2 are about the options a run resolved, which is
settled before a single byte of the input is read; rows 6, 7, 10 and 11 are refusals or parses of
argv; and rows 8 and 9 turn on a run that ends in a *terminal condition*, which this input produces.

## Intent

78 bytes of ASCII prose. The first eight are `Rendlio `, which is neither ZIP signature
(`50 4B 03 04`, `50 4B 05 06`) nor compound-file magic (`D0 CF 11 E0`), so FS-01 §1.1's sniff
classifies the file as unknown on its first read and the run ends there with **W1001** — before a
single ZIP structure is touched.

**A non-workbook is the right input for this fixture, not a concession.** Rows 8 and 9 both need a
run that reaches a verdict of its own, and in this build only a terminal condition produces one: an
input the engine *accepts* is refused afterwards with FS-10 §2's "not available in this build",
which writes no document and therefore no report (FS-10 §4's scripting contract is that exit ≤ 2
means the document exists). So a valid workbook would leave row 9 with nothing to write and row 8
comparing two refusals that differ in nothing. These bytes give row 8 exit **4** with the cap in
force and exit **3** with the flag overriding it — the precedence observed rather than assumed —
and row 9 a real FS-09 report to write.

It is named `input.xlsx` like every other fixture input: the filename is the input contract, not a
claim about the content (`docs/FEATURE-REGISTRY-TOOLING.md` §6.5).

Prose rather than noise, and deliberately: the bytes are their own provenance. There is no
generator to keep in step and no seed to reproduce — `cat` explains the file. The bytes differ from
`PARSE/cli-exitcodes-ladder`'s only in naming this fixture instead of that one; they are a separate
file rather than a shared one because `tools/fixture-verdicts` pins one ledger row per committed
path, and a sentence that named the wrong fixture would be the one part of a fixture nobody
re-reads.

## What this build actually runs

`convert` does not render. It resolves the FS-12 §5 limits — defaults, then the `RENDLIO_*`
variables, then `--max-memory` and `--timeout` over them — establishes the input's FS-09 §2
identity, and runs the FS-12 §10 output protocol over an **input-acceptance** body: the guarded
container walk plus the workbook part. A terminal condition is the run's verdict, the process
returns the report's own `result.exitCode`, and `--report` writes that report. An input the engine
accepts still produces no document, so the invocation is then refused with "not available in this
build" (exit 3) and **no report is emitted** — see `ConvertCommand.Publish`, which carries the rule
and FS-10 §4's reason for it.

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

Row 5's live half — the IR writer, in `tests/Rendlio.Engine.Tests/OutputProtocolIrFileTests.cs`:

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
- `A_usable_emit_ir_path_is_accepted_and_writes_nothing_in_this_build` — the other half, without
  which an up-front check that refused *every* path would look identical.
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
- `A_run_this_build_refuses_after_accepting_the_input_writes_no_report` — the test that pins
  `ConvertCommand.Publish`'s central rule.
- `A_refusal_that_swallows_a_requested_report_says_so_on_stderr` — and the clause is absent when no
  destination was asked for.
- `A_report_the_run_cannot_write_is_exit_3_and_names_the_path` — the destination that passes the
  up-front check and fails at write time, which is the only way into the FS-10 §4 exit-3 branch the
  other rows reach past.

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
- `The_pending_rows_are_exactly_the_ones_this_build_cannot_write` — the row table above is held
  against the binary's own `convert` path, so a row stops being "pending" only when someone edits both.
- `The_assertions_this_readme_names_are_all_real_test_methods` — this section, held against the
  tree.

## Excel verdict

`refuses-by-design`. The file is not a workbook and is not meant to be one; desktop Excel cannot
open it, which is the fixture working exactly as designed. Recorded in `spec/excel-verdicts.json`
against the bytes' SHA-256, promoted by hand from the probe's `refuses-undeclared` as
`tools/fixture-verdicts/README.md` §2 requires — only a README declares intent, and this is it.
