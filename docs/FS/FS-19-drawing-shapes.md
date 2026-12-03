# FS-19 — Drawing shapes and text boxes

**Status:** normative. Where this module and FS-00 conflict, FS-00 governs (FS-00 §15). Where it and a peer module conflict, FS-00 §15's three rules resolve it.

**Traceability:** operator report TODO `6e5b0d93` §3/§4 item 17 (shapes absent from the printed page); RE-784 (the six `F-LAY-*` rows this module takes over); RE-1157 (the frame-level report pass this module replaces); FS-03 §14 (the anchor → rectangle maths this module is stated on top of); URS §1 "print-faithful".

## Purpose

A worksheet drawing part is the second-commonest thing a real workbook puts on a printed page after
its cells, and until this module it was the largest thing Rendlio Sheets did not draw. `xl/drawings/drawingN.xml`
carries autoshapes, text boxes, connectors and groups; FS-03 §14 resolves each frame to a rectangle
and FS-03 §12's layer 7 leaves that rectangle empty. This module states what goes in it.

It states three kinds of rule and nothing else:

- **What the standard says**, with the ECMA-376 citation beside it.
- **A documented fallback**, where the standard states a construct and no factor, table or order for
  it — each with an `OPEN-n` row carrying the rig task that would close it, and each costing a
  `ReportBuilder` entry at the moment of decision (FS-00 §3 R2).
- **What is out of scope**, named in the scope table so a later reader does not mint a row for it by
  surprise.

There is no third category. "As Excel does" is banned here as everywhere (CONTRIBUTING.md), and a rule
this document cannot source to one of the first two is a rule it does not state.

### A note on the ECMA-376 citations in this document

**The section numbers below are inherited, not verified.** RE-1228 — the change that wrote this
module, its registry rows and its five fixtures — had **no copy of ECMA-376 in hand**, so every
`§20.x` / `§21.x` reference here is carried forward from a citation already in force in this
repository (FS-03 §14's `§20.5.2.1`, `§20.5.2.16`, `§20.5.2.33`; `Rendlio.Model.Drawing`'s remarks;
`Rendlio.Ooxml.DrawingReader`'s) or from RE-1162's own decomposition. The **rules** those citations
sit beside are stated from the markup this tree has measured (`docs/internal/corpus-intake/shape-census.md`)
and from the schema shapes the reader already walks; what is unverified is the *numbering*, and
which edition of the standard it belongs to.

**RE-1162 phase 3 is the child that opens the standard**, because §2's `spec/drawing/preset-geometries.json`
is a transcription of `presetShapeDefinitions` and cannot be written without it. That phase re-verifies
every citation in this document against the edition it reads, records the edition by name and date,
and corrects any that has moved. **OPEN-21** is the row. Until it closes, a citation here is a
pointer for a reader rather than a claim about a page number.

## Scope

| construct | milestone | status | owner |
|---|---|---|---|
| `xdr:sp` — an autoshape with a tier-1 preset geometry (§2) | M1S → M1 | drawn | **this module**, `F-LAY-shape` |
| `xdr:sp` — an autoshape with a preset outside the tier-1 table | M1S | honest flag: `unsupported`, the preset named | **this module**, `F-LAY-shape-geometry-other` |
| `a:custGeom` — custom geometry | M1S → M1 | drawn, by §2's own machinery | **this module**, `F-LAY-shape` |
| `xdr:sp` whose `cNvSpPr/@txBox` is set, and any non-empty `xdr:txBody` | M1S → M1 | drawn | **this module**, `F-LAY-textbox` |
| `xdr:cxnSp` — a connector | M1S → M1 | drawn | **this module**, `F-LAY-connector` |
| `xdr:grpSp` — a group, nested ones included | M1S → M1 | drawn | **this module**, `F-LAY-group-shape` |
| fills, lines, effects, text bodies of any of the above | — | §4–§7 | **this module** — no row of their own; a deviation is counted against the frame's id |
| `xdr:pic` — an anchored picture | M1S | FS-01 §2.1's; the frame's rectangle is FS-03 §14's | **RE-1161**, `F-IMG-picture` (FS-01) |
| a form control's shape | M1S | FS-03 §14's `ctrlProp` count, and **FS-03 OPEN-53**'s double reading | **RE-1157/RE-784**, `F-LAY-form-control` (FS-03) |
| SmartArt (`xdr:graphicFrame` over diagram `graphicData`) | M1S | FS-03 §14's frame pass | **RE-784**, `F-LAY-smartart` (FS-03) |
| a chart (`xdr:graphicFrame` over ChartML) | M1S | FS-05's | FS-05 |
| WordArt text effects (`a:prstTxWarp`, `a:effectLst` on a run) | OUT of this module | §7's `approximated` covers the frame; no warp is applied | not registered here |
| 3-D (`a:scene3d`, `a:sp3d`) and `a:effectLst` | OUT of this module | §6: not drawn, `approximated` | not registered here |
| `xdr:contentPart` — an ISF/ink part | OUT of this module | FS-03 §14's "no `F-LAY-*` row and does not get one here" | not registered here |
| a picture *frame* — the anchor → rectangle maths | — | FS-03 §14 | FS-03 |

**Two of the four constructs in the last block were never observed.** `docs/internal/corpus-intake/shape-census.md`
counts 176 worksheet drawing parts across 363 workbooks and finds **no `xdr:contentPart` at all** and
**no shape-level `a:blipFill`** — so the two rules this module states for them (§4's picture-fill row
and the ink exclusion) are stated from the schema, not from a measurement, and nothing in either
corpus would exercise either.

**Tier 1 and tier 2 are a split inside `F-LAY-shape`, and only one half retags.** §2's tier-1 table
is the preset set this module draws; a preset outside it is `F-LAY-shape-geometry-other`, whose
*specified behaviour is the honest flag itself* — the preset is named, nothing is drawn in its
outline, and its text body still draws. That row therefore **stays `M1S` at every HEAD this programme
reaches**, while the other four rows move to `M1` at RE-1162 phase 6 (RE-1251). The registry table
below carries that per row rather than in one sentence spanning five.

## 1. Source model

A frame is what `Rendlio.Ooxml.DrawingReader` already publishes plus the DrawingML inside it. This
section fixes which elements this module reads and where the reading happens; it states no geometry.

- **The part is `xl/drawings/drawingN.xml`**, reached by the worksheet's `drawing` relationship
  (FS-01 §2.1). A chartsheet's drawing is not read — FS-03 §14's narrowing, restated here so a reader
  arriving from this module meets it (FS-00 §15 rule 3).
- **`mc:AlternateContent` is resolved before this module sees anything** (FS-01 §2.3): the first
  satisfiable `mc:Choice`, else the `mc:Fallback`, else a drop that records W1029. `a14`
  (Office 2010 DrawingML) is outside `OoxmlNamespaces.Understood`, so a form control's `mc:Choice`
  is never taken and the frame this module meets is the Fallback's. `LAY/shapes-basic` carries one.
- **A frame's identity** is `xdr:cNvPr/@id`, `@name` and `@hidden`, read at the frame's own depth.
  The `@name` is FS-09 §2's `objectId` for every occurrence this module records (§11).
- **What decides a frame's kind** is the anchor's content element, and for `xdr:sp` the single
  attribute `xdr:cNvSpPr/@txBox` — FS-03 §14's split, and nothing else (ECMA-376 Part 1 §20.5.2.29).
- **What this module additionally reads**, which the reader consumes whole today: `xdr:spPr`
  (`a:xfrm`, the geometry element, the fill element, `a:ln`, `a:effectLst`, `a:scene3d`, `a:sp3d`),
  `xdr:style`, `xdr:txBody`, `xdr:grpSpPr`, `xdr:cNvCxnSpPr`'s `a:stCxn`/`a:endCxn`, and
  `xdr:clientData/@fPrintsWithSheet`.
- **`@editAs` is still read by nobody.** FS-03 §14: it has no print semantics. This module does not
  widen that.
- **Document order is the order.** The reader publishes frames in document order and §9 paints them
  in it; a group's members keep their own order inside it.

## 2. Geometry

### 2.1 The preset table and where it lives

A preset geometry is `a:prstGeom/@prst`, one of `ST_ShapeType` (ECMA-376 Part 1 §20.1.10.55; the
element is §20.1.9.18). The definitions — `avLst` defaults, `gdLst`, `pathLst` — are the standard's
own `presetShapeDefinitions`, transcribed into **`spec/drawing/preset-geometries.json`**. That file
and the ADR recording its provenance are **RE-1162 phase 3's**; this section fixes its shape so the
transcription has a target:

```
{ "<prst>": {
    "avLst": [ { "name": "adj", "fmla": "val 16667" }, … ],
    "gdLst": [ { "name": "x1",  "fmla": "*/ ss a 100000" }, … ],
    "rect": { "l": "l", "t": "t", "r": "r", "b": "b" },
    "pathLst": [ { "w": 21600, "h": 21600, "fill": "norm", "stroke": true, "extrusionOk": false,
                   "cmds": [ { "c": "moveTo", "pts": [ … ] }, … ] }, … ] } }
```

Per path: `w`, `h`, `fill`, `stroke`, `extrusionOk`, and a command list drawn from
`moveTo lnTo arcTo quadBezTo cubicBezTo close` (ECMA-376 Part 1 §20.1.9.16 and the elements around
it). `ahLst` and `cxnLst` are the **only two children omitted**: an adjust handle is an editing
affordance and a connection site is §8's, read off the shape rather than off the preset.

**`rect` is carried, and it is carried because §7.1 reads it.** A `presetShapeDefinition` may state
an `a:rect` — the *text* rectangle, a sibling of `pathLst` (ECMA-376 Part 1 §20.1.9; the element is
named here rather than numbered, because a number for it is one thing this phase could not inherit
from a citation already in force in this tree) — whose four edges are guide expressions like any
other, evaluated by §2.3's machinery against the same `avLst`/`gdLst` and in the same coordinate
space as a path. Transcribe it verbatim where the definition states one and **omit the key where it
does not**; §7.1 then insets the frame box for a preset with no `rect` and that rectangle for a
preset with one. Whether the standard states that same fallback for an absent `a:rect` is
**OPEN-22**: this phase could not read the element's own prose (see the note on citations above), so
the frame-box arm is the documented reading rather than a quoted one, and phase 3 — which opens the
standard to transcribe these definitions — closes the row with what it finds. A transcription that silently dropped the key would make §7.1's second arm unreachable for
every preset and inset the frame box everywhere, which is the kind of deviation nothing in the
report would state.

**Tier 1 is the set this module draws.** A preset in the table is drawn from its definition; one
outside it draws nothing in its outline and records `F-LAY-shape-geometry-other` `unsupported` with
**W4201**, the preset named — and the frame's text body still draws (§7), because a body's rectangle
is the frame box (§7.1) and does not depend on the outline.

**The fill-mode rule, which is what makes the table smaller than `ST_ShapeType`.** A path states a
`fill` mode; `norm` and `none` are the two this module can honour. The four shading modes —
`lighten`, `lightenLess`, `darken`, `darkenLess` — ask for a *factor* the standard does not give, so
a preset one of whose paths uses one is **tier 2 at M1**: drawing it in the frame's flat fill would
be a deviation nothing in the file states the size of, and inventing the factor is the guess CONTRIBUTING.md
forbids. **Which candidates that excludes is not evaluated here** — it is a fact about
`presetShapeDefinitions`, which phase 3 transcribes. **OPEN-6** carries it, and the check it names is
the census: none of the twelve presets that census observed may be excluded without the ≥ 95 %
coverage claim being re-taken.

### 2.2 The tier-1 candidate set

Chosen against `docs/internal/corpus-intake/shape-census.md`, which counts 1187 preset occurrences
over 363 workbooks in two corpora and finds **twelve distinct presets, all of them below** — so this
table covers **100 %** of observed preset occurrences, against the ≥ 95 % RE-1162 requires. It is
deliberately wider than the twelve: both corpora are templates and bug-report attachments, neither is
a workbook somebody drew a diagram in, and a table of twelve would report `unsupported` for every
star, flowchart and block arrow (census §2, "what that margin does and does not buy").

```
rect roundRect snip1Rect snip2SameRect snip2DiagRect snipRoundRect round1Rect round2SameRect
round2DiagRect ellipse triangle rtTriangle parallelogram trapezoid diamond pentagon hexagon
heptagon octagon decagon dodecagon pie chord arc blockArc donut noSmoking frame halfFrame corner
diagStripe plus plaque teardrop heart lightningBolt wave doubleWave star4 star5 star6 star7 star8
star10 star12 star16 star24 star32 irregularSeal1 irregularSeal2 rightArrow leftArrow upArrow
downArrow leftRightArrow upDownArrow quadArrow leftRightUpArrow bentArrow uturnArrow leftUpArrow
bentUpArrow notchedRightArrow homePlate chevron stripedRightArrow rightArrowCallout leftArrowCallout
upArrowCallout downArrowCallout wedgeRectCallout wedgeRoundRectCallout wedgeEllipseCallout
cloudCallout flowChartProcess flowChartAlternateProcess flowChartDecision flowChartInputOutput
flowChartPredefinedProcess flowChartInternalStorage flowChartDocument flowChartMultidocument
flowChartTerminator flowChartPreparation flowChartManualInput flowChartManualOperation
flowChartConnector flowChartOffpageConnector flowChartPunchedCard flowChartPunchedTape
flowChartSummingJunction flowChartOr flowChartCollate flowChartSort flowChartExtract flowChartMerge
flowChartOnlineStorage flowChartDelay flowChartDisplay line lineInv straightConnector1
bentConnector2 bentConnector3 bentConnector4 bentConnector5 curvedConnector2 curvedConnector3
curvedConnector4 curvedConnector5 leftBracket rightBracket leftBrace rightBrace bracketPair
bracePair mathPlus mathMinus mathMultiply mathDivide mathEqual mathNotEqual
```

Phase 3 removes from this list any preset **OPEN-6**'s reading of `presetShapeDefinitions` excludes,
and re-reads the census to confirm the coverage claim survives.

### 2.3 The guide language

The formula language of `gdLst` and `avLst` (ECMA-376 Part 1 §20.1.9.11), evaluated left to right
over already-evaluated guides:

| operator | arity | meaning |
|---|---|---|
| `*/` | 3 | `(a × b) ÷ c` |
| `+-` | 3 | `a + b − c` |
| `+/` | 3 | `(a + b) ÷ c` |
| `?:` | 3 | `a > 0 ? b : c` |
| `abs` | 1 | absolute value |
| `at2` | 2 | `atan2(y, x)`, in 60000ths of a degree |
| `cat2` | 3 | `a × cos(atan2(c, b))` |
| `cos` | 2 | `a × cos(b)` |
| `max` / `min` | 2 | larger / smaller |
| `mod` | 3 | `sqrt(a² + b² + c²)` |
| `pin` | 3 | clamp `b` to `[a, c]` |
| `sat2` | 3 | `a × sin(atan2(c, b))` |
| `sin` | 2 | `a × sin(b)` |
| `sqrt` | 1 | square root |
| `tan` | 2 | `a × tan(b)` |
| `val` | 1 | a literal |

Built-in guides, available to every formula without being declared:
`l t r b w h hc vc ss ls wd2 wd3 wd4 wd5 wd6 wd8 wd10 wd12 wd32 hd2 hd3 hd4 hd5 hd6 hd8 hd10 hd12
ssd2 ssd4 ssd6 ssd8 ssd16 ssd32 cd2 cd4 cd8 3cd4 3cd8 5cd8 7cd8`.

Rules:

1. **Angles are 60000ths of a degree** everywhere in this language, as they are in `@rot`.
2. **`avLst` overrides are applied before `gdLst` is evaluated.** A shape's `a:avLst` replaces the
   preset's defaults by name; a name the preset does not define is ignored.
3. **The path coordinate space is `w` × `h`, scaled to the frame box.** A path's points are in its own
   `w`/`h` units and map linearly onto the box §3 gives the frame.
4. **`arcTo` sweeps an ellipse.** From the current point, on the ellipse of radii `wR`/`hR`, starting
   at `stAng` and sweeping `swAng`, flattened to cubic Béziers of **≤ 90° each** with
   `k = 4/3 · tan(θ/4)` — FS-05 §3.3's rule, used here rather than restated, so one arc flattening
   exists in this engine.
5. **`quadBezTo` is raised to a cubic by the exact identity** FS-06 §13 rule 3 uses:
   `C1 = P0 + ⅔(P1 − P0)`, `C2 = P2 + ⅔(P1 − P2)`. An identity is not an approximation and owes no
   report entry.
6. **`custGeom` is evaluated by the same machinery** and reported under `F-LAY-shape`. Its `pathLst`
   is the shape's own; its `gdLst` and `avLst` are read the same way.
7. **A guide that cannot be evaluated refuses the shape.** A reference to an undefined name, a
   division by zero, or a result that is not finite: nothing is drawn in the outline, **W4210**
   (warn) names the frame and the rule, and the occurrence is `unsupported`. Nothing is invented for
   it, and the frame's text body still draws.
8. **All angle arithmetic goes through `Rendlio.Layout.DegreeTrig`** (FS-00 §3 R4). `libm` differs
   across platforms and a preset's outline must not.

### 2.4 What the geometry produces

One or more closed or open subpaths in the frame's own box, in `M`/`L`/`C`/`Z` (FS-08 §3.1's
vocabulary). A path with `fill` other than `none` contributes to the fill (§4); a path with
`stroke="1"` contributes to the stroke (§5). The IR has no transform, so the points are already in
page coordinates when they reach `fillPath`/`strokePath` (§3, §10).

## 3. Transforms

**The frame box is FS-03 §14's `frameRect`, and a top-level frame's own `a:xfrm/a:off|a:ext` is not
read for placement.** The anchor states where the frame is; the shape transform inside it states
where the shape sits in the *authoring* coordinate space, and the two disagree in real files as often
as they agree — `LAY/drawing-extent`'s four frames each carry a deliberately-disagreeing 9525-EMU
placeholder for exactly this reason, and the census counts 1422 `a:xfrm` elements against 176 parts.
**OPEN-1** records the reading and names that fixture as its probe.

What *is* read off a top-level `a:xfrm`:

- **`@flipH` / `@flipV`** mirror the shape about the frame box's centre, on that axis.
- **`@rot`**, in 60000ths of a degree, **clockwise** (FS-00 §6's sign convention; ECMA-376 Part 1
  §20.1.7.6), rotates the shape about the frame box's centre.

**The order is flip, then rotate.** The standard states both operations and no order for their
composition, and the two orders differ whenever a flip and a non-zero rotation are both present.
This is a documented fallback: **OPEN-2**, probed by `LAY/shape-rotation`'s `Arrow FlipH Rot90`,
recorded `approximated` + **W4216**, and the *only* case that records either for it — a flip alone
and a rotation alone compose with nothing, so neither is a deviation.

**A group maps its members' space before its own transform.** §9 states the recursion; what belongs
here is that the two are applied in that order — child space → group box, then the group's own flip
and rotation — and that the composition is recursive through nested groups.

**A hidden member is not drawn.** `xdr:cNvPr/@hidden` on a member of a group keeps it off the page
and records `skipped` (§11), which extends FS-03 OPEN-50's reading from a top-level frame to a
nested one.

## 4. Fills

`a:spPr`'s fill element, or its absence (ECMA-376 Part 1 §20.1.8). One row per element the schema
admits:

| element | what is drawn | status | code |
|---|---|---|---|
| `a:noFill` | nothing | `rendered` | — |
| `a:solidFill` | the colour, resolved per FS-01 §6.7 plus `DrawingMlColorTransforms` (§6.7's helper: `a:tint`, `a:shade`, `a:lumMod`, `a:lumOff`, `a:satMod`); `a:alpha` becomes the rgba alpha | `rendered` | — |
| `a:gradFill` | banded into **≤ 32 strips** (FS-08 §3.2) — see below | `approximated` | **W4202** (info) |
| `a:pattFill` | FS-01 §6.5's M1 coverage blend at the pattern's coverage `c`: `out = fg×c + bg×(1−c)` per sRGB channel. A `pctN` preset is exact at `N/100`; every other `ST_PresetPatternVal` takes a provisional `c = 0.5` | `approximated` | **W4203** (info) |
| `a:blipFill` | **nothing at M1.** When RE-1161's picture pipeline lands it becomes an `image` op clipped to the frame rect; a non-rectangular geometry stays `approximated`, because `clipRect` is the only clip the IR has (FS-08 §3.1) | `approximated` | **W4204** (warn) |
| `a:grpFill` | the nearest enclosing group's fill, resolved by this table | as the inherited row | as the inherited row |
| *absent* | the style matrix — see below | as the resolved row | as the resolved row |

**Gradient banding, and why it is not FS-01's M1 shortcut.** FS-01 §6.5 renders an M1 cell gradient
as a *solid* — the interpolation of the two stops around position 0.5, with W2004. That is defensible
for a cell, whose gradient is small and usually decorative; it is not defensible for a shape, whose
gradient is the shape's whole appearance and whose flat substitute fails RE-1162's SSIM acceptance.
So this module bands at M1, using FS-01 §6.5's own **M4** construction:

- per-channel sRGB interpolation between the `a:gsLst` stops;
- bands **perpendicular to `a:lin/@ang`**, taken in the shape's own box;
- an `a:path` gradient becomes concentric inset bands toward its `fillToRect`;
- each strip is clipped **producer-side**, by polygon-clipping the shape outline flattened at a
  stated tolerance, because the IR's only clip is an axis-aligned `clipRect`;
- **≤ 32 strips**, which is FS-08 §3.2's cap and FS-01 §6.5's number.

**The banding helper is written once and shared.** It lives where FS-01 §6.5's M4 cell gradients can
call it — the colour interpolation and the band geometry are the same arithmetic — so that when that
front lands there is one implementation and one set of goldens to move, not two. Which side it lives
on is an implementation decision for RE-1162 phase 4b; what this section fixes is that it is *one*
helper.

**The style matrix, which is how most real shapes get their fill.** An absent fill element defers to
`xdr:style/a:fillRef` (ECMA-376 Part 1 §20.1.4.2.10). The census counts 685 `xdr:style` blocks against
983 shapes and connectors, so this is the main path and not a fallback:

| `a:fillRef/@idx` | resolves to |
|---|---|
| `0` | no fill |
| `1`–`3` | `a:fmtScheme/a:fillStyleLst[idx − 1]` |
| `1001`+ | `a:bgFillStyleLst[idx − 1001]` |

with **`phClr` in the resolved style replaced by the reference's own colour** — the `a:schemeClr` (or
any `EG_ColorChoice`) the `a:fillRef` carries, resolved through FS-01 §6.7.2's theme table. The
resolved style is then read by this same table, so a `fillStyleLst` entry that is an `a:gradFill`
bands exactly as a stated one does.

## 5. Lines

`a:ln` (ECMA-376 Part 1 §20.1.2.2.24), or its absence.

| what the file states | what is drawn | status | code |
|---|---|---|---|
| `@w`, in EMU | width `pt = emu / 12700` (FS-00 §6) | `rendered` | — |
| `@w` absent, `a:ln` present | a provisional **9525 EMU** (0.75 pt) | `rendered` | — (**OPEN-12**) |
| `a:ln` absent **and** `lnRef/@idx` 0 or absent | **no line** | `rendered` | — (**OPEN-12**) |
| `a:noFill` inside `a:ln` | no stroke | `rendered` | — |
| `a:solidFill` inside `a:ln` | the colour, per §4's solid row | `rendered` | — |
| `a:prstDash/@val` | a provisional array, in multiples of the line width | `approximated` | **W4206** (info), **OPEN-10** |
| `a:custDash` | exact: `ds/@d` and `@sp` are thousandths of a percent of the width | `rendered` | — |
| `@cap` `flat` / `rnd` / `sq` | IR `butt` / `round` / `square` | `rendered` | — |
| `a:round` / `a:bevel` / `a:miter` | IR `round` / `bevel` / `miter` | `rendered` | — |
| `@cmpd` ≠ `sng`, or `@algn="in"` | **one centred stroke** at the stated width | `approximated` | **W4215** (info) |
| `a:headEnd` / `a:tailEnd` | an arrowhead path from `@type` × `@w` × `@len`, sized by a provisional table in multiples of the line width | `approximated` | **W4207** (info), **OPEN-11** |
| `lnRef/@idx` 1–3 with no `a:ln` | `a:fmtScheme/a:lnStyleLst[idx − 1]`, `phClr` = the reference's colour, then read by this table | as resolved | as resolved |

Three rules the table cannot carry:

1. **The miter limit is not representable.** FS-08 §3.1's `strokePath` has `join` and no limit, so
   `a:miter/@lim` is read and dropped. This costs nothing on a stroke that does not spike and is not
   separately reported: the join is `miter` either way, which is what the file asked for.
2. **A filled arrowhead insets the line end**, so the stroke stops where the head begins rather than
   running through it; the head's orientation is the path tangent at that end.
3. **The width scales with the page scale factor** (FS-03 §5.3) and **with nothing else**. Whether a
   group's own scaling (§9) also scales its members' line widths is **OPEN-4**: the standard states
   the scaling of geometry and says nothing about stroke width, and the two readings differ visibly
   on a group scaled down. The page-scale half is **OPEN-20**, which asks the same question of the
   sheet's own zoom.

## 6. Effects

`a:effectLst`'s children, `a:scene3d`, `a:sp3d`, and an `effectRef` that resolves to a non-empty
`a:effectStyleLst` entry: **none of it is drawn**. The frame records `approximated` with **W4205**
(info), **once per frame** — not once per effect, because one shape losing its shadow and its glow is
one deviation with two causes.

The census finds 49 `a:effectLst`, 35 `a:scene3d` and 35 `a:sp3d`, all of them in one corpus half and
all arriving together, so this is a real construct rather than a theoretical one. What it is not is a
*geometry* question: a shape with an effect still draws its fill, its line and its text.

`a:prstTxWarp` — WordArt's text warp — is in the same position and is named in the scope table rather
than here: it is a property of a text body, no warp is applied, and §7's own `approximated` covers it.

## 7. Text bodies

`xdr:txBody` (ECMA-376 Part 1 §21.1.2). A connector carries none — the schema gives `xdr:cxnSp` no
`txBody` — and an empty body draws nothing and records nothing beyond the frame's own occurrence.

### 7.1 The body rectangle

The body rect is the **frame box** — or, where the preset's definition states a text rectangle,
that rectangle mapped into the frame box — inset by `a:bodyPr`'s four insets. The text rectangle is
§2.1's `rect` key: four guide expressions, evaluated by §2.3's machinery in the path coordinate space
and scaled to the frame box exactly as a path is. A preset whose entry has no `rect` key uses the
frame box itself, which is **OPEN-22**; `custGeom` is read the same way, from its own `a:rect`.

| attribute | ECMA default |
|---|---|
| `@lIns` | 91440 EMU (7.2 pt) |
| `@tIns` | 45720 EMU (3.6 pt) |
| `@rIns` | 91440 EMU (7.2 pt) |
| `@bIns` | 45720 EMU (3.6 pt) |

**These four are the standard's own defaults and are not an open row.** A rig CONFIRMATION belongs in
`LAY/textbox-rich`'s README rather than in this table: the numbers are stated, and what a probe adds
is corroboration rather than a decision. `LAY/textbox-rich`'s `Custom Insets` frame states all four
away, so a reader that ignored the attributes and one that ignored the defaults give different
answers on it.

### 7.2 Wrapping, anchoring and alignment

- **`@wrap="square"`** (or absent): FS-03 §8.5 steps 1–3 over the inset width, through `Rendlio.Text`'s
  `LineBreaker` and `TextShaper`. No break class is derived here, for §8.5's own reason.
- **`@wrap="none"`**: hard breaks only, and **no horizontal clip** — the run is drawn whole and
  overruns the body rect, which is what the attribute asks for.
- **`@anchor`** `t` / `ctr` / `b` places the block vertically in the body rect; **`@anchorCtr`**
  centres it horizontally on the block's own extent rather than on the rect's.
- **Paragraph `a:pPr/@algn`** `l` / `ctr` / `r` are honoured. **`just` and `dist` are drawn left**,
  `approximated`, **W4209** — the same disposition FS-03 §8.2 gives them at M1, reached here for the
  same reason.
- **Line pitch** is FS-06 §5's `lineHeightPt(sizePt)` multiplied by `a:lnSpc`: `a:spcPct/@val` in
  thousandths of a percent (default 100 %), or `a:spcPts/@val` as an absolute in hundredths of a
  point. `a:spcBef` and `a:spcAft` add before and after the paragraph. **Which metric the percentage
  multiplies** — the shaped line's own height or the paragraph's largest run's — is **OPEN-15**.

### 7.3 Runs

- **The face** is `a:latin/@typeface`, with `+mn-lt` and `+mj-lt` resolving to the theme's minor and
  major latin (`ThemeReader` already reads both), then `b`/`i` into a `FontKey` (FS-06 §1). The census
  counts 3832 theme-font references against 1228 explicit sizes, so this is the common path.
- **`@sz`** is hundredths of a point. **Absent takes a provisional 1800** (18 pt) — **OPEN-14**.
- **Colour** follows a ladder: the run's own `a:solidFill`, else `xdr:style/a:fontRef`'s colour, else
  a provisional **`FF000000`** — **OPEN-13**.
- **`@u` and `@strike`** are FS-06 §8's geometry; **`@baseline`** is FS-06 §7's superscript/subscript.
  Neither is re-derived here.
- **`a:fld`** draws its cached `a:t` and is **never evaluated** (ADR-002: this engine computes no
  field). A field with no cached text draws nothing.
- **`a:br`** is a hard break. **`a:tab`** is drawn as U+0020, which is FS-06 OPEN-6's reading.
- **Bullets.** `a:buChar` and `a:buAutoNum` are drawn with the paragraph's first run's font, at the
  paragraph's `@marL` and `@indent`: `approximated`, **W4209**. `a:buNone` and an absent bullet draw
  nothing. `a:buAutoNum`'s numbering restarts per body.

### 7.4 Autofit and overflow

| element / attribute | what happens | status |
|---|---|---|
| `a:normAutofit` | `@fontScale` and `@lnSpcReduction` are applied as stated — they are numbers in the file, not a re-measurement | `rendered` |
| `a:spAutoFit` | the **saved geometry is honoured** and the frame is not re-grown | `rendered`, **OPEN-16** |
| `a:noAutofit`, absent | nothing | `rendered` |
| `@vertOverflow` absent or `overflow` | no clip | `rendered` |
| `@vertOverflow="clip"` | `clipRect` on the **unrotated** body rect; a rotated body is `approximated` instead, because `clipRect` is axis-aligned | `rendered` / `approximated` + **W4209** |
| `@vertOverflow="ellipsis"` | clip, no ellipsis glyph | `approximated` + **W4209** |
| `@horzOverflow="clip"` | as `@vertOverflow="clip"` on the other axis | as above |

### 7.5 Vertical and rotated text

- **`@vert="vert"` / `"vert270"`** turn the body ±90°, through the outline route below.
- **`@vert="wordArtVert"`** is FS-06 §9's upright stack, which this module calls rather than
  re-derives.
- **`@vert="eaVert"` / `"mongolianVert"` / `"wordArtVertRtl"`** are drawn **as `vert`**,
  `approximated`, **W4209** — each states a script-specific arrangement this engine does not
  implement, and the census observed none of them.
- **`a:bodyPr/@rot` adds to the shape's rotation**; **`@upright="1"` cancels it**, so an upright body
  in a turned shape is drawn level.
- **The outline route.** A rotated body's text is emitted as **`fillPath` glyph outlines** via FS-06
  §13, exactly as FS-03 §8.6 step 5 does for a rotated cell — the IR carries no transform (FS-08
  §3.2), so this is the only route the frozen IR allows. This module counts those runs with its own
  per-sheet code, **W4208**, which mirrors FS-03's **W3017** rather than sharing it: the two are
  different populations and a reader must be able to tell a turned *cell* from a turned *shape*.
- **Text is never mirrored by a flip.** A `@flipH` shape draws its text unmirrored. The standard
  states the flip over the shape's geometry and says nothing about its body, and mirrored text is not
  a reading any file asks for — **OPEN-3**.
- **An OTTO face has no outline to flatten** (FS-06 §13 rule 7, FS-06 OPEN-17). Such a body is drawn
  **upright** and records `unsupported` with a detail naming the face — FS-03 §8.6's own disposition,
  per **frame** rather than per run, for §8.6's own reason.

## 8. Connectors

`xdr:cxnSp` (ECMA-376 Part 1 §20.5.2.13). A connector is a shape whose geometry is one of the
connector presets and whose distinguishing property is its line:

- **Geometry, fill, line and transform are §2–§5's**, unchanged. `straightConnector1`,
  `bentConnectorN` and `curvedConnectorN` are ordinary presets in §2.2's table; their `avLst`
  adjusts bend the path exactly as any other preset's do.
- **A connector carries no text body** — the schema gives it none.
- **`a:stCxn` / `a:endCxn` are recorded and not used for placement.** They name a shape by `@id` and a
  connection site by `@idx`, and the site list is `cxnLst`, which §2.1 deliberately omits from the
  preset transcription. The anchor places the connector (§3); the attachment is carried so a later
  milestone can re-route without re-opening the part. This is **not** a deviation: the rectangle the
  anchor gives is the rectangle the producer wrote, so nothing is discarded and no report entry is
  owed (FS-00 §15 rule 2). The census observed **no** `a:stCxn` or `a:endCxn` in either corpus;
  `LAY/connectors` carries one so the reading is a claim rather than an absence.
- **The occurrence is `F-LAY-connector`**, one per `xdr:cxnSp`, and the shape ids in §11's table are
  the connector's own.

## 9. Groups and z-order

### 9.1 The group transform

`xdr:grpSp` (ECMA-376 Part 1 §20.5.2.17). Its `xdr:grpSpPr/a:xfrm` states four things: `a:off` and
`a:ext` — the group's own box — and `a:chOff` and `a:chExt` — the coordinate space its members are
written in. A member's `a:off`/`a:ext` are in child space and map onto the group box:

```
x_group = off.x + (x_child − chOff.x) × (ext.cx / chExt.cx)
y_group = off.y + (y_child − chOff.y) × (ext.cy / chExt.cy)
```

Then the group's own `@flipH`, `@flipV` and `@rot` apply about the group box's centre (§3), and the
whole composition is **recursive**: a nested group's box is a member of its parent's child space and
its own members map through both. The census counts one `a:chOff` per `xdr:grpSp` in both corpora —
212 against 212 — so this mapping is never skipped.

A `chExt` of zero on either axis makes the mapping undefined; the group and its members are not drawn
and the frame records `skipped` with **W4211**.

`a:grpFill` on a member inherits the **nearest enclosing group's** fill (§4), resolved by §4's table.
A `a:grpFill` with no enclosing group is no fill.

### 9.2 Z-order — one order for every frame

**Every frame of a drawing part paints in document order, regardless of kind** — pictures, charts,
shapes, connectors and groups alike — and a group's members paint in document order inside it.

FS-03 §12 item 7 and FS-08 §5 item 7 **already carry this order**: RE-1163 replaced their "Images
then charts" rule with document order when it wired layer 7. Both are still edited in the same change
as this section (FS-00 §15 rule 3), to name §9.2 and to add the group-member half neither line
carried, and the reason the old order had to go is unchanged: it is not a rule the file supports — a
drawing part interleaves its anchors, a shape behind a picture is written before it, and a producer
that wanted the picture behind would have written it first. Sorting by kind reorders what the author
arranged.

**This is not an FS-08 §2 rule 4 change.** That freeze covers the **type set**, the **§3.1 op table**
and the **§6 canonical form**. §5 is a z-order contract that says outright that it mirrors FS-03's
assembly order, and FS-03 owns that order; no type, no op and no canonical form moves. Editing the
mirror to keep mirroring is maintenance of the sentence, not an IR change. **If review rules
otherwise**, the FS-08 line splits out into its own RFC under `docs/ir-rfc/` and this section keeps a
pointer to it — the FS-03 half stands either way, because FS-03 owns the order.

## 10. Page assembly

### 10.1 Which pages a frame is drawn on

A frame is drawn on **every page whose body slice intersects its `frameRect`** — the slice's own rows
and columns, **excluding repeated title bands** (FS-03 §6.1). On each such page:

```
page = origin + (sheet − sliceOrigin) × scale
```

with `PagePlacement`'s origin and scale factor, and the result is then clipped to the page's content
block. Layer 7 sits **inside** FS-03 §12's body clip, so a frame never draws into a margin.

**A frame cut by a page break is drawn clipped on each page it reaches.** The sheet records **W4212**
(info) once, carrying the count of frames in that position — the cadence decided from the *sheet's
frames* rather than from its pages, which is the rule FS-03 §8.9's W3013 paragraph already states for
a merged range and which this section takes for the same reason: a cardinality must not depend on how
many pages then drew the frame.

Three of this section's rules are provisional, and each is an open row rather than a guess:

| case | reading implemented | row |
|---|---|---|
| a frame over a **repeated title band** | drawn in the body slice only; the band is not a place a frame repeats | **OPEN-17**, **W4213** (info) |
| a frame hanging past an explicit `Print_Area` | drawn, clipped to the page's content block | **OPEN-18**, **W4214** (info) |
| the clip at the page edge — the content block or the body rect | the **content block** | **OPEN-19** |

### 10.2 Two flags that keep a frame off the page

| markup | drawn? | status | why |
|---|---|---|---|
| `xdr:clientData/@fPrintsWithSheet="0"` | **no** | `rendered`, with a `detail` | the standard says the frame does not print, so not printing it is *faithful* — there is no deviation to record and no warning to raise (FS-00 §15 rule 2). The census counts 48 of them |
| `xdr:cNvPr/@hidden="1"` | **no** | `skipped` | FS-03 §14's existing disposition, unchanged: present but outside conversion semantics. The census counts 176 |

### 10.3 What this section changes in FS-03

- **FS-03 §12 item 7 and FS-08 §5 item 7** name §9.2 and gain the group-member half; the document
  order itself is already theirs (RE-1163).
- **FS-03 §14's registry paragraphs.** Four of RE-784's six rows move to this module's table
  (`F-LAY-shape`, `F-LAY-textbox`, `F-LAY-connector`, `F-LAY-group-shape`); `F-LAY-smartart` and
  `F-LAY-form-control` stay with §14, and so does the frame-level flagging pass until §11 replaces
  it.
- **FS-03 §14's fourth bullet does NOT move.** RE-1163 implemented it as
  `Rendlio.Layout.DrawingLayer` and §14 states its arithmetic; §10.1 above reaches the same seam from
  the shape side and the two have not been reconciled — **OPEN-23**.
- **FS-01 §2.1's drawing row.** "parsed, handed to charts/images module (M1S)" names FS-19 too, since
  the shape half of that hand-off now has an owning module.

## 11. Report entries

- **One occurrence per frame per id.** A group is one `F-LAY-group-shape` occurrence however many
  members it holds; a shape with text is one `F-LAY-shape` **and** one `F-LAY-textbox`, which are two
  true sentences about one object rather than a double count of either.
- **The location is FS-09 §2's three components**: the sheet name; `ref` = the anchor's from-cell as
  an A1 reference; `objectId` = `xdr:cNvPr/@name`. For an **absolute anchor**, `ref` is the cell under
  `xdr:pos` resolved through FS-03 §14's grid and clamped as FS-03 OPEN-52 states. A cell anchor whose
  corner the file omitted states no cell and contributes none, rather than being given `A1` — FS-03
  §14's existing rule.
- **`detail` names the rule that fired, not the occurrence** (FS-09 §6). A deviation's `detail` is the
  section and the reading — "§5: `@cmpd` drawn as one centred stroke" — so that an aggregated entry's
  first detail describes every occurrence under it.
- **`rendered` entries appear in `diagnose` mode only** (FS-09 §3). The `detail` on a `rendered`
  occurrence — `@fPrintsWithSheet="0"` above is the one this module states — is read there and
  nowhere else.
- **An unimplemented preset is never silent.** `F-LAY-shape-geometry-other` `unsupported` + **W4201**,
  the preset named in both.
- **A frame this module skips entirely** — a hidden frame, a group whose child space is degenerate —
  records `skipped`, and `skipped` does not reach exit 2 (FS-09 §4).

## 12. Limits and determinism

**No new FS-12 row.** A drawing part is already bounded by FS-12 §4's hardened reader (depth, entity
and size caps) and FS-12 §5's registry; `DrawingReader` takes a checkpoint per anchor, which is the
cadence FS-12 §6 leaves to the reader. RE-1162 phase 2 adds a per-**shape** checkpoint inside a
group's subtree, for the reason the per-anchor one exists: a part whose anchors are all one deeply
nested group would otherwise run to the deadline without observing cancellation. That is a cadence
inside an existing budget, not a budget — see FS-12 §5.

**Determinism.** Two runs over identical bytes and options produce byte-identical canonical IR
(FS-00 §3 R4). Two rules carry it in this module: **`DegreeTrig`** for every angle (§2.3 rule 8), and
the band count, tolerance and ordering of §4's gradient strips, which are stated numbers rather than
a search. Nothing here reads the clock, the network or the environment (FS-00 §9).

## Feature registry entries

All ids live in `spec/features.yaml` before implementation (CONTRIBUTING.md rule). Four of the five are
**moved** here from FS-03 §14, which RE-784 minted them in; `F-LAY-shape-geometry-other` is minted by
RE-1228, because RE-784's own result lists the six ids it created and this is not among them.

| id | title | milestone | retag |
|---|---|---|---|
| F-LAY-connector | DrawingML connector (`xdr:cxnSp`) drawn in its anchor rectangle | M1S | → `M1` at RE-1162 phase 6 (RE-1251) |
| F-LAY-group-shape | DrawingML group shape (`xdr:grpSp`) and its child transform | M1S | → `M1` at RE-1162 phase 6 (RE-1251) |
| F-LAY-shape | DrawingML autoshape (`xdr:sp`) drawn in its anchor rectangle | M1S | → `M1` at RE-1162 phase 6 (RE-1251) |
| F-LAY-shape-geometry-other | DrawingML preset geometry outside the tier-1 table, reported and not drawn | M1S | **stays `M1S`; the flag is the feature** |
| F-LAY-textbox | DrawingML text box (`xdr:sp` with `txBox`) and its text body | M1S | → `M1` at RE-1162 phase 6 (RE-1251) |

**Why `M1S` and not `M1` at this phase, stated because the column is machinery rather than roadmap
metadata.** This phase renders nothing: FS-19 is text, the rows change owning table, and the five
fixtures' goldens are the current engine with layer 7 empty. `docs/FEATURE-REGISTRY-TOOLING.md` §6.3
reads `M1` as "Faithful rendering (golden IR / targeted assertions)" against `M1S` as "Honest flagging
until implemented, fidelity after", and **both are due a fixture at G1** — so keeping `M1S` costs
these five fixtures nothing. What it buys is correctness in two gates that read the token directly:
`docs/RUBRIC.md` §8's *O(f)* (`tests/Rendlio.Harness.Pipeline/HonestFlagging.cs`) is the set of tags
whose milestone is beyond the release under test, and FS-00 §7's order is
`M1 | M1S | M2 | M4 | M5 | M6 | OUT` — so `M1S` puts every occurrence on the must-be-honestly-flagged
side, where this module wants it, while `M1` would move it to the must-be-drawn side and drop
`LAY/shapes-basic` — which carries a tier-2 preset precisely so the bucket has an occurrence — into
`BenchmarkAggregate.InG1Denominator`'s G1 fidelity denominator, which a file enters only when
**every** tag it carries is `M1`.

**`OUT` is not the alternative** for the tier-2 row. RE-1162 phase 8 turns the presets it observes into
this module's tier-2 candidate set, so the row is "until implemented", not out of scope forever.

**Three ids stay where they are** and are named here so a reader does not look for them:
`F-LAY-form-control` and `F-LAY-smartart` remain FS-03 §14's, and `F-IMG-picture` remains FS-01 §2.1's.

## Warning codes

FS-19 owns **W4201–W4299**, the third partition of FS-00 §8's `W4xxx` row (FS-05 has W4001–W4099 and
FS-01 W4101–W4199). That row is edited in the same change as this table.

| Code | Severity | Message template | When |
|---|---|---|---|
| W4201 | warn | `Shape preset '{preset}' not implemented; outline not drawn` | §2.1, per frame |
| W4202 | info | `Gradient fill banded into {count} strips` | §4, per frame |
| W4203 | info | `Pattern '{pattern}' drawn at a provisional coverage of {coverage}` | §4, per frame |
| W4204 | warn | `Picture fill not rendered; shape drawn without it` | §4, per frame |
| W4205 | info | `Shape effects and 3-D not rendered` | §6, per frame |
| W4206 | info | `Dash preset '{preset}' drawn with a provisional array` | §5, per frame |
| W4207 | info | `Arrowhead '{type}' drawn at a provisional size` | §5, per frame |
| W4208 | info | `{count} shape text runs emitted as outlines; not text-extractable` | §7.5, once per sheet |
| W4209 | info | `Text in '{objectId}' approximated: {detail}` | §7.2, §7.3, §7.4, §7.5 |
| W4210 | warn | `Custom geometry in '{objectId}' could not be evaluated: {detail}` | §2.3 rule 7 |
| W4211 | warn | `Drawing frame '{objectId}' skipped: {detail}` | §9.1 |
| W4212 | info | `{count} drawing frames cut by a page break; drawn clipped per page` | §10.1, once per sheet |
| W4213 | info | `Drawing frame '{objectId}' over a repeated title band drawn per the provisional rule` | §10.1, OPEN-17 |
| W4214 | info | `Drawing frame '{objectId}' past the print area drawn per the provisional rule` | §10.1, OPEN-18 |
| W4215 | info | `Line of '{objectId}' approximated: {detail}` | §5 |
| W4216 | info | `Transform of '{objectId}' approximated: {detail}` | §3, OPEN-2 |

**The three `approximated: {detail}` codes are split by *what* they are about, not by convenience.**
W4209 is a text-body deviation, W4215 a stroke one and W4216 a transform one, and each says so in its
own first word. A frame can take any of the three without taking the others — a compound-line
rectangle need carry no text at all, and the census counts 280 `@cmpd` attributes against 713 text
bodies — so one shared template would put a sentence about text in the report for a shape that has
none. FS-00 §3 R2 makes the report the place a deviation is
stated; a true code with a vague detail is a smaller failure than a precise detail under a false
sentence, and here neither is necessary.

Severity `warn` rows whose feature occurrence is `unsupported` participate in exit code 2 per
FS-10 §4; `approximated` + warn → exit 1.

`Rendlio.Layout.ShapeWarnings` registers every row above, and
`tests/Rendlio.Layout.Tests/Fs19WarningTableTests.cs` holds the registration to this table — both
columns, in this order — and asserts the range is inside W4201–W4299 and collides with neither
FS-05's nor FS-01's. The severity column is read off `ShapeWarnings.Severity`, the accessor an
emitter passes to `ReportBuilder.Warn`, and not off a warning the suite formatted for itself: `Warn`
takes the severity from its caller, so a round trip through a builder returns the argument that went
in and would hold whatever this table said. `WarningMessageTable.Combine` throws on a collision
rather than picking a winner, so the check is the only thing standing between a re-used code and a
hard failure in whichever run happens to compose both tables first.

**The table is registered and composed before anything raises a row, deliberately.** RE-1228 renders
nothing, so no code above has an emit site yet; what it has is a place in
`Rendlio.Engine.EngineWarnings` and in `Rendlio.Layout.LayoutStageMessages`, the two expressions a
run composes. A module left out of them fails at the *first* `Warn` its stage reaches, on an
operator's machine; `ConversionEngineTests` censuses every warning-code constant the module
assemblies declare against the composed table, so a table added and not joined fails on the day it is
added instead. Registering here is therefore the cheapest way to make the sub-range claim true rather
than asserted — and it is the one file under `src/` this phase adds.

## Fixtures

All under `spec/fixtures/LAY/<id>/` with `input.xlsx`, `README.md`, and golden `expected.ir.json`
(canonical serializer, FS-08 §6) unless marked *assertions*.

**Every golden here is the current engine's output, with layer 7 empty.** That is the point of
authoring them now: a frame appears in these documents only as the printed *extent* it earns through
FS-03 §4.2(e), so the five goldens are a baseline the rendering phases move rather than an expectation
they have to invent. **RE-1162 phase 6 (RE-1251) regenerates all five** when the last rendering phase
lands.

| Fixture id | Exercises | Key assertions |
|---|---|---|
| shapes-basic | §2's tier-1 presets and the one outside the table, §4's five fill kinds and the style-matrix ladder, §10.2's two flags | fifteen frames in one part; `rect`, `roundRect` with an `adj`, `ellipse` with a dashed outline, `triangle`, `rightArrow` with both adjusts, `star5`, a two-stop 90° `a:gradFill`, a `pct50` `a:pattFill`, a 50 % `a:alpha` fill over three text cells, a shape styled **only** through `xdr:style` (fillRef 3, lnRef 2, effectRef 0, fontRef minor), a `cube` for `F-LAY-shape-geometry-other`, a `cNvPr/@hidden="1"` frame, an `fPrintsWithSheet="0"` frame, one frame inside an `mc:AlternateContent` whose `mc:Choice Requires="a14"` is unsatisfiable, and one carrying `a:effectLst/a:outerShdw`. One `oneCellAnchor` and one `absoluteAnchor` among them |
| textbox-rich | §7 whole | eighteen text boxes: a single run; three paragraphs of mixed runs (`b`, `i`, `u`, `strike`, `baseline`, colours, `sz` 900–2400, `lnSpc`/`spcBef`/`spcAft`); `algn` l/ctr/r; `anchor` t/ctr/b and one `anchorCtr`; `wrap="square"` over a long paragraph and `wrap="none"` with an `a:br`; all four insets stated away; `normAutofit fontScale="70000"`; `vert="vert270"`; a `buChar` and a `buAutoNum type="arabicPeriod"`; an `a:fld type="TxLink"` with cached text; a body taller than its box under default overflow and the same body under `vertOverflow="clip"`; `+mn-lt` and `+mj-lt` runs; an empty body |
| connectors | §5's whole table and §8 | forty-two frames: the eleven `ST_PresetLineDashVal` presets and one `a:custDash`; `@cap` flat/rnd/sq; `@w` 6350/12700/28575 and one `a:ln` with no `@w`; six `ST_LineEndType` values × three `@w`/`@len` sizes on `straightConnector1`; a `bentConnector3` with an adjust; a `curvedConnector3`; one `xdr:cxnSp` carrying `a:stCxn`/`a:endCxn`; one `@cmpd="dbl"`; one `@algn="in"` |
| group-shapes | §9 | five top-level groups: one whose `chOff`/`chExt` are half its own box, holding a rect, an ellipse and a text box; one holding a nested group; one at `@rot="1800000"`; one with `@flipH`; and one that states a fill whose members are an `a:grpFill` rect, a hidden member and a connector with two arrowheads. Each group is **one** frame |
| shape-rotation | §3 and §7.5 | nine frames: `rect` at `@rot="2700000"`, `ellipse` with `@flipV`, `rightArrow` with `@flipH`, `rightArrow` with **both** (OPEN-2's only occurrence), text boxes at 90° and 270°, one with `a:bodyPr/@rot="5400000"`, one with `@upright="1"` in a turned shape, and a rotated shape spanning the column-strip page break that thirteen stated columns on US Letter portrait produce |

Every one of the five: a `spec/excel-verdicts.json` row observed on desktop Excel **16.0.20326** by
`tools/fixture-verdicts -- probe` — all five `opens`, none repaired; a README carrying the intent, the
frame table, the provenance, the OPEN rows it turns on and an Excel-verdict section; and a test
reference in `tests/Rendlio.Layout.Tests/ShapeFixtureTests.cs`, which asserts the frame count, the
kinds, the names, the `@hidden` flags, the anchors, the `mc:AlternateContent` frame arriving once
from the Fallback, a group arriving as one frame however deeply it nests, and two-parse determinism.

## Traceability

| source | covered by |
|---|---|
| operator report TODO `6e5b0d93` §3/§4 item 17 — shapes absent from the printed page | this module entire |
| RE-784 — the `F-LAY-*` rows minted with no owning module | Feature registry entries |
| RE-1157 — the frame-level `unsupported` pass this module replaces | §11 |
| FS-03 §14 — the anchor → rectangle maths | §3, §10 |
| FS-03 §12 layer 7 / FS-08 §5 item 7 — the empty layer and its order | §9.2 |
| FS-01 §2.1 — the drawing part hand-off | §1 |
| FS-08 §3.2 — no transforms, no gradients, `clipRect` the only clip | §3, §4, §7.5 |
| FS-06 §13 — glyph outlines | §7.5 |
| URS §1 — print-faithful conversion | §10 |

## Open decisions

Each row states the question, the reading implemented, the fixture that pins the provisional arm, and
the rig task that would close it. A rig task is a minimal probe workbook plus a
`Rendlio.Harness.OracleRunner` export per FS-13 §2.2; probe inputs live under the git-ignored
`corpus/probe/FS-19/` and the record under `docs/internal/oracle-probes/FS-19-*.md`. **RE-1162 phase 7
runs them.**

| # | Question | Reading implemented · fixture | Discovery task |
|---|---|---|---|
| OPEN-1 | §3: a top-level frame states both an anchor and an `a:xfrm/a:off|a:ext`, and they disagree in most real files. Which places the frame? | **The anchor.** `LAY/drawing-extent`'s four frames each carry a deliberately-disagreeing placeholder | Author one workbook whose picture's `a:xfrm` names a rectangle three columns right of its anchor, print from Excel, and read which rectangle the ink lands in. |
| OPEN-2 | §3: `@flipH`/`@flipV` and `@rot` are both stated and the standard gives no order for their composition. | **Flip, then rotate**, `approximated` + W4216 when both are present. `LAY/shape-rotation`'s `Arrow FlipH Rot90` | Author a `rightArrow` with `flipH="1" rot="5400000"`, export to PDF from Excel, and read which way the head points. One shape settles it. |
| OPEN-3 | §7.5: a `@flipH` shape's text body — mirrored or not? | **Not mirrored.** `LAY/shape-rotation` | The same probe as OPEN-2 with a text run in the shape; read whether the glyphs are mirrored. |
| OPEN-4 | §5: does a group's scaling (§9.1) scale its members' line widths, or only their geometry? | **Only the geometry; widths are unscaled.** `LAY/group-shapes`' `Scaled Group`, whose child space is half its box | Author a group at 2× and one at 0.5× holding identical 3 pt-outlined rects; measure the stroke width in the exported PDF. |
| OPEN-5 | §2.1: a path `fill` of `lighten`/`lightenLess`/`darken`/`darkenLess` — what factor? | **No factor is invented; the preset is tier 2.** No fixture — tier 2 has no drawn arm to pin | Author one shape per mode from a preset that uses it, export, and sample the two regions' sRGB against the stated fill. |
| OPEN-6 | §2.1: which of §2.2's candidates does the fill-mode rule exclude? **Not evaluated at this phase** — RE-1228 had no copy of `presetShapeDefinitions`. | **The list stands whole until phase 3 reads the definitions.** `docs/internal/corpus-intake/shape-census.md` §2 is the check | Phase 3, at transcription: exclude every preset with a shading path fill, then re-read the census and confirm tier 1 still covers ≥ 95 % of observed occurrences. |
| OPEN-7 | §4: the flattening tolerance the gradient strips are polygon-clipped at, and whether 32 strips is enough for a large shape. | **32 strips, FS-08 §3.2's cap; tolerance stated with the helper.** `LAY/shapes-basic`'s `Gradient Rect` | Render a full-page gradient rect at 32 and 64 strips and score both against Excel's export by the RE-1162 SSIM acceptance. |
| OPEN-8 | §4: the foreground coverage of every `ST_PresetPatternVal` that is not a `pctN`. | **A provisional 0.5**, `approximated` + W4203. `LAY/shapes-basic`'s `Pattern Rect` pins the exact `pctN` arm | The FS-01 OPEN-2 rig capture, extended to shape patterns: export one shape per preset and decode the tile, exactly as FS-01 §6.5's own row asks. |
| OPEN-9 | §5: a frame with no `a:ln` and an `lnRef/@idx` of 0 — no line, or the theme's first line style? | **No line.** `LAY/shapes-basic`'s `Styled Only` states `lnRef idx="2"`, so the zero arm is unpinned | Author two shapes, one with `lnRef idx="0"` and one with no `xdr:style` at all, and read whether either is outlined. |
| OPEN-10 | §5: the dash array of each of the eleven `ST_PresetLineDashVal` presets, in multiples of the width. | **A provisional array per preset**, `approximated` + W4206. `LAY/connectors` carries all eleven | Export one line per preset at three widths and measure the on/off runs in the PDF; the ratio is width-independent if the standard's own model holds. |
| OPEN-11 | §5: the size of each `ST_LineEndType` at each `@w` × `@len`. | **A provisional table in multiples of the width**, `approximated` + W4207. `LAY/connectors` carries the full cross-product | Export the same cross-product and measure each head's length and width against the stroke. |
| OPEN-12 | §5: `a:ln` with no `@w`, and `a:ln` absent with no `lnRef`. | **9525 EMU** and **no line**. `LAY/connectors`' `Width absent` | Author one shape of each and measure the stroke width, or its absence, in the export. |
| OPEN-13 | §7.3: a run with no `a:solidFill` and a frame with no `a:fontRef`. | **A provisional `FF000000`.** `LAY/textbox-rich` | Author a text box with an unstyled run over a dark fill; read the glyph colour. |
| OPEN-14 | §7.3: a run with no `@sz`. | **A provisional 1800** (18 pt). `LAY/textbox-rich`'s `Single Run` | Author a text box with no `@sz` anywhere and measure the cap height in the export. |
| OPEN-15 | §7.2: `a:lnSpc/a:spcPct` multiplies *what* — the shaped line's own height, or the paragraph's largest run's? | **The shaped line's own height** (FS-06 §5's `lineHeightPt` per line). `LAY/textbox-rich`'s `Mixed Runs` states 150 % over runs of three sizes | Author one paragraph at 150 % whose runs are 9 pt and 24 pt; measure the baseline-to-baseline distance. |
| OPEN-16 | §7.4: `a:spAutoFit` — honour the saved geometry, or re-grow the frame to the text? | **Honour the saved geometry; do not re-grow.** `LAY/textbox-rich`'s `Clipped Body` holds the `noAutofit` control | Author a `spAutoFit` box, then edit its `a:ext` smaller **outside** Excel, and read whether Excel's print re-grows it. |
| OPEN-17 | §10.1: a frame whose rectangle overlaps a repeated title band. | **Drawn in the body slice only**, W4213. No fixture yet — `LAY/shape-rotation`'s break case is the nearest | Author a sheet with `titlesRows` and a frame across the band, print, and read whether the frame repeats on page 2. |
| OPEN-18 | §10.1: a frame hanging past an explicit `Print_Area`. | **Drawn, clipped to the content block**, W4214. No fixture yet | Author a print area and a frame half outside it; read whether the outside half prints. |
| OPEN-19 | §10.1: the page-edge clip — the content block, or the body rect? | **The content block.** `LAY/shape-rotation`'s break case pins the column-strip half | The same probe as OPEN-18, read at the page edge rather than at the area edge. |
| OPEN-20 | §5: does the line width scale with the sheet's page-scale factor? | **Yes, with the page scale and nothing else.** No fixture yet | Print one shape at `@scale` 100 and 50 and measure the stroke width in each. |
| OPEN-21 | The ECMA-376 section numbers in this document are **inherited from citations already in force in this repository** and were not verified against a copy of the standard — RE-1228 had none. | **Cited as pointers rather than as page numbers.** No fixture; this is a documentation row | RE-1162 phase 3, which must open the standard to transcribe `presetShapeDefinitions`: re-verify every citation here against the edition it reads, record the edition by name and date at the head of this document, and correct any that has moved. |
| OPEN-22 | §2.1/§7.1: a preset definition that states no `a:rect` — does the standard put the text rectangle at the shape's own bounding box, or somewhere else? | **The frame box**, and `rendered`: the same rectangle a shape with no preset text rectangle already gets, so the fallback deviates from nothing a file states. `LAY/textbox-rich`'s boxes are all `rect`, whose definition does state one, so no committed fixture separates the arms yet | RE-1162 phase 3, at the same reading as OPEN-6 and OPEN-21: transcribe `a:rect` where `presetShapeDefinitions` states one, record which tier-1 presets state none, and quote the element's own prose for the absent case. If the standard leaves it open, phase 7 probes it — author one text body in a preset that states no `a:rect` and one in `rect`, same box and same string, and compare the first baseline. |
| OPEN-23 | §10.1 and FS-03 §14's fourth bullet state the same page mapping in two modules, which FS-00 §15 rule 3 allows one home for. RE-1163 landed §14's while this module was being written, so neither is a reading of the other, and they differ where it matters: §14 clips to `pageRect ∩ the page's slice ∩ §5.4's printable body` and settles the title band under FS-03 **OPEN-30**, while §10.1 clips to the content block (**OPEN-19**) and holds the title band open (**OPEN-17**). | **FS-03 §14's is the implemented one** — `Rendlio.Layout.DrawingLayer` is what fills layer 7 — and §10.1 is left unchanged pending the ruling, so OPEN-17/18/19 stay open and nothing is built on either reading yet. No fixture: layer 7 paints nothing at this phase, so no golden can separate the two. | Not a rig task. The front steward rules which module is this mapping's normative home (`docs/DEVELOPMENT.md` §7); if it is FS-03 §14, §10.1 becomes a pointer and OPEN-17/19 fold into FS-03 OPEN-30 and §5.4. |
