# LAY/grid-color

**Exercises:** FS-03 §7 — **OPEN-5 discovery**: the printed gridline's RGB and stroke width.

**Registered under:** `F-LAY-gridlines` (FS-03 — "printed gridlines", M1).

## Intent

The smallest workbook that makes Excel print a gridline, so that a print-to-PDF of it can be sampled
for one colour and one width with nothing else in the way. One A4 portrait sheet, `A1:C3`, one `x`
per cell, `printOptions gridLines="1"`, Normal margins, Calibri 11, default column widths.

Everything the sampling needs is a **negative**: no fill, no border, no merged range, no conditional
formatting, no print area, no second sheet. Under §7 a fill or a border would suppress the very edges
being measured (rules (a) and (b)), and anything that paints would sit on top of one — so the twelve
horizontal and twelve vertical edges of the block come out as 24 identical strokes, and the PDF's
stroke-colour and line-width objects have exactly one value each to read.

## Ground truth — OPEN-5

> **OPEN-5** — Printed gridline RGB and stroke width. *Discovery task:* Fixture LAY/grid-color: print
> to PDF from Excel, sample stroke color/width objects.

**The task has been run** — 2026-11-28, on the FS-13 §2.1 rig, by
`tools/oracle-probe/fs03-open-2-3-4-5.ps1`. It is kept here in full because it is what the record
below has to be checked against, and because a re-take on the pinned build still owes every step.

The task, in the terms this fixture is built for:

1. Open `input.xlsx` in desktop Excel and print the sheet to PDF (Microsoft Print to PDF, or Save as
   PDF — record which, and the Excel build). *Done: `ExportAsFixedFormat` (Save as PDF), build
   16.0.20326.20144, with `Application.MapPaperSize` forced off — left on, it rescales an A4 sheet
   onto the printer's Letter and every number below is read through a ~4 % anisotropic scale.*
2. Open the PDF's content stream and read the stroke operators for the grid: the colour operand of
   the `RG`/`SC` that precedes them and the operand of the `w` that sets the line width. Sample at
   least one horizontal and one vertical edge, and one interior and one boundary edge, so that a
   colour or width that differs between them is not averaged away.
3. Record the sampled sRGB triple and the width in points, with the Excel build and the print driver,
   in an oracle-probe note under `docs/internal/oracle-probes/`.
4. Move the two constants in one edit and amend FS-03 §7's provisional sentence and the OPEN-5 row.

**Two values, one measurement — and it settled them differently.** §7 used to state them together
("Color: provisional **sRGB (128,128,128)**, width **0.75 pt** (1 px), solid") and `LayoutConstants`
held each remarking that the other moved with it. The rig ran on **2026-11-28**
([`docs/internal/oracle-probes/FS-03-open-2-3-4-5.md`](../../../../docs/internal/oracle-probes/FS-03-open-2-3-4-5.md)
§3) and split the pair:

- **The colour moved.** All twenty-four paints these committed bytes produce in Excel's own PDF —
  twelve strokes and twelve fills — carry `0 G` / `0 g`. **Excel prints gridlines black.** The grey
  that shipped is the colour Excel draws gridlines *on screen*.
- **The width did not.** The fill under each stroke is 0.12 pt thick in both axes, which is one
  pixel at the 600-dpi printer the export went through — so `1 px` is the rule and 0.75 pt is that
  rule on FS-00 §6's 96-dpi grid.

**The control is what makes the colour a measurement.** A reader that could not resolve grey would
report a grey gridline as black and look exactly like this. So the probe's companion workbook fills
cells with colours known to the byte and reads them back in the same run: sRGB (128,128,128) →
`0.502 g`, (217,217,217) → `0.851 g`, (255,0,0) → `1 0 0 rg`, black → `0 g`. The instrument sees
grey. The gridlines have none.

**What ships:** sRGB (0, 0, 0), opaque, at 0.75 pt, solid — spelled once in
`LayoutConstants.GridlineRgba` and `LayoutConstants.GridlineWidthPt` and read from there by the one
emission site (`GridlinePage.Stroke`). Neither may be tuned for any reason other than a further
reading: nudging one to make a rendered page look better would replace a measured number with an
invented one, and every golden would then agree with the guess (CONTRIBUTING.md's first hard rule).

**One thing the reading found that §7 does not model.** Excel redraws the four outer edges of the
printed block at **8 device pixels** (0.96 pt on that export), just outside the thin gridline on the
same edge — on this fixture's page and on every probe page. Nothing here emits it. It is recorded in
§3.3 of the probe record as a gap rather than absorbed into the rule.

## Excel verdict

**Desktop Excel opens it** — build 16.0.20326, recorded in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) and obtained by handing the committed
bytes to `tools/fixture-verdicts -- probe`. It has to: a workbook the oracle cannot open is a probe
fixture that cannot be probed. `printOptions` sits in `CT_Worksheet`'s sequence between `sheetData`
and `pageMargins` and `@gridLines` is an ordinary boolean; nothing in the package is out of contract.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `GridlineFixtures.Workbook` in
`tests/Rendlio.Layout.Tests/GridlineFixtures.cs` from the `Rendlio.Model` records the fixture is
declared as. Six parts, no theme part (`spec/fixtures/README.md` §3), packed **stored** (§4);
`GridlineFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces` compares the
committed bytes against the generator on every run. Regenerate with

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --filter FullyQualifiedName~GridlineFixtureRegeneration
```

then re-probe `spec/excel-verdicts.json`. **A regeneration invalidates any measurement already taken
against these bytes** — the sampled values belong to the file whose `sha256` the ledger records, so
an oracle-probe note has to name that digest.

## Expectation at this milestone

**There is deliberately no golden `expected.ir.json`, and that is not a gap.** This fixture's ground
truth is a measurement of Excel's own print, which no run of this engine can produce; a golden here
would pin the provisional constant to itself and would agree with any change to it, which is the
opposite of what a discovery fixture is for. Its executable expectation is
`tests/Rendlio.Layout.Tests/GridColorFixtureTests.cs`:

1. The workbook is still the shape the rig needs — one sheet, `@gridLines` set, `@headings` absent,
   no merged range, no `cols` span, and every cell on the plain `xf`.
2. Laying it out produces exactly 24 `line` ops, every one of them
   `LayoutConstants.GridlineRgba` at `LayoutConstants.GridlineWidthPt`, solid — so the day the rig
   reports, the only edit is the constant.
3. This README still states the OPEN-5 task and the shipped fallback, with the numbers read off
   `LayoutConstants` rather than typed, so a constant that moved without this file following fails
   rather than passing quietly.
