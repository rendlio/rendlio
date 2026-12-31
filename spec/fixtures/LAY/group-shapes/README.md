# LAY/group-shapes

**Exercises:** FS-19 §9 — the child-space mapping `a:chOff`/`a:chExt` → the group box, the recursion
through a nested group, a group's own `@rot` and `@flipH`, and `a:grpFill` — over FS-03 §14's anchor
maths and FS-03 §14's "a group is one frame" reading.

**Registered under:** `F-LAY-group-shape` (FS-19 — "DrawingML group shape (`xdr:grpSp`) and its child
transform"). This directory does not mint it: RE-784 minted the row against FS-03 §14 and RE-1228
moved it to FS-19 and appended this fixture.

## Intent

One sheet, `Groups`, holding **five top-level groups and one stated cell**. The five groups hold
fourteen members between them, one of which is itself a group — and the whole fixture is **five
frames**, not nineteen, because `xdr:grpSp` is the content element the anchor holds and a member is
not separately anchored. That is FS-03 §14's reading and `DrawingReader`'s, asserted here from the
fixture side.

**Why groups get their own fixture.** The census behind FS-19 §2.2 counted 212 `xdr:grpSp` across 363
workbooks — 211 of them in the template corpus and **one** in the bug-report corpus — and one
`a:chOff` per group, 212 against 212. A template's chrome is assembled from grouped shapes; a
regression specimen is one shape in isolation. So FS-19 §9.1's mapping is load-bearing for exactly
the corpus half that looks like a real document, and it is never skipped.

**What is drawn at this milestone.** RE-1162 phase 4a fills FS-03 §12's layer 7 with FS-19 §2's
geometry, §3's transforms, §4's fills, §5's lines and §6's effects, and RE-1162 phase 5 adds §7's
text bodies, so every member below whose outline or body FS-19 states is ink on the page — `Scaled
Text`'s body included. No member states a gradient, so phase 4b's banding moves nothing in this
golden, and **RE-1162 phase 6 (RE-1251) takes the final regeneration**. Layer 4 holds data bars and
sparklines, and this workbook states none.

## The grid is stated, not measured

`cols` covers columns 1–40 at `width="10.7109375"` → **60.36 pt** on paper (FS-03 §2.2), and
`sheetFormatPr/@defaultRowHeight="20"` → 20 pt rows (FS-03 §3.1). Every group box below is three
columns by four rows — 2143125 × 1016000 EMU — so the child-space arithmetic is exact.

## The frames

Five, in document order. Each rectangle names the cells the frame **covers**, which are
those before the `xdr:to` the file states at offset 0.

| # | name | anchor | `grpSpPr/a:xfrm` | members | FS-19 |
|---|---|---|---|---|---|
| 1 | `Scaled Group` | `A2:C5` | `off` (0,0), `ext` 2143125 × 1016000, **`chOff` (0,0), `chExt` 1071562 × 508000** — half the box on each axis | `Scaled Rect`, `Scaled Ellipse`, `Scaled Text` (a text box) | §9.1's mapping, at a scale of exactly 2 |
| 2 | `Nested Outer` | `E2:G5` | `chExt` = `ext`, so the outer mapping is the identity | `Outer Rect`, and **`Nested Inner`**, itself an `xdr:grpSp` holding `Inner Rect` and `Inner Ellipse` | §9.1's recursion |
| 3 | `Rotated Group` | `I2:K5` | `@rot="1800000"` — 30° clockwise about the box centre | `Rotated Rect`, `Rotated Ellipse`, neither with a rotation of its own | §9.1 → §3 |
| 4 | `Flipped Group` | `A8:C11` | `@flipH="1"` | `Flipped Rect`, `Flipped Arrow` | §9.1 → §3 |
| 5 | `Filled Group` | `E8:G11` | `a:solidFill` D9D9D9 on the **group**, `chExt` = `ext` | `Inherited Fill` (an `a:grpFill` rect), `Hidden Member` (`cNvPr/@hidden="1"`), `Member Connector` (an `xdr:cxnSp` with an oval head and a triangle tail) | §9.1's `a:grpFill`, §3's hidden member, §8 |

## Four things this fixture is built to separate

**`Scaled Group`'s child space is half its box on each axis, on purpose.** A group whose `chOff`/
`chExt` matched its `off`/`ext` — which `Nested Outer`, `Rotated Group`, `Flipped Group` and
`Filled Group` all do, so the other four are the control — cannot tell a reader that applies FS-19
§9.1's mapping from one that ignores it. Here every member's `a:off` and `a:ext` is doubled by the
mapping, so the two readings differ by a factor of two on every coordinate.

**`Scaled Text` is the body a scaled group holds.** Its child box, `a:off` (0, 254000) and `a:ext`
1071562 × 254000 EMU, maps at 2 onto `A4:C5` — the group's lower half, 181.08 × 39.84 pt — and FS-19
§7 lays its one 11 pt line out in that box at the size and insets its markup states, which neither
§7 nor §9.1 scales (OPEN-49). Its first baseline is therefore arithmetic: the member's top on page 1,
54 + 59.76, plus §7.1's 3.6 pt inset, plus Carlito's 11 pt ascent of 10.4736 — **127.8336** — at
50.4 + 7.2 = 57.6. A reading that scaled the text with the box would put a 22 pt line 7.2 pt down.

**`Rotated Group`'s members carry no rotation of their own.** What turns them is the group's
transform and nothing else, so a reader that composed only a member's own `@rot` would draw this
group upright.

**`Hidden Member` is inside a group, and `LAY/shapes-basic`'s `Hidden Rect` is not.** The pair is
what makes FS-19 §3's "a hidden *member* is not drawn and records `skipped`" a different sentence
from FS-03 OPEN-50's "a hidden *frame* covers no cell": at this milestone the reader publishes five
frames here and none of them is hidden, because the flag is on a member and a member is not a frame.
`ShapeFixtureTests` asserts both halves — no frame of this part is hidden, and exactly one declared
member is.

## The cell

| ref | what it is | why |
|---|---|---|
| `A1` | inline string `Groups` | the sheet's only content outside the drawing part, so row 1 of the printed rectangle is a cell's and every other edge is a frame's |

## Provenance

Hand-authored OPC package, **not produced by Excel**. Generated by `ShapeFixtures.Workbook` in
`tests/Rendlio.Layout.Tests/ShapeFixtures.cs` from the declaration in
`tests/Rendlio.Layout.Tests/ShapeCatalogue.cs`; nine parts, the list is in
[`LAY/shapes-basic`](../shapes-basic/README.md#provenance).

**The theme is `STY/theme-sysclr-no-lastclr`'s, byte for byte** — the one hand-written theme in this
tree desktop Excel opens (`spec/fixtures/README.md` §3).

Zip entries are written stored (`ZipBuilder.BuildStored`) with every entry timestamped 1980-01-01;
`ShapeFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces` compares the committed
bytes against the generator on every run. The groups and their members are declared as records and
the markup is written from them, so the package and the declaration cannot come apart — including the
`cNvPr/@id` numbering, which is assigned by walking the declaration's own nesting.

## Open decisions this fixture turns on

| row | what it is the probe for |
|---|---|
| FS-19 **OPEN-4** | `Scaled Group` is the frame the "does a group's scaling scale its members' line widths" question is asked of: its members are scaled by exactly 2, so a stroke that scaled and one that did not differ by a factor of two. **Resolved 2026-12-03** on an authored probe (the unpublished oracle-probe record FS-19-open-rows §3.12): the geometry scales and the width does not, at 2x, 0.5x and 2x-across-1x-down. |
| FS-19 **OPEN-1** | every member here states an `a:xfrm` and every group states one too, so the "a top-level frame's `a:xfrm` is not read for placement" reading has a member-level counterpart to be contrasted with — a member's `a:xfrm` **is** read, and that asymmetry is §9.1's. |
| FS-19 **OPEN-37** | the **control**, not the case: every group here states both `a:chOff` and `a:chExt`, which is what a group missing either is contrasted with. §9.1's mapping is the only thing that carries a member's EMU offsets onto a group box resolved to points, so the absent case has no identity to fall back on and draws nothing; `ShapeFramePainterTests` builds it and asserts this fixture's own reading beside it. |
| FS-03 **OPEN-50** | not reachable from the frame side: the hidden thing here is a member, not a frame. `LAY/shapes-basic` carries the frame-level case. |
| FS-19 **OPEN-49** | `Scaled Text` is a body inside a group whose child space scales it by exactly 2: laid out at its stated 11 pt and its stated insets in the member's mapped box, the reading OPEN-4's measured line widths are the precedent for. |

## Excel verdict

**`opens`** — observed 2026-11-29 by a `tools/fixture-verdicts -- probe` run against desktop Excel
**16.0.20326**, recorded in [`spec/excel-verdicts.json`](../../../excel-verdicts.json) at
`150c4bb03224f079bcb2e9c25667512a4aa3deda0e7b9bda308a404f130310b4`. The package loaded with no repair
prompt.

Worth having for this package in particular: five hand-written `xdr:grpSp` elements with
`xdr:nvGrpSpPr`/`xdr:cNvGrpSpPr`/`xdr:grpSpPr` in `CT_GroupShape`'s own sequence, a nested group, an
`a:chOff`/`a:chExt` pair inside a `grpSpPr/a:xfrm`, and an `a:grpFill` — all of it markup desktop
Excel repairs when a sequence is wrong (RE-717).

**That verdict is a load observation and nothing more.** What Excel *draws* for a scaled, rotated or
flipped group is the FS-13 §2.2 rig's to say.

## Assertions

`tests/Rendlio.Layout.Tests/ShapeFixtureTests.cs`: **five** frames out of one part, every one of them
`DrawingFrameKind.GroupShape`; the member count derived from the declaration and asserted to be
larger than the frame count, so the fixture actually separates "a group is one frame" from "a group
is one frame per member"; the nested group counted as a member rather than as a frame; no frame
hidden and exactly one member hidden; and two independent parses agreeing. The pre-render pass flags
nothing here — a group is a kind layer 7 draws — and the layer's own occurrences are six
`F-LAY-group-shape` entries for the five frames and the nested group, plus one `skipped` for the
hidden member, and one `F-LAY-textbox` `rendered` at `Scaled Group`, the frame whose member holds
the fixture's only body (FS-19 §11: one occurrence per frame per id, at the frame's location).

`tests/Rendlio.Layout.Tests/ShapeRenderFixtureTests.cs` carries the ink: FS-19 §11's occurrences and
its W42xx rows, both derived from the declaration by §2–§6's own rules rather than transcribed, and
the geometry each frame lands at, derived from the anchor and the stated grid.

`tests/Rendlio.Layout.Tests/LayGoldenTests.cs` carries the golden: that it is the canonical IR
(FS-08 §6) of these committed bytes, that it is its own canonical form, that `IrValidator` passes it,
and that two runs serialize alike.

## Expectation at this milestone

**`expected.ir.json` is here**, and it is the current engine's output: **two pages**, US Letter
portrait. Twelve columns of 60.36 pt is 724.32 pt, wider than the portrait body, so FS-03 §6.3 cuts
the sheet into two column strips.

The printed rectangle is **`A1:L12`**, and every edge of it bar row 1 belongs to a group's anchor —
not to a member, because a member has no anchor.

**Every member is drawn inside its group's box**, mapped through §9.1's child space: `Scaled Group`'s
`chExt` is half its `ext`, so its two shape members come out at twice their child-space extent and
its text box's body is one 11 pt line at the baseline worked out above, 127.8336;
`Nested Outer` draws three members through two levels of the recursion; `Rotated Group` and
`Flipped Group` turn theirs about the group box's centre, and their ink leaves the group's rectangle
where the rotation takes it. `Filled Group` draws its `a:grpFill` member in the group's own
`D9D9D9`, skips its hidden member, and gives its connector an oval head at `med` and a triangle tail
at `lg`. Its hidden member and the nested group each earn an occurrence of their own, under their own
`cNvPr/@name`.

No row is grown by FS-03 §3.2 (no `F-LAY-row-auto` occurrence), so FS-03 **OPEN-3** cannot
re-baseline it.
