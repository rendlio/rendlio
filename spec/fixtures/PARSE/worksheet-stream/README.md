# PARSE/worksheet-stream

**Exercises:** FS-01 §3 — the streamed worksheet pass, element by element in document order —
and §4.2's A1 reference rules, including the `W1016` skip.

**Registered under:** `F-PARSE-worksheet` (FS-01 — "streamed worksheet parse: rows, cells,
cols, sheetFormatPr").

## Intent

One worksheet holding **every element the streamed pass owns**, so a single forward read has to
get all of them right at once — which is the property a per-element unit test cannot assert.
Sibling-owned elements are present too, and must come back untouched.

| markup | what it pins |
|---|---|
| `sheetPr/tabColor` | §3: read and **ignored** — nothing on the model holds it |
| `sheetPr/pageSetUpPr/@fitToPage` | §3: "stored for print module" — carried for the print child |
| `dimension ref="A1:XFD9"` | §3: **ignored**; disagrees with the cells on purpose |
| `sheetView/@rightToLeft` | §3: the only thing read from `sheetViews`; `@tabSelected`/`@zoomScale` are not |
| `sheetFormatPr` | all four members: `15.75` pt, `customHeight`, `baseColWidth` 10, `defaultColWidth` 12.5 |
| `cols` × 2 | one span with every optional attribute, one bare `hidden` span whose width/style stay null |
| `sheetData` rows `1`, *implicit*, `4`, `3`, `9` | §3's four index rules against each other (below) |
| `c r="XFE9"` | §4.2: column 16 385 — outside the grid, **W1016**, cell skipped |
| `c/f` on `A3` | §4.5 rule 1: kind recorded, text **not** retained at M1 |
| `mergeCells`, `pageMargins`, `pageSetup` | owned by sibling children (§4.7, §4.10) and reached only because the pass reads the whole document-order tail |
| `drawing`, `legacyDrawing` | §3's last two rows: "r:id recorded" — the *streamed reader* raises no warning. The `vmlDrawing` **part** the second resolves to is a §2.2 detection, so the run carries one **W1013** (info) and one `F-LAY-comments-print` `skipped` occurrence, raised by `DetectOnlyParts` from the part graph |

### The `sheetData` shapes

Document order is rows `1`, implicit, `4`, `3`, `9`. That single sequence covers all four of
§3's index rules and keeps them separable:

1. **row 1** — explicit `@r`, cells in order. The control.
2. **implicit row** — no `@r` on the row and none on either cell, so the row is `2` and the
   cells are `A2`/`B2` from "previous + 1". §3 calls this "ordinary, in-contract input" that is
   **never** warned about.
3. **row 4** — cells emitted `C4, A4, B4`: §3's out-of-order *cell* case.
4. **row 3** — lower than the preceding row 4: §3's out-of-order *row* case.
5. **row 9** — `XFE9` then `D9`, so a skipped cell can be told apart from a skipped row.

Cases 3 and 4 are §3's out-of-order case and together raise **one** W1030 for the sheet. Case 2
sits beside them and raises none — a reader made nervous by 3 and 4 would fire W1030 on the
extremely common no-`@r` shape, which is exactly the regression this fixture exists to catch.

## Ground truth

**Not an oracle fixture, and it does not need to be.** Every row above is a rule FS-01 §3 or
§4.2 **states in words**, so the assertions are read off the FS rather than measured from
Excel. Two of the shapes are out-of-contract bytes Excel refuses to open at all (§3's
out-of-order rows and cells); that refusal, and the decision to tolerate-and-warn anyway, was
measured for **OPEN-9** and lives in the unpublished oracle-probe record FS-01-open-1-6-7-9 §6 with
its own fixture, `spec/fixtures/PARSE/sheetdata-unordered/`. This fixture inherits that decision;
it does not re-derive it.

The `dimension` element disagrees with the cells deliberately, and that is a rule rather than a
measurement too: §3 says "dimension (ignored; used range computed from actual cells)". A reader
that trusted it would compute 16 384 × 9 = 147 456 used-range cells instead of 4 × 9 = 36, which
is half of FS-12's threat **T9** (`spec/fixtures/SEC/cells-cap`).

## Assertions

`tests/Rendlio.Ooxml.Tests/WorksheetStreamFixtureTests.cs`, one per row of the table above, plus:

- `The_rows_come_back_sparse_and_ascending` — `[1, 2, 3, 4, 9]`: both §4.1's sparseness and §3's
  stable-sort normalisation.
- `Every_cell_value_is_the_number_the_file_states` — the whole grid in one assertion
  (`A1=11 B1=12 A2=21 B2=22 A3=32 A4=41 B4=42 C4=43 D9=49`), so a value landing in the wrong
  cell cannot pass by agreeing with a per-row expectation.
- `A_skipped_cell_is_reported_as_skipped_rather_than_unsupported` — exit **1**: no workbook can
  address column 16 385, so nothing that would have printed was lost (§7's status policy).
- `The_used_range_is_computed_from_the_cells_and_not_from_dimension` — **36**, not 147 456.
- `Recording_the_legacy_drawing_raises_exactly_one_W1013` — the vmlDrawing *part* detection and
  its W1013 belong to `DetectOnlyParts`, and the streamed reader records the `r:id` without
  warning. Both run in this pipeline, so the fact reaches the report **once**, located on the
  part rather than on the sheet; two readers emitting one code would be two report entries for
  one fact.
- `Reading_the_fixture_twice_yields_deep_equal_models_and_identical_reports` and
  `Reading_the_fixture_under_any_current_culture_changes_nothing` (de-DE, tr-TR, ar-SA) — FS-01
  §7. Under de-DE, `@defaultRowHeight="15.75"` read through the ambient culture would become
  1 575 points and every cell value would shift with it.

**Where the r:ids land.** §3 requires the `drawing` and `legacyDrawing` `r:id`s to be recorded
and §4.1's `Sheet` record has no member for either — an FS-internal conflict, filed as FS-01
**OPEN-22** rather than resolved by inventing a public member. Until it is settled they are
carried on the reader's internal per-sheet result, which is what these assertions read.
`pageSetUpPr/@fitToPage` used to be carried the same way and no longer is: OPEN-22's print half is
closed, and the flag is now `Sheet.Print.FitToPage` (§4.10).

**What the sibling-owned tail now yields.** `The_merge_and_the_print_elements_are_parsed_where_they_sit`
reads the three elements after `sheetData` back off the model — the merge `A1:B1`, the six margins,
and `pageSetup`'s two attributes — with the elements the fixture does *not* carry still absent. That
is what proves the pass reached the tail at all: a reader that stopped at the last row would leave
every one of them empty and no other assertion here would notice. The full print carrier is
`spec/fixtures/PARSE/print-settings/`; this fixture keeps only enough of it to place the elements in
document order.

## Provenance

Hand-authored OPC package, generated by
`tests/Rendlio.Ooxml.Tests/ParseFixtures.cs` (`BuildWorksheetStream`) over
`tests/Rendlio.Harness/ZipBuilder.cs`. Not produced by Excel: two of its `sheetData` shapes are
bytes Excel refuses, so it could not be.

Eight parts — `[Content_Types].xml`, `_rels/.rels`, `xl/workbook.xml`,
`xl/_rels/workbook.xml.rels`, `xl/worksheets/sheet1.xml`,
`xl/worksheets/_rels/sheet1.xml.rels`, `xl/drawings/drawing1.xml`,
`xl/drawings/vmlDrawing1.vml`. The last two exist so the two `r:id`s resolve against parts the
package really holds rather than against nothing. 2.8 KB, well inside CONTRIBUTING.md's 200 KB limit.

Zip entries are written in a fixed order with every entry timestamped 1980-01-01, so repacking
twice yields identical bytes. `ParseFixtureTests.The_committed_fixture_still_matches_its_generator`
compares the committed bytes against a fresh build, so the two cannot drift apart silently.

Rebuild the bytes to look at them:

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 \
  --filter FullyQualifiedName~FixtureRegeneration
```

then review the diff and commit.

## Expectation at this milestone

Exit **1**, from three warnings: one W1030 (out-of-order rows and cells, normalised), one W1016
(`XFE9` skipped), and one W1013 (info) for the `vmlDrawing` part. `F-PARSE-worksheet` is recorded
`approximated` for the normalisation and `skipped` for the cell; `F-PARSE-merged-cells` is recorded
`rendered` for the merge that stands (diagnose mode only, FS-09 §3); `F-LAY-comments-print` is
recorded `skipped` for the VML part. That last warning belongs to `DetectOnlyParts` rather than to
the streamed reader this fixture is about — it is enumerated here because the fixture's claim is
what the *run* produces, not what one stage does. No `unsupported` occurrence — every cell here is
a plain number, which is the one `@t` case FS-01 §4.3's typed-value reader has not had to land yet.

`expected.ir.json` is deliberately absent: golden IR arrives with the layout front (FS-08 §6),
and pinning one now would pin a serializer this fixture is not about.
