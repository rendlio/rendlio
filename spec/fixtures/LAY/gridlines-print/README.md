# LAY/gridlines-print

**Exercises:** FS-03 §7 — printed gridlines: which edges are drawn, the two rules that suppress one,
the zero-extent clause, and the honest flag `printOptions/@headings` earns until M4.

**Registered under:** `F-LAY-gridlines` (FS-03 — "printed gridlines", M1) and `F-LAY-headings`
(FS-03 — "printed row/col headings", M4).

## Intent

Six A4 portrait sheets over the same block — `B2:E5`, four 48-pt columns by four 15-pt rows, one
`x` per cell and nothing anywhere else — differing only in their `printOptions` and their styling.
No sheet states a print area, so §7's body region is §4.2's used range, `A1:E5`: it begins at `A1`,
and Excel's lines run round the empty first row and column too.

The body origin is the Normal margin corner `(50.4, 54)` pt, so the range's boundaries are
`x ∈ {50.4, 98.4, 146.4, 194.4, 242.4, 290.4}` and `y ∈ {54, 69, 84, 99, 114, 129}` — every number
below is a prefix sum a reader can check by hand.

| sheet | `printOptions` | styling | `line` ops |
|---|---|---|---|
| `Plain` | `gridLines="1"` | none | **60** gridlines (6 × 5 horizontal + 5 × 6 vertical) |
| `Borders` | `gridLines="1"` | `C3` states `thin` on all four sides, in `#C00000` | **56** gridlines + **4** borders |
| `Fills` | `gridLines="1"` | `C3` states a solid `#FFF2CC` fill | **56** gridlines |
| `Hidden` | `gridLines="1"` | row 4 and column D are hidden **and** filled | **48** gridlines |
| `Off` | *(no element)* | none | **0** |
| `Headings` | `headings="1"` | none | **0**, plus `W3007` |

### `Borders` and `Fills` remove the same four edges by different rules

§7 suppresses a gridline "(a) where a border (any style ≠ none, incl. CF borders) paints that edge,
or (b) where either adjacent cell has an effective fill". `C3`'s four edges are the horizontal edges
at `y = 84` and `y = 99` over `x ∈ [146.4, 194.4]` and the vertical edges at `x = 146.4` and
`x = 194.4` over `y ∈ [84, 99]`. Both sheets lose exactly those four, so their **gridline** sets are
identical and only layer 5 tells them apart — which is the point: the two rules are separate
sentences in §7 and either one alone must be enough.

`C3` is an interior cell, so each of its four edges is shared with a neighbour that states nothing.
That is deliberate too: a suppression rule that looked only at one side of an edge would still pass
on a boundary cell.

### `Hidden` is FS-03 OPEN-32's reading, in both directions

§7 closes with "edges adjacent to hidden rows/cols with zero extent don't exist", which reads two
ways. Implemented as **an edge exists iff its own entry has extent** — a horizontal edge needs its
column's width, a vertical edge its row's height — and a suppressor has to paint ink, so a hidden
cell suppresses nothing. This sheet pins both halves at once, and the row and the column are
**filled** so that the second half cannot pass by accident:

- Column D is hidden, so the six horizontal edges over it are gone: **24** horizontal ops
  (6 edge-rows × 4 columns), and D's zero width puts its two boundaries onto `x = 194.4`.
- Row 4 is hidden, so the six vertical edges over it are gone: **24** vertical ops
  (4 rows × 6 boundaries).
- The two horizontal edge-rows that now coincide at `y = 99` — row 3's bottom and row 4's bottom —
  are **both** drawn, four ops each, although row 4 is filled. The two vertical boundaries that
  coincide at `x = 194.4` are both drawn, although column D is filled.

The other reading — that an edge *adjacent to* a hidden entry does not exist — would delete both
members of each coincident pair and leave a gap in the grid where two visible entries meet. It would
also disagree with `BorderLayer`, which draws a hidden row's top and bottom as two coincident edges
(FS-03 §9.3 and that type's own remarks), so a border would be painting across a seam this layer had
decided did not exist.

### One `line` op per edge — FS-03 OPEN-34

§9.3 step 3 coalesces collinear border edges "with identical style+color into single `line` ops" and
FS-08 §5 repeats the note on layer 5 alone; §7 says "drawn as `line` ops on every interior and
boundary cell edge" and neither document states coalescing for layer 2. Implemented as written, so
`Plain`'s 60 ops are its 60 edges and the golden is a direct reading of the suppression rules rather
than of a run-length encoding of them. Every gridline is the same opaque solid stroke, so nothing
about the printed page turns on it; the row is filed as a wording decision.

The `Borders` page shows the layer order the same way: its 56 gridlines (layer 2) all precede its
four `#C00000` strokes (layer 5), which is FS-03 §12 and FS-08 §5.

### `Headings` is the honest flag, not a band

§7 puts the row-number and column-letter band at **M4**: "until then: feature `F-LAY-headings`
reported `unsupported`, `W3007`, exit code path 2 per FS-10". The **band** therefore draws nothing at
all and reserves no space, and the deliverable is the pair of report entries; the sheet's own cells
still print, so its page is §12's layer 1 and layer 6's 16 `text` ops — one per declared cell — with
no band around them. `@gridLines` is deliberately absent from that sheet — it carries `headings="1"`
alone — so layer 2 contributes nothing there and its page carries no `line` op, which keeps the two
halves of §7 separable.

### What is deliberately absent

- **No merged range.** §7 states no rule for one and `SheetFills` reads each member's own effective
  format; that reading is FS-03 **OPEN-33** and belongs with the fixture the row's discovery task
  asks for, not here.
- **No conditional formatting.** §7's rule (a) says "incl. CF borders"; what a rule's fill does to the
  gridlines is `Rendlio.Layout.Tests.CfPageTests`' subject.
- **No `gray125` cell.** The pattern is in the `fills` table because Excel always writes it, and it
  *paints* under FS-01 §6.5 — a cell using it would suppress a gridline for a reason this fixture is
  not about.
- **No second page.** Every sheet is one page, so §9.3 step 5's both-pages rule and §6.1's title band
  (FS-03 OPEN-30) stay out of the golden.

## Ground truth

**None of the geometry is an Excel measurement, and none is needed.** §7 states which edges are
drawn and §4.2 states the region; the coordinates are those rules over this block, and every number
in the table above is a prefix sum of 48 pt columns and 15 pt rows from `(50.4, 54)`.

**The colour and the width are FS-03 OPEN-5's**, not this fixture's: `LayoutConstants.GridlineRgba`
= sRGB (0, 0, 0) and `LayoutConstants.GridlineWidthPt` = 0.75 pt. The measurement that settles them
is `LAY/grid-color`'s and it reported on **2026-11-28**
(the unpublished oracle-probe record FS-03-open-2-3-4-5
§3), moving the colour from the provisional grey to black and leaving the width where it was; this
golden was re-baselined in that same change and in one place. Nothing here may be tuned to make a
rendered page look better.

## Excel verdict

**Desktop Excel opens it** — build 16.0.20326, recorded in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) and obtained by handing the committed
bytes to `tools/fixture-verdicts -- probe`. Nothing in the package is out of contract:
`printOptions` sits in `CT_Worksheet`'s sequence between `sheetData` and `pageMargins`, `cols`
between `sheetFormatPr` and `sheetData`, each `border` states its children in `CT_Border`'s own
sequence (`left`, `right`, `top`, `bottom`, `diagonal`) and each `patternFill` states `fgColor`
before `bgColor` — the sequence errors that put `STY/borders-all-styles` on `refuses-undeclared`
(`spec/fixtures/README.md` §3).

## Assertions

`tests/Rendlio.Layout.Tests/GridlinesPrintFixtureTests.cs`, over the model FS-01 builds from the
committed bytes, plus the golden below:

1. `Plain` draws all 60 edges of `A1:E5` and none outside it, and every op is
   `LayoutConstants.GridlineRgba` at `LayoutConstants.GridlineWidthPt`, solid.
2. `Borders` draws 56 gridlines: `Plain`'s set less `C3`'s four edges, and those four are exactly the
   ones its four border strokes paint.
3. `Fills` draws the same 56 gridlines as `Borders` and no border stroke at all.
4. `Hidden` draws 48: 24 horizontal (none over the hidden column) and 24 vertical (none over the
   hidden row), with both members of each coincident pair present although the hidden row and column
   are filled.
5. `Off` draws none, and records no `F-LAY-gridlines` occurrence — the control arm for every count
   above.
6. `Headings` draws none, raises exactly one `W3007` located at the sheet, and records
   `F-LAY-headings` `unsupported`; `Off` raises neither.
7. `F-LAY-gridlines` is `rendered` once for each of the four sheets that state `@gridLines`, and the
   run raises no other warning.
8. Two runs over the same bytes produce byte-identical canonical IR (FS-00 §3 R4).

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `GridlineFixtures.Workbook` in
`tests/Rendlio.Layout.Tests/GridlineFixtures.cs` from the `Rendlio.Model` records the fixture is
declared as, so the workbook and the asserted model cannot come apart. Eleven parts (six
worksheets), no theme part (`spec/fixtures/README.md` §3), Normal font Calibri 11, packed **stored**
(§4); `GridlineFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces` compares the
committed bytes against the generator on every run, and
`GridlineFixtureRegeneration.The_parsed_workbook_is_the_declared_one` compares the parse against the
declaration sheet by sheet. Regenerate with

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --filter FullyQualifiedName~GridlineFixtureRegeneration
```

which rewrites `input.xlsx` and `expected.ir.json` together; re-probe `spec/excel-verdicts.json`
afterwards.

## Expectation at this milestone

`expected.ir.json` is the canonical IR (FS-08 §6) of the workbook as laid out today: six pages, each
FS-03 §12's layer 1 — the white page background — then the `save`/`clipRect(printable body)`/
`restore` frame, holding layer 2 (§7's gridlines), layer 3 (§12's cell fills), layer 5 (§9's
borders) and layer 6 (§8's cell content), and nothing else. The cells' `x` contents are drawn: 89
`text` ops for the workbook's 96 content cells, sixteen on every page but the `Hidden` sheet's,
whose hidden row and hidden column account for the other seven. Layer 4 holds data bars and
sparklines, and this workbook states none. Layer 7 — §14's drawing frames — is wired, and draws
nothing here: this workbook anchors no frame.

**Layer 3 is one op here, and where it is not is the point.** Since RE-657 the `Fills` sheet's amber
appears: a single `fillRect` at `(146.4, 84)` sized `48.12 × 15.12`, `#fff2ccff` — `C3`'s own cell
rect and the 0.12 pt Excel's fills run on to the right and down (FS-03 §12), the sheet's only cell
whose effective fill paints. It sits after that page's last gridline and before its
first `text` op, which is §12's layers 2, 3, 6 in order over a page that carries all three, and the
four gridlines the fill suppresses are still missing beside it: rule (b) and layer 3 read one
resolution (`SheetFills`), so the ink and the suppression cannot disagree. The `Hidden` sheet fills
its hidden row 4 and its hidden column D and contributes **no** `fillRect` at all — both are 0 pt
(§2.4, §3.1) and paint nothing (§3.3), which is the same zero-extent reading §7's own clause takes
there (FS-03 OPEN-32).

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** with the same `unsupported` entry the
conversion reports — `F-LAY-headings`, count 1, located at the `Headings` sheet. FS-09 §5's
print-settings classification is what reaches it without a page: `printOptions/@headings` is an
attribute a producer wrote into the worksheet part, and §7's decision not to draw a band is taken
from that attribute alone. `W3007` comes with it, at the same sheet.

Before RE-1458 this workbook diagnosed **exit 0** and converted **exit 2**, which is two verdicts for
one file — the silence FS-00 §7 calls a defect, and the reason FS-09 §4 gives diagnose's exit 2 one
meaning. `tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` drives both verbs over this
workbook and every other committed fixture, so the two rungs cannot part again unannounced.
