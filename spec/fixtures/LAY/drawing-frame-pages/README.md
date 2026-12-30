# LAY/drawing-frame-pages

**Exercises:** FS-03 **§14's fourth bullet** — `frameRect` "mapped through pagination (§6) to page
coordinates", painted in **§12's layer 7** and clipped to the page body — together with §5.3's scale
applied to that layer, FS-03 ~~OPEN-51~~ (which heights the mapping is taken at) and OPEN-50 (a
hidden frame). The sibling [`LAY/drawing-extent`](../drawing-extent/README.md) states the first
three bullets and stops where the rectangle leaves sheet space; this is the workbook that carries it
onto a page.

**Registered under:** nothing new. This directory mints no feature id, because a frame nothing paints
is already reported by FS-03 §14's own pass (`F-LAY-*`, RE-1157) and what lands here is the
*projection* rather than a construct that is or is not rendered. Every frame here is a chart, and
the painter that makes layer 7 draw one is RE-1244's, which has landed: a *product* conversion of
this workbook draws chart ink on all three of its pages. The golden below composes none —
`Rendlio.Layout.Tests` does not reference `Rendlio.Charts` — so its layer 7 is **empty**, which is
itself the assertion that the seam costs nothing when nobody is composed into it. RE-1162 phase 4a's
shape painter is composed on every run and claims no frame in this workbook.

## Intent

Two sheets, five chart frames, and one question each:

| sheet | pages | what it states |
|---|---|---|
| `Straddle` | 2 | a frame cut in two by a horizontal page break, painted on both and clipped on each to **that page's part**; a second frame page 1 holds whole and page 2 does not hold at all; a third with `cNvPr/@hidden` |
| `Scaled` | 1 | §5.3's fit search at **`s = 50`**, so every coordinate and every extent of the frame is halved; and a frame **no page holds**, which is still planned once |

Every rectangle below is arithmetic over a grid the file states, so nothing here is a font
measurement — see *The grid is stated, not measured*.

## The grid is stated, not measured

Both sheets declare `cols` over columns 1–40 at `width="10.7109375"`, the number
[`LAY/col-width-mdw`](../col-width-mdw/README.md) pins: with the Normal face's MDW at 7 px, FS-03
§2.2 takes it to 75 px and then to **56.25 pt exactly**. `sheetFormatPr/@defaultRowHeight="20"` makes
every row 20 pt (§3.1). So `colX(n) = (n − 1) × 56.25` and `rowY(n) = (n − 1) × 20`.

Neither sheet states `pageSetup/@paperSize` or `pageMargins`, so §5.1 gives US Letter (612 × 792 pt)
and §5.4's Normal preset gives margins 50.4/50.4/54/54 — a **printable body of
`(50.4, 54, 511.2, 684)`**. Neither states `printOptions`, so §6.5 anchors the content block at the
body's top-left corner `(50.4, 54)` and centers nothing.

No row is grown by §3.2 on either sheet (every cell is one short line in a row of 20 pt), so this
fixture records no `F-LAY-row-auto` occurrence and **OPEN-3's provisional padding cannot re-baseline
its golden**. The OPEN-51 reading it depends on is therefore not *separated* here — see below.

## Sheet `Straddle` — the page break

No print area, so §4.2 trims: cell content gives `A1:B3`, clause (e) adds the two visible frames, and
the rectangle is **`A1:D37`**.

§6.3 over that rectangle:

- **columns** 1–4 = 225 pt ≤ 511.2 → **one strip**;
- **rows** 1–37 = 740 pt > 684 → band 1 is rows 1–34 (680 pt; 35 rows would be 700) and band 2 is
  rows 35–37 (60 pt) → **two bands**.

So the horizontal break falls at sheet y = **680**, and it is one §6.3 put there rather than one the
file asked for — there is no `rowBreaks` element in this package.

### The frames

`xl/drawings/drawing1.xml`, in document order:

| # | anchor | markup | `frameRect` (sheet pt) |
|---|---|---|---|
| 1 | `xdr:twoCellAnchor` | from `col=2 row=29`, to `col=4 row=37`, all four offsets `0` | `(112.5, 580, 112.5, 160)` |
| 2 | `xdr:absoluteAnchor` | `pos x="0" y="508000"`, `ext cx="714375" cy="508000"` | `(0, 40, 56.25, 40)` |
| 3 | `xdr:twoCellAnchor`, `cNvPr/@hidden="1"` | from `col=25 row=59`, to `col=30 row=69` | — not resolved; see *Hidden frames* |

`xdr:col`/`xdr:row` are 0-based in the markup and 1-based in the model, which is the `+ 1` between
this table's second and third columns: frame 1 is `C30` → `E38`.

### The page rectangles, derived

For a page, §14's fourth bullet is

```
pageRect = (frameRect − sliceOrigin) × s/100 + bodyOrigin
```

then intersected with the page's own body slice, which is what decides *whether* the frame is drawn
here at all. What the `clipRect` cuts it to is the region's block ∩ §5.4's printable body, and never
the frame's own rectangle (FS-19 §10.1). Neither page of this sheet repeats a title band, so each
page opens exactly one region whose block **is** its body slice — the two readings give the same
rectangle in every row below — and `bodyOrigin` is the block origin `(50.4, 54)` with `s/100` at 1.

**Page 1** — slice rows 1–34, columns 1–4. `sliceOrigin = (0, 0)`; the slice is 225 × 680 pt at
`(50.4, 54)`, i.e. y ∈ [54, 734).

| frame | mapped | ∩ slice ∩ body | painted |
|---|---|---|---|
| 1 | `(162.9, 634, 112.5, 160)` → y ∈ [634, 794) | y clipped at the slice's 734 | **`(162.9, 634, 112.5, 100)`** |
| 2 | `(50.4, 94, 56.25, 40)` | wholly inside | **`(50.4, 94, 56.25, 40)`** |

**Page 2** — slice rows 35–37, columns 1–4. `sliceOrigin = (0, 680)`; the slice is 225 × 60 pt at
`(50.4, 54)`, i.e. y ∈ [54, 114).

| frame | mapped | ∩ slice ∩ body | painted |
|---|---|---|---|
| 1 | `(162.9, −626, 112.5, 160)` → y ∈ [−626, 114) | y clipped at the slice's 54 | **`(162.9, 54, 112.5, 60)`** |
| 2 | y ∈ [−586, −546) | no overlap | **nothing** |

**100 + 60 = 160**, which is the frame's whole height — so the two pages *partition* it rather than
each carrying a copy of the overlap. That is the assertion this fixture exists for, and it is exactly
what distinguishes clipping to the page's own slice from clipping to the printable body alone: the
body is 684 pt tall and the block is 680, so a layer that clipped only to §5.4's rectangle would
paint 104 pt on page 1 and repeat its last 4 pt at the top of page 2.

## Sheet `Scaled` — fit to page, and a frame no page holds

This sheet **states** `_xlnm.Print_Area` = `Scaled!$A$1:$R$5`, so §4.2 does not run at all and §4.1's
rectangle is exactly eighteen columns by five rows.

`sheetPr/pageSetUpPr/@fitToPage="1"` with `pageSetup fitToWidth="1" fitToHeight="0"`. §5.3 step 5:
the largest integer `s` in [10, 100] whose one column strip holds 18 × 56.25 = **1 012.5 pt**
against the inflated budget `511.2 / (s/100)`:

- at `s = 50` the budget is 1 022.4 pt — the area fits, one strip;
- at `s = 51` it is 1 002.35 pt — it does not, two strips.

So **`s = 50`**. `fitToHeight="0"` leaves that axis unconstrained (`sY = 100`), and `s = min(50, 100)`
is the width axis's answer alone. Five rows at 20 pt is 100 pt against a budget of 1 368 pt → one
band. **One page.**

`xl/drawings/drawing2.xml`, in document order:

| # | anchor | markup | `frameRect` (sheet pt) |
|---|---|---|---|
| 4 | `xdr:oneCellAnchor` | from `col=1 row=1`, `ext cx="2143125" cy="1016000"` (168.75 × 80 pt) | `(56.25, 20, 168.75, 80)` |
| 5 | `xdr:twoCellAnchor` | from `col=25 row=39`, to `col=27 row=43` | `(1406.25, 780, 112.5, 80)` |

Frame 4 is `B2` plus exactly three columns and four rows of this grid, so it covers `B2:D5`. Mapped
at `s/100 = 0.5` from `sliceOrigin = (0, 0)` and `bodyOrigin = (50.4, 54)`:

```
x = 50.4 + 56.25 × 0.5 = 78.525     w = 168.75 × 0.5 = 84.375
y = 54   + 20    × 0.5 = 64         h = 80     × 0.5 = 40
```

→ **`(78.525, 64, 84.375, 40)`**, and the transform the painter is handed reports `Scale = 0.5`
itself, which is what a real painter multiplies its font sizes and stroke widths by (§5.3's closing
paragraph).

Frame 5 is anchored at `Z40:AB44`, outside the stated print area. Because §4.2 does not run for a
sheet that states one, **nothing widens the range to reach it**: no page holds it and it is painted
zero times. It is still **planned** — once, like every other frame — which is the FS-00 §3 R2 half of
the seam: the report a chart's content owes is owed by the decision to draw it, not by pagination's
answer about where it landed.

## Hidden frames — FS-03 OPEN-50

Frame 3 carries `cNvPr/@hidden="1"` and is **neither planned nor painted**. It is deliberately a
*chart* frame — the one kind the painter at this seam does claim — so what the assertion shows is the
hidden test rather than the switch falling through to its default arm. It is also anchored at
`Z60:AE70`, **twenty-two columns and twenty-three rows** past the answer — `Z` is column 26 against
`D`'s 4, and row 60 is 23 past row 37.

If OPEN-50's reading inverted, the sheet would not lose a rectangle by a column. Clause (e) would
take the range out to the cells that frame covers — `A1:AD69`, because its offsets are zero and so
its `to` anchor is a boundary rather than a covered cell, the same reading frame 1 gets above — and
§6.3 over `A1:AD69` is **four column strips** (30 columns at nine a strip: 9 × 56.25 = 506.25 ≤
511.2, where ten would be 562.5) and **three row bands** (69 rows at 34 a band: 34 + 34 + 1) against
today's one strip and two bands. The page count would say so before any rectangle was compared.

## Base versus grown row heights — FS-03 ~~OPEN-51~~

The row is **resolved** and §14 now carries both sentences: §4.2(e)'s anchor → *cell* mapping at
§3.1's base heights, the fourth bullet's anchor → *page* mapping at the grown heights the paginated
grid carries. **This fixture does not separate the two readings and does not claim to** — no row of
either sheet is a §3.2 candidate, so the two coincide here, which is deliberate: a fixture that grew
a row would bake step 4's OPEN-3-provisional padding into these committed bytes for a reason that has
nothing to do with what it is about. The separation is pinned by executable assertion instead, in
`tests/Rendlio.Layout.Tests/DrawingLayerMetricsTests.cs`, over a hand-built sheet with one grown row.

## Provenance

Hand-authored OPC package, **not produced by Excel**. Generated by `LayoutFixtures.Workbook` in
`tests/Rendlio.Layout.Tests/LayoutFixtures.cs`, eighteen parts: `[Content_Types].xml`,
`_rels/.rels`, `xl/workbook.xml`, `xl/_rels/workbook.xml.rels`, `xl/worksheets/sheet1.xml`,
`xl/worksheets/sheet2.xml`, then per sheet `xl/worksheets/_rels/sheetN.xml.rels`,
`xl/drawings/drawingN.xml` and `xl/drawings/_rels/drawingN.xml.rels`, then
`xl/charts/chart1.xml` … `chart5.xml` and `xl/styles.xml`. There is deliberately **no theme part**
— nothing here names a theme colour, and `spec/fixtures/README.md` §3 records that four of the
tree's five hand-written themes were schema-incomplete and Excel refused every package carrying one.

Zip entries are written in a fixed order with every entry timestamped 1980-01-01, so repacking twice
yields identical bytes;
`LayoutFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces` compares the
committed bytes against the generator on every run.

**The sheets are declared as a model and the workbook is written from them** — the five frames, their
anchors, their `cNvPr` attributes and the relationship each `c:chart` resolves through included.
Nothing is transcribed twice, so the package a reader opens and the declaration cannot come apart.
The assertions then run over a **parsed** model (`LayoutFixtureRun.Read`), not over the declaration,
so the reader, the relationship resolution, §14's arithmetic and §6's pagination are one claim rather
than four.

The five `xl/charts/chartN.xml` parts are one chart: a clustered `c:barChart` over three cached
values, with its two axes, `c:autoTitleDeleted` and no legend. The same on purpose — what this
fixture is about is where a frame lands on a page, and five charts that differed would be five parts
saying one thing. Only their `c:f` differs: it names `$B$1:$B$3` of the sheet the chart is anchored on.
It has to name the sheet. Desktop Excel drops a `c:f` without one and draws the cached values,
whatever the cells say (build 16.0.20625, 30 December 2026). Each `xdr:graphicFrame`'s `xdr:xfrm` is
a placeholder at the origin with a zero extent, for the same reason `LAY/drawing-extent`'s `a:xfrm`
is: §14 resolves an **anchor** and never a frame transform, and Excel recomputes the element from
the anchor on open.

**No Excel ground truth is claimed for the rectangles above and none is needed.** §14's fourth
bullet, §5.3 and §6.3 state the arithmetic outright, and every number in this file is that arithmetic
applied to this package's own anchors and this sheet's own stated grid. The one place the FS was
silent that these rectangles turn on is OPEN-51, and it is resolved in FS-03 rather than asserted as
Excel behaviour; OPEN-50 and OPEN-30 are recorded rows this fixture leans on rather than rulings it
takes. What desktop Excel does with the bytes is recorded separately in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json).

## Excel verdict

See this fixture's row in [`spec/excel-verdicts.json`](../../../excel-verdicts.json) — a **load**
observation and nothing more. It is worth having for this package in particular: five
`xdr:graphicFrame` elements across two drawing parts, five chart parts reached through the drawings'
own relationships, an `absoluteAnchor`, a `cNvPr/@hidden="1"` frame and a `pageSetUpPr/@fitToPage`
sheet are exactly the shapes a repair would rewrite, and a repaired package would take this
fixture's whole subject with it.

**No Excel page count is stated anywhere in this directory.** The "pages" column above is *this
engine's*, derived from §4, §5.3 and §6.3, and is an assertion about those sections rather than about
Excel. The oracle export that would state Excel's own is FS-13 §2's pinned rig and is still pending;
when it lands it can confirm or move §6.3 and §5.3, and the frame rectangles would follow it, because
they are stated relative to whatever slice §6 produced.

## Assertions

`tests/Rendlio.Layout.Tests/DrawingFramePagesFixtureTests.cs`, over a fake
`IChartFramePainter` that paints exactly one `fillRect` covering the clip it is handed — so what §14
computed is readable off the IR as a rectangle rather than inferred from a chart:

1. **The page counts.** `Straddle` 2, `Scaled` 1, three pages in the document. Every rectangle below
   is stated per page, so this is pinned first.
2. **The straddling frame on both pages**, at the two rectangles derived above, and their heights sum
   to the frame's own 160 pt.
3. **The absolute frame on page 1 and on no other**, by rectangle and by count.
4. **Half size on the fit sheet**, and `FrameTransform.Scale` is `0.5`.
5. **Each painted frame is wrapped in its own `save`/`clipRect`/`restore`**, and the clip is the
   rectangle the frame was painted into.
6. **Layer 7 follows layer 6**, and the two frames of page 1 appear in the drawing part's document
   order — observable here as x 162.9 before x 50.4, which no ordering by anchor, rectangle or name
   would produce.
7. **The hidden frame is neither planned nor painted**, and it is really there to have been skipped.
8. **Planned once per frame, including the one no page holds**; the straddling frame is *painted*
   twice and the off-page frame zero times.
9. **The plan request carries the rectangle in sheet points** — the absolute frame's `(0, 40, 56.25,
   40)` has no body offset in it — **and FS-09 §2's location**, which for an `absoluteAnchor` is the
   sheet and the frame name with no `ref`.
10. **A painter that paints nothing leaves the page exactly as no painter does**, compared as
    canonical bytes: not an empty `save`/`restore` pair.

`tests/Rendlio.Layout.Tests/DrawingLayerMetricsTests.cs` carries the seam's own arithmetic
underneath: OPEN-51's two readings, the transform's composition, and the intersection rule.

## Expectation at this milestone

**`expected.ir.json` is here, and it is the run with no chart painter composed** — which is every
run `LayoutEngineRun` makes, since its `Inputs` defaults `chartPainter` to null. It is no longer
every run of the *product*: `WorkbookConversion` composes FS-05's painter (RE-1244), and a conversion
of this workbook draws chart ink on all three pages. The golden's three pages hold §12's layer 1, the
body clip frame and layer 6's cells, and **nothing in layer 7**.

That is not a placeholder. It is the claim that the seam is free when nobody is behind it: a frame
considered and declined emits no op at all, so this golden is what a painter has to move *on purpose*.
All three have landed and none moved it — RE-1162 phase 4a's shape painter is composed on every run
and this workbook anchors no shape, RE-1244's chart painter is `Rendlio.Engine`'s composition rather
than this assembly's, and RE-1248's picture arm is composed on every run too and this workbook
anchors no picture.
