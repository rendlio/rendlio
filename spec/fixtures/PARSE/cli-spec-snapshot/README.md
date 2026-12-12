# PARSE/cli-spec-snapshot

**Exercises:** FS-10 §8 — the machine-readable CLI spec. The build emits `cli-spec.json` beside the
`rendlio` binary, rendered from the same option table the parser reads (`CliGrammar`, through
`CliSpec`), and this directory holds the committed snapshot of that rendering. The two are compared
byte for byte, so an accidental change to a flag, a default, a help line or an exit-code meaning
fails the build, and a deliberate one arrives as a reviewed diff of this file. What the comparison
operationalizes is FS-10 §9: "From first public release: flags are never repurposed; removals go
through one minor version of deprecation warnings; exit-code meanings never change; report/IR schema
versioning per FS-09/FS-08."

**Registered under:** `F-PARSE-cli-convert` (FS-10 — "convert command end-to-end"). The snapshot pins
the whole M1 surface, which is why it is the last CLI fixture to land (RE-684): every earlier row of
FS-10 §2 and §3 had to exist before a file could pin all of them at once.

**Area, not `CLI/`:** FS-10's Fixtures table names this fixture `CLI/spec-snapshot`. `CLI` is not
one of the thirteen registry areas FS-00 §7 fixes, so the mapping that table records applies —
`CLI/<name>` → `<AREA>/cli-<name>`, under the area of the feature that registers it.

**No workbook, on purpose.** The fixture's input is the grammar the binary was built from, and its
expectation is the file the build emits — so `cli-spec.json` fills the slot `input.xlsx` holds in a
workbook fixture, and it is a golden the way an `IR/` fixture's `expected.ir.json` is.
`gen-features validate` knows this one directory by name (`docs/FEATURE-REGISTRY-TOOLING.md` §6.5,
§13); a `cli-spec.json` anywhere else completes nothing. There is no Excel verdict, because nothing
here is a workbook and no cell is rendered.

## The file

`cli-spec.json` is one JSON object, written in the key order ops FS-17 §8.2 — the docs site's
contract for this file — declares normative:

| key | what it carries | where it comes from |
|---|---|---|
| `schemaVersion`, `binary`, `family`, `version` | the head FS-10 §8 fixes: schema `1`, the executable's name `rendlio`, the family block `{"product": "sheets", "commandPrefix": "rendlio sheets"}`, and this build's semver | FS-10 §8's fenced block, byte for byte; the version is `RendlioBuild.Version` |
| `globalOptions` | empty | FS-10 §1 gives no option that every command accepts; `rendlio --version` is valid without the product segment and nowhere else, and is rendered as the `version` command's example |
| `environmentVariables` | every variable FS-10 §7 names, in §7's order, with one ASCII line each | `CliEnvironment.Names` and `CliEnvironment.Describe`; the FS-12 §5 rows are described from the limits registry itself, naming the limit as §5's table prints it and the code its breach raises |
| `exitCodes` | the six codes of FS-10 §4, ascending, each with the Meaning cell verbatim | `ReportStatus` through the FS-09 §4 ladder; the meanings are the table's, not a paraphrase |
| `commands` | FS-10 §1's five, in §1's order, each with `arguments`, `options` and `examples` | `CliGrammar.CommandTable` and the option table each command accepts |

Every option row carries the same nine fields — `long`, `short`, `valueHint`, `envVar`, `default`,
`required`, `repeatable`, `milestone`, `description` — and a value not in force is an explicit
`null`, never an omitted key, so two rows are diffable and a consumer never has to distinguish absent
from unset. The `examples` under `convert` are FS-10 §2's "documented verbatim in quickstart" block,
in order; every other command's are the invocations FS-10 §3 spells for it, and `diagnose` has none
because §3 spells only its grammar.

Three rows are worth knowing about before reading a diff of this file:

- `--max-memory` renders `"default": null`. FS-10 §2's cell prints `1024` MB and FS-12 §5, the
  single source of truth for every limit, gives the row `unset (no cap)`, which is what the engine
  applies. FS-10 OPEN-3 carries the dispute; the spec says what a run does, not what the outlier
  cell prints, and when OPEN-3 is settled the other way the row and its test move together.
- `--title` is the row FS-10 §2 gained last (RE-666), with no declared default: its default is the
  input file name's stem (FS-07 §9), which is not a value a usage line can print.
- `fonts list` carries `--use-system-fonts` beside `--fonts-dir`. FS-10 §3's line names only the
  latter, and FS-10 OPEN-7 records why the former is there: without it §3's own `system` source is a
  word the command could never produce.

## Regenerating it

```
dotnet run --project tools/cli-spec -- write spec/fixtures/PARSE/cli-spec-snapshot/cli-spec.json
```

That is a deliberate act, and the order matters. Amend FS-10 §2 first — `CliGrammarContractTests`
holds the grammar against that section, so a row the FS does not define fails before the snapshot
does — then the grammar, then regenerate. The diff of this file is the review artefact: a reader
reads it as the list of promises the change makes or breaks, against FS-10 §9. The same tool answers
whether a file is current:

```
dotnet run --project tools/cli-spec -- check spec/fixtures/PARSE/cli-spec-snapshot/cli-spec.json
```

Exit 0 when the file is what this build renders for the file's own `version`; exit 1 with the first
differing line quoted from both sides, FS-10 §9 quoted, and the `write` command above named, when it
is not. `check` renders for the **file's** version rather than the build's so that a release build
stamped with its tag holds the surface and not the number.

## Determinism

The bytes are a pure function of the grammar and the version string: LF line endings on every host,
two-space indentation, one final newline, UTF-8 without a byte-order mark, ASCII throughout. Nothing
in them comes from the clock, the environment, a path or the host culture, and `SOURCE_DATE_EPOCH`
does not reach them — the release date is the build's release-date stamp and is not in this file. Debug and
Release render identically, as do Windows and the Linux CI runner; the `linux-gate` engine leg is
where the second half of that is measured, and `docs/DEVELOPMENT.md` §6 row 6 is the checklist
row that puts an LF-writing emitter through it.

## Assertions

In `tests/Rendlio.Cli.Tests/CliSpecSnapshotTests.cs`, which carries the trait
`Category=SpecSnapshot` — the category `build.yml`'s "CLI spec snapshot check" step re-runs under its
own name — and in `tests/Rendlio.Cli.Tests/CliSpecModelContractTests.cs`. **Every method name below
is checked to exist** by `The_fixture_readme_names_real_tests_the_regeneration_command_and_its_FS10_row`,
which also holds this file to naming the regeneration command above and FS-10's Fixtures row.

The snapshot:

- `The_committed_snapshot_is_the_grammar_rendered_for_its_own_version` — byte equality, and the drift
  message quotes FS-10 §9 and the regeneration command.
- `The_tools_check_accepts_the_committed_snapshot` — the same verdict through `check`, so the tool and
  the test cannot disagree about whether the file is current.
- `The_build_wrote_this_builds_rendering_beside_the_binary` — the artifact the build left beside
  `Rendlio.Cli.dll` is this build's rendering.
- `The_head_and_the_family_block_are_byte_exact_and_are_FS10_section_8s` — the four head keys in §8's
  order, the family block's values read out of §8's own fenced block.
- `Every_command_FS10_section_1_lists_is_present_exactly_once_in_that_order`
- `Every_option_FS10_section_2_defines_is_present_exactly_once_under_convert` — every row of §2's
  table, once, and no row §2 does not define.
- `Every_option_FS10_section_3_gives_a_command_is_present_exactly_once_under_it` — one cell per §3
  command; the one departure (`fonts list`) is the grammar's documented one.
- `The_max_memory_row_states_the_engines_default_and_not_the_disputed_cell`
- `The_snapshot_is_ascii_lf_two_space_indented_and_ends_in_one_newline_without_a_bom`

The gate, shown red:

- `A_surface_change_reddens_the_check_and_the_failure_quotes_the_stability_promise` — five cells, one
  per FS-10 §9 clause: a flag renamed, an exit code re-described, a help line reworded, a default
  moved, a variable renamed. Each reddens `check` and the failure quotes the promise, both sides of
  the first differing line, and the way to regenerate.
- `A_snapshot_with_the_right_lines_and_the_wrong_bytes_is_still_drift` — CRLF and a byte-order mark,
  the two ways a file can read identically line by line and not be the emitter's.

The tool:

- `Write_puts_this_builds_rendering_at_the_path_and_is_idempotent`
- `Check_reports_an_unreadable_file_as_exit_2_and_a_bad_command_line_as_exit_3`
- `Check_holds_the_surface_and_not_the_number` — a file whose `version` is not this build's still
  matches, and still drifts when one help line moves: the number is the file's, the surface is the
  grammar's, which is what lets a tag-stamped release build run this gate.
- `The_drift_report_names_a_bom_or_crlf_before_any_line_and_reads_the_version_past_a_bom` — the
  sentence each byte-level difference earns, the 1-based line and both sides for a changed line,
  and the line counts for a file that lost its final newline.

The CI step:

- `The_ci_steps_filter_selects_this_class_by_the_trait_it_carries` — `build.yml`'s
  `--filter "Category=SpecSnapshot"` and this class's trait are read from their own files and
  compared, because a `dotnet test` filter that matches nothing exits 0 and the step would go
  vacuous without a word.

The promise:

- `The_stability_promise_is_FS10_section_9_verbatim` — the constant the generator and the failure
  message quote is §9's sentence, not a paraphrase.
- `The_promise_is_quoted_where_the_generator_and_the_tool_are_read` — in the generator's doc comment
  and in the tool's README.

The model the file is rendered from, held against FS-10, FS-12 and the parser rather than against
the file:

- `The_argument_rows_are_the_ones_FS10_sections_2_and_3_write`
- `Every_positional_argument_row_is_written_in_its_commands_usage_line`
- `The_convert_examples_are_FS10_section_2s_block_verbatim_and_in_order`
- `Every_other_example_is_an_invocation_FS10_section_3_spells`
- `The_required_row_is_the_output_option_and_the_parser_refuses_convert_without_it`
- `Every_environment_pairing_is_one_FS10_section_7_names_and_every_flagged_variable_is_paired_once`
- `Every_recognised_variable_is_described_in_one_ascii_line_and_nothing_else_is`
- `Every_limit_variables_description_names_its_FS12_section_5_row_and_code`
- `The_exit_code_meanings_are_the_Meaning_column_of_FS10_section_4`
- `Every_row_is_M1_and_the_registry_entry_that_owns_the_surface_agrees`
- `The_value_hint_is_the_usage_lines_placeholder`
- `Every_string_the_spec_renders_is_ascii_at_its_source`
- `The_rendering_is_a_pure_function_of_the_grammar_and_the_version` — twice, under a hostile culture,
  and with the version substituted.
- `Every_option_row_carries_the_nine_fields_of_the_schema_and_no_key_is_ever_omitted`
- `Every_rendered_field_is_the_grammar_rows_own_value` — every field of every rendered row read back
  and compared with the grammar row it came from, in the grammar's order; the snapshot pins the
  bytes, this pins the mapping.

The document's own side — that FS-10 §8's fenced block keeps saying what this file is measured
against — is `The_cli_spec_family_block_carries_the_product_segment_without_moving_the_binary` in
`tests/Rendlio.Cli.Tests/FamilyContractSpineTests.cs`.
