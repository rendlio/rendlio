# LAY/shape-rotation

**Exercises:** FS-19 §3 — `@rot`, `@flipH`, `@flipV` and the one case their composition order is
observable in — and FS-19 §7.5, a text body's own rotation, `@upright` and the outline route. Plus
FS-19 §10.1's page-break case: a frame cut by the column-strip break FS-03 §6.3 puts between two
pages.

**Registered under:** `F-LAY-shape` and `F-LAY-textbox` (FS-19). This directory mints neither: RE-784
minted both against FS-03 §14 and RE-1228 moved them to FS-19 and appended this fixture.

## Intent

One sheet, `Rotation`, holding **nine frames and one stated cell** on a grid of **thirteen** stated
columns. Five are `xdr:sp` with `cNvSpPr/@txBox` unset, four are text boxes — the same element with
it set, which is the only thing FS-03 §14's table splits them on — and the ninth of the nine spans the
whole grid so that FS-03 §6.3's column-strip break runs through it.

**Why thirteen columns.** 13 × 60.36 pt = **784.68 pt**, wider than a US Letter portrait body, so the
sheet paginates into two column strips — the same arithmetic
[`LAY/drawing-extent`](../drawing-extent/README.md) relies on for *its* second page. `Across The
Break` is anchored across all thirteen, so it is the fixture's own instance of FS-19 §10.1's "a frame
cut by a page break is drawn clipped on each page it reaches", and of **W4212**, the per-sheet info
code that counts them.

**Rotation and flip are template constructs.** The census behind FS-19 §2.2 found 233 `@rot`
attributes, 57 `@flipH` and 20 `@flipV` across 363 workbooks — and **232 of the 233 rotations and
every one of the flips are in the template corpus**; the bug-report half contributes a single
`@rot` and no flip at all. So this fixture's subject is real markup, and the one
case FS-19 has to guess about (the composition order) is real too.

**What is drawn at this milestone.** RE-1162 phase 4a fills FS-03 §12's layer 7 with FS-19 §2's
geometry, §3's transforms, §4's fills, §5's lines and §6's effects, and RE-1162 phase 5 adds §7's
text bodies, so every frame below is ink on the page, its body included. No frame here states a
gradient, so phase 4b's banding moves nothing in this golden, and **RE-1162 phase 6 (RE-1251) takes
the final regeneration**. Layer 4 holds data bars and sparklines, and this workbook states none.

## The grid is stated, not measured

`cols` covers columns 1–**13** at `width="10.7109375"` → **60.36 pt** on paper (FS-03 §2.2), and
`sheetFormatPr/@defaultRowHeight="20"` → 20 pt rows (FS-03 §3.1). Thirteen rather than the forty the
other four shape fixtures state, because the column count is this fixture's subject.

## The frames

Nine, in document order. Each rectangle names the cells the frame **covers**, which are
those before the `xdr:to` the file states at offset 0.

| # | name | anchor | preset | `a:xfrm` | body | FS-19 |
|---|---|---|---|---|---|---|
| 1 | `Rect 45` | `A2:C5` | `rect` | `rot="2700000"` — 45° clockwise | — | §3 |
| 2 | `Ellipse FlipV` | `D2:F5` | `ellipse` | `flipV="1"` | — | §3 |
| 3 | `Arrow FlipH` | `G2:I5` | `rightArrow` | `flipH="1"` | — | §3 |
| 4 | `Arrow FlipH Rot90` | `J2:L5` | `rightArrow` | **`rot="5400000" flipH="1"`** | — | §3, **OPEN-2** |
| 5 | `Text Rot90` | `A7:C10` | `rect`, `txBox="1"` | `rot="5400000"` | `Ninety` | §7.5 |
| 6 | `Text Rot270` | `D7:F10` | `rect`, `txBox="1"` | `rot="16200000"` | `Two seventy` | §7.5 |
| 7 | `Body Rot90` | `G7:I10` | `rect`, `txBox="1"` | **none** | `Body`, with `a:bodyPr/@rot="5400000"` | §7.5's "adds to the shape's rotation" |
| 8 | `Upright Rotated` | `J7:L10` | `rect`, `txBox="1"` | `rot="5400000"` | `Upright`, with `a:bodyPr/@upright="1"` | §7.5's "cancels it" |
| 9 | `Across The Break` | `A13:M16` | `rect` | `rot="1200000"` — 20° clockwise | `Across the break` | §10.1 |

**The anchor is the box Excel keeps, and that is not always the unturned one** (FS-03 §14.1,
FS-19 §3; measured 2026-12-29). A frame turned by 45° up to but not including 135°, or by 225° up to
but not including 315°, is anchored by the box a quarter turn makes of it: same centre, width and
height exchanged. So the five frames at 45°, 90° and 270° are drawn as 79.68 × 181.08 pt boxes and then
turned — frames 4, 5, 6 and 8 cover their cells exactly, and frame 1 leaves them at its corners only.
Frame 9's 20° is outside the bands, and its anchor is its unturned box.

## Four pairs, each of which separates two readings

**`Arrow FlipH Rot90` against `Arrow FlipH` and `Rect 45`.** A flip alone composes with nothing and a
rotation alone composes with nothing, so neither is a deviation. Frame 4 states **both**, and FS-19
§3's documented order — flip, then rotate — is a fallback the standard does not state: the two orders
put a `rightArrow`'s head in different places. It is the **only** occurrence of FS-19 **OPEN-2** in
this tree, and the only frame that records `approximated` for it once anything draws.

**`Body Rot90` against `Text Rot90`.** Frame 5 rotates the *shape*; frame 7 rotates the *body* and
leaves the shape level. FS-19 §7.5 says `a:bodyPr/@rot` **adds** to the shape's rotation rather than
replacing it, so these two are the pair that says what "adds" means when one of the two is zero.

**`Upright Rotated` against `Text Rot90`.** Identical shape rotation; frame 8 adds
`a:bodyPr/@upright="1"`, which cancels it for the body alone. A reader that ignored `@upright` would
draw the two the same way.

**`Text Rot90` and `Text Rot270`.** ±90° through FS-19 §7.5's outline route — the route the frozen IR
forces, because FS-08 §3.2 carries no transform and FS-03 §8.6 step 5 already takes it for a rotated
*cell*. This module counts those runs with **W4208**, its own per-sheet code, which mirrors FS-03's
**W3017** rather than sharing it: a reader has to be able to tell a turned cell from a turned shape.

## What each body earns, and where its first line sits

Five bodies, one line each, every run in Carlito at 11 pt. A turned body is `fillPath` outlines and
carries no baseline in the IR, so for those the table gives where the first glyph's origin lands and
which way the line reads — the body rect's centre carried by the shape's transform, and the line
turned about it by the net angle (FS-19 §7.6). All of it is arithmetic over the stated grid: a box's
centre on page 1 is `50.4 + 90.54 + (column − 1) × 60.36` across and `54 + 39.84 + (row − 1) × 19.92`
down, and Carlito's 11 pt ascent is 10.4736. §7.1's insets make the body rect of a level 181.08 × 79.68 pt
box 166.68 × 72.48 pt, and that of a box a quarter turn exchanges (79.68 × 181.08 pt) 65.28 × 173.88 pt.

| # | name | net turn | laid out across | first line | earns |
|---|---|---|---|---|---|
| 5 | `Text Rot90` | 90°, the shape's | the body rect, 65.28 pt | one `fillPath`; first glyph at (217.4064, 180.7200) on page 1, reading down | `rendered` |
| 6 | `Text Rot270` | 270°, the shape's | the body rect, 65.28 pt | one `fillPath`; first glyph at (245.5536, 246.0000) on page 1, reading up | `rendered` |
| 7 | `Body Rot90` | 90°, the body's own `@rot` | the body rect, 166.68 pt, which turns with the text (OPEN-48) — so the line begins above the shape | one `fillPath` per page; first glyph at (528.8664, 130.0200) on page 1, reading down; the frame lies across the cut, so page 2 draws the same ink 482.88 pt to the left | `rendered` |
| 8 | `Upright Rotated` | 0°: `@upright` cancels the shape's 90° | the shape's box as it stands on the page, with its insets, 166.68 pt (§7.5) | **`text`**: baseline at **187.5936** on page 2 — 54 + 119.52 + 3.6 + 10.4736 — from x = 117.96 | `rendered` |
| 9 | `Across The Break` | 20°, the shape's | the body rect, 770.28 pt | one `fillPath`, on page 1; first glyph at (89.6394, 176.9419), reading along (cos 20°, sin 20°); page 2 shows the shape 482.88 pt further left and none of its letters, so it has none | `rendered` |

**W4208 says 4**, once for the sheet: the four turned bodies' four runs. `Body Rot90`'s is on
two pages and counted once, because the count is taken from the frames and not from the pages —
FS-03 §8.6's W3017 cadence — and `Upright Rotated`'s run is `text`, which the code does not count.

## The cell

| ref | what it is | why |
|---|---|---|
| `A1` | inline string `Rotation` | the sheet's only content outside the drawing part, so row 1 of the printed rectangle is a cell's and every other edge is a frame's |

## Provenance

Hand-authored OPC package, **not produced by Excel**. Generated by `ShapeFixtures.Workbook` in
`tests/Rendlio.Layout.Tests/ShapeFixtures.cs` from the declaration in
`tests/Rendlio.Layout.Tests/ShapeCatalogue.cs`; nine parts, the list is in
[`LAY/shapes-basic`](../shapes-basic/README.md#provenance).

**The theme is `STY/theme-sysclr-no-lastclr`'s, byte for byte** — the one hand-written theme in this
tree desktop Excel opens (`spec/fixtures/README.md` §3).

Zip entries are written stored (`ZipBuilder.BuildStored`) with every entry timestamped 1980-01-01;
`ShapeFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces` compares the committed
bytes against the generator on every run.

## Open decisions this fixture turns on

| row | what it is the probe for |
|---|---|
| FS-19 **OPEN-2** | `Arrow FlipH Rot90` is the composition-order case, and the two controls beside it are what make it one. **Resolved for multiples of 90° on 2026-12-03** (the unpublished oracle-probe record FS-19-open-rows §3.10): flip, then rotate — a shape of exactly this markup prints pointing up. A flip composed with any other angle is still open. |
| FS-19 **OPEN-3** | `Text Rot90`'s body is drawn unmirrored under a rotation; the flip-with-text arm has no frame of its own here, and the row says so. **Resolved 2026-12-03** on an authored probe (the unpublished oracle-probe record FS-19-open-rows §3.10): no measured text matrix is a reflection, and a `flipV` body is turned 180° rather than mirrored. |
| FS-19 **OPEN-19** | `Across The Break` is the frame the page-edge clip is asked of, on the column-strip half of the question. **Resolved 2026-12-03** (the unpublished oracle-probe record FS-19-open-rows §3.15): the clip is the content block, and a straddling frame is drawn on both pages rather than assigned to one. |
| FS-19 **OPEN-42** | `Upright Rotated` states `@upright` in a turned shape with neither a body `@rot` nor a `@vert`, the case the standard and every reading agree on; `@upright` beside `@vert` has its frame in Excel's answer (FS-19 §7.5) and none here. |
| FS-19 **OPEN-48** | `Body Rot90` and `Upright Rotated` are the two bodies whose text stands a quarter turn from their shape: the first takes its box along when it turns, and runs out of the shape, and the second is laid out in the shape's box as it stands on the page. |
| FS-19 **OPEN-17** / **OPEN-18** | not reachable: this sheet states no print titles and no `_xlnm.Print_Area`. Both were measured on 2026-12-03 against probe workbooks that state them (the unpublished oracle-probe record FS-19-open-rows §3.14, §3.16), and OPEN-17's reading moved — a frame over a repeated band repeats on every page, clipped to the band. Neither has a committed fixture still. |

## Excel verdict

**`opens`** — observed 2026-11-29 by a `tools/fixture-verdicts -- probe` run against desktop Excel
**16.0.20326**, recorded in [`spec/excel-verdicts.json`](../../../excel-verdicts.json) at
`c42a1f95fa5637c2240520f45196a6e2a57fc2fb14f12b478e04295fb37bd5ea`. The package loaded with no repair
prompt.

Worth having for this package in particular: an `a:xfrm` carrying `@rot` and `@flipH` together is the
markup a repair is likeliest to normalise, and a normalised package would take **OPEN-2**'s whole
subject with it — this is the one fixture in the tree where a silent rewrite of one attribute pair
would leave the FS row unpinned and every test still green.

**That verdict is a load observation and nothing more — no Excel page count or rendering is stated
anywhere in this directory.** The "two pages" below is *this engine's*, derived from `A1:M23` and US
Letter portrait, and is an assertion about FS-03 §6.3 rather than about Excel.

## Assertions

`tests/Rendlio.Layout.Tests/ShapeFixtureTests.cs`: nine frames out of one part, five
`DrawingFrameKind.Shape` and four `DrawingFrameKind.TextBox` — the `cNvSpPr/@txBox` split asserted
rather than assumed — each with its declared name and anchor; none hidden; nothing flagged by the
pre-render pass, which since RE-1162 phase 5 leaves every body to the layer; and two independent
parses agreeing.

`tests/Rendlio.Layout.Tests/ShapeRenderFixtureTests.cs` carries the ink: FS-19 §11's occurrences and
its W42xx rows, both derived from the declaration by §2–§7's own rules rather than transcribed —
five `F-LAY-textbox` `rendered` occurrences, four for the text boxes and one for `Across The Break`,
an autoshape whose body is just as much §7's — the geometry each frame lands at, derived from the
anchor and the stated grid, and W4208's count of 4 taken once for the sheet.

`tests/Rendlio.Layout.Tests/LayGoldenTests.cs` carries the golden: that it is the canonical IR
(FS-08 §6) of these committed bytes, that it is its own canonical form, that `IrValidator` passes it,
and that two runs serialize alike.

## Expectation at this milestone

**`expected.ir.json` is here**, and it is the current engine's output: **two pages**, US Letter
portrait, holding FS-03 §12's layer 1 (the page fill), the body clip frame, layer 6's one stated
cell, and layer 7's nine frames with their five bodies — four of them `fillPath` outlines and
`Upright Rotated`'s a `text` op, as the table above derives.

The printed rectangle is **`A1:M23`** — thirteen columns of 60.36 pt is 784.68 pt, wider than a US
Letter portrait body, so FS-03 §6.3 cuts it into two column strips — and the second page exists
because of `Across The Break`'s anchor.

**This is the fixture that shows the clip is the page's block and not the frame's rectangle.** Two
frames here paint outside their own `frameRect`: a 181.08 × 79.68 pt `rect` at 45° has a 184.39 pt
bounding box on both axes, and `Across The Break` at 20° spans 764.61 × 343.25 pt against a 784.68 ×
79.68 pt anchor. FS-19 §10.1's third measured row clips to the content block, so all of that ink is
drawn and only the page's own edge cuts it — an implementation that intersected the clip with
`frameRect` would slice the corners off `Rect 45` and off both halves of `Across The Break`, which is
drawn on both strips at full size.

No row is grown by FS-03 §3.2 (no `F-LAY-row-auto` occurrence), so FS-03 **OPEN-3** cannot
re-baseline it.
