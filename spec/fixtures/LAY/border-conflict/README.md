# LAY/border-conflict

**Exercises:** FS-03 §9 whole — §9.1's fourteen-rank precedence table and its equal-rank tie-break,
§9.2's stroke geometry (width, dash array, `double`'s pair of offsets), and §9.3's painting
algorithm: the two edge grids, the ≤2-cell gather, the coalescing of collinear edges that share a
stroke, and step 5's rule that an edge on a strip boundary is drawn on **both** adjacent pages.

**Registered under:** `F-LAY-borders` (FS-03 — "border conflict resolution & painting", M1).

**This fixture is the discovery vehicle for FS-03 OPEN-9 and the family carrying OPEN-10.** Both
rows are open measurements of desktop Excel, and both are stated as tasks under
[Ground truth](#ground-truth) below. Nothing in this directory is an oracle reading yet.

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

### Red is the left cell, blue is the right one — and that is the OPEN-9 instrument

Each style gets a distinct red for its left-cell declaration and a distinct blue for its right-cell
one. So on a printed page an edge's **hue** says *which of the two cells won it* and its **shade**
says *which style did*. §9.1's vertical tie-break — "for a vertical edge the **left** cell wins" —
is therefore visible to the eye as a **red** edge at the one boundary per row where the two styles
are equal, and a zoomed print of this one sheet answers both halves of OPEN-9 without a second
workbook.

### The rows ascend §9.1's rank, so the coalescing is load-bearing

`RowStyles` runs `none`, `hair`, `dotted`, `dashDotDot`, `dashDot`, `dashed`, `thin`,
`mediumDashDotDot`, `mediumDashDot`, `mediumDashed`, `slantDashDot`, `medium`, `thick`, `double` —
**ascending rank**, rank 0 first and rank 13 last. At boundary `j` the left cell declares style `i`
and the right cell style `j`, so the winner is:

- **blue** (the right cell) for every row `i < j`;
- **red** (the left cell) at row `i = j`, which is the equal-rank tie; and
- **red** for every row `i > j`.

The blue rows above `j` therefore share a style *and* a colour, and §9.3 step 3 collapses them into
**one** op whose length is exactly `j−1` rows. The golden's shape is thus an encoding of the rank
order itself: reorder §9.1's table and the collapse moves and `expected.ir.json` fails. That is the
property the row's "never reorder it to make output look right" discipline needs in order to bite.

Column O's right-hand side is the sheet's own outer boundary — the `≤2` in §9.3 step 2's "the ≤2
adjacent cells" — where thirteen rows each win in a *different* red and nothing coalesces.

### The strip boundary is deliberate

MDW 7 makes every column 48 pt and A4's Normal margins leave a 494.48 pt printable body, so ten
columns fit a strip (480 pt) and eleven do not (528 pt): the fifteen columns are **two strips, A–J
and K–O**, and the boundary between J and K is a strip boundary. §9.3 step 5 draws it on **both**
pages, and because the gather reaches one cell outside the slice on every side, both pages compute
the *same* winner for it — which is the whole reason step 5 can be satisfied without the two pages
disagreeing. Fourteen rows at 15 pt are 210 pt and one band, so the sheet is exactly two pages.

### What is deliberately absent

- **No `top` or `bottom` on any cell**, so the `(r2−r1+2) × (c2−c1+1)` horizontal grid is built and
  found empty. Horizontal edges and the upper-cell tie-break are pinned by targeted tests on
  hand-built sheets instead (`BorderLayerTests`), where one edge can be read without 196 others
  around it.
- **No merges, no diagonals, no conditional formatting.** Each is a separate clause of §9 with its
  own unstated corners — §8.9's perimeter mapping (FS-03 OPEN-29), step 4's diagonals, §9.1's CF
  gather — and putting them in the conflict grid would make one golden answer for four questions.
- **No theme part**, for the reason `spec/fixtures/README.md` §3 gives: no colour here is a theme
  colour, so a theme would add a part nothing reads.
- **No print options, no scale, no breaks.** §5's defaults are taken whole, so the page count and
  the strip boundary are functions of the widths alone.

## Ground truth

**No Excel measurement is claimed for the assertions, and this is the one LAY fixture where that is
a *deferral* rather than a non-question.** §9.1's rank order and tie-break are normative for
determinism — FS-03 §9.1 says so in as many words — and §9.2's numbers are provisional under
OPEN-10 with the section's own heading admitting it. So the assertions are the FS applied to these
211 border records, and what the fixture adds is a workbook that is *ready to be printed* the day
someone has Excel and a zoom control.

### OPEN-9 — border precedence: the rank order, and Excel's real tie-break

**Task.** Open `input.xlsx` in desktop Excel, print the `Conflict` sheet to PDF, and read the two
pages at high zoom. For each of the fourteen interior boundaries record, row by row, the **hue** of
the edge that printed (red = the left cell won, blue = the right cell won) and its **shade** (which
style won).

Two things fall out of that reading:

1. **The rank order.** Under §9.1 as shipped, boundary `j` is blue for rows above `j` and red from
   row `j` down. Any other pattern is a different total order, and the transition row of each
   boundary names the pair that disagrees.
2. **The tie-break.** Row `i = j` of each boundary is the equal-rank case. §9.1 states the left cell
   wins, so all fourteen must print red. A blue one is Excel preferring the right cell, and the
   fourteen diagonal cells are fourteen independent readings of the same question.

**Fallback until then (shipped):** §9.1's published order and both tie-breaks exactly as the section
prints them — `BorderPrecedence.Table` is those fourteen rows and nothing else, and
`BorderPrecedence.Winner` applies the near-side preference. **The FS row is amended only by the
discovery PR;** a coding change that reordered the table to make output look better would replace a
documented order with an undocumented one, and this fixture's golden would then agree with the
change instead of catching it.

### OPEN-10 — the dash patterns, and slantDashDot's slant

**Task.** From the same print, sample each of the eight dashed styles and `slantDashDot` at high
zoom and measure the on/off run lengths in points, plus the drawn width of each weight class. The
grid's rows are one style each, so a single page carries every style at a known y.

**Fallback until then (shipped):** §9.2's provisional arrays, and all of them behind **one data
seam** — `BorderStroke.Widths` and `BorderStroke.Dashes` — so the rig's answer lands as a data edit
to two tables with the FS's own prose beside them, not as a hunt through the painter. Same
discipline as above: the numbers are the document's, and none of them may be tuned to taste.
`slantDashDot`'s slant hatching is **not** reproduced (§9.2 states the approximation), so every cell
that draws one records `F-LAY-borders` at `approximated` — the honest-flag path of FS-09, not a
warning, because §9 defines no `W3xxx` row.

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

1. The sheet is **two strips of one band** and the strip boundary falls between **J and K**.
2. Every op inside the body clip is a **vertical** border line — the horizontal grid is empty, as
   the declaration says.
3. Per page, the strokes on each of its own boundaries are **exactly** the ones §9.1 picks, with the
   §9.3 step 3 collapse: one op per (colour, row-span) run, each shared edge appearing **once**.
4. The **strip-boundary** edge is drawn on both pages, with the same strokes on each — §9.3 step 5.
5. `slantDashDot` is recorded `approximated` **per cell**, and the faithfully drawn styles earn one
   `rendered` occurrence for the sheet.
6. Two runs over the same bytes produce **byte-identical** IR — FS-00 §3 R4's determinism, at the one
   layer with an emission order to get wrong.

`BorderFixtureRegeneration` additionally holds the fixture and its generator together: the committed
bytes are the generator's byte for byte, the committed golden is the canonical IR of those bytes and
is its own canonical form, the parse agrees with the declaration cell by cell and border by border,
and **every ordered pair of the fourteen styles meets on exactly one boundary** — the claim FS-03's
fixture table makes, stated as a test, because a generator that lost a row or shifted a column would
still produce a plausible golden.

The rank table and the stroke geometry are pinned against the FS text itself in
`BorderPrecedenceTests` and `BorderStrokeTests`, read out of the document rather than out of the
generator, so the fixture and the tables cannot prop each other up.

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

`expected.ir.json` is the canonical IR (FS-08 §6) of the workbook as laid out today: two pages, each
FS-03 §12's layer 1 and the `save`/`clipRect`/`restore` frame — with **layer 5 inside it**, which is
what this fixture exists to pin. Layers 2 (§7's gridlines) and 6 (§8's cell content) are
implemented; this workbook sets no `printOptions/@gridLines` and gives no cell a value — every `<c>`
here carries a style and nothing else — so neither contributes an op, and the golden holds 153
`line` ops and no `text` op. Layer 3 (§12's cell fills) is implemented as well, and no cell here
resolves to a fill that paints, so it contributes nothing either. Layer 4 — FS-04's CF geometry — is
still its own child's and slots in around it, so the golden is regenerated when it lands; layer 7 —
§14's drawing frames — is wired and draws nothing here, because no painter is composed at this
milestone and this workbook anchors no frame; the border ops themselves are stable, because the
coalescing and the emission order are the assertion target rather than a by-product.

**No warning of any kind** — §9 defines no `W3xxx` row — and exit **1** all the same. The report
carries `F-LAY-borders` twice: one `rendered` occurrence located at the sheet, and **22**
`approximated` occurrences, one per cell whose `slantDashDot` declaration won an edge (the eleven
boundaries the slanted row wins plus its trailing one, and the ten rows the slanted column wins).
FS-09 §4 makes an `approximated` occurrence on its own exit 1, with no warning needed, and FS-09 §6
keeps the first twenty locations and flags the set truncated — so the entry's
`locationsTruncated` is `true` here, and the twenty kept are the lowest in `(row, column)` order.
The exit code is the one thing about this fixture that moves if OPEN-10's measurement lets the slant
be reproduced.
