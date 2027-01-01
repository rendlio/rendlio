# LAY/shapes-basic

**Exercises:** FS-19 §2 (the tier-1 preset table and the one preset outside it), §4 (all five fill
elements and the style-matrix ladder) and §10.2 (the two frame-level flags that keep a frame off the
page) — over FS-03 §14, the anchor → rectangle maths every frame here is placed by.

**Registered under:** `F-LAY-shape` and `F-LAY-shape-geometry-other` (FS-19). The second row is
**minted by RE-1228** and this directory is the only one in the tree that carries the construct it
names: `Cube Tier Two` states a preset outside FS-19 §2.2's tier-1 table, which is exactly what that
row is for. **RE-1162 phase 4a is the phase that evaluates a preset at all, so the occurrence is
here now** — `F-LAY-shape-geometry-other` `unsupported`, with `cube` named in the entry's `detail`
and in W4201, and nothing drawn in the frame's outline. It is the only occurrence of that row
anywhere in the tree.

## Intent

One sheet, `Shapes`, holding fifteen frames and four stated cells. It is the fixture FS-19's §2 and
§4 are asserted against, so it carries **one frame per construct** rather than a realistic drawing:
every fill element the schema admits, the style-matrix route that most real shapes take instead, an
adjust list, a dashed outline, the tier-2 preset, and the two flags.

**What is drawn at this milestone, and what is not.** RE-1162 phase 4a fills FS-03 §12's layer 7 with
FS-19 §2's geometry, §3's transforms, §4's fills, §5's lines and §6's effects, and RE-1162 phase 5
adds §7's text bodies, so thirteen of the fifteen frames are ink on the page — `Cube Tier Two` by its
body alone — and the other two are absent for §10.2's two reasons, which the table below names.
RE-1162 phase 4b replaced the one row of §4 phase 4a drew as an interim: `Gradient Rect` is §4's 32
bands now. **RE-1162 phase 6 (RE-1251) takes the final regeneration**. This sheet states no gridline
option, no cell style, no border, no data bar and no sparkline, so beside layer 7 the golden holds the
page fill, the body clip and four cells of text.

## The sheet

| ref | what the cell is | why it is there |
|---|---|---|
| `A1` | inline string `Shapes` | the sheet's only content outside the drawing part, so the printed rectangle's row 1 is a cell's and every other edge is a frame's |
| `J8` `K8` `L8` | `Alpha`, `over`, `text` | the cells `Alpha Rect` is anchored over. FS-19 §4's `a:alpha` row is about a fill a reader can see *through*, and a fill over an empty cell could not tell a reader that honoured the alpha from one that dropped it |

## The grid is stated, not measured

`cols` covers columns 1–40 at `width="10.7109375"`, the number
[`LAY/col-width-mdw`](../col-width-mdw/README.md) pins: FS-03 §2.2
takes it to **60.36 pt** on paper. `sheetFormatPr/@defaultRowHeight="20"` with `customHeight="1"` makes every
row 19.92 pt (FS-03 §3.1). So `colX(n) = (n − 1) × 60.36` and `rowY(n) = (n − 1) × 19.92`, and every
rectangle below is arithmetic — the same reason
[`LAY/drawing-extent`](../drawing-extent/README.md) states its grid.

## The frames

Fifteen, in document order — which is the order FS-19 §9.2 paints them in. Three bands of five, each
frame three columns wide and four rows tall, except the two that state their anchor another way.

The last column is what the frame earns **at RE-1162 phase 5** — the occurrence, and the W42xx code
beside it where one fires. Phase 4b moved one row of it, `Gradient Rect`'s, and phase 5 the three
rows with a text body. Where the column says the frame moves again, it names the phase. A body's
first baseline is arithmetic — the box's top on its page, plus §7.1's 3.6 pt top inset, plus FS-06
§5's 11 pt ascent of Carlito, 1950 / 2048 × 11 = 10.4736 — and each of the three bodies here is one
word on one line, at §7.1's 7.2 pt left inset.

| # | name | anchor | preset | fill | line | text | FS-19 | at phase 5 |
|---|---|---|---|---|---|---|---|---|
| 1 | `Rect Solid` | two-cell `A2:C5` | `rect` | `a:solidFill` 4472C4 | 12700 EMU, 1F3864 | `Rect` | §2, §4, §7 | drawn, body on top: one line, first baseline 73.92 + 3.6 + 10.4736 = **87.9936** on page 1; `F-LAY-shape` and `F-LAY-textbox` `rendered` |
| 2 | `RoundRect Adjusted` | two-cell `D2:F5` | `roundRect`, `adj` 30000 | solid ED7D31 | 9525 EMU | — | §2.3 rule 2 | drawn at the stated adjust; `rendered` |
| 3 | `Ellipse Dashed` | two-cell `G2:I5` | `ellipse` | `a:noFill` | 19050 EMU, `prstDash="dash"` | — | §4, §5 | stroke only, dash `[6 4.5]` = §5.1's `[4w 3w]`; `rendered`. The column cut goes through it, so it is on both pages |
| 4 | `Triangle` | two-cell `J2:L5` | `triangle` | solid 70AD47 | `a:noFill` inside `a:ln` | — | §5 | fill only — §5's "no stroke, whatever `@w` says"; `rendered` |
| 5 | `RightArrow Adjusted` | two-cell `M2:O5` | `rightArrow`, `adj1` 40000 + `adj2` 60000 | solid FFC000 | — | — | §2.3 rule 2 | drawn at both adjusts; `rendered` |
| 6 | `Star5` | **one-cell** at `A7`, `ext` 2143125 × 1016000 — `A7:C10` | `star5` | solid FF0000 | — | — | FS-03 §14 bullet 1 | drawn; `rendered`. The one outline here that does not touch all four edges of its box |
| 7 | `Gradient Rect` | two-cell `D7:F10` | `rect` | `a:gradFill`, two stops `FFFFFF` → `4472C4`, `a:lin/@ang="5400000"` | — | — | §4's banding | **banded**: 64 horizontal strips, 1.245 pt each, from white at the top to `4472C4` at the bottom — each the colour of the two stops at its band's centre, on §4's bell, and each strip's `fillPath` reaching over the strip below it, which the next band then covers (§4: no page between two bands); `approximated` + **W4202** at 64 strips. Phase 4a drew it as one interim `A2B9E2` solid |
| 8 | `Pattern Rect` | two-cell `G7:I10` | `rect` | `a:pattFill prst="pct50"` | — | — | §4's `pctN` arm | blended flat at §4.1's measured 32/64 → `808080`; `approximated` + **W4203** |
| 9 | `Alpha Rect` | **absolute** `pos` (6429375, 1524000), `ext` 2143125 × 1016000 — `J7:L10` | `rect` | solid 4472C4 with `a:alpha val="50000"` | — | — | FS-03 §14 bullet 3, §4 | drawn `4472C480` — the alpha is the rgba's own byte; `rendered` |
| 10 | `Styled Only` | two-cell `M7:O10` | `rect` | **no fill element at all** | **no `a:ln` at all** | `Styled` | §4's style matrix, §7.3's colour ladder | drawn from `fillStyleLst[2]` and `lnStyleLst[1]` at 0.5 pt, both at the reference's `accent1` (this theme's `windowText`, black); its body is white — the run states no colour, so §7.3's second rung, `fontRef idx="minor"`'s `lt1`, is the one that draws — one line, first baseline 173.92 + 3.6 + 10.4736 = **187.5936** on page 2; `F-LAY-shape` and `F-LAY-textbox` `rendered` |
| 11 | `Cube Tier Two` | two-cell `A12:C15` | **`cube`** — outside §2.2's table | solid A5A5A5 | — | `Tier 2` | §2.1, §7 | outline **not drawn**; `F-LAY-shape` `unsupported` **and** `F-LAY-shape-geometry-other` `unsupported` + **W4201**. Its body still draws, in the box §7.1 gives a preset with no text rectangle: one line, first baseline 273.92 + 3.6 + 10.4736 = **287.1936** on page 1; `F-LAY-textbox` `rendered` |
| 12 | `Hidden Rect` | two-cell `D12:F15`, `cNvPr/@hidden="1"` | `rect` | solid 000000 | — | — | §10.2 | **not drawn**; `F-LAY-shape` **`skipped`** |
| 13 | `Unprinted Rect` | two-cell `G12:I15`, `clientData/@fPrintsWithSheet="0"` | `rect` | solid 7030A0 | — | — | §10.2 | **not drawn**; `F-LAY-shape` **`rendered`** with a `detail` — the standard says it does not print |
| 14 | `Alternate Rect (a14)` | two-cell `J12:L15`, inside an `mc:AlternateContent` | `rect` | solid 00B0F0 | — | — | §1 | drawn, from the Choice branch; `rendered` |
| 15 | `Shadowed Rect` | two-cell `M12:O15`, `a:effectLst/a:outerShdw` | `rect` | solid FFFFFF | 9525 EMU, 808080 | — | §6 | shadow, fill and line drawn: the shadow is a picture of 190 × 88.8 pt behind the frame, black at 40 %, blurred over 4 pt and 3 pt away; `rendered` |

`xdr:col` and `xdr:row` are 0-based in the markup and 1-based above, which is the `+ 1` the reader
undoes. The two-cell rectangles are named by the cells they **cover**, not by the `xdr:to` the file
states: an `xdr:to` of `col=3 colOff=0` (column D, 1-based 4) ends at column C's far edge.

## Three constructs worth reading in the bytes

### `Styled Only` — the route most real shapes take

It states no fill element and no `a:ln`, and every visual property it has comes from
`xdr:style`: `a:lnRef idx="2"`, `a:fillRef idx="3"`, `a:effectRef idx="0"`, `a:fontRef idx="minor"`,
each carrying an `a:schemeClr`. FS-19 §4's table resolves `fillRef` 3 to
`a:fmtScheme/a:fillStyleLst[2]` with `phClr` substituted by that colour. The census behind FS-19 §2.2
counts 685 `xdr:style` blocks against 983 shapes and connectors, so this is the *main* path and not a
fallback — which is why the fixture carries a frame that has nothing else.

### `Alternate Rect (a14)` — the wrapper FS-01 §2.3 resolves

Written twice, in an `mc:Choice Requires="a14"` and an `mc:Fallback`. Excel draws the Choice, and so
does the engine: `a14` — Office 2010 DrawingML — is one of `OoxmlNamespaces.Understood`. **The two branches carry different `cNvPr/@name` values** (`Alternate Rect (a14)` and
`Alternate Rect`) and the Choice branch carries an `a14:compatExt`, so which branch was taken is
visible in the answer rather than only in the frame count: a reader that took the Fallback gives the
second name, and one that read past the wrapper gives both frames. Excel writes the stand-in of a form
control so in the common form (FS-03 **OPEN-53**); this one names a shape that no legacy drawing holds, and
is a shape like any other (FS-03 §14.3).

### `Cube Tier Two` — the tier-2 occurrence

`cube` is a `ST_ShapeType` value and is deliberately **not** in FS-19 §2.2's tier-1 table. Its row,
`F-LAY-shape-geometry-other`, is the only registry row in this programme whose *specified behaviour*
is the honest flag, and this frame is the only occurrence of it anywhere in the tree. It carries a
text body on purpose: FS-19 §2.1 says the outline is not drawn and the body still is, and a tier-2
frame with no text could not make that claim.

## Provenance

Hand-authored OPC package, **not produced by Excel**. Generated by `ShapeFixtures.Workbook` in
`tests/Rendlio.Layout.Tests/ShapeFixtures.cs` from the declaration in
`tests/Rendlio.Layout.Tests/ShapeCatalogue.cs`, nine parts: `[Content_Types].xml`, `_rels/.rels`,
`xl/workbook.xml`, `xl/_rels/workbook.xml.rels`, `xl/worksheets/sheet1.xml`,
`xl/worksheets/_rels/sheet1.xml.rels`, `xl/drawings/drawing1.xml`, `xl/theme/theme1.xml` and
`xl/styles.xml`.

**The theme is `STY/theme-sysclr-no-lastclr`'s, byte for byte**, and it is here because FS-19 §4's
style-matrix references read it — `a:fillStyleLst` is what `Styled Only`'s `fillRef idx="3"` resolves
into. It is the one hand-written theme in this tree desktop Excel opens; `spec/fixtures/README.md` §3
records that the other four were schema-incomplete and that Excel refused every package carrying one.

Zip entries are written stored (`ZipBuilder.BuildStored`, `spec/fixtures/README.md` §4) in a fixed
order with every entry timestamped 1980-01-01, so repacking twice yields identical bytes;
`ShapeFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces` compares the committed
bytes against the generator on every run.

**The sheet is declared as a model and the workbook is written from it** — the frames, their anchors,
their geometry, fill, line, style block and text body included. Nothing is transcribed twice, so the
package a reader opens and the declaration cannot come apart. The assertions then run over a
**parsed** model (`LayoutFixtureRun.Read`), not over the declaration, so the reader, the relationship
resolution and FS-03 §14's arithmetic are one claim rather than three.

## Open decisions this fixture turns on

| row | what it is the probe for |
|---|---|
| FS-19 **OPEN-9** | `Styled Only` states `lnRef idx="2"`, so the `idx="0"` arm — "no `a:ln` and no line style" — is stated by FS-19 and pinned by nothing here. **Resolved 2026-12-03** on an authored probe rather than on this package: both arms draw no line (the unpublished oracle-probe record FS-19-open-rows §3.2). This fixture still pins no occurrence of either. |
| FS-19 **OPEN-7** | `Gradient Rect` is the frame §4's banding is asserted over — `ShapeRenderFixtureTests` reads the 64 strips, their rectangles and their colours off the run — and the one that was scored against Excel's page with 32, 64 and 128 of them. |
| FS-19 **OPEN-39** | `Gradient Rect` reaches none of the row's nine readings — two stops, an unscaled 90° `a:lin`, `rotWithShape="1"`, no tile — which is what makes it the control the row's probes are read against. |
| FS-19 **OPEN-8** | `Pattern Rect` states `pct50`. **The reason this row gave is now wrong**: FS-19 §4 no longer treats a `pctN` preset as exact at `N/100`, because all fifty-four coverages were measured on 2026-12-03 (the unpublished oracle-probe record FS-19-open-rows §3.5) and only `pct25` and `pct50` are at their nominal value. `pct50` is 32/64, so this frame's coverage is unchanged at 0.5 — by measurement now, not by arithmetic on its name. |
| FS-03 **OPEN-50** | `Hidden Rect` is read, is the twelfth of fifteen, and extends nothing. |
| FS-03 **OPEN-52** | not reachable: every column of this sheet has width and every row has height. |

## Excel verdict

**`opens`** — observed 2026-11-29 by a `tools/fixture-verdicts -- probe` run against desktop Excel
**16.0.20326**, and recorded as this fixture's row in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) at
`223114878ba5c9b70db235c0473dd9342eeee90815690e2cec0dd0e2ff8657e4`. The package loaded with no repair
prompt.

That is the observation worth having for this package in particular. Desktop Excel checks
`CT_Shape`'s, `CT_ShapeProperties`' and `CT_TextBody`'s element sequences and repairs a package that
breaks them (RE-717), and a repaired package would take the fixture's whole subject with it — fifteen
hand-written `xdr:sp` elements, five fill elements, a style block, an `mc:AlternateContent` and an
`a:effectLst` are exactly the markup a repair rewrites. It also carries a hand-written theme, which
`spec/fixtures/README.md` §3 records as the commonest single cause of a refused fixture in this tree.

**That verdict is a load observation and nothing more — no Excel page count or rendering is stated
anywhere in this directory.** What Excel *draws* for these fifteen frames is the FS-13 §2.2 rig's to
say, and FS-19's Open-decisions table names the probe for each rule that turns on it.

## Assertions

`tests/Rendlio.Layout.Tests/ShapeFixtureTests.cs`:

1. Fifteen frames out of one part, one per declared frame — so the `mc:AlternateContent`'s two
   branches are one frame and not two.
2. Each frame's kind, `cNvPr/@name` and `@hidden` flag, in document order.
3. Each frame's anchor kind and corners, including the one-cell `ext` and the absolute `pos`.
4. **One frame of each anchor kind**, so FS-03 §14's three bullets are each reached by a real frame.
5. The `mc:AlternateContent` frame is the **Choice**, by name.
6. `Hidden Rect` is the only frame of this part whose `@hidden` is set.
7. Only the kinds layer 7 leaves undrawn are flagged before the render, which for this fixture is
   none: every frame here is an `xdr:sp` and FS-19 §11 moved all of them to the layer.
8. Two independent parses produce the same frames (FS-00 §3 R4).

`tests/Rendlio.Layout.Tests/LayGoldenTests.cs` carries the golden: that it is the canonical IR
(FS-08 §6) of these committed bytes, that it is its own canonical form, that `IrValidator` passes it,
and that two runs serialize alike.

`tests/Rendlio.Engine.Tests/WorkbookInspectionTests.cs` runs both verbs over these bytes (RE-1434):
`diagnose` and `convert` report the same `F-LAY-shape-geometry-other` `unsupported` row for
`Cube Tier Two`, the preset named in it and again in W4201, and both exit **2**. This is the package
on which the diagnose's exit code moved: the cube is its only unsupported construct, so a diagnose
that reported no frame — every one from RE-1162 phase 4a, which took these frames out of the
pre-render pass, until RE-1434 — left it at exit 0 while its conversion said 2.

## Expectation at this milestone

**`expected.ir.json` is here**, and it is the current engine's output: two pages, US Letter portrait,
holding FS-03 §12's layer 1 (the page fill), the body clip frame, layer 6's four stated cells and
**layer 7's thirteen drawn frames** — twelve outlines, and three text bodies on top of them, one of
them on a frame whose outline is not drawn.

The printed rectangle is **`A1:P16`** — sixteen columns of 60.36 pt is 965.76 pt, wider than a US
Letter portrait body, so FS-03 §6.3 cuts it into two column strips — and every edge of it bar row 1
belongs to a frame. Seven frames land on the first strip and eight on the second, `Ellipse Dashed` and
`Pattern Rect` on both because the cut goes through them, at the rectangles the
table above states; `tests/Rendlio.Layout.Tests/ShapeRenderFixtureTests.cs` derives each of those
rectangles from the anchor and the stated grid and compares it to this golden.

**RE-1162 phase 4b regenerated it** for `Gradient Rect`, and the change is a size trade worth stating
— FS-03 OPEN-12's habit for outline flattening, here for banding: the canonical IR went from
**24 305 to 48 547 bytes** and from 1 220 to 2 429 lines, the 11 `fillPath` ops becoming 42 — one
interim solid replaced by 32 rectangles of five segments each, every one but the last two strips
tall because it is drawn over the next band too. No other LAY golden moved.

**RE-1899 regenerated it** with Excel's own colours between the two stops, in 64 strips.

No row is grown by FS-03 §3.2 (no `F-LAY-row-auto` occurrence), so FS-03 **OPEN-3** cannot
re-baseline it.
