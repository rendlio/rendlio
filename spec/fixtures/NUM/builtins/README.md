# NUM/builtins

**Exercises:** FS-02 §16 — the built-in `numFmtId` table (ECMA-376 §18.8.30), its two fallback
blocks, and the codes those ids actually render as. Every id in §16's index space is reached, and
every section kind §16 can select is rendered.

**Registered under:** `F-NUM-builtin` (FS-02).

## Intent

§16 is an **index**, not a renderer: it maps an id to a code string, and what the cell then displays
is §6–§14's business. Two fixtures split that. `STY/numfmt-builtin-ids` is FS-01's, and it asserts
the id → code step through the style read. This one is FS-02's, and it asserts what those codes
produce — 61 cells, each carrying a built-in id on its own `cellXfs` entry, each rendered against a
probe chosen for that id's section kind.

The workbook declares **no `numFmt` at all** except one: §16 opens with "ids 0–49 are implicit (no
`numFmt` element): a workbook may use them without declaring them", so a fixture that declared them
would be about custom formats instead. The one exception is §16's closing sentence, below.

### Rows 1–50 — the implicit sweep, ids 0–49 in order

`·` marks a required space, `⌴(x)` an `OutSkip` of char x — as §18's own notation does — and
`fill(x)` an `OutFill` of char x, spelled as `NUM/fill-skip`'s table spells it. Ids 41–44 are the
only rows here that carry a fill, and `NUM/fill-skip`'s `A3` is the same accounting shape read
against §17 directly, so their segment lists are pinned twice from two directions.

| cell | id | code §16 resolves it to | value | expected | class |
|---|---|---|---|---|---|
| `A1` | 0 | `General` | `1234.5` | `1234.5` | Number |
| `A2` | 1 | `0` | `1234.5` | `1235` | Number |
| `A3` | 2 | `0.00` | `1234.5` | `1234.50` | Number |
| `A4` | 3 | `#,##0` | `1234.5` | `1,235` | Number |
| `A5` | 4 | `#,##0.00` | `1234.5` | `1,234.50` | Number |
| `A6` | 5 | `$#,##0_);($#,##0)` | `1234.5` | `$1,235` + `⌴())` | Number |
| `A7` | 6 | `$#,##0_);[Red]($#,##0)` | `1234.5` | `$1,235` + `⌴())` | Number |
| `A8` | 7 | `$#,##0.00_);($#,##0.00)` | `1234.5` | `$1,234.50` + `⌴())` | Number |
| `A9` | 8 | `$#,##0.00_);[Red]($#,##0.00)` | `1234.5` | `$1,234.50` + `⌴())` | Number |
| `A10` | 9 | `0%` | `0.4567` | `46%` | Number |
| `A11` | 10 | `0.00%` | `0.4567` | `45.67%` | Number |
| `A12` | 11 | `0.00E+00` | `12200000` | `1.22E+07` | Number |
| `A13` | 12 | `# ?/?` | `3.14159` | `3·1/7` | Number |
| `A14` | 13 | `# ??/??` | `3.14159` | `3·14/99` | Number |
| `A15` | 14 | `m/d/yyyy` | `44927.3628125` | `1/1/2023` | Date |
| `A16` | 15 | `d-mmm-yy` | `44927.3628125` | `1-Jan-23` | Date |
| `A17` | 16 | `d-mmm` | `44927.3628125` | `1-Jan` | Date |
| `A18` | 17 | `mmm-yy` | `44927.3628125` | `Jan-23` | Date |
| `A19` | 18 | `h:mm AM/PM` | `44927.3628125` | `8:42·AM` | Date |
| `A20` | 19 | `h:mm:ss AM/PM` | `44927.3628125` | `8:42:27·AM` | Date |
| `A21` | 20 | `h:mm` | `44927.3628125` | `8:42` | Date |
| `A22` | 21 | `h:mm:ss` | `44927.3628125` | `8:42:27` | Date |
| `A23` | 22 | `m/d/yy h:mm` | `44927.3628125` | `1/1/23·8:42` | Date |
| `A24`–`A27` | 23–26 | `General` *(alias → id 0)* | `1234.5` | `1234.5` | Number |
| `A28`–`A32` | 27–31 | `m/d/yyyy` *(alias → id 14)* | `44927.3628125` | `1/1/2023` | Date |
| `A33`–`A36` | 32–35 | `h:mm:ss` *(alias → id 21)* | `44927.3628125` | `8:42:27` | Date |
| `A37` | 36 | `m/d/yyyy` *(alias → id 14)* | `44927.3628125` | `1/1/2023` | Date |
| `A38` | 37 | `#,##0_);(#,##0)` | `1234.5` | `1,235` + `⌴())` | Number |
| `A39` | 38 | `#,##0_);[Red](#,##0)` | `1234.5` | `1,235` + `⌴())` | Number |
| `A40` | 39 | `#,##0.00_);(#,##0.00)` | `1234.5` | `1,234.50` + `⌴())` | Number |
| `A41` | 40 | `#,##0.00_);[Red](#,##0.00)` | `1234.5` | `1,234.50` + `⌴())` | Number |
| `A42` | 41 | `_(* #,##0_);_(* (#,##0);_(* "-"_);_(@_)` | `1234.5` | `⌴(()` + fill(`·`) + `1,235` + `⌴())` | Number |
| `A43` | 42 | `_($* #,##0_);_($* (#,##0);_($* "-"_);_(@_)` | `1234.5` | `⌴(()` + `$` + fill(`·`) + `1,235` + `⌴())` | Number |
| `A44` | 43 | `_(* #,##0.00_);_(* (#,##0.00);_(* "-"??_);_(@_)` | `1234.5` | `⌴(()` + fill(`·`) + `1,234.50` + `⌴())` | Number |
| `A45` | 44 | `_($* #,##0.00_);_($* (#,##0.00);_($* "-"??_);_(@_)` | `1234.5` | `⌴(()` + `$` + fill(`·`) + `1,234.50` + `⌴())` | Number |
| `A46` | 45 | `mm:ss` | `44927.3628125` | `42:27` | Date |
| `A47` | 46 | `[h]:mm:ss` | `44927.3628125` | `1078256:42:27` | Date |
| `A48` | 47 | `mm:ss.0` | `44927.3630625` | `42:48.6` | Date |
| `A49` | 48 | `##0.0E+0` | `12200000` | `12.2E+6` | Number |
| `A50` | 49 | `@` | `"abc"` | `abc` | Text |

### Rows 51–58 — the negative half of the eight two-section ids

§3's 2-section rule renders a negative through section 2 **on `|v|`, with no automatic minus**: the
section supplies the sign itself, which for all eight of these is a pair of parentheses. Four of
them put `[Red]` there, and §14 resolves it to `#FF0000FF`.

| cell | id | section 2 | value | expected | `colorOverride` |
|---|---|---|---|---|---|
| `A51` | 5 | `($#,##0)` | `-1234.5` | `($1,235)` | `null` |
| `A52` | 6 | `[Red]($#,##0)` | `-1234.5` | `($1,235)` | `#FF0000FF` |
| `A53` | 7 | `($#,##0.00)` | `-1234.5` | `($1,234.50)` | `null` |
| `A54` | 8 | `[Red]($#,##0.00)` | `-1234.5` | `($1,234.50)` | `#FF0000FF` |
| `A55` | 37 | `(#,##0)` | `-1234.5` | `(1,235)` | `null` |
| `A56` | 38 | `[Red](#,##0)` | `-1234.5` | `(1,235)` | `#FF0000FF` |
| `A57` | 39 | `(#,##0.00)` | `-1234.5` | `(1,234.50)` | `null` |
| `A58` | 40 | `[Red](#,##0.00)` | `-1234.5` | `(1,234.50)` | `#FF0000FF` |

Section 2 of all eight is unchanged by the §16.1 correction to 37–40: what gained a `_)` is
**section 1**, so these four rows read exactly as they did before it — which is worth knowing,
because it means a revert of that correction would show up in the positive halves alone.

Both probes of all eight ids state `colorOverride` **explicitly**, `null` included. The positive
halves in the first table state `null` too: `[Red]` sits in section 2 only, so "the positive probe is
uncoloured" is a claim about where §16 puts the modifier, not an omission.

### Rows 59–61 — the three cells that reach past the sweep

| cell | id | code | value | expected | why it is here |
|---|---|---|---|---|---|
| `A59` | 50 | `m/d/yyyy` *(alias → id 14)* | `44927.3628125` | `1/1/2023` | §16 indexes **0–58**, not 0–49; the reserved block continues above the implicit range and every fixture before this one stopped at 49 |
| `A60` | 30 | `m/d/yyyy` *(alias → id 14)* | `45000` | `3/15/2023` | a **second** `cellXfs` entry on one reserved id — what makes §16's "emit W2103 once per id" falsifiable |
| `A61` | 58 | `yyyy-mm-dd` *(declared)* | `44927.3628125` | `2023-01-01` | §16's closing sentence: "a workbook that redefines a built-in id via an explicit `numFmt` element wins over this table" |

`A61` is the workbook's only declared `numFmt`, and its id is deliberately a **reserved** one outside
the sweep. A `numFmt` collides on the id, so overriding one the sweep asserts would replace that id's
§16 code everywhere and the sweep would stop being about §16. Overriding a reserved id displaces a
*fallback* instead — which is the arm that also silences the W2103 that id would otherwise earn, and
the arm `STY/numfmt-builtin-ids` cannot reach because it overrides a pinned id (5).

## The probes, and why each one

One value per section kind, so a difference between two cells is attributable to the id.

- **`1234.5`** — every Number-section id, pinned and fallback alike. The same value the grammar
  fixtures use.
- **`-1234.5`** — its negative, on the eight two-section ids only.
- **`0.4567`** — ids 9 and 10. §7 step 3's ×100 lands inside two digits, and the hundredths differ
  from the rounded units (`45.67` → `46%`), so `0%` and `0.00%` cannot agree by accident.
- **`12200000`** — ids 11 and 48, `NUM/scientific`'s own value. §8 step 3's engineering snap at
  `i = 3` moves the exponent from 7 to 6, which is the whole difference between the two ids.
- **`3.14159`** — ids 12 and 13, `NUM/fractions`' π. The two digit budgets give two different
  answers (`1/7` and `14/99`); a value that gave both the same fraction would not tell `?/?` from
  `??/??`.
- **`44927.3628125`** — every Date-section id: 2023-01-01 08:42:27, `NUM/date-tokens`' day carrying
  `NUM/elapsed`' time of day. Year, month, day, hour, minute and second are all different numbers,
  and 8 a.m. makes §10.4's 12-hour switch visible as something other than a no-op.
- **`44927.3630625`** — id 47 alone: the same day at 08:42:48.6. `mm:ss.0` is §16's only code with a
  subsecond field, and on the shared serial its digit would be `0` — which cannot tell a rendered
  remainder from a hard-coded zero.
- **`45000`** — `A60` only: 2023-03-15, so the two cells on id 30 cannot be told apart only by id.
- **`"abc"`** — id 49, §16's only text code.

## Ground truth

**FS-02 §16's table itself, and §6–§14 for what its codes render.** No oracle reading is involved,
and no §18 row is claimed: §18's rows are distributed across the other `NUM/*` fixtures, and this
one's subject is the id space rather than any individual rendering rule.

That splits the fixture's expectations into two kinds, and it is worth being exact about which is
which:

1. **The id → code column is §16 verbatim**, and it is the only thing here that is new. It is
   double-entered: `tests/Rendlio.Harness/NumFixtures.cs` transcribes §16 for the workbook, and
   `src/Rendlio.NumberFormats/BuiltInFormatCodes.cs` transcribes it for the engine. The harness
   references no engine project on purpose, so the two are independent copies;
   `BuiltinsFixtureTests.Every_cells_code_is_the_one_the_ladder_resolves_its_id_to` asserts they
   agree, and `BuiltInFormatCodesTests` asserts the engine's copy against **the FS text**. Three
   things agreeing, not a list equalling itself.
2. **The expected-string column is §6–§14 applied to those codes**, and every rule it depends on is
   already pinned against §18 by the fixture that owns it — `NUM/sections-basic` for §3/§6's
   two-section rule, `NUM/colors` for §14's `[Red]`, `NUM/percent`, `NUM/scientific`,
   `NUM/fractions`, `NUM/date-tokens`, `NUM/elapsed`, `NUM/subseconds`, `NUM/general-11char` and
   `NUM/text-at` for the rest. Each of the 61 strings above was derived from those sections before
   it was run, and the engine reproduced all 61; the file is committed static, so a later change to
   any of those renderers reds this fixture rather than moving it.

### The three ids worth reading twice

- **41–44 are asserted against the codes §16 now pins, and never against `General`.** They shipped
  unpinned until RE-777: §16 printed no row for them, because "writing them from memory would be a
  guess, which this module's standing rules forbid however confident the writer feels", and
  `A42`–`A45` claimed exactly what `A24`–`A27` claimed. §16 now pins all four from the `numFmt`
  elements Excel's own writer **materialises** when it saves — a reading of a file rather than a
  memory — and the four cells assert those codes, raise no W2103, and are this fixture's only cells
  carrying a `*` fill.
  `BuiltinsFixtureTests.The_accounting_ids_are_asserted_against_the_measured_codes_and_not_against_General`
  is the test that stops a revert to the fallback going unnoticed, which would otherwise be silent —
  `General` renders, so only the id's origin gives it away. What OPEN-12 still carries is narrower
  and is not about these strings: the cross-check against ECMA-376 §18.8.30, which this tree has no
  citable copy of, and which is the one route to these rows that stays forbidden.
- **The reserved codes are aliases, and 32–35 alias a time.** §16.2 resolves every reserved id by
  naming another built-in id — 23–26 → id 0, 27–31/36/50–58 → id 14, 32–35 → id 21 — and still says
  "M5 replaces this with real CJK data". **RE-34's probe ran on this very workbook**, at Excel
  16.0.20326.20100 (the unpublished oracle-probe record FS-01-open-4-10 §§3–6), so FS-01 **OPEN-4** is
  measured and closed and it is **OPEN-37** that holds the unrun half — the CJK-locale reading and
  ids 51–57, which need a rig with the language packs. The three groups are Excel's own writer's
  renumbering, read out of a file it saved on an `en-US` box, which is why the correction needed no
  rig. Cells `A33`–`A36` are the four that moved: this fixture asserted the date `1/1/2023` for them
  until RE-777, and asserts the time `8:42:27` now.

  **What has *not* changed is the residual gap, and this is the one clue in this file worth
  keeping.** `8:42:27` is what §16's *pinned* `h:mm:ss` for id 21 renders — this fixture's own
  golden for `A22`, and now for `A33`–`A36` too — whereas `08:42:27` is what id 21's
  **machine-composed** code printed on the probe box, where Excel prints the time `08:42:27`. The
  leading zero is not a slip: the *kind* is settled (a time, not a date), and the *string* is
  inherited from id 21 by alias rather than measured, because the regional sweep that separates a
  pinned string from a machine-composed one never covered 32–35. That is exactly what FS-02
  **OPEN-25** is now narrowed to, and it is why these four cells report **W2112** as well as W2103 —
  §16.3's answer to the half that would otherwise be silent. Ids 51–57 are reached by no cell here
  at all — this workbook carries 50 and 58 and nothing between — which is one of the two gaps
  OPEN-37 names.

  The same measurement carried **37–40 and 47**, whose §16 strings Excel contradicted with no locale
  involved, and both are corrected here: `A38`–`A41` now assert the `_)` skip where the table
  printed a literal space or nothing, and `A48` asserts `42:48.6` where it expected `4248.6`.

  **Read that citation carefully: it is FS-01's OPEN-4, not FS-02's.** Both modules number an
  OPEN-4 and RE-34 owns a probe for each, so an unqualified "OPEN-4" in an FS-02 fixture is a trap.
  FS-02 **OPEN-4** is the `General` 11-character budget and the minus sign's place in it, with
  fixture `NUM/general-edge` — every other citation of it in this tree
  (`NUM/general-11char/README.md`, `NUM/invalid-formats/README.md`,
  `src/Rendlio.NumberFormats/NumberFormatLimits.cs`) means that, and it has nothing to say about
  locales. FS-01 §6.3 is also where the ownership pointer lives: FS-01 does the id plumbing and
  hands the reserved/CJK fallbacks to FS-02 §16. **§16 now carries its own row for this**: FS-02
  **OPEN-25**, opened by RE-34, holds the thirteen machine-dependent ids' report coverage together
  with the 32–35/37–40/47 corrections above. The gap this bullet used to describe as unfiled is
  therefore filed, in §16's own table where it belongs; the tier-2 item `4f7825a1` raised for it is
  likely redundant now, and whoever picks that item up should read OPEN-25 first.
- **Id 47 is a §10.3 case, not a number.** The `mm` run is minutes because "the nearest date-field
  token after it is a seconds token" — so `42:48.6` is 42 minutes, 48 seconds and six tenths, and a
  reader who took `mm` for a month would expect `01:48.6`. **The colon does not decide that**, and
  it is worth saying because §16 gained one here: §10.3 step 1 ignores literals outright, so
  `mmss.0` — what §16 printed for this id until RE-777 — reaches minutes by exactly the same step.
  Same field, different separator, different printed string.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs` — the same six OPC parts as every
other `NUM/*` workbook, with a third `styles.xml` writer: one `cellXfs` entry per **cell** naming
that cell's built-in `numFmtId`, and a `numFmts` element carrying only the id-58 override. The other
two writers key the styles part by format code, which cannot express this fixture — five of this
workbook's ids resolve to `General`, eight to `m/d/yyyy` and five to `h:mm:ss`, so a code-keyed
table would collapse each group into one entry and the workbook would no longer say which id each
cell used.

Values are written round-trip (`"R"`) in the invariant culture, which is the grammar FS-01 §4.3
parses `c/v` with; so the double a case names and the double the workbook holds are the same bits,
and `ExpectedStringsFixtureTests` cross-checks both the code and the value per cell. ZIP entries are
written in a fixed order with every entry timestamped 1980-01-01, so the bytes are reproducible;
`NumFixtureRegeneration` compares the committed bytes against what the generator produces, and
`spec/excel-verdicts.json` pins them by SHA-256.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: opens

Measured, not assumed: the unpublished oracle-probe record FS-02-num-fixture-load **§11** records a
`tools/fixture-verdicts probe` run against desktop **Excel 16.0.20326**, and the ledger row names
that build. §11.1 lists the five constructs this workbook is the first here to carry — implicit ids
with no `numFmt`, an id ECMA-376 prints no code for (41), a reserved id above the implicit range
(50), two entries on one id (30), and a `numFmt` redefining a reserved id (58). It opens whole.

What the probe does **not** establish is the rendered strings, and that limit bites harder here than
on any other `NUM/*` fixture, because §16's claim *is* a claim about strings. Excel loading the file
says only that the file is well formed. In particular, **ids 41–44 opening is not evidence about
what code Excel resolves them to** — OPEN-12 stays open, and §11.2 says so in the probe record too.
Reading the displayed strings back out is the later oracle tier (FS-13).

## Assertions

Which test carries which clause. The fixture's rendering half and its reporting half run in
different projects, because §16's W2103 fires at id → code resolution — FS-02 §5's carrier table
puts that "upstream of `Compile`" — so FS-02's leaf module never sees it.

Rendering, `tests/Rendlio.NumberFormats.Tests`:

1. `ExpectedStringsFixtureTests.The_case_produces_what_its_fixture_states` — all 61 cases at
   **render tier**: the exact segment list (including `A6`–`A9`'s `⌴())`), the value class, the
   colour override and the hash eligibility, and an empty warning multiset on every one.
2. `ExpectedStringsFixtureTests.Every_cell_binding_names_the_workbook_cell_carrying_that_code` —
   each case's `formatCode` and value against the generator's cell list.
3. `ExpectedStringsFixtureTests.Every_code_a_fully_asserted_fixture_carries_is_reached_by_a_case` —
   no cell of this workbook is unasserted.
4. `BuiltinsFixtureTests.Every_cells_code_is_the_one_the_ladder_resolves_its_id_to` — the double
   entry above, through FS-01 §6.3's real ladder over this workbook's own `numFmts`.
5. `BuiltinsFixtureTests.Rows_1_to_50_sweep_the_implicit_ids_0_to_49_in_order` — the sweep is
   complete and unrepeated.
6. `BuiltinsFixtureTests.The_declared_numFmt_wins_over_the_fallback_its_id_would_take` — §16's
   closing sentence at the id tier.
7. `BuiltinsFixtureTests.Only_the_fallback_ids_the_fixture_uses_are_approximated` — the 36/14
   partition over the ids this workbook names, both ways round.
8. `BuiltinsFixtureTests.The_accounting_ids_are_asserted_against_the_measured_codes_and_not_against_General`
   — the guard that replaced OPEN-12's, pointing the other way: 41–44 carry §16's pinned codes and
   a revert to `General` fails here rather than silently rendering.
9. `BuiltinsFixtureTests.Each_two_section_id_is_probed_from_both_sides_and_only_the_red_negatives_colour`
   — both probes per two-section id, and `colorOverride` stated on every case in the file.
10. `BuiltinsFixtureTests.The_fixture_reaches_every_value_class_section_16_can_produce` — Number,
    Date and Text, bound to the ids that produce them.
11. `BuiltinsFixtureTests.Every_case_is_silent_at_this_tier` — no fallback id raises W2103 through
    `Compile`, which is why §1's `DiagnosticKind` has no member for it.
12. `BuiltinsFixtureTests.No_id_above_section_16s_index_resolves` and
    `…Nothing_from_59_to_163_is_in_the_table_and_everything_below_59_is` — the index's boundary,
    swept from 59 to 163.

Reporting, `tests/Rendlio.Ooxml.Tests` (the real emitter, `StyleTableReader`):

13. `NumBuiltinsFixtureTests.Two_cellXfs_entries_on_one_reserved_id_raise_W2103_once` — §16's
    cardinality rule, against the first workbook in the repo that can break it.
14. `NumBuiltinsFixtureTests.The_reserved_id_above_the_implicit_range_is_reported_like_the_ones_below_it`
    — id 50, and that it is not also a W2001.
15. `NumBuiltinsFixtureTests.A_declared_numFmt_on_a_reserved_id_wins_and_takes_its_W2103_with_it` —
    the override silences the warning its id would have earned.
16. `NumBuiltinsFixtureTests.The_workbook_reports_one_W2103_per_fallback_id_and_one_graded_occurrence`
    — fifteen W2103 warnings by exact message, one `approximated` occurrence of `F-NUM-builtin`
    carrying both deviation sentences, exit 1.
17. `NumBuiltinsFixtureTests.No_pinned_id_the_workbook_uses_is_approximated` — the other direction:
    an id §16 prints a code for owes the report no W2103.
18. `NumBuiltinsFixtureTests.The_reserved_time_ids_render_a_time_where_their_block_neighbours_render_a_date`
    — §16.2's split inside 27–36, at the id tier and on one serial: 32–35 → id 21, their neighbours
    → id 14, and the two answers required to be different strings.
19. `NumBuiltinsFixtureTests.Every_machine_composed_id_reports_once_and_the_two_warnings_are_independent`
    — §16.3's cardinality rule: twenty-four W2112 warnings by exact message, the eleven ids that owe
    **both** codes named from both sides, and ids 23–26 as the control that owes only W2103 because
    id 0 is not machine-composed.

## Expectation at this milestone

All 61 cases run **render tier**; none is compile tier and none is staged. The engine tier is silent
by design — the W2103 the aliased ids earn and the W2112 the machine-composed ones earn are both
emitted upstream, and assertions 13–19 are where they are read. What is deferred is the **end-to-end** tier: `A61`'s override is the cell that needs it, since
the expected-strings driver is code-driven and cannot see a workbook's `numFmts` at all. Until that
tier exists, `A61`'s precedence claim is carried at the id tier by assertions 6 and 15, and its
rendering by assertion 1 — the two halves of one sentence, in two places.
