# LAY/drawing-extent

**Exercises:** FS-03 §4.2(e) — used-range trimming when a drawing anchor rectangle covers cells no
other clause counts — over FS-03 §14, the anchor → rectangle maths the clause is stated in terms of.

**Registered under:** `F-LAY-used-range` (FS-03 — "used-range trimming") and, since RE-784,
`F-LAY-shape` (FS-03 §14 — "DrawingML autoshape (`xdr:sp`) drawn in its anchor rectangle").
This directory minted neither: the first is what it was written for — no ink lands in these four
anchor rectangles, and §4.2(e) is a rule about which rectangle is printed rather than about a
construct that is or is not rendered — and the second lists it because `drawing1.xml` already
carries two `xdr:sp` beside its two `xdr:pic`, so the construct RE-784 named is in these committed
bytes. Since RE-1162 phase 4a the layer draws an `xdr:sp`, and it writes an `F-LAY-shape`
occurrence for each of these two at `rendered` — which FS-09 §3 drops from a convert-mode report
and a diagnose keeps since RE-1434 gave it the layer's grade (FS-09 §5). The two are asserted where
every drawing fixture's frames are, beside the layer's own report
(`Rendlio.Layout.Tests.DrawingLayerClassifyTests`, `Rendlio.Engine.Tests.WorkbookInspectionTests`),
and by none of this directory's own assertions. What would move this
directory's golden is a fill or a line on either rectangle, not the arrival of a painter; the
paragraph under **Expectation** below states why the bytes as they stand emit no op.

## Intent

One sheet, `Frames`. The sibling fixture [`LAY/used-range-cf`](../used-range-cf/README.md) states
clause (d) the same way and says outright that it cannot state (e); this is the workbook that can,
and it states nothing else. Its whole subject is one difference:

| §4.2(e) answered by | print rectangle | pages |
|---|---|---|
| `NoDrawingFacets` — the fixed point, before any drawing part is opened | **`C4:D5`** | 1 |
| `DrawingAnchorBounds` — FS-03 §14 over the sheet's frames | **`A2:M16`** | 2 |

That A/B *is* the assertion. §4.2(e) is not a rectangle a reader can derive from `sheetData` — it is
whatever §14 resolves the anchors to — so the claim worth making is that swapping the seam, and
nothing else, moves the answer. The committed `expected.ir.json` is the **wired** arm, so the page
count is in the golden too: `A2:M16` is 13 columns of 56.25 pt = 731.25 pt, wider than a US Letter
portrait body, so §6.3 cuts it into two column strips. A run that dropped clause (e) would emit one
page and a different byte for every op on it.

## The sheet

Two cells with a value, no cell-level `@s` anywhere, no merge, no conditional formatting. So
clauses (a)–(d) can answer only `C4:D5`, whatever order §4.2 asks them in, and every edge of the
wider rectangle belongs to a frame.

| ref | what the cell is | (a)–(d) | (e) |
|---|---|---|---|
| `C4` | inline string `Alpha` | **yes**, (a) | – |
| `D5` | `<v>7</v>` | **yes**, (a) | – |

## The grid is stated, not measured

`cols` covers columns 1–40 at `width="10.7109375"`, which is the number
[`LAY/col-width-mdw`](../col-width-mdw/README.md) pins: with the Normal face's MDW at 7 px, FS-03
§2.2 takes it to 75 px and then to **56.25 pt exactly**. `sheetFormatPr/@defaultRowHeight="20"` makes
every row 20 pt (§3.1).

That is deliberate and it is what makes the fixture an assertion about §14 rather than about a font.
An `xdr:ext` is an absolute size in EMU, so which cells a one-cell or absolute anchor covers is a
function of the column widths and row heights it is resolved against; a fixture that left those to
the Normal font's metrics would re-baseline on any change to FS-06 §5 and would be asserting a
measurement wearing an anchor's clothes. With the grid stated, `colX(n) = (n − 1) × 56.25` and
`rowY(n) = (n − 1) × 20`, and every number below is arithmetic.

## The frames

`xl/drawings/drawing1.xml` carries one anchor of each kind §14 names, plus a hidden one. Each of the
three visible frames owns at least one edge of the answer, so no two of them can cover for each
other:

| # | anchor | markup | `frameRect` (pt) | cells | owns |
|---|---|---|---|---|---|
| 1 | `xdr:twoCellAnchor` | from `col=10 row=7`, to `col=13 row=11`, all four offsets `0` | x ∈ [562.5, 731.25), y ∈ [140, 220) | **K8:M11** | the right edge (column M) |
| 2 | `xdr:oneCellAnchor` | from `col=9 row=1`, `ext cx="1428750" cy="762000"` (112.5 × 60 pt) | x ∈ [506.25, 618.75), y ∈ [20, 80) | **J2:K4** | the top edge (row 2) |
| 3 | `xdr:absoluteAnchor` | `pos x="0" y="3556000"`, `ext cx="714375" cy="508000"` (0, 280 pt; 56.25 × 40 pt) | x ∈ [0, 56.25), y ∈ [280, 320) | **A15:A16** | the left edge (column A) and the bottom edge (row 16) |
| 4 | `xdr:twoCellAnchor`, `cNvPr/@hidden="1"` | from `col=25 row=29`, to `col=30 row=39` | x ∈ [1406.25, 1687.5), y ∈ [580, 780) | **Z30:AD39** | nothing — see *Hidden frames* |

`xdr:col` and `xdr:row` are 0-based in the markup and 1-based in the model, which is the `+ 1` the
table's second and fourth columns differ by.

Frame 3 is the one no shortcut could place: an absolute anchor names no cell at all, so the only way
to `A15:A16` is through §14's cumulative offsets. Frame 2 is the one that needs a *size* resolved
against those offsets rather than a second cell reference.

### The boundary — FS-03 OPEN-49

Frame 1's `xdr:to` names `col=13` (column **N**, 1-based 14) and `row=11` (row **12**) with both
offsets `0`, and the frame covers **M11** and not N12. That is the half-open reading: a cell spans
`[left, left + width)`, so a rectangle that stops exactly where column N begins does not reach it.
It is not a corner case — Excel writes every `twoCellAnchor` this way, naming the column *after* the
last one covered — and the closed reading would widen every anchored picture in every workbook by
one column and one row. §4.2(e) says "intersects" and states nothing about a zero-area overlap, so
FS-03's Open-decisions table carries the row, the alternative reading, and the probe that would
settle the degenerate half of it.

### Hidden frames — FS-03 OPEN-50

Frame 4 is anchored at `Z30:AD39`, which is seventeen columns and twenty-three rows past the answer.
It is **read** — `DrawingReader` returns four frames and the fourth's `Hidden` is set — and it
contributes nothing, which is what makes the exclusion a decision rather than a reader that dropped
an anchor it did not understand. §14 states no rule for `cNvPr/@hidden`; the row records the reading
implemented ("a hidden frame covers no cell") and the two-workbook probe that would confirm it.

### Base row heights — FS-03 OPEN-51

§14's second bullet says a two-cell anchor's rectangle tracks row sizing "including auto-grown rows",
and §4.2(e) runs before §4 has chosen a range for §3.2 to have grown rows over. This sheet states
`@defaultRowHeight` and holds two single-line cells, so §3.2 grows nothing and the two readings
coincide here — the fixture cannot separate them and does not claim to. The row says what can move
and what cannot.

## Provenance

Hand-authored OPC package, **not produced by Excel**. It is generated by `LayoutFixtures.Workbook`
in `tests/Rendlio.Layout.Tests/LayoutFixtures.cs`, nine parts: `[Content_Types].xml`, `_rels/.rels`,
`xl/workbook.xml`, `xl/_rels/workbook.xml.rels`, `xl/worksheets/sheet1.xml`,
`xl/worksheets/_rels/sheet1.xml.rels`, `xl/drawings/drawing1.xml`,
`xl/drawings/_rels/drawing1.xml.rels`, `xl/media/image1.png` and `xl/styles.xml`. There is
deliberately **no theme part** — nothing here names a theme colour, and `spec/fixtures/README.md` §3
records that four of the tree's five hand-written themes were schema-incomplete and Excel refused
every package carrying one.

Zip entries are written in a fixed order with every entry timestamped 1980-01-01, so repacking twice
yields identical bytes;
`LayoutFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces` compares the
committed bytes against the generator on every run.

**The sheet is declared as a model and the workbook is written from it** — the four frames, their
anchors and their `cNvPr` attributes included. Nothing is transcribed twice, so the package a reader
opens and the declaration cannot come apart. The assertions then run over a **parsed** model
(`LayoutFixtureRun.Read`), not over the declaration, so the reader, the relationship resolution and
§14's arithmetic are one claim rather than three.

`xl/media/image1.png` is a 69-byte 1 × 1 truecolor PNG, embedded by both `xdr:pic` frames through
the same `r:embed`. One part for two pictures is the case FS-01 §2.1's media pass is written for,
and a pass-through payload so that no `F-IMG-*` occurrence is added to this fixture's report. Each
frame's `xdr:spPr/a:xfrm` is a placeholder — one 9 525-EMU pixel at the origin — that deliberately
disagrees with the anchor above it: §14 resolves an anchor and never a shape transform, and a
fixture whose `a:xfrm` happened to match its anchor could not tell a reader that read the right
element from one that read the wrong one.

**No Excel ground truth is claimed for the assertions and none is needed** for the rectangles above:
§14 states the arithmetic outright and every assertion is that arithmetic applied to this package's
own anchors. The places the FS is silent that these rectangles turn on are OPEN-49 and OPEN-50, and
both are recorded as rows rather than asserted as Excel behaviour. (§14's other two silences are
recorded too and neither is reachable from this package: OPEN-51 because nothing here grows a row,
and OPEN-52 because every column of this sheet has width and every row has height.) What desktop Excel does with the bytes is recorded
separately in [`spec/excel-verdicts.json`](../../../excel-verdicts.json).

## Excel verdict

**`opens`** — observed 2026-11-27 by a `tools/fixture-verdicts -- probe` run against desktop Excel
**16.0.20326**, and recorded as this fixture's row in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json). That is the observation worth having for
this package in particular: three anchor kinds in one drawing part, a `cNvPr/@hidden="1"` frame, and
two `xdr:pic` elements sharing one media part are exactly the shapes a repair would rewrite, and a
repaired package would take §4.2(e)'s whole subject with it.

**That verdict is a load observation and nothing more — no Excel page count is stated anywhere in
this directory.** The "pages" column above is *this engine's*, derived from `A2:M16` and US Letter
portrait, and is an assertion about FS-03 §6.3 rather than about Excel. **The oracle export is still
pending:** a printed-page baseline is FS-13 §2's pinned rig, and the probe above ran on a dev
workstation, which FS-13 OPEN-2 already records is not a rig pin. When that export lands it states
Excel's page count here, and it can only confirm or move §6.3 — the rectangles themselves come from
§14's arithmetic over this package's own anchors, and the silences they turn on are OPEN-49 and
OPEN-50.

## Assertions

`tests/Rendlio.Layout.Tests/DrawingExtentFixtureTests.cs`:

1. **The A/B.** The same parsed sheet, styles and report through `PrintRegions.For` twice: with
   `NoDrawingFacets` the one rectangle is `C4:D5`, with `DrawingAnchorBounds` it is `A2:M16`, and
   both are `PrintRegionSource.UsedRange`. The difference is asserted as a difference, so a fixture
   edit that moved both arms together cannot leave it green.
2. **The model A/B.** The same sheet with `Drawings` emptied, through the *wired* seam, is trimmed
   to `C4:D5` — which rules out an implementation whose real input is something else about the
   sheet, the stated column widths above all.
3. `DrawingAnchorBounds.AnchorBounds` alone is `A2:M16` — (e)'s contribution on its own, before
   §4.2 unions it with anything.
4. **Each anchor kind on its own**, through `AnchorGeometry.Rect` and `AnchorGeometry.Cells`:
   `K8:M11`, `J2:K4`, `A15:A16`. The union cannot see a frame that resolved wrongly as long as
   another covers the same edge, so each is taken separately.
5. The hidden frame is read, is the fourth of four, and would have contributed `Z30:AD39`.
6. Both pictures' `a:blip/@r:embed` resolves to `xl/media/image1.png` through the **drawing part's**
   own relationships, and the two shapes resolve to nothing; no frame of this fixture holds a chart.
7. The wired run records `F-LAY-used-range` `rendered` once, located at the rectangle it actually
   produced (`A2:M16`) rather than at the one the control arm would have given.
8. Two independent parses produce the same rectangle (FS-03 §1, FS-00 §3 R4).

`tests/Rendlio.Layout.Tests/AnchorGeometryTests.cs` carries §14's arithmetic underneath it — the
EMU conversion, the three bullets over a synthetic grid, corner ordering, the clamp past `XFD`, the
degenerate rectangle and the anchors that state no rectangle at all.
`tests/Rendlio.Ooxml.Tests/DrawingReaderTests.cs` carries the read: the element vocabulary, groups
as one frame, `mc:AlternateContent`, a malformed coordinate, and the two relationship resolutions.

`tests/Rendlio.Engine.Tests/DrawingExtentConversionTests.cs` carries the same claim through
`ConversionEngine.Convert` instead of through the layout stage: two pages off the protocol's own
report, the two text ops at the golden's `164.4` and `268.3248`, and — as the control — this
package with its drawing removed at one page and every op exactly 112.5 pt (columns `A` and `B`) to
the left. It is a second arm and not a duplicate. The assertions above close over a Normal face the
layout suite calibrates for itself; a conversion closes over the FS-06 §1 resolver's face and
`NormalFont.SizePtOf` of these styles, and §14 resolves every anchor against grid metrics built
from that face — so a rectangle certified under one of them is not certified under the other.

## Expectation at this milestone

**`expected.ir.json` is here**, and it is the wired arm — the only arm `LayoutEngine` has, since
`SheetPaginator` passes a real `DrawingAnchorBounds`.

**Nothing in it is a drawing**, and since RE-1162 phase 4a that is a fact about these four frames
rather than about the layer. Two are `xdr:pic`. One is hidden, which nothing paints (OPEN-50). The
other is visible, and FS-03 §14.1's picture arm (RE-1248) draws it from `WorkbookModel.Media` — which
this golden's run does not fill: a layout-suite run is laid out from a parse, and FS-01 §2.1's images
module runs at MODEL, inside `Rendlio.Engine`. So here the arm grades that picture as one whose
bytes were not admitted and emits no op; a product conversion of the same workbook draws it, and a
diagnose grades it `rendered`. The other two
are `xdr:sp` rectangles stating no `a:solidFill`, no `a:ln` and no `xdr:style` at all, so FS-19
§4's last row gives them **no fill** and §5's fourth — the arm OPEN-9 measured for a frame with no
`xdr:style` whatever — **no line**: the shape painter claims them, grades them
`rendered` and emits no op — which a convert report does not print either (FS-09 §3 lists only
deviations). So the golden's two pages hold §12's layer 1 (the page fill), the body clip frame and
layer 6's two stated cells. The frames are visible in the golden only as the *extent* the pages
cover — which is the whole of what this fixture claims, and why its golden is worth having: the
second page exists because of an anchor. It gains ops on the day a layout-suite run fills the media
table, or on the day either rectangle is given a fill or a line, and every op it then gains is that
front's.

No row is grown by §3.2 (no `F-LAY-row-auto` occurrence), so **OPEN-3** cannot re-baseline it.
