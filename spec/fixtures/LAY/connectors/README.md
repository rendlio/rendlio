# LAY/connectors

**Exercises:** FS-19 §5 whole — the `a:ln` table, every `ST_PresetLineDashVal`, the custom dash, the
caps, the widths and the arrowheads — and FS-19 §8, the connector element and its attachment
attributes.

**Registered under:** `F-LAY-connector` and `F-LAY-shape` (FS-19). This directory mints neither:
RE-784 minted both against FS-03 §14 and RE-1228 moved them to FS-19 and appended this fixture.

## Intent

One sheet, `Wires`, holding **forty-two frames and one stated cell**. Twenty are `xdr:sp` with the
`line` preset — a line *shape*, which is what a template writes for a rule — and twenty-two are
`xdr:cxnSp`, the connector element. The split is not cosmetic: FS-19 §5's table is stated over `a:ln`
wherever it appears, and §8 says a connector is "a shape whose geometry is one of the connector
presets and whose distinguishing property is its line", so a fixture that put every `a:ln` on one
element could not show that the two paths agree.

**One construct per frame**, again. The census behind FS-19 §2.2 counted 27 `a:prstDash` elements
across 363 workbooks and **no `a:custDash` and no `a:ln/@algn` at all**, so most of the forty-two
frames below are the only occurrence of their construct this project can reach — which is exactly
why FS-19 gave each of them an `OPEN-n` row rather than a measured value. **Three of those rows have
values now** (OPEN-10, OPEN-11, OPEN-12, measured 2026-12-03 —
the unpublished oracle-probe record FS-19-open-rows), and this sheet is still the only place in the
tree where the constructs themselves occur.

**What is drawn at this milestone.** RE-1162 phase 4a fills FS-03 §12's layer 7 with FS-19 §2's
geometry, §3's transforms, §4's fills, §5's lines and §6's effects, so every frame below whose
outline FS-19 states is ink on the page. §7's text bodies, which RE-1162 phase 5 draws, are nowhere
here — the twenty-two `xdr:cxnSp` cannot carry one (FS-19 §7) and the twenty `xdr:sp` state none —
and neither is a gradient for phase 4b to band, so this golden did not move at phase 5, and
**RE-1162 phase 6 (RE-1251) takes the final regeneration**. Layer 4 holds data bars and sparklines,
and this workbook states none.

This sheet states no gridline option, no cell style and no border, so what the golden holds beside
layer 7 is the page fill, the body clip and one cell of text.

## The grid is stated, not measured

`cols` covers columns 1–40 at `width="10.7109375"` → **60.36 pt** on paper (FS-03 §2.2), and
`sheetFormatPr/@defaultRowHeight="20"` → 20 pt rows (FS-03 §3.1).

## The frames

Seven bands of six, each frame two columns wide and two rows tall, in document order. Each rectangle
names the cells the frame **covers**: an `xdr:to` of `col=2 colOff=0` (column C) ends at column B's far
edge.

### The twenty line shapes — `xdr:sp`, preset `line`, `a:noFill`

| # | name | anchor | `a:ln` | FS-19 |
|---|---|---|---|---|
| 1–11 | `Dash solid` … `Dash sysDashDotDot` | `A2:B3`, `C2:D3`, `E2:F3`, `G2:H3`, `I2:J3`, `K2:L3`, `A5:B6`, `C5:D6`, `E5:F6`, `G5:H6`, `I5:J6` | `w="19050"`, one `a:prstDash/@val` each: `solid` `dot` `dash` `lgDash` `dashDot` `lgDashDot` `lgDashDotDot` `sysDash` `sysDot` `sysDashDot` `sysDashDotDot` | §5, **OPEN-10** |
| 12 | `Dash custom` | `K5:L6` | `a:custDash` with two `a:ds` stops — `d`/`sp` in thousandths of a percent of the width | §5's **exact** row |
| 13–15 | `Cap flat` / `Cap rnd` / `Cap sq` | `A8:B9`, `C8:D9`, `E8:F9` | `w="28575"`, `@cap` flat / rnd / sq | §5 |
| 16–18 | `Width 6350` / `Width 12700` / `Width 28575` | `G8:H9`, `I8:J9`, `K8:L9` | `@w` stated, three magnitudes | §5's `pt = emu / 12700` |
| 19 | `Width absent` | `A11:B12` | an `a:ln` with **no `@w`** | §5, **OPEN-12** |
| 20 | `Inset Alignment` | `K20:L21` | `w="28575" algn="in"` | §5's `approximated` row |

### The twenty-two connectors — `xdr:cxnSp`

| # | name | anchor | what it states | FS-19 |
|---|---|---|---|---|
| 21–38 | `End none sm` … `End arrow lg` | `C11:D12` through `A20:B21`, six per band | `straightConnector1`, `w="19050"`, and `a:headEnd` + `a:tailEnd` at every `ST_LineEndType` × `ST_LineEndWidth`/`Length`: six types (`none` `triangle` `stealth` `diamond` `oval` `arrow`) × three sizes (`sm` `med` `lg`) | §5's arrowhead row, **OPEN-11** |
| 39 | `Bent Connector` | `C20:D21` | `bentConnector3` with `a:avLst/a:gd name="adj1"` | §2.3 rule 2 through §8 |
| 40 | `Curved Connector` | `E20:F21` | `curvedConnector3` | §2's `arcTo` flattening through §8 |
| 41 | `Attached Connector` | `G20:H21` | `straightConnector1` with `a:stCxn id="1" idx="0"` and `a:endCxn id="2" idx="2"` | §8's "recorded, not used for placement" |
| 42 | `Compound Double` | `I20:J21` | `w="38100" cmpd="dbl"` | §5's two strips of a third each |

The eighteen `End …` frames run in type-major order — all three sizes of `none`, then all three of
`triangle`, and so on — so the six types occupy three consecutive band positions each.

## The cell

| ref | what it is | why |
|---|---|---|
| `A1` | inline string `Lines and connectors` | the sheet's only content outside the drawing part, so row 1 of the printed rectangle is a cell's and every other edge is a frame's |

## Two constructs worth reading in the bytes

**`Attached Connector` is the only `a:stCxn`/`a:endCxn` this project can reach.** The census found
**zero** in 176 drawing parts across both corpora, including all 84 template connectors — so FS-19
§8's reading ("the attachment is recorded and the anchor places the connector") costs nothing on that
evidence, and this frame is what makes it a claim a change would have to break rather than an
absence nobody noticed. The two ids it names, 1 and 2, are the `cNvPr/@id` of the first two frames of
this part.

**`Width absent` and `Dash custom` are the two ends of FS-19 §5's stated/unstated split.** An
`a:ln` with no `@w` takes a number the standard does not state — **measured as 9525 EMU on 2026-12-03**
(OPEN-12, record §3.2), which closes the row without changing what this frame is: a width the *file*
does not state. An `a:custDash` states its own on/off runs as thousandths of a percent of the width
and needs nothing measured. A fixture carrying only one of them could not show that the split is a
property of the markup rather than of the implementation.

## Provenance

Hand-authored OPC package, **not produced by Excel**. Generated by `ShapeFixtures.Workbook` in
`tests/Rendlio.Layout.Tests/ShapeFixtures.cs` from the declaration in
`tests/Rendlio.Layout.Tests/ShapeCatalogue.cs` — the eleven dash presets, the six line-end types and
the three sizes are **iterated from the lists FS-19 §5 states**, not transcribed, so the fixture and
the FS cannot come apart in a count. Nine parts, the list is in
[`LAY/shapes-basic`](../shapes-basic/README.md#provenance).

**The theme is `STY/theme-sysclr-no-lastclr`'s, byte for byte** — the one hand-written theme in this
tree desktop Excel opens (`spec/fixtures/README.md` §3). Nothing in this fixture names a theme colour;
the theme is here so every shape fixture is one package shape, and so a `lnRef` added later has
something to resolve into.

Zip entries are written stored (`ZipBuilder.BuildStored`) with every entry timestamped 1980-01-01;
`ShapeFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces` compares the committed
bytes against the generator on every run.

## Open decisions this fixture turns on

| row | what it is the probe for |
|---|---|
| FS-19 **OPEN-10** | all eleven `ST_PresetLineDashVal` presets, each on its own frame at one stated width. **Resolved 2026-12-03** (the unpublished oracle-probe record FS-19-open-rows §3.3): the rig task ran on an authored sweep at 1, 3 and 6 pt, and every array is an exact integer multiple of the width. This fixture carries the constructs; the arrays are in FS-19 §5.1. |
| FS-19 **OPEN-11** | the full six × three arrowhead cross-product, so the size table has an occurrence per cell. **Resolved for four of the five drawn types on 2026-12-03** (the unpublished oracle-probe record FS-19-open-rows §3.4): `k(sm, med, lg) = (2, 3, 5)` times `max(w, 2 pt)`. `arrow` does not fit that rule and is still open. |
| FS-19 **OPEN-12** | `Width absent` is the `a:ln`-with-no-`@w` arm; the "no `a:ln` and no `lnRef`" arm is **OPEN-9**'s and has no occurrence here. **Resolved 2026-12-03** (the unpublished oracle-probe record FS-19-open-rows §3.2): 9525 EMU, and a third case this frame does not carry — an `a:ln` with no `@w` **over** a `lnRef` takes the style's width instead. |
| FS-19 **OPEN-4** / **OPEN-20** | not reachable: nothing here is inside a group and this sheet states no `@scale`. Both were measured on 2026-12-03 against probe workbooks that state them (the unpublished oracle-probe record FS-19-open-rows §3.12, §3.13). |

## Excel verdict

**`opens`** — observed 2026-11-29 by a `tools/fixture-verdicts -- probe` run against desktop Excel
**16.0.20326**, recorded in [`spec/excel-verdicts.json`](../../../excel-verdicts.json) at
`23b5adad710c70777782e28a8208d34911d062d5fdfb4d6c0eb7b881c56192aa`. The package loaded with no repair
prompt.

Worth having for this package in particular: forty-two hand-written frames, twenty-two of them
`xdr:cxnSp` with `xdr:nvCxnSpPr`/`xdr:cNvCxnSpPr` children in `CT_Connector`'s own sequence, and
`a:ln` children (`a:solidFill`, then the dash, then the two ends) in `CT_LineProperties`' sequence.
Desktop Excel repairs a package whose sequence is wrong (RE-717), and a repaired package would take
the fixture's whole subject with it.

**That verdict is a load observation and nothing more.** What Excel *draws* for these dashes and
arrowheads is the FS-13 §2.2 rig's to say, and it said it on 2026-12-03 — not off these bytes, but
off an authored sweep that varies the stroke width, which this fixture holds fixed at 19050 EMU.
The unpublished oracle-probe record FS-19-open-rows §3.3 and §3.4 carry the tables; FS-19 §5.1 and §5.2
carry the rules.

## Assertions

`tests/Rendlio.Layout.Tests/ShapeFixtureTests.cs`: forty-two frames out of one part; twenty
`DrawingFrameKind.Shape` and twenty-two `DrawingFrameKind.Connector`, each with its declared name and
anchor; none hidden; and two independent parses agreeing. The pre-render pass flags nothing here:
every frame is a kind layer 7 draws, so FS-19 §11 moved both ids to the layer.

`tests/Rendlio.Layout.Tests/ShapeRenderFixtureTests.cs` carries the ink: FS-19 §11's occurrences and
its W42xx rows, both derived from the declaration by §2–§6's own rules rather than transcribed, and
the geometry each frame lands at, derived from the anchor and the stated grid.

`tests/Rendlio.Layout.Tests/LayGoldenTests.cs` carries the golden: that it is the canonical IR
(FS-08 §6) of these committed bytes, that it is its own canonical form, that `IrValidator` passes it,
and that two runs serialize alike.

## Expectation at this milestone

**`expected.ir.json` is here**, and it is the current engine's output: **two pages**, US Letter
portrait. Thirteen columns of 60.36 pt is 784.68 pt, wider than the portrait body, so FS-03 §6.3 cuts the
sheet into two column strips.

The printed rectangle is **`A1:M22`**, and every edge of it bar row 1 belongs to a frame.

**Every one of the forty-two frames is drawn**: one `strokePath` per shaft at `@w / 12700`, §5.1's
measured array on each of the eleven dash presets, §5.2's line ends at `k(sm, med, lg) = (2, 3, 5)`
times `max(w, 2 pt)` — so at this sheet's 1.5 pt the clamp binds and a `sm` head is 4 pt long — and
the closed heads as `fillPath` in the line's colour with the shaft inset behind them. The fourteen
frames that end or begin on the column break are drawn on both pages, half the width of the line on each,
clipped to that page's own content block.
`tests/Rendlio.Layout.Tests/ShapeRenderFixtureTests.cs` reads the arrays and the head lengths off
this golden.

No row is grown by FS-03 §3.2 (no `F-LAY-row-auto` occurrence), so FS-03 **OPEN-3** cannot
re-baseline it.
