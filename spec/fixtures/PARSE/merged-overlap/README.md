# PARSE/merged-overlap

**Exercises:** FS-01 §4.7 — merged ranges, the `W1020` overlap rule, and the silent clip to sheet
limits.

**Registered under:** `F-PARSE-merged-cells` (FS-01 — "merged ranges incl. overlap handling").

## Intent

One sheet, one `mergeCells` element, **six** `mergeCell` children — the smallest set that puts
§4.7's two rules against each other rather than testing them one at a time. Document order is the
subject: the rule is stated against "a **previously** accepted merge", so which of two colliding
ranges survives is a property of the order the file wrote them in.

| # | `@ref` | what it pins |
|---|---|---|
| 1 | `A1:B2` | accepted — the control every later merge is tested against |
| 2 | `B2:C3` | overlaps #1 at `B2`: **dropped**, `W1020` |
| 3 | `A10:XFE12` | column 16 385 → **clipped silently** to `A10:XFD12` |
| 4 | `XFD12:XFD13` | overlaps #3 **only because #3 was clipped**: dropped, `W1020` |
| 5 | `A1048575:B1048580` | row 1 048 580 → clipped silently to `A1048575:B1048576` |
| 6 | `D5` | a single-cell `@ref` — `ST_Ref` admits one, and it is the degenerate range |

Row 4 is the reason the fixture exists in this shape. `XFD12:XFD13` touches `A10:XFE12` only at
`XFD12`, a cell the second merge reaches because the clip pulled the first merge's right edge back
from column 16 385 to `XFD`. So §4.7's clip has to run **before** its overlap test: the other order
leaves the accepted set holding two ranges that share a cell, which is the state the rule exists to
prevent. §4.7 lists the two rules in the opposite order and does not say which applies first — FS-01
**OPEN-34 (b)**.

`mergeCells/@count` is truthful (6) and is ignored either way: the elements are tallied, which is
the answer §3 already gives for `sharedStrings`' own count attributes (OPEN-34 (c)).

The sheet carries one cell, `A1`, which is the anchor of merge #1 — the cell §4.7 says supplies the
merged block's value and format. Nothing here asserts that: anchor semantics are the layout
module's, and FS-03 §8.9 owns merge-edge composition. The model carries ranges.

## Ground truth

**Not an oracle fixture, and it does not need to be.** Every row above is a rule FS-01 §4.7
**states in words** — the overlap drop, its warning code, and "merges are clipped to sheet limits
(clip silently)" — so the assertions are read off the FS rather than measured from Excel.

The clip is the one deviation in this module FS-01 asks for with **no report entry**, and it asks in
those words. That is why `Clipping_a_merge_to_the_grid_is_silent` asserts the absence of a warning
rather than the presence of one: a reader sharing §4.2's out-of-grid path with the cell reader would
emit `W1016` here, and the FS says not to.

Overlapping merged ranges are **forbidden by ECMA-376**, so this file is out-of-contract markup by
construction and could not have been produced by Excel. §4.7's rule is the robustness answer for a
producer that writes them anyway; the fixture is what pins that answer.

### Desktop Excel refuses this workbook, and that is declared

Ledger row: `refuses-by-design` (`spec/excel-verdicts.json`; the taxonomy is
`spec/fixtures/README.md` §1, second category). Excel 16.0.20326 will not open these bytes, and the
bisect that says why is
the unpublished oracle-probe record FS-01-merged-overlap-and-print-settings-refusals §2. There are
**three** independent causes and every one of them is a row of the table above:

- the overlap pair `A1:B2` + `B2:C3` — merges #1–#2, which is `W1020`'s whole subject;
- `A10:XFE12` — merge #3, column 16 385. Pulled back to `A10:XFD12` the same package opens;
- `A1048575:B1048580` — merge #5, row 1 048 580. Pulled back to row 1 048 576 it opens.

Replace all three with in-contract equivalents and the package opens, which is what rules out a
fourth cause hiding behind them. So the refusal is not a packaging accident and there is nothing
here to fix: each cause is a rule §4.7 states, and removing it would delete the thing being pinned.
The clip rows double as a measurement of where Excel puts the grid edge — `XFD` and row 1 048 576
open, one past either refuses — which is where FS-00 §6 puts it.

## Assertions

`tests/Rendlio.Ooxml.Tests/MergedOverlapFixtureTests.cs`:

- `The_merges_that_survive_are_the_four_the_rule_accepts` — the whole list, in document order, as
  text (`A1:B2`, `A10:XFD12`, `A1048575:B1048576`, `D5:D5`), so a range landing in the wrong slot
  cannot pass by agreeing with a per-merge expectation. Both clips are visible in it.
- `The_overlapping_merges_are_dropped_with_W1020` — two warnings, each quoting **its own `@ref`**
  as the file spells it rather than the clipped range.
- `An_overlap_that_only_exists_after_the_clip_is_still_caught` — row 4 above.
- `Clipping_a_merge_to_the_grid_is_silent` — no `W1016`, and no warning code other than `W1020`.
- `A_single_cell_ref_is_the_degenerate_range`.
- `The_dropped_merges_are_recorded_as_approximated_and_the_accepted_ones_as_rendered` — FS-00 §3
  wants the deviation recorded, not only warned about. `approximated` and not `skipped`: §7's status
  policy reserves `skipped` for "no visual impact", and the cells of a dropped merge still print,
  just not as one block.
- `The_fixture_exits_with_warnings` — exit **1**. W1020 is a *warn* and an `approximated`
  occurrence resolves to the same rung of FS-09 §4's ladder; nothing here is unsupported content.
- `Reading_the_fixture_twice_yields_the_same_merges_and_the_same_report` — FS-01 §7. The overlap
  rule is the part that could drift, being order-dependent by construction.

The edges this fixture deliberately does **not** carry — a `@ref` that names no rectangle at all, a
`mergeCell` inside foreign markup, the FS-12 §5 cap — are in
`tests/Rendlio.Ooxml.Tests/MergedCellsReaderTests.cs`, because each needs markup a workbook fixture
should not be built out of or a lowered limit.

## Provenance

Hand-authored OPC package, generated by `tests/Rendlio.Ooxml.Tests/ParseFixtures.cs`
(`MergedOverlapSheetXml`) over `tests/Rendlio.Harness/ZipBuilder.cs`. Five parts —
`[Content_Types].xml`, `_rels/.rels`, `xl/workbook.xml`, `xl/_rels/workbook.xml.rels`,
`xl/worksheets/sheet1.xml`. 1.5 KB, well inside CONTRIBUTING.md's 200 KB limit.

Zip entries are written in a fixed order with every entry timestamped 1980-01-01, so repacking twice
yields identical bytes. `ParseFixtureTests.The_committed_fixture_still_matches_its_generator`
compares the committed bytes against a fresh build, so the two cannot drift apart silently.

Rebuild the bytes to look at them:

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 \
  --filter FullyQualifiedName~FixtureRegeneration
```

then review the diff and commit.

## Expectation at this milestone

Exit **1**: two `W1020`s, `F-PARSE-merged-cells` recorded `approximated` (count 2) for the drops and
`rendered` (count 4) for the merges that stand. No `unsupported` occurrence and no other warning —
in particular none for either clip.

`expected.ir.json` is deliberately absent: golden IR arrives with the layout front (FS-08 §6), and
merge geometry is FS-03 §8.9's to render.
