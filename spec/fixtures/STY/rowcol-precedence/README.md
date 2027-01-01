# STY/rowcol-precedence

**Exercises:** FS-01 §6.2 — `s(cell)`, the style-index selection that runs *before* xf resolution:
which of the cell's own format, the row's `@s` and a `cols/col` span's `@style` supplies the index,
and in what order.

**Registered under:** `F-STY-xf-resolution` (FS-01 — "cellXfs/cellStyleXfs group resolution +
row/col precedence"), alongside `STY/xf-apply-flags`, which covers the *resolution* half.

## Intent

§6.2 states the selection as four lines, first match wins:

```
s(cell) = cell.@s, or 0 without one   if the sheet has the cell, a `c` element
        | row.@s                      if row.@customFormat = 1
        | colSpan.@style              if a cols/col span covering the column defines @style
        | 0
```

One workbook holds seven cells and seven places without a cell, each reaching a different line of that
ladder or a different way of *not* reaching one. Four `cellXfs` entries stand behind them: `CELL`, `ROW`,
`COL` and the default, each of the first three with a number format and a fill of its own. The number
format says which one a cell has; the fill shows it on the page also where there is no cell.

| place | markup around it | selected `cellXfs` |
|---|---|---|
| `A1` | cell `@s=1`, row `customFormat="1" s="2"`, col `style="3"` | **1** (CELL) |
| `B1` | cell **without** `@s`, row `customFormat="1" s="2"`, col `style="3"` | **0** (default) |
| `C1` | cell `@s="0"` written out, row `customFormat="1" s="2"`, col `style="3"` | **0** |
| `D1` | no cell, row `customFormat="1" s="2"`, col `style="3"` | **2** (ROW) |
| `E1` | no cell, row `customFormat="1" s="2"`, the covering `col` span states no `@style` | **2** (ROW) |
| `A2` | cell without `@s`, row states `s="2"` but no `@customFormat`, col `style="3"` | **0** |
| `D2` | no cell, row states `s="2"` but no `@customFormat`, col `style="3"` | **3** (COL) |
| `E2` | no cell, no `customFormat`, the covering `col` span states **no** `@style` | **0** |
| `F2` | no cell, no `customFormat`, **no** `col` span covers the column | **0** |
| `A3` | cell without `@s`, row states nothing, col `style="3"` | **0** |
| `D3` | no cell, row states nothing, col `style="3"` | **3** (COL) |
| `G3` | cell without `@s`, row states nothing, no `col` span | **0** |
| `A4` | cell without `@s`, row `customFormat="1"` with no `@s` of its own, col `style="3"` | **0** |
| `D4` | no cell, row `customFormat="1"` with **no `@s` of its own**, col `style="3"` | **0** |

These are the rows worth having a fixture for:

- **`B1`, `A2` and `A3`** are cells as Excel writes them itself, mostly in pivot tables: `<c r="B1">` with
  no `@s`, in a row or a column that has a format. They print plain, like `C1`. A reader that hands them
  on as "states nothing" gives them the row's or the column's typeface, size and fill.
- **`E2`** separates "a span covers the column" from "a span covering the column defines
  `@style`". §6.2's condition is the second; a covering span that states no `@style` neither wins
  nor ends the search.
- **`D4`** separates "the row's `@s`" from "fall through to the column". A `customFormat` row that
  states no `@s` still wins the second line of the ladder — at the schema default 0 — rather than
  letting the column's `style="3"` through.

## Ground truth

**What desktop Excel prints of these bytes** (measured 2026-12-31, build 16.0.20625):
`CELL1.5` on red in `A1`, `1.5` without a fill in `B1`, `C1`, `A2`, `A3`,
`A4` and `G3`; row 1 green from `D1` to the last printed column, `B2:D3` in the column's blue, and row 4
without a fill. The sheet names no paper. On the A4 that Excel took for it, column `G` stands on a second
page; with `--default-paper a4` this engine prints the same two pages, and on Letter, which it takes by
itself, everything stands on one.

## Assertions

`tests/Rendlio.Ooxml.Tests/XfResolutionFixtureTests.cs`:

1. `The_style_index_of_a_cell_follows_section_6_2s_order` — every row of the table above, resolved
   the way a consumer will: the real worksheet pass supplies the cell or its absence, its row and the
   sheet's `cols` spans, and `StyleTable.StyleIndexFor` picks the index.
2. `The_precedence_fixture_resolves_through_its_own_style_table` — the selected index indexes the
   real `cellXfs` table read out of the same bytes, and each marker comes back as its own
   `CellFormat` **instance** (§6.2's "cached per cellXfs index (pure function)").
3. `The_precedence_fixture_is_read_in_document_order` — no **W1030** and no **W1016**: the rows and
   cells are written in ascending order, so §3's normalisation never runs and cannot be what the
   selection is reading.

`tests/Rendlio.Engine.Tests/UnnumberedCellConversionTests.cs` converts the workbook: on the page the seven
cells keep their own fill or none, and the row's and the column's stand beside them.

The case table itself lives in `StyleFixtures.PrecedenceCases`; the generator writes the sheet beside it,
and the first assertion fails for a cell the workbook does not contain as well as for a place that has one.

## Provenance

Hand-authored OPC package (not produced by Excel), generated by `StyleFixtures` in
`tests/Rendlio.Ooxml.Tests`. Six parts: `[Content_Types].xml`, `_rels/.rels`, `xl/workbook.xml`,
`xl/_rels/workbook.xml.rels`, `xl/worksheets/sheet1.xml` and `xl/styles.xml`. ZIP entries are
written in a fixed order with every entry timestamped 1980-01-01, so the bytes are reproducible;
`StyleFixtureTests` compares the committed parts against what the generator produces, part by part.
~4 KB.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FixtureRegeneration
```

There is no `expected.ir.json`: the subject is the selection, and a golden IR would pin the layout of a
page as well.
