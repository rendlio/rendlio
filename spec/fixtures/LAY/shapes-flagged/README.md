# LAY/shapes-flagged

**Exercises:** FS-03 §14's report pass — one `features[]` occurrence per anchored frame, for each
of the DrawingML constructs the six ids name. Since RE-1162 phase 4a the grade is no longer one
thing: a frame layer 7 draws earns what FS-19 §2–§6's rules give it, and a frame nothing paints
keeps the status that is not `rendered` this fixture was written for.

**Registered under:** `F-LAY-shape`, `F-LAY-textbox`, `F-LAY-connector` and `F-LAY-group-shape`
(FS-03 §14). Four of the six ids RE-784 minted; the other two have their own directories
([`form-control-flagged`](../form-control-flagged/README.md),
[`smartart-flagged`](../smartart-flagged/README.md)), because a control and a diagram each need
parts behind them that would make this package about something else.

## Intent

Twenty-one of RE-663's 328 admitted workbooks carry `xdr:sp`, and until RE-784 the registry had no
id that could say so: a rectangle, a text box, an arrow and a group all vanished from the output
with the report claiming exit 0. This is the workbook that makes that a failing assertion rather
than a paragraph.

Its subject is **not** a rectangle. [`LAY/drawing-extent`](../drawing-extent/README.md) is the
fixture about anchor geometry — its grid is stated so every number in it is arithmetic — and this
one states no column width at all, because no assertion here is about one. What it states is six
frames and what the report owes each of them.

## The frames

`xl/drawings/drawing1.xml`, one sheet `Shapes`, every anchor a `twoCellAnchor` and every frame
named. Document order, which is the order the file paints in:

| # | markup | `@name` | id | status |
|---|---|---|---|---|
| 1 | `xdr:sp`, `prstGeom prst="rect"` | `Rectangle 1` | `F-LAY-shape` | `rendered` |
| 2 | `xdr:sp`, `prstGeom prst="roundRect"` | `Rounded Rectangle 2` | `F-LAY-shape` | `rendered` |
| 3 | `xdr:sp`, **`cNvSpPr txBox="1"`**, a run of real text | `TextBox 3` | `F-LAY-textbox` | `rendered` |
| 4 | `xdr:cxnSp` | `Straight Arrow Connector 4` | `F-LAY-connector` | `rendered` |
| 5 | `xdr:grpSp` holding **two** members | `Group 5` | `F-LAY-group-shape` | `rendered` |
| 6 | `xdr:sp`, `prstGeom prst="rect"`, **`cNvPr/@hidden="1"`** | `Rectangle 8` | `F-LAY-shape` | **`skipped`** |

**RE-1162 phase 4a moved five of these six rows, and changed the grade of four.** Layer 7 draws an
`xdr:sp`, an `xdr:cxnSp` and an `xdr:grpSp` now (FS-19 §11), so rows 1, 2, 4, 5 and 6 are written
by `Rendlio.Layout.ShapeFramePainter` rather than by the pre-render pass, at the grade §2–§6's
rules earn. Four of them move from `unsupported` to **`rendered`**: each states an `a:prstGeom` and
no fill, no `a:ln` and no `xdr:style`, so FS-19 §4's last row and §5's fourth give it no fill and no
line — which is exactly what is drawn. Row 6 changed hands and kept its grade, because §10.2 draws
a hidden frame either way. Row 3 stayed with the pre-render pass until **RE-1162 phase 5 moved it
too**: FS-19 §7 lays the text box's body out, it states one run of plain text in the default insets
and nothing §7's rules approximate, so the layer writes it `rendered`. A convert-mode report drops
`rendered` (FS-09 §3), so what one says of these frames now is row 6 alone — the hidden
rectangle's `skipped`. **The diagnose's exit code moved from 2 to 0 with it**: the one frame nothing
draws is hidden, and `skipped` is not a fidelity loss (FS-03 OPEN-50). A `diagnose` reports all six
at the same grades a conversion earns — §2–§6's since RE-1434 and §7's since phase 5, both without a
page (FS-09 §5) — and it is the one mode whose report keeps the five `rendered` rows.

Four things in that table are the fixture's actual claims rather than its contents.

**Two rectangles, not one.** Two `xdr:sp` at different preset geometries, so neither is a copy of
the other and a pass that reported one occurrence per id per sheet — which every single-shape
fixture would accept — had to be red here. Since RE-1162 phase 4a the pair's occurrences are
`rendered`, which FS-09 §3 drops from a convert report and a diagnose keeps — so since RE-1434,
which gave a diagnose layer 7's grade, the per-frame count is read off this package again:
`F-LAY-shape` `rendered` count **3**, the two rectangles and frame 3's outline, which is FS-19
§11's "a shape with text is one `F-LAY-shape` **and** one `F-LAY-textbox`".

**The text box differs from the shapes by one attribute.** FS-03 §14's table splits `xdr:sp` on
`cNvSpPr/@txBox` and on nothing else. Frames 1, 2 and 6 carry a bare `<xdr:cNvSpPr/>` and frame 3
carries `txBox="1"`; everything else about them is the same preset `rect` geometry. So the
`F-LAY-textbox` occurrence is attributable to that attribute and to nothing in the markup around
it. (`DrawingReaderTests.A_shapes_kind_is_decided_by_its_txBox_attribute` covers the other
`xsd:boolean` spellings, which a fixture cannot hold four of without becoming a table of them.)

**The group holds two members and is one occurrence.** A group's anchor is the only one the markup
states, so a group is one anchored frame however many shapes are inside it. Two members rather than
one, because a single-member group would pass a reader that counted members instead of frames. The
members are a `rect` and an `ellipse` and neither is separately reported.

**The hidden frame is why the fixture can tell the two statuses apart.** FS-03 **OPEN-50** gives a
frame carrying `cNvPr/@hidden` no cell coverage — Excel does not show it and it extends nothing —
so §14 records it `skipped` rather than `unsupported`: a frame that would not have printed is not a
fidelity loss. It is the sixth of six, so a reader that stopped early would lose it, and it is the
*only* `skipped` entry in the package, so a reader that treated every frame as hidden would put a
`skipped` row under every id. Since RE-1162 phase 5 the exit code cannot tell that reader from the
truth, and the count of `skipped` entries can. A `diagnose` ends at 0 either way, and a conversion at 1: without a
style part the font is Aptos Narrow (FS-01 §6.4), which is not bundled (W5001).

## Provenance

Generated by `tests/Rendlio.Ooxml.Tests/DrawingFlaggingFixtures.cs`, packed **stored**
(`ZipBuilder.BuildStored`), so the committed bytes are a pure function of that file (FS-00 §3 R4).
Every `xdr:sp` and `xdr:cxnSp` carries a full `xdr:spPr` with an `a:prstGeom`, because `CT_Shape`
requires it and a package whose shapes omit a required child is one desktop Excel repairs.

## Excel verdict

`opens`. Observed in desktop Excel **16.0.20326** by a `tools/fixture-verdicts -- probe` run, and
read back over COM: the sheet is `Shapes` and it carries **six shapes**, in the order above, with
`TextBox 3` reported as `msoTextBox` and `Group 5` as `msoGroup`. Two of those readings are the
ones worth having — Excel agrees that the `txBox` attribute makes frame 3 a text box, and that the
group is one object and not two — and the hidden `Rectangle 8` is present in the collection, which
is what makes "read, and deliberately `skipped`" a claim about a frame Excel really loaded.

One honest note: Excel reports `Straight Arrow Connector 4` as `msoAutoShape` rather than as a
connector, because the fixture gives it a `straightConnector1` preset geometry without the
`a:stCxn`/`a:endCxn` attachment a drawn connector carries. The markup is an `xdr:cxnSp`, which is
what FS-03 §14 keys `F-LAY-connector` on, and that is the element this engine reads. Nothing in the
directory claims an Excel connector classification.

## Assertions

`tests/Rendlio.Engine.Tests/DrawingFlaggingFixtureTests`, over **both** pipelines — a diagnose for
every row, which since RE-1434 includes the rows layer 7 writes (FS-09 §5), and a conversion beside
it for what the drawing pipeline itself reports:

- on the diagnose, layer 7's grades for all six: `F-LAY-textbox` `rendered` count **1** — row 3's
  body — `F-LAY-shape` `rendered` count **3**, `F-LAY-connector` `rendered` **1**,
  `F-LAY-group-shape` `rendered` **1** and `F-LAY-shape` `skipped` **1**;
- on the conversion, `F-LAY-shape` `skipped` count **1**, which is what FS-09 §3's convert-mode
  filter keeps of the rows the layer writes — and the diagnose's row for it is the same row, at the
  same count, location and detail;
- every location of every reported frame names sheet `Shapes`;
- the text box's location is `(Shapes, J2, "TextBox 3")` — all three of FS-09 §2's components, and
  an A1 cell that would be `A1` under an off-by-one in the 0-based → 1-based conversion. The layer
  composes it through `DrawingFrames.Locate`, the same function the pre-render pass calls for the
  kinds it still reports;
- exactly one `skipped` entry in the whole of the conversion's report, and it is `Rectangle 8`;
- two conversions of this package serialize to the same report;
- exit **0** on the diagnose, FS-09 §4's `success` rung: every frame is drawn at `rendered` but the
  hidden one.

## Expectation at this milestone

All four ids are **M1S**, and `spec/features.yaml` still says so: what RE-1162 phases 4a and 5 moved
is where the occurrence is written and at what grade, not the milestone the registry carries. Phase 6
is the front that takes `F-LAY-shape` and `F-LAY-textbox` to `M1`. What must not happen quietly is
an entry disappearing: a construct that stops being reported by the pre-render pass has either
started being drawn — in which case the layer owes the occurrence, in a diagnose as much as in a
conversion (FS-19 §11) — or has been lost, and the two look identical in a report that has gone
silent. The rows above are what force the difference to be a deliberate edit.
