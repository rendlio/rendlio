# LAY/row-auto-metrics

**Exercises:** FS-03 §3.2 — auto row height: the four trigger arms, the per-cell need of step 4, the
grow-only maximum of step 5, and the two non-effects the section closes with. It is also **FS-03
OPEN-3's discovery vehicle**: the `Probe` sheet is the fonts × sizes × 1–4 lines grid that row's
task asks for.

**Registered under:** `F-LAY-row-auto` (FS-03, **M1**).

## Intent

Three sheets, because the fixture has three jobs: a grid to be measured, the section's own cases,
and one page-count A/B.

### `Probe` — OPEN-3's grid

Sixteen rows, one cell to a row, crossing four (family, size) pairs with one to four lines. The
lines are **hard LFs**, never the soft fill: the grid measures row heights, and a division that
depended on a shaped advance would make the rig compare Excel's line breaking instead.

| rows | font | lines |
|---|---|---|
| 1–4 | Calibri 8 | 1, 2, 3, 4 |
| 5–8 | Calibri 11 | 1, 2, 3, 4 |
| 9–12 | Arial 10 | 1, 2, 3, 4 |
| 13–16 | Times New Roman 12 | 1, 2, 3, 4 |

The families are FS-03 OPEN-1's own list of Normal fonts less Aptos, and the pair that matters most
is **Arial against Times New Roman**: FS-06 OPEN-2's probe record found that Excel gives those two
different heights although FS-06 §5 derives one line height for both, which is the finding OPEN-3
has to be measured against.

**`sheetFormatPr/@defaultRowHeight="6"`, and the 6 is load-bearing.** §3.2 is a *maximum* against
the base, so a probe whose rows sat at a 15 pt default would publish 15 for every combination whose
need is smaller and measure nothing. 6 pt is below the smallest need in the grid (Calibri 8 at one
line, 12 pt), so every one of the sixteen heights is the section's own output. §3.1 admits it
without comment — the stored number "is used as stored".

Each cell states its own row's description — `Calibri 11 x3`, then `line 2`, `line 3` — so a printed
page is self-describing. The label is *in* the measured cell rather than beside it: a label in a
second cell would be in a second font, and step 5's maximum would then be over two fonts, which is
exactly what the grid is holding apart.

### `Cases` — the section's own assertions

Nine rows on a sheet stating `@defaultRowHeight="15"`, three 20-character columns.

| row | markup | rule (§3.2) | outcome |
|---|---|---|---|
| 1 | wrapped prose, no `@ht` | step 2's fill divides it at `wIn`; step 3's `lines × lineHeightPt` | grows to three lines |
| 2 | `A2:C2` merged, anchor holds three LF-divided lines | step 1: "merged cells never trigger auto-height" | **stays 15 pt** |
| 3 | the same three lines, unmerged, `wrapText` cleared | step 1's LF is unconditional; row 2's control | grows to three lines |
| 4 | `shrinkToFit`, Calibri **18** | "Shrink-to-fit never affects row height" | grows to one line of the **natural** 18 pt |
| 5 | one line far wider than its column, `wrapText` cleared | "Spill never affects row height" | **stays 15 pt** |
| 6 | `ht="20" customHeight="1"`, row 1's own text | §3.1: "use it exactly, never auto-grow or shrink" | **stays 20 pt** |
| 7 | `@textRotation="45"` | step 3's `h′` from §8.6 step 2 | grows past the upright need |
| 8 | `@textRotation="255"`, four clusters | §8.6: "row auto-height need = `clusters × lineHeight`" | grows to four lines |
| 9 | one short line at the Normal font | none of the four arms fires | **stays 15 pt** |

**Rows 2 and 3 are an A/B and nothing else differs between them.** Same string, same font, same
three lines; row 2's cell is the anchor of a merged range and row 3's is not. Read the merged rule
the other way round and row 2 comes out at row 3's height, which is the one outcome §3.2 step 1's
parenthesis forecloses.

**Row 4 is the only shape that can tell two readings of step 2 apart.** §8.7 will draw that cell far
below 18 pt, and step 2 measures the cell font's *own* size; a pass that measured the shrunk size
instead would leave the row at the 15 pt default, because the shrunk line height is well under it.
A shrink-to-fit cell at 11 pt would sit at 15 pt under both readings and prove nothing.

**Row 9 is the control the other eight need.** Calibri 11's need is exactly 15 pt — §3.2's own
sanity anchor — so a row that keeps its base is a row for which all four trigger arms answered "no".
Without it, an implementation that grew every row would satisfy every assertion above.

### `Pages` — §6.3 is charged the grown heights

Twenty copies of row 1: the same wrapped prose in one 20-character column, on a sheet stating
`@defaultRowHeight="15"`. At §3.1's base they are 300 pt of an A4 body's 733.89 and cannot need a
second page for any other reason; at three lines each they are past 800 pt and cannot stay on one.
Identical rows on purpose — what the page count is being asked about is the height §6.3 was charged
for each of them, and twenty copies of one row make the two answers a multiplication rather than a
coincidence of where a break happened to fall.

## Ground truth

**FS-03 §3.2's own arithmetic over FS-06 §5's metrics, not an observation of Excel.** Every height
here is `RoundUpToMultipleOf(contentH + 1.5, 0.75)` maximised against the row's §3.1 base, where
`contentH` is step 3's three readings and `lineHeightPt` is `(ascent + descent + lineGap) /
unitsPerEm × sizePt` of the face this engine resolved. **Step 4's `1.5` and `0.75` are provisional
under OPEN-3 and may not be tuned** (`LayoutConstants.AutoRowHeightPaddingPt`,
`LayoutConstants.AutoRowHeightQuantumPt`); the assertions carry the ±0.75 pt tolerance §3.2 states
for this fixture, which is one quantum.

**The faces are this engine's, not the families the file names.** All three families the grid names
have a metric-compatible bundled face and are FS-06 §3 substitutions: Calibri → Carlito, Arial →
Liberation Sans, Times New Roman → Liberation Serif, each earning one W5002 (info). Before ADR-018
the last two were W5003 fallbacks onto Carlito and Caladea, so the grid's four rows carried three
distinct metrics; they carry four now, and the two that moved are the ones whose numbers this
fixture asserts. On the rig's
box the real families are installed and Excel measures them — which is the whole reason the grid
names families this engine cannot match.

**The `15` in `Cases` is this generator's round number, not evidence.** FS-03 §3.1 is careful here:
Excel computes `@defaultRowHeight` as a whole number of *device* pixels at the authoring display's
DPI, so an Excel-written file from a 168-dpi box stores **14.6** for Calibri 11 — measured, on eight
Excel-authored workbooks, in
[`docs/internal/oracle-probes/FS-06-open-2-row-padding.md`](../../../../docs/internal/oracle-probes/FS-06-open-2-row-padding.md).
The familiar 15 is that same model evaluated at 96 dpi and this repo holds no Excel reading of it.

## OPEN-3's discovery task — what a rig has to do with this file

FS-03 OPEN-3 asks two questions, and this fixture is the input to both. **Neither is answerable from
this repository**: both need desktop Excel, and no automated run can drive one (`LayoutConstants`'
own remarks say so). What is committed here is the probe and the documented fallback; the
measurement is the oracle front's.

### The rig ran on 2026-11-28, and the row is still open

Driver `tools/oracle-probe/fs03-open-2-3-4-5.ps1`, readings in
[`docs/internal/oracle-probes/FS-03-open-2-3-4-5.md`](../../../../docs/internal/oracle-probes/FS-03-open-2-3-4-5.md)
§5. **No constant moved, in either module**, and that is the outcome rather than a shortfall: the
first bullet of (a) below turned out to be the blocker, not merely a caution. The FS-13 §2.1 rig's
display runs at **168 dpi** — a registered field since that run (`docs/ops/oracle-rig.md` §1) — every
height Excel produced there is a whole number of device pixels at that dpi, and §3.2 step 4 is stated
on a 96-dpi grid. A padding fitted on those readings would encode that display. FS-06 OPEN-2 (a) asks
for a re-take at 100 % scaling and it is still owed.

Three things the run did establish, which is what a re-take starts from rather than repeats:

1. **A hard LF does not trigger auto-height on its own.** Sixty-four cells — and **not the `Probe`
   grid above**, which is four (family, size) pairs and would give thirty-two: the run used the
   driver's own wider workbook under git-ignored `oracle-output/` (record §6), eight pairs —
   Calibri 8/11/14, Arial 10/11, Times New Roman 11/12, Cambria 11 — at one to four lines each, run
   twice, once with `wrapText` set and once cleared. They grew in the first arm and **not one grew
   in the second**. The control is exact: two rows of the saved package thirty-two apart, one per
   arm, reference the same shared string, so the LFs are identical bytes and only the wrap flag
   differs. This contradicts §3.2 step 1's "unconditional" **and this fixture's own `Cases` row 3**,
   which asserts a row grows for LF-divided text with `wrapText` cleared. Filed as a defect against
   §3.2 step 1; not fixed in the run that found it, because the fix moves this fixture's stated
   expectation and belongs with the refit.
2. **The row is *n* whole line heights, with no additive padding.** `ht(n) = n × lineHeight` exactly,
   with a zero intercept at every size ≥ 11 pt (1–2 px at 8–10 pt). So whatever padding Excel applies
   is *inside* its line height rather than added to it, and step 4's additive `contentH + 1.5` is not
   the shape — which is a finding about the formula's form, independent of the dpi that blocks its
   value.
3. **No metric table reproduces the line heights.** A forty-cell sweep (four families × ten sizes)
   defeats `ceil(lineSpacing/upem × pt × dpi/72)` with a per-family constant, GDI's
   `tmHeight + tmExternalLeading`, and `tmAscent + tmDescent`. The second bullet of (a) below is
   confirmed and sharpened: Arial and Times New Roman differ at **eight of ten** sizes though both sum
   to 2355 over a 2048 em, while **Arial and Cambria agree at nine of ten** though their tables differ
   in every field. The eventual form is a measured per-family table, not a formula.

The `defaultRowHeight` Excel wrote on that rig is **14.6 pt** (34 device px). FS-06 §5's 15.0 pt is
the same model at 96 dpi and stays, as that section already says, predicted rather than observed.

**(a) The row-extent diff.** Print `Probe` to PDF from desktop Excel and measure each of the sixteen
rows' printed extents. Compare against §3.2's `need` for the same (family, size, lines) — computed
with the *real* families' hhea metrics, not this engine's substitutes. The three things to record
per row are the measured extent, the extent §3.2 predicts, and the difference; the row closes when
the difference is explained by a padding, a quantum and a line-height formula that fit **every** row
of the grid. Two findings already on record bear on what "fit" can mean:

- Excel stores and computes in **device pixels at the authoring display's DPI**, so a padding fitted
  on readings from a scaled display encodes that display. FS-06 OPEN-2's sweep box was at 168 dpi
  and read Calibri 11 pt as 14.6, not 15.0.
- Excel gives **Arial and Times New Roman different heights** although FS-06 §5 derives one line
  height for both, so no additive padding can be exact across families. Rows 9–12 and 13–16 are that
  pair, at the sizes OPEN-1's list names.

**(b) The trust-rule diff.** §3.1 trusts a stored `@ht` as a minimum on the argument that
Excel-written files carry Excel's own computed heights while generator-written files omit `@ht`
entirely. Validating it needs the *corpus* rather than this fixture: run the generator-written
corpus — the files with no `@ht` at all — through Excel, record the heights Excel computes for them,
and diff those against §3.2's. A disagreement there is a defect in the fallback formula; a
disagreement on the Excel-written half would be a defect in the trust rule itself.

**Both halves move together with FS-06 OPEN-2.** §3.2 step 4's padding is FS-06 §5's `ROW_PADDING_PX`
in this module's units (`1.5` pt = 2 px), and FS-03's OPEN-3 row says the two rows "want closing in
one edit". A refit must move both modules.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `RowAutoFixtures.Workbook()` in
`tests/Rendlio.Layout.Tests/RowAutoFixtures.cs`, rewritten only under `RENDLIO_WRITE_FIXTURES=1`.
Eight parts, no theme part, `CT_Worksheet`'s required sequence — see
[`col-width-mdw/README.md`](../col-width-mdw/README.md#provenance).

Five fonts: Calibri 11 is font 0 and therefore the Normal style's, which keys the sheet's MDW to the
Calibri 11 row of FS-03 §2.1 step 2's calibration table; the other four are the three remaining grid
entries and the 18 pt Calibri the shrink-to-fit row states. Every hard break is written as the numeric character reference `&#10;`,
for the reason [`wrap-hard-lf/README.md`](../wrap-hard-lf/README.md) gives: a literal U+000A inside
an element is subject to XML's own line-ending normalization and a character reference is not.

### Desktop Excel's verdict

Recorded in [`spec/excel-verdicts.json`](../../../excel-verdicts.json) against the committed bytes.
**What was observed, and only that:** `fixture-verdicts probe` opened these bytes in desktop Excel
and the package loaded with no repair prompt. **Nothing was read back out of Excel** — every height
this fixture asserts is FS-03's arithmetic rather than an Excel reading, and reading Excel's own row
extents off these bytes is OPEN-3's rig work, described above.

Nothing in the package is out of contract: inline strings carrying `&#10;`, a single `mergeCell`, a
small `@defaultRowHeight`, `@textRotation="45"` and `@textRotation="255"` are all ordinary
`SpreadsheetML`.

## Assertions

`tests/Rendlio.Layout.Tests/RowAutoMetricsFixtureTests.cs`, over the `SheetGrid` §3.2 produces —
which is the artefact the section is about, and the one a page slice is cut from:

1. **The sanity anchor**: Calibri 11's `lineHeightPt + 1.5` is 14.9 within a quantum and its `need`
   is exactly 15.0, which is `Probe` row 5's height.
2. **Every probe row** is `lines × lineHeightPt + 1.5` within ±0.75 pt, is grown above the 6 pt base,
   and sits on step 4's whole-pixel lattice.
3. **The nine cases**, each against the outcome its table row states, with its premise read out of
   the parse or the report first — that row 2's range really is merged and row 2's cell really is
   its anchor, that §8.7 really applies to row 4, that row 5 really spilled, that row 7 is angled
   and row 8 stacked.
4. **The page count** on `Pages`, both ways: two pages through the engine, and one page when the
   same sheet is paginated with §3.2's measurement withheld.
5. **`F-LAY-row-auto`** is recorded once per grown row and for no other row.
6. **No `W3xxx`**: §3.2 defines no warning row in FS-03's table and none may be invented. The two
   warnings this fixture does raise are FS-06's W5003s, from the two families no bundled face is
   metric-compatible with.
7. **Two runs over the workbook serialize alike** — FS-03 §1's determinism, which bears here because
   §3.2 measures every candidate cell through a second §8 pass.

`tests/Rendlio.Layout.Tests/RowAutoFixtureRegeneration.cs` holds the committed bytes to the
generator, every declared `cellXfs` index to what the real FS-01 style read resolves, and the probe
grid to the families, sizes and line counts OPEN-3's task names.

## Expectation at this milestone

**There is no `expected.ir.json`, and it is a waiver rather than a deferral** — FS-03's fixture table
marks this row *(assertions)*. §3.2 step 4 is provisional under OPEN-3 and the FS states this
fixture's expectation as a tolerance, "within ±0.75 pt"; a golden is a byte comparison and cannot
carry one. The targeted assertions above are the expectation, and they are over the row heights
themselves rather than over the baselines a golden would pin them through.

No W-code: FS-03 §3.2 defines no `W3xxx` row. The occurrences are `F-LAY-row-auto` (`rendered`, once
per grown row), together with the ones §8 records for the cells this workbook draws —
`F-LAY-rotation` `unsupported` for the angled cell, `F-LAY-shrink` for the shrunk one, `F-LAY-spill`
for the one §8.8 let out of its column, and `F-LAY-wrap` for the wrapped ones.
