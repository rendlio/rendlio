# PARSE/cli-options-echo

**Exercises:** FS-10 §7 — the environment variables the CLI recognises, the precedence
**flag > env > default** that orders them against FS-10 §2's flags, and the §7.1 canonical form the
effective values are echoed into. The §2 flags themselves belong to the three fixtures that own
them: `PARSE/cli-exitcodes-ladder` (the exit-code table), `PARSE/cli-deterministic` (determinism,
limits and diagnostic output) and `PNG/cli-pages` (format and selection). This one is the layer
underneath all three.

**Registered under:** `F-PARSE-cli-convert` (FS-10 — "convert command end-to-end").

**Area, not `CLI/`:** FS-10's Fixtures table names this fixture `CLI/options-echo`, but FS-00 §7
fixes thirteen registry areas and `gen-features validate` rejects any other directory under
`spec/fixtures/` (REG013). `CLI` is not one of them, so the mapping FS-10's Fixtures table records
applies — `CLI/<name>` → `<AREA>/cli-<name>`, under the area of the feature that registers it.

## The variables

FS-10 §7's list, which is exhaustive at M1. Every one of them is a name this binary recognises, and
FS-00 §2 makes the set a **family** contract: the same name carries the same semantics in every
Rendlio engine, and an unrecognised `RENDLIO_*` name is ignored rather than refused.

| variable | what it defaults, and where it is resolved | in the §7.1 echo |
|---|---|---|
| `RENDLIO_FONTS_DIR` | `--fonts-dir`, FS-06 §1 step 1. A path-list; see OPEN-15 below | `fontsDirs` |
| `RENDLIO_CULTURE` | `--culture`, against the FS-02 §15.4 snapshot | `culture` |
| `RENDLIO_RECALCULATE` | `--recalculate`, FS-11 §3.8's two tokens | `recalculate` |
| `RENDLIO_TIMEOUT` | `--timeout`, whole seconds (FS-12 §5) | `timeoutSeconds` |
| `RENDLIO_MAX_MEMORY` | `--max-memory`, **bytes** where the flag counts megabytes (FS-12 §5) | `maxMemoryBytes` |
| every other `RENDLIO_MAX_*` | the FS-12 §5 registry, which has no flag for them | **no** — §7.1 says so: a ceiling becomes observable by firing, under its own W80xx code |
| `RENDLIO_SANDBOX=1` | FS-12 §16's mode, read **once** at process start | `sandbox` — a mode rather than a ceiling |
| `NO_COLOR` | presentation, FS-10 §7.1 exclusion class 3 | **no** |

## The rows

| # | asserts | FS | state |
|---|---|---|---|
| 1 | the names this binary recognises are exactly FS-10 §7's list, both ways, with the wildcard expanded through the FS-12 §5 registry — and every read of one goes through that set | FS-10 §7, FS-00 §2, FS-12 §16 | **live** |
| 2 | a variable on its own beats the default — in the §7.1 echo for the rows that are in it, and in the run's own W80xx breach for the FS-12 §5 rows §7.1 excludes | FS-10 §7, §7.1 | **live** |
| 3 | a flag beats its variable — `RENDLIO_TIMEOUT=99` with `--timeout 60` echoes `60` | FS-10 §7 | **live** |
| 4 | the fixture's own invocation echoes one exact byte string, and every §7.1 key is in it | FS-10 §7.1 | **live** |
| 5 | two runs of that invocation echo the same bytes | FS-10 §7.1, FS-00 §3 R4 | **live** |
| 6 | an unrecognised `RENDLIO_*` name is ignored: no error, no warning, no report entry, same run | FS-00 §2 | **live** |
| 7 | a known name carrying a value its row does not admit is exit 3, never a clamp | FS-12 §5, FS-11 §3.8, FS-02 §15.4 | **live** |
| 8 | a known name set to the empty string is not an override | FS-12 §5 | **live** |
| 9 | `NO_COLOR` changes neither the run nor the echo | FS-10 §7.1 class 3 | **live** |
| 10 | `RENDLIO_FONTS_DIR` is split on the host's `PATH` separator, and the flag replaces its list | FS-06 §1 step 1, FS-10 OPEN-15 | **live** |
| 11 | under `RENDLIO_SANDBOX=1` the environment halves of the FS-12 §16 deny-list are refused, W8112, exit 3 | FS-12 §16 | **live** |
| 12 | every command that reads any of the layer reads all of it: `diagnose`'s echo carries all three rows and not only the one §3 gives a flag, a sandboxed `diagnose` refuses the two the deny-list names, and `fonts list` validates the whole set | FS-10 §7, §7.1, FS-12 §16 | **live** |

Row 12 is what keeps the layer from being applied by halves, and it is the row a first cut of this
work got wrong: `diagnose` resolved the whole §7 record and then spent one field of it, so one
report object stated `"culture":"de-DE"` and `"timeoutSeconds":77` from the environment beside
`"fontsDirs":[]` and `"recalculate":"off"` against it. The rule that settles it is §7.1's own —
membership is "a property of the row, not of the value", and `--dpi` under `--format pdf` enters
anyway — so "a diagnose resolves no font and recalculates nothing" cannot change what the row's
effective value is. The FS-12 §5 rows had already settled it from inside the same object:
`timeoutSeconds` and `maxMemoryBytes` reach a `diagnose` echo from the environment although §3
gives that command neither flag.

Two consequences the row carries with it. A sandboxed `diagnose` now has something to refuse — the
deny-list's environment halves reach its options — so it consults the FS-12 §16 table like the
other two commands; without that, its report would say a sandboxed run scanned user font
directories §12.4 admits no route to. And `RENDLIO_RECALCULATE=strict-v1` is echoed by a `diagnose`
and does **not** refuse it: FS-10 §2's "not available in this build" and FS-11 §3.8's milestone
rejection are written about a *conversion* asking for the strict-v1 engine, and a structure-only
diagnose (FS-09 §5) has not asked. Refusing would be a rule no FS states, in the command §3 exists
to have people run when something is already wrong.

## The rows that are not here

Two claims about §7 belong to fixtures that already carry them, and duplicating either would be a
second answer to one question:

- **`--timeout` and `--max-memory` beating their variables** is `PARSE/cli-deterministic` row 8, and
  the unit crossing on the memory row is asserted there. Row 3 below re-reads both through the echo
  because this fixture's subject is the *precedence rule* rather than those two flags — the same
  evidence, quantified over every variable that has a flag rather than over the two limits.
- **The three presentation flags staying out of the echo** is that fixture's row 11. What is here is
  the fourth member of §7.1's exclusion class 3, `NO_COLOR`, which has no flag and so has nowhere
  else to be asserted.

## Intent

79 bytes of ASCII prose. The first eight are `Rendlio `, which is neither ZIP signature
(`50 4B 03 04`, `50 4B 05 06`) nor compound-file magic (`D0 CF 11 E0`), so FS-01 §1.1's sniff
classifies the file as unknown on its first read and the run ends there with **W1001** — before a
single ZIP structure is touched.

**A non-workbook is the right input for this fixture, and for a reason specific to it.** Every row
that reads an echo needs a run that produced a *report*, and the cheapest run that produces one is a
terminal condition: FS-12 §10.4 emits a report for one, and these bytes reach it at FS-01 §1.1's
sniff — before a single ZIP structure is read, let alone a page laid out. A workbook that renders
would give every row a report too, and would pay for it with a whole conversion each time; this
fixture spawns the binary dozens of times, which is more than either sibling does. So the input is
chosen for its cost rather than for what this build can or cannot write.

It is named `input.xlsx` like every other fixture input: the filename is the input contract, not a
claim about the content (`docs/FEATURE-REGISTRY-TOOLING.md` §6.5).

The bytes differ from `PARSE/cli-deterministic`'s only in naming this fixture instead of that one;
they are a separate file rather than a shared one because `tools/fixture-verdicts` pins one ledger
row per committed path, and a sentence that named the wrong fixture would be the one part of a
fixture nobody re-reads.

## The invocation

One `convert` line with many flags set and several rows deliberately left alone, under four
variables:

```
RENDLIO_TIMEOUT=99 RENDLIO_CULTURE=de-DE RENDLIO_MAX_MEMORY=8589934592 \
RENDLIO_FONTS_DIR=fonts-a:fonts-b \
rendlio sheets convert input.xlsx -o out.pdf --report report.json \
  --format pdfa --pages 1-2,4 --sheets "Summary,Q&A" \
  --range 'Summary!$A$1:$H$40' --range 'Q&A!A1:D200' --dpi 200 \
  --png-pattern "p{page}.png" --title "Quarterly report" --deterministic \
  --reference-date 2026-08-19 --timeout 60 --quiet
```

Three shapes at once. `RENDLIO_TIMEOUT` is beaten by `--timeout 60`; `RENDLIO_CULTURE`,
`RENDLIO_MAX_MEMORY` and `RENDLIO_FONTS_DIR` beat their defaults because no flag names them; and
`--use-system-fonts` and `--recalculate` are left where they were. One member of each
FS-10 §7.1 exclusion class is in the line too — the output path (class 1), the report destination
(class 2) and `--quiet` (class 3) — so the expected string below says what the form keeps out as
well as what it lets in.

The path-list separator is the host's, so the line above is written with the POSIX one; on Windows
it is `;` (OPEN-15). The directory *names* are bare on purpose, so the echoed array is the same
string on both platforms this repo gates on.

The echo, byte for byte, as `ExpectedEcho` in the assertions below:

```json
{"activeSheet":false,"culture":"de-DE","defaultPaper":"letter","deterministic":true,"dpi":200,"fontsDirs":["fonts-a","fonts-b"],"format":"pdfa","maxMemoryBytes":8589934592,"pages":"1-2,4","pngPattern":"p{page}.png","ranges":["Summary!$A$1:$H$40","Q\u0026A!A1:D200"],"recalculate":"off","referenceDate":"2026-08-19","regionalProfile":null,"sandbox":false,"sheets":["Summary","Q\u0026A"],"splitSheets":false,"timeoutSeconds":60,"title":"Quarterly report","useSystemFonts":false}
```

Three of those values are here because nothing else in the repo pins them end to end. The ampersand
in a sheet name arrives escaped, which is §7.1 rule 2's set reaching the report rather than an
unasserted framework default. `maxMemoryBytes` is a byte count where the flag would have been
megabytes. And `referenceDate` is passed explicitly rather than left at §2's "today UTC", because a
spawned run resolves that default from the real clock and the string above would otherwise be a
statement about the day the suite ran on.

## Why most of these rows spawn the binary

An environment variable is a property of a process. `CliHost.Environment` exists so that a test can
state one without setting it for every other test in the assembly, and that is the right instrument
for asserting what the CLI does *with* a value — it is blind to whether the variable reaches one at
all, which is precisely what a precedence row claims. `RENDLIO_SANDBOX` cannot be asserted any other
way either: FS-12 §16 reads it once at process start.

Every spawned row runs under an environment scrubbed of all of FS-10 §7's names, with only the row's
own put back. Without that, a `RENDLIO_MAX_FILE_SIZE` an operator had exported on the machine
running the suite would be an unrecorded arm of every assertion here.

Row 12 is the deliberate exception, on the same reasoning read the other way. It does not claim a
variable reaches a process — rows 2 and 3 have established that — it claims that a command which
reads *part* of the layer applies *all* of it, which is a question about what the CLI does with a
value the paragraph above calls `CliHost.Environment`'s own. Only its sandbox arm spawns, because
FS-12 §16 reads `RENDLIO_SANDBOX` once at process start and there is no other way to observe it.

## Assertions

In `tests/Rendlio.Cli.Tests/CliOptionsEchoFixtureTests.cs`. **Every method name below is checked to
exist** by `The_assertions_this_readme_names_are_all_real_test_methods` — a list of names is only
useful if a reader grepping one finds it, and a wrong name here is a silent zero rather than a
failure.

Row 1 — the recognised set:

- `The_names_this_binary_recognises_are_exactly_the_ones_FS10_section_7_lists` — both directions,
  with `RENDLIO_MAX_*` expanded through the FS-12 §5 registry rather than by prefix match.
- `No_engine_prefixed_variable_is_read_anywhere_in_this_binary` — FS-00 §2 sanctions
  `RENDLIO_<ENGINE>_*` and §7's list carries no such row, so none is read.
- `A_name_outside_the_recognised_set_is_never_looked_up` — the ignore-unknown disposition from the
  inside: not a branch that declines an unknown name, but the absence of any lookup of one.
- `Every_environment_read_in_this_binary_goes_through_the_one_recognised_set` — what the row above
  cannot see: a read that bypassed `CliEnvironment` altogether. Three claims rest on there being
  none — FS-12 §16's "read **once** at process start" for `RENDLIO_SANDBOX`, FS-00 §2's
  ignore-unknown being structural rather than a branch, and the scrub every spawned row below
  relies on. So the census names the single file allowed to carry each shape: `CliEnvironment.cs`
  for `host.Environment(` and for a `RENDLIO_`/`NO_COLOR` literal, `CliHost.cs` for
  `GetEnvironmentVariable`. A name a message has to carry takes the constant, not a second literal.

Rows 2 and 3 — precedence, at process level:

- `A_variable_on_its_own_beats_the_default_and_reaches_the_echo`
- `The_fonts_dir_variable_beats_the_default_and_reaches_the_echo_as_a_list`
- `A_max_variable_with_no_flag_beats_its_default_and_is_read_off_the_run` — the seventeen FS-12 §5
  rows §7.1 keeps out of the echo, whose precedence is therefore read off the breach instead.
- `The_recalculate_variable_reaches_the_run_where_it_cannot_reach_the_echo` — the one row whose
  non-default value this build refuses outright, so the precedence is read off the refusal.
- `A_flag_beats_its_variable_in_the_echo`
- `The_recalculate_flag_beats_its_variable_and_the_run_proceeds` — the control arm for the row above.

Rows 4 and 5 — the canonical form:

- `The_echo_of_the_fixtures_invocation_is_the_canonical_form_byte_for_byte`
- `Every_section_7_1_key_is_present_including_the_ones_left_at_their_defaults`
- `Two_runs_of_the_fixtures_invocation_echo_the_same_bytes`

Row 6 — an unrecognised name (RE-231):

- `An_unrecognised_rendlio_variable_changes_nothing_about_the_run` — same exit code, same stderr,
  same echo, and the name nowhere in either; asserted for a plain name and for one shaped like a
  limit override, which is the family a prefix match would most plausibly have swept up.

Row 7 — a value the row does not admit (RE-234):

- `A_known_name_carrying_an_inadmissible_value_is_exit_3_and_names_it` — one theory row per spelling
  FS-12 §5's parseable rule excludes, plus the two rows that are not limits.
- `An_inadmissible_variable_is_refused_although_a_flag_would_have_overridden_it`
- `A_refused_variable_does_not_print_the_option_table`

Row 8 — the empty string:

- `Every_recognised_name_set_to_the_empty_string_is_not_an_override` — the whole set at once.
- `A_variable_cleared_to_the_empty_string_runs_as_though_it_were_unset` — against the same run with
  the variable removed, which is the comparison that makes it a claim about equality of states.

Row 9 — the presentation variable that changes nothing:

- `No_color_is_recognised_and_enters_neither_the_echo_nor_the_run`

Row 10 — the path-list (OPEN-15):

- `The_fonts_dir_variable_is_split_on_the_hosts_path_separator`
- `The_fonts_dir_flag_replaces_the_variables_list_rather_than_extending_it`

Row 11 — FS-12 §16's environment halves:

- `The_deny_list_variables_this_front_checks_are_the_ones_FS12_section_16_names`
- `A_denied_variable_is_refused_with_W8112_at_exit_3`
- `The_recalculate_variable_at_off_is_not_refused_by_the_sandbox` — the value-scoped row's other arm.
- `A_variable_and_its_flag_are_two_refusals_because_they_are_two_deny_list_rows`

Row 12 — the layer reaches every command that reads any of it:

- `The_diagnose_echo_carries_every_environment_row_and_not_only_the_one_with_a_flag`
- `The_diagnose_echo_is_the_defaults_when_the_environment_holds_nothing` — the control arm, and
  what says the three keys are present-and-default rather than absent.
- `The_diagnose_echo_carries_the_limit_variables_although_section_3_gives_it_no_flag` — the
  observation the row above is argued from, held as an assertion: `RENDLIO_TIMEOUT` and
  `RENDLIO_MAX_MEMORY` already reach this command's echo with no §3 flag behind them, which is why
  `fontsDirs` and `recalculate` belong there too. Every other echo assertion of these two keys is
  on `convert`, so nothing else in the tree reds if that stops being true.
- `The_diagnose_echo_carries_every_section_7_1_key_as_the_convert_echo_does` — the fixed key set
  for the tree's *second* builder of this object; `DiagnoseCommand` assembles its own
  `ConvertOptions`, which is where `fontsDirs` and `recalculate` went missing.
- `A_sandboxed_diagnose_refuses_the_denied_variables_its_echo_would_otherwise_carry`
- `Fonts_list_validates_the_whole_environment_and_not_only_the_row_it_spends`
- `Fonts_list_still_scans_the_directories_the_variable_names` — the half the validation must not
  have cost.

Holding this file against the tree:

- `The_assertions_this_readme_names_are_all_real_test_methods`
- `The_readme_names_the_variables_this_fixture_actually_exercises`
- `The_FS10_rows_this_fixture_pins_the_fallback_of_are_readable_text` — no raw control character in
  `docs/FS/FS-10-cli.md`. OPEN-15 argues from a Windows path written inline, and a backslash escape
  expanded on the way in leaves the row arguing from a path that is not one. The format gate reads
  only files a project contains, so no markdown at all, and a token census matches either way
  because the byte occupies no columns.

## Open decisions this fixture pins the fallback of

- **FS-10 OPEN-15** — §7 calls `RENDLIO_FONTS_DIR` a path-list and nothing says what separates the
  paths. Implemented: the host's own `PATH` separator, empty entries dropped.
- **FS-10 OPEN-16** — §7 states a precedence for its variables and no parse discipline for them.
  Implemented: FS-12 §5's rule applied verbatim to all of them — empty is unset, and a value the
  row does not admit is exit 3.

Rows 7, 8 and 10 are those two fallbacks under test. If either open decision is settled the other
way, those rows are what has to change.

## Excel verdict

`refuses-by-design`. The file is not a workbook and is not meant to be one; desktop Excel cannot
open it, which is the fixture working exactly as designed. Recorded in `spec/excel-verdicts.json`
against the bytes' SHA-256, promoted by hand from the probe's `refuses-undeclared` as
`tools/fixture-verdicts/README.md` §2 requires — only a README declares intent, and this is it.
