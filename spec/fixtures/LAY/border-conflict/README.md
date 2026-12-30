# LAY/border-conflict

**Exercises:** FS-03 §9: §9.1's order of the fourteen styles and what decides between two equal ones, §9.2's widths and
dashes, and §9.3's rule that an edge on a page break is drawn on the page of the cell that states it.

**Registered under:** `F-LAY-borders` (FS-03 — "border conflict resolution & painting", M1).

## Intent

One A4 portrait sheet, `Conflict`: **fourteen rows × fifteen columns**, every cell blank and
carrying nothing but a `borderId` of its own.

FS-03's fixture table asks for a "14×14 conflict grid" — every **ordered** pair of the fourteen
`ST_BorderStyle` values meeting on one shared edge. Fourteen rows supply fourteen values on one side
of a conflict and fifteen columns supply fourteen *interior* vertical boundaries, so the 196 ordered
pairs are exactly the (row, boundary) cells of the grid. Cell `(i, k)` declares:

| side | style | colour |
|---|---|---|
| `right` | the **row's** style — `RowStyles[i−1]` | a **red**, `#C0{8i}00` |
| `left` | the **previous column's** style — `RowStyles[k−2]` | a **blue**, `#00{8k−8}C0` |

so the boundary between columns `j` and `j+1` in row `i` is where style `i` (arriving from the left
cell's `right`) meets style `j` (arriving from the right cell's `left`). Column A declares no `left`,
and **no cell declares a `top` or a `bottom`** — so the horizontal edge grid is empty by
construction and every op the fixture produces is a vertical edge. That keeps the golden readable
and the subject singular.

### Red is the left cell, blue is the right one

Each style gets a distinct red for its left-cell declaration and a distinct blue for its right-cell one. So on a printed
page an edge's **hue** says which of the two cells won it and its **shade** says which style did. Where the two styles
are equal the darker colour wins, and that is the blue. A `hair` line is black whatever it states.

The rows run `none`, `hair`, `dotted`, `dashDotDot`, `dashDot`, `dashed`, `thin`, `mediumDashDotDot`, `mediumDashDot`,
`mediumDashed`, `slantDashDot`, `medium`, `thick`, `double`. Where rows below one another are won by the same blue,
§9.3 step 3 makes one line of them.

### The strip boundary is deliberate

Every column is 52.08 pt and A4's Normal margins leave a 494.48 pt printable body, so nine columns fit a strip
(468.72 pt) and ten do not (520.8 pt): the fifteen columns are **two strips, A–I and J–O**, and the boundary between I
and J is a page break. The first page draws there what I states and the second what J states. Fourteen rows at 14.52 pt
are 203.28 pt and one band, so the sheet is exactly two pages.

### What is deliberately absent

- **No `top` or `bottom` on any cell**, so the `(r2−r1+2) × (c2−c1+1)` horizontal grid is built and
  found empty. Horizontal edges are pinned by tests on hand-built sheets instead (`BorderLayerTests`),
  where one edge can be read without 196 others around it.
- **No merges, no diagonals, no conditional formatting.** Each is a separate clause of §8.9 and §9, and
  putting them in the conflict grid would make one golden answer for four questions.
- **No theme part**, for the reason `spec/fixtures/README.md` §3 gives: no colour here is a theme
  colour, so a theme would add a part nothing reads.
- **No print options, no scale, no breaks.** §5's defaults are taken whole, so the page count and
  the strip boundary are functions of the widths alone.

## Ground truth

**Excel's own page.** The order, the tie, the widths and the dashes were read off its PDF of
`tools/oracle-probe/fs03-borders.py` on 2026-12-30 (build 16.0.20625), where every pair of styles meets side by side and
one above the other; FS-03 §9 holds the result.

## Excel verdict

**Desktop Excel opens it** — build 16.0.20326, recorded in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) and obtained by handing the committed
bytes to `tools/fixture-verdicts -- probe`. The only unusual thing in the package is its size: a
211-row `borders` table with a matching `cellXfs`. Every `border` states its children in
`CT_Border`'s own sequence — `left`, `right`, `top`, `bottom`, `diagonal` — which is not cosmetic:
one of the two accidents that put `STY/borders-all-styles` on `refuses-undeclared` was a `border`
stating its children out of that sequence (`spec/fixtures/README.md` §3), and Excel refuses such a
package outright rather than repairing it. Nothing else here is out of contract.

## Assertions

`tests/Rendlio.Layout.Tests/BorderConflictFixtureTests.cs`, over the model FS-01 builds from the
committed bytes:

1. The sheet is **two strips of one band** and the strip boundary falls between **I and J**.
2. On every edge of every row of both pages there is **the one colour §9.1 picks** and no other, from the ranks written
   down in the test by hand; on the two sides of the page break each page has its own cell's.
3. `F-LAY-borders` is one `rendered` occurrence for the sheet, and nothing is reported beside it.
4. Two runs over the same bytes produce **byte-identical** IR.

`BorderFixtureRegeneration` additionally holds the fixture and its generator together: the committed
bytes are the generator's byte for byte, the committed golden is the canonical IR of those bytes and
is its own canonical form, the parse agrees with the declaration cell by cell and border by border,
and **every ordered pair of the fourteen styles meets on exactly one boundary** — the claim FS-03's
fixture table makes, stated as a test, because a generator that lost a row or shifted a column would
still produce a plausible golden.

`BorderPrecedenceTests` holds the rank table to the FS's own text, and `BorderStrokeTests` the widths and
the dashes to the numbers read off Excel's page.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `BorderFixtures.Workbook` in
`tests/Rendlio.Layout.Tests/BorderFixtures.cs` from the `Rendlio.Model` records the fixture is
declared as, so the workbook and the asserted model cannot come apart. Six parts —
`[Content_Types].xml`, `_rels/.rels`, `xl/workbook.xml`, `xl/_rels/workbook.xml.rels`,
`xl/worksheets/sheet1.xml`, `xl/styles.xml` — no theme part, Normal font Calibri 11, packed
**stored** rather than deflated (`spec/fixtures/README.md` §4), so repacking yields identical bytes
on any machine and under either target framework. About 53 KB, well under CONTRIBUTING.md's 200 KB limit;
the size is the 211-row style table and nothing else.

Regenerate with

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --filter FullyQualifiedName~BorderFixtureRegeneration
```

which rewrites `input.xlsx` and `expected.ir.json` together, the golden from the workbook just
written and through the real parse; then review the diff and **re-probe
`spec/excel-verdicts.json`** — changing the bytes without refreshing the ledger fails the gate with
`XLV032`.

## Expectation at this milestone

`expected.ir.json` is the canonical IR (FS-08 §6) of the workbook as laid out today: two pages, each FS-03 §12's layer 1
and the `save`/`clipRect`/`restore` frame with layer 5 inside it. The lines are `line` ops, and `slantDashDot` is a
`fillPath` op for each run. Where a dashed line does not begin where the page's pattern does, what is left of the pattern
there is a `line` op without a dash. Nothing else contributes: every `<c>` here carries a style and no value, and the
workbook states no gridlines, no fill, no rule and no drawing.

**No warning and exit 0**: nothing on the page is an approximation.
