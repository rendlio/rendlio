# FS-19 — Drawing shapes and text boxes

**Status:** normative. Where this module and FS-00 conflict, FS-00 governs (FS-00 §15). Where it and a peer module conflict, FS-00 §15's three rules resolve it.

**Traceability:** operator report TODO `6e5b0d93` §3/§4 item 17 (shapes absent from the printed page); RE-784 (the six `F-LAY-*` rows this module takes over); RE-1157 (the frame-level report pass this module replaces); FS-03 §14 (the anchor → rectangle maths this module is stated on top of); URS §1 "print-faithful".

## Purpose

A worksheet drawing part is the second-commonest thing a real workbook puts on a printed page after
its cells, and until this module it was the largest thing Rendlio Sheets did not draw. `xl/drawings/drawingN.xml`
carries autoshapes, text boxes, connectors and groups; FS-03 §14 resolves each frame to a rectangle
and FS-03 §12's layer 7 left that rectangle empty. This module states what goes in it.

It states three kinds of rule and nothing else:

- **What the standard says**, with the ECMA-376 citation beside it.
- **A documented fallback**, where the standard states a construct and no factor, table or order for
  it — each with an `OPEN-n` row carrying the rig task that would close it, and each costing a
  `ReportBuilder` entry at the moment of decision (FS-00 §3 R2).
- **What is out of scope**, named in the scope table so a later reader does not mint a row for it by
  surprise.

There is no third category. "As Excel does" is banned here as everywhere (CONTRIBUTING.md), and a rule
this document cannot source to one of the first two is a rule it does not state.

### The edition this document cites

**ECMA-376 Part 1, 5th edition.** The download page at
`https://ecma-international.org/publications-and-standards/standards/ecma-376/` names it
*"5th edition, December 2016"*; the PDF's own title page reads *"ECMA-376-1:2016 Office Open XML
File Formats — Fundamentals and Markup Language Reference, October 2016"*. Both spellings are
recorded because they disagree and neither is wrong. The archive is
`ECMA-376-1_5th_edition_december_2016.zip`, SHA-256
`9d0bcad9cf06054785b03762fcfadbf6bab7e54a5f9d69434e34b7fd464d4129`; §2.1's transcription comes from
its `OfficeOpenXML-DrawingMLGeometries.zip` attachment, and
`docs/adr/021-preset-geometry-transcription.md` records the provenance and the licence footing.

**Every `§20.x` / `§21.x` reference below was verified against that edition by RE-1162 phase 3**,
which closed **OPEN-21**. RE-1228 wrote this module with no copy of the standard in hand and carried
its numbering forward from citations already in force in this repository; phase 3 read the standard
and **one number had moved**: `ST_ShapeType` is **§20.1.10.56**, not §20.1.10.55, which is
`ST_ShapeID`. The standard's own cross-reference under `prstGeom/@prst` (§20.1.9.18) says the same.
Two citations this document left un-numbered now have numbers — `a:rect` is **§20.1.9.22** and
`xdr:txBody` is **§20.5.2.34**, the latter beside §21.1.2, which stays as the pointer to the
paragraph and run markup §7 is actually about. Everything else resolved to the element or type it
was cited for.

**Three citations are new at this phase** and are where §2's rules now come from rather than from
the schema alone: **§20.1.9.15** (`path`, and its `@fill`/`@stroke`/`@extrusionOk` defaults),
**§20.1.10.76** (`ST_TextShapeType`, which is where the standard tabulates the built-in guides —
`ST_ShapeType` carries the same table), and **Annex H**, which declares the geometry attachment and
declares it *informative*.

## Scope

| construct | milestone | status | owner |
|---|---|---|---|
| `xdr:sp` — an autoshape with a preset geometry (§2) | M1 | drawn | **this module**, `F-LAY-shape` |
| `xdr:sp` — an autoshape whose preset is none of the format's | OUT | honest flag: `unsupported`, the name in it | **this module**, `F-LAY-shape-geometry-other` |
| `a:custGeom` — custom geometry | M1 | drawn, by §2's own machinery | **this module**, `F-LAY-shape` |
| `xdr:sp` whose `cNvSpPr/@txBox` is set, and any non-empty `xdr:txBody` | M1 | drawn | **this module**, `F-LAY-textbox` |
| `xdr:cxnSp` — a connector | M1 | drawn | **this module**, `F-LAY-connector` |
| `xdr:grpSp` — a group, nested ones included | M1 | drawn | **this module**, `F-LAY-group-shape` |
| fills, lines, effects, text bodies of any of the above | — | §4–§7 | **this module** — no row of their own; a deviation is counted against the frame's id |
| `xdr:pic` — a picture, anchored or standing in a group (§9.3) | M1S | FS-01 §2.1's; the frame's rectangle is FS-03 §14's, a member's box §9.1's | **RE-1161**, `F-IMG-picture` (FS-01) |
| a form control's shape | M1 | FS-03 §14.4 draws the control; its `xdr:sp` is no shape of its own (**FS-03 OPEN-53**) | `F-LAY-form-control` (FS-03) |
| SmartArt (`xdr:graphicFrame` over diagram `graphicData`) that brings its finished drawing | M1 | drawn (§9.4) | **this module** draws it; the row `F-LAY-smartart` is FS-03's |
| SmartArt without one | — | FS-03 §14's frame pass, `unsupported` | FS-03 |
| a chart (`xdr:graphicFrame` over ChartML), anchored or standing in a group (§9.3) | M1S | FS-05's; a member's box is §9.1's | FS-05 |
| a slicer or a timeline (an `mc:Choice` over slicer `graphicData`) | M1 | FS-03 §14.2 draws it; the text box beside it in the file is not drawn. In a group it is not drawn (§9.3) | `F-LAY-slicer` (FS-03) |
| shadow, glow, soft edge and reflection of a shape or a picture, the light of its `a:scene3d` and the bevel of its `a:sp3d` | — | drawn (§6, §6.1) | **this module**, counted against the frame's id |
| WordArt: a text warp (`a:prstTxWarp`), and a fill, an outline and effects of a run | — | drawn (§7.7) | **this module**, `F-LAY-textbox` |
| a text's own `a:scene3d` or `a:sp3d`, a camera that does not look straight at a shape, the contour of a body, and the effects §6 has no rule for | OUT of this module | §6.1, §7.7: not drawn, `approximated` | not registered here |
| `xdr:contentPart` — an ISF/ink part | OUT of this module | not drawn; FS-03 §14 reports it | `F-LAY-shape`, `unsupported` |
| a picture *frame* — the anchor → rectangle maths | — | FS-03 §14 | FS-03 |

**Two of the four constructs in the last block were never observed.** the unpublished corpus-intake record shape-census
counts 176 worksheet drawing parts across 363 workbooks and finds **no `xdr:contentPart` at all** and
**no shape-level `a:blipFill`** — so the two rules this module states for them (§4's picture-fill row
and the ink exclusion) are stated from the schema, not from a measurement, and nothing in either
corpus would exercise either.

**Every preset of `ST_ShapeType` is drawn.** `F-LAY-shape-geometry-other` is what is left: a name the standard does
not have. Nothing says what such a shape looks like, and Excel does not open the workbook; its outline is not drawn, its
text is, and the entry names it.

## 1. Source model

A frame is what `Rendlio.Ooxml.DrawingReader` already publishes plus the DrawingML inside it. This
section fixes which elements this module reads and where the reading happens; it states no geometry.

- **The part is `xl/drawings/drawingN.xml`**, reached by the worksheet's `drawing` relationship
  (FS-01 §2.1). A chartsheet's drawing is read too (RE-1941), and none of this module's frames is
  drawn on one: FS-03 §4.3 prints the chart and reports a shape beside it `unsupported`, so this
  module's painter is never handed a chartsheet's frame.
- **`mc:AlternateContent` is resolved before this module sees anything** (FS-01 §2.3): the first
  satisfiable `mc:Choice`, else the `mc:Fallback`, else a drop that is reported. `a14`
  (Office 2010 DrawingML) is understood, because Excel draws that branch: a formula (§7.3), a picture
  taken with the camera, and the stand-in of an embedded object or a form control, which FS-03 §14.3
  and §14.4 take out again. `LAY/shapes-basic` carries one that stands for nothing and is drawn as a shape.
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

**What of this section is implemented.** All of it, by RE-1162 phase 2, in `Rendlio.Ooxml` and
`Rendlio.Model` and nowhere else. `DrawingReader` keeps the `xdr:` half of the walk and dispatches
the DrawingML half to `DrawingMlReader`; a frame gains `DrawingFrame.Content` — one of
`ShapeContent`, `ConnectorContent`, `GroupContent`, and `null` for the three kinds the scope table
gives another module — and `DrawingFrame.PrintsWithSheet`. A group's members are `GroupMember`s
inside its one frame, recursively (§9.1). `ThemeReader` reads `a:fmtScheme` into
`ResolvedTheme.FormatScheme`, and an `xdr:style` reference is resolved **at read time** with
`phClr` substituted, so no theme reference reaches the model (FS-00 §6).

**What this phase deliberately does not do.** It evaluates no guide (§2.3 is phase 3's), maps
nothing onto a page (§3, §10 are phase 4a's), lays out no text (§7 is phase 5's), and **records no
feature occurrence and raises no W42xx code** — the reader paints nothing, and a deviation is
reported at the moment of decision by the front that decides it (FS-00 §3 R2). The two codes it
does raise are FS-01's: **W2010** for a value outside an attribute's stated set, taking that
attribute's default; **W2002** for a colour element that names nothing this module can resolve. The
per-**shape** checkpoint §12 asks for is taken as each shape is entered, beside the per-anchor one.

## 2. Geometry

### 2.1 The preset table and where it lives

A preset geometry is `a:prstGeom/@prst`, one of `ST_ShapeType` (ECMA-376 Part 1 §20.1.10.56; the
element is §20.1.9.18). The definitions — `avLst` defaults, `gdLst`, `pathLst` — are the standard's
own `presetShapeDefinitions`, transcribed into **`spec/drawing/preset-geometries.json`**. That file
and the ADR recording its provenance are **RE-1162 phase 3's**, and both exist:
`docs/adr/021-preset-geometry-transcription.md`, with `spec/drawing/README.md` beside the asset.
The shape:

```
{ "assetVersion": 1,
  "provenance": { "sourceFile": …, "sourceSha256": …, "edition": …, "derivation": …, … },
  "presets": {
    "<prst>": {
      "avLst": [ { "name": "adj", "fmla": "val 16667" }, … ],
      "gdLst": [ { "name": "x1",  "fmla": "*/ ss a 100000" }, … ],
      "rect": { "l": "l", "t": "t", "r": "r", "b": "b" },
      "pathLst": [ { "w": 21600, "h": 21600, "fill": "norm", "stroke": true, "extrusionOk": false,
                     "cmds": [ { "c": "moveTo", "pts": [ … ] }, … ] }, … ] } } }
```

Per path: `w`, `h`, `fill`, `stroke`, `extrusionOk`, and a command list drawn from
`moveTo lnTo arcTo quadBezTo cubicBezTo close` (ECMA-376 Part 1 §20.1.9.16 and the elements around
it — `arcTo` §20.1.9.4, `close` §20.1.9.6, `cubicBezTo` §20.1.9.7, `lnTo` §20.1.9.13, `moveTo`
§20.1.9.14, `quadBezTo` §20.1.9.21, the `path` element itself §20.1.9.15). `ahLst` and `cxnLst` are
the **only two children omitted**: an adjust handle is an editing affordance and a connection site
is §8's, read off the shape rather than off the preset.

**An attribute the attachment omits is omitted from the asset**, and §20.1.9.15's own defaults are
applied by the reader: `@fill` "a value of `norm` is assumed", `@stroke` "a value of true is
assumed". That keeps the file a function of the attachment alone, which is what makes the digest
`PresetGeometryAssetTests` holds it to mean anything. `@extrusionOk` is the one attribute whose default the
standard's prose — "a value of 0, or false is assumed" — and its own `CT_Path2D` schema disagree about. The
schema says `true`, and Excel goes by it: the line about a picture lies outside of a path that states nothing
(FS-03 §14.5, measured 2026-12-31, 16.0 build 20625). So the reader takes `true` (ADR-021). For a shape
nothing depends on it: §6 draws no 3-D.

**What is implemented.** RE-1162 phase 3 built the whole of this section as a pure library in
`Rendlio.Layout`: the asset and its strict reader (`PresetGeometryAsset`, `PresetGeometryTable`),
§2.3's evaluator (`GeometryGuideEvaluator`, `GeometryRefusal`), the outline builder
(`ShapeOutline`, `CustomGeometry`) and the helpers §4's banding and §10's page pass will consume
(`BezierFlattening`, `PathBounds`); a refusal is returned as a value for the painter to record at
the moment of decision rather than written to a `ReportBuilder` by the geometry itself.

**RE-1162 phase 4a is the consumer, and it draws.** `Rendlio.Layout.ShapeFramePainter` asks
`ShapeOutline` for the outline of every `xdr:sp`, `xdr:cxnSp` and group member, maps it through §3's
transform into sheet points and emits it into §12's layer 7 as `fillPath`/`strokePath` — one
`fillPath` per `a:path` under §2.4's nonzero rule (**OPEN-32**), with §2.1's four shading modes
applied per sRGB channel by `ShapeStyleTables.Shaded`. A name that is no preset draws no
outline and records `F-LAY-shape-geometry-other` `unsupported` with **W4201**; a refusal records
`F-LAY-shape` `unsupported` with **W4210**. `LAY/unknown-preset` holds such a name.

**`rect` is carried, and it is carried because §7.1 reads it.** A `presetShapeDefinition` may state
an `a:rect` — the *text* rectangle, a sibling of `pathLst` (ECMA-376 Part 1 §20.1.9.22) — whose four
edges are guide expressions like any other, evaluated by §2.3's machinery against the same
`avLst`/`gdLst` and in the same coordinate space as a path. It is transcribed verbatim where the
definition states one and **the key is omitted where it does not**: `line`, `lineInv`, `chartPlus`, `chartStar`
and `chartX`. §7.1 says where the text of a shape without one stands.

**The default is not the one the standard states (~~OPEN-22~~).** §20.1.9.22 reads *"The default for this rectangle is the
bounding box for the shape"*; Excel takes the empty rectangle at the shape's top left corner, for a preset and for an
`a:custGeom` alike (§7.1, measured).

**A name that is no preset** draws nothing in its outline and records `F-LAY-shape-geometry-other` `unsupported` with
**W4201**, the name in it — and the frame's text body still draws (§7), in the frame box. Excel opens no workbook that
holds one (`LAY/unknown-preset`).

**The fill-mode rule.** A path states a
`fill` mode; `norm` and `none` are honoured directly, and the four shading modes — `lighten`,
`lightenLess`, `darken`, `darkenLess` — are **measured** and honoured too. Each applies per sRGB
channel `c` in [0, 255] to the fill the path would otherwise take:

| mode | rule |
|---|---|
| `lighten` | `c' = round(0.6 × c + 0.4 × 255)` |
| `lightenLess` | `c' = round(0.804 × c + 0.196 × 255)` |
| `darken` | `c' = round(0.6 × c)` |
| `darkenLess` | `c' = round(0.804 × c)` |

Observed on Excel 16.0.20326.20144, 2026-12-03 —
the unpublished oracle-probe record FS-19-open-rows
§3.6 and §4.5 (**OPEN-5**, resolved). Twenty-four channel readings over six base colours, residual
zero on all four modes. **The modulation is per channel in sRGB and not on HSL luminance**, which the
two saturated non-primary bases are what establish; and `k = 0.804` rather than `0.8` is a reading
rather than a rounding, because Excel writes three decimals and `0.8` would print as `0.8`.

**Twenty-seven presets have such a path** (~~OPEN-6~~) — `bevel`, `can`, `cube`, `foldedCorner`, `smileyFace`, the four
`curved*Arrow`s, the two `ribbon`s, the two `ellipseRibbon`s, `leftRightRibbon`, `horizontalScroll`, `verticalScroll` and
the eleven `actionButton*`s that have a sign on them — and each is on `LAY/shape-outlines`.

### 2.2 The presets

All 187 names of `ST_ShapeType` (§20.1.10.56):

```
accentBorderCallout1 accentBorderCallout2 accentBorderCallout3 accentCallout1 accentCallout2 accentCallout3
actionButtonBackPrevious actionButtonBeginning actionButtonBlank actionButtonDocument actionButtonEnd
actionButtonForwardNext actionButtonHelp actionButtonHome actionButtonInformation actionButtonMovie actionButtonReturn
actionButtonSound arc bentArrow bentConnector2 bentConnector3 bentConnector4 bentConnector5 bentUpArrow bevel blockArc
borderCallout1 borderCallout2 borderCallout3 bracePair bracketPair callout1 callout2 callout3 can chartPlus chartStar
chartX chevron chord circularArrow cloud cloudCallout corner cornerTabs cube curvedConnector2 curvedConnector3
curvedConnector4 curvedConnector5 curvedDownArrow curvedLeftArrow curvedRightArrow curvedUpArrow decagon diagStripe
diamond dodecagon donut doubleWave downArrow downArrowCallout ellipse ellipseRibbon ellipseRibbon2
flowChartAlternateProcess flowChartCollate flowChartConnector flowChartDecision flowChartDelay flowChartDisplay
flowChartDocument flowChartExtract flowChartInputOutput flowChartInternalStorage flowChartMagneticDisk
flowChartMagneticDrum flowChartMagneticTape flowChartManualInput flowChartManualOperation flowChartMerge
flowChartMultidocument flowChartOfflineStorage flowChartOffpageConnector flowChartOnlineStorage flowChartOr
flowChartPredefinedProcess flowChartPreparation flowChartProcess flowChartPunchedCard flowChartPunchedTape
flowChartSort flowChartSummingJunction flowChartTerminator foldedCorner frame funnel gear6 gear9 halfFrame heart
heptagon hexagon homePlate horizontalScroll irregularSeal1 irregularSeal2 leftArrow leftArrowCallout leftBrace
leftBracket leftCircularArrow leftRightArrow leftRightArrowCallout leftRightCircularArrow leftRightRibbon
leftRightUpArrow leftUpArrow lightningBolt line lineInv mathDivide mathEqual mathMinus mathMultiply mathNotEqual
mathPlus moon nonIsoscelesTrapezoid noSmoking notchedRightArrow octagon parallelogram pentagon pie pieWedge plaque
plaqueTabs plus quadArrow quadArrowCallout rect ribbon ribbon2 rightArrow rightArrowCallout rightBrace rightBracket
round1Rect round2DiagRect round2SameRect roundRect rtTriangle smileyFace snip1Rect snip2DiagRect snip2SameRect
snipRoundRect squareTabs star10 star12 star16 star24 star32 star4 star5 star6 star7 star8 straightConnector1
stripedRightArrow sun swooshArrow teardrop trapezoid triangle upArrow upArrowCallout upDownArrow upDownArrowCallout
uturnArrow verticalScroll wave wedgeEllipseCallout wedgeRectCallout wedgeRoundRectCallout
```

**186 are transcribed.** The standard's attachment declares 187 definitions, but `upDownArrow` twice, the two word for
word alike, and `upArrow` not at all.

**`upArrow` is measured** (~~OPEN-27~~): Excel 16.0.20625, 2026-12-31, draws `downArrow` upside down, with both adjusts
at 50000 where the file states none, beginning at the left corner of the head and running round clockwise. Its text
rectangle is the arrow's own, turned over. Asked at its defaults and at two other pairs of adjusts, in frames of three
proportions.

**The other sixty-six were compared with Excel's page** one by one, at their defaults and with every adjust made smaller
and larger, each with a text (`LAY/shape-outlines`, 2026-12-31): each frame's colours differ from Excel's by 1.1
of 255 in the mean at most. The unpublished corpus-intake record shape-census counts 1187 preset occurrences over 363 workbooks,
of twelve presets.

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

**`+-` may be followed by one value more, which counts for nothing.** The standard's own `circularArrow`,
`leftCircularArrow` and `leftRightCircularArrow` are written so, and Excel draws them, and an `a:custGeom` with such a
guide, as if the fourth value were not there (`LAY/shape-outlines`, sheet "Markup"). It opens no workbook whose guide has
a value too many for `val` or `max`, or one too few for `+-`; here each refuses the shape, by rule 7.

**The table above was verified against §20.1.9.11's own "Usage" lines at phase 3** and every row
held, including the two whose wording is a decision rather than arithmetic: `?:` is
*"if (x > 0), then y … else z"* — strictly greater, so zero takes `z` — and `pin` is
*"if (y < x), then x … else if (y > z), then z … else y"*. Two notes on the standard's own text.
It writes `at2` as `arctan(y / x)` and `cat2`/`sat2` around the same expression; a one-argument
arctangent cannot distinguish `(1, 1)` from `(−1, −1)`, and the operator is named for taking two
arguments, so the two-argument form is what this table states and what is implemented. And
§20.1.9.11's `mod` line reads `sqrt(x^2 + b^2 + c^2)` — a typo for `y` and `z`; the arity is 3 and
the figure is the Euclidean norm.

Built-in guides, available to every formula without being declared:
`l t r b w h hc vc ss ls wd2 wd3 wd4 wd5 wd6 wd8 wd10 wd12 wd32 hd2 hd3 hd4 hd5 hd6 hd8 hd10 hd12
ssd2 ssd4 ssd6 ssd8 ssd16 ssd32 cd2 cd4 cd8 3cd4 3cd8 5cd8 7cd8`.

**Their values are the standard's**, tabulated at §20.1.10.76 (`ST_TextShapeType`, which carries the
list; `ST_ShapeType` repeats it): `l` and `t` are `0`, `r` is `w` and `b` is `h`, `hc` is `*/ w 1.0
2.0` and `vc` the same of `h`, `ss` is `min w h` and `ls` is `max w h`, `wdN`/`hdN`/`ssdN` are the
stated fraction of the width, the height and the shortest side, and the circle fractions are
constants in 60000ths of a degree — `cd2` 10800000, `cd4` 5400000, `cd8` 2700000, `3cd4` 16200000,
`3cd8` 8100000, `5cd8` 13500000, `7cd8` 18900000.

**Four of the list's names are not in that table, and they are used by the attachment anyway.**
§20.1.10.76 tabulates `wd2 wd3 wd4 wd5 wd6 wd8 wd10` and `hd2 hd3 hd4 hd5 hd6 hd8` and stops; the
definitions it accompanies reference `wd32` 51 times, `hd10` twice and `wd12` once, and `hd12`
nowhere. Those four keep their place in this list — a table that could not evaluate `rtTriangle`
would be no table — and each takes the value the stated naming scheme gives it, `wdN = w/N` and
`hdN = h/N`. That is an extrapolation and not a quotation: **OPEN-28** is the row. `wd32` is
measured by now: `ribbon`, `ribbon2` and `leftRightRibbon` are drawn with it, and stand where Excel has them
(`LAY/shape-outlines`). `rtTriangle` alone reads `wd12`, for its text rectangle; the other two are reachable only from a
`custGeom`.

Rules:

1. **Angles are 60000ths of a degree** everywhere in this language, as they are in `@rot`.
2. **`avLst` overrides are applied before `gdLst` is evaluated.** A shape's `a:avLst` replaces the
   preset's defaults by name; a name the preset does not define is ignored.
3. **The path coordinate space is `w` × `h`, scaled to the frame box.** A path's points are in its own
   `w`/`h` units and map linearly onto the box §3 gives the frame. This is the second of two spaces
   and the standard says so: §20.1.9.9's note reads *"the transform coordinate system is different
   from a path coordinate system as it is per shape instead of per path within the shape"*. The
   guides live in the first; `@w`/`@h` declare the second.

   **The shape coordinate space is the shape in EMU** (measured, 2026-12-31, Excel 16.0 build 20625, twelve
   freeforms, ~~OPEN-29~~). A guide `w` of a shape 100 points wide is 1270000, and a literal in a guide's formula, in
   `a:rect` or in the path is a number of EMU beside it. A path that states neither `@w` nor `@h` is read in that
   space, one to one, and one that states only one of the two is scaled along that side alone. A path that states
   its own grid and names a guide in it takes the guide's EMU as a number *of that grid*: `r` on a grid of half
   the shape's EMU stands at twice the shape's width. A group that scales its members, and an `a:ext` that is no
   longer the size of the frame, scale none of these numbers: they count from the box the shape is drawn in.
   A preset of the attachment is written in fractions of `w` and `h` and in grids of its own, so it comes out the
   same in every unit; it is SmartArt's connectors and other programs' freeforms that state EMU.
4. **`arcTo` sweeps an ellipse.** From the current point, on the ellipse of radii `wR`/`hR`, starting
   at `stAng` and sweeping `swAng`, flattened to cubic Béziers of **≤ 90° each** with
   `k = 4/3 · tan(θ/4)` — FS-05 §3.3's rule, used here rather than restated, so one arc flattening
   exists in this engine. The centre is **derived from the current point** rather than stated, which
   is §20.1.9.4's own rule: *"This start angle is locked to the last known pen position in the shape
   path. Thus guaranteeing a continuos shape path."* A sweep is positive clockwise like every other
   angle (§20.1.10.3).

   **Both angles are seen from the centre, not the parameter of the ellipse**: at `stAng` = 45° on an ellipse twice
   as wide as it is high, the arc begins where the ray at 45° meets it. The parameter that is drawn with is
   `t = atan2(wR·sin θ, hR·cos θ)`, taken at both ends of the sweep, and `centre = P − (wR·cos t, hR·sin t)`; the two readings
   agree at every multiple of 90° and wherever `wR = hR`. **The rays are cast in the path's own grid**, before
   `@w` and `@h` stretch it: an arc of 45° in a grid of 100 × 100 is an eighth of a circle and is stretched with it. Read on
   2026-12-31 off the sheet "Arcs" of `LAY/shape-looks` (Excel 16.0 build 20625): twelve freeforms in a box twice as wide as it is high, in square, flat
   and tall grids and in EMU, their arcs forwards, backwards and more than once round (~~OPEN-30~~).

   A sweep outside `ST_Angle`'s own `xsd:int` range refuses the shape under rule 7 rather than being
   clamped: `ST_AdjAngle` is a union of that type and a guide name (§20.1.10.1), so a guide that
   computed a wider sweep computed something the markup could not have stated.
5. **`quadBezTo` is raised to a cubic by the exact identity** FS-06 §13 rule 3 uses:
   `C1 = P0 + ⅔(P1 − P0)`, `C2 = P2 + ⅔(P1 − P2)`. An identity is not an approximation and owes no
   report entry.
6. **`custGeom` is evaluated by the same machinery** and reported under `F-LAY-shape`. Its `pathLst`
   is the shape's own; its `gdLst` and `avLst` are read the same way. Its paths are screened at the
   walk and not at the seam that reads them, under rule 7: they are the file's content, and this
   module has one disposition for content it cannot walk.
7. **A guide that cannot be evaluated refuses the shape.** A reference to an undefined name, a
   division by zero, a square root of a negative, or a result that is not finite: nothing is drawn in
   the outline, **W4210** (warn) names the frame and the rule, and the occurrence is `unsupported`.
   Nothing is invented for it, and the frame's text body still draws. A refusal drops the whole
   outline rather than the offending subpath — a half-evaluated shape would be a deviation whose size
   nothing in the report could state.

   **A path this module cannot walk is one of rule 7's cases too**, and only a `custGeom` can state
   one. §20.1.9.15's schema fragment declares `CT_Path2D` as an `xsd:choice` with `minOccurs="0"
   maxOccurs="unbounded"` over the six commands, so the markup admits a path with no commands at all
   and a path whose first command is not a `moveTo` — while §20.1.9.14 gives a path no current point
   until a `moveTo` gives it one. The empty path draws nothing and yields no subpath, which is the
   rule §2.4 already takes for a run that lays down no ink. A path that starts anywhere else
   **refuses the shape**, and what Excel draws for one is not known here and is not invented:
   **OPEN-33** is the row. A command carrying a different number of arguments than its own element
   admits (`a:moveTo` and `a:lnTo` one `a:pt`, `a:quadBezTo` two, `a:cubicBezTo` three, `a:arcTo` its
   four attributes) refuses on the same rule — schema-valid markup cannot carry one, but an invalid
   file can and nothing obliges the reader in front of this module to validate. Neither is thrown:
   FS-12 §4 keeps a hostile file off an exception path. The preset table is the other side of the
   same rule and throws at load instead, because it ships inside the assembly that reads it.

   **A box with a negative or non-finite side refuses the shape; a side of exactly zero does not.**
   A negative extent is not a rectangle and a corner that is not a number is not a place, so neither
   can be evaluated into. A zero extent can: `ST_PositiveCoordinate` admits `0`. In a frame that has lost one
   side a quotient over nought and an `at2` of nothing are nought, and §10.1 says what is drawn (~~OPEN-34~~).

   **`at2` with both arguments zero is one of rule 7's cases.** §20.1.9.11 spells the operator
   `arctan(y / x)` and `0 / 0` is not a number; the two-argument convention of returning zero there
   is a value no text in front of this engine states, so it is not invented. **OPEN-31** is the row.
   This is reached: `cloudCallout` and `wedgeEllipseCallout` hit it at an adjust value of zero, which
   their own `pin` guides admit.

   **Sixteen presets refuse at an adjust value a real file may state**, and that is the standard's
   own arithmetic: `parallelogram` at `adj="0"` computes `a = pin 0 adj 100000`
   = 0, then `x2` = 0, then `*/ h hc x2`. They are `blockArc`, `circularArrow`, `cloudCallout`,
   `curvedDownArrow`, `curvedUpArrow`, `gear6`, `gear9`, `leftCircularArrow`, `leftRightCircularArrow`,
   `leftRightUpArrow`, `leftUpArrow`, `noSmoking`, `parallelogram`, `pentagon`, `quadArrow` and
   `wedgeEllipseCallout`; every one of them draws at its own defaults, at every box.
   `ShapeOutlineTests` names the list. What Excel draws for them there has not been asked.
8. **All angle arithmetic goes through `Rendlio.Layout.DegreeTrig`** (FS-00 §3 R4). `libm` differs
   across platforms and a preset's outline must not. `DegreeTrig` answers a whole number of degrees
   from its table and a fractional angle from a fixed Taylor polynomial after an exact symmetry
   reduction, so an integer-degree angle gives the same `double` it gave before this module existed;
   `Math.Sqrt` is the one library call admitted, IEEE-754 requiring it to be correctly rounded.
   `ShapeGeometryCensusTests` reads this front's sources and holds the rule.
9. **The fill rule the subpaths of one `a:path` are read under is nonzero.** §2.4 says a path with
   `fill` other than `none` contributes to the fill and stops there, and FS-08 §3.1 offers both of the
   IR's two, so this is a documented fallback: **OPEN-32**. Nonzero is argued from the attachment
   rather than guessed. The presets that punch a hole do it by winding the inner run the other way —
   `donut`'s two rings sweep `cd4` from opposite starts — and both rules honour an opposite-wound
   hole; what separates them is `cloudCallout`, whose fifth path holds eleven same-wound `moveTo`
   runs with no `close` at all, which nonzero unions into one cloud and even-odd cancels into a
   lattice. **A single `a:path`'s runs therefore reach the fill rule in one operation**: `close` ends
   a subpath and not the path, and thirty-five presets state commands after one. In twenty-nine the next command is a
   `moveTo`, as in `donut`. **In the six accent callouts it is a line, and it is drawn, from where the closed run
   began**: the bar beside the text. §20.1.9.6 would have it ignored; Excel draws it (`LAY/shape-outlines`).
   Forty-one presets hold a path with more than one run, and `PresetGeometryAssetTests` counts both sets over the asset.
   Split into two ops, `donut`'s hole would be painted over rather than punched through.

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
**Measured** — observed on Excel 16.0.20326.20144, 2026-12-03
(the unpublished oracle-probe record FS-19-open-rows
§3.11, §4.1; **OPEN-1** resolved): the anchor places the frame in **both origin and extent**. A frame
whose `a:xfrm/a:off` named a rectangle 153 pt to the right printed at the anchor's x, and one whose
`a:xfrm/a:ext` named twice the width printed at the anchor's width. The extent half is new — it is
what `LAY/drawing-extent` does not separate, because its placeholders disagree in origin only.
**For a frame turned by 45° up to but not including 135°, or by 225° up to but not including 315°, that
extent is the box a quarter turn makes**: same centre, width and height exchanged (FS-03 §14.1, whose
rule covers every kind of frame — measured on shapes and groups as well as pictures, 2026-12-29,
Excel 16.0 build 20625). A `rightArrow` at 90° whose anchor spans 60 × 120 pt is a 120 × 60 pt arrow
standing on its side. **A frame that is mirrored once turns the other way round**, which moves the ends of the
bands: from past 45° up to and with 135°, and from past 225° up to and with 315° (2026-12-31, sheet "Turns" of
`LAY/shape-looks`: 45°, 135°, 225° and 315° under each mirror and under both).

What *is* read off a top-level `a:xfrm`:

- **`@flipH` / `@flipV`** mirror the shape about the frame box's centre, on that axis.
- **`@rot`**, in 60000ths of a degree, **clockwise** (FS-00 §6's sign convention; ECMA-376 Part 1
  §20.1.7.6), rotates the shape about the frame box's centre.

**The order is flip, then rotate — measured.** The standard states both operations and no order for
their composition, and the two orders differ whenever a flip and a non-zero rotation are both
present. Observed on Excel 16.0.20326.20144, 2026-12-03 —
the unpublished oracle-probe record FS-19-open-rows
§3.10 and §4.2 (**OPEN-2**, resolved), on two arms that fail differently under the wrong order: a
`rightArrow` with `flipH="1" rot="5400000"` prints pointing **up** (flip-then-rotate; the other order
gives down), and the same shape with `flipV="1" rot="5400000"` prints pointing **down** (the other
order gives up). **It is the same at every other angle**: arrows under each mirror and under both, turned by 33°,
45°, 100°, 135°, 225°, 300° and 315°, one of them in a group that is mirrored and turned itself, and a gradient that turns
with its shape (2026-12-31, Excel 16.0 build 20625, sheet "Turns" of `LAY/shape-looks`).

**A group maps its members' space before its own transform.** §9 states the recursion; what belongs
here is that the two are applied in that order — child space → group box, then the group's own flip
and rotation — and that the composition is recursive through nested groups.

**What is implemented.** RE-1162 phase 3 built this section as `Rendlio.Layout.ShapeTransform`: a
2×3 affine in binary64, with `Flip`, `Rotate`, `TryChildSpace` and a `Compose` that is applied once
per group level, and `PathTransform` to bake it into coordinates — which is the only way the IR can
carry a transform at all (FS-08 §3.2). `ForFrame` is the flip-then-rotate composition this section
states.

**RE-1162 phase 4a places it.** `ShapeFramePainter` composes `ForFrame(box, flipH, flipV, rot)`
for a top-level frame — `box` is the anchor's rectangle, its sides exchanged in the two bands above
(`TurnedBox`), and the shape's own `a:off`/`a:ext` read for nothing (**OPEN-1**) — and for a group composes `Rotate ∘ Flip` about the group box on top of whatever chain
the group sits in, with each member's box mapped through §9.1's child space first. Every flip and every
rotation is `rendered`; a mirrored shape turned by no right angle was `approximated` with **W4216** until RE-1945 measured it.

**Phase 3 re-read §20.1.7.6 and OPEN-2's premise held.** The element states a flip *"about the center
of its bounding box"* and a rotation in `ST_Angle`'s units, and states no order for their
composition — that absence was inherited by RE-1228 rather than read, and reading it confirmed it.
§20.1.10.3 also confirms the sign convention this section and FS-00 §6 assert: *"Positive angles are
clockwise (i.e., towards the positive y axis)."*

**A hidden member is not drawn.** `xdr:cNvPr/@hidden` on a member of a group keeps it off the page
and records `skipped` (§11), which extends FS-03 OPEN-50's reading from a top-level frame to a
nested one.

## 4. Fills

`a:spPr`'s fill element, or its absence (ECMA-376 Part 1 §20.1.8). One row per element the schema
admits:

| element | what is drawn | status | code |
|---|---|---|---|
| `a:noFill` | nothing | `rendered` | — |
| `a:solidFill` | the colour, in any of its six forms and with every transform of `EG_ColorTransform`, resolved per FS-01 §6.7.2; `a:alpha`, `a:alphaMod` and `a:alphaOff` become the rgba alpha. `tx1`, `bg1`, `tx2` and `bg2` are the theme's `dk1`, `lt1`, `dk2` and `lt2` (~~OPEN-25~~) | `rendered` | — |
| `a:gradFill` of opaque colours, along a line or in rectangles | banded into **≤ 64 strips** (FS-08 §3.2) — see below | `approximated` | **W4202** (info) |
| every other `a:gradFill`: circles, contours of the outline, a tile that is laid again, a colour the page shows through | the gradient, painted pixel by pixel — see below | `rendered` | — |
| `a:pattFill` | the pattern — §4.1 | `rendered` | — |
| `a:pattFill` whose `@prst` is no value of the schema | its foreground in one colour | `approximated` | **W4203** (info) |
| `a:blipFill` | the picture, cut at the outline — §4.2 | `rendered` | — |
| `a:blipFill` whose picture is linked, is no raster §4.2 can decode, or is not there | **nothing**; the shape is drawn without it | `approximated` | **W4204** (warn) |
| an effect of its `a:blip` that FS-03 §14.1 has no rule for | the picture without it | `approximated` | — |
| `a:grpFill` | the nearest enclosing group's fill, resolved by this table and laid once over the group — §9.1 | as the inherited row | as the inherited row |
| *absent* | the style matrix — see below | as the resolved row | as the resolved row |

**Gradient banding.** The construction is the one FS-01 §6.5 draws a cell's gradient with:

- per-channel sRGB interpolation between the `a:gsLst` stops, but for two stops at 0 % and 100 % and
  for three that go there and back, whose colours are mixed as Excel mixes them (below);
- bands **perpendicular to `a:lin/@ang`**, taken over the bounds of what is filled;
- an `a:path="rect"` gradient becomes rectangles about a point;
- each strip is clipped **producer-side**, by polygon-clipping the shape outline flattened at a
  stated tolerance, because the IR's only clip is an axis-aligned `clipRect`;
- **≤ 64 strips**, a number that is chosen: Excel writes a smooth shading. Against its page
  `LAY/shapes-basic`'s gradient, 80 pt high, is at a likeness of 0.960 with 32 strips, 0.974 with 64 and
  0.976 with 128 (~~OPEN-7~~).

**The banding helper is written once and shared.** `Rendlio.Layout.GradientBands` takes the stops, the
layout, the rectangle the gradient is laid over and the polygons to fill, all in one frame, and knows
nothing about shapes: a cell's gradient (FS-01 §6.5) and a chart element's (FS-05 §7) go through it too.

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

**Where it is.** `ShapeFramePainter.Fills` reads this table, over the fill `Rendlio.Ooxml` already resolved: the style
matrix is spent at read time (§1), so an absent fill element arrives as the row it resolved to and this front reads
one table rather than two. `a:noFill` and an unresolved absence paint nothing, and an `a:grpFill` with no group
anywhere up the chain is no fill.

**`a:gradFill` is banded — RE-1162 phase 4b.** Each filled `a:path` of the shape is cut into **64**
bands of flat colour by `GradientBands`, and each band is **one `fillPath` carrying every run of that
path clipped to what the band is drawn over** — the band itself and, where the band after it is
opaque, that one too (below) — so a path's runs still reach §2.3 rule 9's nonzero rule together and
`donut`'s counter-wound hole hollows every band it crosses, while two paths stay two ops, because
§2.1's shading modes can give them two colours. That is IR-RFC-001 §2.4's "one op, many closed
subpaths", and it holds a gradient to **≤ 64 ops per path**. The occurrence is `approximated` and
**W4202** carries the number of bands that reached the outline: a band with no area inside it is
dropped and not counted. What each piece is built from:

| piece | what the standard states | what is drawn |
|---|---|---|
| the axis | §20.1.8.41 `@ang`: *"let its value be x measured clockwise. Then ( -sin x, cos x ) is a vector parallel to the line of constant color in the gradient fill"* | bands perpendicular to `(cos x, sin x)` — vertical strips at 0°, horizontal ones at 90° — with the first stop at the left and at the top respectively, because the page's `+y` points down (FS-00 §6) |
| `@scaled` | §20.1.8.41: *"the gradient vector ( cos x , sin x ) is scaled by the width (w) and height (h) of the fill region"* | the whole field stretched with the region, so that the line of constant colour is `(−w sin x, h cos x)`: at 45° the region's own diagonal. Measured — **OPEN-39 (a)** |
| the extent | §20.1.8.33: *"Normally a gradient fill encompasses the entire bounding box of the shape which contains the fill"* | the bounds of the **paths that are filled**, not of the frame: the tail of a wedge callout is in them, the line of a line callout is not, and a star's are smaller than its box. The colour band runs between the lines of constant colour through the two extreme corners of the bounds and is cut into 64 equal widths. Measured — **OPEN-39 (f)** |
| `@rotWithShape` | §20.1.8.33: *"Specifies if a fill rotates along with a shape when the shape is rotated"* | set or absent: the gradient is taken in the shape's own box and carried by its whole transform, its mirrors included; clear: it is taken on the sheet over the bounds of the turned outline. Measured — **OPEN-39 (b)** |
| `a:path` | §20.1.8.31 `a:fillToRect`: *"the "focus" rectangle for the center shade … The center shade fills the entire tile except the margins specified by each attribute"*; §20.1.10.38 names `circle`, `rect` and `shape` | rectangles about a point, circles, or contours of the outline: the next paragraph — **OPEN-39 (c)**, **(d)**, **(h)** |
| `a:tileRect` | §20.1.8.33 and §20.1.8.59: the gradient is laid in the tile, and *"the tile rectangle is tiled across the bounding box"* | as it says; along a line every other copy is mirrored. Measured — **OPEN-39 (e)** |
| the colour | per-channel sRGB interpolation between the stops | each band the stops interpolated at its centre, alpha included, rounded half away from zero, FS-01 **OPEN-29 (j)**'s reading, of two stops at one position the one named first met first — and shaded per path by §2.1's fill mode. **Two stops at 0 % and 100 %, and three there and back, are mixed otherwise**, below |

**What an `a:path` gradient looks like.** Read off Excel's page on 2026-12-31 (16.0 build 20625,
`tools/oracle-probe/fs19-looks.py`, sheets "Contours", "Clear" and "Shared" of `LAY/shape-fills`):

- **`rect`, and an `a:path` that names nothing: rectangles about a point.** No area has the first colour alone. The point
  divides the tile, on each axis, as the two edges of `a:fillToRect` lie from the two ends of the tile: with `before` and
  `behind` for these distances it stands at `before / (before + behind)` of the tile. `a:fillToRect` is measured in from the
  *bounds*, not from the tile. Without it the point is the middle. From the point the colours run to the four sides of the
  tile, each side reached by the last one.
- **`circle`: circles about the middle of the tile**, the last colour in its corners. `a:fillToRect` does nothing.
- **`shape`: in 112 presets the contours of the outline** about the same point as `rect`'s, each place as far on as it lies on the
  way to the side of the outline behind it, the farthest where there are several. `a:tileRect` does nothing then. `can` takes
  the outline of its body, without the lid; `cube` and `foldedCorner` have the rectangles of their bounds. **In the other 75, in
  a shape of the file's own (`a:custGeom`) and over a whole group it is `circle`'s circles.** The 75 are the arrows, the
  callouts with a tail, the braces, ribbons, scrolls, waves, connectors and `donut`, `moon`, `sun`, `funnel`, `chevron`,
  `lightningBolt`, the tabs, `smileyFace`, `noSmoking`, `blockArc`, `mathDivide`, `mathNotEqual` and the flowchart's display, documents,
  disk and tape (`ShapeStyleTables.GradientAlong` has the list; each preset was filled both ways, one beside the other).
- **A tile smaller than the bounds is laid again**: along a line it runs back and forth, rectangles begin anew, circles go on
  outwards.
- **Alpha.** Along a line and in circles each colour keeps its own. In rectangles and contours the alphas count only when the
  *last* stop is translucent; when it is opaque Excel paints all of them opaque, and two stops are then mixed straight and
  not as below. The contours of `ellipse`, `flowChartConnector`, `flowChartOr` and `flowChartSummingJunction` are a circle
  pressed into the box, and their colours go by the rules of `circle` (1 January 2027, Excel 16.0.20625).

**What is painted and what is banded.** Bands have straight sides and must be opaque, because the page shows through the
line between two that only abut. So circles, contours, tiles that are laid again and every gradient with a translucent stop
are painted pixel by pixel in the outline and go to the page as an `image` op, as a picture fill does (§4.2). Everything
else stays vector.

**One place is not right yet.** Over the lid of a `can` Excel runs a gradient along the shape too, and here the lid has the last
colour alone; that frame is `approximated`.

**A gradient of two colours is a bell, and so is one there and back; any other is straight lines.** Excel writes the colours of a
gradient into its PDF as a table, so they are read and not sampled off a picture (2026-12-30, Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`).
Three stops give straight lines between them in sRGB, FS-01 §6.5's rule, but for the case below. Two stops at 0 % and 100 % give
another curve: the second colour's share at `t` is `½ + erf(4(t − ½)/√2) / (2 erf √2)`, a normal
distribution's sum with a deviation of a quarter of the band, and the colours are mixed as light,
`c = ((1 − share)·a^2.2 + share·b^2.2)^(1/2.2)`. Of the 256 colours of red to blue, and of white to
`4472C4`, none is off by a whole level.

**There and back: three opaque stops at 0 %, *m* and 100 %, the last in the colour of the first.** Along an
`a:lin` the colour of the middle stop stands at 50 % whatever *m* says, and either half is the bell above. In
an `a:path` of `rect` or `shape` it stands at *m*, the share runs straight up to it and down again, and the
colours are mixed as light. In a `circle`, and in the outlines that are one pressed into their box, all is straight lines, in sRGB. With the middle stop at 0 % or at
100 % it is one bell, from the colour of that stop to the other, also in rectangles and circles. However the file writes a colour, it is the colour
that counts. A last colour one level off, a stop that is partly clear, a fourth stop, or stops at 10, 50 and 90 %:
straight lines. Measured in shapes and in charts, 31 December 2026, Excel 16.0.20625.

**The flattening tolerance is 0.05 pt** — `BezierFlattening.TolerancePt`, which is **OPEN-7**'s
"tolerance stated with the helper": one fifteenth of a 96-dpi device pixel, so a band's clipped edge
and the curved stroke beside it cannot disagree by a visible amount at any supported scale. The ink
of a band is that polyline; the shape's own stroke keeps its curves (§2.4).

**Each band is drawn over the next one too, because bands that only abut show the page between
them.** FS-07 §11 fills every path antialiased, one fill at a time, as MuPDF does over the PDF: where
two bands share an edge inside a pixel, each covers part of that pixel and the second is composited
over a pixel the first left partly unpainted, so up to a quarter of the page shows through — a light
hairline at every band edge, at every resolution except the few that put each edge on a pixel
boundary. So a band's `fillPath` covers the band and, where the band after it is opaque, that band
too; the next band is then drawn over a pixel already covered, and the edge the two share is one
antialiased edge over ink wherever a band is at least as wide as a pixel along the gradient. The
overlap is **one band** and not the rest of the gradient: the outline's own antialiased edge is
composited once per band drawn along it, at most twice at any point this way, where bands each drawn
on to the gradient's end would stack up to 64 times there and harden a curved outline's edge into a
staircase. A band followed by a **translucent** one is not drawn under it, because it would show
through, so those two would still abut, and a gradient that has one is painted instead (above). Which bands reached the outline, and so W4202's count, is read from the bands themselves
and not from what they are drawn over.

**What reaches no band.** A path §2.1's fill mode leaves unfilled, and one whose runs enclose no area
— `line`'s single open run takes `norm` by default and still covers nothing — is no place for a fill
to go, so a gradient on an outline with nothing else is no deviation: no op, no W4202, no grade. A
gradient with fewer than two usable stops is drawn as its one stop's solid colour or as no fill, and
W4202 says 1 or 0 — **OPEN-39 (i)**.

**A `phClr` written in a frame's own markup is the theme's `dk1`** (measured, the same run): there is
nothing left to fill it. One that a style's template brought in and whose reference states no colour
paints nothing: `ShapeColor` keeps the placeholder, so that "the `a:fillRef` stated no colour" stays
tellable from "it stated black", and the frame records `approximated`. A colour whose
`DroppedTransforms` is non-empty records `approximated` too, for a transform with no value or with one
that has no rule (FS-01 §6.7.2): the reader paints nothing, so the front that spends the colour is the
one that states the deviation (FS-00 §3 R2).

### 4.1 `ST_PresetPatternVal`: the fifty-four patterns

Read on 2026-12-31 out of the tiles in Excel's own export (16.0 build 20625, `tools/oracle-probe/fs19-looks.py`, sheets
"Patterns" and "Smaller" of `LAY/shape-fills`). How much of each tile the foreground covers was counted on 2026-12-03 in
another build, and is the same to the pixel.

- **A pattern is eight rows of eight pixels**, laid beside itself. The table has a byte a row, from the top, its highest bit
  for the leftmost pixel, set where the foreground is.
- **A pixel is 0.75 pt on the paper**, at whatever scale the sheet is printed: a sheet at 60 % has the same pixels as one
  at 100 %. The first pixel stands in the corner of the paper, so two shapes beside each other share one grid.
- **It lies upright**, however the shape or the group around it is turned or mirrored, and `rotWithShape` is not asked.
- **Each colour keeps its alpha**, so a pattern with a clear background is a grid the page shows through. Without an
  `a:fgClr` the foreground is black, without an `a:bgClr` the background is white, and without a `@prst` the pattern is
  `pct5`.
- **A path's shading mode** (§2.1) shades both colours. A line (§5) is painted with the same grid.
- **`dnDiag`, `upDiag` and `diagCross` have soft edges**: a set pixel is 0.918 of the foreground, the pixel at each side of
  it in its row 0.251.

| pattern | rows | pattern | rows | pattern | rows |
|---|---|---|---|---|---|
| `pct5` | `80 00 00 00 08 00 00 00` | `narHorz` | `FF 00 FF 00 FF 00 FF 00` | `smGrid` | `FF 88 88 88 FF 88 88 88` |
| `pct10` | `80 00 08 00 80 00 08 00` | `narVert` | `55 55 55 55 55 55 55 55` | `lgGrid` | `FF 80 80 80 80 80 80 80` |
| `pct20` | `88 00 22 00 88 00 22 00` | `dashHorz` | `F0 00 00 00 0F 00 00 00` | `dotGrid` | `AA 00 80 00 80 00 80 00` |
| `pct25` | `88 22 88 22 88 22 88 22` | `dashVert` | `80 80 80 80 08 08 08 08` | `smConfetti` | `80 08 40 02 10 01 20 04` |
| `pct30` | `AA 44 AA 11 AA 44 AA 11` | `cross` | `FF 80 80 80 80 80 80 80` | `lgConfetti` | `B1 30 03 1B D8 C0 0C 8D` |
| `pct40` | `AA 55 AA 51 AA 55 AA 15` | `dnDiag` | `80 40 20 10 08 04 02 01` | `horzBrick` | `FF 80 80 80 FF 08 08 08` |
| `pct50` | `AA 55 AA 55 AA 55 AA 55` | `upDiag` | `01 02 04 08 10 20 40 80` | `diagBrick` | `01 02 04 08 18 24 42 81` |
| `pct60` | `EE 55 BB 55 EE 55 BB 55` | `ltDnDiag` | `88 44 22 11 88 44 22 11` | `solidDmnd` | `10 38 7C FE 7C 38 10 00` |
| `pct70` | `77 DD 77 DD 77 DD 77 DD` | `ltUpDiag` | `11 22 44 88 11 22 44 88` | `openDmnd` | `82 44 28 10 28 44 82 01` |
| `pct75` | `77 FF DD FF 77 FF DD FF` | `dkDnDiag` | `CC 66 33 99 CC 66 33 99` | `dotDmnd` | `80 00 22 00 08 00 22 00` |
| `pct80` | `EF FF FE FF EF FF FE FF` | `dkUpDiag` | `33 66 CC 99 33 66 CC 99` | `plaid` | `AA 55 AA 55 F0 F0 F0 F0` |
| `pct90` | `FF FF FF F7 FF FF FF 7F` | `wdDnDiag` | `C1 E0 70 38 1C 0E 07 83` | `sphere` | `77 89 8F 8F 77 98 F8 F8` |
| `horz` | `FF 00 00 00 00 00 00 00` | `wdUpDiag` | `83 07 0E 1C 38 70 E0 C1` | `weave` | `88 54 22 45 88 14 22 51` |
| `vert` | `80 80 80 80 80 80 80 80` | `dashDnDiag` | `00 00 88 44 22 11 00 00` | `divot` | `00 10 08 10 00 80 01 80` |
| `ltHorz` | `FF 00 00 00 FF 00 00 00` | `dashUpDiag` | `00 00 11 22 44 88 00 00` | `shingle` | `03 84 48 30 0C 02 01 01` |
| `ltVert` | `88 88 88 88 88 88 88 88` | `diagCross` | `81 42 24 18 18 24 42 81` | `wave` | `00 18 25 C0 00 18 25 C0` |
| `dkHorz` | `FF FF 00 00 FF FF 00 00` | `smCheck` | `99 66 66 99 99 66 66 99` | `trellis` | `FF 66 FF 99 FF 66 FF 99` |
| `dkVert` | `CC CC CC CC CC CC CC CC` | `lgCheck` | `F0 F0 F0 F0 0F 0F 0F 0F` | `zigZag` | `81 42 24 18 81 42 24 18` |

A `pctN` is not `N/100`: `pct5` covers 3.1 % and `pct75` 87.5 %.

**Two places are not right yet.** A member that takes its group's pattern through `a:grpFill` and is turned inside the group
shows the pattern turned the other way in Excel, and the grid of such a pattern begins elsewhere in each member. Here it
is upright on the paper's grid, and the turned member is `approximated`. And Excel's grid begins as far before the corner
of the paper as the sheet's cell A1 lies after it, as a chart's does (FS-05 §7.1; read off three shapes on three pages,
2027-01-01, build 20625). That is the corner itself where A1 lies whole multiples of 6 pt from it, as on the sheets above,
whose margins are 36 pt. Here it is the corner on every page, and the pattern stands up to half a tile beside Excel's.

A name that is none of the fifty-four paints its foreground in one colour, with **W4203**. The schema has no such name.

### 4.2 A shape filled with a picture

Read on 2026-12-31 off Excel's own export (16.0 build 20625, `tools/oracle-probe/fs19-looks.py`, sheet "Fills" of
`IMG/picture-looks`). A picture frame that carries the same elements prints them the same way (FS-03 §14.5), so the
sheet asks both.

- **`a:stretch`** spreads the picture over the bounds of the *outline*, which for a callout with its tail outside is more
  than the box; `a:srcRect` cuts it first, and `a:fillRect` sets it in from each side by that share of the bounds, or
  out over them where the share is negative. The outline cuts what is left.
- **`a:tile`** lays the picture beside itself at its natural size: its pixels over the density its own file states, or
  over 96 to the inch where it states none, times `@sx` and `@sy`. What `a:srcRect` leaves of it is laid in that same
  size, the size of the *whole* picture (sheet "Parts"). The first tile stands at `@algn`'s corner, side or
  middle of the bounds, moved by `@tx` and `@ty` in points of the sheet. **`@flip` is read and does nothing**: Excel's
  export lays every tile the same way round.
- **A fill that states neither** is tiled, from the top left.
- **The picture turns with the shape**, tiles and all, and is mirrored with it; under `rotWithShape="0"` it stands
  upright over the bounds of the turned outline.
- **The colours of the picture** — `a:lum`, `a:grayscl`, `a:alphaModFix` and the others — are FS-03 §14.1's.
- **A path's shading mode** (`darken`, `lighten` and the rest of §2.1) shades the picture as it shades a colour.
- An SVG beside the raster (`asvg:svgBlip`) is not drawn as paths here: the raster is, with **W4105** and
  `F-IMG-svg` `approximated` (FS-01 §2.1.1).

The pixels are painted here, once for each path the preset fills, and go to the page as one `image` op each: FS-03 §14.5 says how
many and what they count against.

## 5. Lines

`a:ln` (ECMA-376 Part 1 §20.1.2.2.24), or its absence.

| what the file states | what is drawn | status | code |
|---|---|---|---|
| `@w`, in EMU | width `pt = emu / 12700` (FS-00 §6) | `rendered` | — |
| **anything an `a:ln` leaves out, over an `lnRef/@idx` of 1–3** | the style's, each attribute and each element by itself: the width, the colour, the dash, the cap, the join, the ends — measured (below) | `rendered` | — |
| `@w` in neither | **9525 EMU** (0.75 pt) — measured | `rendered` | — |
| `@w="0"` | 0.14 pt, and no dash: every entry of §5.1's array is a multiple of nought — measured | `rendered` | — |
| no fill in either: `a:ln` absent or without one, **and** `lnRef/@idx` 0 or absent | **no line** — measured | `rendered` | — |
| `a:noFill` inside `a:ln` | no stroke, whatever `@w` and the style say — measured | `rendered` | — |
| `a:solidFill` inside `a:ln` | the colour, per §4's solid row | `rendered` | — |
| `a:gradFill` inside `a:ln` | the gradient, over the bounds of the outline and half the width of the line around them, painted along the line and its ends; one usable stop is its colour and none is no stroke. Measured — ~~OPEN-40~~ | `rendered`; `approximated` with fewer than two stops | — |
| `a:pattFill` inside `a:ln` | the pattern (§4.1) along the line. Measured, but for the dashes: Excel begins them elsewhere on a patterned line | `rendered` | — |
| `a:prstDash/@val` | §5.1's **measured** array, in multiples of the line width, phase 0, less what the caps add | `rendered` | — |
| a `@val` that is none of the eleven | continuous | `approximated` | **W4206** (info) |
| `a:custDash` | exact: `ds/@d` and `@sp` are thousandths of a percent of the width | `rendered` | — |
| `@cap` `flat` / `rnd` / `sq` | IR `butt` / `round` / `square` | `rendered` | — |
| `a:round` / `a:bevel` / `a:miter`, or none of them | IR `round` / `bevel` / `miter`, and `round` for a line that names none — measured, and see rule 4 | `rendered` | — |
| `@cmpd` `dbl`, `thickThin`, `thinThick` or `tri` | two or three strips along the line, rule 5 — measured | `rendered` | — |
| `@algn="in"` | the stroke on the outline, half of its width on either side, where Excel draws it inside | `approximated` | **W4215** (info) |
| `a:headEnd` / `a:tailEnd` | an arrowhead path from `@type` × `@w` × `@len`, sized by §5.2's **measured** rule | `approximated` | **W4207** (info) |
| `lnRef/@idx` 1–3 with no `a:ln` | `a:fmtScheme/a:lnStyleLst[idx − 1]`, `phClr` = the reference's colour, then read by this table | as resolved | as resolved |

**A line of the shape's own inherits piece by piece.** Read on 2026-12-30 (Excel 16.0 build
20625, `tools/oracle-probe/fs19-shapes.py`, sheets "Lines"): sixteen forms of `a:ln` over no style and over
`lnRef` 0 to 3, on a rectangle and on a connector, against a theme whose three styles differ in width,
colour, dash, cap, join and end. `<a:ln/>` over `lnRef` 1 prints the
style's line whole; `<a:ln w="38100"/>` prints it 3 pt wide in the style's colour;
`<a:ln cap="flat"/>` keeps the style's dash and changes its caps; `<a:tailEnd type="none"/>` takes the
style's end away and an empty `<a:tailEnd/>`, which Excel writes on every line of an old workbook, does
not. Over no style and over `lnRef` 0, an `a:ln` without a fill prints nothing.

Four rules the table cannot carry:

1. **The miter limit is not representable.** FS-08 §3.1's `strokePath` has `join` and no limit, so
   `a:miter/@lim` is read and dropped. This costs nothing on a stroke that does not spike and is not
   separately reported: the join is `miter` either way, which is what the file asked for. Nor does it
   on a line that Excel wrote: for its `lim="800000"` Excel's export states no limit, and the ten of the
   PDF format holds, as it does here. A smaller one Excel follows: at `lim="200000"` a star with a plain
   line of 6 pt has its tips cut, and ours has them whole (2027-01-01, 16.0 build 20625).
2. **A filled arrowhead insets the line end**, so the stroke stops where the head begins rather than
   running through it; the head's orientation is the path tangent at that end. §5.2 states by how
   much, per type.
3. **The width scales with the page scale factor** (FS-03 §5.3) and **with nothing else** — both
   halves measured. Observed on Excel 16.0.20326.20144, 2026-12-03
   (the unpublished oracle-probe record FS-19-open-rows
   §3.12, §3.13, §4.4, §4.18): at `pageSetup/@scale="50"` a stated 3 pt prints as 1.5 pt and a stated
   1 pt as 0.5 pt, with the geometry, the sheet-relative origin and the dash array all halving and
   the page margin **not** scaling; and a group whose `a:ext` is twice, half or two-by-one its
   `a:chExt` prints its member's stated 3 pt as 3 pt in every case, with the geometry scaled. So a
   group scales geometry alone. **OPEN-4** and **OPEN-20** are both resolved.

4. **Thirty-one presets have pointed corners unless the line is bevelled.** Excel draws `a:round` on them, and a line that
   names no join, with a mitre: the stars but for `star6` and `star7`, `plus` and the signs of arithmetic but for `mathDivide`, `rightArrow`,
   `upArrow` and `downArrow` but not `leftArrow`, `chevron`, `cube`, `moon` and eleven more, which
   `ShapeStyleTables.IsPointed` lists. Every other preset, every freeform and every picture has the join the line states.
   Read on 2026-12-31 over all presets of the attachment, each with a thick line that names no join and with one that names `a:round`
   (Excel 16.0 build 20625, `tools/oracle-probe/fs19-looks.py`, book "pointed" and sheet "Joins" of `LAY/shape-looks`).

5. **A compound line is two or three strips.** They lie, in parts of the line's width and counted from its left edge as
   seen along its way:

   | `@cmpd` | strips |
   |---|---|
   | `dbl` | 0 to 1/3, 2/3 to 1 |
   | `thickThin` | 0 to 0.6, 0.8 to 1 |
   | `thinThick` | 0 to 0.2, 0.4 to 1 |
   | `tri` | 0 to 1/6, 1/3 to 2/3, 5/6 to 1 |

   Most outlines run clockwise, so the first strip is the outer one. A mirrored shape has its strips mirrored with it. A dash
   is cut out of the whole line and then divided, so its strips begin and end together. A round end is one half disc over
   all of them; a square one makes each longer. At a round corner the strips meet in one point on the inner side where its two
   sides stand 39° apart or more, and run past each other at a sharper one; at a cut corner they always run past each other; and a
   pointed corner is a point down to 14.4° and cut below. Read on 2027-01-01 (Excel 16.0 build 20625,
   `tools/oracle-probe/fs19-wordart.py`, sheet "Strips" of `LAY/shape-relief`).

**What is implemented.** RE-1162 phase 4a implements every row above in
`ShapeFramePainter.Stroke`, emitting one `strokePath` per stroked `a:path` at
`widthPt = @w / 12700 × ScaleFactor` — rule 3's page scale, applied at emission by
`ShapeFramePlan.Paint` so that one layout serves two pages at two scales. §5.1's arrays are stored
in multiples of the width and scale with it automatically, which is what makes rule 3's
`@scale="50"` reading come out as `[6 4.5]` on a halved 3 pt `dash` without a second rule. A line
with a gradient or a pattern is no `strokePath`, which takes one `rgba` (FS-08 §3.1): it is painted as
pixels inside its own outline and goes to the page as an `image` op, as §6's effects do. The strips of a compound line are
`fillPath`s: `StrokeOutline.Strips` cuts them out of the outline of the line, anew for each page and only what the page shows. A
workbook has at most 100,000 corners and dashes of such lines, and of the dashed ones around letters that are painted (§7.7), on all
pages together. A page has those of each side of the path that it shows, no more dashes than fit across it, and a shadow without a blur
has them once more. Of the lines that come after, a compound one is drawn as one line and a dashed one without its dashes,
`approximated` with **W4215**.

**A `@val` outside `ST_PresetLineDashVal` is drawn continuous** and raises W4206, because §5.1 measured
the eleven the type admits and states no array for a twelfth.

**W4207 is raised once per frame**, which is the cadence its own row states and the one §6 argues
for: a frame whose two ends reach different arms names both types and carries both sentences rather
than raising the code twice. An `a:ln` with no fill child at all, and one carrying `a:noFill`, are
one branch and draw no stroke whatever `@w` says, once the style has been asked. An `a:miter/@lim` is
read and dropped (rule 1).

**A value outside the range its own schema type states is refused, not spent — OPEN-38.** `@w` is
declared `ST_LineWidth` and `a:custDash/a:ds/@d` and `@sp` are declared `ST_PositivePercentage`, and
neither admits a negative number; the reader admits any signed `int32` for both, because the model
records what the file said, so the range check belongs at the front that spends the value and this is
it. A `@w` below zero draws **no stroke** and a `a:custDash` with any negative stop draws the stroke
**continuous** at its stated width, each recording `approximated` with **W4215** naming the attribute.
What that refusal stops is not a wrong dash: a negative entry spent would reach `IrValidator` as
`NegativeLength` (FS-08 §7) and end the run there, so the same workbook would answer differently with
`--emit-ir` and without it — an unhandled exception in one and a page in the other. The whole array goes
rather than the one stop, so what is drawn is a pattern the file stated or no pattern at all, never a
shorter one nobody wrote.

**A dash array of nothing but zeros is emitted as no array.** Every entry of §5.1's table is a
multiple of the line width, so `@w="0"` — which `ST_LineWidth` admits and this table's first row
resolves to 0 pt — takes any dash to `[0, 0, …]`: a list FS-08 §7 admits, being non-negative, and a
pattern with no period for a renderer to step through. The ink is the same either way, because a dash
of zero length draws nothing and a gap of zero hides nothing, so this is representability and not a
deviation: no code, no occurrence, and the stroke is the hairline `@w="0"` already asked for.

### 5.1 `ST_PresetLineDashVal` arrays

Observed on Excel 16.0.20326.20144, 2026-12-03 —
the unpublished oracle-probe record FS-19-open-rows
§3.3 and §4.8 (**OPEN-10**, resolved). Thirty-three readings, eleven presets at 1, 3 and 6 pt, and
every array is an exact integer multiple of the line width `w` at all three. The dash **phase is 0**
in all thirty-three.

| preset | array |
|---|---|
| `solid` | no dash — the stroke is continuous, and no `d` is emitted |
| `dot` | `[1w 3w]` |
| `dash` | `[4w 3w]` |
| `lgDash` | `[8w 3w]` |
| `dashDot` | `[4w 3w 1w 3w]` |
| `lgDashDot` | `[8w 3w 1w 3w]` |
| `lgDashDotDot` | `[8w 3w 1w 3w 1w 3w]` |
| `sysDash` | `[3w 1w]` |
| `sysDot` | `[1w 1w]` |
| `sysDashDot` | `[3w 1w 1w 1w]` |
| `sysDashDotDot` | `[3w 1w 1w 1w 1w 1w]` |

`w` is the **drawn** width, so the array follows a page-scaled stroke automatically: rule 3's
`@scale="50"` reading prints a 3 pt `dash` as 1.5 pt with `[6 4.5]`, which is `[4w 3w]` on the scaled
width.

**A round or a square cap is taken out of the dash.** Such a cap adds half a width at both ends of a dash,
and Excel shortens every dash by one width and lengthens every gap by one, so that the pattern keeps its
length: `sysDash` at 3 pt is `[9 3]` with flat caps and `[6 6]` with round or square ones, and `dot`, a
dash as long as the line is wide, is `[0 12]`, a row of dots. Eleven patterns, the custom one among them,
at all three caps (2026-12-30, Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheet "Dashes").

**The first dash of an upright rectangle** stands at its lower left corner and goes to the right: Excel writes
such a line as the rectangle of a PDF, which begins there (2027-01-01, the same build).

**A line that is painted as pixels has the same dashes and the same dots**: one with a gradient or a pattern, and the
shadow, the glow and the soft edge of any line. Where along the outline they begin is another matter. Excel's pixels begin
elsewhere than its plain line does, by up to half a pattern and by no rule found so far; ours begin where the plain line
does (2026-12-31, 16.0 build 20625, `fs19-looks.py`, sheet "Parts" of `IMG/picture-looks`).

### 5.2 `ST_LineEndType` sizes

Observed on Excel 16.0.20326.20144, 2026-12-03 —
the unpublished oracle-probe record FS-19-open-rows
§3.4 and §4.9 (**OPEN-11**, resolved). 216 readings: six types × three `@w` × three `@len` × four
stroke widths.

> **head length = `k(@len) × base(w)`**, **head width = `k(@w) × base(w)`**,
> with **`k(sm, med, lg) = (2, 3, 5)`** and **`base(w) = max(w, 2 pt)`**, `w` the drawn line width.

Residual zero over the 144 cells of `triangle`, `stealth`, `diamond` and `oval`. `none` draws no head
and leaves the line stroked at its full length.

The clamp is measured and not assumed: 1 pt and 3 pt alone are reproduced equally well by
`k × (1.5 + w/2)`, and the two models differ at 0.5 pt and at 6 pt. Both were run, and both agree
with the clamp.

Where the head sits relative to the line end — rule 2's inset, per type:

| type | the shaft stops | the head reaches past the line end by |
|---|---|---|
| `triangle` | `len − base/2` before the end | `len − base/2` |
| `stealth` | `len − base` before the end | `len − base` |
| `diamond` | at the end | `len/2` — the head is centred on the endpoint |
| `oval` | at the end | `len/2` — the head is centred on the endpoint |

**The `stealth` row does not reproduce the record's own `len="lg"` cells — OPEN-35.** §3.4's readings
give that type an "over" of `len − base` at `sm` and at `med` on every one of the four stroke widths,
and of `len − 2 · base` at `lg`: **6, 6, 9 and 18 against the row's 8, 8, 12 and 24**, at 0.5, 1, 3
and 6 pt, on all three `@w` values alike. Twelve of `stealth`'s thirty-six cells therefore sit one
base short of the row above, which is a defect in the fit rather than in the readings. **The row
above is what is implemented** — the FS text is the requirement — and **OPEN-35** carries the re-fit.

**`arrow` is not covered by the rule above and is not given one here.** It is an open barb rather than
a closed head — a stroked V with a thickness of its own — and its extents are neither `k × base` nor
a clean function of it; it is also the one type whose 0.5 pt readings differ from its 1 pt readings,
so the clamp does not hold for it either. Its 36 measured cells are in the record's §3.4 and a rule
for it must be fitted from them. Until one is, an `arrow` head is `approximated` with **W4207** on
the size as well as on the shape.

### 5.3 Arrowhead outlines

§5.2 states how big a head is and where it sits relative to the line end. What it does not state is
the outline itself, which is here. `len` and `w` below are §5.2's measured head length and head
width — except for `arrow`, which §5.2 sizes by no rule at all: its outline is drawn at the closed
heads' multiples as the documented fallback, and **W4207** is what reports that it is.

The two attributes are independent, so a `w="lg" len="sm"` head is stubby and wide. Shapes, in a
frame whose origin is the head's **tip** and whose `+x` points the way the head points — where that
tip sits relative to the line end is §5.2's, not this table's: at the line end for `triangle` and
`stealth`, and `len/2` beyond it for `diamond` and `oval`, whose heads §5.2 measures as centred on
the end point.

| `@type` | outline | drawn as |
|---|---|---|
| `none` | nothing | — |
| `triangle` | tip, then the two back corners at `−len` | filled |
| `stealth` | the same, with the back notched forward to `0.6 · len` | filled |
| `diamond` | tip, the two flanks at `−len/2`, the tail at `−len` | filled |
| `oval` | an ellipse `len` × `w`, its rightmost point at the tip | filled |
| `arrow` | an open chevron: the two back corners and the tip, no back edge | **stroked** |

**Only `arrow` is stroked**, which is what makes rule 2's inset a per-type question; §5.2's
measured rule states the inset each type earns.

**The orientation is the path tangent** (rule 2), read off the **control polygon** rather than off a
flattened chord: for a cubic the last leg is `C₂ → P₃`, and `P′(1) = 3·(P₃ − C₂)` is that leg times a
positive scalar, so the two point the same way and nothing is differentiated. A degenerate leg falls
back to the previous vertex, walking through as many coincident ones as it meets.

**What is implemented.** `Rendlio.Layout.ArrowheadGeometry`, as a pure library — this table's
outline, the placement frame, and §5.2's two placement lengths carried beside it rather than folded
into the coordinates, so that each of the two sections stays literally what the type implements. A
width that is not a *drawn* one — zero, negative, or not a number — yields no head rather than the
clamp's 2 pt one, because §5.2's rule is stated over the drawn width and a stroke that paints
nothing has no end for a head to sit on.

**RE-1162 phase 4a emits them**, and at the *drawn* width rather than the stated one: §5.2's
`base(w) = max(w, 2 pt)` is not linear, so a head sized once in sheet points and then scaled would
be the wrong size on every page whose scale factor is not 1 — `ShapeFramePlan.Paint` therefore builds
each head on its own page's width. A filled head is a `fillPath` in the line's colour and `arrow` is
a `strokePath`; rule 2's inset moves the shaft's terminal anchor back along the tangent
`ArrowheadGeometry.TryFrameFor` already read off the control polygon, and the head is emitted after
the shaft so the two overlap the way §5.2 measures them.

**Which run of a multi-run outline the ends sit on is not stated**, and **OPEN-36** is the row: §5.2
and §5.3 are written over "the line end" and "the path tangent at that end", and every preset a
connector or a `line` shape can carry has exactly one path with one open run. A `custGeom` whose
outline has several stroked open runs draws **no head** and records `approximated` with **W4207**
naming the reason — the disposition §5.2 already gives the one type it declines to size.

## 6. Effects

A shape's or a picture's `a:effectLst` (ECMA-376 Part 1 §20.1.8.26) or, where it states none, the
`a:effectStyleLst` entry its `effectRef` names, `phClr` replaced; an `a:effectLst` that is there and empty takes the
style's away. The standard names the parameters and says nothing of what a blur is. Everything below is read off Excel's own
export (2026-12-31, 16.0 build 20625, `tools/oracle-probe/fs19-looks.py`): the sheets "Shadows", "Glows" and "Reflections" of
`LAY/shape-looks` and "Effects" and "Parts" of `IMG/picture-looks`, whose Excel pages lie beside the workbooks, and which a
test holds ours against.

An effect is cast by **what the frame prints** — fill, line and picture, each with its own strength — and not by its
outline: a shape without a fill throws the shadow of its line, a transparent pixel none.

| effect | what is drawn |
|---|---|
| `a:outerShdw` | the whole print of the frame in the one colour, under it: moved by `@dist` along `@dir`, scaled by `@sx`/`@sy` and leaning by `@kx`/`@ky` about the point `@algn` names (absent: the middle of the bottom side), its edge spread as a Gaussian of `@blurRad / 3`. It is not cut away where the frame lies over it |
| `a:prstShdw` `shdw1` | an `a:outerShdw` that has a distance and nothing else |
| `a:glow` | the outline of all ink, however faint, grown by 0.47 of `@rad` and spread as a Gaussian of `@rad / 6`, in the one colour, under the frame |
| `a:softEdge` | fill, line and picture become transparent towards their edge: the outline shrunk by 0.87 of `@rad` and spread as a Gaussian of `@rad / 3.1` |
| `a:innerShdw` | over the fill and under the line (that of letters is on both, §7.7), the part of the fill that the same fill, moved **against** `@dir` and spread as a Gaussian of `@blurRad / 3`, leaves uncovered: the shadow lies on the side `@dir` points to |
| `a:reflection` | the whole print of the frame, its shadow and glow with it, once more under it: mirrored about the lower edge of the frame's own ink (`@sy` −100 %, or flattened by a smaller one; `@algn` names the edge), moved by `@dist` along `@dir`, blurred as a shadow is, and as strong as `@stA` at `@stPos` and `@endA` at `@endPos` of the mirrored height, in between evenly |

- **The order** is reflection, shadow, glow, fill and picture, inner shadow, line, text.
- **Together:** the soft edge comes first of all. The shadow and the glow are those of the softened frame, and an inner shadow
  fades with the fill it lies on: beside a soft edge of 5 pt the horns of a `moon` give no glow, a line of 6 pt is gone and its
  glow with it, and an inner shadow at a distance of 4 pt is not to be seen (2026-12-31, 16.0 build 20625). A glow throws the
  shadow, too.
- **`rotWithShape`** absent or `1` turns and mirrors the direction, the scale and the lean with the shape; `0` keeps
  them those of the sheet, over the upright bounds of the turned shape.
- **The text of a shape is in its shadow and in its reflection,** and in none of the others. The shadow is that of the fill,
  the line, the glow and the letters together, the letters with the effects they have themselves (§7.7): a shape
  without a fill throws the shadow of its text, and letters that reach over the edge of a full one throw theirs beyond it. What
  the frame cuts of the letters (§7.4) is in neither: they are cut where they stand, and what is left of them is moved or mirrored.
  Excel lays the shadow of the letters over that of the shape as a second one, so that it is darker where both fall on one
  place; ours are one, and alike all over (2027-01-01, 16.0 build 20625).
  A shadow that is scaled or leans (`@sx`, `@sy`, `@kx`, `@ky`: the gallery's "Offset: Center", which is scaled to 102 %, and its
  perspective ones) shows no letter in Excel, while the scaled shadow of a run shows that run's own. Ours shows the letters in the
  shadow of the shape as well, so that a shape without a fill has too much of it, and the report does not name it (2027-01-02, 16.0
  build 20625). The
  reflection shows the shape with its shadow, its glow and its text, mirrored about the lower edge of the frame's own ink, or
  of its box where it prints none. It fades along the frame and the lines of the text together: a line counts from a quarter of
  its height above it to 0.48 of it below. Where `@dist` moves it down, it begins to fade halfway between the edge it
  is mirrored about and its own, or where the text ends if that is before (2027-01-01, 16.0 build 20625,
  `tools/oracle-probe/fs19-wordart.py`, sheet "Thrown" of `LAY/wordart`). Under `@vertOverflow="clip"` the letters count in
  place of the lines, from their highest ink to their lowest, and what the frame cuts away of them counts as well (the same day, an H
  of four sizes from 28 to 90 pt at the top, in the middle and at the bottom of a frame 34 pt high).
- **A group's own effects** are not its members': see below.

**What is not drawn,** and records `approximated` with **W4205** (info), **once per frame** — not once per effect, because one
shape losing two of them is one deviation with two causes:

- `a:blur`, `a:fillOverlay`, `a:effectDag`, a preset shadow other than `shdw1`, a second effect of one kind, and one whose
  colour is missing;
- a reflection that is not flipped, is scaled across or leans, or fades along another way than down;
- an `a:scene3d` whose camera does not look straight on or is turned, and an `a:sp3d` with a contour or with a material §6.1 has
  no rule for;
- the effects of a whole group (`xdr:grpSpPr`).

What of a text's looks is not drawn stands in §7.7.

**How it is drawn.** The display list knows no blur and no transparency but a colour's and a pixel's, so
`ShapeFramePainter.Looks` paints an effect as pixels (`InkCanvas`) and gives it to the page as an `image` op, a PNG with
an alpha channel: between 72 and 200 pixels to the inch, fewer the wider the blur, because a blurred edge has no detail.
A shadow without a blur, thrown by one plain colour, stays a path. Pixels count against `RENDLIO_MAX_EDITED_PIXELS` (FS-12 §5,
W8115) before they are painted, and four times more where they are effects of letters that the shadow or the reflection of the shape
shows, which have to be kept until that is painted. The arithmetic is this engine's own and the same on
every platform (FS-00 §3 R4).

**The page an effect reaches.** Excel counts an effect to the ink that decides how many pages a sheet has. Ours does
not yet: FS-03 OPEN-49 (c), and **W4214** names a frame whose effect is cut at the edge of the print area.

### 6.1 Light and bevel

`a:scene3d` lights a shape or a picture, and `a:sp3d` says what body it has. Each of the two is the frame's own or, where it
states none, that of the `a:effectStyleLst` entry its `effectRef` names. Excel prints the face as seen from straight above, in the
colours the light leaves it. The standard names the parameters and says nothing of what a light does. Everything here is read
off Excel's own export (2027-01-01, 16.0 build 20625, `tools/oracle-probe/fs19-wordart.py`): `LAY/shape-relief`, whose Excel pages
lie beside the workbook, and which a test holds ours against.

- **Without an `a:scene3d` nothing shows**, whatever the `a:sp3d` states. With one the whole face is lit, without a bevel
  too: a shape in the accent colour prints a little lighter or darker than the colour. In a SmartArt diagram (§9.4) the scene
  can stand in the style of the diagram, `dgm:styleDef/dgm:scene3d`, which its finished drawing does not name: an `a:sp3d` that
  states anything there is one that is not drawn.
- **The colour of a face** is its own colour times the light that falls on it, and added to that the light it throws back as a
  mirror does. Each rig is one light from everywhere and some from a direction; `LightRigs.cs` holds the numbers of the
  twenty-seven, under which a grey and a black face come out as Excel prints them in five steepnesses and 24 directions. The
  mirrored light falls off with the eighth power of the cosine.
- **Where the light comes from:** `@dir` turns the lights of the rig in steps of 45° from the top; an `a:rot` in the `a:lightRig`
  takes its place, one that turns nothing too. The light turns with the shape and its groups, and is not mirrored with them.
  That of the twelve rigs whose names begin with `legacy` stays where it is.
- **Materials:** `warmMatte`, which an absent `@prstMaterial` means; `matte` and `legacyMatte`, without the mirrored light;
  `plastic` and `softEdge`, with more of it in a smaller spot. Under `flat` Excel leaves the face its own colour and makes the
  edges dark. A shape without light and bevel is nearer to that than one in any of these, and so it is drawn like that.
- **The bevel** is `a:bevelT`: 6 pt by 6 pt and `circle` where it leaves that out. The face falls away over the last `@w` before its edge,
  and the edge is the outer one of the line. How steep it is at a place is `@h / @w` times the slope of its `@prst`: a quarter
  of a circle, a plain slope for `angle`, and for the ten others the slopes in `BevelProfiles.cs`, read off a bevel of 24 by 8 pt. At a
  corner the slopes of the two sides meet on the line between them, and those of a bevel wider than half the shape meet in a ridge.
- **The body** is what the paths of the geometry enclose that do not state `extrusionOk="0"`; what lies outside of it is not
  drawn. Its line has pointed corners, no gaps and no strips. A shape without a fill is its line: that has a bevel along
  both edges, and keeps its strips. The line of a picture lies on the edge of the picture under a bevel, and outside of it
  without (FS-03 §14.5).
- **A body has no soft edge and no inner shadow.** It is one where a light falls on it and its `@extrusionH` is above nought or a
  bevel, `a:bevelB` among them, has a width and a height. A light alone leaves both effects as they are. The height, `a:bevelB`
  and `@z` show nothing else from straight above. Where they stay, the inner shadow lies between the fill and the line, of a
  picture too.
- **The reflection** (§6) shows the shape without its light and its bevel.

**What is not drawn** is §6's **W4205**: another camera than `orthographicFront`, or one that is turned; the scene of a diagram; a
contour; the material `flat`; and every other one, for which the shape is drawn as `warmMatte`. A picture names them in **W3023**
(FS-03 §14.5).

**How it is drawn.** `ShapeFramePainter.Lit`. Under a light alone a colour stays a colour. With a bevel the frame is painted as
pixels, 200 to the inch, and every pixel is lit by the slope it lies on (`EdgeDistances` says how far in it lies and which way
is out); it goes to the page as an `image` op, as an effect does, and counts against the same limit. Lines without a fill are a
body of as many parts as they have paths: each part is asked for the pixels around it, and those count as well. Lights and slopes are
worked out with the engine's own sines and with products and square roots, which every platform rounds alike (FS-00 §3 R4).

## 7. Text bodies

`xdr:txBody` (ECMA-376 Part 1 §21.1.2). A connector carries none — the schema gives `xdr:cxnSp` no
`txBody` — and an empty body draws nothing and records nothing beyond the frame's own occurrence.

### 7.1 The body rectangle

The body rect is the **frame box** — or, where the preset's definition states a text rectangle,
that rectangle mapped into the frame box — inset by `a:bodyPr`'s four insets (ECMA-376 Part 1
§21.1.2.1.1, where each attribute states its own default: "If this attribute is omitted, then a
value of 91440 or 0.1 inches is implied" for `@lIns` and `@rIns`, and 45720 for `@tIns` and
`@bIns`). The text rectangle is §2.1's `rect` key: four guide expressions, evaluated by §2.3's
machinery in the path coordinate space and scaled to the frame box exactly as a path is; `custGeom` is read the
same way, from its own `a:rect`. **Where a definition states none, the rectangle is empty and lies at the frame's top
left corner** (~~OPEN-22~~): the text stands about that corner, above it with `anchor="b"`, to its left with
`algn="r"`. Measured on `line`, `chartPlus` and a freeform, each at three anchors, at the right and without a wrap
(`LAY/shape-outlines`, sheet "Markup", 2026-12-31). A shape that names no preset the standard has, or no geometry, uses
the frame box. A rectangle that cannot be evaluated, or one with a side farther than
the 10³⁰ pt of §9.1, gives way to the frame box too: `approximated` with W4209, unless the outline of the
same shape has refused and W4210 has said so.

| attribute | ECMA default |
|---|---|
| `@lIns` | 91440 EMU (7.2 pt) |
| `@tIns` | 45720 EMU (3.6 pt) |
| `@rIns` | 91440 EMU (7.2 pt) |
| `@bIns` | 45720 EMU (3.6 pt) |

**Insets that outrun their box leave the text the middle between the two edges they state**, with no width or
no height there (measured, 2026-12-30, Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheet "Clip
edges"): in a box 5 pt high with the default insets the text begins 2.5 pt down, is centred there, or ends there.

**A text rectangle without a side still prints its text** (measured, 2026-12-30, Excel 16.0 build 20625, the same
script, sheets "No text width", "Uneven insets" and "Pie"). On the axis where the rectangle has no length its insets
always cross, so the text begins, is centred or ends in the middle between the two edges they state: at the rectangle
itself where the two are equal, and 10 pt right of it under a left inset of 20 pt and a right one of nought. A
rectangle that has no length along the lines divides none; under `vert` that length is its height. One that has
neither length is not a clip either; one that has the other still is (§7.4). A rectangle whose right side lies left
of its left one, or whose bottom lies above its top, is one without that side, at the `l` or the `t` it states, and it
turns with its shape about its own middle. A frame without a width is another matter: it prints no text at all (§10.1).

**`pie` takes its text rectangle as `l="il" t="it" r="ir" b="ib"`.** The standard's file states `t="ir"` and `r="it"`,
which is a rectangle turned inside out. Excel sets the text of fifteen pies within 0.35 pt of the other reading (the
same run, sheet "Pie"). It is the one preset of the table whose four sides are stated in another order, and the table
keeps the standard's words beside this reading of them.

**These four are the standard's own defaults and are not an open row.** A rig CONFIRMATION belongs in
`LAY/textbox-rich`'s README rather than in this table: the numbers are stated, and what a probe adds
is corroboration rather than a decision. `LAY/textbox-rich`'s `Custom Insets` frame states all four
away, so a reader that ignored the attributes and one that ignored the defaults give different
answers on it. **The corroboration exists now** and is what this paragraph anticipated rather than a
decision it defers to: observed on Excel 16.0.20326.20144, 2026-12-03
(the unpublished oracle-probe record FS-19-open-rows
§3.7), a frame whose `a:bodyPr` states no inset at all printed its text 7.22 pt from the frame's left
edge and 3.57 pt further down than the same frame with all four insets at zero, and a frame stating
91440/45720 explicitly printed at the same left inset as the frame stating nothing, and within
0.03 pt of it on the baseline. 7.2 pt and 3.6 pt, to the export's own quantum.

### 7.2 Wrapping, anchoring and alignment

- **`@wrap="square"`** (or absent): FS-03 §8.5 steps 1–3 over the inset width, through `Rendlio.Text`'s
  `LineBreaker` and `TextShaper`. No break class is derived here. Measured
  (2026-12-30, Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheet "Wrapping"): a line ends after a space or
  a hyphen and not after a slash; after a hyphen whatever follows it, after a dash and, other than in a cell, between
  two Chinese or Japanese characters as well, and not after U+2010 (measured 2026-12-31); a hyphen without room goes to
  the next line with its word, where a cell lets it stand over the edge (FS-03 §8.5); the spaces it ends with hang over
  the edge, count for nothing when the
  line is centred or set to the right, and carry no underline and no strike; and a word wider than the box is
  divided between two characters, whatever `@latinLnBrk` says.
- **`@wrap="none"`**: hard breaks only, and **no horizontal clip** — the run is drawn whole and
  overruns the body rect, which is what the attribute asks for. **No line is filled, so no space hangs over**: the
  spaces at the end of a line count for `@algn` and for `@anchorCtr`, and are underlined (measured, the same run,
  sheet "End spaces").
- **`@anchor`** `t` / `ctr` / `b` places the block vertically in the body rect; **`@anchorCtr`**
  centres it horizontally on the block's own extent rather than on the rect's.
- **Paragraph `a:pPr/@algn`** `l` / `ctr` / `r` are honoured. **`just` and `dist` are drawn left**,
  `approximated`, **W4209** — the same disposition FS-03 §8.2 gives them at M1, reached here for the
  same reason. Excel stretches the spaces of every line of a `just` paragraph but its last (the same run).
- **Line pitch** is the height that §7.6 gives the line, multiplied by `a:lnSpc`: `a:spcPct/@val` in
  thousandths of a percent (default 100 %), or `a:spcPts/@val` as an absolute in hundredths of a
  point. `a:spcBef` and `a:spcAft` add before and after the paragraph. **The percentage multiplies a
  per-line metric and not a paragraph-wide one** — measured, observed on Excel 16.0.20326.20144,
  2026-12-03 (the unpublished oracle-probe record FS-19-open-rows
  §3.9, §4.13). One paragraph at 150 % whose middle line alone carries a 24 pt run among 9 pt ones
  printed baseline gaps of 37.11 pt into that line and 23.40 pt out of it; a paragraph-wide base
  would have given the 24 pt gap, 43.92 pt, for both. **`a:spcPts` is exact**: `val="1800"` printed
  18.00 pt, to the hundredth. §7.6 states where in its band a line stands (~~OPEN-15~~).

### 7.3 Runs

- **What a run leaves out, its paragraph and its level give it.** In this order: the run's own `a:rPr`,
  the paragraph's `a:pPr/a:defRPr`, the level's `a:lvlNpPr/a:defRPr` in the body's `a:lstStyle`; and for
  the paragraph, its own `a:pPr` and then the level's. The level is `a:pPr/@lvl`, 0 where absent, and is
  `a:lvl1pPr`. Measured (2026-12-30, Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheet "List style"): size, bold, italic,
  colour, face, underline, alignment, margin and bullet, each inherited and each overridden.
  `a:defPPr` gives nothing. A paragraph below the first level whose margin nobody states is set in by
  457200 EMU a level. The reader does all of this, so nothing below reads a list style.
- **The face** is `a:latin/@typeface`, with `+mn-lt` and `+mj-lt` resolving to the theme's minor and
  major latin (`ThemeReader` already reads both), then `b`/`i` into a `FontKey` (FS-06 §1). **A run that
  names none is in the theme's minor face**, or in its major one where the shape's `a:fontRef/@idx` is
  `major` — also without an `xdr:style`, and whatever the workbook's `Normal` font is (measured, the
  same run, sheet "Faces"). The census counts 3832 theme-font references against 1228 explicit sizes, so
  this is the common path.
- **`@sz`** is hundredths of a point. **Absent takes 1100** (11 pt) — measured, and it is a constant
  rather than the workbook's `Normal` size. Observed on Excel 16.0.20326.20144, 2026-12-03
  (the unpublished oracle-probe record FS-19-open-rows
  §3.7, §3.8, §4.12; **OPEN-14** resolved): a run stating no `@sz` printed at the same size as a
  `sz="1100"` control on the same sheet, and printed at that size again on a workbook whose `Normal`
  font is 14 pt, where a `sz="1400"` control printed 3 pt larger. **The 1800 this line used to state
  is refuted**, not merely unconfirmed — it is 7 points out on every text frame that omits `@sz`.
- **Colour** follows a ladder: the run's own `a:solidFill`, else `xdr:style/a:fontRef`'s colour, else
  **`FF000000`** — measured (record §3.7, §4.11; **OPEN-13** resolved). A run with no fill under a
  frame with no `xdr:style` at all printed black over a navy fill, and the rungs above it were
  measured on the same sheet: a `fontRef` of `lt1` printed white, `dk1` black, `accent2` the theme's
  `#E97132` and a literal `srgbClr` its own value. A gradient or a pattern in its place, an outline of the letters and
  their effects are §7.7's.
- **`@u` and `@strike`** are FS-06 §8's geometry. **`@baseline`** draws the run at FS-06 §7's size, as far above the
  line as it states, or below it where it is negative: `30000` is 30 % of the run's size, not the half a cell's
  superscript takes. In Excel's PDF (31 December 2026) a run of 10 pt stands 3.00 pt higher at `30000` and 2.40 pt lower
  at `-25000`.
- **A run of nothing but spaces is text** (measured, the same run, sheet "End spaces"). XML calls such an `a:t`
  insignificant and Office writes no `xml:space` beside it, and it is the space between two words that have a run
  each.
- **`a:fld`** draws its cached `a:t` and is **never evaluated** (ADR-002: this engine computes no
  field). A field with no cached text draws nothing. **One is made anew:** a shape that is linked
  to a cell (`xdr:sp/@textlink`) shows that cell, in every workbook, calculated or not (2027-01-01); where the cell
  is a formula without a result, the shape keeps its copy (FS-11 §3.6). Its first
  paragraph has to begin with an `a:fld` of type `TxLink`; that field takes a number in the
  format of the cell, and a text, `TRUE` and an error as they are: the part of a format that is for texts, as in
  `"pre "@` or `;;;`, does nothing here, where a chart's title takes it (2 January 2027, some 120 shapes). Everything
  after the field stays. A cell that shows nothing gives a space, and so does a day before
  1900. The link is a cell, or a range or a name for one, whose first cell counts; the name of a sheet goes
  before that of the workbook, but for `[0]!Name`. A name can be a formula that gives cells (FS-01 §4.6), and so
  can the link itself: `OFFSET`, `INDEX`, `INDIRECT`, `CHOOSE`, `IF`, a part of a table. Any other link, a number,
  a calculation or two ranges, keeps the copy, and so does a name that is not there. A formula with something in it
  that is not read here keeps it too, and is reported (FS-11 §3.6). Read in Excel 16.0.20625 on 2026-12-31 over 65
  shapes (`REC/calculated-page`) and 60 more.
- **`a:br`** is a hard break. **`a:tab`** is drawn as U+0020, which is FS-06 OPEN-6's reading; Excel goes to
  the next tab stop, one every `@defTabSz` (72 pt where absent; the same run, sheet "Wrapping").
- **A pair of letters is kerned only where the run's `@kern` says so** (measured, the same run, sheet
  "Kerning"): a `@kern` above 0 kerns text of its size and larger, the size taken as it is drawn, `@fontScale`
  included; a run with none, or with 0, stands letter by letter at its advances. Letters are never joined into
  a ligature. A sign that kerns a cell's text (FS-06 §6.5) does nothing here. §21.1.2.3.9 has it that an absent
  `@kern` kerns every size; Excel does not.
- **Bullets.** `a:buChar` and `a:buAutoNum` are drawn in the font, the colour and the size of the paragraph's
  first run, at the paragraph's `@marL` and `@indent`, as Excel draws one that has no look of its own. One
  that has a font, a colour or a size of its own is drawn the same way: `approximated`, **W4209**. **It has them
  from its paragraph or from its level, each by itself** (measured, the same run, sheet "Lists"): a
  paragraph's own `buChar` is in the `a:buFont` of the level where the paragraph states none, so a "-" under
  Wingdings prints the sign that Wingdings has there; `a:buFontTx`, `a:buClrTx` and `a:buSzTx` take the text's
  again; and a number is never in the font of an `a:buFont`.
  `a:buNone` and an absent bullet draw nothing. **`a:buAutoNum` counts per level** (measured, the same run, sheets
  "Numbers" and "Lists"): a paragraph goes on where the last one of its level stopped if that one has the same
  scheme and the same `@startAt`, 1 where absent, and
  begins anew after another scheme, another start, a `buChar` or a paragraph without a bullet. An empty
  paragraph that carries the same number draws none, counts for nothing and interrupts nothing. What stands
  at a deeper level in between does not matter, and a paragraph ends every count deeper than its own. So
  §21.1.2.4.1's own example, levels 0, 1 and 0, prints 1, 1, 2.
- **A formula** (`a14:m`, OMML inside) is drawn as **one line of text** that says the same:
  `approximated`, **W4209**. A fraction is written with a slash, and what is more than one word or number
  stands in brackets; so does a fraction or a root beside a letter or a number, `2(1/2)` and not `21/2`.
  Two rows without a bar, and the rows of a matrix, stand one behind the other with `; ` between them.
  Exponents and indices are raised and lowered; one inside another stands behind a `^` or a `_`, and a
  root with a degree in an exponent is a power, `^(1/3)`. A root has its sign. An accent stands over its
  letter, and a bar over or under each letter of a word. The letters of Unicode's mathematical block are
  the ordinary ones. What Excel does not print is not there either: a phantom with `m:show` off, and the
  `&` that aligns the rows of an `m:eqArr`; a degree or a limit that says it is hidden and is there, Excel
  prints. **Left out**, and named in the report: a brace over or under a part, a frame, a strike, an arrow
  over a letter, an accent over more than one letter and a bar over more than one word. Excel sets it in
  two dimensions in Cambria Math, and what it prints is this formula, never the picture or the text of the
  `mc:Fallback` (measured on Excel 16.0.20625, 30 and 31 December 2026). A formula in a line stands in the
  line; an `m:oMathPara` that has the paragraph for itself stands in the middle, or where its `m:jc` says.

### 7.4 Autofit and overflow

| element / attribute | what happens | status |
|---|---|---|
| `a:normAutofit` | `@fontScale` and `@lnSpcReduction` are applied as stated — they are numbers in the file, not a re-measurement. A scaled size is rounded to a whole point, a half upwards, and is never below 1 — measured on six sizes under eight scales (2026-12-30, Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheet "Automatic fit") | `rendered` |
| `a:spAutoFit` | the **saved geometry is honoured** and the frame is not re-grown — measured | `rendered` |
| `a:noAutofit`, absent | nothing | `rendered` |
| `@vertOverflow` absent or `overflow` | no clip | `rendered` |
| `@vertOverflow="clip"` | the lines that do not fit are left out, and what still reaches above or below the text rectangle is cut there | `rendered`; `approximated` + **W4209** where the rectangle is turned by no quarter, and where lines do not fit that may be lower or narrower in the file's own font |
| `@vertOverflow="ellipsis"` | as `clip`; Excel puts "…" behind the last line it draws, and here there is none | `approximated` + **W4209** |
| `@horzOverflow="clip"` | the ends of the lines are cut at the text rectangle | as `@vertOverflow="clip"` |

**What a clip leaves** (measured, 2026-12-30, Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheets
"Clip lines", "Clip edges", "Clip turns", "Clip spacing" and "Clip ends"). Excel writes both attributes as `clip` on
every shape and text box it makes.

- **Whole lines, counted from the first.** A line fits if its letters end inside the body rect, 0.01 pt allowed; what
  a wide spacing adds below them needs no room, and `a:spcBef` and `a:spcAft` do. The first line that does not fit is
  left out with everything after it, and `@anchor` places what is left. So four lines in a box for two print the
  first two under `t`, `ctr` and `b` alike.
- **The first line is always drawn**, and cut.
- **What is left stands where its own block puts it.** The block ends behind the band of the last line that stays,
  and behind the `a:spcAft` of its paragraph, but no lower than the body rect does, and no higher than the letters of
  the first line. The `a:spcBef` of a paragraph that is left out does not count. So under `b` a line stands 12 pt
  above the bottom where its paragraph has 12 pt behind it and the box has room for them.
- **Under `@spcFirstLastPara` a line stays only if its whole band fits, and behind a paragraph its `a:spcAft` too.**
  The block is all of that, also where nothing is left out and where it is higher than the box.
- **An `ellipsis`** leaves the same lines as `clip`, and its block is not limited to the body rect. Excel also takes
  away the `a:spcBef` of the last paragraph it draws; here it stays, so its lines can stand that far off.
- **A line is left out only where it is sure that Excel leaves it out too.** Excel counts in the file's own font, and
  the lines here are as high as in that font whatever face is drawn (§7.6). It is not sure in two cases. A font that is
  neither there nor in a table is taken to be as high as Calibri, as in an Excel that does not have it, and an Excel
  that has it counts otherwise. And the face that is drawn may be wider and divide a paragraph into more lines: over an
  English text by 4.4 % for Aptos Narrow and by up to 5.9 % for Segoe UI Semibold, the widest of FS-06 §3's table, and
  by up to 24 % where FS-06 §1 falls back, for the italic of Perpetua. In a font of the first kind a line that does not
  fit is drawn, and the clip cuts it. In a wider face it is left out if the text would still have it a tenth narrower,
  or a fifth where a fallback is drawn, and else it is drawn as well. A body with a line that is drawn for this reason is
  `approximated`, with **W4209**; the report names the substitution as well.
- **The cut is at the text rectangle, the insets not taken off**: a rectangle's own box, and for a shape whose
  geometry states an `a:rect`, an ellipse among them, that one (§7.1).
- **Both axes are the lines' own.** Under `vert` the lines stand side by side, so `@vertOverflow` counts them over
  the width of the box and `@horzOverflow` cuts them at its bottom. The rectangle turns with the shape and with
  `a:bodyPr/@rot`, and an upright body's stands on the page. It is a `clipRect` at every quarter turn. At another
  angle the lines are left out all the same, and letters that reach over the edge are not cut: that is the
  `approximated` of the table.

The `a:spAutoFit` row is measured, not inferred: observed on Excel 16.0.20326.20144, 2026-12-03
(the unpublished oracle-probe record FS-19-open-rows
§3.17, §4.14; **OPEN-16** resolved). A text box Excel itself sized to five lines, then made half as
tall **outside Excel** with its `a:spAutoFit` left in place, printed at the height the file states
with three of its five lines gone. It did not re-grow.

### 7.5 Vertical and rotated text

- **`@vert="vert"` / `"vert270"`** turn the body ±90°, through the outline route below.
- **`@vert="wordArtVert"`** is FS-06 §9's upright stack, which this module calls rather than
  re-derives.
- **`@vert="eaVert"` / `"mongolianVert"` / `"wordArtVertRtl"`** are drawn **as `vert`**,
  `approximated`, **W4209** — each states a script-specific arrangement this engine does not
  implement, and the census observed none of them.
- **Between the curves of a warp** `vert`, `vert270` and the stacked ones stand as in Excel, and are not reported but for the
  underline of a stacked text; `eaVert` and `mongolianVert` are reported there too (§7.7).
- **`a:bodyPr/@rot` adds to the shape's rotation**; **`@upright="1"` cancels it**, so an upright body
  in a turned shape is drawn level. "It" is both rotations: ECMA-376 Part 1 §21.1.2.1.1 keeps upright
  text upright "regardless of the transform applied to it and the accompanying shape transform", and
  its own example — `upright="1" rot="5400000"` — "appears as though no transform has been applied to
  it". Its box is the shape's as it stands on the page, with the four insets where they stand there: a shape
  lying across (§3's two bands) gives it the exchanged box, and a half turn does not move an inset to the
  other side. `@vert` still turns its lines (~~OPEN-42~~, measured).
- **A body turned by its own `@rot` turns with its box**, about the box's centre and out of the shape: its
  lines are as long as the box is wide, at a quarter turn as at 30° (~~OPEN-48~~, measured).
- **Under a text warp** the letters of a vertical text stand as §7.7 says.
- **The outline route.** A rotated body's text is emitted as **`fillPath` glyph outlines** via FS-06
  §13, exactly as FS-03 §8.6 step 5 does for a rotated cell — the IR carries no transform (FS-08
  §3.2), so this is the only route the frozen IR allows. This module counts those runs with its own
  per-sheet code, **W4208**, which mirrors FS-03's **W3017** rather than sharing it: the two are
  different populations and a reader must be able to tell a turned *cell* from a turned *shape*.
  **A page is given the letters that it shows and no others**: an outline is a thousand times as long as the letter in the
  file, and a line that does not wrap runs on beyond the page for as long as its text is. A workbook of 4 KB with twenty runs
  of 32,766 letters in one line was a page of 295 MB, of which 21 letters were to be seen; it is 20 KB (2027-01-02). The body
  is measured once, when the frame is planned, and that says which pages have it and how many runs W4208 counts; whether a
  page shows a letter is asked with a box that every letter of its run fits in, so a letter at the edge is there whole and the page's
  clip cuts it.
- **Slanted letters of a face without an italic** lean in an outline as well, each about its own origin (FS-06 §14.2): in a
  turned body, and where letters have a look or a warp (§7.7). The lean is 0.34 of the height, Excel's own, where the face is
  the file's, or one that has letters which the file's lacks; it is FS-06 §14.2's 12° where the face stands for another family,
  which has an italic in Excel. Measured on 2027-01-01 (Excel 16.0 build 20625): Impact, Arial Black, Wingdings, and Chinese,
  Japanese, Korean and Thai letters under Arial lean by 0.34, level, turned and bent; Segoe UI leans by its italic, which is
  12°. Letters that are written as text lean by 12° (FS-06 OPEN-21), and the shadow that a shape throws of them with them. A
  bold that the face lacks is not made in an outline.
- **Text is never mirrored by a flip** — measured, and the general form of it. Observed on Excel
  16.0.20326.20144, 2026-12-03
  (the unpublished oracle-probe record FS-19-open-rows
  §3.10, §4.3; **OPEN-3** resolved): every text matrix measured across `flipH`, `flipV`,
  `flipH` + `rot`, and no flip at all has determinant **+1**, so not one of them is a reflection. A
  `@flipH` shape draws its text at the identity — unmirrored and unmoved.
- **A `@flipV` shape is NOT the same case**, and this is the half the sentence above would be read as
  covering. Measured on the same run: a `flipV` frame's text prints under `[-1 0 0 -1]`, a **180°
  rotation**. The body is turned over rather than mirrored, which is consistent with "never
  mirrored" and is not what "unmirrored" alone would predict.

### 7.6 What is implemented

RE-1162 phase 5 implements §7.1–§7.5 in `Rendlio.Layout`. `ShapeTextLayout` lays a body out and puts it
on the sheet; `ShapeTextRules` holds every decision read off the markup alone. `ShapeFramePainter` calls both for every shape whose body draws — a top-level
`xdr:sp` and a group member at any depth — after that shape's fill and line, so a body sits on top
of its own outline.

- **The body rect** is §7.1's: the preset's or the `custGeom`'s `a:rect`, evaluated in the shape's own
  box with the adjust values its outline used — or the box, §20.1.9.22's default — inset by the four
  `a:bodyPr` insets, each taking §21.1.2.1.1's default where the body states none. Where the insets leave a body no width
  every break unit takes a line of its own (FS-03 §8.5 step 2's single-unit rule); where the text rectangle has none, no
  line is divided (§7.1). A group member's box is the one §9.1's mapping
  gives it, and its insets and run sizes are the lengths the markup states — neither scales with the
  group's child space (**OPEN-49**).
- **Lines** are FS-03 §8.5 steps 1–3 over the body, through `CellLines` — the assembly's one greedy
  fill, which a cell and a shape share — and `Rendlio.Text`'s `LineBreaker` and `TextShaper`, over the inset
  width less `@marL` and `@marR`, with the first line's own start already on it; an absent `@marL` and an absent `@indent`
  are both zero (**OPEN-51**), and so is an absent `@marR`, which §21.1.2.2.7 states and adds to the
  right inset (**OPEN-53**). `@wrap="none"` divides at hard breaks only. An `a:br`, and a line feed inside an
  `a:t`, which ends a line as it does in a cell, are divided at before the fill, because both say how high the lines
  beside them are (§7.6, **OPEN-50**). A tab reaches FS-06 §6.1's filter as a
  cell's does and is drawn as U+0020 (FS-06 OPEN-6).
- **Runs** become FS-06 `StyledRun`s. The face is `a:latin/@typeface` — `+mn-lt` and `+mj-lt`
  already resolved by the reader — or, for a run that names none, the theme's face the reader put on the
  body; a scheme slot the reader keeps raw, and a theme that declares no face, take the workbook's
  `Normal` family (**OPEN-41**). The size is
  `@sz` over 100, 11 pt where absent (OPEN-14), times `@fontScale`. The colour is §7.3's ladder
  (OPEN-13), on which a placeholder colour is not a rung; a run stating `a:noFill` puts down no ink —
  neither its text nor its rules — and keeps its place in the line (**OPEN-52**). `@baseline`
  selects FS-06 §7's reduced size and states the shift itself (§7.3). `@u` and `@strike` go to FS-06 §8's `TextDecorator`,
  once per body, with DrawingML's vocabulary mapped onto §8's table by **OPEN-45**. `a:fld` draws its
  cached text, or that of its cell (§7.3).
- **A line is as high as the fonts that the file names on it**, whatever faces are drawn for them. It reaches as far
  above its baseline as the run that reaches furthest above, and as far below as the one that reaches furthest below, and
  that may be another run: each counts in its own font and at its own size, a run of blanks too, and a raised one as if it
  were not raised. What ends the line counts as well, the `a:br` or, on a paragraph's last line, the `a:endParaRPr` that the
  file states: in its own font, and at the size of the line's last run whatever size it states. A line feed inside an `a:t`
  counts on the line it ends as a letter of its run does. A paragraph without an `a:endParaRPr` adds nothing, and a bullet
  does not count. A font reaches, in parts of its size:

  | font | above the baseline | below it |
  |---|---|---|
  | most fonts, and as in a cell (FS-03 §2.1) | `usWinAscent` and the external leading GDI derives | `usWinDescent` |
  | one that sets bit 7 of `OS/2.fsSelection`, Aptos and Cambria Math among them | `sTypoAscender` and `sTypoLineGap` | `sTypoDescender` |
  | an East Asian one, bits 17 to 20 of `ulCodePageRange1` | its ascent, and 0.15 times ascent and descent together | its descent, and as much |
  | a name that Windows does not know | as Calibri, 0.952 | as Calibri, 0.269 |

  The numbers come from the font's own file where a text is drawn in it, for an end and an empty line behind that text
  too, and else by its name from the table of FS-03 §2.1 or `ShapeLines`' own. Office has a font of its choice for a few
  names of other systems, Arial for Helvetica and Geneva. Measured (2026-12-31, Excel 16.0 build 20625,
  `tools/oracle-probe/fs19-shapes.py`, book "faces") on 133 names of fonts at 24 pt, the fonts of FS-03 §2.1's table in
  every style at 11 pt as well, and on 98 bodies with other fonts in a line or at its end, under spacings too, and on 53
  with a line that holds no letter: every baseline within 0.2 pt, with the faces that are bundled here and with the
  system's, but for what follows. Five things are known to differ. `ShapeLines` has the numbers of the regular style, and
  the bold and the italic of Ebrima, Goudy Old Style, Calisto MT and Bell MT have others, by up to 0.07 em. A run of East
  Asian letters is as high as its `a:ea` font in Excel, and as its `a:latin` font here. A letter that the named font does
  not have counts in Excel in the font that is taken for it, and here in the named one: a line of Arial at 24 pt with a
  check mark (U+2713) in it is 31.9 pt high there and 27.6 pt here (2026-12-31, the same build). An `a:fld` without a text
  makes a line that holds a text as high as its own size in Excel, and adds nothing to it here. And a run that states a
  `@baseline` of 30 % stands 30 % of its size higher in Excel, and 33 % here (FS-06 §7).
- **Each line has a band of its own.** With `h` the
  line's height, `d` what it reaches below its baseline and `H` the band's height — `h` times `a:spcPct` less
  `@lnSpcReduction`, or `a:spcPts` as stated — and `c = max(0, d − ¼ h)`, **the baseline lies below the band's top by**

  | | |
  |---|---|
  | `H ≤ h` | `max(H − d, ¾ H − c)` |
  | `H > h` and `H − d ≤ ¾ H` | `H − d` |
  | `H > h` otherwise | `¾ H − c` |

  and the next band begins `H` below. So the line gap of the font lies above its
  letters, a tight line loses its room above the baseline, and a wide one stands three quarters down its
  band. `c` is nought for most faces, and there the second row is never reached; the letters of Courier New,
  Segoe Print and Segoe Script reach further down than a quarter of the line, and stand higher by the rest.
  Measured (2026-12-30, Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheets "Spacing", "Fixed
  spacing" and "Deep faces") on 68 bodies in Arial, Calibri and Segoe UI, with lines of mixed sizes among them, and
  on seven faces at thirty spacings, 60 % to 200 % and 8 to 60 pt: every baseline within 0.2 pt, with the faces that are
  bundled here and with the system's.
- **The block ends with the letters of its last line** when `@anchor` places it in the middle or at the
  bottom: what a wide spacing adds below them is not counted (the same run). A block that has lost lines, and one
  under `@spcFirstLastPara`, end as §7.4 states.
- **A line holding no text** takes the size the markup states for text inserted there: its paragraph's
  `a:endParaRPr` for the paragraph's last line, the `a:br` or the line feed that ends it for any other; and behind a line
  feed the size of the run that stands in (**OPEN-50**).
  §21.1.2.1.3 applies `@lnSpcReduction` "by subtracting it from the original line spacing value" and says
  it "applies only to paragraphs with percentage line spacing", so 150 % under a 20 % reduction is 130 %
  and a pitch in points keeps its points. `a:spcBef` and `a:spcAft` are added as stated in points, and as
  a percentage of the height the adjacent line has at 100 %; `@lnSpcReduction` takes nothing off either,
  as they are not line spacing. The body's first `a:spcBef` and last `a:spcAft` are added only where
  `@spcFirstLastPara` is true, which §21.1.2.1.1 makes false where omitted. All of it measured on the
  same run (~~OPEN-44~~, **OPEN-53**).
- **Placement.** `@algn` `l`/`ctr`/`r` place a line on FS-03 §8.2's three edges and `just`/`dist`
  on the left; every line starts at `@marL` and the first at `@marL + @indent`, and every line ends
  `@marR` inside the body rect's right edge. A bullet is shaped in
  its paragraph's first run's font at `@marL + @indent` on the first line's baseline, and the first
  line's text starts after it but never left of `@marL` (**OPEN-46**, which also states the numbering).
  An autonumber's letters run past the alphabet by §21.1.2.4.1's own rule — 27 is `aa`, 53 `aaa`. `@anchor` places the whole block, spacing included, by FS-03 §8.3's
  arithmetic, so a block taller than the rect overruns it in the direction the anchor gives (§7.4's
  default overflow), and `@anchorCtr` centres the block's own horizontal extent.
- **Orientation.** A frame chain's flips and rotations reduce to one turn and one mirror, and the text
  takes the turn and drops the mirror — §7.5's "never mirrored", which reproduces record §3.10's three
  matrices (`flipH` the identity, `flipV` 180°, `flipH` with 90° a quarter turn); a chain the rig did
  not measure is **OPEN-43**. The net turn adds `a:bodyPr/@rot` and `@vert`'s quarter turns, with
  `@upright` cancelling the chain's turn and `a:bodyPr/@rot` together, as §7.5 states, and leaving
  `@vert`'s. The block is laid out level in the body rect — its sides exchanged under a `@vert` that turns
  the lines by a quarter — and mapped as one: the body rect's centre lands where the shape's transform puts
  it, an upright body's where it stands on the page, and the glyphs turn about that point by the net angle.
- **Emission.** At a net turn of zero the map is a translation, so the body is `text` ops, scaled
  onto each page by `PageContent.Place` — the method that scales cell text, so there is one scaling
  rule and not two. Any other turn is §7.5's outline route: `TurnedText` over FS-06 §13, on each page one
  `fillPath` per run that the page shows and a decoration's rules as `fillPath`s, counted per frame and raised as
  **W4208** once per sheet carrying the sheet's count — decided from the frames, so a turned body a
  page break cuts is counted once.
- **Clip.** The lines are counted while they are placed, before `@anchor`; a line that is left out is not
  shaped, and its bullet neither. Nor is a paragraph divided further than the first line that does not fit, so a
  text costs what its box shows of it however long it is, and the report says nothing of the lines behind that
  one. In a face that may be wider than the file's, the paragraph is divided a second time at a width a tenth
  larger, a quarter larger for a fallback, which says how many lines Excel has at least. §7.4's `clipRect` is
  the text rectangle as it stands on the page, given at every quarter turn, and it binds only the axes the body
  names, the page region's clip keeping the others.
- **`wordArtVert`** is FS-06 §9's stack, shaped once for the body in the style of its first run that
  carries characters and placed by `@anchor`, the `@algn` of the first paragraph that carries
  characters and `@anchorCtr`; always `approximated`, because Excel begins another stack where the body ends
  (**OPEN-47**).
  `eaVert`, `mongolianVert` and `wordArtVertRtl` turn as `vert`.
- **WordArt** is §7.7's. While a body is laid out, a colour stands for each look a run has, so that the shaper keeps the
  letters of two looks apart and every op says whose it is; `ShapeTextLetters` then makes outlines of those that have one.
- **Reported, not drawn.** What §7.7 names at its end, and a run's other paints and typography, which are drawn as if they
  were absent (**OPEN-52**): a picture as its fill, `a:highlight`, an underline's own `a:uLn` or `a:uFill`, `a:hlinkClick`,
  `@cap` `small` or `all`, `@spc`, `@normalizeH` and `a:rtl`. So are the layouts §7.2 does
  not name (**OPEN-53**): `@numCol` above 1, `@compatLnSpc`, a paragraph's `@fontAlgn` of `t`, `ctr`
  or `b`, its `@rtl`, and an `@eaLnBrk` of 0 or an `@hangingPunct` of 1. Each is read off the markup
  alone; the two rows say which other attributes are read for nothing, and why.

**What the report says.** One `F-LAY-textbox` per frame whose subtree holds a body that draws (§11),
at the worst grade its bodies earn and with the sentence of the first rule, in a fixed order, that
any of them fired — §11's convention for the frame's own occurrence. `rendered`
unless one does; `approximated` for a look of WordArt that is not drawn (§7.7), a layout OPEN-53 lists, `just`/`dist`, a
bullet with a font, a colour or a size of its own, an autonumber this module does not write, `ellipsis`, the clip of a
body turned by no quarter, lines that do not fit where nobody can count them, a line that ends between two
syllables of Korean (OPEN-53), the three script-specific
verticals, a stacked body, an underline or strike style FS-06 §8 has no
row for, a run paint or typography OPEN-52 lists, and a run colour carrying a transform FS-01 §6.7.2
gives no formula for. **W4209** names the shape — the
member, inside a group — once per shape and rule; the dropped colour transform
carries no code, as §4's solid row carries none. A body that draws nothing — no
paragraph, only `a:br`s, only empty runs and fields — records nothing beyond its frame's own
occurrence. A hidden frame's body is `skipped` and an `@fPrintsWithSheet="0"` frame's is `rendered`,
each with its frame's own sentence; a body the walk never reaches, because the group or member that
holds it is not drawn, takes the group's `unsupported` where the frame's own group is not drawn (§9.1) and
`skipped` where only a member is not. FS-06's own entries for a body — its
resolutions, its missing glyphs, W5005 — are written by the shaping once per body, the unit FS-06 §6
calls a cell.

### 7.7 WordArt: the looks of letters, and text warps

A run can have a gradient or a pattern in the place of its colour, an outline and effects, and `a:bodyPr/a:prstTxWarp`
(ECMA-376 Part 1 §20.1.9.19) bends the letters of a body. The standard has the curves and no word of how letters stand on them.
Everything here is read off Excel's own export (2027-01-01, 16.0 build 20625, `tools/oracle-probe/fs19-wordart.py`):
`LAY/wordart`, whose Excel pages lie beside the workbook, and which a test holds ours against.

**Letters with a look.**

| what a run states | what is drawn |
|---|---|
| `a:gradFill` | §4's gradient over its letters, from one end of its line to the other and as high as the line; under a warp over all that the letters of the body cover. It turns with the letters whatever `@rotWithShape` says |
| `a:pattFill` | §4.1's pattern |
| `a:grpFill` | no fill, whatever the group has: an outline stays |
| a list's mark | the look of the first run behind it, as it has its font and its colour (§7.3). A gradient begins at the mark |
| `a:ln` | §5's line around every letter, over the fill. A gradient of it turns with the letters, too, whatever `@rotWithShape` says (2027-01-01) |
| `a:effectLst` | §6's effects, of all letters of the run on one line together. They turn and are mirrored with the letters whatever `@rotWithShape` says. An inner shadow is one of the letters with their outline, and lies on both |

**The effects of a level line are smaller than they are stated.** Distance, blur and radius are multiplied by the height of the
line above its baseline, in inches, to the power 0.7: by a half at 30 pt of Arial. Those of an inner shadow are multiplied
by 0.68 of the square of that. A reflection is mirrored about the baseline and fades along the height above it, and for
every 4 pt of `@dist` it moves by as much as the line reaches below its baseline. Under a warp every effect is as large as stated.
Measured on four effects at five sizes (sheet "Sizes").

**Two kinds of warp.** The forty names of `ST_TextShapeType` that are a warp are in `spec/drawing/text-warps.json`, transcribed
from the attachment of §2.1 (ADR-021) and evaluated as a shape's outline is, over the text rectangle of §7.1, with the adjust
values of the warp's own `a:avLst`. The angles of its eight round ones are the parameter of the ellipse, which stands about the middle
of the rectangle, and not angles on the page. `textNoShape` is no warp.

**Between two curves** stand the letters of thirty-six of them. The insets, `@anchor` and the size of the letters have no part in it.

- The box of the ink of the whole text is laid between the two curves of the pair, from the beginning of both to their end. A place
  is as far along the one curve as along the other, by their lengths; the sides of a letter become curves.
- Blanks at the ends of a line count with its letters. A line without letters is as high as its font, at the place its `@algn`
  gives it.
- `@wrap="square"` divides the text first, at the width it has without a warp: at the height of its box where it is vertical. Where a
  word is cut behind its first letter, the whole room of that line counts with the letter.
- Where a warp has two or three pairs, the lines are dealt to them in their order, each pair taking its share of what is left, rounded up.
  Every pair then has the height of the highest share, and all lines are as much wider or narrower as the share with the least room
  asks for; what room is left lies where the `@algn` of the first line of the share says. Each share stands by its own ink, whatever
  margins it has.
- A vertical text is laid out level, `vert270` upside down; a stacked one lies on its side. `eaVert` and `mongolianVert` are laid
  out as `vert` and reported as §7.5 has it: Excel lays Chinese and Japanese letters on their side there, and the lines of
  `mongolianVert` in the opposite order.

**The columns of a stacked text** (`wordArtVert`, and `wordArtVertRtl`, whose columns go to the left) between two curves. Measured in
Arial, Calibri and Times New Roman at 16 and 32 pt, some two hundred texts (2027-01-01):

- Every paragraph and every hard break begins a column, and one that is longer than the height of the box less the insets and the
  margins is divided there, as a line is at the width. `@algn`, `@marL`, `@marR` and `@indent` place its letters as they do those of a
  line; the mark of a list stands above them.
- With `r` for what Windows says that the font reaches above and below its baseline, a letter takes 1.155 `r`, and its
  baseline lies 0.155 `r` and the font's ascent below the top of that. A column is 1.165 `r` of its largest font wide, and its
  letters stand in the middle. A raised or a lowered run has two thirds of its size there, and its `@baseline` moves it to the
  right or to the left.
- What a line spacing adds to a column stands to the right of its letters. Of what it takes away a quarter goes to their
  left. The spaces before and after a paragraph count for nothing.
- Blanks at the ends of a column count across the columns, and not along them. A column without a letter counts as wide as it is.
- With `@vertOverflow` `clip` or `ellipsis` the columns that do not stand in the box whole are left out, but for the first.
- Where a warp has two or three pairs, a share is as large a part of a long curve as of a short one and stands in the middle of it, and
  one that is thinner than the others lies at the one or the other edge of its room, as it is aligned.

In some frames Excel sets the letters closer, 1.07 times their size apart instead of 1.29 in Arial. The same file gives the same page each
time, and the same text in another place of it the usual one: it goes by what was printed before, and is not followed.

**Along a curve** stand those of `textArchUp`, `textArchDown`, `textCircle` and `textButton`. A letter is not bent: it is
turned as the curve is where its middle stands.

- The curve runs through a line at 0.352 of its height from the bottom. Under `textArchUp` and `textCircle` it is the last line that
  stands on it, under `textArchDown` the first, and the others stand beside it. `textButton` has three curves, for the lines above,
  in the middle and below.
- A line that is longer than its curve makes all letters of the body smaller, never larger. Its margins and its indent count with
  it, and `@algn` places it along the curve.
- No line is divided but at a hard break, and no paragraph has a bullet.

**In both** nothing is cut at the text rectangle, and a body with `@upright="1"` is not turned with its shape and is mirrored with it.

**Excel stops short on some curves.** It walks a curve in fifty steps and loses the last one on some, 76 of the 696 read, so that
its letters there end a fiftieth before the end. Which curves these are was not found, and ours reach the end of every one.

**What is not drawn** is reported `approximated` with **W4209**, and the text keeps its other looks: the `a:scene3d` and the
`a:sp3d` of the text itself; a warp along a curve under a vertical text, one the standard does not have and one whose curves
cannot be evaluated or have no length, for which the text stands level; a blur, a fill overlay, a preset shadow and an
`a:effectDag` of a run; and the underline of a stacked text between two curves, which Excel draws along the column and ours under each
letter.

**How many letters have a look.** A text of more than 5,000 letters has none at all: it stands level in its plain colour, and the shadow
and the reflection of its shape leave it out. So is one that brings the letters of the workbook to more than 100,000 looks on all
pages together. A letter has one for its fill, its outline, each of its effects, the shadow or reflection of its shape and its warp, and ten
for a gradient. They count once for every page that draws the letter, in the rows and columns that the pages repeat as well, because each
of these pages has it whole: one that shows some of it or of its line, whose pointed corners stand out by five widths, or that a
shadow without a blur moves it to, which is the letter once more. Each letter of a line counts for itself. One that is larger than ten
inches counts as often again as the root of its size says, since its curves are cut finer. So 277 titles of thirty letters with a gradient, an outline and a shadow are drawn, or one in a row that 277
pages repeat. They are counted twice: as if each letter stood on one page before an outline is made, and with their pages before one is
painted. **W4209** says what is left out, and a vertical text among them is reported as §7.5 has it.

**How many dashes around letters are painted.** A dashed line around letters is a `strokePath` with its dashes, however many they are. But
one with a gradient or a pattern, and one that an effect of the letters or of their shape shows, is painted or cut as the outlines of
its dashes. These count with the corners and dashes of compound lines (§5), and where the frame cuts a text whose shape throws a
shadow without a blur, on every page that has it. Beyond the limit the line is drawn without its dashes.

**How it is drawn.** `ShapeTextLetters` makes outlines of the letters (FS-06 §13) and bends or places them, and
`ShapeFramePainter.Letters` paints them with the fills, the lines and the effects a shape has; a gradient of letters is
`approximated` with **W4202** as a shape's is. The text itself is there as well, with an opacity of nought, where it would stand
without a warp: so it can be found and copied, and Excel's PDF has it so too. A turned or a stacked text has outlines alone
(§7.5, **W4208**).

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
212 against 212 — so this mapping is never skipped. The order was measured on
pictures, over a group's flips and quarter turns composed with a member's, and on a group inside a
group (2026-12-29, Excel 16.0 build 20625): flip, then turn, about the box's own centre, the innermost
first.

**A turned member is stretched by the box it is kept by.** `a:ext` is the unturned box always, so a
member in §3's two bands of angles is mapped as the box its quarter turn makes and the result is
exchanged back: a group stretched to twice its child space's width makes a member turned by 90° twice
as *high* in its own box. Measured on the same run, on pictures, shapes and nested groups; at 30° the
member's unturned box is stretched as it stands.

**Along a `chExt` side of zero the members keep their own size**, one EMU for one: that is how a group of
level lines is stored, and Excel prints it (2026-12-30, Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheets "Flat" and
"Groups"; `ext` zero, `chExt` zero, and both). A mapping whose scale is not a finite number draws
nothing, and the frame records `skipped` with **W4211**.

**A mapping that takes a member farther than 10³⁰ pt is no mapping either**, and has the same outcome. The
farthest a file can state a place is 7.3 × 10¹⁴ pt; five groups inside each other, each with a child space one
unit wide, made 10⁹⁴ of it, a number of 95 digits in the PDF. The points of a preset or custom geometry are
held to the same bound (§2.3 rule 7's refusal for a result that is not finite).

**A group that does not state both `a:chOff` and `a:chExt` has no mapping at all, and none is
invented for it.** Both are `minOccurs="0"` in `CT_GroupTransform2D`, so a conformant producer can
write a group carrying neither, or carrying one of the two, and the mapping above needs both; the
census counted one `a:chOff` per `xdr:grpSp`, so nothing in either corpus has reached it. That
mapping is what carries a member's **EMU** coordinates onto a group box this engine has already
resolved to **points**, so there is no identity to fall back on: reading the group's own box as its
child space spends every member's `a:off` as though EMU were points, which is a factor of 12700 and
puts the ink off the page. Until the case is
measured the group and its members are **not drawn**, the frame records `unsupported` with **W4211**,
and **OPEN-37** is the row. `unsupported` and not `skipped`: this is a group that shows something nobody
has measured where, which is a fidelity gap (FS-09 §3) and reaches exit 2 like one.

`a:grpFill` on a member inherits the **nearest enclosing group's** fill (§4), resolved by §4's table.
A `a:grpFill` with no enclosing group is no fill.

**A group's gradient or picture is laid once, over the whole group.** Read on 2026-12-31 (Excel 16.0 build 20625, sixteen
groups of `tools/oracle-probe/fs19-looks.py`'s kind, and sheet "Shared" of `LAY/shape-fills`): it spans the bounds of the outlines
of **all** members that are not hidden, whatever fill each has — a picture, a connector, a text box and the members of a
nested group count, and so does what reaches out of the group's box, but no width of a line. It turns with the group;
under `rotWithShape="0"` it stands upright over the bounds of the members as they are placed. A drawing whose groups hold so
many members one in another that this would take 50,000 looks has the fill over the group's box instead, and is
`approximated`.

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

### 9.3 What is implemented

RE-1162 phase 4a implements §9.1's mapping and §9.2's order in `ShapeFramePainter`: a group's
`a:chOff`/`a:chExt` become a child-space transform through `ShapeTransform.TryChildSpace`, each
member's `a:off`/`a:ext` is mapped through it into the group's own space, and the group's flip and
rotation are then composed on top — recursively, so a nested group's members map through both. A group
not stating both `a:chOff` and `a:chExt` records `unsupported` with the
same code and draws neither (OPEN-37); a member stating no `a:xfrm/a:off` and `a:ext` states no box in
child space, and is skipped with the same code rather than given one.

**A picture standing in a group is a picture** (RE-1857): FS-03 §14.1's arm draws it — its crop, its
mirrors and its turns, its outline and its effects (FS-03 §14.5), its SVG — over the box §9.1 maps it to, turned and mirrored by every
group around it, and between the members it was written between. Its occurrence is its own, drawn or
hidden: `F-IMG-picture` or `F-IMG-svg` under its own `objectId` at the group's cell, because it is a
picture whatever holds it; the group's grade speaks for shapes.

**A chart standing in a group is a chart** (RE-1875): FS-05 lays it out in the box §9.1 maps its
`xdr:xfrm` to, and it is painted between the members it was written between. **It is never turned and never
mirrored**, by a group or by its own `xdr:xfrm`: Excel keeps the box's width and height and moves its
centre with the group. Measured (2026-12-30, Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, the sheets of `charts` and
`morecharts`) at 30°, 45°, 60°, 90°, 120°, 180° and 270°, under both mirrors, stretched, shrunk, and in a
mirrored group inside a group. Its occurrences are its own, under its own `objectId` at the group's cell,
and FS-05 §12's sentence stands for one nobody drew, as it does for an anchored chart. A chart of the
newer kinds (FS-05 §1) is never drawn, so that sentence is all the report says of it.

**An embedded object standing in a group is that object** (FS-01 §4.13): FS-03 §14.3 draws its fill, its
picture and its line in the box that §9.1 gives its stand-in, between the members the stand-in was
written between, and the occurrence is the object's own. Excel lets no group with an object in it be
turned.

**A diagram standing in a group is a diagram** (§9.4), and like a chart it is neither turned nor mirrored
by the group. **A diagram without a finished drawing, a slicer and ink inside a group are
not drawn**: the member records `unsupported` under the group's id with its own `objectId`, beside a W4211 that
says so.

**A member that is a shape, a connector or a group earns no registry row of its own** (§11): a group is one `F-LAY-group-shape` occurrence
however many members it holds, and a deviation inside a member is counted against it (the scope
table's "no row of their own"). **A member that is not drawn at all names itself; a deviation inside
a member that is drawn does not.** Three things are in the first class, because each has its own
`objectId` and each is a thing the report would otherwise not name: a **hidden member**, which
records `skipped`; a **member with no box in child space**, which records `skipped` beside its
W4211; and a **nested group**, which records its own `F-LAY-group-shape` graded by its own subtree.
All three record under the **frame's** id — the id is the frame's kind and the member is part of that
frame — so what the member brings is the `objectId` and not a second id. `LAY/group-shapes` carries
the hidden member and the nested group.

Everything else a member brings is the frame's. A name that is no preset inside a group is **one**
`F-LAY-shape-geometry-other` for the frame however many of its members reach §2.1's second arm, with
**one** W4201 naming the first of them, and the frame's own occurrence is `unsupported`; a pattern
blend, a reduced line or an effect inside a member is the frame's grade and the frame's single row of
whichever code the Warning-codes section marks *per frame*. The alternative — a row per member — makes
"one occurrence per frame per id" false of exactly the frames §9.1 exists for, and there is no
authored object for the extra rows to be about: a member is not anchored, and §11's `ref` is the
anchor's from-cell, so two rows for one frame differ in their `objectId` and in nothing else a reader
could act on.

### 9.4 A SmartArt diagram

A SmartArt frame names four parts, the data, the layout, the colours and the style, and none of them says where
a shape stands. Excel lays the diagram out from them and writes the result beside them as a fifth part, a
`dsp:drawing` of ordinary shapes. **That finished drawing is what this module draws.** The data part names it:
`dgm:extLst/a:ext/dsp:dataModelExt/@relId` is a relationship of the *drawing* part that holds the frame. Its
shapes are §2–§7's in every respect. What Excel makes of it was measured on 2026-12-31, Excel 16.0 build 20625,
`tools/oracle-probe/fs19-diagrams.py`:

| | |
|---|---|
| **the size** | Excel lays the diagram out anew for the size its frame prints at. The drawing in the file is the layout for the size the frame has on the screen, 1 to 5 % smaller or larger |
| **the scale** | both sides by one factor, frame by shapes, taken from the side the shapes fill: a row of boxes as wide as its frame follows the width, and what stands free above and below stays free. The shapes stay in the middle |
| **`dsp:txXfrm`** | the box of a shape's text, in the drawing's coordinates and with a turn of its own that is added to the shape's. This is how a text stays upright in a turned shape |
| **a line between two shapes** | a freeform whose path is written in EMU (§2.3 rule 3); it is scaled with the shapes |
| **`dgm:bg`, `dgm:whole`** | the background fills the frame, under the shapes. The outline of the whole is drawn round the frame *last*, over them |
| **a turn or a mirror** | of the frame's own `xdr:xfrm`: ignored. Of a group round it: the frame's middle moves with the group, and the diagram stays upright and as it reads |

**The drawing does not state the size it was made for.** 162 of the 176 layouts that Excel offers put the shapes
in the middle of the frame, so what is free before them is free behind them: left edge plus right edge is the
width, top edge plus bottom edge the height. Where both sides of the printed frame are 0.94 to 1.08 times those,
the drawing was made for this frame and is scaled to it. Otherwise it was made for another size, by a program
that did not lay it out again, or it is one of the fourteen whose shapes stand to one side. Then it is drawn as
it stands, one to one from the corner of the frame.

**Every diagram is `approximated`**, because Excel's own layout for the printed size is not computed: a text can be
a point or two larger or smaller there and break elsewhere, and where the two sides of a frame print at different
scales Excel follows both and this module one. A drawing that is not scaled and reaches out of its frame by more
than 15 % says that instead, and one with a picture in a shape, on a sheet in black and white, which pictures Excel
leaves white there (FS-03 §5.5). What a member's own markup adds, an outline that is not drawn, an effect, is counted
against the diagram's one occurrence, as in a group (§9.3).

**Without a finished drawing nothing is drawn** and FS-03 §14 reports the frame `unsupported`: the data name none,
the package does not hold it, or it has no shape. A drawing part that is no well-formed XML costs that diagram alone
(W1005).

## 10. Page assembly

### 10.1 Which pages a frame is drawn on

A shape, a connector or a group is drawn on **every page whose body slice its ink reaches** — the slice's
own rows and columns — **plus, where it reaches a repeated title band, on every page that repeats that
band** (FS-03 §6.1; measured, see the table below). Its ink is its outlines with half the width of their
lines, its text and its members, so a line on a page break is on both pages, half on each, and so is a
turned corner or a text that runs out of the frame (measured, 2026-12-30, Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheets
"Break", "Area" and "Ink over a break"). For a picture and an anchored chart it is the `frameRect`. On
each such page:

```
page = origin + (sheet − sliceOrigin) × scale
```

with `PagePlacement`'s origin and scale factor, and the result is then clipped to the page's content
block. Layer 7 sits **inside** FS-03 §12's body clip, so a frame never draws into a margin.

**A page has the texts whose letters reach it, and no others.** A shape with its text at the top that a break cuts below
it has the text on the first page alone, whether the shape stands by itself, in a group or in a diagram, and whether it is
filled or not. A text that itself runs over the break is on both: the first page has its lines down to the one that the
foot of the page cuts, the second all of them, those before the break behind the clip. Beside a page and above it a text is
near enough to be written on it at half the height of its line, 0.57 to 0.61 of its size in the faces asked: at 28 pt of
Arial one that begins 16.8 pt to the right of the page is written and one at 17.5 pt is not, and on the right of a page it is a point
more than on the left. **A body that cuts its text at its frame** (`@horzOverflow="clip"`) has it only on the pages that the
frame itself reaches, however near the text begins, and whatever shadow or glow falls on the page (measured, 2027-01-01, Excel
16.0 build 20625, with five faces at eight sizes, and with frames that had a shadow, a glow, a line or effects of their letters, by
themselves and in a group; the sheets "Texts near a page", "Texts above a page" and "Frames near a page" of the same script). A turned text
is outlines (§7.5). In Excel it stands on every page its frame reaches (measured, 2026-12-31, Excel 16.0 build 20625, the same
script, sheets "Texts in a group", "Texts over a break" and "Texts over columns"); Rendlio gives each page those of its letters
that the page shows (§7.5). What is written behind the clip nobody sees, and there one more case is not Excel's: Excel writes a
text that is near enough also on a page that nothing of its shape reaches, and Rendlio, which has no part of the shape there,
does not.

**A frame without height or width has an outline.** That is how Excel stores a level or an upright line:
two corners in one row at one offset, or an `xdr:ext` side of zero. Its line is drawn, at its width and
with its ends, whatever its geometry. **The outline is the one of a square on the side that is left, pressed flat**:
an arrow or a star is the whole side, an `arc` half of it, a `bracePair` its two ends, a callout as far as its
tail reaches. Measured on every preset of §2.2's list, without a height and without a width (sheets "No height" and
"No width"): each begins and ends where Excel's does, but for half the width of the line. A freeform that Office drew
level states guides that divide by the height it does not have, and Excel draws it; so does this module, by §2.3 rule
7's quotient of nought. **Its text is laid out as in any other frame where it has no height**, in the text rectangle
that the guides give in the frame itself (sheet "Text"), **and prints nothing where the frame has no width**, whatever
the text rectangle has (§7.1). Its fill covers
nothing. A frame that is a point, and one that lies over
nothing but hidden rows or columns, prints nothing: `skipped` (the same run, sheets "Flat" and "Hidden";
~~OPEN-34~~); a member of a group that is a point prints nothing either. A picture or a chart without area is
`skipped` too.

**A frame cut by a page break is drawn clipped on each page it reaches.** The sheet records **W4212**
(info) once, carrying the count of frames in that position — the cadence decided from the *sheet's
frames* rather than from its pages, which is the rule FS-03 §8.9's W3013 paragraph already states for
a merged range and which this section takes for the same reason: a cardinality must not depend on how
many pages then drew the frame.

Three of this section's rules were provisional and all three are now **measured** — observed on Excel
16.0.20326.20144, 2026-12-03
(the unpublished oracle-probe record FS-19-open-rows
§3.14–§3.16 and §4.15–§4.17). Two of the three held; the first did not. The third row of the table is
newer, of 2026-12-30:

| case | what Excel does | code |
|---|---|---|
| a frame over a **repeated title band** | drawn once **in the body** on the page its rectangle belongs to, **and repeated on every subsequent page clipped to the band slice**. The band IS a place a frame repeats | **W4213** (info) |
| a frame hanging past an explicit `Print_Area` | drawn, **clipped to the page's content block**; a frame **wholly** outside the area is not emitted at all | **W4214** (info) |
| a text that overflows its shape past the last printed row or column of a sheet without a `Print_Area` | Excel prints more rows and columns, half a line of the text's own font beyond its letters (FS-03 OPEN-49); here it is **clipped** | **W4214** (info) |
| the clip at the page edge — the content block or the body rect | the **content block**; and a frame straddling a break is drawn on **both** pages, each time at full size and each time clipped to that page's own content block | — |

**The title-band reading is overturned, not refined, and the difference is visible ink.** The row this
table used to carry said "drawn in the body slice only; the band is not a place a frame repeats". A
frame spanning rows 1–6 of a sheet with `titlesRows` `$1:$3` printed on **all seven pages** of the
export — full size each time, under a clip of `50.4 54 417.6 63.6` pt on pages 2 through 7, which is
the three title rows and nothing else. A control frame in the body appeared on page 1 alone, so the
export did paginate. An implementation that drew the frame once would lose it from six pages out of
seven.

**W4213 therefore reports a different thing than it did.** The frame is not *omitted* from the band;
it is repeated there, clipped. What the code reports is that a single authored frame became several
pieces of ink whose cardinality depends on the pagination — which is a deviation a reader of the
report needs, and is the same shape as W4212's. **Its template no longer names the provisional rule
this section stopped stating**: RE-1384 rewrote it to say what is measured here instead — one
authored frame, one piece of ink per page it reaches — in a single commit across this document and
`Rendlio.Layout.ShapeWarnings`, because the Warning-codes table's message cell is pinned
byte-for-byte to `ShapeWarnings.Messages`. The code, its severity and its per-frame cadence are
unchanged, and RE-1162 phase 4a raises it in that wording (§10.3).

### 10.2 Two flags that keep a frame off the page

| markup | drawn? | status | why |
|---|---|---|---|
| `xdr:clientData/@fPrintsWithSheet="0"` | **no** | `rendered`, with a `detail` | the standard says the frame does not print, so not printing it is *faithful* — there is no deviation to record and no warning to raise (FS-00 §15 rule 2). The census counts 48 of them |
| `xdr:cNvPr/@hidden="1"` | **no** | `skipped` | FS-03 §14's existing disposition, unchanged: present but outside conversion semantics. The census counts 176 |

### 10.3 What is implemented

`Rendlio.Layout.DrawingLayer`, which RE-1163 wired for FS-03 §14's fourth bullet and RE-1162 phase
4a extended to this section's three measured rows.

- **The regions.** A page shows up to four windows onto the sheet — its body slice, §6.1's repeated
  row band, its column twin and their corner — each at the page's own scale and its own origin, and
  a frame is drawn once in each window its `frameRect` reaches. That is the title-band row above,
  implemented rather than deferred: the band **is** a place a frame repeats. A page repeating no band
  has one region and emits exactly what it emitted before this phase, which is what keeps every LAY
  golden of a sheet without titles byte-identical.
- **The clip is the region's block ∩ §5.4's printable body, and never the frame's own rectangle.**
  That is the third row's measured answer, and it is load-bearing rather than cosmetic: §3's rotation
  takes a shape's ink outside its box — FS-03 §14.1 measures the same thing from the picture side, a
  rotated frame's "axis-aligned bounding box may exceed `frameRect` on both axes" — so a clip at
  `frameRect` would slice the corners off every turned shape. The ink decides *which* pages a shape
  reaches, and `frameRect` which ones a picture or a chart does; the block decides what is cut. It governs a **chart** frame as well, because the
  mapping is layer 7's and not one kind's: the `CHT/` render goldens moved with this phase, each
  one's chart ink unchanged and only its `clipRect`'s top and height — from the frame's own
  rectangle to the page's content block. That is the whole of what this rule changed outside `LAY/`.
- **The three codes.** **W4212** once per sheet carrying the count of frames a page break cuts,
  **W4213** per frame reaching a repeated band and **W4214** per frame hanging past the printed
  range — all three decided from the sheet's own pagination before any page is
  assembled, so none of them is a cardinality that tracks how many pages then drew the frame.
- **§10.2's two flags.** `@fPrintsWithSheet="0"` draws nothing and records `rendered` with a
  `detail`, `@hidden` draws nothing and records `skipped`, and `LAY/shapes-basic` carries one of each
  so the two answers cannot be collapsed by accident.

### 10.4 What this section changes in FS-03

- **FS-03 §12 item 7 and FS-08 §5 item 7** name §9.2 and gain the group-member half; the document
  order itself is already theirs (RE-1163).
- **FS-03 §14's registry paragraphs.** Four of RE-784's six rows move to this module's table
  (`F-LAY-shape`, `F-LAY-textbox`, `F-LAY-connector`, `F-LAY-group-shape`); `F-LAY-smartart` and
  `F-LAY-form-control` stay with §14, and so does the frame-level flagging pass until §11 replaces
  it.
- **FS-03 §14's fourth bullet stays §14's, and RE-1162 phase 4a reconciled its text with §10.1's**
  (~~OPEN-23~~). The two stated the same seam and disagreed about two things, and §10.1's answers are
  the measured ones: the clip is the page's content block rather than `pageRect ∩ slice ∩ body`, and
  the repeated title band **is** a place a frame repeats. §14's fourth bullet, its "as arithmetic"
  paragraph and its OPEN-30 sentence were edited in the same change (FS-00 §15 rule 3); the ownership
  did not move.
- **FS-01 §2.1's drawing row.** "parsed, handed to charts/images module (M1S)" names FS-19 too, since
  the shape half of that hand-off now has an owning module.

## 11. Report entries

- **One occurrence per frame per id.** A group is one `F-LAY-group-shape` occurrence however many
  shapes it holds, and a picture in it is one of its own (§9.3); a shape with text is one `F-LAY-shape` **and** one `F-LAY-textbox`, which are two
  true sentences about one object rather than a double count of either.
- **The location is FS-09 §2's three components**: the sheet name; `ref` = the anchor's from-cell as
  an A1 reference; `objectId` = `xdr:cNvPr/@name`. An **absolute anchor** names no cell, so it has no
  `ref`. A cell anchor whose corner the file omitted states no cell and contributes none, rather than
  being given `A1` — FS-03 §14's existing rule.
- **`detail` names the rule that fired, not the occurrence** (FS-09 §6). A deviation's `detail` is the
  reading — "An a:ln with @algn="in" is drawn on the outline …" — so that an aggregated entry's
  first detail describes every occurrence under it.
- **`rendered` entries appear in `diagnose` mode only** (FS-09 §3). The `detail` on a `rendered`
  occurrence — `@fPrintsWithSheet="0"` above is the one this module states — is read there and
  nowhere else.
- **A name that is no preset is never silent.** `F-LAY-shape-geometry-other` `unsupported` + **W4201**,
  the name in both.
- **A frame this module skips entirely** — a hidden frame, a point — records `skipped`, and `skipped` does not reach exit 2 (FS-09 §4). **Drawing nothing is not by
  itself `skipped`**: a group that does not state both `a:chOff` and `a:chExt` draws nothing and
  records `unsupported`, because what the two say about the file is different — see §9.1.

**What is implemented.** RE-1162 phase 4a writes every occurrence above from `ShapeFramePainter`, at
the moment it decides what to draw and once per (sheet, frame) whether or not a page holds the frame
(FS-00 §3 R2), and RE-1162 phase 5 writes a frame's `F-LAY-textbox` there too, after the frame's own
occurrence and by §7.6's rules. A frame is `rendered` until one of §2–§6's rules fires, `approximated` when one does,
`unsupported` for §2.1's unknown preset, §2.3 rule 7's refusal and §9.1's absent child space, and
`skipped` for §10.2's `@hidden`, §10.1's point and an anchor that resolves to no rectangle. **The `detail` is one fixed sentence per rule** and a frame takes the first one it fired
in a fixed order, which is what FS-09 §6 asks for — it keeps the first `detail` per (id, status) and
aggregates the locations under it, so a sentence composed per frame would describe one frame and not
the entry.

**The pre-render emitter gave up three of its rows in the same change, and the fourth at RE-1162
phase 5.** `Rendlio.Ooxml.DrawingFrames` no longer reports `xdr:sp`, `xdr:cxnSp` or `xdr:grpSp`, and
since phase 5 it no longer reports a text box's body either: a frame kind layer 7 draws is reported by
the layer at the moment of drawing, the pre-render emitter reports only the kinds it does not yet
draw, and it stops reporting a kind when its rendering child lands. Until phase 5 a text box was the
one frame both passes named — its outline §2–§5's and drawn, its body not — and §11's "a shape with
text is one `F-LAY-shape` **and** one `F-LAY-textbox`" is now both sentences from the layer.

## 12. Limits and determinism

**No new FS-12 row.** A drawing part is already bounded by FS-12 §4's hardened reader (depth, entity
and size caps) and FS-12 §5's registry; `DrawingReader` takes a checkpoint per anchor, which is the
cadence FS-12 §6 leaves to the reader. RE-1162 phase 2 adds a per-**shape** checkpoint inside a
group's subtree, for the reason the per-anchor one exists: a part whose anchors are all one deeply
nested group would otherwise run to the deadline without observing cancellation. That is a cadence
inside an existing budget, not a budget — see FS-12 §5. The layout takes one before each frame it
plans and each it paints, and the shaper one every so many letters of its text (FS-12 §6 item 2).

**Determinism.** Two runs over identical bytes and options produce byte-identical canonical IR
(FS-00 §3 R4). Two rules carry it in this module: **`DegreeTrig`** for every angle (§2.3 rule 8), and
the band count, tolerance and ordering of §4's gradient strips, which are stated numbers rather than
a search. Nothing here reads the clock, the network or the environment (FS-00 §9).

## Feature registry entries

All ids live in `spec/features.yaml` before implementation (CONTRIBUTING.md rule). Four of the five are
**moved** here from FS-03 §14, which RE-784 minted them in; `F-LAY-shape-geometry-other` is minted by
RE-1228, because RE-784's own result lists the six ids it created and this is not among them.

| id | title | milestone |
|---|---|---|
| F-LAY-connector | DrawingML connector (`xdr:cxnSp`) drawn in its anchor rectangle | M1 |
| F-LAY-group-shape | DrawingML group shape (`xdr:grpSp`) and its child transform | M1 |
| F-LAY-shape | DrawingML autoshape (`xdr:sp`) drawn in its anchor rectangle | M1 |
| F-LAY-shape-geometry-other | DrawingML preset geometry of a name the standard does not have, reported and not drawn | OUT |
| F-LAY-textbox | DrawingML text box (`xdr:sp` with `txBox`) and its text body | M1 |

**Four are `M1` and one is not (RE-1933, RE-1899).** `docs/FEATURE-REGISTRY-TOOLING.md` §6.3 reads `M1` as drawn
and `M1S` as "honest flagging until implemented". `docs/RUBRIC.md` §8 asks for an entry, in every file that
carries the tag, for what lies beyond the release. An autoshape, a text box, a connector and a group are on
the page since RE-1162 phases 4a, 4b and 5, so an entry for each of them would name nothing that is missing.
Since RE-1899 each shape of the five workbooks below is also compared with Excel's own page.
Where a rule of this module is not met, §11's entry says so at `approximated` or `unsupported`, whatever the
milestone. **`F-LAY-shape-geometry-other` is `OUT` since RE-1945**: every preset of the format is drawn, and for a name
it does not have there is nothing to draw.

**Three ids stay where they are** and are named here so a reader does not look for them:
`F-LAY-form-control` and `F-LAY-smartart` remain FS-03 §14's, and `F-IMG-picture` remains FS-01 §2.1's.

## Warning codes

FS-19 owns **W4201–W4299**, the third partition of FS-00 §8's `W4xxx` row (FS-05 has W4001–W4099 and
FS-01 W4101–W4199). That row is edited in the same change as this table.

| Code | Severity | Message template | When |
|---|---|---|---|
| W4201 | warn | `Shape preset '{preset}' not implemented; outline not drawn` | §2.1, per frame |
| W4202 | info | `Gradient fill banded into strips; strips: {count}` | §4, per frame |
| W4203 | info | `Pattern '{pattern}' is none of the format; its foreground colour is painted flat` | §4.1, per frame |
| W4204 | warn | `Picture fill not rendered; shape drawn without it` | §4, per frame |
| W4205 | info | `Shape effects or 3-D not rendered in full` | §6, §6.1, per frame |
| W4206 | info | `Dash preset '{preset}' is not a known one; line drawn continuous` | §5, per frame |
| W4207 | info | `Arrowhead '{type}' approximated: {detail}` | §5.2, per frame |
| W4208 | info | `Text of shapes emitted as outlines; not text-extractable; runs: {count}` | §7.5, once per sheet |
| W4209 | info | `Text in '{objectId}' approximated: {detail}` | §7.1, §7.2, §7.3, §7.4, §7.5, §7.7 |
| W4210 | warn | `Custom geometry in '{objectId}' could not be evaluated: {detail}` | §2.3 rule 7 |
| W4211 | warn | `Drawing frame '{objectId}' skipped: {detail}` | §9.1 |
| W4212 | info | `Drawing frames cut by a page break; drawn clipped per page; frames: {count}` | §10.1, once per sheet |
| W4213 | info | `Drawing frame '{objectId}' repeated with its title band; drawn once per page it reaches` | §10.1, per frame |
| W4214 | info | `Drawing frame '{objectId}' past the print area drawn clipped to the page's content block` | §10.1, per frame |
| W4215 | info | `Line of '{objectId}' approximated: {detail}` | §5 |
| W4216 | info | `Transform of '{objectId}' approximated: {detail}` | §3 — retired by RE-1945: no frame raises it since ~~OPEN-2~~ is resolved |

**The *When* column says how often a row may be raised, and a frame is not a shape.** A row marked
**per frame** is raised **once for the anchored frame**, however many shapes under it fire the rule:
a group holding two members with a blur is one W4205, and a group holding two unknown presets is one
W4201 naming the first. That is §6's "once per frame — not once per effect" applied to the other
axis, and it is the axis that matters for a group, because §9.1 makes a frame a whole subtree. Where
two firings differ in their arguments the **first** is the one reported, which is FS-09 §6's own rule
for a `detail`, and the frame's occurrence is what records that the rule fired at all.

**A row that states no cadence carries an `{objectId}` and is raised at the object its sentence
names** — which inside a group is the **member**. W4209, W4210, W4211, W4215 and W4216 are that
class: each says *whose* text, geometry, frame, line or transform it is about, so two of them under
one frame are two different sentences rather than a row repeated. §9.3's "a member stating no
`a:xfrm/a:off` and `a:ext` … is skipped with the same code" is this rule at work — the member names
itself in W4211 while the frame keeps the one registry occurrence §11 gives it.

Two rows carry an `{objectId}` **and** a cadence, and the two agree rather than competing: §10.1 is
about the placement of a frame, so the object **W4213** and **W4214** name is that frame.

`Rendlio.Layout.ShapeWarnings.Cadence` is the accessor an emitter reads, and
`tests/Rendlio.Layout.Tests/Fs19WarningTableTests.cs` pins it to this column in both directions — and
holds the second paragraph's own premise, that every cadence-less row does carry an `{objectId}`.

**The four `approximated: {detail}` codes are split by *what* they are about, not by convenience.**
W4207 is a line-end deviation, W4209 a text-body one, W4215 a stroke one and W4216 a transform one,
and each says so in its own first word. A frame can take any of the four without taking the others —
a rectangle with an inset line need carry no text at all — so one shared template would put a sentence about text in the report for a
shape that has none. FS-00 §3 R2 makes the report the place a deviation is stated; a true code with
a vague detail is a smaller failure than a precise detail under a false sentence, and here neither
is necessary.

**W4207 joined them in the correction below, and its detail carries an *arm* rather than a nuance.**
§5.2 fits `triangle`, `stealth`, `diamond` and `oval` with residual zero over 144 cells and
deliberately gives `arrow` no rule, so what is approximated differs between the two arms: the head's
outline for the four, its outline **and** its size for `arrow`. Any single template carrying the
word *size* is true for one arm and false for the other — which is the false sentence the paragraph
above forbids, reached from the opposite direction — so the arm moved into the detail, where §5.2's
own closing paragraph already puts it.

**Five templates above said *provisional* for a value this document states as measured, and RE-1384
corrected all five — W4203, W4206, W4207, W4213 and W4214.** RE-1162 phase 7 measured §4.1's
fifty-four coverages, §5.1's eleven dash arrays, §5.2's arrowhead rule and §10.1's title-band and
print-area rules on 2026-12-03; W4213's and W4214's templates additionally named a provisional rule
§10.1 had by then stopped stating. **What each reports now is the deviation its measured section
leaves standing**, and each is that section's own sentence rather than a new claim: an approximated head outline, and for `arrow` alone an approximated size too
(§5.2); one authored frame becoming one piece of ink per page the title band reaches (§10.1); and a
clip to the page's content block (§10.1). **No code, severity or cadence moved with the wording.**
The one other cell that changed is the *When* column's section reference for W4203 and W4207, which now
names the subsection that holds the measurement rather than the section above it. **W4206 says another
thing since the caps were measured** (§5.1): a preset of the eleven is drawn exactly, so what is left to
report is a value that is none of them. **So does W4203 since the patterns are drawn** (§4.1).

The correction had to be one commit across two files, because the message cell above is pinned
byte-for-byte to `ShapeWarnings.Messages` (next paragraph). The same test now also refuses the word
*provisional* in any message cell of this table, in both documents at once — a template that reaches
for it again has to argue the row's value back to unmeasured first.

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

**The table was registered and composed a phase before anything raised a row, deliberately.**
RE-1228 rendered nothing, so it gave every code above a place in `Rendlio.Engine.EngineWarnings` and
in `Rendlio.Layout.LayoutStageMessages` — the two expressions a run composes — and no emit site. A
module left out of them fails at the *first* `Warn` its stage reaches, on an operator's machine;
`ConversionEngineTests` censuses every warning-code constant the module assemblies declare against
the composed table, so a table added and not joined fails on the day it is added instead. Registering
a phase early was therefore the cheapest way to make the sub-range claim true rather than asserted.
**Every row above has an emit site now**: RE-1162 phase 4a raised all of them but **W4208** and
**W4209**, and RE-1162 phase 5 raises those two with §7's text bodies (§7.6). What the early
registration bought is that not one of them had to be added to a table at the moment it was first
raised.

## Fixtures

All under `spec/fixtures/LAY/<id>/` with `input.xlsx`, `README.md`, and golden `expected.ir.json`
(canonical serializer, FS-08 §6) unless marked *assertions*.

**All five goldens were regenerated by RE-1162 phase 4a** and carry §12's layer 7: the outlines,
fills and strokes §2–§6 state for every `xdr:sp`, `xdr:cxnSp` and `xdr:grpSp` these workbooks hold.
**RE-1162 phase 4b regenerated one of them**, `shapes-basic`, the only one holding an `a:gradFill`:
its `Gradient Rect` is §4's bands where phase 4a drew one interim solid, and the other four
goldens came out of the same regeneration byte-identical. **Four of them were regenerated again by
RE-1162 phase 5** and carry §7's text as well — `LAY/textbox-rich`, `LAY/group-shapes`,
`LAY/shape-rotation` and `LAY/shapes-basic`; `LAY/connectors` holds no text body and did not move.
**RE-1899 regenerated them all** when Excel's own rules took the place of the readings. Each README's
frame table carries the status and the codes its frame earns, and for a body the number of lines each
wrapped paragraph takes and where its first baseline lands on the page, worked from the stated grid and
FS-06 §5.

**No other LAY golden moved when those five were first drawn**, which is the claim that makes them worth reading: a sheet with no
drawing emits the same ops it emitted before layer 7 drew anything, and one with no text body the
same ops it emitted before §7 drew any.

| Fixture id | Exercises | Key assertions |
|---|---|---|
| shapes-basic | §2's presets, §4's five fill kinds and the style-matrix ladder, §10.2's two flags | fifteen frames in one part; `rect`, `roundRect` with an `adj`, `ellipse` with a dashed outline, `triangle`, `rightArrow` with both adjusts, `star5`, a two-stop 90° `a:gradFill`, a `pct50` `a:pattFill`, a 50 % `a:alpha` fill over three text cells, a shape styled **only** through `xdr:style` (fillRef 3, lnRef 2, effectRef 0, fontRef minor), a `cube`, whose three paths take two shading modes, a `cNvPr/@hidden="1"` frame, an `fPrintsWithSheet="0"` frame, one frame inside an `mc:AlternateContent` whose `mc:Choice Requires="a14"` is unsatisfiable, and one carrying `a:effectLst/a:outerShdw`. One `oneCellAnchor` and one `absoluteAnchor` among them |
| textbox-rich | §7 whole | eighteen text boxes: a single run; three paragraphs of mixed runs (`b`, `i`, `u`, `strike`, `baseline`, colours, `sz` 900–2400, `lnSpc`/`spcBef`/`spcAft`); `algn` l/ctr/r; `anchor` t/ctr/b and one `anchorCtr`; `wrap="square"` over a long paragraph and `wrap="none"` with an `a:br`; all four insets stated away; `normAutofit fontScale="70000"`; `vert="vert270"`; a `buChar` and a `buAutoNum type="arabicPeriod"`; an `a:fld type="TxLink"` with cached text; a body taller than its box under default overflow and the same body under `vertOverflow="clip"`; `+mn-lt` and `+mj-lt` runs; an empty body |
| connectors | §5's whole table and §8 | forty-two frames: the eleven `ST_PresetLineDashVal` presets and one `a:custDash`; `@cap` flat/rnd/sq; `@w` 6350/12700/28575 and one `a:ln` with no `@w`; six `ST_LineEndType` values × three `@w`/`@len` sizes on `straightConnector1`; a `bentConnector3` with an adjust; a `curvedConnector3`; one `xdr:cxnSp` carrying `a:stCxn`/`a:endCxn`; one `@cmpd="dbl"`; one `@algn="in"` |
| group-shapes | §9 | five top-level groups: one whose `chOff`/`chExt` are half its own box, holding a rect, an ellipse and a text box; one holding a nested group; one at `@rot="1800000"`; one with `@flipH`; and one that states a fill whose members are an `a:grpFill` rect, a hidden member and a connector with two arrowheads. Each group is **one** frame |
| shape-rules | §4's colours and gradients, §5's lines, §7's text, §9.1 and §10.1, each as measured | four sheets, one shape for each rule read out of Excel's PDF: scheme names over a theme whose twelve colours differ, transforms in document order, the other colour forms; an `a:ln` over two line styles, a line of no width, dashes under each cap, a level and an upright line, a flat rectangle, a point, a group whose child space has no height; four presets without a height and without a width, a level freeform; list styles, numbers per level, 80 %, 150 % and 18 pt spacing, kerning, an automatic fit, an upright body in a shape lying across, a body turned by itself, four lines in a box for two under each anchor, a text cut across, a box lower than its insets, a deep face at two spacings, spaces at the end of a line, a start of 1, a bullet in its level's font, a run of one space; `@scaled` and a path without a focus |
| smartart *(assertions)* | §9.4, §2.3 rule 3 | five diagrams that Excel laid out, saved and printed: a row with a background and an outline of the whole, a tree whose lines are freeforms in EMU, shapes a quarter turn round with upright texts, a diagram in a group that is narrower than its child space, ellipses filled with a picture. Boxes, lines and first letters stand where Excel's page has them; with the frame made 3 to 5 % larger, too |
| grouped-chart *(assertions)* | §9.3 | a chart in a group that is stretched, turned by a quarter or mirrored, and one with a turn of its own: four boxes, each where Excel has it, and columns that rise from left to right in all four |
| shape-looks *(assertions)* | §6, §2.3 rule 4, §3, §5 rule 4 | six sheets, each frame held to Excel's page of the same workbook: shadows, glows, soft edges and inner shadows alone and together, reflections, arcs in boxes that are not square, corners of lines on pointed and other presets, and arrows mirrored and turned. `IMG/picture-looks` (FS-01) asks the same of pictures, and §4.2 |
| shape-relief *(assertions)* | §5 rule 5, §6.1 | four sheets, each frame held to Excel's page of the same workbook: the strips of compound lines around shapes, along arcs, at corners and ends, dashed and translucent; the twelve bevels and where they begin; the twenty-seven light rigs, eight directions, turned and mirrored shapes; what a body takes of a shape's effects |
| wordart *(assertions)* | §7.7, §6 | seven sheets, each frame held to Excel's page of the same workbook: the forty warps, blocks of lines under them, letters along a curve, letters with outlines, gradients, patterns and effects, level and bent, effects at five sizes, and shapes whose shadow and reflection show their text |
| shape-outlines *(assertions)* | §2.1, §2.2, §2.3, §7.1 | four sheets, each frame held to Excel's page of the same workbook: sixty-six presets with a text, at their defaults and with every adjust smaller and larger; guides with a value too many; the place of a text where a geometry states no text rectangle |
| shape-fills *(assertions)* | §4, §4.1, §5, §9.1 | five sheets, each frame held to Excel's page of the same workbook: the fifty-four patterns, without a name, a colour or an opaque one; patterns on a sheet at 60 %, turned, mirrored, in a group, along a line and in a shadow; gradients about a point, in circles and along the shape, in tiles, still and turned; the same with translucent colours and along lines; and fills that a whole group shares |
| unknown-preset *(assertions)* | §2.1 | a shape of a name that is no preset, beside a rectangle: the text is printed, the outline is not, **W4201** and exit 2. Excel does not open the workbook |
| shape-rotation | §3 and §7.5 | nine frames: `rect` at `@rot="2700000"`, `ellipse` with `@flipV`, `rightArrow` with `@flipH`, `rightArrow` with **both** (OPEN-2's only occurrence), text boxes at 90° and 270°, one with `a:bodyPr/@rot="5400000"`, one with `@upright="1"` in a turned shape, and a rotated shape spanning the column-strip page break that thirteen stated columns on US Letter portrait produce |

Every one of the five: a `spec/excel-verdicts.json` row observed on desktop Excel **16.0.20326** by
`tools/fixture-verdicts -- probe` — all five `opens`, none repaired; a README carrying the intent, the
frame table, the provenance, the OPEN rows it turns on and an Excel-verdict section; and a test
reference in `tests/Rendlio.Layout.Tests/ShapeFixtureTests.cs`, which asserts the frame count, the
kinds, the names, the `@hidden` flags, the anchors, the `mc:AlternateContent` frame arriving once
from the Fallback, a group arriving as one frame however deeply it nests, and two-parse determinism.

**The two that came with RE-1899** were written by `tools/oracle-probe/fs19-shapes.py spec` and observed on
desktop Excel 16.0.20625: both `opens`. Each README compares Excel's page of the same bytes with ours.

### Against Excel's page

Each frame of the five, on Excel's PDF and on ours, structural similarity at 150 dpi over the frame and 4 pt
round it (`tools/oracle-probe/fs19-shapes.py score`, 2026-12-30, Excel 16.0 build 20625, both on A4). A frame
that a page break cuts is two regions. Measured with the column widths and the row heights Excel prints in
place, which is FS-03 §2 and §3's subject: on another grid every frame stands elsewhere and the number says
nothing about shapes. **88 of 95 regions are at 0.97 or above.** The other seven:

| frame | likeness | what differs |
|---|---|---|
| `shapes-basic` `Pattern Rect`, on two pages | 0.05, 0.09 | the pattern was one flat colour; it is drawn since RE-1945 (§4.1), and `LAY/shape-fills` holds all fifty-four to Excel's page |
| `shapes-basic` `Alpha Rect` | 0.77 | it lies half transparent over that pattern |
| `shapes-basic` `Cube Tier Two` | 0.78 | the outline was not drawn; it is since RE-1945, and `LAY/shape-outlines` holds a `cube` to Excel's page |
| `connectors` `Inset Alignment` | 0.83 | `algn="in"`, drawn centred (§5, **W4215**) |
| `connectors` `Compound Double` | 0.94 | `cmpd="dbl"` was one line; its strips are drawn since RE-1964 (§5), and `LAY/shape-relief` holds all four kinds to Excel's page |
| `textbox-rich` `Wrap None` | 0.9699 | Excel sets 11 pt text at 11.04, so a letter is up to half a point further right at the end of a line |

## Traceability

| source | covered by |
|---|---|
| operator report TODO `6e5b0d93` §3/§4 item 17 — shapes absent from the printed page | this module entire |
| RE-784 — the `F-LAY-*` rows minted with no owning module | Feature registry entries |
| RE-1157 — the frame-level `unsupported` pass this module replaces | §11 |
| FS-03 §14 — the anchor → rectangle maths | §3, §10 |
| FS-03 §12 layer 7 / FS-08 §5 item 7 — the layer this module fills, and its order | §9.2 |
| FS-01 §2.1 — the drawing part hand-off | §1 |
| FS-08 §3.2 — no transforms, no gradients, `clipRect` the only clip | §3, §4, §7.5 |
| FS-06 §13 — glyph outlines | §7.5 |
| URS §1 — print-faithful conversion | §10 |

## Open decisions

Each row states the question, the reading implemented, the fixture that pins it — the *provisional*
arm on a row still open, the *measured* one on a row phase 7 closed — and the rig task that would
close it, or what is left of that task where the reading narrowed it rather than settling it.
A rig task is a minimal probe workbook plus a
`Rendlio.Harness.OracleRunner` export per FS-13 §2.2; probe inputs live under the git-ignored
`corpus/probe/FS-19/` and the record under the unpublished oracle-probe record FS-19-*.

**RE-1162 phase 7 ran them on 2026-12-03**, and the eighteen rows that named a runnable rig task —
OPEN-1, 2, 3, 4, 5, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19 and 20 — each carry their reading
below. The record is
the unpublished oracle-probe record FS-19-open-rows and
the driver is `tools/oracle-probe/fs19-open-rows.ps1`, which re-runs end to end.

**Every one of those readings is an observation on Excel 16.0.20326.20144, and none of them is a rig
baseline.** On the day they were taken that was not the build `spec/harness-config.yaml` pinned
(`16.0.20326.20132-CC`), so FS-13 §2.3's build cross-check was **HRN003** on all of them. The pin
has since moved onto `16.0.20326.20144-CC` under FS-13 §2.4 — 2026-12-03, RE-1341,
`docs/ops/rebaseline-log.md` `RB-0002` — which closes the build mismatch and closes nothing else:
what keeps these readings off the baseline shelf now is the other five rows of the record's §1.1 —
the operator's own workstation, a PowerShell driver rather than `Rendlio.Harness.OracleRunner`, no
provenance sidecar, no rig lock, and no font-list or palette cross-check. What that costs is
build-stability and nothing else: the readings are real desktop-Excel behaviour, and the record's §1
states the deviation in full. A row below saying "Resolved 2026-12-03" means resolved against that
build.

| # | Question | Reading implemented · fixture | Discovery task |
|---|---|---|---|
| OPEN-1 | §3: a top-level frame states both an anchor and an `a:xfrm/a:off|a:ext`, and they disagree in most real files. Which places the frame? | **Resolved 2026-12-03 — the anchor, in BOTH origin and extent.** Record §3.11 / §4.1; driver `tools/oracle-probe/fs19-open-rows.ps1`, probe `xfrm-vs-anchor`. A frame whose `a:xfrm/a:off` named a rectangle 153 pt right of its anchor printed at the anchor's x to the tenth of a point, and one whose `a:xfrm/a:ext` named twice the width printed at the anchor's width. The extent half is what `LAY/drawing-extent` cannot separate — its four placeholders disagree in origin only — and is new. §3 states the resolved rule | Done. |
| ~~OPEN-2~~ | §3: `@flipH`/`@flipV` and `@rot` are both stated and the standard gives no order for their composition. | **Flip, then rotate, at every angle.** Multiples of 90° on 2026-12-03 (record §3.10 / §4.2, probe `flip-rot`): `flipH` + `rot="5400000"` prints pointing **up** (rotate-first gives down) and `flipV` + `rot="5400000"` **down** (rotate-first gives up). Every other angle on 2026-12-31, Excel 16.0 build 20625: sheet "Turns" of `LAY/shape-looks`, arrows whose tips no other order puts where Excel has them. | Closed by **RE-1945**. |
| OPEN-3 | §7.5: a `@flipH` shape's text body — mirrored or not? | **Resolved 2026-12-03 — not mirrored, and never mirrored.** Record §3.10 / §4.3; probe `flip-rot`. Every text matrix measured across `flipH`, `flipV`, `flipH` + `rot` and no flip has determinant **+1**, so none is a reflection; `flipH` alone leaves the matrix at the identity. **New, and not what the row asked:** a `flipV` frame's text prints under `[-1 0 0 -1]`, a 180° rotation — §7.5 now states it. `LAY/shape-rotation` | Done. |
| OPEN-4 | §5: does a group's scaling (§9.1) scale its members' line widths, or only their geometry? | **Resolved 2026-12-03 — only the geometry; widths are unscaled.** Record §3.12 / §4.4; probe `group-scale`. A stated 3 pt printed as 3 pt inside a 2×, a 0.5×, a 1× and a 2×-across-1×-down group while the geometry scaled in each. The non-uniform group is what rules out a factor that averages the two axes: √2 × 3 pt would have printed 4.24. `LAY/group-shapes`' `Scaled Group` | Done. |
| OPEN-5 | §2.1: a path `fill` of `lighten`/`lightenLess`/`darken`/`darkenLess` — what factor? | **Resolved 2026-12-03 — four exact per-channel rules; §2.1 states them.** Record §3.6 / §4.5; probes `lighten-darken`, `lighten-darken-bases`. Per sRGB channel: `lighten` = `0.6c + 0.4×255`, `lightenLess` = `0.804c + 0.196×255`, `darken` = `0.6c`, `darkenLess` = `0.804c`, each rounded. Twenty-four channel readings over six bases, residual zero. **Per channel and not on HSL luminance** — the two saturated non-primary bases are what establish that, and no grey or primary can. `k = 0.804` is a reading, not a rounding of 0.8: Excel writes `0.804 0 0 rg`, and `round(0.8 × 128)` is 102 against a measured 103. So a shading mode costs a preset nothing | Done for the modes. **Which presets use them is OPEN-6's**, and the probe gives only a lower bound: `bevel`, `cube`, `can`, `foldedCorner`, `verticalScroll`, `horizontalScroll`. |
| ~~OPEN-6~~ | §2.1: which presets does the fill-mode rule exclude? | **None.** Since **OPEN-5** is measured a shading mode is drawn like any other, and the 27 presets that have one are on `LAY/shape-outlines`. | Done. |
| ~~OPEN-7~~ | §4: the flattening tolerance the gradient strips are polygon-clipped at, and how many strips a gradient takes. | **CLOSED 2026-12-30: 0.05 pt — `BezierFlattening.TolerancePt`, the number stated with the helper — and 64 strips, `GradientBands.ShapeCount`.** Scored against Excel's own page (`fs19-shapes.py score`): `LAY/shapes-basic`'s `Gradient Rect`, 80 pt high, 0.960 with 32, 0.974 with 64 and 0.976 with 128. | Done. |
| ~~OPEN-8~~ | §4: what the patterns of `ST_PresetPatternVal` look like. | **Resolved 2026-12-31: §4.1 has all fifty-four pixel by pixel**, with the size of a pixel, the grid and the alpha. The share the foreground covers was counted before that, on 2026-12-03 in another build, and agrees. | Done. |
| OPEN-9 | §5: a frame with no `a:ln` and an `lnRef/@idx` of 0 — no line, or the theme's first line style? | **Resolved 2026-12-03 — no line, on both arms.** Record §3.2 / §4.7; probe `line-defaults`. `lnRef idx="0"` painted no stroke while `idx="1"` on the same sheet painted one, so the absence is the index. The row's second arm — **no `xdr:style` at all** — also painted nothing, and no committed fixture separated it. `LAY/shapes-basic`'s `Styled Only` states `lnRef idx="2"` | Done. |
| OPEN-10 | §5: the dash array of each of the eleven `ST_PresetLineDashVal` presets, in multiples of the width. | **Resolved 2026-12-03 — eleven measured arrays; §5.1 states them.** Record §3.3 / §4.8; probe `dash-presets`. Thirty-three readings at 1, 3 and 6 pt; every array is an exact integer multiple of the width at all three, and the **phase is 0** in all thirty-three. The row's own hypothesis — that the ratio is width-independent if the standard's model holds — is confirmed with zero residual. `LAY/connectors` carries all eleven | Done. |
| OPEN-11 | §5: the size of each `ST_LineEndType` at each `@w` × `@len`. | **Resolved 2026-12-03 for four of the five drawn types; §5.2 states the rule.** Record §3.4 / §4.9; probes `line-ends-half-pt`, `-1pt`, `-3pt`, `-6pt`. 216 readings. `triangle`, `stealth`, `diamond` and `oval`: **`k(sm, med, lg) = (2, 3, 5)` × `max(w, 2 pt)`**, applied to `@len` for length and `@w` for width, residual zero over 144 cells. Two widths fitted two models and four were run because of it. **`arrow` does NOT fit and is given no rule** — it is an open barb, its 36 cells are in the record, and it stays `approximated` + W4207 on size as well as shape. `LAY/connectors` carries the full cross-product | Narrowed to `arrow`: fit its 36 measured cells, or re-sweep it at more widths. |
| OPEN-12 | §5: `a:ln` with no `@w`, and `a:ln` absent with no `lnRef`. | **Resolved 2026-12-03 — 9525 EMU and no line, with a third case the row did not name.** Record §3.2 / §4.10; probe `line-defaults`. An `a:ln` with a fill and no `@w` printed 0.75 pt beside a `w="9525"` control that printed the same, so the default is measured rather than inferred. **New:** an `a:ln` with no `@w` **over** a `lnRef idx="2"` takes the *style's* width (1.5 pt) while keeping the `a:ln`'s own colour — width and colour resolve up the ladder independently — and an `a:ln` with no fill child, or with `a:noFill`, draws nothing whatever `@w` says. §5's table carries all four rows | Done. |
| OPEN-13 | §7.3: a run with no `a:solidFill` and a frame with no `a:fontRef`. | **Resolved 2026-12-03 — `FF000000`.** Record §3.7 / §4.11; probe `text-defaults`. An unstyled run under a frame with no `xdr:style` at all printed black over a navy fill, and the rungs above it were measured on the same sheet: `fontRef` `lt1` white, `dk1` black, `accent2` the theme's `#E97132`, a literal `srgbClr` its own value. `LAY/textbox-rich` | Done. |
| OPEN-14 | §7.3: a run with no `@sz`. | **Resolved 2026-12-03 — 1100, and the 1800 this row shipped is REFUTED.** Record §3.7, §3.8 / §4.12; probes `text-defaults`, `text-defaults-normal14`. A run stating no `@sz` printed at the size of a `sz="1100"` control on the same sheet. **And it is a constant, not the workbook's `Normal` size**: on a workbook whose `Normal` font is 14 pt the same run still printed at 11.04 pt while a `sz="1400"` control printed 14.04. Without that second workbook the reading would have been a coincidence written up as a rule — 1100 is also Calibri 11's size. `LAY/textbox-rich`'s `Single Run` | Done. |
| ~~OPEN-15~~ | §7.2: `a:lnSpc/a:spcPct` multiplies *what*, and where in the line does the baseline then stand? | **CLOSED 2026-12-30 (Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheets "Spacing", "Fixed spacing" and "Deep faces").** The height of each line's own font, line gap included; and the baseline by one formula for every percentage and every fixed pitch, which §7.6 states. The two gaps of the earlier mixed line are its bands' and come out with it. `LAY/shape-rules` | Done. |
| OPEN-16 | §7.4: `a:spAutoFit` — honour the saved geometry, or re-grow the frame to the text? | **Resolved 2026-12-03 — honour the saved geometry; do not re-grow.** Record §3.17 / §4.14; probes `autofit`, `autofit-shrunk`. A box Excel sized to five lines, made half as tall outside Excel with `a:spAutoFit` left in place, printed at the stated height with three lines gone. **A methodological note the task's own wording needs:** halving `a:ext` alone does nothing, because Excel writes `twoCellAnchor`s and OPEN-1's answer makes the anchor authoritative — the anchor is what has to shrink. `LAY/textbox-rich`'s `Clipped Body` holds the `noAutofit` control | Done. |
| OPEN-17 | §10.1: a frame whose rectangle overlaps a repeated title band. | **Resolved 2026-12-03, and the shipped reading is OVERTURNED.** Record §3.14 / §4.15; probe `title-band`. A frame spanning rows 1–6 of a sheet with `titlesRows` `$1:$3` printed on **all seven pages** at full size, clipped on pages 2–7 to `50.4 54 417.6 63.6` pt — the three title rows and nothing else — while a body control appeared on page 1 alone. So: drawn once in the body on its own page, **and repeated on every later page clipped to the band**. "Drawn in the body slice only" would lose the frame from six pages of seven. §10.1 states the measured rule; W4213 stays registered and reports a different thing | Done. **RE-1384 wrote W4213's message** (§11), and §10.1 states what it now reports; RE-1162 phase 4a raises it in that wording (§10.3). |
| OPEN-18 | §10.1: a frame hanging past an explicit `Print_Area`. | **Resolved 2026-12-03 — drawn, clipped to the content block. Confirmed.** Record §3.16 / §4.16; probe `print-area`. The clip in force was `50.4 54 207.36 418.56` pt — exactly `$A$1:$D$20` — and the overhanging frames' painted paths ran well past it on both axes. **New:** a frame **wholly** outside the area is not emitted at all. **This is the row a first pass of the driver got backwards** (record §2.3): the painted `re` is the frame's full box and only the clipping path says where the ink stops | Done. |
| OPEN-19 | §10.1: the page-edge clip — the content block, or the body rect? | **Resolved 2026-12-03 — the content block. Confirmed.** Record §3.15 / §4.17; probe `page-edge`. The clip was `50.4 54 465.36 669.12` pt: nine whole columns by thirty-three whole rows, 45.8 pt narrower than the printable page, so it is the content block and not the paper. **New:** a frame straddling a vertical break is drawn on **both** pages, each at full size and each clipped to that page's own content block. `LAY/shape-rotation`'s break case pins the column-strip half | Done. |
| OPEN-20 | §5: does the line width scale with the sheet's page-scale factor? | **Resolved 2026-12-03 — yes, with the page scale and nothing else.** Record §3.13 / §4.18; probes `page-scale-100`, `page-scale-50`, which share a drawing part byte for byte so the only difference between them is `pageSetup`. At `@scale="50"` a stated 3 pt printed 1.5 and a stated 1 pt printed 0.5, with geometry, sheet-relative origin and the dash array halving and the page margin not. OPEN-4 is the "and nothing else" half | Done. |
| ~~OPEN-21~~ | The ECMA-376 section numbers in this document were inherited rather than verified — RE-1228 had no copy of the standard. | **CLOSED at RE-1162 phase 3.** The edition is recorded at the head of this document with the archive's SHA-256; every citation was checked and **one had moved** (`ST_ShapeType` §20.1.10.56, not §20.1.10.55, which is `ST_ShapeID`). Two un-numbered citations gained numbers, `a:rect` §20.1.9.22 and `xdr:txBody` §20.5.2.34. | Done. |
| ~~OPEN-22~~ | §2.1/§7.1: a geometry that states no `a:rect` — where does its text stand? | **Resolved 2026-12-31 by measurement: in an empty rectangle at the shape's top left corner** (Excel 16.0.20625; `LAY/shape-outlines`, sheet "Markup"). Until then this module took the bounding box of the shape, which is what §20.1.9.22 says and not what Excel prints. | Done. |
| ~~OPEN-23~~ | §10.1 and FS-03 §14's fourth bullet state the same page mapping in two modules, which FS-00 §15 rule 3 allows one home for. RE-1163 landed §14's while this module was being written, so neither is a reading of the other, and they differed where it matters: §14 clipped to `pageRect ∩ the page's slice ∩ §5.4's printable body` and settled the title band under FS-03 **OPEN-30**, while §10.1 clips to the content block (~~OPEN-19~~) and repeats a frame with its band (~~OPEN-17~~). | **CLOSED at RE-1162 phase 4a, in §10.1's favour on both points, because both of §10.1's are measured and neither of §14's was.** ~~OPEN-17~~, 18 and 19 were measured on 2026-12-03 (record §3.14–§3.16, §4.15–§4.17) and one of them overturned §10.1's own shipped text; §14's two readings had no probe behind either. `Rendlio.Layout.DrawingLayer` now clips to the page's content block and draws a frame again on every page that repeats a band it reaches, and **FS-03 §14's fourth bullet, its "as arithmetic" paragraph and its OPEN-30 sentence were edited in the same commit** (FS-00 §15 rule 3). The home did not move: §14 still owns the anchor → page mapping and §10.1 still states it from the shape side; what closed is the *disagreement*. Pinned by `LAY/shape-rotation`, whose turned frames leave their own rectangles and whose corners a `frameRect` clip would cut. | Closed. The ruling this row asked the front steward for is not needed: the question was which of two unmeasured readings to keep, and the rig answered it for both. |
| ~~OPEN-24~~ | §4: the order in which a colour's transforms are applied. | **CLOSED 2026-12-30 (Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheet "Chains"): document order.** A tint and a shade in both orders print two colours, each the one document order gives; so do `a:lumMod` and `a:lumOff`, which are two steps and not one formula. FS-01 §6.7.2 states the formulas. | Done. |
| ~~OPEN-25~~ | §4: `bg1`, `tx1`, `bg2` and `tx2` name no `a:clrScheme` element. | **CLOSED 2026-12-30 (Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheets "Names" and "Alphas"): `lt1`, `dk1`, `lt2` and `dk2`**, as FS-01 §6.7 has it, over a theme whose twelve colours all differ — in a fill, a line, a run, a `fontRef` and a `fillRef`. `LAY/shape-rules` | Done. |
| ~~OPEN-26~~ | §4: `a:scrgbClr`, `a:hslClr` and `a:prstClr` had no rule. | **CLOSED 2026-12-30 (Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheet "Names").** Shares of light go through the sRGB curve, hue, saturation and luminance through FS-01 §6.7.2's conversion, and the 187 names of `ST_PresetColorVal` are the web's colours, with `dk`, `lt` and `med` short for `dark`, `light` and `medium`: all 187 were printed. `LAY/shape-rules` | Done. |
| ~~OPEN-27~~ | §2.2: the standard's attachment has no definition for `upArrow` and has `upDownArrow` twice. What does Excel draw? | **Resolved 2026-12-31 by measurement: `downArrow` upside down** (Excel 16.0.20625). It stands in `PresetGeometryTable`, beside the asset and not in it, because the asset holds the standard's words alone. | Done. |
| OPEN-28 | §2.3: the built-in guides `wd12`, `wd32`, `hd10` and `hd12` are referenced by the standard's own definitions (`wd32` 51 times, `hd10` twice, `wd12` once) and are **not in §20.1.10.76's table**, which stops at `wd10` and `hd8`. What are their values? | **`wdN = w/N` and `hdN = h/N`, extending the naming scheme the table states for its own members.** An extrapolation, not a quotation. **`wd32` is measured** (2026-12-31, Excel 16.0.20625): the three ribbons of `LAY/shape-outlines` stand on it. `rtTriangle` reads `wd12`; `hd10` and `hd12` are reachable only from a `custGeom`, which no committed fixture carries | Author a `rtTriangle` at a width whose twelfth is a whole number of points, export, and measure where the right-angle vertex lands: `wd12 = w/12` and any other divisor put it at different x. The same probe for `hd10` and `hd12` needs a `custGeom`. |
| ~~OPEN-29~~ | §2.3 rule 3: an `a:path` that states neither `@w` nor `@h`. | **CLOSED 2026-12-31 (Excel 16.0 build 20625, twelve freeforms on one sheet): the shape coordinate space, and it counts in EMU**, for guides, literals and `a:rect` alike. Until then a literal was read as points. §2.3 rule 3 states the rule. `LAY/smartart`, whose connectors are such paths | Done. |
| ~~OPEN-30~~ | §2.3 rule 4: `arcTo`'s `stAng` on a non-circular ellipse — the parametric angle, or the polar one? The element's prose calls the figure a "supposed circle" while giving it two radii, and for `wR ≠ hR` the two are different points. | **The polar one, in the path's own grid** — measured 2026-12-31, Excel 16.0 build 20625, sheet "Arcs" of `LAY/shape-looks`: an arc from 45° on an ellipse twice as wide as it is high begins on the ray at 45°. | Closed by **RE-1945**. |
| OPEN-31 | §2.3 rule 7: `at2` with both arguments zero. §20.1.9.11 spells the operator `arctan(y / x)`, and `0 / 0` is not a number. | **A refusal**, under rule 7's non-finite arm — the two-argument convention of returning zero there is a value no text in front of this engine states. This is reached: `cloudCallout` and `wedgeEllipseCallout` hit it at an adjust value of zero, which their own `pin` guides admit, so a real file can land on it. No fixture: `LAY/shapes-basic` carries neither preset at a zero adjust | Author a `cloudCallout` with `adj1="0" adj2="0"`, export, and read whether Excel draws an outline at all. If it does, the value it used for `at2 0 0` is what the probe reports. |
| OPEN-32 | §2.4: which fill rule the subpaths of one `a:path` are read under. FS-08 §3.1 offers nonzero and even-odd and §2.4 says only that a path "contributes to the fill". | **Nonzero**, argued from the attachment. Both rules honour an opposite-wound hole, so `donut`, `frame` and `noSmoking` cannot separate them; `cloudCallout`'s fifth path can — eleven same-wound `moveTo` runs with no `close`, which nonzero unions into one cloud and even-odd cancels into a lattice. `LAY/shapes-basic` carries no `cloudCallout` and its goldens carry no ink yet | Author a `cloudCallout` and a `donut` side by side, export, and read whether the cloud's puffs are solid. One shape settles it, and the `donut` beside it is the control. |
| OPEN-33 | §2.3 rule 7: an `a:custGeom` whose `a:path` does not begin with a `moveTo`. §20.1.9.15's schema fragment gives `CT_Path2D` an `xsd:choice` with `minOccurs="0" maxOccurs="unbounded"` over the six commands, so a conformant producer can write one, and §20.1.9.14 gives the path no current point to draw from. | **A refusal under rule 7** — the whole outline is dropped, W4210 names the rule, the occurrence is `unsupported` and the frame's text body still draws. Not an assumed origin: reading the missing current point as `(0,0)` would put ink where no text in front of this engine puts it. Not an exception either, which is the disposition this case was moved off at RE-1239's review — a `pathLst` is the file's content (FS-12 §4), and `CustomGeometry`'s remarks carry the reasoning. `ShapeOutlineTests` drives it through `ShapeOutline.TryBuild`. No fixture: no committed workbook carries a `custGeom` at all, and RE-1162 phase 4a is what first reads one | Author a `custGeom` whose single path begins with `a:lnTo`, export from Excel, and read whether any ink appears — and if it does, whether the line starts at the shape's origin. One shape settles whether this is a refusal or an implied `moveTo 0 0`. Author a second with an empty `a:path` beside it; this engine draws nothing for that one and the probe says whether Excel agrees. |
| ~~OPEN-34~~ | §2.3, §10.1: a frame with a side of exactly zero. | **CLOSED 2026-12-30 (Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheets "Flat", "No height" and "No width"): its outline is drawn and nothing inside it**, the outline of a square on the side that is left, for every preset of the table; a frame with both sides zero prints nothing, not even under a round cap 6 pt wide. §10.1 states the rule. `LAY/shape-rules` | Done. |
| OPEN-35 | §5.2: the `stealth` inset row states `len − base` and the readings it was fitted from state that only for `len="sm"` and `len="med"`. Record §3.4's twelve `len="lg"` cells give an "over" of `len − 2 · base` — 6, 6, 9 and 18 at 0.5, 1, 3 and 6 pt, against the row's 8, 8, 12 and 24 — identically on all three `@w` values. The row's other three types reproduce their thirty-six cells exactly, so this is one type's fit and not the table's. | **The row as §5.2 states it is what is implemented**, at every `@len` — the FS text is the requirement and a desk re-read of one table is not a re-measurement. `Rendlio.Layout.ArrowheadGeometry` therefore insets a `stealth len="lg"` head by one base more than the export shows, which is a deviation of one line width on one of the six types; the class carries this row's id. No fixture separates the two readings: `LAY/connectors`' `End stealth lg` frame has painted its heads at this row's reading since RE-1162 phase 4a, and the export it would be compared with is the rig task's | Not a new export in the first instance — re-fit the `stealth` inset from record §3.4's thirty-six cells, which are already taken, and state whichever closed form covers all three `@len` values. If none does, re-run the `line-ends-*` sweep for `stealth` alone at a fifth stroke width to tell a `len`-dependent rule from a mis-transcribed `lg` column. |
| OPEN-36 | §5.2/§5.3: **which run of a shape's outline an `a:headEnd` or an `a:tailEnd` sits on, when the outline has more than one stroked open run.** Both sections are written over "the line end" and "the path tangent at that end" — singular — and every preset the standard puts a head on has exactly one path with one open run: `line`, `lineInv` and the whole `straightConnector1`/`bentConnectorN`/`curvedConnectorN` family. An `a:custGeom` can state several, and §2.2's `bracketPair` and `bracePair` hold two runs apiece, so the case is reachable from a real file. | **No head is drawn**, and the frame records `approximated` with **W4207** naming the reason — the disposition §5.2 already gives `arrow`, the one type it declines to size. A single stroked open run takes the head; a closed run has no end for one to sit on and takes none either. Implemented in `ShapeFramePainter.EndsOn`. **No fixture**: none of the five holds a multi-run outline carrying a line end, and one would pin a fallback rather than a rule. | A probe workbook with a `custGeom` of two open subpaths and an `a:tailEnd type="triangle"`, and one with `prst="bracketPair"` carrying the same, exported per FS-13 §2.2. Which run Excel puts the head on — the first, the last, or every one — settles it; if it is "every one", §5.3's outline table needs no change and only this row's fallback does. |
| OPEN-37 | §9.1: **an `xdr:grpSp` whose `grpSpPr/a:xfrm` does not state both `a:chOff` and `a:chExt`.** Both are `minOccurs="0"` in `CT_GroupTransform2D`, so a file stating neither — or one of the two — is conformant, and §9.1's mapping — the one thing that carries a member's EMU coordinates onto a group box resolved to points — is stated over those two attributes and over nothing else. The census found one `a:chOff` per `xdr:grpSp` in both corpora, 212 against 212, so no workbook in front of this engine has reached it. | **Neither the group nor its members is drawn**, the frame records `unsupported` with **W4211**, and the detail names this row. Not an identity: the two sides of the mapping are in different units, so reading the group's own box as its child space spends every member's `a:off` as though EMU were points — a factor of 12700, and the ink leaves the page. Not `skipped` either: that grade is for a group whose own extent says it shows nothing (a zero `chExt`), and this one shows something nobody has measured where. Implemented in `ShapeFramePainter.Child`; driven by `ShapeFramePainterTests`. **No fixture**: `LAY/group-shapes`' five groups all state both, which is what makes them the control | Author a group with two members at known `a:off`/`a:ext` and delete `a:chOff`/`a:chExt` from its `grpSpPr/a:xfrm`, export per FS-13 §2.2, and read where the members land. The three candidate answers are distinguishable by construction: the members' own EMU coordinates read as the group's space, the group box's space (a scale), or nothing drawn. One group settles it. |
| OPEN-38 | §5: **an `a:ln` value outside the range its own schema type states** — `@w` below zero against `ST_LineWidth`, and `a:custDash/a:ds/@d` or `@sp` below zero against `ST_PositivePercentage`. `DrawingMlReader` admits any signed `int32` for all three, because the model records what the file said; this section is the first to spend them, and neither the standard nor this document says what a negative one draws. | **Refused, and reported**: a negative `@w` draws no stroke, a `a:custDash` with any negative stop draws the stroke continuous at its stated width, and each records `approximated` with **W4215** naming the attribute. The alternative is not a different picture but a broken run — a negative dash entry reaches `IrValidator` as `NegativeLength` (FS-08 §7) and `WorkbookConversion.WriteIr` throws, so the same workbook answers differently with `--emit-ir` and without it. The whole array is dropped rather than the one stop, so what is drawn is the file's pattern or none. Implemented in `ShapeFramePainter.Stroke` and `.Custom`; driven by `ShapeFramePainterTests`. **No fixture**: every committed workbook is schema-valid and a fixture for this would pin a fallback rather than a rule | Author `<a:ln w="-12700">` on one shape and `<a:custDash><a:ds d="-50000" sp="50000"/></a:custDash>` on another and try to open the package. If Excel repairs the file, the repair log is the answer and this row closes as "not reachable from a file Excel will open"; if it opens and draws, what it draws for each is the reading. |
| OPEN-39 | §4: **the readings of `a:gradFill` where ECMA-376 states the construct and no geometry for it, and where the markup reaches outside its own schema.** Nine of them, lettered so that the code and a later record can cite one. | **All but the end of (e) and (i) are measured** (2026-12-30 and 2026-12-31, Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheet "Gradients", and `fs19-looks.py`, `LAY/shape-fills`). (a) **`@scaled="1"`**: the whole field stretched, its line of constant colour along `(−w sin x, h cos x)`. (b) **`@rotWithShape`**: set or absent, the gradient is taken in the shape's own box and carried by its whole transform, a flip included; clear, it is taken on the sheet over the bounds of the turned outline. (c) **Position 0 of an `a:path` is a point**, not the rectangle of `a:fillToRect`; §4 says where it stands. (d) **`circle`, `shape` and an absent `@path`**: §4. An `@path` the schema does not have is read as an absent one. (e) **An `a:tileRect` smaller than the bounds** is laid again, mirrored along a line, with `flip="none"` as with `flip="x"`, so the `@flip` the model does not carry says nothing there. One with no area is replaced by the bounds and is `approximated`: Excel's own export of it cannot be read. (f) **The gradient spans the paths that are filled**: §4. (g) **A `a:gradFill` stating neither `a:lin` nor `a:path`** is an unscaled `a:lin` at 0°. (h) **An absent `a:fillToRect`** is the middle. (i) **The stops**: one whose colour names nothing — a `phClr` no reference filled, or a colour W2002 already reported — and one whose `@pos` is outside `ST_PositiveFixedPercentage`'s 0–100000 are dropped, OPEN-26's "contributes no colour" and FS-01 OPEN-29 (e)'s reading; one usable stop is drawn as its solid and none as no fill, W4202 carrying 1 or 0 (FS-01 OPEN-29 (f)); an absent `@pos` reaches this front as 0, which no page depends on: Excel does not open a workbook whose stop has none. Ordering, ties, the surrounding-stop rule and the rounding are FS-01 OPEN-29 (g) and (j)'s. Implemented in `Rendlio.Layout.GradientBands`, `GradientField` and `ShapeFramePainter.Gradient`; driven by `GradientBandsTests`, `GradientFieldTests`, `ShapeFrameGradientTests` and, against Excel's page, `LooksConversionTests` | (e): a tile without area, once an export of it can be read. The lid of a `can` under `path="shape"` (§4). |
| ~~OPEN-40~~ | §5: **an `a:gradFill` inside `a:ln` — a gradient stroke.** | **Resolved 2026-12-31 by measurement: the gradient runs over the bounds of the outline and half the width of the line around them, and is seen through the line and its ends** (Excel 16.0 build 20625, `LAY/shape-fills`, sheet "Clear"). FS-08 §3.1's `strokePath` takes one `rgba`, so the line is painted and goes to the page as an `image` op. | Done. |
| OPEN-41 | §7.3: **the face of a run that names none** — no `a:latin`; a scheme slot the reader keeps as written because it names no latin family (`+mn-ea`, `+mj-cs` and the like); or `+mn-lt`/`+mj-lt` where the theme declares no such face. §7.3 states the face as `a:latin/@typeface` and says nothing of its absence. | **No `a:latin` is measured and closed: the theme's minor face, or its major one under `fontRef idx="major"`** (2026-12-30, Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheet "Faces"; §7.3). The other two take the workbook's `Normal` family, FS-01 §6.1's default font, at the run's own `b`/`i`, so FS-06 §1's resolution of it reports itself; the probe's `+mn-ea` printed in Arial, which was its `Normal` font and may be Excel's own fallback as well. Implemented in `ShapeTextLayout`; driven by `ShapeTextLayoutTests`. `LAY/textbox-rich`'s `Single Run`, which states no `a:latin` | Probe: three text boxes whose runs state no `a:latin`, on a workbook whose `Normal` font is not its theme's minor face — one under `fontRef idx="minor"`, one under `idx="major"`, one with no `xdr:style` — and read the face each prints in. |
| ~~OPEN-42~~ | §7.5: **`@upright` beside `@vert`.** | **CLOSED 2026-12-30 (Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheet "Turns"): `@vert`'s quarter turns still apply**, in a level shape and in one at 90°. `@upright` cancels the chain's turn — the shape's `@rot`, a `@flipV`'s half turn, every enclosing group's — and `a:bodyPr/@rot`, and nothing else; the box is the shape's as it stands on the page, with its insets (§7.5). `LAY/shape-rules`, `LAY/shape-rotation`'s `Upright Rotated` | Done. |
| OPEN-43 | §7.5: **a text body under a flip the rig did not measure** — `@flipV` beside a rotation, both flips, a flipped or turned group around the shape. Record §3.10 measured three matrices: `flipH` the identity, `flipV` a 180° turn, `flipH` with `rot="5400000"` a 90° turn. | **Every flip-then-rotate is `R(θ)·Fh^k`, and the text takes `R(θ)` and drops `Fh^k`.** A vertical flip is `R(180°)·Fh`, so it adds a half turn and toggles the mirror; both flips together are `R(180°)` and mirror nothing; a mirroring outer level reverses the turn of the level inside it (`Fh·R(b) = R(−b)·Fh`). That reproduces all three measured matrices, and every determinant it gives the text is +1 — §7.5's "never mirrored". Implemented in `TextOrientation`; driven by `ShapeTextRulesTests` and `ShapeFrameTextReportTests`. **A shape's own flips and turns are measured** (2026-12-30, Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheet "Turns"): `flipV` with 90° and with 30°, both flips, `flipH` with 30°, each printed where this puts it. What is left is a group's | Probe: a `flipH` group holding a 90° member, and a 90° group holding a `flipH` member, each with a one-line body; read the text matrices. |
| ~~OPEN-44~~ | §7.2: `a:spcBef` and `a:spcAft` as a percentage of what? | **CLOSED 2026-12-30 (Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheet "Spacing"): of the height the adjacent line has at 100 %**, whatever its own line spacing is, and of the paragraph's own line, not its neighbour's. | Done. |
| OPEN-45 | §7.3: **DrawingML's underline and strike vocabulary on FS-06 §8's table.** §7.3 sends `@u` and `@strike` to FS-06 §8, whose table is stated over SpreadsheetML's `single`, `double` and two accounting kinds, while `ST_TextUnderlineType` has eighteen tokens and `ST_TextStrikeType` three. Neither document states the mapping. | **`sng` is §8's `single`, `dbl` its `double`, `none` and an absent attribute no rule; the fifteen other `ST_TextUnderlineType` tokens — `words`, `heavy` and the dotted, dashed and wavy families — are drawn as `single`, `approximated` + W4209; `sngStrike` is §8's strike and `dblStrike` is drawn as it, `approximated` + W4209; a token outside the type draws no rule.** Implemented in `ShapeTextRules.Underline` and `.Strike`; driven by `ShapeTextRulesTests`. `LAY/textbox-rich`'s `Mixed Runs` states `sng` and `sngStrike`, the two exact arms | Probe: one run per `ST_TextUnderlineType` and `ST_TextStrikeType` token at 11 pt and 24 pt; read each rule's position, thickness, count and dash from the export, then decide which tokens FS-06 §8 should grow a row for. |
| OPEN-46 | §7.3: **a bullet's geometry and numbering beyond "drawn with the paragraph's first run's font, at `@marL` and `@indent`".** ECMA-376 Part 1 §21.1.2.4.1 states two things §7.3 does not: letters run past the alphabet — "27 should be represented as 'aa' and similarly 53 should be 'aaa'", which §20.1.10.63 restates, and which is implemented as stated — and the count is kept per paragraph level, its own example numbering three paragraphs at levels 0, 1 and 0 as 1, 1, 2. Three things neither states: where the first line's text starts after the bullet; which paragraphs of one level share a count ("restarts per body" says where it starts, not what carries it on); and how a scheme outside the latin numerals is written. | **The first line's text starts after the bullet and never left of `@marL`** — `max(@marL, @marL + @indent + advance)`, the hanging indent's own purpose. **The count is measured and closed** (2026-12-30, Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheet "Numbers"): §7.3 states it, per level. **Schemes written**: `arabic` from 0, `alphaLc`/`alphaUc` from 1 by the standard's letters, `romanLc`/`romanUc` from 1 to 3999, each `Plain`, `Period`, `ParenR` or `ParenBoth`, with no number past 32767 — `ST_TextBulletStartAtNum`'s maximum — in any of them; every other scheme, and a number outside its system's range, draws no number and is reported with its own sentence. A bullet with a font, a colour or a size of its own is `approximated` + W4209 (§7.3). Implemented in `ShapeTextRules.Bullets` and `.Numeral` and in `ShapeTextLayout`; driven by `ShapeTextRulesTests` and `ShapeTextLayoutTests`. `LAY/textbox-rich`'s `Bullets` (`buChar`, `arabicPeriod`) | Probe: one paragraph per scheme of `ST_TextAutonumberScheme` this module does not write; read its numeral. And a bullet under `a:buFont`, `a:buClr` and `a:buSzPct`; read its face, colour and size. |
| OPEN-47 | §7.5: **a `wordArtVert` body higher than its box, or of more than one run or paragraph.** §7.5 sends the body to FS-06 §9's upright stack, which is stated over text at one size in one font, and §9 states nothing for a run boundary or a paragraph boundary inside a stack. | **One stack per body, in its first run's face, size, colour, shift and decoration**, the first run being the first that carries characters: every run's and field's characters concatenated, a paragraph boundary and an `a:br` adding no cluster — FS-06 §6.1's dropped line feed in a stacked cell — and the stack placed by `@anchor`, the `@algn` of the first paragraph that carries characters, and `@anchorCtr`. Every such body is `approximated` + W4209, but for one between the curves of a warp, whose columns are §7.7's. Implemented in `ShapeTextLayout` and `ShapeTextRules`. No committed body states `wordArtVert`, and none of 344 real workbooks does | **Read in part** (2026-12-30, Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheet "Clip turns"): Excel fills a stack down to the box's end and begins the next one to its right, whatever `@vertOverflow` says, and a paragraph begins one too. In Arial at 9 pt the characters stand 11.76 pt below one another and the stacks 11.7 pt apart. Left to read: the same at other sizes and in other faces, and two runs at different sizes and colours. |
| ~~OPEN-48~~ | §7.5: **the box a turned body is laid out in.** | **CLOSED 2026-12-30 (Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheet "Turns").** A `@vert` that turns the lines by a quarter lays them out along the rect's height. A body turned by its own `@rot` keeps its box and takes it along: at 90° its lines are as long as the box is wide and run out of a flat shape, which is what this row's first reading got wrong. An upright body takes the box as it stands on the page. `LAY/shape-rules`, `LAY/textbox-rich`'s `Vertical 270`, `LAY/shape-rotation`'s `Body Rot90` and `Upright Rotated` | Done. |
| OPEN-49 | §7.1, §9.1: **a text body inside a group whose child space scales its members.** §9.1 maps a member's `a:off`/`a:ext` onto the group box, and record §3.12 measured that the mapping scales a member's geometry and not its `a:ln/@w` (OPEN-4). Neither says what it does to the member's text — its runs' `@sz` and its body's four insets. | **Neither is scaled**: the body is laid out in the box the mapping gives the member, at the sizes its runs state and with the insets its `a:bodyPr` states — the answer OPEN-4 measured for a line width, the other absolute length a member's markup carries. A scaled group therefore re-wraps its members' text in the larger or smaller box rather than enlarging or shrinking it. Implemented in `ShapeFramePainter`, which hands the layout the member's mapped box, and in `ShapeTextLayout`, which reads the sizes and the insets as stated. `LAY/group-shapes`' `Scaled Text`, at a scale of exactly 2 | Probe: record §3.12's `group-2x` and `group-2x-1y` arrangements with a one-line body at 11 pt in the member, beside the same body ungrouped; read the printed size, the first glyph's x and the baseline against the member's box. |
| OPEN-50 | §7.2: **the height of a line that holds no text.** ECMA-376 §21.1.2.2.5 sizes a line by "the point size of the largest piece of text within a line", which a line with none does not have: the line an empty paragraph is, the empty line a trailing `a:br` opens, and the line between two adjacent `a:br`s. What the markup carries there is a size for text inserted at that point — a break's `a:rPr` "sets the formatting of text for the line break so that if text is later inserted there" (§21.1.2.2.1), and `a:endParaRPr` holds "the text run properties that are to be used if another run is inserted after the last run" (§21.1.2.2.3). | **That size**: a paragraph's last line takes its `a:endParaRPr`, any other line a break ends takes that break's `a:rPr`, and 11 pt (§7.3) where neither the element nor the level states an `@sz`. Where the file states no `a:endParaRPr`, the last line takes the `a:br` before it, and the level of a paragraph that has none. A line that a line feed ends takes the run the line feed stands in. A line behind a line feed is the rest of that run: it has its size whatever the end or the break behind it states, in the font of that end or break, and in the run's own where there is none. An `a:r` without a letter counts for nothing, whatever it states; an `a:fld` without a text gives the line its size as such a rest does. The size of a break never raises a line that holds text; its font does, at the size of the text before it (§7.6). **Measured** (2026-12-30, Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheet "Spacing") for the break, the two breaks and the empty paragraph, and (2026-12-31, the same build, book "faces", sheet "Last lines") for everything else said here, on 53 bodies. Implemented in `ShapeTextLayout`; driven by `ShapeTextLayoutTests`. `LAY/textbox-rich`'s `Wrap None` ends a line with an `a:br` whose `a:rPr` states no size, so no committed body separates the readings | Probe: a line of 11 pt runs ended by an `a:br` whose `a:rPr` states `sz="2400"`; a paragraph holding only such a break; and an empty paragraph whose `a:endParaRPr` states `sz="2400"` between two of 11 pt. Read every baseline. |
| OPEN-51 | §7.2, §7.3: **a paragraph that states no `@marL` or `@indent`.** ECMA-376 §21.1.2.2.7 states both defaults — "If this attribute is omitted, then a value of 347663 is implied" for `@marL`, and −342900 for `@indent` — which would put a paragraph's first line 4763 EMU (0.375 pt) inside the body rect and every later line 27.37 pt inside it. Record §3.7 measured a paragraph stating neither (`<a:pPr algn="l"/>`, row 10, all four insets zero) printing its first line at 79.22 pt against a frame edge of 79.2 — at the edge, not 0.375 pt in. | **Both zero**: every line of a paragraph that states neither starts at the body rect's left edge — the measured first line, and the same edge for every line a wrap adds, which §3.7's single-line bodies under `wrap="none"` could not show. Implemented in `ShapeTextLayout`; driven by `ShapeTextLayoutTests`. `LAY/textbox-rich`'s `Wrap Square` and `Norm Autofit` wrap with no `a:pPr` at all | Probe: one paragraph long enough to take three lines under `wrap="square"`, stating no `a:pPr` attribute, beside the same paragraph with `marL="0" indent="0"` as the control; read each line's x. |
| OPEN-52 | §7.3: **a run's properties §7.3 does not name.** §7.3 states a run's face, size, colour ladder, `@u`/`@strike`, `@baseline`, `a:fld`, `a:br`, `a:tab` and bullets. `CT_TextCharacterProperties` (ECMA-376 Part 1 §21.1.2.3.9) holds more that changes the ink — a fill other than a colour (`a:noFill`, `a:blipFill`), `a:highlight` (§21.1.2.3.4), an underline's own `a:uLn` or `a:uFill` (§21.1.2.3.14, §21.1.2.3.12), `a:hlinkClick` (§21.1.2.3.5), `a:rtl` (§21.1.2.2.8), `@cap`, `@spc`, `@kern` and `@normalizeH` — and neither document says how any of it is drawn. Gradients, patterns, `a:grpFill`, outlines and effects of letters are measured and drawn since 2027-01-01 (§7.7). | **`a:noFill` draws no ink**: it "specifies that no fill is applied to the parent element" (§20.1.8.44), so the run's text and its rules put nothing on the page, and the run keeps its advance in the line as a run of spaces keeps its; `rendered`. **The rest are drawn as if absent and reported**, `approximated` + W4209, in two classes. *Paint*: a picture as the fill takes §7.3's ladder; a highlight is not painted; an underline's own line or fill, on a run that draws an underline, is drawn as FS-06 §8's rule in the run's colour; and a hyperlink, whose colour §21.1.2.3.5 leaves to "the generating application", is drawn in the ladder's. *Typography*: `@cap` `small` or `all` leaves the characters as stored; an `@spc` other than 0 adds no spacing; `@normalizeH` equalises nothing; and an `a:rtl` whose `@val` is true neither takes the `a:cs` face nor turns its neutral characters, `@val` being false where omitted. **Read for nothing**: `a:ea`, `a:cs` and `a:sym`, because §7.3's face is `a:latin` and FS-06 §6.4's chain chooses the face for a character it lacks; `a:hlinkMouseOver`, a pointer's hover, which prints nothing; `a:uLnTx` and `a:uFillTx`, which say the underline follows the text, as it is drawn; `@lang` and `@altLang`, because FS-06 §6 takes the language from its own itemization; `@kumimoji`, numbers in east-asian vertical text, which §7.5 draws as `vert` and reports; and `@noProof`, `@dirty`, `@err`, `@smtClean`, `@smtId` and `@bmk`, which are editing state. Implemented in `DrawingMlReader`, `ShapeTextRules` and `ShapeTextLayout`; driven by `ShapeReaderTests`, `ShapeTextRulesTests` and `ShapeTextLayoutTests`. No committed body states any of them | Probe: one text box per property, each run beside a plain control — a picture as the fill, a yellow `a:highlight`, `u="sng"` under a red `a:uLn w="38100"`, an `a:hlinkClick`, `a:rtl val="1"` over Latin text and over Arabic, `cap="small"`, `cap="all"`, `spc="500"` and `normalizeH="1"`; read each glyph's position and colour and every other path in the export. |
| OPEN-53 | §7.2: **body and paragraph attributes §7.2 does not name.** `a:bodyPr` (ECMA-376 Part 1 §21.1.2.1.1) holds `@numCol`, `@spcCol`, `@rtlCol`, `@compatLnSpc`, `@spcFirstLastPara`, `@forceAA`, `@fromWordArt` and an `a:flatTx` child; `a:pPr` (§21.1.2.2.7) holds `@marR`, `@fontAlgn`, `@rtl`, `@latinLnBrk`, `@eaLnBrk`, `@hangingPunct`, `@defTabSz` and an `a:tabLst` child. §7.2 names none of them. | **Two the standard states in full are laid out as stated**, `rendered`: `@marR` — "the text body inset and the marR attributes are additive", 0 where omitted — ends every line of its paragraph that far inside the body rect's right edge, and `@spcFirstLastPara`, false where omitted, lets the body's first `a:spcBef` and last `a:spcAft` count only where it is true. **Six are laid out as if absent and reported**, `approximated` + W4209: `@numCol` above 1 (one column is drawn); `@compatLnSpc="1"`, a spacing "decided in a simplistic manner" with no arithmetic stated (§7.2's pitch is drawn); a `@fontAlgn` of `t`, `ctr` or `b` (every run of a line sits on one baseline, which is `base`, what an absent `@fontAlgn` states — `auto` is drawn as `base` and not reported); `@rtl="1"` (the paragraph is laid out left to right); and `@eaLnBrk="0"` and `@hangingPunct="1"`, because FS-03 §8.5's breaker — UAX #14, by FS-06 §12 — reads neither: it breaks between ideographs and, by its LB13, never before a closing mark or a full stop, which are the two attributes' defaults and are not reported. **Read for nothing**: `@spcCol` and `@rtlCol`, which space and order columns that are not drawn; `@forceAA`, an anti-aliasing hint; `@fromWordArt`, a record of where the text came from; `a:flatTx`, which keeps the text out of a 3-D scene that is not drawn; `@defTabSz` and `a:tabLst`, because a tab is drawn as U+0020 (FS-06 OPEN-6), where Excel goes to a stop; and `@latinLnBrk`, because Excel divides a word wider than the box whether it is 1 or 0 (§7.2). It has a part in **Korean** (Excel 16.0.20625, 31 December 2026; one paragraph in seven widths): with `@lang` `ko-KR` a line ends at the spaces only, whatever `@eaLnBrk` says, and with `@latinLnBrk` 1, with `@lang` `en-US` or without one between any two syllables. Here it always may end between two syllables, because `@lang` is not read; a body with such a line is `approximated` + W4209. Implemented in `DrawingMlReader`, `ShapeTextRules` and `ShapeTextLayout`; driven by `ShapeReaderTests`, `ShapeTextRulesTests` and `ShapeTextLayoutTests`. No committed body states any of them | Probe: two paragraphs each with 12 pt `a:spcBef` and `a:spcAft`, under `spcFirstLastPara` 0 and 1 and under `@anchor` `t` and `b`; a right-aligned paragraph at `marR="254000"`; a body at `numCol="2"`; one at `compatLnSpc="1"` beside the same at 0; a line of 9 pt and 24 pt runs under each `@fontAlgn`; an `rtl="1"` paragraph of Latin text; a line of ideographs and one ending in a full stop that does not fit, under `eaLnBrk="0"` and `hangingPunct="1"`. Read every baseline and glyph x. |
