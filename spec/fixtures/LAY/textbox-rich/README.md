# LAY/textbox-rich

**Exercises:** FS-19 §7 whole — the body rectangle and its insets, wrapping, anchoring, paragraph
alignment, line spacing, run properties, fields, bullets, the autofit arms, the overflow arms and the
vertical route — over FS-03 §14's anchor maths.

**Registered under:** `F-LAY-textbox` (FS-19 — "DrawingML text box (`xdr:sp` with `txBox`) and its
text body"). This directory does not mint it: RE-784 minted the row against FS-03 §14 and RE-1228
moved it to FS-19 and appended this fixture.

## Intent

One sheet, `Text`, holding **eighteen text boxes and one stated cell**. Every frame is an `xdr:sp`
whose `cNvSpPr/@txBox` is set — which is the single attribute FS-03 §14's table splits `xdr:sp` on,
and nothing else — with a `rect` preset, a hairline outline so a reader can see the body rect, and
`a:noFill` so nothing behind it is hidden.

**One construct per frame.** The fixture is not a realistic document; it is FS-19 §7's table with one
row per box. The census behind FS-19 §2.2 measured 713 text bodies across 363 workbooks and found
`wrap="square"` on effectively all of them, `vert` never anything but `horz`, `normAutofit` never at
all and `buChar` never at all — so several of the boxes below are the *only* occurrence of their
construct anywhere this project can reach, and they are here because FS-19 states a rule for each.

**What is drawn at this milestone.** RE-1162 phase 4a fills FS-03 §12's layer 7 with FS-19 §2's
geometry, §3's transforms, §4's fills, §5's lines and §6's effects, and RE-1162 phase 5 adds §7's
text bodies, so every frame below is ink on the page — its outline and, but for `Empty Body`, its
body. No frame here states a gradient, so phase 4b's banding moves nothing in this golden, and
**RE-1162 phase 6 (RE-1251) takes the final regeneration**. Layer 4 holds data bars and sparklines,
and this workbook states none.

This sheet states no gridline option, no cell style and no border, so beside layer 7 the golden holds
the page fill, the body clip and one cell of text per page that carries one.

## The grid is stated, not measured

`cols` covers columns 1–40 at `width="10.7109375"` → **56.25 pt** exactly (FS-03 §2.2, the number
[`LAY/col-width-mdw`](../col-width-mdw/README.md) pins), and
`sheetFormatPr/@defaultRowHeight="20"` → 20 pt rows (FS-03 §3.1). Every rectangle below is therefore
arithmetic rather than a font measurement.

## The frames

Eighteen, in document order, six bands of three, each box four columns wide and five rows tall.

| # | name | anchor | what it states | FS-19 |
|---|---|---|---|---|
| 1 | `Single Run` | `A2:D6` | one `a:r` with no `@sz`, no colour and no `a:latin` | §7.3's three provisional defaults at once |
| 2 | `Mixed Runs` | `E2:H6` | three paragraphs: `b`/`i`/`u="sng"`; `strike="sngStrike"` + `baseline="30000"` + `sz="900"` with `lnSpc` 150 %, `spcBef` 6 pt, `spcAft` 3 pt; `sz="2400"` C00000 and 0070C0 | §7.2's pitch, §7.3's runs |
| 3 | `Aligned` | `I2:L6` | three paragraphs at `algn` `l`, `ctr`, `r` | §7.2 |
| 4 | `Anchor Top` | `A8:D12` | `a:bodyPr/@anchor="t"` | §7.2 |
| 5 | `Anchor Centre` | `E8:H12` | `@anchor="ctr"` | §7.2 |
| 6 | `Anchor Bottom` | `I8:L12` | `@anchor="b"` | §7.2 |
| 7 | `Anchor Centred Both` | `A14:D18` | `@anchor="ctr"` **and** `@anchorCtr="1"` | §7.2 |
| 8 | `Wrap Square` | `E14:H18` | `@wrap="square"` over a paragraph long enough to need several lines | §7.2 → FS-03 §8.5 |
| 9 | `Wrap None` | `I14:L18` | `@wrap="none"`, one overrunning run, an `a:br`, a second run | §7.2, §7.3 |
| 10 | `Custom Insets` | `A20:D24` | all four insets stated away: `lIns="0" tIns="182880" rIns="274320" bIns="0"` | §7.1 |
| 11 | `Norm Autofit` | `E20:H24` | `a:normAutofit fontScale="70000"` over the long paragraph | §7.4 |
| 12 | `Vertical 270` | `I20:L24` | `@vert="vert270"` | §7.5's outline route |
| 13 | `Bullets` | `A26:D30` | one `a:buChar char="•"` paragraph and one `a:buAutoNum type="arabicPeriod"`, each at `marL="285750" indent="-285750"` | §7.3 |
| 14 | `Field Link` | `E26:H30` | one `a:fld type="TxLink"` carrying cached `a:t` | §7.3 (ADR-002) |
| 15 | `Overflowing` | `I26:L30` | seven paragraphs in a five-row box, `a:noAutofit`, **no overflow attribute** | §7.4's default |
| 16 | `Clipped Body` | `A32:D36` | the same seven paragraphs with `@vertOverflow="clip"` | §7.4 |
| 17 | `Theme Fonts` | `E32:H36` | `a:latin typeface="+mn-lt"` and `"+mj-lt"` | §7.3 |
| 18 | `Empty Body` | `I32:L36` | one `a:p` with an `a:endParaRPr` and no run at all | §7's closing sentence |

The table is in document order, which runs across each band before it runs down — so
`Clipped Body`, `Theme Fonts` and `Empty Body` share the last band and the reader publishes them in
that order. `xdr:col` and `xdr:row` are 0-based in the markup and 1-based above, and each rectangle
names the cells the frame **covers** rather than the `xdr:to` the file states: FS-03 OPEN-49's
half-open reading means an `xdr:to` of `col=4 colOff=0` (column E) stops at column D.

`Overflowing` and `Clipped Body` carry **identical** paragraph content and differ in exactly one
attribute. That is the point of the pair: FS-19 §7.4 gives the first no clip and the second a
`clipRect` on the body rect, and two boxes that differed in anything else could not separate the two
readings.

## What each body earns, and where its first line sits

The lines and baselines below are **arithmetic, not observation** — the stated grid, FS-19 §7's
rules and FS-06 §5's metrics, worked by hand and then held to the golden by
`ShapeRenderFixtureTests.Textbox_rich_bodies_take_the_readmes_lines_at_the_readmes_baselines`.

- **The page.** FS-03 §6.3 cuts after column I (nine columns, 506.25 pt of a 511.2 pt body) and
  after row 34 (680 pt of 684), so page 1 holds `A1:I34` and a box's left edge there is
  `50.4 + (column − 1) × 56.25`, its top edge `54 + (row − 1) × 20`. Page 2 continues rows 35–36,
  page 3 columns J–L and page 4 both.
- **The body rect.** §7.1's default insets put it 7.2 pt in and 3.6 pt down from the box: 210.6 pt
  wide and 92.8 pt tall.
- **The line.** Every run is drawn in Carlito — FS-06 §3's face for the `Calibri` the `Normal` style
  and the theme's minor font name — whose `hhea` states an ascender of 1950, a descender of −550 and
  no line gap over 2048 units. An 11 pt line is therefore 13.427734375 pt tall with its baseline 10.4736328125 pt
  below its top, and a first baseline under `anchor="t"` is the box's top + 3.6 + 10.4736.

| # | name | lines per paragraph | first baseline (page 1 y) | earns |
|---|---|---|---|---|
| 1 | `Single Run` | 1 | 74 + 3.6 + 10.4736 = **88.0736** | `rendered` |
| 2 | `Mixed Runs` | 1, 1, 1 | **88.0736**; the second line 112.7382 (6 pt before it, 150 % of its 11 pt band and ascent) and the third 143.0209 (3 pt after the second, then the 24 pt run's ascent, 22.8516) | `rendered` |
| 3 | `Aligned` | 1, 1, 1 | **88.0736**, then 101.5014 and 114.9291 — left, centred and right across the 210.6 pt; page 3 repeats it | `rendered` |
| 4 | `Anchor Top` | 1 | 194 + 3.6 + 10.4736 = **208.0736** | `rendered` |
| 5 | `Anchor Centre` | 1 | 197.6 + (92.8 − 13.4277) / 2 + 10.4736 = **247.7598** | `rendered` |
| 6 | `Anchor Bottom` | 1 | 197.6 + 92.8 − 13.4277 + 10.4736 = **287.4459**; page 3 repeats it | `rendered` |
| 7 | `Anchor Centred Both` | 1 | 317.6 + 39.6861 + 10.4736 = **367.7598**, the line centred across the body as a block | `rendered` |
| 8 | `Wrap Square` | **4** | **328.0736** | `rendered` |
| 9 | `Wrap None` | 2 — the `a:br`'s and no other | **328.0736**; the first line is 219.1 pt and runs past the 210.6 pt body | `rendered` |
| 10 | `Custom Insets` | 1 | 434 + 14.4 + 10.4736 = **458.8736**, at the box's own left edge | `rendered` |
| 11 | `Norm Autofit` | **3**, at 7.7 pt | 434 + 3.6 + 7.3315 = **444.9315** | `rendered` |
| 12 | `Vertical 270` | 1 | turned, so a `fillPath` and no baseline in the IR: its first glyph sits at (518.0736, 530.4000) and the line reads upward; page 3 repeats it | `rendered`; the sheet's **W4208** counts this run and no other |
| 13 | `Bullets` | 1, 1 | **568.0736**, each bullet at the inset and its text 22.5 pt further in, at `@marL` | **`approximated`** + **W4209** — §7.3's bullet |
| 14 | `Field Link` | 1 | **568.0736** | `rendered` |
| 15 | `Overflowing` | 1 each, 7 | **568.0736**; the seventh at 648.6400 leaves the block's bottom 1.19 pt below the body's | `rendered` |
| 16 | `Clipped Body` | 1 each, 7 | **688.0736**; page 1 ends at row 34, page 2 carries the rest, and each draws inside the body's vertical clip | `rendered` |
| 17 | `Theme Fonts` | 1, 1 | **688.0736**; `Major`'s `Calibri Light` resolves to Carlito and FS-06 reports it (W5003) | `rendered` |
| 18 | `Empty Body` | — | — | nothing: the body draws nothing, so its frame's `F-LAY-shape` is the whole entry |

**The wrapped counts have room to spare.** By Carlito's advance widths alone, the paragraph
`Wrap Square` and `Norm Autofit` share leaves 10.9, 21.1 and 4.6 pt of the 210.6 pt unused on its first
three lines at 11 pt, and adding the next word to each would overrun by 6.9, 3.2 and 20.7 pt; at 7.7
pt the two full lines leave 9.0 and 3.6 pt and the next word overruns by 15.1 and 6.2. Kerning moves a
line by well under a point, so the four and the three are FS-03 §8.5's division and not a rounding.

## The cell

| ref | what it is | why |
|---|---|---|
| `A1` | inline string `Text bodies` | the sheet's only content outside the drawing part, so the printed rectangle's row 1 is a cell's and every other edge is a frame's |

## Provenance

Hand-authored OPC package, **not produced by Excel**. Generated by `ShapeFixtures.Workbook` in
`tests/Rendlio.Layout.Tests/ShapeFixtures.cs` from the declaration in
`tests/Rendlio.Layout.Tests/ShapeCatalogue.cs`, nine parts (the list is in
[`LAY/shapes-basic`](../shapes-basic/README.md#provenance), which this package matches part for part).

**The theme is `STY/theme-sysclr-no-lastclr`'s, byte for byte**, and for this fixture it is
load-bearing twice over: `Theme Fonts`' `+mn-lt` and `+mj-lt` runs resolve through
`a:fontScheme/a:minorFont/a:latin` and `a:majorFont/a:latin`, and a package with no theme would make
that box's subject unreachable. It is the one hand-written theme in this tree desktop Excel opens;
`spec/fixtures/README.md` §3 records that the other four were schema-incomplete.

Zip entries are written stored (`ZipBuilder.BuildStored`) with every entry timestamped 1980-01-01, so
repacking twice yields identical bytes;
`ShapeFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces` compares the committed
bytes against the generator on every run. The boxes are declared as records and the markup is written
from them, so the package and the declaration cannot come apart.

## Open decisions this fixture turns on

| row | what it is the probe for |
|---|---|
| FS-19 **OPEN-13** | `Single Run` states no `a:solidFill` on its run and no `a:fontRef` on its frame, so §7.3's `FF000000` is what draws it — **measured 2026-12-03** and unchanged (the unpublished oracle-probe record FS-19-open-rows §3.7). |
| FS-19 **OPEN-14** | the same run states no `@sz`. **The 1800 this row named is refuted**: the resolved default is **1100**, measured 2026-12-03 on two workbooks whose `Normal` sizes differ (the unpublished oracle-probe record FS-19-open-rows §3.7, §3.8). This frame renders at 11 pt, 7 pt smaller than the provisional arm would have drawn it. |
| FS-19 **OPEN-15** | `Mixed Runs` states `lnSpc` 150 % over runs of 9 pt and 24 pt, which is the shape that separates the two readings of what the percentage multiplies. **Measured 2026-12-03 on an authored paragraph of that shape** (the unpublished oracle-probe record FS-19-open-rows §3.9): the multiplier is per line and not per paragraph. The per-line arithmetic is still open, and this frame is still its input shape — FS-19 §7.6 states the arithmetic implemented meanwhile, which puts this frame's second and third baselines at 112.7382 and 143.0209. |
| FS-19 **OPEN-16** | `Overflowing` and `Clipped Body` both state `a:noAutofit`, so they are the **control** for `spAutoFit`; the `spAutoFit` arm itself has no occurrence here. **Resolved 2026-12-03** on an Excel-authored probe (the unpublished oracle-probe record FS-19-open-rows §3.17): the saved geometry is honoured and the frame is not re-grown. |
| FS-19 §7.1 | the four ECMA inset defaults are **not** an open row — they are stated in the standard — and `Custom Insets` states all four away so a reader that ignored the attributes and one that ignored the defaults give different answers. The rig corroboration §7.1 anticipated was taken on 2026-12-03 and agrees to the export's own quantum: 7.22 pt and 3.57 pt (the unpublished oracle-probe record FS-19-open-rows §3.7). |
| FS-19 **OPEN-41** | `Single Run` states no `a:latin`, so its face is the workbook's `Normal` family, `Calibri`, which FS-06 resolves to Carlito; `Theme Fonts`' two runs name the theme's faces and are the control. |
| FS-19 **OPEN-45** | `Mixed Runs` states `u="sng"` and `strike="sngStrike"`, the two arms FS-06 §8 draws exactly; no body here reaches the fifteen underline tokens the row maps onto §8's single rule. |
| FS-19 **OPEN-46** | `Bullets`: where the first line's text starts after a hanging bullet — at `@marL`, 22.5 pt in — and an `arabicPeriod` count of one; the frame is `approximated` + W4209 for it. |
| FS-19 **OPEN-48** | `Vertical 270` lays its line across the body's height — the rect's sides exchanged about its centre — before the quarter turn stands it up. |
| FS-19 **OPEN-50** | `Wrap None`'s `a:br` states no size and ends a line of 11 pt text, so it is the case every reading agrees on. |
| FS-19 **OPEN-51** | `Wrap Square` and `Norm Autofit` state no `a:pPr` at all, so every line they wrap starts at the body's left edge under the reading the row records. |

## Excel verdict

**`opens`** — observed 2026-11-29 by a `tools/fixture-verdicts -- probe` run against desktop Excel
**16.0.20326**, recorded in [`spec/excel-verdicts.json`](../../../excel-verdicts.json) at
`745df303c3d527f6dd3545e7078d9b4ae3caa05014ea71a8522534c40b59d0c1`. The package loaded with no repair
prompt.

Worth having for this package in particular: eighteen hand-written `xdr:txBody` elements carrying
`a:bodyPr` attributes in `CT_TextBodyProperties`' own attribute order, `a:pPr` children in
`CT_TextParagraphProperties`' order, an `a:fld`, two bullet kinds and an `a:br` are exactly the markup
desktop Excel repairs when a sequence is wrong (RE-717) — and a repaired package would take this
fixture's whole subject with it.

**That verdict is a load observation and nothing more.** What Excel *draws* for these eighteen bodies
is the FS-13 §2.2 rig's to say, and FS-19's Open-decisions table names the probe for each rule that
turns on it.

## Assertions

`tests/Rendlio.Layout.Tests/ShapeFixtureTests.cs`: eighteen frames out of one part, every one of them
`DrawingFrameKind.TextBox` — which is the `cNvSpPr/@txBox` split asserted rather than assumed — each
with its declared name and anchor, none hidden, nothing flagged by the pre-render pass — FS-19 §11
gave the layer every one of the five ids, the body's included — and two independent parses
agreeing.

`tests/Rendlio.Layout.Tests/ShapeRenderFixtureTests.cs` carries the ink: FS-19 §11's occurrences and
its W42xx rows, both derived from the declaration by §2–§7's own rules rather than transcribed; the
geometry each frame lands at, derived from the anchor and the stated grid; and every line count and
first baseline in the table above, worked the same way.

`tests/Rendlio.Layout.Tests/LayGoldenTests.cs` carries the golden: that it is the canonical IR
(FS-08 §6) of these committed bytes, that it is its own canonical form, that `IrValidator` passes it,
and that two runs serialize alike.

## Expectation at this milestone

**`expected.ir.json` is here**, and it is the current engine's output: **four pages**, US Letter
portrait. Twelve columns of 56.25 pt is 675 pt — wider than the portrait body — and thirty-six rows of
20 pt is 720 pt, taller than it, so FS-03 §6.3 cuts the sheet into two column strips and two row
bands.

The printed rectangle is **`A1:L36`**, and every edge of it bar row 1 belongs to a text box. The four
pages exist because of eighteen anchors.

**Eighteen outlines and seventeen bodies.** A `txBox` shape is an `xdr:sp` whose `cNvSpPr/@txBox` is
set (FS-19 §1), so its geometry, fill and line are §2–§5's like any other autoshape's and each box is
drawn as one 0.75 pt `strokePath` around a `rect`. Its **body** is §7's and is drawn on top of it:
`text` ops for every level body, and for `Vertical 270` one `fillPath` per run, its one run — which is
why the sheet raises W4208 once with a count of 1. Each box earns one `F-LAY-shape` occurrence and,
but for `Empty Body`, one `F-LAY-textbox`, both from the layer: FS-19 §11's "two true sentences about
one object". Eight of the eighteen are cut by a page break, so the four pages carry twenty-eight
pieces of ink, and a body that a break cuts is drawn on each page it reaches, clipped to that page.

No row is grown by FS-03 §3.2 (no `F-LAY-row-auto` occurrence), so FS-03 **OPEN-3** cannot
re-baseline it.
