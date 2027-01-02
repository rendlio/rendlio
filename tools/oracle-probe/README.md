# oracle-probe — FS-13 §2 Excel oracle drivers for open decisions

Dev-time drivers that ask **real desktop Excel** what it does, for open decisions the FS may not
answer by inference (`docs/DEVELOPMENT.md` §5, clean-room rule: oracle rig or nothing). They
ship nothing, they are never referenced from `src/`, and no gate depends on them. Their output is
pasted into the probe record they were run for; the drivers are committed so the next contributor can
re-derive that output instead of trusting it.

**Decisions measured so far:** FS-04 **OPEN-9** (classic-only `dataBar` defaults, resolved
2026-10-07) — record: the unpublished oracle-probe record FS-04-open-9.
FS-06 **OPEN-2** (default-row-height padding across Normal-font sizes, measured 2026-10-20, **still
open**) — record: the unpublished oracle-probe record FS-06-open-2-row-padding.
FS-04 **OPEN-1, 2, 4, 5, 6, 7, 8** (mixed-class ordering, reversed `between`, duplicate keying,
`top10` percent rounding, the automatic data-bar axis, icon glyph metrics, a degenerate colour
scale — all seven resolved 2026-10-20) — record:
the unpublished oracle-probe record FS-04-open-1-8.
FS-04 **OPEN-3**, **OPEN-11** and **OPEN-13** have inputs in that family and are deliberately **not**
measured here: all three are queued to the FS-13 rig, and the driver's `display`/`export` verbs skip
them — `Show-Queued` prints why at the end of either verb. OPEN-3 and OPEN-11 were dispatched on
2026-11-02 together with **OPEN-17**, and refused: FS-13 §2.1's rig had not been commissioned, so
there was no machine entitled to answer them. Record:
the unpublished oracle-probe record FS-04-open-3-11-17.
**OPEN-13 is in no refusal record**: its input was authored later (RE-1179) and no run has ever been
dispatched for it, so what it waits on is a run rather than a machine —
[`spec/fixtures/CF/open-13-x14-cfvo-twin/README.md`](../../spec/fixtures/CF/open-13-x14-cfvo-twin/README.md)
states its question and its read-out.
**FS-02's whole list of number formats** was read on 2026-12-29 in Excel 16.0.20625 with `en-US` settings,
by `fs02-number-formats.ps1`, and the engine compared with it cell by cell: `spec/excel-strings/` holds the
answers. That settled OPEN-1, 2, 4, 7, 9 to 11 and 13 to 24. The eras, calendars and numerals of other languages
followed on 2026-12-30 and 31, in the same driver. What the next paragraph says of the runs that
were refused is history for those rows.
FS-02 **OPEN-1, 2, 3, 5, 6, 7, 8, 9** went the same way: dispatched on 2026-11-06 behind a
dependency edge whose premise was that a pinned rig existed by then, and refused for the same
reason, with no driver written because a read-out path that has never been executed cannot be
claimed to work. **Both refusals are dated records rather than live blockers in the shape they were
written:** FS-13 §2.1's rig was commissioned on 2026-11-27 (RE-1143),
`spec/harness-config.yaml` pins `16.0.20326.20144-CC`, and each record carries a banner above its §1
saying so. The rows are still unrun — **for want of a run, not of a rig.** Between 2026-12-02 and
2026-12-03 that was not true: the machine had taken an unrequested Current Channel update to
`16.0.20326.20144` against a pin of `…20132`, so `oracle-runner export` refused every queue with
**HRN003** and nothing queued at the rig could be read at all. That is settled — RE-1341 moved the
pin onto the machine under FS-13 §2.4 (`docs/ops/rebaseline-log.md` `RB-0002`) and re-took the
export smoke under the new build (`docs/ops/oracle-rig.md` §7.4), so `export` reaches Excel again.
**It will recur:** neither of FS-13 §2.1's update-suppression mechanisms is in force on the rig
(`docs/ops/oracle-rig.md` §3 item 2), so the next Current Channel build drifts it off the pin the
same way, and the first symptom is the same HRN003 line. The refusal was measured on RE-922 and
written up in §8 of the FS-02 §18 record linked below — read that section before queuing anything
here. Record:
the unpublished oracle-probe record FS-02-open-1-2-3-5-6-7-8-9.
Their **inputs** exist since 2026-11-12 (RE-925): OPEN-7's is the committed fixture
`spec/fixtures/NUM/ampm-case/`, and the other seven are probe-tier workbooks under the git-ignored
`corpus/probe/FS-02/`, re-derived and load-probed by `fs02-probe-inputs.ps1` — "Excel loads these
bytes" is a file-level fact for the ledger and not an answer to any of the eight, which stay queued;
that record's §4.4 says which input serves which row.
FS-02 **§18**'s fifty-row battery pass was dispatched the same day behind the same edge and refused
for the same reason; its record adds a second blocker that commissioning does not lift — the export
runner writes a provenance sidecar only for a corpus entry, and §18's rows live in fixture
workbooks. That second blocker was **decided on 2026-11-28** and the ruling is §4.1 of the record:
the provenance form is a probe record here, the export mechanics stage the fixtures as a throwaway
corpus-shaped tree outside the repository, and no corpus id is minted. It was **dispatched a second
time on 2026-12-02 (RE-922)** and refused again, this time by HRN003 — §8 of the record is that
attempt, and §8.4 is the three things it settled without a rig. Record:
the unpublished oracle-probe record FS-02-S18-battery.
Those three are the records here that measure nothing, and their §2s are worth reading before
anything is queued behind the rig again.
FS-03 **§4.2's zero-extent rule** (what desktop Excel prints for a sheet whose automatic print range holds
cells but no visible row — measured 2026-12-09, **nothing**, and the engine corrected to match) — record:
the unpublished oracle-probe record FS-03-hidden-row-pagination.
Not an `OPEN-n` either: it measured a **defect**, published as a `C-RENDER-FAIL` against the engine by the first
fidelity score for a document the engine had produced and Excel had not. Two of its ten arms are the **real**
public-mirror bytes rather than authored lookalikes — `-Verb corpus` copies them from an Apache POI checkout
after checking each SHA-256 against the unpublished corpus-intake record poi-batch-1.json — which is the pattern to
borrow whenever a probe is re-taking a reading a scored run already published. It left **OPEN-58** behind for the
four arms of a zero-extent axis it did not export — two the shipped guard suppresses and two it prints, which that
row keeps apart because they move the rule in opposite directions.
FS-01 **OPEN-4** and **OPEN-10** (the built-in `numFmtId` space, and negative serials in both date
systems, measured 2026-10-27) — record:
the unpublished oracle-probe record FS-01-open-4-10.
FS-03 **OPEN-1** (Excel's Maximum Digit Width for the Normal cell style's font — nine families at
8–14 pt in regular and bold, measured 2026-11-28 and **resolved**) — record:
the unpublished oracle-probe record FS-03-open-1-mdw.
**The first run on the commissioned rig**, and the first here whose answer could not be read out of
Excel directly: Excel measures the Normal font at the *display's* dpi in whole device pixels, so a
168-dpi rig reads Calibri 11 as 13 px where FS-03 §2.1 wants 7. The driver therefore qualifies GDI
against Excel on all 126 cells at the rig's dpi and then reads it at 96 — the pattern to borrow when
an oracle answer turns out to be host-dependent, and §3 of that record is the argument for why it is
a measurement rather than an inference.
FS-01 **§4.3** (`#SPILL!`, `#CALC!`, `#FIELD!` and each other number an error in a rich value can have, measured
2026-12-30 by `fs01-rich-values.ps1`) — answers: `spec/fixtures/PARSE/rich-value-errors`.
FS-01 **§2.1.1 / OPEN-38 (a)** (what Excel's PDF exporter does with an SVG picture, sixteen
constructs, measured 2026-11-28 — the SVG half of OPEN-38 struck; `image/webp` and undeclared parts
were closed later on the corpus-mirror census, RE-1254) — record:
the unpublished oracle-probe record FS-01-svg-pictures.
It is the first record here whose subject is not an `OPEN-n` at all: it measured a **premise** —
"Excel's PDF export keeps SVG icons as vectors" — and the normative text it produced is a whole FS
subsection plus `docs/adr/020-first-party-svg-subset-translator.md`.

FS-03 **OPEN-2, OPEN-4 and OPEN-5** (the indent unit; shrink-to-fit's floor and quantization; the
printed gridline's colour and width), plus an attempt at **OPEN-3** (auto row height) — measured
2026-11-28. Record:
the unpublished oracle-probe record FS-03-open-2-3-4-5.
Two of the four resolved outright, one resolved in half, and one did not move at all — and the mixed
outcome is the reason to read that record before queueing anything else behind this rig. **OPEN-5's
colour and OPEN-2 both moved** (the printed gridline is black, not the provisional grey; one indent
unit is 3 × the space advance of the workbook's *Normal* font, not 2 × the cell's). **OPEN-4's
quantization moved and its floor did not** — Excel steps by 1 % of the font size, and it shrinks well
below the provisional 1 pt floor without the sweep naming the floor it does stop at. **OPEN-3 moved
nothing**: Excel's row heights are whole device pixels at the *display's* dpi, this rig runs at 168,
and §3.2 is stated at 96 — the same blocker FS-06 OPEN-2 (a) already names, now registered as a field
in `docs/ops/oracle-rig.md` §1. Three things this driver is worth borrowing for: it turns
`Application.MapPaperSize` **off** (see §2's table note), every sheet it authors carries a control
whose answer is known before the run, and where the export's own 0.12 pt quantum hid the answer it
re-ran the sweep at a six-times-larger base rather than reporting consistent-with as measured.

FS-05 **Open 1–13** (the whole table bar row 5, measured 2026-11-29) — record:
the unpublished oracle-probe record FS-05-open-1-13.
One of the two largest runs here: four verbs, thirteen exported PDFs of twenty-six pages and
forty-five object-model readings,
settling twelve rows and correcting FS-05's colour cycle, `auto` marker, pie radius, legend metrics,
text size and tick-mark default. Two things in it are worth borrowing. Its **strip arms** ask what an
element's ABSENCE means by removing it from a part Excel saved and handing the package back —
`c:overlap`, `c:gapWidth`, `c:majorTickMark`, `c:legendPos`, `c:symbol` and the style parts are all
elements Excel always writes, so no authored file can answer for their default. And its control is
not the frame: Excel prints a chart **larger** than the shape it reports (360 × 216 pt draws as
364.56 × 225.84, and the two axis ratios differ), so the driver asserts instead that the chart-area
pens are identical across five distinct drawn frame widths, and that **every text size on every page
is carried by a page at a different width** — which is what says the pages were laid out at their own
size rather than scaled, and is the property an absolute constant actually rests on. Both halves are
per page on purpose, because the constants are read off ONE page and eighteen others share its width:
anything that grouped the pages first could let an unscaled page cover a rescaled neighbour. Nor is
the text half a set comparison — pages here legitimately carry different SETS of sizes, since a pie
page draws no chart text and a rotated axis draws outlines rather than spans, and there is no size
all of them share. A rescaled page is caught by carrying a size no other width carries.

FS-03 **§14**'s picture constructs, FS-01 **§2.1**'s raster metadata and FS-07 **§6** row 3's
reduction rule (measured 2026-11-28, RE-1241) — record:
the unpublished oracle-probe record FS-03-pictures.
The largest run here so far: thirty-seven sheets over four workbooks, every construct authored
through Excel's own object model and read back out of the exported PDF's **content stream** with
PdfPig rather than out of a bounding box — which is the pattern to borrow when the question is
*where* something was drawn and not only *what*, because an axis-aligned box is the same rectangle
for a rotated raster and a pre-rotated one. It resolved FS-03 **OPEN-50** and FS-07 **OPEN-22**,
half of FS-03 **OPEN-52**, and FS-07 **OPEN-3**'s marked-file half; it opened FS-03
**OPEN-54/55/56**, FS-01 **OPEN-42** and FS-07
**OPEN-23**, each with the driver change its discovery task needs already named. `fs03-pictures.ps1`
also carries the only raster builders in this directory — hand-written PNG, GIF and CMYK JPEG bytes,
no encoder. `fs03-grouped-pictures.ps1` (2026-12-29, RE-1857 and RE-1883) borrows them and closed
**OPEN-54** and **OPEN-60**; `tests/Rendlio.Layout.Tests/RecolouredSamplesTests.cs` and
`GroupedPictureTests.cs` hold the engine to what it read.

FS-19 **OPEN-1, 2, 3, 4, 5, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19 and 20** — every Open row of
the drawing-shapes module that named a runnable rig task (measured 2026-12-03, RE-1162 phase 7) —
record: the unpublished oracle-probe record FS-19-open-rows.
Twelve confirmed what FS-19 shipped and six moved; **OPEN-14's default run size and OPEN-17's
title-band rule were refuted outright**, and OPEN-8 refuted its own row's premise that a `pctN`
pattern covers `N/100`. Three things here are worth borrowing.

**It was run under HRN003 and says so on every reading.** On 2026-12-03 this box reported Excel
`16.0.20326.20144` against a `spec/harness-config.yaml` pin of `16.0.20326.20132-CC`, so
`oracle-runner export` refused every queue — the paragraph above, RE-922. A `tools/oracle-probe`
driver is not behind that gate, and the answer was to measure and label rather than to refuse: §1 of
the record states the drift, the driver prints the build readings and the live pin before it exports
anything, and every sentence the FS gained is written "observed on Excel 16.0.20326.20144". **The
pin moved onto that same build later the same day** (RE-1341, `RB-0002`), which is why the paragraph
above ends where it does. It changes nothing here: a pin catching up with a run does not make the
run a rig baseline, and the record's §1.1 lists the five deviations that still say so.

**Its reader tracks the clipping path, and the first version that did not got an answer backwards.**
Excel emits `<the frame's full box> re W* n` before each frame, so a reader that watches painted
paths reports a frame as drawn past a print area when the ink stops at the content block. Record §2.3
has both that and a second one worth knowing anywhere PDF operators are switched on: PowerShell's
`-in` is case-**in**sensitive, so a clipping clause written `{ $_ -in @('W', 'W*') }` also matches the
line-width operator `w` and every stroke width in the file arms a clip. `-CaseSensitive` on the switch
is not enough; the clauses need `-cin` too.

**Three probes exist only because two data points fitted two models.** The arrowhead sweep was run at
four stroke widths rather than two because `k × max(w, 2 pt)` and `k × (1.5 + w/2)` agree at 1 and
3 pt and disagree at 0.5 and 6; the shading sweep uses six base colours because no grey and no primary
can separate a per-channel rule from an HSL one; and the default-`@sz` reading needed a second
workbook whose `Normal` font is 14 pt, because on a Calibri-11 workbook "Excel's constant" and "the
Normal size" are the same number and the coincidence would have shipped as a rule.

## 1. Why PowerShell scripts and not a `rendlio.sln` project

`tools/fs12-probe` is a console project because it drives Rendlio's own code. These drivers drive
**Excel over COM** and read back PDF bytes; there is nothing of Rendlio's in the loop. Two
consequences:

- They are not sln members, so `dotnet build` does not cover them. The guard is that each script
  is re-run end to end before its record is committed, and the record states the build it ran on.
- They are the artifact that *actually produced* the recorded numbers. FS-13 §2.2 still calls for
  a `Rendlio.Harness.OracleRunner`; when that exists these become the reference for what it has to
  reproduce, not a thing to delete.

Committing them at all is the standing rule from the operator's ruling on question `3365ebdd`:
keep-worthy tooling is committed in the same turn it is built, because git-ignored areas do not
survive the pipeline. The FS-01 probe's drivers were lost exactly that way
(the unpublished oracle-probe record FS-01-open-1-6-7-9 §7).

## 2. Scripts

```
pwsh -File tools/oracle-probe/fs04-open-9.ps1 -Verb all
```

| script | decision | verbs |
|---|---|---|
| `fs04-open-9.ps1` | FS-04 OPEN-9 — the five `DataBarSpec` members a classic-only `dataBar` has no stated value for | `export`, `model`, `calibrate`, `all` |
| `fs04-open-1-8.ps1` | FS-04 OPEN-1, 2, 4, 5, 6, 7, 8 — matching semantics and data-bar/icon geometry, over ten committed probe inputs | `verdicts`, `display`, `export`, `all` |
| `fs04-cf-paint.ps1` | FS-04 OPEN-11, 13, 15, 18, 19, 23, 28, 31, 32, 34 to 41, 46, the icon rules of the newer part of the file (§5.10) and FS-03 OPEN-22, 23 — what Excel paints for a rule or a sparkline, where, and which cells it prints for it. `fs04-cf-paint-author.py` writes the one workbook, 81 sheets, one question to a sheet; the script exports it, or any folder of workbooks | `author`, `export`, `all` |
| `fs06-open-2.ps1` | FS-06 OPEN-2 — what Excel stores as `sheetFormatPr/@defaultRowHeight` across Normal-style font sizes | `author`, `read`, `fonts`, `all` |
| `fs03-open-1-mdw.ps1` | FS-03 OPEN-1 — Excel's Maximum Digit Width for the Normal font, over nine families at 8–14 pt in two slopes. `author` needs Excel; `calibrate` checks GDI against what `author` recorded, cell by cell; `measure` reads the qualified instrument at 96 dpi and prints the digits as a table (the layout takes them from `fs03-printed-grid.py` now); `read` re-derives the committed evidence with no Excel; `absent` settles what Excel does with a Normal family it cannot resolve, on save and on open. `-OutputDirectory` exists because Excel writes the saving directory into `xl/workbook.xml` — author anything destined for `spec/fixtures/` somewhere neutral | `author`, `calibrate`, `measure`, `read`, `absent`, `all` |
| `fs03-chartsheet.py` | FS-03 §4.3 — what Excel prints of a chart sheet: one workbook per case, each the fixture `CHT/chartsheet-chart` with one thing changed, printed by `fs03-printed-grid.ps1`; reads each page's size, the chart's rectangle and the header and footer | `author`, `read` (neither needs Excel; the `.ps1` does) |
| `fs03-form-controls.ps1`, `fs03-form-controls.py` | FS-03 §8.11 and §14.4 — where Excel prints form controls and the check boxes of cells, and in which state. The `.ps1` makes the workbooks of `LAY/form-controls`, `LAY/cell-check-boxes`, `LAY/form-control-entries` and `LAY/form-control-entries-legacy` in a hidden Excel of its own, takes the names out that Excel puts into them, and exports them; the `.py` writes the `excel.json` of each from the PDFs, on the standard output | `-Names controls,boxes,stored,legacy`, `-Export`; `controls`, `boxes`, `stored`, `legacy` (none needs Excel) |
| `fs03-printed-grid.py` | FS-03 §2, §3, §8.1 and §8.5 — how wide Excel prints a column and how high a row, where it ends a line, and when it prints a number as `#`. The script writes every workbook itself and reads Excel's PDFs to one pixel of the 600-dpi printer; `fs03-printed-grid.ps1` beside it opens and exports them in a hidden Excel of its own. `table` writes `spec/fonts/excel-line-metrics.txt`, `printer` only what follows from the fonts alone: the printer's advances, the heights where a font states them for every em itself (`heights`), the underlines (`marks`) and the signs beyond ASCII (`signs`), with the fonts that Office has fetched for itself among them, `advances` counts how many letters Excel printed in those, `fixture`, `template-fonts` and `number-room` the answers of `LAY/printed-grid`, `LAY/template-fonts` and `LAY/number-room`, `scales` prints the scale Excel fits a sheet to | `author`, `read`, `fixture`, `template-fonts`, `number-room`, `check`, `hash`, `scales`, `table`, `printer`, `advances` (none needs Excel; the `.ps1` does) |
| `fs03-marked-lines.py` | FS-03 §3.2 and §8.3 — how high Excel makes a line with raised, lowered or underlined text, where it divides a text when it fits a row, and where the accounting underline of a cell lies. The script writes the three workbooks of `LAY/marked-lines` itself; `fs03-printed-grid.ps1` prints them | `author`, `answers` (neither needs Excel; the `.ps1` does) |
| `fs03-turned-cells.py` | FS-03 §8.1, §8.2 and §8.6 — at which side of its cell Excel prints turned and stacked content, and how the lines of a turned block stand against each other. The script writes the workbook of `LAY/turned-cells` itself; `fs03-printed-grid.ps1` prints it | `author`, `answers` (neither needs Excel; the `.ps1` does) |
| `fs03-center-across.py` | FS-03 §8.1, §8.2, §8.5, §8.7 and §8.8 — what Excel makes of a text that is centred across columns: where it divides and shrinks it, how far it runs over, where an amount and hashes stand, how high its row is, and which texts go on on the next page. The script writes the workbook of `LAY/center-across` itself; `fs03-printed-grid.ps1` prints it | `author`, `answers` (neither needs Excel; the `.ps1` does) |
| `fs03-turned-text.py` | FS-03 §8.2, §8.3, §8.6, §9.2 and §9.3 — where the lines of turned text and the columns of stacked text stand, which borders and fills lean with a text at a slant, how words and lines are spread over a cell, which blanks count for that, how often `fill` repeats a text, and what the next pages show of it. The script writes the workbooks of `LAY/turned-lines` and `LAY/spread-text` itself; `fs03-printed-grid.ps1` prints them | `author`, `answers` (neither needs Excel; the `.ps1` does) |
| `fs03-headers.py` | FS-03 §11, OPEN-6, 14 and 36 — which header Excel prints on which page of a print, what each form of `&K` gives, where a line of a header wraps, how high it is and where its text and its picture stand. The script writes every workbook itself, exports it through a hidden Excel of its own and reads the margins of its PDF; `fixtures` writes the workbooks of `spec/fixtures/LAY` that hold Excel's answer and `answers` that answer, `excel.json` | `author`, `export`, `read` (needs no Excel), `fixtures`, `answers` |
| `fs03-footer-color.py` | FS-03 §11.4 and OPEN-13 — when Excel prints the first text of a footer in black though the first font of the workbook has another color. One workbook of 44 sheets, written by the script itself, which is `LAY/hf-footer-color`; the Excel, the reader and the answers are those of `fs03-headers.py` | `fixtures`, `read`, `answers` (need no Excel), `export` |
| `fs03-range-start.py` | FS-03 §4.2 and OPEN-58 — where Excel's automatic print range begins, and that nothing in a hidden row or column counts for it. 283 workbooks, written by the script itself; the groups `edge-*` and `next-*` ask what a text does at the edge of a page (§8.8), `long-*` and `code-*` how much of a long one is printed, `slope-*` how far a turned one reaches in a low row, `indent-*` how far a large indent goes (§8.4), the groups `touch-*` how far a text that runs past its column widens the range, and what else does (§4.2(f), (g)); `export` starts a hidden Excel of its own for every eight of them | `author`, `export`, `read` (needs no Excel) |
| `fs03-cell-text.py` | FS-03 §8, FS-02 OPEN-6, FS-06 OPEN-4 to 6 — where the text of a cell stands, how high its lines are, how wide its words, what is cut and what is left out: nine fonts, seven sizes, nine print scales, runs, breaks, tabs, indents, accounting formats, numbers too wide for their column, where a wrapped text is divided. 28 workbooks, written by the script itself; `read` prints each cell's text with its distance from the edges in pixels of the printer | `author`, `export`, `read` (needs no Excel) |
| `fs03-stray-cell.py` | FS-03 §4.1 and §4.2 — what Excel prints of a sheet with one stray cell in its last row or column, with and without a print area, and of an area that is all rows, all columns or the whole sheet. Three workbooks, written by the script itself, which are `LAY/stray-cell`; `fs03-printed-grid.ps1` opens and exports them | `author`, `read` (needs no Excel) |
| `fs03-pages.py` | FS-03 §3.2, §4.1, §4.2, §5.3, §6.3 to §6.6 and §7, FS-01 §4.6 — which pages Excel leaves out behind the last content, the scale of a sheet fitted to any number of pages, with repeated rows and columns wherever they stand, a column wider than the page, a print area that is a formula, a drawing that ends on a column's edge, how many lines a low row shows, and the printed row numbers and column letters. It writes every workbook itself, the seven of `LAY/printed-pages` and the one of `LAY/print-headings` among them; `fs03-printed-grid.ps1` prints them; it reads Excel's PDFs to one pixel of the 600-dpi printer | `author`, `read`, `answers`, `headings` (none of them needs Excel, the last three read its PDFs) |
| `fs03-black-and-white.py` | FS-03 §5.5 and FS-05 §7.2 — what a sheet prints that asks for black and white, for a draft, for both and for neither: cells, borders, bars, icons, sparklines, a picture, shapes, five charts and a header. `author` writes the one workbook, `answers` reads the text and its colours and the colour of each place from Excel's PDF of it, `look` marks those places on the page. |
| `fs03-notes.py` | FS-03 §16 — the notes at the end of a sheet and as displayed: which are printed, where every word stands, and the line, the arrow, the shadow and the outline of every box. It writes the two workbooks itself, `LAY/notes-at-end` and `LAY/notes-as-displayed`; `fs03-printed-grid.ps1 -PdfOnly` prints them; it reads Excel's PDFs | `author`, `read` (neither needs Excel) |
| `fs03-borders.py` | FS-03 §8.9 and §9, OPEN-9, 10, 29, 31 and 33 — which side of which cell Excel draws, alone, round merged cells, beside hidden rows and at page breaks, and how wide and with which dashes at nine print scales. One workbook of 28 sheets, written by the script itself, in which nearly every side has a colour of its own; `read` prints the side's name beside each line of the page | `author`, `export`, `read` (needs no Excel) |
| `fs01-pattern-fills.py` | FS-01 OPEN-2 — the 8 × 8 dots of every dotted and hatched cell fill, their share of colour, their size and where they begin; and beside them the 54 hatches of FS-19 §4.1. One workbook of four pages, written by the script itself | `author`, `export`, `read` (needs no Excel) |
| `fs03-slicers.ps1` | FS-03 §14.2 and FS-01 §6.10 — the look of Excel's 14 slicer styles and 12 timeline styles, which `fs03_slicer_styles.py` stores in `spec/slicer-styles/`; and what Excel prints of the two workbooks that `fs03-slicers.py` writes, those of `LAY/slicers` and `LAY/timelines` | `styles`, `export` |
| `fs01-table-styles.ps1` | FS-01 §4.11 and §6.9 — the look of Excel's 60 table styles and 84 pivot table styles, stored in `spec/table-styles/`; which tables and pivot tables Excel sees in a workbook, with 21 workbooks written by `fs01_table_styles.py` for the odd cases; and the workbook of `PARSE/tables` | `styles`, `read`, `fixture` |
| `fs01-rich-values.ps1` | not an open decision — FS-01 §4.3: the errors Excel shows for each number in a rich value. `fs01_rich_values.py` writes one of the two workbooks and stores both | (none; `-Dir`) |
| `fs01-themes.py` | FS-01 §6.1, §6.4 and §6.7.3, FS-03 §2.1, §11.1 rule 3 and §11.4 — which theme Excel gives a workbook without a theme part or with the version of one of its own, what it takes for a first font that leaves something out, and what a header takes from that font. 141 workbooks, one question to a workbook, written by the script itself; `fixtures` and `answers` write `STY/workbook-themes` and Excel's answer to it | `author`, `export`, `read` (needs no Excel), `fixtures`, `answers` |
| `fs01-table-paint.py` | FS-01 §6.9 — what a table's style does to its cells: which part covers which cell, what a cell's own format and a rule leave of it, its lines, and Excel's 60 styles as they print. Nine workbooks, written by the script itself; `fixture` puts eight of them with Excel's pages into `STY/table-style-…` | `author`, `ask`, `read` and `fixture` (need no Excel) |
| `fs01-pivot-paint.py` | FS-01 §6.12, FS-03 §6.7 and §8.12, FS-05 §4.10 — what a pivot table does to a page: which part of its style covers which cell, the room before a label that can be folded, the pages its fields end and the labels that stand once more on the next, the field buttons of its charts. Excel makes the pivot tables itself, from a list in the script: five workbooks, which `fixture` puts with Excel's pages into `STY/pivot-style-…`, `LAY/pivot-pages` and `CHT/pivot-field-buttons` | `author`, `ask`, `read` and `fixture` (need no Excel) |
| `fs01-open-4-10.ps1` | FS-01 OPEN-4 — the built-in `numFmtId` space; FS-01 OPEN-10 — negative serials in both date systems | `builtins`, `resave`, `codes`, `regional`, `serials`, `all` |
| `fs01-gradients.py` | not an open decision — FS-01 §6.5's gradients and patterns of cells, and FS-05 §7.1's gradients, patterns and pictures in charts: every rule, asked one case at a time. It writes the workbooks itself, `STY/gradient-fills` and `CHT/rich-fills` among them, and reads the colours at the places that the two fixtures compare off Excel's PDFs | `author`, `export`, `read` |
| `fs01-svg-pictures.ps1` | FS-01 §2.1.1 and OPEN-38 (a) — what Excel's own PDF exporter draws for sixteen SVG constructs, and what an SVG picture looks like in 35 Microsoft templates | `census`, `author`, `export`, `read`, `all` |
| `fs03-open-2-3-4-5.ps1` | FS-03 OPEN-2, 3, 4, 5 — the indent unit, auto row height, shrink-to-fit's floor and quantum, the printed gridline's colour and width. `rig` prints the provenance every reading is labelled with and says **HRN003** out loud when the box's Excel has drifted off the pin; `author` writes the wider grids the rows' discovery tasks ask for (the committed fixtures are *also* exported, but a fixture is a regression pin and a grid is the measurement); `export` sends all of them through `ExportAsFixedFormat`; `measure` reads the PDFs; `heights` takes OPEN-3's primary reading out of the saved package rather than off a page, because `row/@ht` is Excel's own answer in points and a page extent is that answer after the print pipeline has quantized it; `read` re-derives the lot with no Excel. **It forces `Application.MapPaperSize` off and restores it** — left on (the default here) Excel silently rescales an A4 sheet onto the printer's Letter, *anisotropically*, and every constant would have been read through a ~4 % scale | `rig`, `author`, `export`, `measure`, `heights`, `read`, `all` |
| `fs05-category-levels.py` | FS-05 §5.3 — charts over names in several levels: where every name and every line between two names stands, under columns and beside horizontal bars. Excel makes the charts itself, from a list in the script, one to a sheet; `fixture` puts the workbook with Excel's answers into `CHT/category-levels` | `author`, `ask`, `fixture` (needs no Excel) |
| `fs05-charts.ps1` | not an open decision when it was written — FS-05's six **M4** chart features (`F-CHT-data-labels`, `-secondary-axis`, `-date-axis`, `-smooth`, `-manual-layout`, `-pie-explosion`), each of which the FS gave one clause. `m4` authors six workbooks through Excel's object model, one chart per WORKSHEET so one PDF page is one chart, exports under FS-13 §2.2's pinned settings and dumps every `xl/charts/chartN.xml` beside the object model's read-back; `measure-m4` walks the exported PDFs' content streams and prints paths, text origins and placed forms in points with y downward from the page top (FS-00 §6), and needs no Excel; `selftest` asserts that content-stream instrument against streams whose answers are known by construction, so the arithmetic half is gateable on a box where `m4` cannot run. The six workbooks it authors are committed as `spec/fixtures/CHT/*`, so `-OutputDirectory` matters here for the same reason it does in `fs03-open-1-mdw.ps1`. Record: the unpublished oracle-probe record FS-05-m4-features; it filed FS-05 Open 17–23. **`fs05-open-1-13.ps1` beside it is FS-05 Open 1–13's driver** (RE-1240); the two were written independently and no longer share a path, and neither verb set was chosen over the other. The read-out verb here is `measure-m4` rather than `measure` so the two records' re-derivation instructions stay distinguishable | `m4`, `measure-m4`, `selftest`, `all` |
| `fs05-open-1-13.ps1` | FS-05 **Open 1–13** and the §4/§7/§8 constants. `markup` asks Excel to AUTHOR each construct and dumps the ChartML its writer produced; `geometry` authors calibration charts at stated frame sizes, exports them to PDF and measures the drawn vectors — including seven *strip arms* that remove an element from a saved part and hand the package back, which is the only way to ask what an element's ABSENCE means when Excel always writes it; `model` reads Excel's own resolved axis scales and rectangles; `chartex` reads the relationship and content types of every chartEx kind and writes the `CHT/chartex` fixture; `measure` re-derives every geometry table from the dumps with no Excel in the loop. Its read-out half is `fs05-pdf-primitives.py` (PyMuPDF) — the only driver here with a second file, because Excel's chart PDFs are vector and MuPDF's page coordinates are already FS-00 §6's | `markup`, `geometry`, `model`, `chartex`, `measure`, `all` |
| `corpus-batch-open.ps1` | not an open decision — the FS-13 §1.5 step-5 pre-flight: does Excel open the synthetic corpus batch's workbooks at all | (none; `-First`, `-Report`) |
| `fs04-expression-fixtures.ps1` | not an open decision — the two FS-04 §5.11 expression fixtures (`spec/fixtures/CF/expression-gantt/`, `spec/fixtures/CF/defined-name-today/`). It **authors** them in desktop Excel and saves them straight into the tree: each carries a helper block stating the same formula texts as its CF rules, so the saved package holds Excel's own computed `TRUE`/`FALSE` per (rule, cell) pair and the fixture's expectation is Excel's rather than ours. `verify` re-derives both READMEs' tables from the committed bytes and cross-checks every helper against the rule formula it stands for, re-anchored by FS-04 §5.1's Δ — needs no Excel, so the check runs anywhere. It settles no `OPEN-n`: Excel's *rendering* of those highlights is queued to the RE-1143 rig, and FS-04 Open 42's two readings are why the two-area rule is in the Gantt at all | `author`, `read`, `verify` |
| `fs11-format-eval-certify.ps1` | not an open decision when it ran — FS-11 §6 rule 1's certification of `spec/recalc-profile-v1.yaml`'s `formatting` scope (phase 3e, RE-1185), whose oracle is Excel-**SAVED** cached values rather than a rig reading, because §6 rule 1 settles the *value* an expression evaluates to and that is available wherever Excel is. `author` writes the six family workbooks and the 1904 date variant straight into `spec/fixtures/REC/format-eval-certify-*` through desktop Excel, one certification row per line: the expression in `E` as an ordinary CELL formula, so the saved `v` is Excel's own answer and the fixture's whole expectation, and the same text repeated in `F` as a string, so the certification test replays what the fixture STATES rather than what it parses back out of `f` (§2.4 tokenises for detection only). `read` re-derives every family's row table from the COMMITTED bytes, which is why the seven READMEs are checkable on a box with no Excel; `verify` adds the cross-check that makes `author` honest — `E`'s formula is `F`'s text with a leading `=`, except at the clock rows, where `E` states `DATE(2026,9,11)` exactly where `F` states `TODAY()` or `NOW()` so the saved values are independent of the day it ran. Column `H`'s `verdict` is written by a SECOND `author` pass from the measurement and never from a guess, which is why the driver is run twice. Two files beside it: the row inventory is `fs11-format-eval-certify-rows.ps1` and the seven fixture READMEs are generated from the committed bytes by `fs11-format-eval-readmes.py`. Record: the unpublished discovery note RE-1153-certification; it filed FS-11 OPEN-21, since resolved, and fed OPEN-9 and OPEN-10 | `author`, `read`, `verify` |
| `fs11-format-eval-rules.ps1` | how desktop Excel reads a rule's formula, FS-11 §2.7 (b): the cells it paints for the 701 rules of `spec/fixtures/REC/format-eval-rules`, one `DisplayFormat` per cell. `fs11-format-eval-rules.py` writes the workbook and the list of rules; this fills in the list's last column. It answered FS-11 OPEN-5, OPEN-10 and OPEN-22 and FS-04 Open 42 and Open 43 | none: it does the one thing |
| `fs11-calculated-page.ps1` | how high desktop Excel makes the rows of `spec/fixtures/REC/calculated-page`, a report without results, what it shows in 65 shapes that are linked to cells, in fifteen charts that name their cells and in the labels of three of them, and how far three print areas go that are formulas. `fs11-calculated-page.py` writes the workbook; this writes `expected.tsv` | `-Pdf <file>` for Excel's own print |
| `fs11-calculated-cells.ps1` | what desktop Excel makes of the 3,735 formulas of `spec/fixtures/REC/calculated-cells`, a workbook without a result in it. `fs11-calculated-cells.py` writes the workbook from the list of formulas; this fills in the list's results. It answered FS-11 OPEN-2, OPEN-3 and OPEN-4 | none: it does the one thing |
| `fs19-open-rows.ps1` | FS-19 OPEN-1, 2, 3, 4, 5, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20 — every Open row of the drawing-shapes module with a runnable rig task, over twenty-three probe workbooks. `author` re-derives them into the git-ignored `corpus/probe/FS-19/` by two routes: Excel's own writer where an omitted attribute IS the reading, and a wholesale replacement of `xl/drawings/drawing1.xml` inside an Excel-written package where the markup states a value and the question is what Excel prints. `export` applies FS-13 §2.2's settings verbatim and prints `Shapes.Count` per input, which is the check that says no package was silently repaired. `read` interprets the page content streams — graphics-state stack, CTM, scaled line width, dash array, colours, text matrix and **the clipping path**, without which the print-area row comes out backwards — and decodes the 16 × 16 tile behind every `a:pattFill`. `summary` joins each reading to the value that produced it and emits the three largest tables as markdown, so no cell of them is transcribed by hand. `-ShowPoints` adds path vertices and the pattern tiles as art; `-Probe` filters | `author`, `export`, `read`, `summary`, `all` |
| `fs19-shapes.py` | FS-19 OPEN-7, 15, 24, 25, 26, 34, 42, 44, 48 and parts of 39, 41, 43, 46, 50; FS-01 OPEN-3; FS-03 OPEN-49 — what Excel makes of a shape's colours, lines, text and place. Eighteen workbooks, one question to a sheet, written by the script itself; `export` starts a hidden Excel of its own for them; `spec` writes the three fixtures `LAY/shape-rules`, `LAY/grouped-chart` and `LAY/slicer-flagged`; `score` says how alike each frame of FS-19's five workbooks is on Excel's page and on ours | `author`, `export`, `spec`, `fixtures`, `score` (the last two need no Excel) |
| `fs19-diagrams.py` | FS-19 §9.4 — where Excel puts the shapes of a SmartArt diagram, and how a layout stands in its frame. The workbook of `LAY/smartart` with layouts of our own, opened, saved and printed by Excel, the names and the folder taken out; and every layout that Excel offers, for how far its shapes stand from the middle | `author`, `save`, `layouts`, `middle` (the first and the last need no Excel) |
| `fs19-looks.py` | FS-03 §14.5, FS-19 §2.3, §3, §4, §4.1, §4.2, §5, §6, §9.1 — what Excel makes of a picture that is turned, cut, framed or tiled, of shadows, glows, soft edges and reflections, of patterns and gradients, of arcs, corners and mirrored turns, and of the presets one by one. The workbooks of `IMG/picture-looks`, `LAY/shape-looks`, `LAY/shape-outlines` and `LAY/shape-fills` and Excel's pages of them as pictures; two more that only ask: which presets have pointed corners, and how far down a sheet is printed for the ink of a frame; and `LAY/unknown-preset`, which Excel does not open | `author`, `pages`, `joins`, `reach` (the first needs no Excel; the printing is `fs19-shapes.py export`) |
| `fs19-wordart.py` | FS-19 §5, §6, §6.1 and §7.7 — what Excel makes of lines of several strips, of the light and the bevel of a shape, of text warps, and of letters with an outline, a gradient and effects. The workbooks of `LAY/shape-relief` and `LAY/wordart`, and Excel's pages of them as pictures | `author`, `pages` (the first needs no Excel; the printing is `fs19-shapes.py export`) |
| `fs02-probe-inputs.ps1` | not an open decision — the seven FS-02 probe-tier inputs (OPEN-1, 2, 3, 5, 6, 8, 9): regenerate them into `corpus/probe/FS-02/` through the test project's opt-in switch and ask Excel whether it loads them, one fresh instance per file. The one driver here whose *inputs* land outside `oracle-output/`: they go to `corpus/probe/`, the git-ignored probe tier FS-13 §1.2 declares for an input that must assert nothing, and the record's SHA-256 table is what identifies the bytes measured. `bisect` re-derives §13.1 of the load record instead: twenty one-cell workbooks that attribute `text-sections`' refusal to a shape, the first nine read out of that input's own bytes | `write`, `open`, `all`, `bisect` |

`corpus-batch-open.ps1` is the odd one out here: it settles no `OPEN-n`, it asks a yes/no question of
every entry in the corpus mirror, and it exists because the synthetic batch's workbooks are written
byte by byte rather than saved by Excel. A package Excel has to repair before it opens is worse than
useless as an oracle input — the baseline would be a render of something we did not author. It
records, per entry, whether `Workbooks.Open` threw, the sheet count and names, A1 as Excel read it,
and `HasVBProject`. It does **not** detect a silent repair: with `DisplayAlerts = $false` Excel
suppresses the dialog and no property reports it happened, so the columns are the evidence rather
than a verdict. It earned its keep on its first run —
the unpublished corpus-intake record gap-batch-2 §6.1 is what it caught, and the rule it produced (a
dynamic-array function needs its `_xlfn.` / `_xlfn._xlws.` prefix, or Excel resolves it to `#NAME?`
and in `SORT`'s case refuses the workbook) is now in the generator with the measurement beside it.

`fs01-open-4-10.ps1` is the only driver here that **writes to the machine**, and it is worth knowing
before you run it. Its `regional` verb varies four `HKCU\Control Panel\International` values —
because whether the built-in id table is a function of them *is* the measurement — and puts them
back. It is built to be safe to interrupt: the originals are printed and written to
`oracle-output/` before anything changes, the restore runs in a `finally` and is verified by
read-back, and a third reading pass has to reproduce the first or the run declares itself
discarded. Its other four verbs touch nothing. Two of them are worth borrowing: `resave` asks what
Excel's own XML *writer* does with a construct rather than what its renderer shows, which for the
reserved id block turned out to be the sharpest evidence available, and `codes` runs the same
question backwards. Where a reading exists on only one path, the record says so.

`fs04-open-1-8.ps1` adds two read-out mechanics the other two do not have, both worth borrowing:

- **`Range.DisplayFormat.Interior`** for anything whose answer is "which cells did this rule match".
  It is Excel's own *resolved* formatting with conditional formatting applied, and `Interior.Pattern`
  separates *no fill* from *a white fill* — which no raster can, and which several of those readings
  turn on.
- **A content-stream walk that reports rectangles and placed images in points**, CTM applied and y
  flipped to run downward from the page top (FS-00 §6's origin). Deliberately not a regex over `re`:
  a rectangle's numbers mean nothing until the graphics state that painted it is known, and an
  *unpainted* `re` is a clipping path, which Excel emits around every cell.

Its `verdicts` verb also covers the three inputs whose decisions are **queued to the FS-13 rig**
(OPEN-3, OPEN-11, OPEN-13): "Excel loads these bytes" is a file-level fact the verdict ledger needs,
and it is not an answer to an open decision. `display` and `export` skip them on purpose.

`fs01-svg-pictures.ps1` is the second exception to "read the committed fixture bytes", and for a
different reason from `fs06-open-2.ps1`'s: what it measures is what Excel's **writer** produces from
an SVG and what its **exporter** then draws, so an input Excel did not insert would answer a
question nobody asked. `author` therefore inserts each construct through `Shapes.AddPicture` over an
`.svg` file, which is what makes the saved package carry Excel's own `asvg:svgBlip` + PNG-fallback
pairing — and the driver's `census` verb then measures that same pairing in 35 Microsoft-authored
templates, so the constructed file shape and the real one are shown to be one shape. Nothing is
committed; the double entry instead is
`Rendlio.Ooxml.Tests.Fs01SvgProbeEvidenceTests`, which recomputes every cell's SHA-256 from the
driver's own here-strings and holds it against the record's §4 table.

Its `Workbooks.Open` call is the **thirteen**-argument positional one, stopping at `AddToMru`, which
is the call `fs04-sparklines.ps1` makes. That is not the defect the `Type.InvokeMember` rule below
guards against: the hazard there is a *fourteen*-argument call, whose fourteenth value lands in
`Local` while `CorruptLoad` is never reached. Stopping one earlier passes neither, so both take
their defaults, which is what FS-13 §2.2 intends for them. A driver that needs to set either still
has to go through `InvokeMember`.

`fs06-open-2.ps1` is the exception to "read the committed fixture bytes": the thing being measured
*is* a workbook Excel authored, so `author` writes the eight and `read` re-derives the whole
evidence table from the committed copies with no Excel in the loop. Run `read` to check the record's
arithmetic on any box, including one with no Office. Its readings are **display-dependent** — Excel
stores a whole number of device pixels at the authoring monitor's DPI — so re-authoring on a
differently-scaled display legitimately produces different bytes; the record says so in §7 and the
per-file SHA-256s are asserted against the committed bytes.

`export` opens the fixture under the FS-13 §2.2 pinned settings, prints to PDF, inflates the page
content streams and dumps the pattern/shading objects. `model` reads Excel's own resolved
`FormatConditions`. `calibrate` round-trips every object-model enum value through Excel's own XML
writer, so those numbers are mapped to `x14:dataBar` attribute values by measurement rather than
from a remembered constant table.

## 3. Rules a driver here must follow

- **Apply the FS-13 §2.2 pinned settings verbatim** — `AutomationSecurity =
  msoAutomationSecurityForceDisable` above all, so a macro in a probe input can never run — and
  put them in the script rather than paraphrasing them in prose.
- **Open through `Type.InvokeMember`, and count the arguments out to fifteen.** `Workbooks.Open`
  declares fifteen parameters and `CorruptLoad` is the last of them, so a positional call that stops
  at fourteen puts `CorruptLoad`'s value in `Local` and never sets `CorruptLoad` at all. Nothing
  reports it: both defaults happen to be what a probe means, so the readings are unaffected and only
  the record's method section is wrong. `$excel.Workbooks.Open(…)` cannot be the fix, and filling in
  the missing argument is not what is wrong with it: PowerShell's own COM adapter refuses the
  fifteen-argument call in **every** form measured — `Missing parameter does not have a default
  value` with `[Type]::Missing` or `$false` in `Local`, and `Unable to get the Open property of the
  Workbooks class` with every slot filled and no `Missing` at all. So pass the array through
  `Type.InvokeMember`, which is ADR-013's shape and `ExcelProbe.cs`'s. `fs04-open-1-8.ps1` has the
  ordinal list in a comment beside the call; borrow it. Measured on RE-620, where it was a defect.
- **Read the committed fixture bytes**, never a file built on the fly. The record's SHA-256 has to
  identify what was measured.
- **Write only under `oracle-output/`**, which `.gitignore` keeps out of the tree: oracle output is
  never committed (FS-13; URS SEC-07). The committed evidence is the record plus the input.
- **Kill every `EXCEL.EXE` you start — and only those**, in a `finally`. A leaked Excel holds a
  handle on the worktree and blocks the workspace tooling from reusing it, so a survivor of
  `Quit()` has to go. But a blanket `Get-Process EXCEL | Stop-Process -Force` force-closes the
  operator's own unsaved workbooks with no prompt and no recovery dialog, and these scripts exist to
  be re-run. Snapshot the running PIDs before `New-Object -ComObject Excel.Application` and kill only
  PIDs outside the snapshot. Warn when the snapshot is non-empty: the §2.2 settings are pinned per
  `Application` instance, so a pre-existing instance is a hazard to the readings too.
- **Prefer the print over the object model.** Rendlio matches Excel's PDF, not its UI — the FS-01
  probe found a case where the two disagree (`FS-01-open-1-6-7-9.md` §5). Where a reading exists on
  only one path, the record says so.
- **Never report an image by its byte count.** A blank export is a structurally valid PNG of the
  right dimensions, so `(Get-Item $png).Length` prints a success line for an empty image. Count
  pixels that can only be the thing you are looking for (`Measure-BarPixels` in `fs04-open-9.ps1`)
  and print that. This is not hypothetical: the FS-04 OPEN-9 record described bars in a file that
  contained none, for exactly this reason, and no test could catch it because `oracle-output/` is
  gitignored and outside every gate.
- **Do not build a read-out path on `Range.CopyPicture` → `Chart.Paste`.** `Paste` takes whatever is
  on the Windows clipboard, not the result of the preceding `CopyPicture`, so a non-blank export is
  not attributable to the range it is named after — measured on OPEN-9, two consecutive attempts on
  *different* ranges produced byte-identical images. It also succeeded once in 21 attempts. Use it
  for a convenience render if you like; do not let a record cite it. With another Excel at work on the
  same computer the picture can be that one's: all of them share one clipboard.
- **End your own Excel, by its number, and no other.** Dot-source `own-excel.ps1`: `Set-OwnExcel` right behind
  the `New-Object`, `Stop-OwnExcel` behind `Quit()`. Neither the name nor "it was not there before" says whose an
  Excel is: whoever works on this computer may open a workbook while a driver runs, and it would be closed with
  whatever is not saved. `tests/Rendlio.Harness/OwnExcelOnlyTests.cs` holds every script in `tools/` to it.
- **Delete last run's artefacts before writing this run's**, so a stale file from a luckier run
  cannot be mistaken for current evidence.
- **Record the build and channel, not just the version.** No oracle VM exists yet, so no run here
  is pinned; the record states the build it observed and claims nothing about any other.

## 4. Determinism

Nothing here is engine code, so the RENDLIO001-005 analyzers do not see it — and that is
load-bearing rather than incidental: a probe's whole job is to read a clock-stamped PDF out of a
third-party process on the host machine. Engine determinism (FS-00 §3 R4) is unaffected, because
what crosses into the repo is a table of constants a human read and typed into an FS section.
