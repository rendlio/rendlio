# FS-03 — Layout & Print

**Status:** normative. This module owns page fidelity end-to-end: grid metrics (MDW column maths, row heights), cell content layout, the print model (`pageSetup`, print areas, titles, breaks), pagination, and the per-page IR assembly order (FS-08 §5 delegates ownership of that order here).
**Traceability:** URS §3 M1 engine scope — row/col sizing incl. MDW font metrics; hidden rows/cols; complete print pipeline (print areas, manual+auto page breaks, fit-to-page, margins, headers/footers with field codes, repeat rows/cols, page order) — plus ENG-10..13 (report duty), ENG-33 (determinism). See final Traceability section.

## Purpose

Defines exactly how a resolved workbook model becomes a sequence of fixed-size pages: how columns and rows get their physical sizes, which cells are printed, where page breaks fall, and where every glyph, fill, border, gridline and header lands on the page. A contributor must be able to implement `Rendlio.Layout` from this text alone; every rule is either stated exactly or carried as an OPEN item with a discovery task.

## Scope

| Milestone | In scope in this module |
|---|---|
| M1 | Column width model (MDW), row height model incl. auto-height, hidden rows/cols, outline-collapse effects, print areas & used-range trimming, chartsheets as one page (§4.3), paper sizes, orientation, scale 10–400, fit-to-width/height, margins, print titles, manual breaks, automatic pagination, page order, centering, printed gridlines, row numbers and column letters (`printOptions/@headings`), all horizontal/vertical alignments, justify and distributed among them, indent (provisional constant, OPEN-2), wrap, rotation 1–180 & 255, shrink-to-fit, spill, merged-cell layout, border conflict resolution & painting, headers/footers with field codes incl. differentFirst/differentOddEven, `pageSetup/@errors`, per-page assembly order |
| M1 | Notes where `pageSetup/@cellComments` asks for them (§16), but for threaded comments at the end of a sheet, which are reported (W3016) |
| M1S | Placement/z-order slot for images & charts (geometry in FS-05) |
| M4 | Header/footer pictures (`&G`), `&Z` path field |
| M5 | `blackAndWhite`, `draft` print options; CJK/RTL interactions hardened (shaping itself is FS-06) |
| OUT | VML print artefacts |
| Ignored by design (no report entry) | Everything with zero print semantics: `sheetView` panes/freeze, selection, zoom (not `@showZeros`, §10), `printerSettings*.bin` parts, `tabColor` — see §10 |

## 1. Position in the pipeline

- **Inputs:** the immutable workbook model (FS-01: styles flattened, colors already sRGB), per-cell display strings + classification (FS-02), CF facets already evaluated to fills/borders/icons/bars (FS-04), text shaping & font metrics services (FS-06 / `Rendlio.Text`), drawing geometry (FS-05, M1S), render options (FS-10).
- **Output:** `DocumentIr` (FS-08) plus per-sheet page maps for the compat report (FS-09 `pages`, `sheets[]`).
- **Units:** points (`double`) everywhere; top-left origin, +y down. Excel's grid is counted in whole pixels of two devices (§2.1), and each length becomes points at the last step.
- **Determinism:** layout is a pure function of (model, options). No clock, no locale, no randomness. The run's governor (FS-12 §6) can end the stage and never changes what it makes. All comparisons that could be FP-sensitive use the tolerance `EPS = 0.005 pt` stated where they occur (ENG-33).
- Every deviation decided in this module (clip, substitution, approximation) is written to the `ReportBuilder` at the moment of decision with a feature id + warning code from the tables at the end.

## 2. Column width model

### 2.1 The grid font and its digit

Excel sizes the grid of a workbook by one font, the **grid font**: the first one of `styles.xml` `fonts`, whatever the Normal style or the default cell format names. (Measured with workbooks in which the three name different fonts: every column is as wide as the first font asks. In a file Excel wrote the three are one font.) What that font leaves out, and the font of a workbook without a style part, is FS-01 §6.4's: the body typeface of the workbook's theme, and 11 pt. For a workbook without a theme that is Aptos Narrow, whose rows are 127 printer pixels high and Calibri's 121; the digit is as wide in both.

It sizes the grid twice. It first counts every column and row in whole pixels of the **display**, and then carries the sheet over to the **printer** by the size of the grid font on the two devices. A file does not say which display it was made for, and Excel's own output differs with it. All readings here were taken on a display of **168 dpi** (175 % scaling), exported through "Microsoft Print to PDF" at **600 dpi**, and this engine takes these two devices for every file (`PrintedGrid.DisplayDpi`, `PrintedGrid.PrinterDpi`). One printer pixel is 0.12 pt.

The **Maximum Digit Width** is the widest advance of U+0030..U+0039 on a device. The em is a whole number of pixels first, `Floor(sizePt * dpi / 72 + 0.5)`; the advance is rounded to the nearest pixel and is at least 1. `MDW` is the digit on the display, `MDWp` the one on the printer: 13 and 47 for Calibri 11.

**The numbers of a font are a table, and Excel's answers made it.** `spec/fonts/excel-line-metrics.txt` holds 61 families, each with its digit, ascent, descent and leading as parts of the em, the advances of the characters U+0020 to U+007E, and the pixels per size where the font's own hinting, its `VDMX` table or its width tables say something else. `tools/oracle-probe/fs03-printed-grid.py` writes it; it is never edited by hand. Checked against Excel (RE-1890, build `16.0.20625`, the unpublished oracle-probe record FS-03-printed-grid): 378 workbooks, one per family, size and slope, each with 40 stated widths — of 15,120 columns none is a pixel off.

**A character on the printer is as wide as Windows makes it for the em in whole pixels** (`ExcelFont.PrintedAdvancePx`), at the size the page is printed in, its scale included. That is the design width rounded, and in many fonts a pixel or more beside it: at 40 to 84 pixels to the em, which is 5 to 10 pt, every fourth character of Times New Roman, and a line of it at 8 pt is 1 % shorter than rounding says. The bold of a family without a bold face, which Windows makes by thickening the letters, is a pixel wider in each. The lines `printer` of the table state the first for 24 families up to 30 pt, and the second for every bold made so. **Measured** (2026-12-31, build `16.0.20625`): the steps from letter to letter in Excel's PDF, U+0021 to U+007E in 28 faces at 32 sizes; in 26 of the faces 153,902 of 153,908 are these, and 110,964 are the design width rounded. The other two, Lucida Sans and Symbol, bring widths the table does not have, as Batang, Dotum and Gulim do in bold: there, and for characters beyond U+007E, the design width rounded is what counts here. What counts in these widths: the text of a cell, where its lines end and where its words stand (§8.5); the widest digit, and with it the columns (§2.2) and the margin before a text; the blank of an indent (§8.4); whether a number fits (§8.1); the columns a text reaches over (§4.2); and where a header divides (§11.4). The letters of a header and of a chart are drawn in the font's own widths, unrounded. Where the table states the widest digit of a font at a size, that is what counts, so the columns of a workbook whose first font is Batang, Dotum or Gulim in bold are Excel's too (eight workbooks of 52 columns, none a pixel off). Whether a number fits: 31,920 numbers of 28 formats in six fonts and one bold, in columns one display pixel apart on pages of 79, 66, 45 and 25 % (same day and build): all but 89 fell on Excel's side, and those were in Calibri 11 at 66 %: 7.26 pt, which Excel prints at an em of 60 pixels, as 7.25 pt are.

- **The table is keyed on the family the file names.** Excel keys on the face it found, so a workbook's columns move with the fonts of the machine that prints it. FS-00 §3 R4 forbids that here: a Calibri workbook gets Calibri's columns also where Carlito draws the glyphs.
- A family that is not in the table is measured from its own file when the run resolved exactly that family, and is **Arial** otherwise: that is what Excel itself falls back to for a name Windows does not know (measured).

### 2.2 File width → pixels → points

Given `w` = `col/@width` (or `sheetFormatPr/@defaultColWidth`), a `double` in character units (already includes the padding folded in by the writer):

```
px(w)      = Truncate(((Truncate(256 * w) + Truncate(128 / MDW)) / 256) * MDW)   // display pixels
printed(w) = Floor(px(w) * MDWp / MDW + 0.5)                                     // printer pixels
pt(w)      = printed(w) * 0.12
```

Worked example (Calibri 11, MDW 13, MDWp 47): stored `width="10.7109375"` → `256*w = 2742`; `Truncate(128/13) = 9`; `2751/256*13 = 139.7` → **139 px**; `139*47/13 = 502.5` → 503 → **60.36 pt**.

The padding is a quarter of a digit on each side, rounded up, and one pixel for the gridline: `pad(MDW) = 2 * Floor((MDW + 3) / 4) + 1`, 5 for an MDW of 5 to 8 and 9 for 13. The reverse formula (character count → stored width), needed only when building fixtures: `width = Truncate((chars * MDW + pad) / MDW * 256) / 256`.

### 2.3 Default column width

1. If `sheetFormatPr/@defaultColWidth` is present: `defaultPx = px(defaultColWidth)` per §2.2. **No** multiple-of-8 rounding on this path.
2. If absent: `base = sheetFormatPr/@baseColWidth` (default **8**, at most 255: Excel refuses a file with more); `rawPx = base * MDW + pad(MDW)`; `defaultPx = RoundUpToMultipleOf(rawPx, 8)`.

Both are display pixels and are printed as in §2.2. Worked example (Calibri 11): `8*13+9 = 113 → 120 px → 434 printer px → 52.08 pt`.

### 2.4 Per-column resolution

For each column index c (1-based), in this order:

1. Find the innermost `cols/col` entry with `@min ≤ c ≤ @max` (last one in document order wins if writers overlap ranges).
2. `@hidden="1"`, `@width="0"` or no `@width` at all → width **0 pt** (F-LAY-col-hidden). The last was measured 2026-12-31 with five spans, bare and with `@customWidth`, `@bestFit`, `@outlineLevel` and `@style`: 0 in every one.
3. Else → `pt(@width)` of §2.2 (the `@customWidth`/`@bestFit` flags are UI metadata and change nothing).
4. No entry → default column width (§2.3).
5. Clamp stored widths to [0, 255] character units before conversion.

Outline collapse needs no logic: when Excel collapses a group it writes `hidden="1"` on the member columns themselves; `@collapsed` marks only the summary column and hides nothing. We honor `@hidden` only. The same rule applies to rows.

## 3. Row height model

### 3.1 Sources and precedence

- Row heights are stored in points: `row/@ht` (double, clamp to [0, 409.5]). **A stored height counts only where `row/@customHeight="1"` says so.** Excel fits every other row anew when it opens the file (§3.2), larger or smaller, whichever program wrote the number. One kind of cell still reads it: what is turned or stacked and wraps is laid out in it first (§3.2 step 3).
- Default: `sheetFormatPr/@defaultRowHeight` where `sheetFormatPr/@customHeight="1"` fixes it, for the rows the file does not list and for the listed ones that state no height — unless any row of the sheet states one: then Excel fits the listed ones. It has the clamp of `row/@ht`: a stated 1000 or 1e300 gives rows of 409.5 pt in Excel (measured 2026-12-30, Excel 16.0.20625). Without `@customHeight` the attribute is not read, and a row is one line of the grid font.
- `sheetFormatPr/@zeroHeight="1"`: rows **without** an explicit `row` entry have height 0 (hidden-by-default sheets).
- `row/@hidden="1"` → height 0 pt.

A stated height is kept in quarters of a display pixel and carried over to the printer by the height of an empty row of the grid font on the two devices, `H` and `Hp` (34 and 121 for Calibri 11, §3.2):

```
quarters = Floor(ht * 168 * 4 / 72 + 0.5)
printed  = Floor(Floor(quarters * Hp / H + 0.5) / 4)      // printer pixels
pt       = printed * 0.12
```

996 stated heights in 12 grid fonts come out exactly.

**On a sheet without a `sheetView`, `ht` and `defaultRowHeight` are counted with 96 in place of 168** (measured, RE-1890: 120 heights in four grid fonts, and the same heights beside them on a sheet that has a view). Such rows are printed 96/168 as high as the file says; columns, and rows Excel fits, are as on any other sheet. Files that state no view are written by some libraries, never by Excel.

### 3.2 Auto row height

Every row whose height §3.1 does not fix is as high as the highest of its **columns**, in display pixels. A column counts in the format it has in that row — the cell's, else the row's (`@customFormat`), else the column's, else the default — whether it holds a cell or not, and also when it is hidden or part of a merged range of that one row.

**Two kinds of cell ask for nothing** (measured 2026-12-30, Excel 16.0.20625, the unpublished oracle-probe record FS-03-pages): one in a merged range that goes over several rows, whatever its font; and an empty one whose format turns or stacks its text, in a merged range also one that holds a text. Where no column asks for anything the row is as high as a line of the default format.

1. **A line.** Each column asks for one line of its font: `line = em + descent + 1`, in display pixels, with `em` as in §2.1 and the descent of the `OS/2` Windows pair rounded to a pixel. A font that stands higher than its em, or states a leading, adds `max(ascent − em, (leading − 1) / 2)` twice, above and below the baseline. Up to 3 pt a line is `5 + 2 * sizePt` pixels. The font is the named one, as for a column (§2.1): a family that nobody measured is read out of its own file where something is written in it, and is Arial where no file has it. Where the font file has a `VDMX` table the measured pixels of `spec/fonts/excel-line-metrics.txt` hold instead.
2. **Text that asks for more lines.** Only text is divided, and a merged cell never is. With wrap (§8.5) the cell asks for as many lines as §8.5 divides it into, and a line feed ends a line; without wrap a line feed is nothing. Here the text is counted as Excel counts it on the display: each character's advance in whole pixels, one after the other, in a width of

   ```
   c     = px(w) − pad(MDW)
   width = c − max(2, Floor(Floor(c / MDW) / 4)) − indent
   ```

   which gives the lines of 3,358 of 3,360 measured rows (forty sentences in ten widths and six fonts, and under eight alignments); in the other two an indent is rounded by a pixel. A stretch between two line feeds is as high as its highest run; superscript adds 0.17 em and subscript 0.21 em.
3. **Turned text** asks for the box round it: `width * sin + (em + 1) * cos + free + 2` pixels, with `free = 2 * Floor((d + 3) / 4) + 1` by `d`, the widest digit of the cell's own font; this is within three pixels of Excel up to 14 points and within 2.5 % at 20 and 28 (measured in three fonts); stacked text for its number of characters times the line, and 2. A number, a date, a boolean and an error that is turned asks as its text would; Excel gives it up to 3 pixels more at a slant. **What wraps as well** is laid out first, in the height `R` that the file stores for the row, with or without `@customHeight`.

   - **At a slant**, a text, a number, a date, a boolean or an error that has room in `R` on one line asks for the box round it, as without wrap. What has none, and what shows nothing, asks for nothing; the text is divided and the number becomes hashes (§8.1, §8.6), and the row stays as high as the file stores it. So a date at 45° that Excel saved in the row it had fitted prints whole, and in a row of the default height it does not.
   - **At ±90° and stacked**, a text is divided in `R`, and where the column has room for that many lines it asks for the longest of them: `n = Floor((px(w) − free) / line)` lines at ±90° and `n = Floor((px(w) − free − 2) / line)` stacked. Where it has not, the text asks for the lowest row in which its lines stand side by side: the least length that divides it into `n` lines or fewer, and `free + 2` pixels, or the letters of the longest column times the line, and 2. Where its line feeds alone make more than `n` lines it asks for nothing at ±90° and for one letter stacked. A column too narrow for one line, `n = 0`, is no bound: the text asks for the longest of its lines in `R`, however many they are, and for as little as just said where there is no `R`. A number, a date, a boolean or an error is not divided and asks as without wrap.
   - Where the row stores no height, or the sheet's own, and any other row of the sheet stores another one, `R` has no end at ±90° and stacked: the text asks for its whole length.

   Measured 2026-12-31 and 2027-01-01, build `16.0.20625`: six angles and stacked in four widths, fifteen cases at five sizes in three fonts, 24 letters in 70 widths in four fonts, where `n` is Excel's in every width; and 2,600 rows with and without a stored height, of which all but four are within 1.6 pt of Excel's: a slanted number in italics, which Excel gives 3.5 pt more, and a slanted letter and `TRUE` in 24 points, 2.3 pt more.
4. **Together.** Bottom-aligned text stands on one baseline, so the row is at least the highest ascent plus the deepest descent of such cells; text at the top or in the middle asks for its own height. `row/@thickTop` and `@thickBot` add a pixel each. A row is at most 956 pixels.
5. The result is printed as in §3.1, with four quarters to the pixel.

An empty printed row of a font is `ascent + descent + leading + 8 + max(0, ascent − em)` printer pixels, on the same terms.

**A calculated workbook** (FS-11 §3) is fitted as Excel does it, when it reads the file and before it calculates: a formula counts with the result the file holds, or as an empty cell where it holds none, in its font and format, and nothing is fitted again. So a long text that is calculated stands in a row of one line, and the row of a long result of last year stays high. Read in Excel 16.0.20625 on 2026-12-31, the same for fifteen kinds of cells and six ways a program writes the workbook (`REC/calculated-page`).

**Two things are not as in Excel yet, and not reported** (read in the same version on 2027-01-01):

- **Rows below the first window.** Excel fits only the rows that its window shows before it calculates, and those below it afterwards, to the new result. Of a list of 60 rows the calculated texts stand there whole from row 41 on, and here in one line. The window held 40 rows of 14.6 pt, 20 of 29.25 pt or 8 of 73.5 pt, each counted as high as the file states it; on a sheet that is scrolled down or shown smaller it reaches further. This is so on a sheet that is not in front, and on the one in front where a program has switched off the updating of the screen.
- **Rows that Excel has measured itself.** In that window a row keeps the height the file states also without `@customHeight` (§3.1), if the workbook was saved on a display like the one it is opened on: `fonts/@x14ac:knownFonts` is 1, `sheetFormatPr/@x14ac:dyDescent` is that of the display (0.4 for Calibri 11 at 168 dpi), and every row has an `x14ac:dyDescent`. A template whose results a program took out keeps its high rows in this way.

Shrink-to-fit never affects row height. Spill never affects row height. A row Excel fits is reported as `F-LAY-row-auto` where its height differs from the one §3.1 states.

### 3.3 Hidden rows

Height 0; they are kept in the range (harmless), contribute nothing to pagination budgets, paint nothing, and their cells never spill or receive spill.

## 4. What gets printed

### 4.1 Print areas

- Per sheet: defined name `_xlnm.Print_Area` with matching `@localSheetId`. Value may be a comma-separated union: `'Sheet1'!$A$1:$F$40,'Sheet1'!$H$1:$M$40`.
- FS-10 §2's `--range` replaces that name for the sheets it qualifies, **for one run**: a sheet with an override paginates over the override's rectangles and its own `_xlnm.Print_Area` is not read at all — not unioned with it, and not consulted when the override turns out to be empty. Everything below this bullet then governs the override exactly as it governs the stored name, because the rectangles arrive through the same grammar (FS-01 §4.6) and reach this clause as the same `NameArea` list. One rule does *not* carry across: a `--range` qualifier **selects** the sheet, where a stored name that names another sheet is no print area at all (below).
- Each range is paginated **separately, in the order listed**; the resulting pages are concatenated. Ranges are clamped to sheet limits (XFD / 1048576).
- Explicit print areas are **not trimmed** — an explicit area that is mostly empty still produces its full page grid (pages may be blank). Excel exports `$A$1:$E$1048575` over 32 rows of text as 20,165 pages (`16.0.20625`, 2026-12-31); its `PageSetup.Pages.Count` says 1 for such an area and is no witness.
- **A whole-column (`$A:$H`) or whole-row (`$3:$9`) member ends with its content on the axis it left unstated.** Such a reference names one axis and says nothing about the other; FS-01 §4.6 fills the silence with the grid's own extent — rows 1–1,048,576 for a column range, columns 1–16,384 for a row range — so that axis is the *format's* and not the workbook's. Excel prints it from the first row (column) to the last cell that counts **in the band itself** (measured, RE-1890, Excel `16.0.20625`, the unpublished oracle-probe record FS-03-range-start): `$A:$E` over a value in `D4` prints four rows, and `$A:$B` over values in `A5` and `D40` prints five. What counts is what §4.2's clauses (a), (b), (c) and (e) count — hidden or merely styled cells do not, a merged range or a picture counts where it reaches into the band; whether what (d) paints does was not asked, and it does not here. The *stated* axis is untouched — the bullet above governs it, so `$A:$H` on a sheet whose cells stop at column C still pages out all eight columns, blank ones included. A member with nothing in its band prints nothing, whether the sheet is empty or its content stands beside the band; when no member of the union leaves a rectangle, the sheet emits zero pages, `sheets[].printed=false` and **`W3021`**. All of it is Excel's own result, so every member records `F-LAY-print-area` `rendered`.
- **A rectangle that runs from the first row to the last one is a whole-column member, and one from `A` to `XFD` a whole-row member**, however it is written: Excel reads `$A$1:$E$1048576` as `$A:$E` and prints one page of it, where `$A$2:$E$1048576` is 20,165. **The whole sheet** — `$A:$XFD`, `$1:$1048576` or `$A$1:$XFD$1048576` — leaves both axes unstated and is §4.2's automatic range, texts that run over and filled rows included; on a sheet with nothing on it, it prints no page (RE-1942, all measured, same build and day). It stays an area that the file states: a blank page at the end is printed (§6.4), and the row numbers keep room for seven digits (§7; measured the same day with each of the three).
- A union's members are bounded in number only by the length of the name's text, and each member costs §2–§3 a grid of its own — one record per row and per column of the member, title bands included — however few pages it cuts to. FS-12 §5's `RENDLIO_MAX_GRID_ENTRIES` row (default 10,000,000; W8114, exit 4) is a **workbook total** charged with the sheet's whole sum before the first of its grids is built; §6.3 states the charge, and FS-12 §2 T18 the union of full-height areas under §3.1's `zeroHeight` that it exists to refuse.
- **A print area can be a formula**, `OFFSET(Data!$A$1,0,0,COUNTA(Data!$A:$A),5)` for one. Excel works it out each time it prints. FS-01 §4.6 says which formulas are worked out here, and hands this clause the rectangles they give. A formula that gives a number, a text or an error is no print area, and §4.2 decides.
- Unresolvable/#REF!/malformed value, or a formula that is not worked out here → `W3006`, `F-LAY-print-area` `approximated`, and §4.2's range in its place, which one stray cell makes as long as the sheet.
- **The name is selected by `@localSheetId`, and every rectangle of it has to be on that sheet.** If one is on another sheet, or on one the workbook does not have, the whole name counts for none, the rectangles of its own sheet with it: Excel prints what is on the sheet, by §4.2, and so does this engine. `W3006` says so (resolves ~~OPEN-21~~; measured 2026-12-30, Excel 16.0.20625, the unpublished oracle-probe record FS-03-pages). The names are compared without regard to large and small letters.

### 4.2 Used-range trimming (no print area)

A cell is **significant** iff any of:

a. it exists in `sheetData` with a value. An empty text is one, whether a formula left it (`t="str"` with an empty `<v>`, what `=IF(A1="","",…)` writes) or the cell states it, and so is a formula whose result the file does not carry: Excel prints as far as such a cell (measured, RE-1890 and RE-1301);
b. its cell-level `@s` style resolves to a fill or a border: a pattern other than `none`, a gradient, any of the four edges or a diagonal line (the last two measured, RE-1890). Font-only or number-format-only styling does **not** count;
c. it lies inside a merged range, whether or not anything stands in it (measured, RE-1890). **Merged whole rows and whole columns count only where the file states something**: a range that reaches column XFD counts in each stated row as far as the last cell the file has there, with a value or without, and one that reaches row 1,048,576 counts in each stated row over its whole width. So a title merged over `A1:XFD1` is one page, and over `A1:XFC1` it is 1,821 (measured 2026-12-31, RE-1966, 36 sheets, every page count is Excel's);
d. it shows a sparkline (FS-04 §9), whatever else it holds (sheet `LeadSpark`);
e. (M1S) a drawing's frame reaches it, over `Sheet.Drawings`, the frames FS-01 §2.1's drawing part carries. **A frame that ends on the edge of a column or a row takes the next one too** (measured 2026-12-30 on 39 sheets, Excel 16.0.20625, the unpublished oracle-probe record FS-03-pages). A `twoCellAnchor` takes the cell its `xdr:to` names, whatever the offset in it, `0` included, and the one behind it where the offset is the whole width of the cell or more, or where the cell is hidden. An anchor that states a size ends at a whole printer pixel and takes the column and the row that begin there. A frame without a height or a width takes its cells too, whatever it shows, as a straight connector does; only one that lies exactly on the edge between two rows or columns takes none, unless it shows a line, its own or its style's (measured 2026-12-31 on 42 sheets). A turned frame takes the cells its corners reach, and one over nothing but hidden rows or columns takes none (both measured 2026-12-30, `tools/oracle-probe/fs19-shapes.py`). What Excel counts beyond a frame's anchor is **OPEN-49**. Which cells a frame takes on an axis that has run out of extent — every column hidden, or `sheetFormatPr/@zeroHeight` — is **OPEN-52**, implemented as "the outermost column and row that have any extent, and nothing at all on an axis that has none". **A frame Excel hides (`xdr:cNvPr/@hidden`), and one that is set not to print (`xdr:clientData/@fPrintsWithSheet="0"`, `objectPr/@print="0"`, `x:PrintObject`), cover no cell and extend nothing — measured, not implemented-and-hoped** (the first in RE-1241, the unpublished oracle-probe record FS-03-pictures §7.1): two identical pictures anchored past the first page's body height, one hidden, printed one workbook apart, gave two pages visible and one page hidden. That closed **OPEN-50**; `DrawingAnchorBounds` keeps its `frame.Hidden` guard because Excel does the same. **OPEN-52's "nothing at all on an axis that has none" arm is measured too**, and more strongly than the row asked (§7.2): on a sheet with two cells of content and a 100 pt picture at the origin, hiding every column made `PageSetup.Pages.Count` **0** and the workbook's PDF carried no page for the sheet at all — so such a sheet is not merely a narrower extent but a sheet with no printable content, which is this section's own **W3021**. What stays open in OPEN-52 is the *clamp* half — which column a frame hanging past a grid that still has extent is clamped to.

f. a text runs over it that is wider than its own column. Excel prints every column such a text touches, though nothing stands in it (measured, RE-1890, 60 workbooks). It is the text §8.8 lets run into its neighbours, and three more that run past their column too: one turned by an angle, by the box round it; one centred over several columns (`centerContinuous`); and a text its format adds something to. **The lines of a slanted text that wraps stand side by side** (§8.6), so it reaches as far as the last of them, 255 at the most, and half of `Floor((d + 3) / 4)` further where it stands at the left; its row counts with the height the file states, else with the default one. A slanted text whose cell has a border moves with it (§9.3): upwards it reaches further by that, whether it wraps or not. Of 55 such texts at seven angles in columns of a character and a half, 49 end in Excel's column and six in the one beside it. One that is repeated (`fill`, §8.2) is counted to the end of its last copy, and so is a number that is; hashes, which are drawn once, end in their own column (measured 2027-01-01, 5 sheets). Not any other number, a level text that wraps, a shrunk one, one in a merged range, and none in a hidden row; a value in a hidden column does not stop it. Counted in printer pixels, each character as wide as §2.1 has it, with `d` the widest digit of the cell's font:

```
left      reach = Floor((d + 3) / 4) + indent + text      // from the left edge of its column
centred   reach = (column + text + Floor((d + 3) / 4) - 1) / 2
turned    text  = min(text * cos, row / tan) + em * sin    // upwards; turned downwards it runs to the left, and so does text at 90 degrees that states no alignment (§8.2)
```

   With 31 widths about the edge of a column, left-aligned and centred, the column that is touched is Excel's in every case. `text` is what §8.8 prints of it, its first 1,024 characters, and `indent` is §8.4's. On a sheet that states a scale all of this is counted at the printed size — the letters, the digit, the em, the columns and the row — but for the indent, which stays as wide as at 100 %: twelve levels reach 31 columns of two characters further at 25 %, and not eight. Measured (2026-12-31, build `16.0.20625`, 124 sheets at seven scales from 25 to 400 %): every column is Excel's but for eight of the 40 turned texts, which touch one more. A sheet that is fitted to pages is counted at 100 %: **OPEN-67**. A turned text ends where its row ends: `row` is the height somebody set, or 409.5 pt for a row that is fitted. Of 81 workbooks about the edge of a column, 10 to 75 degrees, the column is Excel's in 77; in the other four the row is within 1 pt of the height at which one more column is touched, or within 6 pt at 75 degrees. A turned text is counted whole: 3,000 characters turned by one degree take 37 pages across in Excel, though 1,024 of them are printed (measured, RE-1890);
g. a row with a fill or a border as a whole (`row/@s` with `customFormat`), or a column with one (`col/@style`), paints there. Excel keeps its rows in blocks of 16 — 1 to 16, 17 to 32 — and looks at every row the sheet states, a bare `<row r="12"/>` too, as far as the last column in which that block states a cell, be it one without a value and a format, or one of a merged range that does not reach the last column of the sheet (measured, RE-1966). A cell the sheet states has its own format and not the row's or the column's, and a row with a `customFormat` that paints nothing hides the column's.
   **The columns that are found so count wherever the row stands; the rows only in the block of the last row the clauses above count.** Beside values in `A1:D2` and a filled row 1, an empty cell `H7` takes the print to column H, and an empty cell `H30`, of another block, does not. A filled row 12 prints to row 12; a filled row 40 adds no row, but with an empty cell `Z40` it takes the print of rows 1 and 2 to column Y, four pages across. Beside a filled column B an empty cell `A10` prints to row 10. In a sheet in which nothing else counts, filled rows of the first block print and filled columns do not (measured 2026-12-31 on 72 sheets, Excel 16.0.20625, the unpublished oracle-probe record FS-03-pages; 70 of them print the same here).

h. it lies in a table (`tableParts`), in the whole range of it, whether anything stands in the cell or not and whether the table's style paints it or not (measured 2026-12-30, the same record).

The format of a whole row or column makes nothing significant beyond (g).

**What a conditional-formatting rule paints makes no cell significant.** Excel prints a rule's fill, bar, icon or scale up to the end of the block and does not go on for it: a rule that fills a range larger than the values, and a colour scale over one, both printed the block of the values (sheets `LeadRule` and `LeadScale`; resolves OPEN-23). An empty cell with a fill of its **own** does extend the block, by (b) (sheet `LeadFill`).

**A cell that is centred across columns counts like one with a fill** (`centerContinuous` in its own `@s`), also where nothing stands in it: so a number centred over several columns has them all on the page (measured 2026-12-31, 37 sheets: numbers, dates, texts, wrapped and shrunk ones, and a value its format hides).

**Print range = the block from `A1` to the last row and the last column that hold a significant cell.** The far edges are the sheet's; the first corner is always `A1`, however far down and to the right the first cell stands (measured, RE-1890, Excel `16.0.20625`, the unpublished oracle-probe record FS-03-range-start). A value alone in `D4` prints four columns and four rows, with the value in the last of them. A sheet fitted to one page is scaled over the empty part too, and a centred one is centred with it. A sheet that runs from right to left begins at `A1` as well, which then stands at the right margin, and so does a sheet that holds nothing but a picture. No significant cells → the sheet emits zero pages, `sheets[].printed=false`, `W3021`.

**What stands in a row or a column without extent counts for nothing** (measured, one workbook per line, the same record; the first reading is RE-1455's, the unpublished oracle-probe record FS-03-hidden-row-pagination):

- **It does not move the end.** A value in `A1` and one in the hidden row 60 print `A1` alone: the 58 visible empty rows between them stay off the page, and so do the columns before a hidden last one.
- **It does not make a page.** A sheet whose every value stands in hidden rows, or in hidden columns, prints no page: this section's own `W3021` state. Visible empty rows and columns do not change that, whether they stand before the hidden content or between it, and whether or not the file states them.
- **A merged range counts while a row and a column of it are shown**, and then as a whole: `C5:C9` with its value in the hidden row 5 prints to row 9. A table, a sparkline's cell (d) and the block that (e)'s frames cover are asked the same way, the block as a whole. An empty merged range all of whose rows are hidden counts for nothing.
- **§4.1 is untouched.** Four hidden rows under an explicit `_xlnm.Print_Area` print **one page**, blank. An area the workbook states is not trimmed, so this rule is the automatic range's alone.

"Without extent" is what §3.1 and §2.4 step 2 say of an axis entry — a row carrying `@hidden`; a row the file does not state on a sheet with `sheetFormatPr/@zeroHeight`; a column whose winning `cols/col` carries `@hidden` or a width written as `0` — and one thing more: a row stated to be 0 pt high (`ht="0"` with `customHeight`). Excel was asked about each of them. A column whose width is above zero and comes to no pixel is the one that is read differently here: **OPEN-58**.

**A print area of whole rows (§4.1) is as wide as its texts run**, by (f); one of whole columns is not widened, its columns being stated.

**A text is cut at the end of the automatic range only where it is drawn wider than Excel counts it**, as with another font in the place of the one the workbook names. Then the walk of §8.8 ran out of columns at the range's own edge with text left over, and the cell records one `F-LAY-spill` **`approximated`** occurrence (FS-00 §3 R2). No warning code accompanies it — §16's table has no row for a clipped overflow and FS-00 §15 rule 2 bans inventing one. A text stopped by a neighbour that holds a value, by an explicit §4.1 print area or by the grid's own bound is cut there in Excel too and records nothing, and one that runs over the edge of a page goes on on the next (§8.8, which says when that is recorded).

**Not yet as in Excel**: a slanted text that leans by the border of the cell beside it alone, which is counted as though it stood upright; a filled row that names more columns in `row/@spans` than its block has cells, which Excel paints that far; and the row behind one with an `@outlineLevel`, which Excel takes for a stated one, both by (g).

### 4.3 Sheets and chartsheets

Sheet selection and order come from FS-10 (`--sheets`, `--active-sheet`; **default**: all visible worksheets and chartsheets in workbook order). The word *visible* qualifies the **default** and not the flags: an explicit selection — a name given to `--sheets`, or the `@activeTab` sheet `--active-sheet` resolves — selects its sheet whatever the workbook's `@state` says, which is FS-10 §2's ruling on ~~OPEN-18(a)~~ and is stated here because this clause owns the set the flags narrow and the two may not say different things about it. Order is still never the flags' — that half is FS-10 **OPEN-18(b)** and the walk is over the workbook. `--range` changes no sheet's membership of the set; it replaces the §4.1 rectangles of a sheet already in it. A chartsheet produces exactly one page, and what is on it is the next paragraph.

**A chartsheet is one page, with its chart in the size the file states** (RE-1941). Measured on Excel `16.0.20625` on 30 December 2026, one workbook per case, with A4 as the printer's paper (`tools/oracle-probe/fs03-chartsheet.py`); Excel `16.0.20430` answered the same in October. A chartsheet in the selection prints:

- **its own page**, sized and margined by its own `pageSetup` and `pageMargins` (§5, and §5's paragraph on a chartsheet), and counted by the page numbers like any other.
- **its chart at the size of the anchor.** The chart is the `xdr:graphicFrame` of the sheet's drawing, held by an `xdr:absoluteAnchor`. Its **top-left corner stands at the printable body's top-left corner plus `xdr:pos`**, which may be negative; it is **as large as `xdr:ext`**; and it is **cut at the printable body** (§5.4). Nothing is fitted, filled or scaled: 648 × 432 pt print as 648 × 432 pt, so A4 upright cuts the right part and A3 leaves half the page empty. What is cut does not continue on another page. A `@scale` written into the `pageSetup` changes nothing.
- **its header and footer**, §11 over the chartsheet's own strings: `&A` is its name, `&P` and `&N` count its page like any other (§11.3).
- **nothing in the frame, on a page that still prints**, when the chart is hidden (`xdr:cNvPr/@hidden`), set not to print (`clientData/@fPrintsWithSheet="0"`), anchored to cells (`xdr:oneCellAnchor`, `xdr:twoCellAnchor`: a chartsheet has no cells), or without an area.
- **the page all the same when the chart is of a kind FS-05 does not draw.** The frame stays empty and FS-05 §12 says which chart it was. Excel puts its newer charts (a waterfall, a treemap) on such a sheet as well.

**A further object of the drawing.** Excel also draws a shape that stands in a chartsheet's drawing beside the chart, over or under it as the drawing has it. This engine draws the chart only and reports the object `unsupported`. Excel's own files hold none: what a user draws on a chartsheet is stored in the chart, as `c:userShapes`, and is FS-05's.

**Four shapes Excel does not open**: a chartsheet without a `drawing`, one whose drawing is empty, one whose drawing holds no chart, and one that holds two charts. What a conversion does with one is **OPEN-64**.

**What the report says.** The page is one `F-LAY-chartsheet` occurrence at `rendered`, located on the sheet. A chart Excel prints as nothing is one at `skipped`, located on the frame; so is a further object that is hidden or set not to print. Every other further object is one at `unsupported`. A chartsheet without a chart prints no page and is one at `unsupported`, located on the sheet. No warning code: FS-00 §15 rule 2 bans inventing one. What is drawn inside the frame is FS-05's to report.

**However the chartsheet got into the selection** (it is visible, `--sheets` names it, `--active-sheet` resolves to it), it prints the same page in its place in workbook order, with `sheets[].printed=true` and `pages` 1 (FS-09 §2); `--split-sheets` writes it a document of its own (FS-10 §2), and `--range` cannot name it (FS-10 §2). A chartsheet that prints no page carries `printed=false`.

**A hidden sheet has no `F-*` id of its own and needs none**, which RE-784 states here rather than leaving to be inferred: RE-663's first corpus intake found `@state="hidden"` in 7 of its 328 admitted workbooks and `veryHidden` in 1, and reported both as constructs no registry row names. What a hidden sheet prints is decided by this clause and by nothing after it — the word *visible* qualifies the default, an explicit selection overrides it, and from there the sheet paginates exactly as any other because no rule in §4, §5 or §6 reads `@state` a second time. So the construct moves a sheet's **membership** of the set, which `F-LAY-cli-sheet-export` already names (FS-10; fixture `LAY/hidden-sheet-selection`, whose workbook hides two of its four sheets and prints each when named), and not how any sheet renders. A sheet the default left out is not silent about it either: it carries `sheets[].printed=false`, which is this clause's own record.

## 5. Page setup

All from `xl/worksheets/sheetN.xml` `pageSetup`, `pageMargins`, `printOptions`, `sheetPr/pageSetUpPr`. The `r:id` link to `printerSettings*.bin` is ignored (device-specific binary; everything print-semantic is in the XML).

**A chartsheet's setup (§4.3) is read from `xl/chartsheets/sheetN.xml`, and its schema gives it less to say.** `CT_Chartsheet` carries `pageMargins`, `pageSetup` and `headerFooter`, and no `printOptions`, no breaks and no `pageSetUpPr`. Its `pageSetup` (`CT_CsPageSetup`) has the paper, the orientation, the first page number, `@blackAndWhite` and `@draft`, and none of `@scale`, `@fitToWidth`, `@fitToHeight`, `@pageOrder`, `@errors` and `@cellComments` (ECMA-376 5th edition, Part 4's `sml.xsd`). So §5.1, §5.2, §5.4, §5.5's `@blackAndWhite`/`@draft` row and §11 apply as written, the scale is 100 % with no `F-LAY-scale` occurrence, and §6.5's centering and §7's gridlines and headings have no input. What the schema does not give a chartsheet is not read even when a producer writes it.

**A `diagnose` resolves this section as a conversion does,** because it is one that writes no document (FS-09 §5).

### 5.1 Paper size

`pageSetup/@paperSize`. If `@paperWidth`/`@paperHeight` are both present (ST_PositiveUniversalMeasure, e.g. `210mm`, `8.5in`; units mm|cm|in|pt|pc|pi), they override the code. A pair with a side outside 1 pt … 14400 pt, which no page of a PDF can have (FS-08 §7), reads as not stated. Unknown code without explicit dimensions → Letter + `W3001`.

**A sheet names no paper** when it states neither both dimensions nor a code: it has no `pageSetup`, its `pageSetup` leaves `@paperSize` out, or the code is `0`. It prints on the run's **default paper**, FS-10 §2's `--default-paper`: Letter, the file format's own default, unless the run says otherwise. Nothing is reported, because nothing is approximated. The option reaches no other sheet: one that names a paper keeps it, and one with an unknown code did name one, so it stays Letter + `W3001`.

Excel asks the printer. Measured on 2026-12-29 with Excel 16.0.20625 and "Microsoft Print to PDF" holding A4: a sheet without `pageSetup` and a sheet with code `0` print on A4, the printer's paper; a `pageSetup` that only leaves the attribute out prints on Letter, and on the printer's paper if it says `usePrinterDefaults="0"`. This engine has no printer to ask, and to a person who names a default paper the three are one case: the workbook says nothing about paper.

In the same export codes 2 and 10, Letter and A4 "small", came out on the whole sheet of Letter and of A4, and codes 17 to 19, 24 to 26, 29 to 31, 33 and 34 in the sizes below. The printer has no paper for codes 4, 14, 15 and 16 and printed them on its own A4; their rows are the sizes the file format gives them. It has none for 21 to 23, 32, 35, 36 and 38 to 41 either; those have no row, because their size is not measured.

| Code | Name | Size | Points (w × h, portrait) |
|---|---|---|---|
| 1 | Letter | 8.5 × 11 in | 612 × 792 |
| 2 | Letter Small | 8.5 × 11 in | 612 × 792 |
| 3 | Tabloid | 11 × 17 in | 792 × 1224 |
| 4 | Ledger | 17 × 11 in | 1224 × 792 |
| 5 | Legal | 8.5 × 14 in | 612 × 1008 |
| 6 | Statement | 5.5 × 8.5 in | 396 × 612 |
| 7 | Executive | 7.25 × 10.5 in | 522 × 756 |
| 8 | A3 | 297 × 420 mm | 841.89 × 1190.55 |
| 9 | A4 | 210 × 297 mm | 595.28 × 841.89 |
| 10 | A4 Small | 210 × 297 mm | 595.28 × 841.89 |
| 11 | A5 | 148 × 210 mm | 419.53 × 595.28 |
| 12 | B4 (JIS) | 257 × 364 mm | 728.50 × 1031.81 |
| 13 | B5 (JIS) | 182 × 257 mm | 515.91 × 728.50 |
| 14 | Folio | 8.5 × 13 in | 612 × 936 |
| 15 | Quarto | 215 × 275 mm | 609.45 × 779.53 |
| 16 | 10×14 | 10 × 14 in | 720 × 1008 |
| 17 | 11×17 | 11 × 17 in | 792 × 1224 |
| 18 | Note | 8.5 × 11 in | 612 × 792 |
| 19 | Envelope #9 | 3.875 × 8.875 in | 279 × 639 |
| 20 | Envelope #10 | 4.125 × 9.5 in | 297 × 684 |
| 24 | C sheet | 17 × 22 in | 1224 × 1584 |
| 25 | D sheet | 22 × 34 in | 1584 × 2448 |
| 26 | E sheet | 34 × 44 in | 2448 × 3168 |
| 27 | Envelope DL | 110 × 220 mm | 311.81 × 623.62 |
| 28 | Envelope C5 | 162 × 229 mm | 459.21 × 649.13 |
| 29 | Envelope C3 | 324 × 458 mm | 918.43 × 1298.27 |
| 30 | Envelope C4 | 229 × 324 mm | 649.13 × 918.43 |
| 31 | Envelope C6 | 114 × 162 mm | 323.15 × 459.21 |
| 33 | Envelope B4 | 250 × 353 mm | 708.66 × 1000.63 |
| 34 | Envelope B5 | 176 × 250 mm | 498.90 × 708.66 |
| 37 | Envelope Monarch | 3.875 × 7.5 in | 279 × 540 |
| 43 | Japanese postcard | 100 × 148 mm | 283.46 × 419.53 |
| 66 | A2 | 420 × 594 mm | 1190.55 × 1683.78 |
| 70 | A6 | 105 × 148 mm | 297.64 × 419.53 |

mm → pt conversion constant: `72 / 25.4` exactly; table values are rounded to 2 dp for display, the implementation computes from the exact constant.

### 5.2 Orientation

`pageSetup/@orientation ∈ {default, portrait, landscape}`; `default` = portrait. Landscape swaps width and height of the resolved paper size.

**On a chartsheet the missing `pageSetup` and the missing attribute are two cases** (measured, §4.3). Without a `pageSetup` the page is **landscape**. With one, a missing `@orientation`, or `default`, is portrait. The paper is §5.1's either way: a chartsheet that names none prints on the run's default paper.

### 5.3 Scale and fit-to-page

Effective scale `s` (integer percent):

1. If `sheetPr/pageSetUpPr/@fitToPage` ≠ true: `s = clamp(pageSetup/@scale default 100, 10, 400)`; out-of-range values clamp with `W3002`. Done.
2. Fit mode: `fw = @fitToWidth` (default 1), `fh = @fitToHeight` (default 1). `0` means that axis is unconstrained. Both 0 → `s = 100`.
3. The manual page breaks of an axis with a target are **ignored** (`W3005` info if any existed). Those of an axis left free (`0`) count: a sheet fitted to one page in width and any number in height begins a new page at every row break, and the breaks do not change the scale. Measured on 16 sheets (RE-1890, the unpublished oracle-probe record FS-03-printed-grid).
4. Fit never enlarges: the search range is [10, 100].
5. **Excel does not look for the largest scale that fits.** For each axis with a target it starts at 100 and, as long as the sheet takes too much of the wanted pages, guesses the next scale from what the pages of this one leave free. For one page and no titles that ends at the largest scale that fits; from two pages on, and with titles, it is often a smaller one. All lengths are whole printer pixels at the scale `s`; `page` is the printable width at 100 % less the 7 pixels of §6.3, and `n` the target:

   ```
   band   = all titles of the axis (§6.1), wherever they stand
   fill one page after the other, and begin a new one where the next column would pass room - 2 pixels:
     room = page             // on the first page, and on one that begins before the last title or on it
     room = page - band      // on every other
   waste  = what the pages before the last one leave of their room, on the average; 0 where there is one page
   taken  = all columns of the area + n * band              // and once the printed row numbers, where there are any (§7)
   if there are at most n pages and taken + (pages - 1) * waste <= n * page, or s = 10: done
   s      = Floor(s * Floor(100 * n * page / (taken + (n - 1) * waste) + 0.5) / 100 + 0.5)       // at most s - 1, at least 10
   ```

   A page that holds one column wider than its room leaves less than nothing: that counts against what the other pages leave. On an axis with titles such a page does not count at all.

   **Every title counts for every wanted page**, and in the area besides if it stands there: also titles that no page repeats, because the area ends with them, lies before them or lies inside them. So twelve columns of the default width, two of them repeated, are fitted to one Letter page at 64 %, although 74 % would hold them.

   Measured with Excel 16.0.20625 (the unpublished oracle-probe record FS-03-pages): on 2026-12-30 on 539 sheets fitted to one to seven pages, across, down and both, of equal and of unequal columns, with hidden ones, with titles and with several print areas, and on 2026-12-31 on 57 sheets with titles of every size before the area, in its middle, at its end and behind it. Every one is at Excel's scale (resolves ~~OPEN-63~~) but four, whose titles are wider than the page and which are fitted to two or three: **OPEN-65**. Of 20 sheets more, made on 2026-12-31 so that a page begins on the last of the titles at one of the steps, 14 are at Excel's scale and six are one to four points off; no rule was found that gives all of them. A larger scale can still cut fewer strips where an axis repeats titles; that is **OPEN-26**, and these steps do not rest on it.
6. The rows are asked the same way, with the printable height, `fh` and the title rows. A title outside the area is as wide or as high as any other column or row (§2.2, §3).
7. **The targets hold for each print area by itself** (§4.1), and all of them print at one scale: `s` is the smallest that any area asks for on either axis. If an axis still has more pages than its target at `s = 10`, emit `W3014` and proceed at 10.

**Every column and every row of a scaled page is a whole number of printer pixels** (measured, RE-1890): `Floor(printed * s / 100 + 0.5)`, with `printed` the pixels of §2.2 and §3.1. So 14 columns of 434 pixels are 14 of 278 at 64 %, 3,892 in all, and not 3,889. Read off 40 widths at 42 scales in two fonts, and off sheets of 9 to 40 columns and 44 to 199 rows that Excel fitted to one page: the scale, every edge and every page break are Excel's.

Scale application: pagination runs in unscaled "sheet space" against inflated budgets `printable / (s/100)`, over the widths and heights whose scaled value is that whole number of pixels; at emission every coordinate, font size and glyph advance is multiplied by `s/100`. Frames that hang on cells follow the scaled cells.

### 5.4 Margins and the header/footer bands

`pageMargins` attributes `left,right,top,bottom,header,footer` are **inches**; × 72 → pt. If the element is absent use Excel's Normal preset: left/right 0.7″ (50.4 pt), top/bottom 0.75″ (54 pt), header/footer 0.3″ (21.6 pt). A margin past 14400 pt, the largest page side, is held to that: it leaves nothing of any page either way, and Excel keeps whatever is stated, 1e300 as well (measured 2026-12-30), which is a coordinate no PDF can hold.

- Printable body rect: `x ∈ [left, pageW − right]`, `y ∈ [top, pageH − bottom]`.
- Header band: the header block's **top** edge sits at `y = header` (distance from page top). Lines stack downward. The body does not move for it — if `header ≥ top` the header can overlap body content; render both, no warning (matches the format's semantics).
- Footer band: the footer block's **bottom** edge sits at `y = pageH − footer`. Lines stack upward.

### 5.5 Remaining attributes

| Attribute | Rule | Milestone |
|---|---|---|
| `pageSetup/@firstPageNumber`, `@useFirstPageNumber` | see §11.3 | M1 |
| `pageSetup/@pageOrder` | see §6.4 | M1 |
| `pageSetup/@errors` | error-cell display text: `displayed` → FS-02 string as-is; `blank` → empty; `dash` → `--`; `NA` → `#N/A` | M1 |
| `pageSetup/@blackAndWhite`, `@draft` | what prints then is below the table; feature `F-LAY-bw-draft` `rendered` | M1 |
| `pageSetup/@cellComments` | `atEnd` and `asDisplayed` print the notes (§16). What is missing of them is `F-LAY-comments-print` `unsupported` or `approximated` at its cell, and `W3016` once for the sheet; a value the schema does not have prints none and is `unsupported` | M1 |
| `pageSetup/@horizontalDpi`, `@verticalDpi`, `@copies`, `@useprinterDefaults` | no PDF semantics; PNG dpi comes from FS-10 options; ignored silently | — |
| `printOptions/@horizontalCentered`, `@verticalCentered` | §6.5 | M1 |
| `printOptions/@gridLines`, `@gridLinesSet` | §7 (print iff `gridLines="1"`; `gridLinesSet` is legacy and ignored) | M1 |
| `printOptions/@headings` | §7 | M1 |

**Black and white, and draft** (measured on 31 December 2026 with Excel 16.0.20625, on some two hundred printed sheets; `LAY/black-and-white` holds one sheet asked for in the four ways, and `tools/oracle-probe/fs03-black-and-white.py` makes it). Neither turns the page into the greys that a printer would make of it, and neither changes how many pages there are.

| | `@blackAndWhite` | `@draft` |
|---|---|---|
| Text of a cell, and its underline and strike-through | black, also what was white, a link, or coloured by a number format or a rule | in its own colours, so that white text stays white |
| Fills: a cell's own, a pattern, a gradient, a table style's, a rule's, a colour scale's | none | none |
| Data bars, icons, sparklines | none; a text beside an icon stands where it stands beside one | none, and the same |
| Check boxes in cells (§8.11), measured on 1 January 2027 | none, and no TRUE or FALSE in their place | none, and the same |
| Borders, a table style's too, and diagonals | black, each in its own style, also what was white; only a line in the system's background colour (§9.1) stays white, measured on 1 January 2027 | none |
| Gridlines (§7) | as ever, and also where a fill would hide them | none |
| Headings (§7) | as ever, a filter's blue numbers too | the letters of the columns alone; the numbers and the lines are left out and their room stays |
| Header and footer (§11) | a section that is one text in one look on one line, without a picture, is black. Every other keeps the colours that its string states (see below): a code that changes the look after the first text is enough, one before it or one that states the look there is does nothing. Pictures are grey | as ever |
| Shapes, text boxes, lines, groups (FS-19) | a fill of any kind is white and a line black, both as opaque as they were, and so is every side of a cube or a can; no fill stays none; the text is black, its bullets and one filled with a gradient too | none |
| Their shadows and glows (FS-19 §6), measured on 1 January 2027 | a shadow, one inside the shape too, is black and a glow white, whatever their colour and as strong as they were; a soft edge and a reflection are those of what prints | none |
| Diagrams (FS-19 §9.4), measured on 1 January 2027 | as shapes, but for those that the diagram's layout keeps for a picture: the picture in one is grey, and so is the colour of an empty one | none |
| Pictures, and SVG ones | grey, as opaque as they were; a photograph stays one (§14.1). What a picture stands on is the grey of its colour and not white, its own line is black, measured on 1 January 2027 | none |
| Embedded objects (§14.3) | the picture grey, the box white, its line black | none |
| Charts (FS-05) | FS-05 §7.2 | none |
| Slicers (§14.2), measured on 1 January 2027 | the lines of the frame and of the heading black, each in its own style, but one in the system's background colour; the fills, the words and the buttons with their lines in their colours | none |
| Timelines (§14.2) | printed in their colours, the frame too | none |
| Notes as displayed (§16.2), measured on 1 January 2027 | the words black, with the lines under and through them; the box, its outline, its shadow and the line to the cell in their colours | none; their boxes count for the printed extent all the same |
| Notes at the end of the sheet (§16.1), measured on 1 January 2027 | black | printed |
| Form controls (§14.4), measured on 1 January 2027 | printed: what fills one is not white but the grey of its colour, its line and its words are black, and a scroll bar with a thumb is `#F0F0F0` where it is white on any other sheet, its track `#C8C8C8` | none |

- **Both together** are a draft whose text is black.
- **A chartsheet** follows `@blackAndWhite` and not `@draft`: its chart prints in draft too.
- **Grey** is `(2126·R + 7152·G + 722·B + 5000) div 10000` over the three sRGB bytes as they stand.
- **What has no `&K` colour in a header or footer of several looks or lines** has that of the workbook's first font (§11.4).
  Excel prints it black, and only where that font is white, `#FFFFFF`, it stays white. This is not followed yet: here it has
  the font's colour, as on a sheet in colours, and the report does not say so. Under a first font that is black or white
  there is no difference. Measured on 1 January 2027 on 1,680 headers and footers, twenty strings under seventeen first fonts.
- **White text that is turned or stacked stays white in Excel** where its script joins or reorders its letters (asked were
  Arabic, Persian, Hebrew, Hindi, Bengali, Tamil, Thai and Khmer, and emoji), and nobody can read it there. Here it is black,
  as it is in Excel when it stands level, in any other script and in any other colour. Measured on 1 January 2027 at six
  angles and stacked.
- **What a draft leaves out is no loss:** its drawings, data bars, sparklines and check boxes in cells are `skipped` in the report — a shape is `rendered` with a sentence of its own, as one set not to print is (FS-19 §10.2) —, a picture's bytes are not read, and a chart is not drawn. They still count for the printed extent (§4.2), and links of cells stay links.
- **Which shape of a diagram its layout keeps for a picture** stands in a part that is not read. Every picture in a
  diagram is therefore grey here, and the report says so (`F-LAY-smartart`): one in any other shape Excel leaves white.
  An empty shape kept for a picture is white here and not grey.
- **`@bwMode`**, by which DrawingML says what an object does in black and white, changes nothing in Excel's print of a shape. A picture that says `hidden` there is missing on Excel's page and is drawn here.

Three silences in §5.1–§5.5 that this table and its neighbours do not settle are recorded as **OPEN-16** (explicit paper dimensions that are half-stated or unreadable), **OPEN-17** (an enumerated print attribute outside its declared set) and **OPEN-18** (a `pageMargins` present with only some of its six attributes). Each names the fallback that ships meanwhile; none is an inferred Excel behaviour.

## 6. Pagination

### 6.1 Print titles

`_xlnm.Print_Titles` per sheet; value may hold a row range (`$1:$2`), a column range (`$A:$B`), or both (comma-separated). Invalid → `W3012`, titles ignored.

- Title rows print at the top of every page whose first body row is **after** the last title row; pages that naturally contain the title rows do not duplicate them; pages entirely above/left of the titles get none.
- Title columns symmetrically for column strips.
- **On a page that begins inside the titles Excel does otherwise:** it repeats those that stand before the page's own first row or column, on the first page of a print area too. With `$A:$D` repeated and the print area `C1:J40` fitted to one page it prints A to J; this engine prints C to J, and the report does not say so. Measured 2026-12-31 on 19 sheets, Excel 16.0.20625.
- Titles are taken from the sheet even when the print area excludes them; hidden title rows/cols have size 0 (effectively skipped).
- Titles consume budget on every page they appear on: `bodyBudgetH(page) = printableH/(s/100) − Σ heights(titleRows)` (sheet-space), same for widths. For the scale of a fitted sheet they count by a rule of their own (§5.3 step 5).
- **A sheet that repeats every one of its columns (`$A:$XFD`) or rows (`$1:$1048576`)** has no page at all in Excel's own PDF, fitted or not (measured 2026-12-31 on eight sheets). This engine prints it and repeats nothing on that axis, `F-LAY-titles` `approximated`.

### 6.2 Manual breaks

`rowBreaks`/`colBreaks` with `brk` children. `@id` is zero-based per ECMA-376 §18.3.1.3 — "breaks occur above the specified row / left of the specified column" — which means: **a break after 1-based row/column number `@id`**. Only `@man="1"` breaks are honored (non-manual ones are Excel's cached auto-breaks; we recompute our own). `@min/@max` spans are ignored — every break is treated as full-width/full-height. Breaks at or outside the print range edges are no-ops. In fit mode they count on an axis without a target only (§5.3 step 3). A break referencing a hidden row/col is still honored positionally. The breaks of a pivot table are not among them (§6.7).

### 6.3 Automatic pagination algorithm

Run per print area (§4.1), in sheet space. Let `budgetW = (printableW − 0.84)/(s/100)`, `budgetH = (printableH − 0.84)/(s/100)`, `titleW = Σ` visible title-column widths, `titleH = Σ` visible title-row heights, `EPS = 0.005 pt`.

Column strips (row bands are the identical algorithm transposed):

1. `cols` = the area's columns left→right, **including** width-0 (hidden) columns, which simply add 0.
2. Start strip 1 with the area's first column. For each strip: `avail = budgetW − (stripFirstCol > lastTitleCol ? titleW : 0)`.
3. For each next column c with width w: if the strip is non-empty and `used + w > avail + EPS` → close the strip **before** c (never split a column) and start a new strip at c.
4. If a strip's very first column alone exceeds `avail`: it gets a strip of its own (§6.6).
5. A manual column break after column k forces the current strip to close after k (non-fit mode only).
6. Trailing strip closes at the area's last column.

**The 0.84 pt is measured**: Excel keeps seven printer pixels of the printable width and height free, with gridlines and without. A column that ends 4,253 pixels into the 4,260 of Letter stays on the page, one that ends at 4,254 does not; on A4 it is 4,113 and 4,114 of 4,120. §5.3's scale search uses the same budget.

Result: ordered lists `colStrips[]` and `rowBands[]`; pages = their cross product. A page slice records `{r1,r2,c1,c2, hasTitleRows, hasTitleCols}`.

**The cross product is capped.** Strips are bounded by the area's column count and bands by its row count, so the page count is bounded only by the addressable sheet — an explicit print area over nearly all of it (§4.1 prints explicit areas untrimmed), or a cell in its last row and column on a sheet without one, is tens of millions of pages before any emitter runs. FS-12 §5's `RENDLIO_MAX_PAGES` row (default 10,000; W8113, exit 4) is a **workbook total** charged with each area's `strips × bands` the moment both axes are cut and before any of that area's pages is materialised, so a breaching area allocates nothing beyond its grid and its two axis passes; the run ends under FS-12 §10's no-partial-output protocol rather than emitting a clamped document. The count W8113 quotes is the total the pagination reached, including the area that breached it, and the warning names that area: where a stray cell made it that long, its far corner is the cell. The cells of those pages, those of their shown rows and of their shown columns, are charged at the same moment against `RENDLIO_MAX_CELLS` (W8108).

**So is the grid.** The cost the page cap leaves — one `RowMetric` per row and one `ColMetric` per column of each area's grid range (§2, §3, §13), built before the axes are cut — is linear in the area's extent but not in its page count: §3.1's `zeroHeight` makes every unstated row a zero-height row, so a full-height area is one page under step 3 and 1,048,576 records under §3, and a §4.1 union repeats it per member (FS-12 §2 T18). FS-12 §5's `RENDLIO_MAX_GRID_ENTRIES` row (default 10,000,000; W8114, exit 4) is a **workbook total** charged with the sum over a sheet's areas of (rows + columns of the grid range, §6.1's title band included) the moment §4 has decided the rectangles and §6.1 the titles — before the first grid of the sheet is built and before any `F-LAY-row-hidden` occurrence is recorded for it — so a breaching sheet allocates nothing; the run ends under FS-12 §10's protocol. The sum is charged per sheet rather than per area because every area's grid range is known at that point and every area's grid of a sheet is retained together until the sheet's pages are built. The count W8114 quotes is the total the layout stage reached, including the sheet that breached it.

### 6.4 Page emission order

`pageSetup/@pageOrder ∈ {downThenOver (default), overThenDown}`.

- `downThenOver`: `for j in colStrips: for i in rowBands: emit(i,j)` — the whole first strip top-to-bottom, then the next strip.
- `overThenDown`: `for i in rowBands: for j in colStrips: emit(i,j)`.
- Multiple print-area ranges: all pages of range 1 (in the sheet's page order), then range 2, etc.

**The pages behind the last one that holds something are left out.** Excel stops after the page, in this order, on which the last thing of the sheet stands; a blank page before that one is printed. A sheet of three strips by two bands whose last strip holds something in its first band only prints five pages. What counts is what §4.2's (a) to (h) count, each by its last cell; a filled row of (g) that stands below the last row that prints counts there, by the last column it paints; a frame that ends exactly in the corner where four pages meet does not reach the fourth of them.

It is so on the automatic range (§4.2) alone. All pages are printed where the file asks for them itself: with a print area of any kind, the whole sheet among them, with print titles (§6.1; a name Excel cannot read does not count), where the sheet is fitted to a number of pages on **both** axes, and where it asks for its notes at its end (`cellComments="atEnd"`, §16.1), whether it has any or not. Measured 2026-12-30 on 89 sheets, and with notes 2026-12-31 on 16 more, Excel 16.0.20625, the unpublished oracle-probe record FS-03-pages.

### 6.5 Centering

Per page: content block = titles + body slice at final scale. The block stands **0.48 pt** (four printer pixels, half the outline of §7) in from the left and the top margin, whether or not an outline is printed; a drawing is anchored to the margin itself. `horizontalCentered` → translate the block so that its width plus **1.8 pt** is centered inside `[left, pageW−right]`; `verticalCentered` likewise. A block larger than the page is centered the same way (resolves ~~OPEN-27~~, measured 2026-12-30): its two ends stand over the margins, and what is beyond the paper is lost at both. Headers/footers are never affected by centering. All three numbers are measured, at several scales: they do not scale.

### 6.6 Oversized single cells

Measured 2026-12-30, Excel 16.0.20625, the unpublished oracle-probe record FS-03-pages:

- **On a sheet that is not fitted no column is wider than the page.** One that is, after the scale, prints at exactly the printable width, in whole printer pixels, and everything in it is laid out in that width: its text wraps there, and what §4.2(f) and §8.8 let run on starts from there. The heights of the rows stay those of the column as the file states it.
- **On a sheet with `@fitToPage`, whatever its targets, the column keeps its width.** It runs over the right margin to the edge of the paper, and what is beyond is lost.
- **A row higher than the page keeps its height** in both cases and runs over the bottom margin to the edge of the paper. So does a column that is not wider than the page and shares it with repeated titles.

`W3003` and `W3004` name such a column and such a row once, not once per page. They are information: Excel prints the same, so nothing is approximated.

### 6.7 The pages of a pivot table

Two things that a pivot table does to the pages stand in its own part (FS-01 §4.11) and nowhere on the sheet.

**A field with `pivotField/@insertPageBreak` ends a page behind each of its items**, together with the subtotals and the empty row that follow the item. The last item stays with the grand totals. This holds on a fitted sheet too, whatever the number of pages. **One field does it for the whole pivot table**: the innermost of those on the rows that ask for it (sheets `EndsBoth`, `EndsFolded`), and never the last field there, the place of several value fields being one too (`EndsNone`, `EndsLast`, `EndsValues`). On the columns Excel has no such ends (sheet `EndsColumn`).

Excel does not know all of these ends beforehand. It asks for the next one where a page begins by itself: at the start of the sheet or of the print area, behind a full page and behind such an end, and **not** behind a manual break. The answer is the end of the item that the page goes on with; where the page begins with a subtotal, an empty row or a total, it is that of the first item after it. If the end would stand right behind the first row of an item on the page, the row of an outer item's label counted, there is no end on this page at all, and none of the later ones that would follow on it either: they come back with the next page that begins by itself (sheets `Left…`, `Singles…`, `EndsBoth`). So a folded item at the head of a page ends none, and one with rows before it on the page does (sheets `EndsFolded` and `EndsFoldedInner`).

**With `@itemPrintTitles` a page begins with the labels of the items it goes on with.** Where the first row of a page, behind the titles it repeats, is not the first of an item, the labels of the outer row fields stand in it once more, each in its own column. The first column of a page has those of the outer column fields in the same way, each in its own row. What counts is the row or the column the page begins with, also a hidden one, and then nobody sees them (sheets `Hidden`, `ColumnsHidden`).

- There are none for a field that shares its column with the next one, as in the compact form, none in a row of grand totals, and none over a cell that shows something already.
- Such a label is the cell of the item: its text, its alignment, its own font and number format. Fill, lines and the font of the style are those of the place where it stands now (sheet `Formats`).
- Before the label of a row field there is the room of §8.12 when the row is one of an item, also for a field whose own labels have none. Over the columns the label of a field has it, when the column is one of an item, where the rows have a field behind the one of the same number, the place of the values counted: with two fields on the rows the outermost label, with three the next one too, whatever the column fields have (sheets `ColumnsInner…`, `ColumnsOnRows`).

`@fieldPrintTitles`, which repeats the head of the pivot table, needs no rule: Excel writes it into the workbook as print titles (§6.1).

Measured on 2026-12-31 and 2027-01-01, Excel 16.0.20625, `tools/oracle-probe/fs01-pivot-paint.py`, book `pages`, on 63 sheets, and where pages end on 455 more by chance. Two of those end otherwise: both have manual breaks among the ends of the pivot table. Eight more have fewer pages in Excel, which prints those of the first columns alone when the last row or column to be printed is hidden or empty, in a sheet without a pivot table as well. The fixture is `LAY/pivot-pages`; `PivotBreaks` and `PivotTitles` in `Rendlio.Layout` are this section. A page that a pivot table ends is one `F-LAY-breaks` `rendered`.

## 7. Gridlines and headings

**Gridlines** (`printOptions/@gridLines="1"`, M1): drawn as `line` ops on every interior and boundary edge of the cells the page shows: its slice of §4.2's used range (auto), the empty first rows and columns included, or of the full explicit print area, and the title rows and columns it repeats (§6.1). Never outside them.

- Color: **sRGB (0,0,0)**, width **0.12 pt** (one printer pixel), solid, at every scale. **Measured** (OPEN-5). The constant lives in one place (`LayoutConstants.GridlineRgba`). The grey Excel draws gridlines in *on screen* is not on paper.
- **The outline.** On every page of a sheet that prints its gridlines Excel draws a heavier line round the printed block, **0.96 pt** (eight printer pixels) and black, centred on the block's outermost edges, over fills and borders, with closed corners (`GridlinePage.Outline`). Measured on every exported page, at every scale.
- Suppression: an edge is not drawn as a gridline where (a) a border (any style ≠ none, incl. CF borders) paints that edge, or (b) either adjacent cell of the **sheet** has an effective fill, on this page or not (measured 2026-12-30, sheets `GridColumn` and `GridRow`), and a cell of a merged range has its first cell's (§8.9); edges adjacent to hidden rows/cols with zero extent don't exist. (c) A vertical line that a text runs over is left out in that row, on every page the text reaches, also where one page ends and the next begins: from four pixels of the printer (0.48 pt) before the text arrives at it (2026-12-31, at 9, 11 and 12 pt, texts set to the left, to the right and in the middle). At the edge of the text's own cell Excel leaves the line out from the same distance on (2026-12-31, Calibri 11, five scales from 50 to 200 %); here it goes only where the text comes nearer than two pixels to it (§8.10). A text that an indent sets as a whole beyond the edge of its own cell takes the line there away too (sheet `FourDeep` of `STY/pivot-style-parts`). Under a text centred across several cells (§8.2) every line between two of them is left out, however short the text is, on each page that shows a part of the text (measured, RE-1890, RE-1940, 2027-01-01; sheets `TextOver` and `GridColumn`). Under a repeated text the lines go from its first copy on the page to the end of the last one. A slanted text takes the lines under the box round its letters, as far as they stand within the row; one that is centred takes them as far on either side as it would reach from that edge of its cell. A cell that leans (§9.3) takes those under it from its foot to the tops of its sides (measured 2026-12-31, fixture `turned-lines`).
- **Where the repeated titles meet the page's own cells** two edges of the sheet lie on one line, the one after the last title and the one before the first cell. The line is there when either of them has one and the first cell has no fill of its own, and it lies **over** the fills: a dark heading over a plain cell has it at its edge (measured 2026-12-30, Excel 16.0.20625, `tools/oracle-probe/fs03-borders.py`, sheets `GridColumn` and `GridRow`; `LAY/page-windows` holds them).

**Headings** (`printOptions/@headings="1"`): row numbers in a band to the left of the cells and column letters in one above them, on every page, whether the gridlines print or not.

- **Size.** Both bands are measured in the font of the Normal style (§2.1) at the size it has on the page, `size × s/100` rounded to a twentieth of a point, in whole printer pixels. With `d` the widest digit of the font at that size:

  ```
  width  of the numbers = d * Max(3, digits) + 2 * (Ceiling(d / 4) + 4)     // digits of the row below
  height of the letters = one line of the font, as an empty printed row has (§3.1)
  ```

  In Calibri 11 that is 173 by 121 pixels at 100 %, 220 wide from row 1000 on, and 106 by 75 at 60 %. The bands do not shrink with the page as a column does.
- **The row the numbers keep room for** need not print. With a print area it is the last row of the area as the file states it, of several areas the largest: 1,048,576 for whole columns and for the whole sheet, so `$A:$H` over 60 rows has a band of 361 pixels, and `$A$1:$H$60` one of 173. Without a print area it is the last row the sheet states, be it empty or hidden (`<row r="1005"/>`), or the last of a merged range that ends above row 1,048,576 (RE-1966); not one that only a drawing, a sparkline, a validation or a link reaches. Measured 2026-12-31 on 54 sheets, 53 of them with Excel's band. The other repeats the rows 1004 and 1005 beside the area `$A$1:$C$20`: Excel keeps room for four digits there, this engine for three.
- **Room.** They stand on every page and take their size from the width and the height of §6.3 and of §6.6. They belong to the content block, so §6.5 centers them with it, and the cells and drawings begin behind them. In §5.3 they count otherwise: once in all, as one more column as wide as the band is at 100 % (173 pixels for three digits) and one more row of 121, whatever the number of pages, and they are left out where the pages are filled.
- **Lines**, as heavy as the outline above and black: round everything that prints, between the headings and the cells from edge to edge, and between every two letters and every two numbers, those within their band alone.
- **Text**: the Normal font, black; the numbers of the rows a filter chooses among are blue (`#0000FF`): all rows of `autoFilter/@ref` but the first, of the sheet's own filter and of a table's, while a `filterColumn` of it states a criterion. A filter that only shows its buttons or only sorts colours none (17 sheets). A heading stands in the middle of its cell, half a line (0.48 pt) to the right. The letters stand half a line and the descent of the font above the lower edge, the numbers where a cell of that row aligned to the bottom has its text. One that is larger than its cell is cut half a line inside it.
- A hidden column or row has no heading, a page that repeats titles (§6.1) repeats theirs, and a sheet with nothing to print has no page for them.
- On a sheet that is read from the right (`sheetView/@rightToLeft`) the numbers stand to the right of the cells, and the text 1.2 pt (ten printer pixels) to the left of the middle.

Measured 2026-12-30 and 2026-12-31, Excel 16.0.20625, the unpublished oracle-probe record FS-03-pages: at 60, 100 and 150 % in Calibri, Calibri bold, Arial, Aptos Narrow, Times New Roman and Tahoma, in Calibri at 43 more scales (at 78 % alone Excel's digit is a pixel wider than its width in the font rounds to, and the band five), and on 68 sheets that are fitted to pages, every one at Excel's scale. A sheet with `@draft` prints its letters alone (§5.5). The warning `W3007`, which stood for headings that did not print, is no longer raised.

## 8. Cell content layout

**Every record this section writes is worded at the cell, and the pass that writes them does not run per cell.** It runs per cell **and per page**: §6.1's repeated title band lays one sheet row out again on every page that repeats it, and §8.9's merged range is laid out by every page its union reaches, so one cell reaches the rules below once for each page that draws it. An entry taken where the ops are emitted would therefore be counted once per drawing, which makes every count this section contributes to the report — and every `W3011` row — a property of the paper rather than of the workbook: the same sheet at another `@paperSize`, `@scale` or print area would publish different numbers for identical ink, and a workbook that repeats a title row would publish inflated ones for every paper. So a cell's entries are recorded **once for the sheet, by its reference**, however many pages draw it. That is FS-00 §3 R2's "at the moment of decision" read for a pass that re-executes decisions — a page drawing a cell again is not a second decision about it — and it is the reading §14's per-frame paragraph already states in general ("the report a frame's content owes is owed by the decision to draw it and not by pagination"). §8.6's `W3017` paragraph and §8.9's "a cardinality cannot depend on how many pages then draw the range" are this same rule written down for the two records whose cadence was noticed first; it governs the rest of this section's alike — `F-LAY-halign`, `F-LAY-halign-fill`, `F-LAY-halign-cc`, `F-LAY-halign-justify`, `F-LAY-valign`, `F-LAY-indent`, `F-LAY-wrap`, `F-LAY-shrink` with its `W3011`, `F-LAY-spill`, `F-LAY-rotation`, `F-LAY-stacked`, `F-LAY-print-errors`, and §8.5's `F-TXT-linebreak` entry (FS-06 §12's, recorded here). **A cell's records are admitted or dropped as one drawing**, not entry by entry. **The one record in this section whose cadence is not the cell is `W3017`**, which §16 words over the sheet. And **some are owed by the drawings that take them rather than by all of them**: they are the records whose trigger — or whose choice of status — reads what the page *handed* this drawing rather than what the cell states, and the pass is handed two such things. **The first is `wIn`**, the inner width of the box this drawing was handed, and `OPEN-43`'s rect is what can hand one anchor cell a different `wIn` on each page: §8.7 step 4's floor (`F-LAY-shrink` `approximated` with its `W3011`) and §8.5's dictionary break (`F-TXT-linebreak` `approximated`). **The second is what the page shows of the sheet**: a text that runs over the edge of a page is drawn again on the next one (§8.8), and there as here it asks for its overflow into a neighbour (`F-LAY-spill` `rendered`), for its loss at the end of the automatic range (`F-LAY-spill` `approximated`, §4.2) and for a rest that Excel may leave out (`F-LAY-spill` `approximated`, `OPEN-61`). Each of these is owed **once per cell it is taken for**. For the rest, the first drawing is the first occasion, because their triggers read the cell's format and its value rather than either of those two — the alignment, justify and indent entries, §8.6's rotation and stacked arms, `F-LAY-wrap`'s own trigger ("wrapped, or more than one line") and `F-LAY-print-errors`. That division is a reading of each record's own trigger and **not** an inference from the pass being pure over its site: purity gives "the same arms" only where the site is the same one, and `OPEN-43` is this document's own statement that two drawings of one anchor need not be. Two consequences are stated rather than left to be derived: a cell's records are admitted or dropped as one drawing **for the arms that drawing takes as one**, and a cell whose two drawings differ under `OPEN-43`'s rect can carry **both** statuses of one id, a faithful drawing and a deviating one, each recorded once. The alternative to that second one is silencing the deviation, which FS-00 §3 R2 does not admit.

### 8.1 The cell inner box

For cell rect `[x, y, w, h]` (pt, at scale 1 in sheet space):

- **What a text leaves free beside it**, in whole pixels of the printer (0.12 pt) at every print scale, `CellMargins`:

```
q     = Floor((d + 3) / 4) + 2                          // d: the widest digit of the CELL's font, at the printed size
left  = q + 2,   right = q + 2,   a centred text 4 to the right of the middle
wrap  = q + 2 on the left, q − 2 on the right,   a centred text in the middle between the two
```

  So a text in Calibri 11 begins 1.92 pt from the edge of its cell and one in Calibri 24 begins 3.6 pt from it. **Measured** (RE-1484, build `16.0.20625`, the unpublished oracle-probe record FS-03-cell-text): seven sizes of nine fonts at 100 and 60 %, and four of them at 90, 70, 50 and 40 %, all within one pixel. For a level text the inner width is `wIn = w − left − right`.
- The size of a shrunk text (§8.7) keeps the box this section had before it was measured. Horizontal text insets: **1.5 pt (2 px) on each side** → inner width `wIn = w − 3`. Vertical insets: **0.75 pt (1 px)** top and bottom → `hIn = h − 1.5`. How far a level text stands from the upper and the lower edge is §8.3's, and where a turned or a stacked one stands is §8.6's.
- Borders and gridlines are stroked centered on the cell boundary coordinates and do not move the inner box.
- The number-format `*` fill marker (FS-02 hands layout an `OutFill(char)` segment, FS-02 §17) expands here: `copies = Floor((room − indent − the other advances) / adv(char))`, at least 0 and at most what makes the display 255 characters long, in the `room` of the next point and in whole pixels of the printer.
  - **The display stands where its alignment puts it**, with as many copies as it has. Under `General` that is the left edge, for a number too, and the middle for `TRUE`.
  - **What stands behind the fill ends at the right margin**, whatever the alignment is: `$` on the left edge, the digits on the right one, at any width. A right indent keeps its place there only where the section that is shown has no skip; with one, in front, in the middle or at the end, what follows the fill ends at the margin itself (the bracket of `_(* \(0\)` at every indent). A skip in another section of the format does not count (measured 2027-01-01). An italic display keeps 0.188 em on the right for the overhang of its last letter where it is right-aligned, and half of that where it is centred.
  - Centred across columns it fills the whole run. Sized down (§8.7) it has no copies. In a cell that wraps and under the alignment `fill` nothing is moved to the margin: there the display is one text (§8.5).
  - Measured (RE-1966, 2026-12-31, build `16.0.20625`): 1,065 cells in ordinary columns, each letter within 0.4 pt of Excel's, and merged ranges of up to 16,384 columns.
  - **Not yet as in Excel**: a text that is indented and too long for its cell, with something behind the fill, as under `@*."k"`: Excel puts the `k` at the end of the cells the text runs over, and here it follows the text (`F-NUM-fill-skip` `approximated`).
- **Where a display is divided, turned, stacked or repeated, it is one text.** Only on one level line is the room that a `_x` skip leaves as wide as its character. In a cell that wraps or that §8.5 treats as one, at every angle, stacked and under `fill` it is a blank like any other: a line may end there, `justify` and `distributed` widen it with the other gaps of its line, and at the end of a line it hangs over the edge. In a level cell that wraps, and under `fill`, the copies of a `*` are letters of that text too: as many as have room beside the rest in the room of a number, less the indent (once under `justify`, twice under `distributed`), and what they leave over stands at the end of the line and not behind the last copy. So `_($* #,##0.00_)` has no gap between the blanks and the digits there. A number that states no alignment begins at the left with them, and in a cell that shrinks its text too there are none. **Measured** 2027-01-01 (build `16.0.20625`): six formats under twelve alignments at five angles, two to five pieces in columns of three widths, and sixteen values in accounting formats under thirteen alignments in four sheets, fixture `spread-text`, sheet `Gaps`. One case of these is not Excel's here: a number without room in a cell that states both `wrapText` and `shrinkToFit`, which Excel divides like a text, prints as hashes.
- **Whether a number prints or `####` does** (FS-02 §17 rules 2 to 4) is decided here, on the printer and in whole pixels (`NumberRoom`):

```
room  = printed cell width − 2 * (Floor((d + 3) / 4) + 2)      // d: the widest digit of the CELL's font
fits  = indent + sum of the advances ≤ room                    // each as wide as §2.1 has it on the printer
```

  All of it at the size the page is printed in, §5.3's scale included. A `*` fill takes no room and a `_x` skip the advance of its character, or of a blank where it is one (above). For italic text the room is 0.188 em less, for the overhang of the last character. **Measured** (RE-1890, build `16.0.20625`, the unpublished oracle-probe record FS-03-printed-grid): numbers of one to nine digits in columns one display pixel apart, in seven fonts — at full size every one of 9,000 falls on Excel's side; at 60 % the edge is within one printer pixel, and for italic text within two.
  - A number that does not fit is replaced by `Floor(room / adv('#'))` hashes **in the middle of the cell**, whatever its alignment and its indent, 0.48 pt to the right. For a number typed in under `General` there is always at least one; for the result of a formula, and under any other code, a column with no room for one stays empty. (The cells of an array formula and of a data table are results to Excel as well. The file marks only the first of them, and the others count as typed in here.) Where the code has a skip, as the accounting formats do in front and behind, the `#` in that place is left out and the place stays empty; in a cell that wraps and under the alignment `fill` no `#` is left out. In a cell that wraps **and has an indent**, the same number of `#` stands in lines of `Floor((room − 2 · indent) / adv('#'))`, each in the middle of the cell, and a low row shows the lines §8.3 has it show: so a date too long for its cell may be six `#` in a wide column (measured: 1,344 cells in two fonts, one to three units, at 100 and 74 %).
  - A number typed in under `General` that is one digit long, or is shortened to one, prints also where it has no room, in the middle of the column: at 100 % in columns of 0.3 characters and more. (At 60 % Excel leaves one that narrow empty, and this engine does not.) Beside an indent Excel hashes it where it does not fit with the indent. This engine does so with a number shortened to one digit and not yet with one typed as a single digit: `5` with one unit of indent in Calibri 11 is `#` or `##` in columns of 2.8 characters and less, and prints here (measured 2026-12-31, 1,512 cells at 100 and 60 %). The result of a formula prints in the columns in which it prints under `0` and in no other (measured, RE-1484: five formulas in 12 widths and three fonts, at 100 and 60 %).
  - What stands here for a number holds for a date, a boolean and an error as well (FS-02 §17 rule 1).
  - **Centred across columns** (`centerContinuous`, §8.2) it has the room of the whole run and not that of its first column: `2026` prints over three empty columns that are each too narrow for it (measured, RE-1484: two fonts, runs of two and three columns, at 100 and 60 %). Where even the run is too narrow Excel cuts its hashes in a way of its own, often fewer of them and further to the left; here they are counted and placed like those of one column. All its columns are printed for that (§4.2).
  - A number is never divided and never spills: in a cell that wraps it is hashed as in any other. One §8.7 can size down is drawn small.
  - **A stacked number** is shortened under `General` to as many characters as it would have at 90°, but to nothing shorter than its shortest form: 1234567.89 is `1E+06` in a row of 40 pt, and 2024 stays as it is. In a format of its own it stays whole. The edge of the cell cuts it, and in a cell that wraps it is divided into columns like a text (§8.6). Only where the row has no room for one digit does it print as `#`. Measured 2027-01-01, build `16.0.20625`: eight numbers under `General` in twenty heights from 9 to 80 pt, in two fonts, with and without `wrapText`.
  - **Under `General` a number is shortened first**: FS-02 §11 writes it in the characters the room holds, `Floor((room − adv('-') for a negative one) / d)`, **as though the cell had no indent**. Characters are counted here and not widths: `1.5E-10` would fit where Excel prints `2E-10`. What comes out then has to fit like any other number, by the widths of its characters and **with the indent**, else it is hashed, and so is a number that has no such form. So beside an indent `1234.567` prints whole or as `1235` in some columns and as `########` in one between them, and `1234567890123` in bold Arial 11 is `#####` in a column of 6.1 characters, where five digits have room and `1E+12` has not (measured, RE-1484: 2,886 cells beside an indent and 1,014 without one, at 100 and 60 %). The same holds for a turned number. Measured with 41 values in 24 widths (`spec/excel-strings/narrow-columns.tsv`) and 16 values in 155 widths and four fonts.
  - None of this is reported: it is what Excel prints.
- **A turned value has to fit the height of its row**, by the same comparison along the text, whatever the width of its column:

```
at 90 degrees   room = printed row height − 2 * (Floor((d + 3) / 4) + 2)
otherwise       room = (printed row height − line * cos) / |sin|          // line: an empty printed row of the font (§3.2)
```

  Below it stand `Floor(room / adv('#'))` hashes, turned with it and in the middle of its column and of its row, whatever its alignment and its indent. In a cell that wraps, for `justify` or `distributed` too, slanted hashes are divided like a text (§8.6 step 1). Errors and `TRUE` and `FALSE` are hashed by the height of the row like numbers. **Measured** (RE-1890, RE-1342 and RE-1961, build `16.0.20625`, the unpublished oracle-probe record FS-03-printed-grid): 1234567 at 30, 45, 60 and 90 degrees both ways in 20 row heights, twelve readings at 10, 45, 80 and 90 degrees, and a number, a date, `TRUE` and `#VALUE!` at six angles in nine row heights, in cells that wrap and in cells that do not. A row without a stored height grows to the whole value first (§3.2).
- **A slanted number or date is as long as the height of its row lets it be**, and prints over the cells beside its own (§8.6).

### 8.2 Horizontal alignment

Effective `horizontal` from the resolved xf (`alignment/@horizontal`), exhaustively:

| Value | Rule | Milestone |
|---|---|---|
| `general` | by FS-02 classification: text → left; numbers/dates/times → right, both with their indent (§8.4) and, where the cell is turned, by the angle (below); booleans and errors → center, turned or not | M1 |
| `left` | left edge of inner box + indent (§8.4) | M1 |
| `center` | centered between the margins of §8.1, and moved by what stands there; an indent is not followed and reported (§8.4) | M1 |
| `right` | right edge of inner box − indent | M1 |
| `fill` | the text over and over, whole copies one behind the other from the left margin, over its cell and the empty ones that follow (below). Never spills | M1 |
| `centerContinuous` | run = this cell plus consecutive cells to the right whose style is also `centerContinuous` **and** which have no value; center the anchor's text across the union of the run's inner boxes; clip to the union; never crosses a merge or a cell with a value, an empty text among them. The run goes on past the edge of the page and of the range: the text is centred over all of it, and the page its anchor stands on shows the part that falls on it. What a later page shows of it stands below (measured, RE-1890, and 2027-01-01). Run conditions verified by OPEN-15 | M1 |
| `justify` | wraps, whatever `wrapText` states, and stretches the lines from margin to margin, all but the last of a paragraph and the last one that is drawn (below) | M1 |
| `distributed` | the same with every line, the last ones too. A line that has nothing to stretch stands in the middle. `@justifyLastLine` changes nothing | M1 |

**Justified and distributed lines** (measured 2026-12-31, build `16.0.20625`, fixture `spread-text`). Each **gap** of the line grows by the same, one in front of its first word too, and the words keep their letters as they are. Blanks side by side are one gap: `lamp  lake lens` has two, and both grow alike (measured 2027-01-01, sheet `Gaps`). A gap that goes on from one run of a text with several formats into the next is counted once and grows on both sides of the seam, and for each such seam the last gap of the line goes without. The blanks a line was divided at hang over its end (§8.5) and do not count. **Behind a cell with a Hebrew or an Arabic letter they do**, in every cell that is printed after it, on later pages and sheets too: such a line is stretched as though the blanks belonged to it, so its last word ends one blank before the edge, 3 pt in Calibri 11 (measured 2026-12-31; Greek, Cyrillic, Thai, Hindi and Chinese letters and an emoji in front change nothing). An underline is drawn for each word and not for the blanks between them, and so is a strikethrough here; an accounting underline goes from margin to margin and takes no notice of the indent. An **indent** keeps both sides free, so it counts twice for the length of the lines. A line that ends in a line feed is the last of its paragraph. A number, a date, `TRUE` and an error stay on one line, at the left under `justify`. Under `distributed` the gaps that the number format writes between its parts grow like those of a text, a `_x` among them (§8.1), and one without a gap stands in the middle; a number that has no room beside its indent is divided like a text. In a text with a Hebrew, an Arabic or a Thai letter, wherever it stands, nothing is stretched, and all its lines stand at the left. Excel does the same with each script that Windows sets by rules of its own, as far as it was asked; the other ones of the list (those of India, Lao, Tibetan, Myanmar, Khmer, Mongolian) are taken along unmeasured.

**A repeated text** (`fill`) runs over its own cell and over those that follow, as long as the file states them, they are empty, they have the same alignment and they are not merged; hidden columns are passed over. With `d` the widest digit of the cell's font and all lengths in pixels of the printer:

```
copies = max(1, Floor((width of the run − Floor((d + 3) / 4) − 8) / width of the text))
```

So one copy is drawn in any case, and what runs over the end of the run is cut there. Nothing else is: no copy is begun that has no room. A line feed is not drawn and moves nothing, but each copy counts with the room of a character the font does not have for it, like a tab (§8.5): so fewer copies have room. `wrapText` and `shrinkToFit` do nothing, and a text of several formats is drawn in the font of its cell. A number is shortened or hashed for its own cell first and then repeated; hashes are drawn once. In a merged range the run is the range. After 1,024 characters it ends, in the middle of a copy too, and the rest of a wide range stays empty (measured, RE-1966). **Measured** 2026-12-31 (build `16.0.20625`): fixture `spread-text`, and eight strings in 14 widths and four fonts at 100, 74 and 50 %, where every cell has as many copies as Excel prints. At a slant one copy stands in each cell of the run, and at ±90° and stacked the text is drawn once, as without `fill`, a line feed in it too. An alignment that spreads lines over the height sets it at the foot (§8.3).

**What a later page shows of a repeated and of a centred text.** Excel looks for **the first column of the page that holds a value in one of the page's rows**, `C`. An empty text is a value, and so are one in a hidden row between others, one in a hidden column (then the next column that shows stands for it) and a merged range that reaches into the page. A border and a fill are none, nor is what stands in hidden rows at the head or the foot of the page or on the pages above and below it. Repeated title rows and columns are asked by themselves.

- Of a text that is **repeated** the page shows the copies from the one on that reaches over the beginning of `C`, in step with those on the page of the cell, to the end of the run. Nothing stands to the left of that copy, however much of the run falls on the page there. A single copy that is longer than its run goes on in the same way.
- A text that is **centred across columns** it shows whole, as far as it falls on the page, if the run reaches `C`.
- Where the page's columns hold no value, nothing of either is drawn.

A print area that begins to the right of the cell is such a page too. **Measured** 2027-01-01 (build `16.0.20625`): 36 sheets, and fixture `spread-text`, sheet `Pages`.

**Every word is as wide as Excel prints it** (`PrintedText`): the advances of its characters in the font the workbook names, each rounded to a pixel of the printer. The letters of the drawn face move apart or together, each by the same, where a word of the named font is 0.9 to 1.4 times as wide; one that stands for a font outside that range keeps its own advances. **No two letters are moved further apart than 0.09 of their size.** A reader of a PDF finds the words by the gaps alone: it takes a gap for a blank from 0.102 on in pdf.js, 0.11 in pdfium and 0.15 in MuPDF (measured, 31 December 2026). Where the embedded font holds no blank, because no text in it has one, pdfium goes by the next letter instead, and 0.09 is too much for it before `r`, `t`, `J`, a hyphen and a closing bracket (13 words in two of 329 public workbooks). Xpdf splits a word that stands alone in its line from 0.07 on, in nine of 335 public workbooks. That is not followed: the words would be narrower still than Excel's. What such a word then lacks of Excel's width stays free beside it: behind it in a text set against the left, before it in one set against the right, on both sides of it in the middle. So the words begin, or end, where Excel's do, and the line ends at its margin.

**Turned content that states no alignment stands where its angle puts it**, a text, a number and a date alike:

| angle | side |
|---|---|
| exactly +90° | right |
| above 0°, below +90° | left |
| below 0°, above −90° | right |
| exactly −90° | left |
| stacked (`textRotation="255"`) | centred, whatever the value is |

Under `justify` and `distributed` a slanted value stands at the left where it rises and at the right where it falls, whatever it is. At +90° and stacked a justified one stands at the left, at −90° at the right, and a distributed one in the middle.

**Measured** on 2026-12-31 (build `16.0.20625`): sixteen kinds of value, among them the results of formulas, at ±1°, ±15°, ±45°, ±75°, ±89°, ±90° and stacked, in four fonts, at each vertical alignment, in merged cells and in Hebrew. Fixture `turned-cells` holds a selection with Excel's own places.

### 8.3 Vertical alignment

`alignment/@vertical`: `top` | `center` | `bottom` (**default**) | `justify` | `distributed`. **Everything below is measured** (RE-1484, build `16.0.20625`, the unpublished oracle-probe record FS-03-cell-text): seven sizes of nine fonts, alone and mixed in one row, one to five lines, at nine scales from 100 to 10 %, all within one pixel of the printer. Everything is counted in those pixels.

**Excel lays a cell out in one of two ways.** A text of one format in a cell that does not wrap is *one line*, laid out at the size it is printed in. A cell that wraps, and one whose text has runs with a format of their own, is laid out *in lines* at 100 % and shrunk with the page. What stays free round the text keeps its number of pixels at every scale either way.

- **A line** is as high as its highest run and as deep as its deepest, so one large word makes its own line higher and no other. A run reaches `ascent + leading + 4` pixels above the baseline (less half of what its printed line falls short of the font's own numbers), and the rest of an empty printed row of its font (§3.2) below it. A text whose every run states a font of its own is as high as those, also in a cell of a larger font. A run that is raised (FS-06 §7) and laid out in lines keeps below the baseline what its font needs at full size.
- **`bottom`: one baseline for the whole row.** All cells of a row that hold one line and stand at the bottom share it, whatever their fonts, and an empty cell counts with the format it has:

```
D        = the deepest descent of those cells, on the display (§3.2);  n = that of an empty row of the grid font
b        = (D + 1) * (n + 1) / n * printed / display height of an empty row of the grid font + 1      // printer pixels
one line, at the scale s        s * max(b − 1, its depth + 1) − 2.5 * (1 − s)
the last of lines               s * (its depth + 1 + 2 * max(0, b − its depth − 1)) − 2 * (1 − s)
```

  A turned cell, one at the top or in the middle and a range merged over several rows have no part in `D`.
- **`top`**: the first line begins at the upper edge. **`center`**: the lines stand in the middle, three quarters of a pixel higher.
- **`justify`** and **`distributed`** divide the text like a cell that wraps and spread its lines over the height, each as far from the next: the first at the upper edge and the last so that its own depth ends at the foot of the cell. A single line stands at the top under `justify` and in the middle under `distributed`, and a repeated text (`fill`) at the foot under both, at ±90° and stacked too (measured 2027-01-01). Where the lines have no room, they stand as under `top` (measured 2026-12-31, at 100, 80 and 55 %, within 0.4 pt; fixture `spread-text`).
- **More lines than the row holds**: Excel prints the first ones only, as many as begin inside the row and at least one, and sets those by the rule of the alignment. It counts in whole pixels of the page, each line by itself (measured at 20 scales, the unpublished oracle-probe record FS-03-pages). So a low row shows the beginning of its text also where it is aligned with the bottom.

### 8.4 Indent

`alignment/@indent`, modulo 256: Excel keeps the count in a byte. 250 and 255 are indented as far as they say, 256 not at all, 257 by one, 300 by 44, 1,000 by 232 and 100,000 by 160, left- and right-aligned (measured, RE-1890). Applies to `left`, `right` and, for text, numbers and dates, `general`: from the side the content stands at (§8.2), turned content too. **Stacked text** (§8.6) an indent moves along its letters and not to the side: down from the upper edge under `top`, up from the lower one under `bottom`, not at all under `center`, whatever the horizontal alignment is (measured on 2026-12-31, build `16.0.20625`, indents of 1 to 3). The height that divides such a text is less by the indent, and by two of them where the text stands at neither edge or is spread. Under `justify` and `distributed` an indent keeps both sides of the lines free (§8.2), also those of lines at ±90° that are spread over the column (both measured 2027-01-01). **Measured (OPEN-2, resolved 2026-11-28):** 1 indent unit = 3 × the advance of U+0020 in the **workbook's Normal font at the Normal font's size**, the advance in whole printer pixels (21 for Calibri 11, so a unit is 7.56 pt). A page that is printed smaller does not shrink it: 63 pixels a unit at 100, 80 and 60 % (measured, RE-1484). Indent reduces `wIn` for wrapping and shrink-to-fit purposes.

**Under the other alignments an indent is not followed, and reported**: `F-LAY-indent` `approximated`. Excel moves a centred value to the left by the whole indent, `TRUE` and `#N/A` under `general` too, and one centred over several columns by half of it; the lines of a centred cell that wraps are broken earlier and stay centred; `fill` begins behind the indent, turned as well. Turned content that is centred it leaves alone. Measured on 2026-12-31 with indents of 1, 2 and 5; none of the test workbooks states one.

**The font is the half of that rule to be careful about, and it is not the cell's.** The rig run (the unpublished oracle-probe record FS-03-open-2-3-4-5 §2) measured Calibri, Arial and Times New Roman at 8, 11 and 14 pt in one workbook and got **one** indent step for all nine, while the same pages' rulers put those fonts' space advances between 1.80 and 3.96 pt — so the step cannot be proportional to the cell's advance. Holding the cell font fixed at Calibri 11 and varying only the `Normal` cell style then moved the step to 7.56 / 8.28 / 7.20 pt under a Calibri / Times New Roman / Cambria Normal, each exactly three times *that workbook's* Normal space advance. The committed `LAY/indent-units` fixture states `Normal` = Calibri 11 and prints 7.56 pt, which is the same number from a third direction. This is the same font §2.1 measures MDW on, and for the same reason: an indent is a grid quantity, not a text one.

### 8.5 Wrapping and line breaking

When effective `wrapText=1` (or alignment implies wrap — justify/distributed, on either axis). A turned text is divided by the height of its row and a stacked one into columns of letters (§8.6), at the same places:

1. Hard breaks: literal LF (U+000A) in the string always ends a line.
2. Soft breaks: a line of a cell ends **behind a space (U+0020) or behind a hyphen (U+002D)**, and at no other place. That holds in every language: Korean, Chinese and Japanese text is divided at its spaces, and not between two characters. What stands beside the space or the hyphen does not matter, so `010-1234` and `( a` may both be divided. A slash, a comma, an en dash, a soft hyphen, a tab, a no-break space or an ideographic space ends no line; a soft hyphen always prints as a hyphen. Greedy fill: place the longest prefix of these words whose width ≤ `wIn − indentPt + EPS`, **without the spaces it ends in and without one hyphen before them**. So a hyphen that has no room stands over the edge, and the line is placed as if it were not there; one that has room counts. It is seen as far as every upright text of a cell is (§8.10). Excel stops letting it stand there once it has laid out a text that needs shaping; the engine does not (OPEN-66). The widths are those of the **printed** size, before a sign kerns any pair (FS-06 §6.5): the advances of the font at `size × scale`, counted in twentieths of a point, each as wide as §2.1 has it on the printer, against §8.1's box in pixels of the page. So the same cell may put a word, or the letter where a long word is cut, on another line at 66 % than at 100 % (measured, RE-1484: 5,603 wrapped cells at eight scales; with the design widths rounded, which is what was counted then, the first line is Excel's in 2,789 of 2,798 in Calibri, and in Arial, Verdana and Times New Roman in 97 of 100 from 60 % up and in 89 of 100 below). A word wider than a whole line starts a line of its own and is cut between two characters wherever the line is full; what is left of it shares its last line with the words that follow. The spaces a line ends in hang over its edge: a right-aligned or centred line is placed by its visible text, the last line of the cell and a single one too, whether its spaces are typed or stand for the skips of a number format. Spaces in front of the text that no line could hold are one line of their own (both measured 2026-12-31, RE-1966).
3. Shape each line separately via FS-06 (runs split by font fallback/direction are FS-06's job; layout consumes shaped runs with widths).
4. Wrapped cells never spill; auto row height per §3.2.

A hard LF with `wrapText=0` ends no line and makes no row higher (measured, OPEN-7), and such a cell spills like any other text. It prints nothing, but it kerns the text it stands in (FS-06 §6.5), and **it takes room**: Excel counts the advance of a character the font does not have (`.notdef`) behind the end of the text, so a right-aligned text ends that much before its margin and a centred one stands half of it to the left. A tab, in any cell, counts the same way; for a tab Excel also prints the sign of the missing character over the next letter, and this engine does not (`F-TXT-shaping` `approximated`). A lone CR is nothing at all, and CR LF is one line feed. Measured (RE-1484) in three fonts.

**All four steps are applied, and step 2's words are a cell's own.** They were read off Excel 16.0.20625 on 31 December 2026: some two hundred texts in ten column widths each, in Calibri and in Korean, Chinese and Japanese fonts, with every ASCII sign and the usual dashes, spaces and quotation marks between two words, and in workbooks whose `Normal` font is a Japanese, a Chinese or a Korean one. Every line ended behind a space or a hyphen, or inside a word longer than the line. An Excel on a Windows set to another language is not measured. The one exception is the scripts with a dictionary, below. A candidate prefix is measured as one shaped stretch and not as a sum of its words' widths, because shaping is contextual. **The text of a shape and of a chart is divided otherwise.** In a shape no hyphen stands over the edge, and a line may also end behind another blank or a dash and beside a Chinese, Japanese or Korean character, where FS-06 §12 (UAX #14) allows it. Beside such a character Excel does so in Chinese and Japanese, and in Korean by the language the text states, which is not read here (FS-19 OPEN-53). In a chart it may end at every opportunity of §12, and a single unit wider than the line is placed alone and overflows. Fixture `wrap-hard-lf` pins step 1 under `wrapText` set and cleared; `wrap-greedy` pins step 2, its indent arithmetic and that §8.2's `justify` and `distributed` reach this section without stating the flag.

**A display of more than one piece is one text here.** A number-format code can put an FS-02 §17 skip (`_x`) or fill (`*x`) between two stretches of text, and FS-02 §1 makes such a display a *sequence*. In a cell that wraps Excel has it as one text: with one blank in the place of every skip, whatever the skip names, and with the copies of the fill where they stand. Step 2 then divides that text like any other, so a line ends at a skip as it ends at a typed blank, and the skips at the end hang over the edge. Measured 2026-12-31 (RE-1966, Excel 16.0.20625): 19 codes and texts in eleven or twelve columns of 2 to 11 characters each, set left and right; every line ends where Excel's does. Nothing in this section is `approximated`: a line that is wider than the box is step 2's word cut to one character, clipped by §8.10.

**No other character starts a line.** UAX #14 requires a break at U+0085, U+2028, U+2029 and a lone CR as well (LB4/LB5). Excel does not break there (OPEN-40): step 1's LF is the only one, and those characters reach the shaper as they do in a cell that does not wrap (U+000B and U+000C are dropped by FS-06 §6.1).

**The dictionary scripts are reported from step 2.** FS-06 §12 classifies the opportunities and owns one documented deviation: UAX #14 leaves Thai, Lao, Khmer, Burmese and their neighbours to a dictionary this engine does not have, so a run of one of them offers no interior opportunity and, longer than a line, is cut where the line is full and not between two words. §12 puts the entry here because a report entry needs a location and its own front is handed a bare string: a cell that **needed a soft break** — step 2's greedy fill broke one of step 1's segments into more than one line, or placed a single character wider than the line alone — and whose text carries a character of one of those scripts records `F-TXT-linebreak` as `approximated`, with a `detail` naming the script and what Excel does with it (`LineBreaker.DictionaryScripts` answers which are there). Burmese, Tai Le and New Tai Lue record nothing, because Excel divides them as it is done here, but for a space it may take to the next line (FS-06 OPEN-16); a cell that holds one of them beside Thai names Thai alone. A cell whose every segment fits on one line took none and needed none, and reports nothing. No warning code — FS-00 §8 closes the W5xxx set and W3xxx has none for it. Excel ends a line of Thai, Lao and Khmer between two words, and cuts Burmese, Tai Le and New Tai Lue where the line is full, as it is done here (FS-06 OPEN-16). **The two arms are decided from the two places that already know them, and neither costs a measurement**: whether the fill broke a segment is the division's own count, and whether a lone unit overflowed is the finished width of a drawn line, which §8.10's no-spill check reads anyway. Fixture `wrap-dictionary-script` pins both arms with the two controls that give the conjunction its meaning, and is FS-06 OPEN-16 (b)'s printable probe.

### 8.6 Text rotation

`alignment/@textRotation`: `0` none; `1..90` = counterclockwise degrees; `91..180` = clockwise by `(value − 90)` degrees; `255` = vertical stacked.

**Everything below is measured** (build `16.0.20625`, 30 and 31 December 2026, `tools/oracle-probe/fs03-turned-text.py` and `fs03-turned-cells.py`): five fonts in five sizes at three scales and eighteen angles, and the fixtures `turned-lines` and `turned-cells`. Turned, θ is signed: `v ≤ 90 → θ = +v`, upwards, `v ≥ 91 → θ = −(v − 90)`, downwards. Lengths are pixels of the printer (§2.1), `line` is an empty printed row of the font at full size times the scale (§3.2), `side = Floor((d + 3) / 4) + 2` with `d` the widest digit at the printed size, and `s` and `c` are the sine of |θ| and its cosine.

1. **Division.** Without `wrapText` a turned text is one line, and a line feed in it is nothing at a slant. At ±90° Excel sets such a text as though it ended before its first line feed; what follows goes on along the line, and where the whole of it is longer than the row, the row cuts it (measured 2027-01-01: ten texts under six alignments). With it, or under `justify` or `distributed` on either axis, it is divided by §8.5 into lines as long as the height of the row lets them be. The width of the column has no part in it:

   ```
   room = (height − 2 · side − (ascent + descent + leading) · c) / s
   ```

   At ±90° it is 3 pixels more. A slanted text has 255 lines at the most, and Excel prints nothing of what comes after them (measured with 1,200 letters in a row of 15 pt, a line for each). At ±90° Excel prints the first lines that have room beside each other, `1 + Floor((width − 2 · side − 3) / line)`, and leaves the others out.
2. **The lines of a slanted text stand at the same height, side by side**, and not behind each other across the text: `line / s` apart along the row. So a second line moves nothing up or down. Upwards the first line stands at the left, downwards at the right. At ±90° they are `line` apart. A cell that leans (step 6) centres lines that fall by the first of them: a longer one behind it moves the block by no more than 7 pixels at 100 %.
3. **Its place.** Along the row by §8.2 and up and down by §8.3. The letters keep `side` from the edges, and at a slant the distances shrink with the angle (`TurnedFrame.Place` has every number, within a few pixels of Excel). The longest line stands by the vertical alignment. The others stand against it by the horizontal one, at ±90° by the vertical one, which runs along the text there: flush at the foot of the cell for `bottom`, centred for `center`, flush at its head for `top`. A line that `justify` does not stretch stands where it begins, at the foot at +90° and at the head at −90°, and one that `distributed` does not stretch in the middle; one with a Hebrew, an Arabic or a Thai letter stands where it begins under both (measured 2027-01-01, fixture `turned-lines`, sheet `Heads`). An undivided line longer than its row counts only with the letters that have room in `height / s − 2 · (side − 2)`, so Excel prints its beginning, whatever the alignment.
4. **`justify` and `distributed`.** At ±90° the vertical one stretches the lines from the foot to the head of the cell, by the rule of §8.2, those of a number under `distributed` too, and the horizontal one spreads them over the width of the column. At a slant nothing is stretched or spread; vertically both stand where the text begins, at the foot where it rises and at the top where it falls.
5. **What cuts it.** Its row, the page, and a merged range that begins to the right of its cell. The cells beside it do not, whatever they hold: a slanted text or number runs over them, and so does a single line at ±90°. Where a page ends, a slanted one goes on on the next, and one that stands outside the print area runs into it. Several lines at ±90° end with their cell. **A single line at ±90° that is not longer than its row is high, with all that follows a line feed, is not cut by the row**: the letters begin a little inside the cell, so the last one stands over the other edge, and Excel prints it whole (120 headings, the row up to 3 pt higher or lower than they are long). At the last and the first row of a page, of the repeated title rows too, it is cut there, for nothing is printed beyond the rows of a page. In a merged range everything ends with the range.
6. **Borders and fills.** A slanted value whose cell has a border on any of its four edges, its own or that of the cell beside it, makes its cell **lean** (§9.3). Then its text keeps its distance from the leaning side and not from the edge of the column.
7. **IR emission:** the IR has no transforms (FS-08 §3.2). FS-06 §13 gives the outline of every glyph the shaper placed; layout turns its points and emits one `fillPath` per run, `nonzero`, in the run's text colour, and underlines and strikethroughs turned the same way as paths of four corners. Letters that stand far outside what the page shows are left out. `W3017` info says it once per sheet, with the number of runs: such text cannot be selected in the PDF. Revisit as OPEN-12.

**A slanted line is as long as its letters and no longer.** An underline and a strikethrough turn with it. An accounting underline goes from margin to margin in a level cell and is as long as the text in a turned one; Excel draws it only under the last of several lines and this engine under each. It stands further from the letters than here at every angle, and the report says so (`F-TXT-underline` `approximated`).

**A number format that fills its cell (`*`)** fills a turned one along the text, at every angle as long as `room` in step 1, at a slant 5 pixels longer. So a slanted value stands far outside its own cell. The fill is never longer here than the highest row, 409.5 pt, which only a merged range exceeds; there the report says so (`F-NUM-fill-skip` `approximated`, **OPEN-59**). Stacked, the character is repeated for each place the height has; Excel has one more or one less now and then, by a rule that is not known, and the report says that as well.

**`W3017` counts for the sheet, by its cells and not by its pages:** a cell in the repeated titles, and a merged range over several pages, count once, and §3.2's measuring pass does not count at all. The text of a shape that is turned is FS-19's, which counts it apart (`W4208`).

**Stacked (255):** split into grapheme clusters (UAX #29); shape each cluster; the letters stand one below the other, each in the middle of its column and `line` below the one before; emitted as ordinary upright `text` ops, one per cluster.

- **Without `wrapText`** it is one column. A line feed takes the place of a letter. The vertical alignment places the letters before the first line feed; what follows goes on below them and is cut where the cell ends.
- **With it** the text is divided by §8.5 into as many letters as the height holds, `Floor(height / line)`, and each line is a column of its own. The first one stands **at the left**. The columns are as far apart as a line is high, and together they stand by the horizontal alignment; `justify` and `distributed` put the first at the left margin and the last at the right one.
- **A text with a Chinese, a Japanese or a Korean letter anywhere in it is read from the right**: its first column stands where the last one of another text would, and the next one to the left of it. Under `justify` that is the right margin. Under `distributed` the first column stands at the left margin and the others go on to the left of it, as far apart as in another text, out of the cell, which cuts them: so Excel prints the first column alone. Which signs make a text one of these Excel has by a table of its own (`EastAsian`): the ideographs, kana and Korean syllables, and the signs of those blocks, but not the radicals and not the ideographs of the extensions. Measured 2027-01-01: 8 sheets, and the signs block by block; fixture `turned-lines`, sheet `Columns`.
- **Each column stands by the vertical alignment.** `justify` and `distributed` spread a column with a gap over the height of the cell, each gap by the same, `justify` all but the last column of a paragraph. A column without one stands at the head under `justify` and in the middle under `distributed`, and one of a text with a Hebrew, an Arabic or a Thai letter at the head under both (measured 2027-01-01, the same sheet).
- A text of several formats keeps them: each letter is as high as the line of its own font.
- **Excel draws no line under stacked letters**, whatever their font asks for, and neither does this engine; a strikethrough is drawn through each letter. An accounting underline makes Excel set the letters further apart. That is not done here and reported (`F-TXT-underline` `approximated`).
- An indent moves the letters up or down and not to the side (§8.4). The cell cuts them.
- Under `centerContinuous` the letters stand in the middle of the columns the text is centred across (§8.2), and a number is shortened to the width of those (§8.1).

**What is still otherwise than in Excel, and reported:**

- **Letters that are not in the code page of the font's `charset` stand level** in a slanted text: Excel prints such text by its old functions, letter by letter, and turns only what the code page has. So `Tiếng Việt` at 45° in a font without a `charset` prints level where Windows is a Western one, and so does a Chinese heading. A run with a Hebrew, an Arabic or a Thai letter is turned as a whole. This engine turns every letter (`F-LAY-rotation` `approximated`). Which letters an East Asian `charset` turns was not asked.
- **Lines of different heights**, by a run in a larger font, are all set as far apart as the highest needs; in Excel each has its own distance (`F-LAY-rotation` `approximated`).
- **Text at ±90° that is centred across columns** (`centerContinuous`) stands in Excel to the left of their middle, by the width of a column. Here it stands in the middle (`F-LAY-rotation` `approximated`).
- **Slanted text in Cambria**, neither bold nor italic, is printed by Excel 2.1 em lower, measured across the text, so that the edge of its row may cut it or hide it. Here it stands as in any other font (`F-LAY-rotation` `approximated`). Measured 2027-01-01 at eight angles in two sizes and at 60 %; thirty other families stand where step 3 puts them.
- **Stacked text that is centred across columns** and is longer than its row, or has a line feed: Excel prints the letters without room over the others. One of several words it prints further to the left. Here the text is centred and its cell cuts it (`F-LAY-stacked` `approximated`; measured 2027-01-01, six values in three heights, alone and over three columns).
- **`shrinkToFit`** at any angle and stacked: §8.7.

**And not reported, because it hardly shows:** Excel sets the letters of a turned text in whole pixels of the printer, which makes a long line up to 2 % shorter.

### 8.7 Shrink-to-fit

Applies when `shrinkToFit=1`, `wrapText=0`, rotation = 0. Excel shrinks a turned and a stacked text as well, until the box round it fits the cell, and a number is not shortened then (measured 2027-01-01: nine texts and a number at 90, 60, 45 and 20 degrees, falling ones too, and stacked). This engine prints those in their own size, and the report says so (`F-LAY-shrink` `approximated`). Multi-line (hard LF) content shrinks so the **widest** line fits.

1. Shape at natural size; if `widest ≤ wIn − indent + EPS` → done.
2. Binary-search scale `f ∈ [fMin, 1]` (20 iterations), reshaping at `sizePt × f` each probe (advances are not assumed linear), for the largest f that fits.
3. Quantize the final size **down** to 1 % steps of the cell's own font size. **Measured** — OPEN-4's rig run of 2026-11-28 (the unpublished oracle-probe record FS-03-open-2-3-4-5 §4.2) found every size Excel renders a shrunk cell at to be a whole percent of that cell's size, at an 11 pt base (thirteen distinct sizes) and again at a 72 pt one (nine, where a 1 % step is six times the export's own quantum and the percents come out whole with nothing left to hide in). The 0.25 pt this step used to state is **refuted**, not merely unconfirmed: two of the thirteen 11 pt readings are 0.09 and 0.10 pt from the nearest quarter-point, outside the export's ±0.06. Provisional floor `fMin`: final size ≥ 1 pt — **still provisional, and OPEN-4 is narrowed to it**. The same run rendered 1.2 and 0.24 pt at a 72 pt base, so Excel does not stop at 1 pt; but those cells are also the only non-monotonic ones in either sweep and the only ones that are not a whole percent, so they refute this floor without measuring another, and a number fitted to them would be invented rather than read.
4. If the floor is hit and text still doesn't fit: render at floor, clip, `W3011` info.
5. Never changes row height; shrunk cells never spill.

### 8.8 Overflow into neighbours (spill)

Applies only to: FS-02-classified **text** (never numbers/dates — §8.1 hash rule), `wrapText=0`, no shrink, rotation = 0, not merged, cell's own value non-empty, text wider than `wIn`.

**Of a text on one line Excel prints the first 1,024 characters**, and so does this engine, without an entry in the report; the range (§4.2 (f)), the middle of a centred text, shrinking and the page all take these. Measured (RE-1890, build `16.0.20625`, 27 workbooks, the unpublished oracle-probe record FS-03-range-start): 1,020 to 32,767 characters are 11 pages each. They are the first ones for a right-aligned text too, they are UTF-16 units, and a line feed that the cell does not divide is one of them. A run with a format of its own has 1,024 for itself, also beside one that looks the same; runs without one share theirs with the runs of that kind next to them. A wrapped or a stacked text is not cut (but one that wraps at a slant ends after 255 lines, §8.6), and neither is the height of a row fitted to a turned one.

1. Spill direction(s): left-aligned → right; right-aligned → left; center → both, half the overhang each side; `fill`/`centerContinuous` → never.
2. A neighbour admits spill iff it has **no value** (style-only cells admit spill; an empty text is a value and stops it, as in Excel) and is not part of a merged range and is not hidden (width 0 blocks nothing — skip over it, it contributes 0 width). Extend cell by cell until the first non-admitting cell or the end of the text. At the end of the automatic range §4.2 says what is recorded.
3. Allowed paint rect = the union of the own cell and the admitted neighbours', four printer pixels inside its edges (§8.10). **A page is a window on the sheet:** the text is cut where the page ends and goes on where the next one begins, to the right and to the left, in the repeated title columns and beside them, and a text that begins outside the print area runs into it. Measured (RE-1890, build `16.0.20625`, 55 workbooks, the unpublished oracle-probe record FS-03-range-start). Excel does not do so with every text: **OPEN-61**; where it may not, the cell records one `F-LAY-spill` **`approximated`** occurrence.
4. Text exceeding the allowed rect is clipped (§8.10). Vertically, text is always clipped to the cell rect, four pixels inside it. Both sentences say *text* deliberately: this step never reached non-text cell content, and §8.10's wrapper does not cover it.
5. Spilled text paints in the content layer, over neighbours' fills; neither the gridlines nor the borders it runs over are drawn (§7, §9.3). Two spilling cells cannot collide: each stops at the other (a spilling cell has a value, so it never admits spill).

**All five steps are in, and the section widens one rectangle and moves no text.** §8.2 has already placed each line against the cell's own inner box, and step 3 makes the allowed rect without saying anything about where the pen goes. Step 1's "half the overhang each side" is therefore what centring already did: a centred cell whose two sides admit different widths still draws centred in its own box, and the side that ran out of admitting neighbours is the side §8.10 clips. That is the only reading under which steps 1 and 3 describe one behaviour rather than two. Step 2's walk goes past the page, and the page cuts what it does not show (`CellSite.PaintLimit`, as for a merged range). A cell beside the page is drawn on it when it is the nearest one with a value and its text reaches the page (`PageContent.PaintBeside`); it is laid out without a record first, so that a cell whose text ends before the page leaves nothing in the report. Step 5's mutual stop is enforced by nothing: it falls out of step 2's first clause, and `LAY/spill` pins it directly. The **feature occurrence is the overflow and not the candidacy** — `F-LAY-spill` is "text overflow into neighbours" and no markup selects it (FS-13 `OPEN-18` classes it among the "layout consequences no markup selects"), so what is recorded is that a neighbour took this cell's text; a cell whose every neighbour *refused* is one §8.10 clips to its own cell, which is what it would have done had this section never been written, and it records nothing. **That last sentence is about a neighbour that refused**: a walk that runs out of columns at the end of the automatic range with text left over records one `F-LAY-spill` `approximated` occurrence (§4.2). A hidden column that holds a value blocks nothing either: the text runs on behind it (measured, RE-1890, OPEN-42). Fixture `LAY/spill` carries every clause of the section; the hidden-column case with a value is `CellSpillTests`'.

### 8.9 Merged cells

From `mergeCells/mergeCell/@ref`:

- Layout rect = union of the member cell rects (including hidden members' zero sizes), **also of the members that no page shows**: those outside the print area and those behind the last printed column or row (measured, RE-1966). A title centred over `A:H` keeps its place where only `C:H` is printed, and of a number that a format fills over a whole row the page shows the dashes at its beginning and not the number at its end. Content, alignment, wrap, rotation come from the **top-left anchor** cell only; values stored in non-anchor members are ignored.
- Fill: the anchor's effective fill paints the whole union rect, and takes the gridlines round the whole of it (§7, OPEN-33).
- Borders: **every cell on the range's edge gives its own side**, resolved like the side of any other cell — its own format (FS-01 §6.2) and the rules that reach it (FS-04 §6) — and competes for it with the cell outside (§9.1). The anchor has no say over the others: a box round `B3:D4` is whole because each of its cells states the sides that are its own, and four sides on the anchor alone print two lines. A side whose cell is hidden is not drawn. Interior edges have no borders and no gridlines, whatever the members state. The **diagonal** is the anchor's, once, from corner to corner of the union.
- Wrapping width = union inner width; auto row height is **not** triggered by merged cells (§3.2).
- A merge crossing a strip/band boundary is laid out once in sheet space; every page draws it clipped to that page's slice (`W3013` info, once per merge). Content may therefore appear partially on two pages — this is faithful.
- **Far from where it begins Excel draws a filled display anew.** One whose format has a `*` fill, and whose first letter lies more than 65,536 pixels of the printer (7,864 pt) to the left of the paper, stands on that page once more from the left edge of the page on, and so on every page behind it: about fifteen pages after a number on the left of a very wide range its dashes are there again, up to 255 characters of them. Only an upright one in a cell that neither wraps nor is aligned `fill`; every other text keeps its place (measured, RE-1966, on both sides of the border, at two margins and at 50 %; the letters stand within 0.7 pt).

**In, and the union rect is the only thing the cell pass is told.** The anchor arrives at §8.1 with the union's width and height rather than its own cell's, which is how "content, alignment, wrap, rotation come from the top-left anchor cell only" and "wrapping width = union inner width" reach every rule of §8.1–§8.7 without either being restated: §8.1 takes its inner box from the union, §8.5 fills to that width, §8.3 centres in that height, and §8.10's allowed rect is that box. "Values stored in non-anchor members are ignored" is one membership lookup at the top of the pass. The **borders** are §9's layer (measured 2026-12-30, Excel 16.0.20625, `tools/oracle-probe/fs03-borders.py`, sheets `Merge`, `MergeColumn`, `Diagonal`, `Hidden` and `RuleOnMerge`; it closed OPEN-29); that an interior edge has **no gridline** is §7's layer applying this sentence, and not the same rule seen twice, because an interior edge without a border would otherwise be drawn as an ordinary gridline. The **fill** is geometry this module exposes and §12's layer 3 paints. **A range whose anchor is off the page is the point of "every page draws it":** a range crossing a strip boundary has its anchor on one page and the rest of its union on the next, so the ranges are walked per page rather than reached through the cell walk, and each page's slice clip is §8.10's wrapper around the union's allowed rect cut to what that page holds — a range the page draws whole pays for no clip at all. **W3013's "once per merge" is decided from the pagination and not from the pages**, because a cardinality cannot depend on how many pages then draw the range; the print area's own edges are not boundaries, since §4.1 paginates each area separately and this row is worded over a strip or band boundary. What is not stated is a range that reaches §6.1's **repeated title band**, which draws one sheet row twice and puts two non-adjacent sheet rows next to each other in page space: `OPEN-43`. Fixture `LAY/merged-layout`.

### 8.10 Clipping and IR emission for content

Per cell with potential overflow (text wider/taller than its allowed rect): emit `save` → `clipRect(allowedRect)` → text ops → `restore`. Cells whose content provably fits skip the clip (op-count economy; determinism holds because "fits" is a pure computation). Page body as a whole is additionally clipped to the printable body rect.

**The rect, and which cell has one, are Excel's** (measured, RE-1484, on the probes of §8.3): the rect lies **four printer pixels** inside the cell on every side, or inside the union of §8.8 step 3 or of a merged range, and is cut to the page. A text has it:

- where it comes nearer than two pixels to the left or the right edge of that rect;
- in one line, where the row is lower than what the line reaches above its baseline and what the baseline stands above the foot of the row (§8.3), by more than two and a half pixels, **wherever the text stands** — or where the page shows only a part of the height and the line comes nearer than two pixels to that part's edge. An empty row of Calibri 11 is such a row: 92 and 32.5 pixels in 121. So in a sheet with rows of that height every text has a clip that cuts nothing, in Excel's own PDF too;
- laid out in lines, where the block comes nearer than two pixels to the upper or the lower edge of the rect.

A turned text has it where its letters leave the place §8.6 step 5 gives them, and a stacked one where a letter leaves its cell. A merged range that crosses a page is cut to §8.9's slice of it.

**Scope — the wrapper is text-only.** It covers the cell's text runs and the `fillPath` ops of rotated text, and it reaches nothing else in §12's layer 6. What a cell shows of a CF icon is FS-04 §5.10's, which cuts it by a rectangle of its own a little above and a little inside the cell's.

### 8.11 Check boxes in cells

A cell whose format shows check boxes (FS-01 §6.11) prints one in the place of TRUE and FALSE. Every other value prints as ever: a number, a text, an error, and an empty cell nothing. Excel prints a letter of a font of its own, and what is drawn here is that letter's outline, one path with a hole in it. Measured in Excel 16.0.20625 on 31 December 2026, over four faces, sizes from 8 to 36 pt and six print scales: every box is within three printer pixels of Excel's, and those in Calibri and Aptos Narrow within one.

- **Its size** is the size of the cell's font, and its colour the colour of that font, with what a rule of FS-04 changes. The typeface, bold and italic, an indent, a turn, wrapping, shrinking and the number format change nothing, not even `;;;`.
- **Across**: left when the cell is aligned left, right when it is aligned right, and in the middle for every other alignment, the general one among them.
- **Down**: on the foot of the line that one line of text in the cell's font would have, aligned as the cell says (§8.3). `justify` and `distributed` stand at the bottom.
- **A row without a height** is as high as for a value that is not turned: the box needs no more than a line of the font (§3.2).
- A box that does not fit its cell is cut by the edges of the cell.

It is recorded as `F-LAY-cell-checkbox`, `rendered`, and as `skipped` on a sheet in black and white or in draft quality, where Excel prints none (§5.5).

### 8.12 The room before a label of a pivot table

An item of a pivot table that can be folded has a button on the screen, a small plus or minus. Paper does not show it, but Excel keeps its room before the label all the same. So the steps of the compact form are wider in print than the indent of the cells says.

**Which cells have it** (FS-01 §4.11): the label of an item, on the rows or on the columns, whose field has another one behind it. The place of the value fields is no field in this sense, neither as the one nor as the other. In a column that several fields share, as in the compact form, the innermost has it as well. The head, the subtotals and the totals have none, nor do the items of a lone field, nor anything with `@showDrill="0"`. Where a table repeats the labels of its items on every row, each of them has it.

**How wide it is,** in whole printer pixels at every scale of the page:

```
side = Min(rowHeight / 2, 69)                         // the height of the cell's row, rounded down; 69 is eleven pixels of the screen
room = side + 2 * Ceiling(d / 4)                      // d: the widest digit of the cell's font at the size on the page
```

With `@indent="0"`, where the fields of the compact form stand under each other, an item that does not begin a new outer one has `side / 2` more for each step of its cell's indent.

**What it moves.** It narrows the box of the text from the left: for a text or a number that stands at the left, that is justified or that fills its cell, and in a cell that wraps for one in the middle too. A text at the right, and one in the middle of a cell that does not wrap, stays where it is. The height of a row is fitted without it. In a merged cell the height is that of its first row.

Measured on 2026-12-31, Excel 16.0.20625: eighteen sizes, five faces, and rows of twenty heights at six scales between 50 and 130 %, within a pixel. The fixtures are `STY/pivot-style-parts` and `STY/pivot-style-built-in` (sheets `Buttons`, `Steps` and `Over`), and `FoldButton` and `PivotLabels` in `Rendlio.Layout` are this section. Excel prints the buttons themselves with `@printDrill`; here they are left out, and the report says so (FS-01 §6.12).

## 9. Borders

Everything in this section is **measured** (2026-12-30, build 16.0.20625): the workbook of `tools/oracle-probe/fs03-borders.py` was exported from Excel, and as nearly every line in it has a colour of its own, the page says which cell drew it. The names in brackets are its sheets. `LAY/border-conflict` holds §9.1 and §9.2 in a committed workbook.

### 9.1 Conflict resolution — precedence of the 14 styles

Every interior edge is shared by two cells; each may declare a border for it (after FS-01 style resolution, FS-04 CF borders, and §8.9's rule for merged ranges). The winner is the higher rank below; rank 0 never draws. An edge a conditional-formatting rule gives a cell wins over the neighbour's own whatever the two ranks are (FS-04 §6), a line of a table's style gives way to any other, and to a rule that states the side without a line, and one of the format that a table names for itself, `table/@tableBorderDxfId`, wins over every other (FS-01 §6.9). (`PairsH`, `PairsV`: every pair of the thirteen styles, one over the other and side by side.)

| Rank | Style | Weight class |
|---|---|---|
| 13 | `double` | 3 px total (1-1-1) |
| 12 | `thick` | 3 px |
| 11 | `medium` | 2 px |
| 10 | `mediumDashed` | 2 px |
| 9 | `mediumDashDot` | 2 px |
| 8 | `slantDashDot` | 2 px |
| 7 | `mediumDashDotDot` | 2 px |
| 6 | `thin` | 1 px |
| 5 | `dashed` | 1 px |
| 4 | `dotted` | 1 px |
| 3 | `dashDot` | 1 px |
| 2 | `dashDotDot` | 1 px |
| 1 | `hair` | 1 px |
| 0 | `none` | — |

Of two equal styles the **darker colour** wins, whichever cell states it: the smaller `0.299 R + 0.587 G + 0.114 B` (`Ties`: 19 pairs of colours, each both ways round, among them blue over `202020` and `005500` over red). A side without a colour, and an automatic one, is black.

**A line in the system's background colour**, `<color indexed="65"/>`, which Excel writes between the cells of its older pivot tables, is white, but not as another white one is (measured on 1 January 2027, build 16.0.20625, in colours and in black and white). At a shared edge it gives way to every line in another colour, whatever the two styles are: a `thin` black one is drawn where the other cell has a `thick` one of these. Where it meets another line, that one goes through. And it stays white on a sheet in black and white (§5.5). Between the kinds of edges it counts as any line does: a rule's stands over the neighbour's own black one and hides it, and a table style's gives way to any other. `LAY/black-and-white` holds one alone and one against a red one.

### 9.2 Stroke geometry

Excel draws a border in whole pixels of the printer, 0.12 pt each (1/600 inch), and counts it in *steps* of eight pixels: a length of `n` steps is `max(1, round(8 × n × s))` pixels at the print scale `s` (`S100`, and `S200` to `S10` for eight other scales). The step is the 1 px of §9.1, so `thin` is **0.96 pt** wide at 100 %, `medium` 1.92 and `thick` 2.88.

| Style | Lines | Dashes and gaps, in steps |
|---|---|---|
| `hair` | one of **0.12 pt at every scale, solid, and black** whatever colour is stated, but one in the system's background colour (§9.1) is a white `thin` one; a diagonal has the colour stated | — |
| `thin`, `medium`, `thick` | one of 1, 2 and 3 steps | — |
| `double` | two of 1 step; the two and the gap between them are 3 steps | — |
| `dotted` | 1 step | 1, 1; an edge at 100 % has 0.48 pt and 0.48 pt |
| `dashed` | 1 step | 3, 1 (the two are rounded as one length of 4) |
| `mediumDashed` | 2 steps | 9, 3 (the two are rounded as one length of 12) |
| `dashDot`, `mediumDashDot` | 1 and 2 steps | 9, 3, 3, 3 |
| `dashDotDot`, `mediumDashDotDot` | 1 and 2 steps | 9, 3, 3, 3, 3, 3 |
| `slantDashDot` | 2 steps | those of `dashDot`, each dash a parallelogram: its upper side, or its left one on a vertical edge, is 2 steps further along |

**The dashes belong to the page and not to the line** (`Phase`): the pattern begins in the top left corner of the paper, and a line shows the part of it that it covers. At 100 % `dashed` begins 0.48 pt later. A diagonal has a pattern of its own, from its left end on.

### 9.3 Painting algorithm

1. The page's **visible** rows and columns are the ones it repeats (§6.1) and those of its slice (r1..r2, c1..c2), without the hidden ones. Build two edge grids over them: with `h` rows and `w` columns, horizontal edges `(h+1) × w` and vertical edges `h × (w+1)`.
2. For each edge, gather the effective borders of the ≤2 cells **of this page** beside it; pick the winner by §9.1; record style+color. So a cell on another page or outside the print area draws nothing here: an edge on a page break is drawn on the page of the cell that states it, on both if both cells do (`Break`, `Area`, `EndRow`, `EndColumn`, `EndArea`, `StartArea`). Only the line that a table's style begins a table with stands at the end of the page before as well, and beside a line of the table's own format on the other page nothing is drawn (FS-01 §6.9). And the cells on the two sides of a hidden row or column meet on one edge, while the hidden cells state nothing (`Seams`, `Hidden`). The last title and the first cell of the page meet on one edge too, and what either of them states is drawn there (`EndTitleRow`, `EndTitleColumn`); where both state a border, see below.
   - **A text at a slant opens the edges of its page** (`Turned…`, `Slant…`): a text or a number at 1 to 89 or 91 to 179 degrees, not in a merged range and not in a hidden column; in a hidden row it counts all the same (`TurnedHiddenRow`). The repeated titles and the page's own cells are parts of the page, and each is asked for itself. A part that shows such a text draws also what the next visible cell of the sheet states, inside the print area or not: at its lower edge in every column, at its right edge from the row of the text down, at its left edge in the row after it. A part to the left or to the right of the text, however far away, does so in the row of the text at the edge towards it. The upper edge stays closed. So the line under a row of slanted headings is there on every page that repeats them, also when the row after them states it.
   - **An upright border that a text runs over is left out** in that row, by the rule of §7 (c) (`TextOver`).
3. Coalesce collinear consecutive edges with identical style+color into single lines (deduplicated shared edges, FS-08 §5 layer 5 — each edge drawn exactly **once**). A `double` line is parted where another one meets it. The lines in the system's background colour are painted first, under all others.
4. Close the corners (`Boxes`, `Corners`): a line that ends where another one ends too goes on for half that one's width; one that ends at a line which goes on ends on it, and on the nearer one of a `double`. The two lines of a `double` that meet another `double` make an outer and an inner corner: the outer one goes on to the far side, the inner one stops at the nearer line.
5. Diagonals (`diagonalUp`/`diagonalDown`) are per-cell, no conflict; drawn in the border layer after edges, across the cell rect corners, or across the union of a merged range (§8.9). A `double` one is a line as wide as `thick` with a white `thin` one on it (`Diagonal`). Where a page break cuts the range, each page shows its part of the one diagonal, as §8.9 has it for the text; Excel does not (below).
6. Border ops are clipped to the page body rect; Excel's clip is wider (below).
7. **A cell whose value stands at a slant leans with it** (measured 2026-12-31, build `16.0.20625`, fixture `turned-lines`), where a border is drawn on any of its four edges: by itself, by the cell beside it, by the style of a table or by a conditional format. It has to hold a value, and an empty text, `TRUE` and an error are values. A cell of a merged range does not lean, and a fill alone makes none lean.
   - **Its sides:** the foot of a side stays where it is and the top stands `row height / tan(θ)` beside it, to the right where the text rises and to the left where it falls. The edge between two cells leans with the right one, and with the left one where the right one does not lean.
   - **The border above it** is its own and stays level: it goes from the top of its left side to the top of its right one, and there is none where these two cross. The border above an upright cell that it leans away from goes on to there. The border below it stays where it is.
   - **Its fill** is the same four corners. What it leaves free of its own cell has the colour of the first upright cell that it, and those beside it that lean the same way, lean away from; none where that one leans the other way. A gradient of a leaning cell (FS-01 §6.5) is laid over the rectangle round these four corners, so that it begins at the corner furthest to one side and ends at the one furthest to the other; a gradient that shows in what the cell leaves free runs over the cell's own rectangle anew; and the dots of a pattern stay where they are on the page (measured 2027-01-01, build `16.0.20625`, 45°, −45° and 70°). The fills are painted from left to right over the upright ones, and all borders over all fills. Between two of one colour Excel leaves no line of the paper, because it paints each twice; here each runs 0.6 pt under the next.
   - **What leans runs over the cells beside it,** and into the page from a cell beside the page, printed or not. The page cuts it, and a merged range lies over it: it comes out again on the other side. No upright border and no gridline stands under it.
   - **The strokes** are not those of §9.2 at every scale: a line of one stroke is one, two or three times 0.96 pt wide, whatever is nearest to its width at the scale of the page, and the two lines of a `double` keep 0.96 pt between them. The dashes begin at the top. Those of `dashed` have their usual length, all others are longer by as much as the side is longer than its row is high.

**Not done yet**, all of it read off the same pages, or off other sheets made for the question where 2026-12-31 is named (Excel `16.0.20625`):

- **A title column beside slanted headings in the title rows**: Excel draws the lower border that the next row of the sheet states there too, at the end of a page; ours has it only under the page's own columns (one workbook, 2026-12-31).
- **A rule's border on the next page takes the one on this page away** (`EndMerge`). Where a cell states a lower border at the end of a page and a conditional-formatting rule gives the cell under it an upper one, Excel draws the rule's on the next page and nothing on this one. Ours draws both.
- **Where the last title and the first cell of the page both state a border**, Excel draws both, the page's own over the title's (2026-12-31, twelve pairs of borders, in rows and in columns). Of two `thin` ones the page's cell gives the colour, also when it is the lighter one, and a `thin` one lies along the middle of the `medium` one of a title; a printed gridline of the page's cell lies over a title's `medium` border as well. Ours draws the winner of §9.1 alone, and the report does not say so (on `PUB-0175`, where both are black, it does not show).
- **Where two lines meet, the one that wins by §9.1 goes through**, the higher rank and then the darker colour, and the other one ends at its near side: so in 192 of the 193 places of these pages where two solid lines meet. Of a line that crosses a `double` nothing is drawn in the gap (seen on the page of a public workbook, `PUB-0018`). Ours draws every vertical line over the horizontal ones, so a grey line between two columns cuts into the black one under their heading.
- **The margin does not cut a border.** Excel clips the borders 1.44 pt outside the first cells of the page and 2.40 pt outside the last ones, at every scale. Step 6 cuts them at the body, so a line on the left or the upper edge of a page loses the part that lies over the margin, and a `double` one its outer line.
- **Diagonals** (`Diagonal`). Excel cuts them off at the edges of the cell, and of a merged range that a page break cuts (`H7:M7`) it draws the diagonal only on the page of the first cell. Ours reach out of the cell by up to half their width and are drawn on every page of the range; a `hair` one is black, and a `dotted` one has the short dashes at 100 %.

## 10. Screen-only artefacts — ignored, and why no report entry

`sheetView` (frozen/split panes, selection, `zoomScale*`, `topLeftCell`, `showGridLines`, view type), `sheetPr/@tabColor`, and `printerSettings*.bin` have **zero print semantics**: Excel's own printout is identical whatever their values. Ignoring them therefore loses no fidelity — there is nothing to "not render". Per FS-00 §7 the report lists deviations; a no-op is not a deviation, so these produce no feature occurrence and no warning. (`showGridLines` is the *screen* toggle; printing is governed solely by `printOptions/@gridLines`, §7.) The sheet **background image** (`picture` element) is likewise never printed by Excel; we detect it and emit `W3015` info once so report consumers see we saw it.

**`sheetView/@showZeros="0"` is the one thing a view states that a page follows.** On such a sheet a cell that holds exactly 0 prints nothing, whatever its format: `General`, `0.00`, a date, `"lit"`. Two kinds are printed all the same: a zero whose code has three sections or more for numbers, because one of them says what a zero looks like (`0;-0;"nil"`, the accounting formats' `-`), and a zero no section takes, which is a cell full of `#`. A value that only rounds to 0, a text `0` and `FALSE` are printed. The cell keeps its place: it stops a neighbour's text (§8.8) and counts for the print range (§4.2). With several views the first one decides. Read and printed in Excel 16.0.20625 on 2026-12-29, 51 cells; `LAY/show-zeros` holds them.

The exception of the background image is stated in full here rather than left to the implementation. Its input is `SheetDetections.Background`, which FS-01 §3's `picture` row sets from the element's presence alone — the relationship is never resolved, because nothing prints it. Per sheet that states the element, exactly **one** `W3015` (info) and **one** `F-LAY-background` occurrence at status **`skipped`**. `skipped` and not `unsupported`: FS-09 §3 defines it as "present but intentionally outside conversion semantics (not a fidelity gap)", and Excel does not print a background either — so the page Rendlio Sheets draws *is* the page Excel draws, and nothing is lost. `unsupported` would claim a gap that does not exist and would cost the run exit 2 (FS-10 §4) for a construct that changes no pixel. A sheet that states no `picture` produces neither entry, which is the rest of §10's rule and is asserted as hard as the exception.

**No artefact in §10's list carries an `F-*` id, and RE-784 made that explicit.** RE-663's first corpus intake found `sheetView/pane` — frozen and split panes — in 20 of its 328 admitted workbooks and `sheetPr/@tabColor` in 12, and reported each as a construct no registry row names. Both stay unnamed, for the reason the first paragraph already gives rather than for a new one: an id exists to carry a deviation, FS-00 §7 makes the report a list of deviations, and a construct with zero print semantics produces none — a row for either could only ever be reported at `rendered`, the one status FS-09 §3 reserves for content the engine did honour, so the row would say nothing a reader could act on and would put a second sentence about a no-op in every report. The background image stays §10's one exception, at `skipped`, for the reason stated above. FS-01 §4.9 carries the same table for the constructs that fall on the parse side of the split.

## 11. Headers & footers

### 11.1 Content model and parsing

`headerFooter` element: `oddHeader`, `oddFooter`, `evenHeader`, `evenFooter`, `firstHeader`, `firstFooter` strings; attributes `differentFirst`, `differentOddEven` (both default false), `scaleWithDoc` (default true), `alignWithMargins` (default true).

Parse each string with this tokenizer (single pass, case-insensitive on the code letter):

1. `&L`, `&C`, `&R` switch the current section (left/center/right; initial = center — a string with no marker is a center section). Later repeats of a marker append to that section.
2. `&&` → literal `&`.
3. `&"Family,Style"` → font change; `Style ∈ {Regular, Bold, Italic, Bold Italic}` (unknown style string → Regular). The family `-` is the **body typeface of the workbook's theme** and `+` its **heading typeface** (FS-01 §6.7.3), also where the first font names another one; a theme with an empty typeface there leaves the first font's. Measured 2026-12-31, Excel 16.0.20625, `tools/oracle-probe/fs01-themes.py`.
4. `&` followed by 1–3 digits → font size in pt, clamp 1–409.
5. Toggles (flip state): `&B` bold, `&I` italic, `&U` underline, `&E` double underline, `&S` strikethrough, `&X` superscript, `&Y` subscript (X and Y are mutually exclusive: enabling one disables the other).
6. `&K` sets the text color (measured 2026-12-30, Excel 16.0.20625, `tools/oracle-probe/fs03-headers.py`):
   - `&K` + 6 hex digits → sRGB: `&KFF0000`.
   - `&K` + two digits, a sign and three digits → a theme color and its tint: `&K04-024` is theme color 4, 24 % darker, and `+` is lighter. The number is a cell's `@theme` index (FS-01 §6.7, dark and light swapped as there), the tint a cell's `@tint`. A number of 12 or more is read as 0, a tint beyond 100 as none. In a workbook without a theme part it is the color of Excel's own theme (FS-01 §6.7.3). Where the theme states none that can be read, the text is black, and the report says so (`F-LAY-hf` `approximated`).
   - Six letters or digits that are not all hexadecimal are read as if they were: a letter counts from `A` = 10 on and is not folded, and of each pair the low byte is kept, so `&KGGGGGG` is `101010` and `&K1c344a`, in small letters, is `3C346A`. Excel writes capitals.
   - With fewer than six characters left in the string the color goes to black, whatever the first font's is (measured 2026-12-31). With anything else it stays. In both cases the `&K` alone goes and what follows it is text.
7. Field codes per §11.2.
8. Any other `&x` → drop the `&`, keep `x` (lenient, matches observed Excel tolerance).
9. Literal LF or CR inside a section = line break (multi-line sections), each for itself: CR LF are two (measured 2026-12-31, Excel 16.0.20625, `tools/oracle-probe/fs03-headers.py`). A CR reaches a header as `_x000D_` (FS-01 §4.10).

**What a section has to say of its text** (a sign no font has, a text from right to left, a line under it: FS-06's entries) is said once for the sheet, on the first page that prints it, and not once for each page that repeats it.

### 11.2 Field codes

| Code | Expands to | Milestone |
|---|---|---|
| `&P` | current page number (§11.3) | M1 |
| `&P+n` / `&P-n` | page number ± n (digits greedily) | M1 |
| `&N` | total page count of the whole output document | M1 |
| `&D` | current date — under `--deterministic`: 2000-01-01, formatted per FS-02 short-date for the render culture (FS-10 `--culture`) | M1 |
| `&T` | current time — deterministic: 00:00:00 | M1 |
| `&F` | file name (FS-09 `input.fileName`; empty if withheld) | M1 |
| `&A` | sheet tab name | M1 |
| `&Z` | file path — M4; until then expands to empty + `W3020` warn | M4 |
| `&G` | the picture of the section (§11.5) | M1 |

### 11.3 Variant selection and page numbering

- Logical page numbers run 1..N across the whole print job (all printed sheets, in output order). A sheet with `useFirstPageNumber=1` restarts the counter at its `firstPageNumber` for its first page; subsequent sheets continue from wherever the counter is. `&N` = the **physical** total page count of the document.
- Which of its sheet's headers a page takes goes by its **place in the whole print**, counted from 1 over the pages of all printed sheets, and never by the number printed on it (measured 2026-12-30, Excel 16.0.20625, `tools/oracle-probe/fs03-headers.py`, nine prints of five workbooks). The page in place 1 takes the first header/footer when its sheet states `differentFirst=1`; the first header of any other sheet is on no page. Otherwise `differentOddEven=1` selects the even pair in an even place and the odd pair in an odd one, whatever `firstPageNumber` says; `oddHeader`/`oddFooter` serve all pages when `differentOddEven=0`. Empty string = no header/footer.
- A sheet that prints nothing takes no place: a hidden one, an empty one, one that is not selected. With `--sheets` the places count over the sheets that print. A chartsheet's page (§4.3) takes a place like any other.

### 11.4 Geometry

Measured 2026-12-30, Excel 16.0.20625, `tools/oracle-probe/fs03-headers.py`, and the default font on 2026-12-31 with `tools/oracle-probe/fs01-themes.py`.

- Horizontal span: `[leftMargin, pageW − rightMargin]` when `alignWithMargins=1`; three quarters of an inch from both edges of the paper, at every scale, when `alignWithMargins=0`.
- Left section left-aligned at span start; center section centered on the span's midpoint; right section right-aligned at span end. Sections that collide simply overlap: each has the whole span.
- **A line longer than the span goes on in the next one.** It divides after blanks and after a hyphen, nowhere else, and a word longer than the span divides at any character. Blanks that no longer fit take no room. The letters are as wide as §2.1 has them at the size the header is printed in, `s/100` included, and the room is that on the paper, so the same header divides at another word at another scale. Measured (2026-12-31, Excel 16.0.20625): 176 headers of eight words in five fonts at six scales, the room a few pixels wider from one to the next; 155 divide where Excel divides them, and the others are within three pixels of it (last point). The heights of the lines are those of 100 % and scaled after.
- Blanks at the end of a line do not count for its alignment, whether the line goes on in the next one or the string ends it (measured 2026-12-31, Excel 16.0.20625, 109 right-aligned and centered lines). Once Excel has printed a workbook with Chinese text in a header, it counts the blank a line goes on after, in that workbook and in every one it prints after it, until Excel is closed; this engine does not.
- Vertical: §5.4. A line reaches above its baseline as far as the highest of its texts, and below it as far as the one that takes most there; both are the font's own (its ascent, and the rest of the height §3.2 gives an empty row of that font). A line without a text is as high as the style in force where it ends.
- **A section that is one line in one style is drawn otherwise than one of several styles, lines or a picture:** 8 printer pixels (0.96 pt, not scaled) further in from the span's side and from the band's edge, and centered 0.36 pt further left. A style counts though no text follows it: `&Bbold&B` is two.
- A text without a code before it is in the **first font of the workbook** (§2.1), and takes all of it: typeface, size, color, bold, italic, the line through, the line under and the raised place. The toggles of §11.1 rule 5 flip these: under a bold first font `&B` is regular, and `&U` takes away any line, a double one too, while `&E` makes a double one of any other. An accounting underline of the first font prints no line in a header or a footer (measured 2027-01-01, Excel 16.0.20625: the five kinds of `u`, nine codes under each). `&"Arial,Regular"` ends the bold and the italic and nothing else.
- **The first text of a footer is black where the cells of the page end in the same font,** whatever color that font has: a footer under a white first font can be read. The header never is, nor any other text of the footer. Measured 2026-12-31 and 2027-01-01, Excel 16.0.20625: `LAY/hf-footer-color`, 250 sheets with each kind of value in each alignment beside the page, 168 sheets for the order of the string, for texts made smaller and for rules, and 1,680 sheets made at random: 3,119 of their pages have Excel's color, and 68 are among those reported below. (Eight more of these sheets have another number of pages here and were not compared.)
  - *Which text.* The first one of the string, which need not be the one farthest to the left: of `&CPage &P&LName` the page number. It is black when its section is one line in one style without a `&K`, and the footer is printed at the scale of the cells (`scaleWithDoc=1`, or a sheet at 100 %). A section that holds blanks, a line break or a picture is the first one too, and then no text is black; a marker and codes without a text behind them are nothing. Where a section comes twice (`&LOne&CMiddle&LTwo`), Excel has two texts and the first of them is black; here it is one text (§11.1 rule 1), and all of it is.
  - *Which font.* The first of the workbook's font records with the typeface, the size, the color and the marks of the text. A cell in a second record that looks the same is in another font. One whose font a conditional format or a table style states is in the first record that looks like what comes out, so a rule that changes nothing leaves the footer black, and a cell that a rule makes bold can stand for a footer in bold. (Excel also counts how the rule writes its color, as one of the theme or by its parts. Here the color the cell has anyway is taken for its own, and every other one for one by its parts.) A text that is made smaller to fit its cell (§8.7) is in no record, but for a cell to the right of the page; `shrinkToFit` alone, on a text that fits, changes nothing. In another font is also a record with another `charset` (none is the same as 0), or one that states no `family` where the first font does; the `scheme` does not count. The runs of a rich text and the color of a number format do not count. `&"Arial,Regular"` asks for a record in Arial without a `charset`; `&"-,…"` and `&"+,…"` find none, nor does the name of a first font that states no family.
  - *Which cell.* The last one with a value, row by row and in a row from the left; a value its format hides and a formula's empty text count, hidden rows and columns do not. After all of these come the merged ranges, in the order the file lists them. Repeated rows or columns belong to the page that begins right behind them and to no other.
  - *Cells beside the page count, too.* Before the page's own cells of a row, the nearest value to the left of it, if it is a text, has an indent or is slanted; not where the first cell of the page is empty and filled or centered across columns. After them, where the last column of the page is empty, the nearest value to the right, if it is slanted or a text that is centered or aligned to the right. A value or a merged range in between ends the look. A merged range counts from the row right behind the last shown one of the page, and from the next shown column.
  - *A note that is printed where it stands (§16.2) comes after all cells.* A page that writes the text of one keeps the color of its footer, whatever the font of the note, and a single blank is such a text. A note without a text, one whose box has no room for it, one that is hidden or not printed and a draft leave the footer black, and so does a note that a page shows on its repeated rows or columns alone, if they do not stand right before it. Text boxes, pictures, charts, form controls and slicers do not count. Measured 2027-01-01, Excel 16.0.20625, 57 sheets with notes.
  - *What is not known:* the order of more than five merged ranges in two fonts, and which cell counts for a page without a value of its own when one beside it is in the footer's font. The text has the color of the first font there, and the report says it (`F-LAY-hf`, `approximated`). For slanted cells beside merged ranges or at the edge of a page no rule was found either: of 1,402 further pages made at random 61 have the other color, all but one of them on sheets with such cells, and the report does not say it.
- `scaleWithDoc=1`: the finished header or footer is multiplied by `s/100`; `=0`: always 100%.
- Headers/footers are never clipped against the body and ignore centering (§6.5). Where one reaches into the body, the header lies under it and the footer over it (§12).
- **Where Excel still does otherwise** (measured 2026-12-31, Excel 16.0.20625; not followed yet). A run in italics takes about 0.18 em more at its end, an empty one too: the text after it stands that much further right, and a text aligned to the right that much further left. A hyphen that no longer fits stays on its line, as a blank does. In a line of several styles a word goes on in the next line though it would fit with up to 1.7 pt to spare. In a line of one style the last word still stands on it when up to three printer pixels (0.36 pt) are missing, one to three from font to font. Under a theme whose dark 1 is pure white, Excel prints a cell in `theme="1"` in black, and so a section of a header that is one line in one style; here both are white. A typeface that is not installed on Excel's computer, named in a footer under a first font with a `charset`, is not found by the cells in it; here it is.

Two silences in §11.1–§11.4 that these sections do not settle are recorded as **OPEN-35** (`&T`'s pattern outside deterministic mode, and a reference date the date system has no serial for) and **OPEN-37** (§11.1's run state across section markers, and the grammar's unworded edges). Each names the fallback that ships meanwhile; none is an inferred Excel behaviour.

### 11.5 Pictures

Measured 2026-12-30, Excel 16.0.20625, `tools/oracle-probe/fs03-headers.py`, 40 workbooks. FS-01 §4.12 says where a picture comes from and what is read of it.

- The first `&G` of a section stands for the picture of that section, header or footer, and variant. A second one prints nothing, nor does a `&G` whose section has no picture; the text around them closes up.
- **Its size** is what the shape states, turned into printer pixels: whole display pixels, at least one, times the printed over the display width of the grid's digit, and for the height times the printed over the display height of its line. `scaleWithDoc` scales it with the text. A picture wider than the span is neither shrunk nor cut.
- **In its line** it is one thing among the texts: it reaches above the baseline as far as it is high, stands in the middle of what the texts take below the baseline, and takes that much less room where no text is. Alone in the last line of its section it is the whole line.
- A text right beside it stands 0.13 em of that text away. Excel stretches the picture over these gaps, but for one that opens its section; so does this engine.
- A line divides before and after a picture only where a blank stands (§11.4).
- Turning and hiding the shape change nothing on Excel's page, and an outline or a fill of its own is `W3023`.
- **What is reported,** once for each `&G` of a string that a page of the sheet takes: `F-LAY-hf-picture` `rendered`; `approximated` with `W3023` for markup that is not drawn; `skipped` where Excel prints nothing either; `unsupported` with `W3008`, which says why, for a picture that cannot be drawn: one linked to a file outside the workbook, one whose bytes the workbook does not hold or that are not read, and every one of a drawing part that cannot be read. Its room in the line stays empty.

## 12. Page assembly — IR emission order

Normative op order per page (this module owns it; FS-08 §5 mirrors it):

1. Page background: explicit white `fillRect` covering the page (never assumed), and straight on it the page's **header** (§11): its texts with their rules, and its pictures.
2. Printed gridlines (§7), if enabled. The line where the repeated titles end and the outline of the block come with layer 5, over the fills.
3. Cell fills of the cells the page shows, the repeated titles among them: a cell's own fill, else the one of its table's style (FS-01 §6.9), or the one a conditional-formatting rule or a colour scale gives it (FS-04 §6), and in a merged range the first cell's. **Neighbours of one colour are one rectangle**, across the columns and then down the rows, also over a hidden row and where the titles end; the rectangles follow each other by their first cells. Excel paints the neighbours of one row as one rectangle and lets the next row lie one printer pixel over it, so one colour is one area without a light line (measured 2026-12-30, build 16.0.20625, `tools/oracle-probe/fs03-borders.py`, sheets `Areas` and `Band`). Each rectangle runs 0.12 pt past the cell at the right and at the bottom, as Excel's own do (measured 2026-12-29, build 16.0.20625, `tools/oracle-probe/fs04-cf-paint-author.py`); a smoothing viewer would otherwise show the paper between two rectangles that touch.
4. Data bars and sparklines (FS-04 §5.9 and §9), in row-major cell order.
5. Borders (§9.3), deduplicated, after fills so strokes stay crisp. On a sheet that prints its gridlines the line where the repeated titles end comes before them and the outline of the block after them (§7).
6. Cell content: text runs (+ `fillPath` for rotated), CF icons, in row-major cell order; per-cell clip wrappers per §8.10 — **around the cell's text content only**, which is both kinds of ink this line names for text: the text runs *and* rotated text's `fillPath` ops, which §8.6 step 5 cuts. The icon is out of its scope: it lies under the cell's text, and FS-04 §5.10 says how much of it shows.
7. Drawings (§14): **every frame of a drawing part in document order** — pictures, charts, shapes, connectors and groups alike, and a group's members in document order inside it — one pass over all frame kinds rather than a pass per kind, because the drawing part states one order and it is the order Excel paints in: a shape written behind a picture is written before it, and sorting by kind reorders what the author arranged. **FS-19 §9.2 states this rule for the shape half**, and FS-08 §5 item 7 mirrors this line (FS-00 §15 rule 3). Each frame's ops are wrapped in a `save`/`clipRect`/…/`restore` of its own, whose rectangle is **the block of the region it is painted in ∩ §5.4's printable body** and never the frame's own rectangle — §14's paragraph on the clip states why, and FS-19 §10.1 is where both halves were measured (FS-19 ~~OPEN-23~~, closed by RE-1162 phase 4a); a frame straddling a break is painted on every page it touches, at full size each time, and clipped on each to that page's own block. A frame nothing paints emits nothing at all — not an empty `save`/`restore` pair.
8. Outside that wrapper, the notes that are printed as displayed (§16.2), and the lines of a page of notes (§16.1), which has none of the layers 2–7. Then the page's **footer** (§11): its texts with their rules, and its pictures.
9. Reserved; nothing is drawn at this layer.

The body layers 2–7 are wrapped in `save`/`clipRect(printable body rect)`/…/`restore`. The header and the footer emit outside that clip.

**The header lies under the sheet and the footer over it** (measured 2026-12-31, Excel 16.0.20625, `tools/oracle-probe/fs03-headers.py`, workbook `order`). It shows where one of them is higher than its margin. The fill of a cell covers a line of the header, a text without a fill stands on the header's picture, which is how a watermark is made in Excel, and gridlines, borders and drawings lie on it too; the picture of a footer hides all of these. A scaled sheet, one read from the right, and every page of a longer one do the same. On a chartsheet both come first: the header, the footer, then the chart.

**A chartsheet's page (§4.3) draws layers 1, 7 and 8, and layers 2–6 have no input on it**, because it has no cells: the page is the white background, on it the chartsheet's own header and then its footer, and over them the body clip holding layer 7's one chart frame. The frame's own `save`/`clipRect`/`restore` is the printable body, which is the block such a page shows. A chart Excel prints as nothing (§4.3) leaves the body clip empty, and so does a run that composes no chart painter.

## 13. Data structures (sketch)

```csharp
public sealed record ColMetric(int Index, double WidthPt, bool Hidden);
public sealed record RowMetric(int Index, double HeightPt, bool Hidden, bool AutoGrown);
public sealed record SheetGrid(IReadOnlyList<ColMetric> Cols, IReadOnlyList<RowMetric> Rows,
                               double DefaultColWidthPt, double DefaultRowHeightPt, int MdwPx);

public sealed record ResolvedPageSetup(
    double PaperWPt, double PaperHPt, bool Landscape, int ScalePercent,
    int? FitToWidth, int? FitToHeight, MarginsPt Margins,
    bool HCenter, bool VCenter, PageOrder Order,
    bool PrintGridlines, bool PrintHeadings, ErrorDisplay Errors,
    int FirstPageNumber, bool UseFirstPageNumber, HeaderFooterSpec Hf);
public sealed record MarginsPt(double Left, double Right, double Top, double Bottom, double Header, double Footer);
public enum PageOrder { DownThenOver, OverThenDown }
public enum ErrorDisplay { Displayed, Blank, Dash, NA }

public sealed record PageSlice(int AreaIndex, int RowBand, int ColStrip,
                               int R1, int R2, int C1, int C2, bool TitleRows, bool TitleCols);

public interface ILayoutEngine
{
    LayoutResult Layout(WorkbookModel model, RenderOptions options, ReportBuilder report);
}
public sealed record LayoutResult(DocumentIr Ir, IReadOnlyList<SheetPageMap> PageMaps);
public sealed record SheetPageMap(int SheetIndex, string SheetName, bool Printed, int PageCount);

public sealed record ProbePage(int PageNumber, int SheetIndex, string SheetName,
                               SheetGrid Grid, PageSlice Slice, double ScaleFactor,
                               double BodyOriginXPt, double BodyOriginYPt);

public static class LayoutProbe
{
    public static IReadOnlyList<ProbePage> Pages(WorkbookModel model, RenderOptions options,
                                                 StyleTable styles, FontResolverOptions fontOptions,
                                                 ResourceLimits limits, DateOnly cfReferenceDate);
}
```

### 13.1 Probe mode

FS-13 §3 step 4 requires a measuring apparatus to compute chart frames and CF ranges "in page
coordinates by loading the workbook in-process through `Rendlio.Ooxml` + `Rendlio.Layout` (probe
mode, no rendering) … both mapped through grid metrics and pagination to per-page rectangles".
`LayoutProbe.Pages` is that route. It runs §4–§6 over FS-10's selection — the same pass the
conversion runs, through the same `LayoutEngine`, charging the same FS-12 §5 budgets — and returns
one `ProbePage` per printed page instead of assembling one. Pass 2 does not run: no header is
composed, no cell is shaped, no IR is emitted.

**This section publishes the mapping's *input* and nothing on the harness side.** FS-13 §3 step 4's
region source — the reader of `xdr:*Anchor` and `conditionalFormatting/@sqref`, the arithmetic from a
cell box to a rectangle on each page that paints it, and the `HRN013` a run records while that source
cannot answer — is FS-13's own front, and `RE-637` owns it. Until it consumes this route a run still
records `HRN013` and still contributes an explicitly empty probe set, which is that step's own
documented fallback.

Three properties make the records usable as an oracle input, and each is a constraint on the
implementation rather than a description of it:

1. **`PageNumber` is the IR's page index plus one.** The pages come out in the order the document
   carries them — FS-10's sheet order, §4.1's areas within a sheet, §6.4's pages within an area — so
   a probe run and an emitted document over the same (model, options) align page-for-page, which is
   what lets a rasterised page be compared against the cells it shows. It is not §11.3's logical
   number, which restarts per sheet and can be set by `firstPageNumber`.
2. **`Grid` is the print area's, not the sheet's.** §6.1 takes titles from the sheet even where the
   area excludes them, so a grid is built per area over the area widened to the title band; a sheet
   with a comma-separated `_xlnm.Print_Area` (§4.1) has one per rectangle, each starting at its own
   row and column. Every page carries the grid it was paginated over, so a consumer never has to
   decide which of a sheet's grids applies. Hidden rows and columns are present at zero extent
   (§2.4 step 2, §3.1), because §6.3 step 1 paginates over them, and `ColMetric.Index` /
   `RowMetric.Index` carry the absolute 1-based number rather than leaving it to list position —
   which is what lets a consumer index a page's grid without knowing where its area starts.

   **A sheet-level grid is not a shape this module can publish honestly, and that is why the grid
   hangs off the page.** §2 resolves a column's width per grid over that grid's own range, so a
   multi-range area leaves the columns between its rectangles unmeasured: `Areas!$H$1:$M$40,Areas!$A$1:$F$40`
   measures columns 1–6 and 8–13 and never asks about column 7. A single dense-from-column-1 array
   for the sheet would have to carry a value there, and any value it carried — the §2.3 default, or
   the zero that means hidden — would be a number no §2 pass produced. A consumer that wants one
   anyway (FS-13 §3 step 4's own seam does) must build it from these per-page grids and record what
   it put in the gaps; the arithmetic it needs is unaffected, because a target column and its page's
   first body column are always inside one area, so a gap index never falls between them.
3. **`BodyOriginXPt`/`BodyOriginYPt` are the *body* slice's corner, not the content block's.** §6.5
   places the block — repeated titles, then the body — so the body's own origin is the block origin
   plus the titles' extent at final scale, where the page repeats them (§6.1). That is the same
   expression §9.3's edge grids are placed against.

**A chartsheet's page is a record too, because property 1 has to keep counting.** §4.3's page sits
in workbook order between the sheets around it, so a probe that skipped it would number every later
sheet's pages one early against the document it measures. It shows no cell, and says so in the
members a cell range is mapped through: its `Grid` has no column and no row (and zero for §2.3's and
§3.1's defaults, which a sheet with no grid never resolved), and its `Slice` is empty — first row and
column 1, last row and column 0 — so no range meets it. Its `ScaleFactor` is 1 and its body origin is
the printable body's top-left corner, which are the two numbers §14's paragraph on a chartsheet's
drawing maps an `xdr:absoluteAnchor` frame onto the page with, so a consumer mapping the chartsheet's
frame through them lands it where §4.3 draws it.

**No report parameter, and this module constructs none.** FS-00 §3 R2 has every deviation written at
the moment of decision, so §4–§6 cannot run with nowhere to put one; probe mode composes an
accumulator over the five tables the stage can raise from (§4's own, FS-04's, FS-06's, FS-02's and
FS-01's — `W2001` reaches this stage from one site, a CF `dxf` whose `numFmt` claims an unresolvable
id) and discards it. Safe because FS-13 §3 step 1 renders the same workbook through the CLI with
compat-report emission on, over the same options, so every entry a probe drops is published by the
run it is measuring. A probe is a second reading of a document whose report the harness already
holds — it is not a conversion, and the conversion seam stays the one-member `ILayoutEngine` above.

**A report-free signature is not by itself a reachable route, and the difference is the reason this
entry point is shaped as it is.** The consumer may bind no `Rendlio.Report` type at all
(`HrnTableTests.The_tool_cannot_reach_a_compat_report`, asserted over the emitted assembly
references). Taking no `ReportBuilder` parameter does not achieve that if *composing the call* needs
one — and a `LayoutInputs` does: its `Fonts` and `Shaper` have one public constructor each and both
take a `ReportBuilder`, and its `NormalFace` can only come from `FontResolver.Resolve(FontKey,
ReportLocation)`. So the published route is **static**, takes the style table, FS-06 §1's font
sources, the §5 registry and §5.7's **R** instead of a composed `LayoutInputs`, and builds the FS-06
half itself. What that achieves is bounded and worth stating exactly: **nothing in this module
obliges a caller to name a `Rendlio.Report` type** — there is no instance to construct, no parameter
to pass, and no output member that is one.

**It is not the whole of what such a consumer needs, and §13.1 does not claim to be.** Two of the six
arguments are FS-01 reader outputs: reading a workbook's `WorkbookModel` goes through
`WorkbookReader.Read` (and its sheets through `WorksheetReader.Read`, without which `Sheet.Print` is
null and a probe measures nothing), and its `StyleTable` through `StyleTableReader.Read` — every one
of those takes a `ReportBuilder`, and `StyleTable.Synthetic` is FS-01 §6.1's one format in a font that
states nothing, rather than a route to a workbook's own styles. So a consumer under the `HrnTableTests`
constraint needs a report-free FS-01 intake as well. **That is FS-01's decision, not this section's**,
and it is the obstacle a consumer meets first — recorded here so it is met in a specification rather
than in a red test.

Two consequences of building that half per call, both deliberate. It **owns the resolver**, so a
probe cannot renumber a conversion's `IrFontId`s — a shared resolver assigns dense ids in first-use
order, and a probe run before a conversion would otherwise put the probed workbook's faces in the
converted document's `fonts[]`, making the same (model, options) produce different IR bytes depending
on whether a probe ran first (against FS-00 §3 R4). And the font sources are a **parameter, not a
default**: the Normal face decides §2.1's MDW, which decides every column width and so every page
boundary, so a probe resolving fonts differently from the render it measures answers about a
different document.

## 14. Drawing anchors (M1S)

This module owns the anchor → page-rectangle math consumed by images (FS-01 §2.1) and charts (FS-05 §1). All results are in points, top-left origin; EMU conversion is `pt = emu / 12700.0` (FS-00 §6).

**One picture kind draws something other than its bytes into that rectangle: an SVG.** FS-01 **§2.1.1** is the normative subsection — an `asvg:svgBlip` picture is translated to IR paths and rendered as vector, with its `viewBox` filling the rectangle this section computes. Nothing about the anchor maths changes for it; the pointer is here because a reader arriving at "what is drawn in a drawing frame" would otherwise find only the codec rules of §2.1, which have nothing to say about a vector part.

- `xdr:oneCellAnchor`: top-left corner = `(colX(from.col) + from.colOff/12700, rowY(from.row) + from.rowOff/12700)` where `colX`/`rowY` are the cumulative grid-metric offsets of this module (§2/§3, hidden rows/cols contribute 0); size = `xdr:ext` `@cx/@cy` / 12700.
- `xdr:twoCellAnchor`: both corners resolved as above from `xdr:from`/`xdr:to`; the rect is their bounding box (its size therefore tracks row/column sizing, including auto-grown rows).
- `xdr:absoluteAnchor`: `xdr:pos` and `xdr:ext` taken directly (EMU/12700), relative to the sheet origin.
- **An offset ends with its cell.** A corner whose `colOff` or `rowOff` is longer than its column is wide or its row high stands at the far edge of that column or row, and in a hidden one at its place. This holds for both corners and for every frame, a picture, a shape and an object alike (measured on Excel 16.0.20625, 30 December 2026).
- The resulting `frameRect` is mapped through pagination (§6) to page coordinates; drawings paint in layer 7 of §12 and are clipped to the page's own content block, cut by §5.4's printable body rect. `@editAs` has no print semantics and is ignored.

### 14.1 The picture inside the frame

Everything in this sub-section was **measured** on the FS-13 §2.1 rig — Excel 16.0 build 20326, §2.2's pinned export settings, 2026-11-28 (RE-1241) — and the record is the unpublished oracle-probe record FS-03-pictures, which holds the workbooks, the markup Excel's own writer emitted, and the content-stream readings each rule below is taken from. That rig is **registered and not qualified** (`docs/ops/oracle-rig.md`), so these are measurements rather than a baseline; what they are not is inference.

**One raster, one transform.** Excel's exporter emits one image XObject per distinct pixel content and expresses rotation, flip, scale and position as the **matrix** of the operator that draws it. A rotated or flipped picture is *not* a pre-rotated raster: on every one of the five probe pages that rotate or flip one — 30°, 90°, 180°, horizontal and vertical — the transformed picture and the untouched control on the same page name the identical XObject, byte for byte, and only the matrix differs. A faithful renderer therefore composes one transform over the original samples; resampling the picture to bake a rotation in is a deviation and is reported as one. A mirror and a quarter turn resample nothing: they move whole pixels, and a raster whose pixels were moved is the same picture.

**`a:xfrm` states the unrotated box; `@rot` turns it about that box's centre.** `@rot` is in 1/60000 of a degree, clockwise in the sheet's y-down space, so `rot="5400000"` is a quarter turn clockwise. `a:off`/`a:ext` are the box *before* the rotation; the painted quadrilateral is that box rotated about its own centre, and its axis-aligned bounding box may exceed `frameRect` on both axes. `@flipH` mirrors the box about its vertical median and `@flipV` about its horizontal one, and both act before the turn.

**An anchor keeps a turned picture by the box a quarter turn would make of it, in two bands of angles** — measured 2026-12-29 (RE-1857, Excel 16.0 build 20625) at 0°, 30°, 45°, 60°, 90°, 120°, 135°, 180°, 225°, 270° and 300°. From 45° up to but not including 135°, and from 225° up to but not including 315°, the `frameRect` the three bullets above compute has the picture's centre and its width and height **exchanged**; at every other angle it is the unrotated box. A `twoCellAnchor`'s cells and a `oneCellAnchor`'s `xdr:ext` follow the one rule (an `absoluteAnchor` was not asked and is read the same way), so a picture turned by 90° covers exactly its `frameRect`, and one turned by 60° is `frameRect` with its sides exchanged and then turned by 60°. The rule is every frame's and not a picture's alone: shapes and groups are kept the same way, and a group stretches a turned member by the same box (FS-19 §3, §9.1). Under one mirror the bands run from past 45° up to and with 135°, and from past 225° up to and with 315° (FS-19 §3, 2026-12-31). This replaces the reading of RE-1241, which had asked 30°, 90° and 180° only and so placed the change at the multiples of 90°.

**`a:srcRect` is a crop of the source, and `a:ext` is what remains visible.** Its `@l/@t/@r/@b` are fractions of the *source raster's* extent in thousandths of a percent, and the frame rectangle is already the cropped one. The full picture's rectangle — the one the whole raster would occupy — is recovered exactly:

```
fullW = ext.cx / (1 − l − r)        fullH = ext.cy / (1 − t − b)
fullX = ext.off.x − l · fullW       fullY = ext.off.y − t · fullH
```

On the page, the whole raster over that rectangle clipped to `frameRect` and the cropped sub-raster over `frameRect` are the same picture. **In the document they are not**, and this section takes the second: a payload under a clip still holds every pixel the author cropped away, and any viewer takes it out again. Excel's own exporter re-encodes the visible window alone (RE-1887).

**The inverse holds at both signs, and a crop can leave nothing** — measured 2026-10-11 (RE-1298) on the same rig at Excel 16.0 build 20430, in the unpublished oracle-probe record FS-03-picture-crop, whose fixture `IMG/picture-crop` is a workbook Excel's own writer authored. An **outset** — a negative side, which Excel's object model writes when a crop is dragged outward — makes the frame larger than the raster: Excel's export draws the raster over exactly the rectangle the inverse recovers, and the rest of the frame is paper. A crop that leaves **less than one pixel of the source visible on either axis** — opposite sides summing to 100 % or more, or a window narrower than a source pixel — is painted on no page at all; exactly one pixel is painted. Excel's object model never writes such a crop (it clamps the second side first), and a package another producer wrote opens without complaint and prints nothing in that frame.

**The window is whole source pixels.** On each axis the first pixel kept is the visible part's near edge **rounded**, the number kept is its width **rounded** (a half up), and those pixels are stretched over the visible part of the frame. Measured over 34 windows of two ramps whose columns name themselves (RE-1298, and RE-1857 on build 20625), insets on both sides and an inset on one side beside an outset on the other: no kept column differs. One cell the rule does not settle: an edge at an exact half pixel went up in one case and down in another, which is the arithmetic behind the attribute and not a rule about it; layer 7 takes it up.

**A frame is drawn whole under a per-page clip.** A picture whose rectangle straddles a page break is emitted on every page it reaches with the *same* matrix relative to the sheet, each occurrence clipped to the part of the frame that page carries. It is not split into per-page sub-images, and the clip is present for every picture, not only for a straddling one.

**`cNvPr/@hidden="1"` and `clientData/@fPrintsWithSheet="0"` are not painted at all** — neither draws anything, on any page. Neither extends anything, which is §4.2(e)'s rule and is measured there.

**The recolour effects, as transfer functions over 8-bit sRGB components.** Each is applied to the picture's samples; none of them touches geometry. **The order they act in is fixed, and the markup's order does not change it**: `a:clrChange` first, on the samples the part holds, then `a:grayscl` or `a:biLevel` — the second hides the first — then `a:lum`, and `a:alphaModFix` last. It was read on chains stated both ways round (2026-12-29, RE-1883, build 20625); between `a:grayscl` and `a:lum` alone the two orders differ by a rounding, and there `a:lum` is put last because it is last beside `a:biLevel`.

| element | rule |
|---|---|
| `a:grayscl` | `grey = (54·R + 183·G + 18·B + 128) >> 8`, written to all three components |
| `a:biLevel` | `0.2126·R + 0.7152·G + 0.0722·B ≥ @thresh / 100000 × 255 ? white : black`, over the unrounded sum |
| `a:clrChange` | a sample within 1 of `a:clrFrom` on every component becomes `a:clrTo`, and its alpha is multiplied by `a:clrTo`'s (read at 0 % and at 100 %) |
| `a:lum` | per component and in whole numbers, `out = clamp((⌊65536·s⌋·c + ⌊65536·K⌋) >> 16, 0, 255)`, where `s = 1 + contrast` for a contrast of zero or less and `1 / (1 − contrast)` above it, and `K = 127.5·(1 − s) + bright·127.5·(1 + s)` |

(54, 183, 18) over 256 is Rec. 709 luma in 8.8 fixed point, and it is the unique integer triple consistent with the readings, not merely one that fits; the derivation is §5.1 of the record. `a:biLevel` does not go through it: at 20 % its threshold falls between 239 and 240 of red and between 71 and 72 of green, which is where Rec. 709's own weights put it and the rounded ones do not. The one step of `a:clrChange` was seen on the red component and is read for all three. `RecolouredSamplesTests` holds the rules to the samples Excel wrote. The `a:lum` rule was read on 2026-12-29 (RE-1857, build 20625) off eleven pairs of `@bright` and `@contrast`, both signs of each, over 256 steps of each of the three channels, and it gives every one of those samples; at the pair Excel writes for Washout it is the slope 0.3 and the 204.8 RE-1241 had measured.

**Transparency reaches the picture two different ways, and they are different constructs.** `a:blip/a:alphaModFix/@amt` (a constant alpha in thousandths of a percent), `a:blip/a:clrChange` (one source colour keyed to an alpha, the table above) and a source raster's own alpha channel all become **per-pixel alpha on the picture**, and Excel's exporter writes them as an 8-bit soft mask with the colour samples **premultiplied against black**. An `a:alphaModFix` multiplies the alpha the raster has: `round(alpha · amt / 100000)`, a half up (the same run, four amounts). An `a:solidFill` with `a:alpha` in the picture's `spPr` is a different thing entirely: it is a fill *behind* the picture, the picture's own samples are untouched, and the exporter carries it as a constant alpha in the graphics state.

**`a:stretch` with an empty `a:fillRect` is the default, not a construct** — it is what Excel writes for every ordinary picture and means "the blip fills the frame"; its absence and its empty presence are the same instruction. `a:tile` is a construct: the blip repeats across the frame at the scale and alignment its attributes state, and Excel's exporter emits it as a tiling pattern rather than as a placed image. A stated (non-empty) `a:fillRect`, and `a:tile` attributes beyond the identity, are **OPEN-56**.

**What layer 7 draws, and what it owes each construct it cannot paint yet (RE-1248).** `Rendlio.Layout.PictureFramePainter` is the picture arm of `DrawingLayer`'s switch, and every rule of this paragraph is it:

- **A picture whose bytes FS-01 §2.1's images module admitted to `WorkbookModel.Media` is one `image` op over its `frameRect`** on every page that rectangle reaches, inside that page's own `save`/`clipRect`/`restore` — the "whole frame under a per-page clip" measured above, so a straddling picture is drawn on each page with the same sheet-relative rectangle and cut differently, and never rescaled to the part a page shows. Its id in FS-08 §3's `images[]` is assigned the first time a page's op names it — one entry per media part however many frames embed it, in page order — and the entry carries the part's bytes verbatim with their SHA-256.
- **A crop, a mirror and a quarter turn are drawn by an edited payload** (RE-1298, RE-1887, RE-1857). `Rendlio.Layout.PictureEdits` keeps the pixels of the window above and lays them as the mirrors and the quarter turns leave them; the arm draws the result as one `image` op over the part of `frameRect` it covers. A photograph stays a JPEG (the next bullet), and anything else is decoded and written as a PNG, compressed with the engine's own encoder (ADR-015). All three are `rendered`, and the payload is a function of the part alone (FS-00 §3 R4). **The effects of the table above are drawn by the same payload** (RE-1883), and so is `a:alphaModFix`: these samples are computed, in whole numbers, by the rules that give Excel's own, and the result is a PNG whatever the part was. An effect that changes nothing — an `a:lum` of nothing, the whole alpha — is no effect. `RENDLIO_MAX_EDITED_PIXELS` bounds what a workbook may have written, the first edit of each photograph apart (FS-12 §5, W8115). One entry of `images[]` per part and edit, however many pictures share it; the part itself is in the document only when some picture shows it whole and upright. The decode is registered with FS-12 §11 item 3's guard before it runs. A crop stays drawn beside a construct the arm does not reproduce: the fallback below is the picture without the constructs it names, and a crop is never one of them. A crop that leaves less than one pixel is not drawn at all and is `skipped` — a faithful absence — whatever else the picture states, so it earns no W3023 either.
- **A photograph is cut and turned in its own coefficients, and stays as large as it was** (RE-1857). `Rendlio.Ir.JpegEdits` moves the quantized blocks of ITU-T T.81 without decoding them to samples: a quarter turn transposes them, a mirror changes the signs of the odd terms, a crop keeps the MCUs its window touches. So a turned or mirrored photograph decodes to exactly the moved samples. In a cropped one only the blocks the window's edge cuts through are coded again, with every hidden sample replaced by the nearest visible one: nothing that was cropped away is in the document (RE-1887), and those blocks alone differ from the source, by what one more quantization does. The new file is a baseline JPEG with optimal Huffman tables; it keeps the Adobe and ICC segments, which say what the samples mean, and no Exif or comment. A cropped photograph begins where its first MCU does, so up to one MCU of filling may lie before the picture; the arm then draws it under a clip of its own, over a rectangle that puts the window on `frameRect`. A photograph a baseline file cannot carry — a coefficient out of the 8-bit range, more than ten blocks in an MCU, a side past 65,535 with the filling — is written as a PNG like any other picture. A JPEG drawn whole and upright is copied verbatim as before (FS-07 §6 row 1).
- **A photograph is made grey in its own coefficients too** (RE-1950), where its sheet prints in black and white (§5.5). A pixel's grey is a weighted sum of its red, green and blue, and so the same sum of the file's coefficients: `JpegEdits.Grey` leaves the blocks of the luminance, adds what the two chromas give, and quantizes with the luminance's own table. A component with fewer samples is transformed back and spread over the pixels first; of four components the decoded samples are taken, for ink and black multiply. The new file has one component and no segment about colours, and is cut and turned like any other. A photograph without colour keeps the coefficients it had, and one that has one component already is not made grey at all. The rest is as near as one more quantization lets it be: 0.4 of 255 levels on average in a photograph of 12 megapixels, 11 at most. One whose first component has fewer samples than pixels is written as a PNG.
  Measured 2026-12-29, 64-bit Windows: twenty photographs of 12 megapixels under a quarter turn, 51 MB as a workbook, convert at a peak of 469 MB into a PDF of 46 MB; written without loss they needed 1,979 MB and gave 557. Measured 2027-01-01 on the same computer: thirty-six photographs of that size, upright, 84 MB as a workbook, convert on a sheet in black and white in 28 s at a peak of 718 MB into a PDF of 74 MB; in colours, copied, in 7 s at 798 MB into one of 89.
- **A picture that has to be decoded to be drawn, and does not decode, is `unsupported`** with **W4103** (warn) once for the part: neither back-end is handed it, so both refuse the same picture. A broken picture that is drawn whole and upright is still the back-ends' to refuse (W7005, W7006), as FS-07 §6 states.
- **Any other turn, and what the picture's own frame gives it** — an outline that cuts it, a line, a fill behind it, effects, a tile — is drawn since **RE-1945**, by the rules of §14.5.
- **Any construct of this sub-section the arm cannot reproduce ships the documented fallback and is reported at the moment of decision** (FS-00 §3, FS-09): the **picture without the construct, in its own box**, plus one `F-IMG-picture` (FS-01 §2.1) occurrence at `approximated` whose `detail` states that fallback, and **W3023** (info) once per affected picture naming every construct it carries — so two losses on one picture are two names on one line, not one count. They are: every `a:blip` effect with no rule above (`a:duotone`, `a:alphaRepl` and the rest of `EG_Effect`; one stated twice, or with a value its rule does not cover; and an `a:clrChange` whose colours are not two plain `a:srgbClr`, or with `@useA="0"`), Office's artistic effects (`a14:imgProps`), and of the picture's own frame what §14.5 names. `xdr:spPr/a:extLst` — Office's hidden fill and line — is not a construct, and nor is an `a:stretch` with an empty `a:fillRect` (the paragraph above).
- **`@hidden` and `fPrintsWithSheet="0"` are not approximations — they are faithful absences — and earn `skipped` rather than `approximated`**, as a crop that leaves no pixel visible does; neither draws anything. A picture whose anchor states no rectangle is `unsupported` — §14 defines nothing for it and the picture is not on the page; FS-19 §11 grades the same anchor `skipped` for a shape because its W4211 carries the loss, and this module mints no code for a picture's — and one whose rectangle has no area is `skipped`, FS-19 §11's grade for the same rectangle. A picture with no usable bytes is `unsupported` in the words FS-01 §2.1 owes its byte source.

An SVG picture — one whose blip carries an `asvg:svgBlip` — is drawn through this same arm since **RE-1254**, by FS-01 §2.1.1's rules: the translator's paths when it carries the SVG (made once per part and frame size per sheet, in sheet points, and placed by §5.3's emission rule like every other layer), the PNG blip as one `image` op when it does not, nothing when there is neither; the per-page clip is this paragraph's, its paths are mirrored and turned by any angle and stay paths; a blip effect beside the paths takes the fallback and the W3023 above — the rules above are about samples — and its one occurrence is `F-IMG-svg` rather than `F-IMG-picture`. **A cropped SVG picture is drawn from its PNG blip, cut to the window**, with a W4105 naming `a:srcRect`: Excel's export draws every path of a cropped SVG under a clip, so what was cropped away stays in its PDF, and a path cannot be cut here. So is one with an outline, a line, a fill or an effect of its own (W4105 names `xdr:spPr`), which §14.5 draws round pixels, and one that is turned by no multiple of 90° while something in it stands out over its view box (W4105 names `a:xfrm/@rot`): an upright clip cannot cut that off.

**A picture inside an `xdr:grpSp` is drawn through this same arm** (RE-1857), SVG or not: over the box FS-19 §9.1 maps its `a:off` and `a:ext` to, with its own turn and mirrors composed under every group's around it, and graded in its own row. A grouped picture whose `a:xfrm` states no `a:off` or no `a:ext` has no box and is `unsupported`, beside the W4211 a shape in its place would have.

**What of this section is implemented.** All four bullets are. The first three are `Rendlio.Layout.AnchorGeometry`, over `Rendlio.Ooxml.DrawingReader`'s frames; the fourth is `Rendlio.Layout.DrawingLayer`, which maps each frame onto the pages §6 cut and fills §12's layer 7 with them. `@editAs` is not even parsed, so no consumer can read it. **`DrawingReader` is no longer only this section's reader.** Since RE-1162 phase 2 it also takes the DrawingML FS-19 §1 lists into `DrawingFrame.Content` — geometry, `a:xfrm`, fills, `a:ln`, effect flags, `xdr:style`, `xdr:txBody` and a group's members — and reads `xdr:clientData/@fPrintsWithSheet`. **Nothing in this section's rectangle reads any of it**, and nothing in it changes: §14's rectangle is the anchor's, a frame's own `a:xfrm` still places nothing (FS-19 §3, **OPEN-1**), and `@fPrintsWithSheet` is FS-19 §10.2's to spend for a shape and §14.1's for a picture. Since RE-1248 the reader also takes §14.1's facts about an anchored picture's own content element onto `DrawingFrame` — the turn and mirrors of its `a:xfrm` (never its `a:off`, which places nothing, and its `a:ext` for a picture in a group alone), its `a:srcRect`, what §14.5 states of its frame, and the names of every construct without a rule — for the picture arm §14.1 describes. A picture in a group is read the same way, onto its `GroupMember`, and its `a:off` with it, because in a group it does place the picture.

**Layer 7 draws now: FS-19's shapes, §14.1's pictures and FS-05's charts.** RE-1162 phase 4a put the autoshape, the connector and the group on the page through `Rendlio.Layout.ShapeFramePainter` — FS-19 §2's geometry, §3's transforms, §4's fills, §5's lines and §6's effects — so this section's fourth bullet is the *placement* of ink rather than a rectangle nothing fills. RE-1248 put the anchored picture there through `Rendlio.Layout.PictureFramePainter`, and a chart frame is FS-05's, each through its own arm of the same switch. Of §14.1's measured rules the picture arm implements the placement — the whole frame under a per-page clip — the crop, the mirrors and the quarter turns, the recolour and transparency effects with a rule, and the faithful absences, and every rule of §14.5; every other effect takes the documented fallback and is reported. A picture drawn whole and upright is decoded by the back-ends alone (FS-07 §6, §11); one that is cropped, mirrored, turned, cut or recoloured is decoded here as well.

**The fourth bullet, as arithmetic.** A page's body slice begins at sheet offset `sliceOrigin` and is drawn at page offset `bodyOrigin` — §6.5's block origin plus §6.1's repeated title band where the page repeats one, since the slice is drawn after the band — so

```
pageRect = (frameRect − sliceOrigin) × s/100 + bodyOrigin
```

and the frame is painted on **every page whose body slice its rectangle overlaps**, clipped on each to `that page's own content block ∩ the printable body rect (§5.4)`. The clip is the page's own part of the *sheet* and not merely the body: a block is usually shorter than the body it sits in, so a frame cut by a horizontal break would otherwise paint its second half into the slack below the last row of page *n* and again at the top of page *n+1*. A zero-area overlap is not an overlap, except for a line without a width or without a height, whose own ink decides (FS-19 §10.1).

**The clip is the block and not `pageRect`, and the title band IS painted into — both measured, both by FS-19 §10.1, and both changed here by RE-1162 phase 4a** (FS-19 ~~OPEN-23~~, which recorded that this section and FS-19 §10.1 stated the same seam and disagreed). Clipping to `pageRect` as well would cut a frame to its own *unrotated* rectangle, and §14.1 measures the opposite for a rotated one: its "axis-aligned bounding box may exceed `frameRect` on both axes", and Excel draws it whole. §6.1's repeated band is likewise a place a frame repeats — a frame spanning rows 1–6 of a sheet with `titlesRows` `$1:$3` printed on all seven pages of Excel's own export, clipped to the three title rows on pages 2 through 7 — so layer 7 draws a frame once per region of the sheet a page opens a window onto, as the other layers of the page do (~~OPEN-30~~). Neither of the two readings this paragraph used to carry had a probe behind it; both of FS-19 §10.1's do.

**A painter lays out in sheet points and the page transform is applied at emission**, which is §5.3's closing paragraph ("at emission every coordinate, font size and glyph advance is multiplied by `s/100`") read for layer 7 exactly as for every other layer. That is what lets one layout be painted onto two pages at one scale: a frame is planned **once per (sheet, frame)** — whether or not any page turns out to hold it, because the report a frame's content owes is owed by the decision to draw it and not by pagination (FS-00 §3 R2) — and emitted once per page that holds part of it. FS-05 §1 states the chart side of this seam and is corrected to match: `Rendlio.Charts` receives `frameRect` in **sheet points plus the page transform**, not in page coordinates.

**Which heights the rectangle is taken at — ~~OPEN-51~~, settled.** §14 is read **twice**, and the row's first disposition is the one taken:

- the anchor → **cell** mapping of §4.2(e) is taken at §3.1's **base** heights, because it runs before §4 has chosen a range and there is therefore no grid for §3.2 to have measured;
- the anchor → **page** mapping of the fourth bullet is taken at the **grown** heights the paginated grid carries, which is what this section's second bullet already describes ("including auto-grown rows").

One set of metrics serves every print area of a sheet, because a grown height is a fact about the **sheet**: §3.2's candidate set is a row's own cells wherever in the sheet they sit, so two areas cannot disagree about how tall one `row` element is. A row no area's grid carries was never measured and keeps its base height, which is the honest answer for a row §3.2 never ran over.

**What RE-1228 changed here.** `docs/FS/FS-19-drawing-shapes.md` states what is drawn *inside* a `frameRect` — the geometry, the fills, the lines, the text bodies and the groups — while this section keeps the anchor → rectangle maths the bullets above are, which FS-19 §3 and §10 are stated on top of. Its z-order is FS-19 §9.2, which is what §12 item 7 now carries. Nothing in the bullets above moved, and RE-1162's rendering phases are what fill the layer: phase 4a is the first of them to land, and which kinds it draws and which it still leaves to the report is "What this pass does today" below.

**A chartsheet's drawing is read, and §4.3 is its only consumer** (RE-1941). None of this section's machinery over the grid runs on it: §4.2(e) is a rule about a used range and a chartsheet has none, and the per-frame pass is never handed a chartsheet.

- **The sheet space is the drawing's own.** The chart's rectangle is the third bullet's, `xdr:pos` and `xdr:ext` in EMU / 12700, and the page maps that space onto the printable body's top-left corner at scale 1: `pageRect = frameRect + bodyOrigin`.
- **The painter's contract is unchanged.** The frame is planned once over that rectangle and painted once with the transform `(bodyX, bodyY, 1)`, clipped to the printable body.
- **A cell anchor has nothing to resolve against**, so a chart anchored to cells has no `frameRect`, and its page prints empty, as in Excel (§4.3).

**`colX`/`rowY` are §2's and §3's metrics over the whole sheet**, and which heights they are taken at is the paragraph above: §3.1's *base* ones for §4.2(e), the paginated grid's grown ones for the page mapping (~~OPEN-51~~). What that distinction can move is bounded and worth restating: a `twoCellAnchor` — every frame Excel writes for a picture or a chart placed on the grid — names its corners as cells, so no height enters its *cell* coverage either way; its *rectangle* does differ, and that is the half the page mapping spends.

**Corners are ordered before the rectangle is used.** An `xdr:to` above or left of its `xdr:from`, or an `xdr:ext` written negative, yields the bounding box of the two corners rather than a rectangle of negative extent — which is what "the rect is their bounding box" already says for the two-cell case, applied to all three. A point intersects nothing (§4.2), and one hanging past the grid is clamped to it, as §4.1 clamps a stated range — to the outermost column and row that have any *extent*, which on a sheet whose grid reaches its own far edge is `XFD`/1 048 576 and on one whose trailing columns are hidden is the last column that is not (**OPEN-52**, which also states what a frame anchored on an axis with no extent at all covers: nothing).

**The ids for what a drawing frame holds (RE-784), and where each of them lives now.** Until RE-784 the registry named three things a frame's content could turn out to be — a raster needing transcode (`F-IMG-transcode`), an EMF/WMF metafile (`F-IMG-metafile`), an embedded object's cached image (`F-PARSE-embedded-objects`) — and named neither an anchored picture's presence nor DrawingML geometry at all, so 21 of RE-663's 328 admitted workbooks carried printable shapes nothing in the registry could report. `F-IMG-picture` (FS-01 §2.1) closes the first of those two silences; RE-784's six rows closed the second, one per construct an anchor's child can be, all at milestone **M1S**, which is this section's own.

**Four of those six moved to FS-19 with RE-1228**, which is the module that states what a shape, a text box, a connector and a group are *drawn* as: `F-LAY-shape`, `F-LAY-textbox`, `F-LAY-connector` and `F-LAY-group-shape` are FS-19's rows and FS-19's Feature-registry table, at the same `M1S` this section gave them (`M1` since RE-1933). What did **not** move with them was the pass below, and **all four have since left it**: RE-1162 phase 4a draws the autoshape, the connector and the group, and RE-1162 phase 5 lays out FS-19 §7's text body, so FS-19 §11 records all four at the moment of drawing and this pass records none of them. RE-1228 also minted a fifth row FS-19 owns and this section never had — `F-LAY-shape-geometry-other`, for a preset geometry of a name the standard does not have.

The two rows that stay here are the two whose subject is a *frame* rather than a drawing:

| id | the anchored child it names |
|---|---|
| `F-LAY-smartart` | `xdr:graphicFrame` whose `a:graphicData/@uri` is the diagram one. One that brings its finished drawing is drawn by FS-19 §9.4, which reports it `approximated` under this id; this pass names the ones that bring none |
| `F-LAY-form-control` | a form control, which §14.4 draws. The `xdr:sp` that stands in the drawing part for it is no shape of the sheet (**OPEN-53**) |

The distinction the reader draws between `F-LAY-shape` and `F-LAY-textbox` is still stated here, because it is a property of the anchor's child and this is the section that reads one: RE-1157 grew `DrawingFrameKind` a `Shape` and a `TextBox` kind, decided from `cNvSpPr/@txBox` and from nothing else, taken at the frame's own depth so a group member's cannot claim the group's.

**Why `LAY`, and why this module — both decisions rather than defaults.** The area is `LAY` and not a new `DRW` one, so neither FS-00 §7's area list nor `schemas/compat-report.v1.schema.json`'s id pattern moves for six rows — and RE-1228's fifth row, `F-LAY-shape-geometry-other`, is `LAY` for the same reason. The owning module for the four that moved is now FS-19, which is the module that states what they are *drawn* as; for the two that stayed it is this one, because a frame's answer at every milestone before it paints is a *rectangle*, which is what this section computes, while FS-01 §2.1 owns a picture's presence because it is the section that opens the part — the split `Rendlio.Model.DrawingFrameKind` already documents, "the images front owns `Picture`, and the shape front owns the rest".

The two rows that could have gone the other way are `F-LAY-smartart` and `F-LAY-form-control`, and they are here because **FS-01 has already said so**: a SmartArt diagram is reached through five further parts, which FS-01 §2.4's hand-off table assigns to the "drawing layer" by name, and a form control through a `ctrlProps` one (FS-01 §4.15). So this is FS-01's own routing rather than a second reading of it — a frame arrives as an anchored child with a rectangle whatever is behind it, and what it *prints* is the frame while the parts behind it are the content that fills it. `F-PARSE-embedded-objects` keeps OLE and ActiveX and is not widened onto controls: that row is about an embedded object's cached image, `F-LAY-form-control` is about the shape a native form control is drawn as, and the two name different things.

**What the six do not cover, stated so the next row is not minted by surprise.** Between them — the two this section keeps and the four FS-19 now owns — they name three of `DrawingFrameKind`'s content kinds: `Shape` (as two ids), `Connector`, `GroupShape`; and one arm of a fourth, `GraphicFrame` where `GraphicFrameContent` is `SmartArt`. `Chart` is FS-05's, and so is `NewerChart`, a ChartEx chart; a slicer has a row of its own, `F-LAY-slicer`, below. The remainder has none: an `xdr:graphicFrame` over any other `@uri`, and `xdr:contentPart`, a drawing by hand. Nothing is drawn here for either, so each is reported under `F-LAY-shape`, `unsupported`, since RE-1913. `Unknown`, an anchor with a content child the schema does not know or with none, occupies a rectangle and is not a construct. RE-663's intake met none of the three — **RE-1228 decided all three in FS-19's scope table, and decided them out**: neither is drawn. The census RE-1228 took (the unpublished corpus-intake record shape-census §3) found **no `xdr:contentPart` at all** in 176 drawing parts across 363 workbooks, so the ink decision now rests on a measurement rather than on RE-663's silence.

**What these report, and where (RE-1157).** This pass records **one** — `F-LAY-smartart` where the diagram brings no finished drawing (FS-19 §9.4), the kind nothing draws, and beside it the remainder that the paragraph above names — because an undrawn frame owes the report a sentence and a drawn one is reported by the front that draws it (FS-19 §11). RE-1162 phase 4a took `F-LAY-shape`, `F-LAY-connector` and `F-LAY-group-shape` out of it in the change that made them draw, and RE-1162 phase 5 took `F-LAY-textbox` out in the change that drew the body; the two paragraphs below describe what remains. **FS-19 §11 replaced it for all four of FS-19's kinds**, and one difference between the two was deliberate and is what a reader comparing an old report of the same frame will see: FS-19 §11 records a shape **and** its text body as two occurrences where this pass recorded one, because `DrawingFrameKind` is one kind per frame. An absolute anchor has no `ref` in either.

**A slicer or a timeline is `F-LAY-slicer`** (RE-1899). Excel writes one as an `mc:AlternateContent`: the choice holds an `xdr:graphicFrame` over slicer `graphicData`, the fallback a text box that says "This shape represents a slicer …" to a program that knows none. Excel prints the slicer's buttons and never that sentence, so a reader that took the fallback as FS-01 §2.3 has it would print a text that is on no page of Excel's. `AlternateContent` therefore asks a choice it declines what its graphic is: a slicer or a timeline is read as the frame it is, with the anchor and the name of the choice, and §14.2 draws it and reports it. The same goes for a ChartEx chart, whose fallback says that the chart is not available: it is the chart FS-05 §12 reports. These are the kinds whose fallback is a notice, and it is theirs alone: the fallback of a graphic of any other `@uri` is read as FS-01 §2.3 has it, and so is one that holds more than the notice, such as a group; and a wrapper without a fallback, or with an empty one, says nothing about the shapes behind it.

**What this pass does today.** Layer 7 is wired (the fourth bullet above) and draws FS-19's four kinds (the autoshape, the text box with its body, the connector and the group), the anchored picture (§14.1, RE-1248), a slicer and a timeline (§14.2), and a chart through the painter the conversion composes onto §12's seam (FS-05, RE-1244); for the kinds below no op the engine emits names a frame — which is exactly why each of them is a loss the report owes a sentence (FS-00 §7, `docs/RUBRIC.md` §8). The occurrences below are owed for as long as that holds, and each row is retired by the front that makes its kind draw rather than by the seam that would let it. This section records **one occurrence per anchored frame of a kind still on this list**, after MODEL, over `Sheet.Drawings` — a worksheet's: a chartsheet's frames are §4.3's to report:

| | |
|---|---|
| **status** | `unsupported` — the frame would have printed and does not, which is FS-01 §7's second band and FS-09 §4's exit 2 |
| **status, hidden frame** | `skipped`. A frame carrying `xdr:cNvPr/@hidden`, or one that is set not to print, is not printed by Excel and **OPEN-50** gives it no cell coverage, so it is present-but-outside-conversion-semantics rather than a fidelity gap; a workbook whose only drawing is hidden therefore stays at exit 0 |
| **location** | FS-09 §2's three components, all of them: the sheet name, `xdr:from` as an A1 cell, and `xdr:cNvPr/@name`. An `xdr:absoluteAnchor` — and a cell anchor whose corner the file omitted — states no cell and contributes none rather than being given `A1`, a position the file never gave it. The `ref` is the anchor's corner and never the resolved rectangle: the corner is exact and needs no grid metrics, and §4.2(e) is where the rectangle is spent |
| **count** | per frame, so two frames are two occurrences — the page loses each. This is deliberately *not* FS-01 §2.1's per-part rule for the three codec rows, which are claims about a part's bytes |
| **warning** | none, and no code is minted for one (FS-00 §15 rule 2). The occurrences carry the report; `unsupported` already reaches the user through FS-09 §4's ladder, and FS-05 §12's **W4021** stays the one W-code in this area |

**`F-IMG-picture` left this pass with RE-1248, and the id stays FS-01's.** §2.1 owns a picture's *presence* because it is the section that opens the part; what it cannot supply is the sheet, because it is handed a part graph before any part is read. So the registry row is FS-01's and the occurrence is recorded on the model — by this pass until layer 7 drew a picture, and since RE-1248 by §14.1's picture arm at the moment it decides, for every anchored picture: drawn, approximated, not printed, hidden or byteless (FS-19 §11's rule, the one that took the three shape kinds out of this pass). FS-01 **OPEN-38 (b)** closed on that split — the images front owns `Picture`, as `Rendlio.Model.DrawingFrameKind` documents — and it is unchanged.

**Three silences this pass keeps, each of them a decision.** A frame whose graphic is a **chart** records nothing here: FS-05 §12 already emits W4021 and a per-construct entry for it, and a second entry at the anchor would double every construct's count, since `ReportBuilder.Add` aggregates by id and status. What such a frame *could* contribute — the sheet a chart sits on, which §12's part-name locations do not carry — is **FS-05's open decision 14**, because §12 runs before the model exists and moving it after would lose the chart rows for a workbook whose sheets fail to parse. An embedded object records nothing here either, because §14.3 records it where it is drawn. And an anchor whose content child this reader does not recognise is not a construct Excel draws.

**Fixtures.** The row this section keeps lists `LAY/smartart-flagged`, §14.2's lists `LAY/slicers`, `LAY/timelines` and `LAY/slicer-flagged`, and §14.4's `LAY/form-controls`, `LAY/form-control-entries`, `LAY/form-control-entries-legacy`, `LAY/form-control-flagged` and `IMG/embedded-objects`; FS-01's `F-IMG-picture` lists `IMG/anchored-picture-png-jpeg`, `IMG/anchored-pictures` — §14.1's picture arm, every anchor kind and every disposition, with a golden — and `IMG/dangling-blip`; and the four FS-19 owns list `LAY/shapes-flagged` — which asserted *this* pass until each of the four left it, and asserts FS-19 §11's rows for the same frames now — beside the five rendering fixtures RE-1228 authored (`LAY/shapes-basic`, `LAY/textbox-rich`, `LAY/connectors`, `LAY/group-shapes`, `LAY/shape-rotation`). `F-LAY-shape` additionally keeps `LAY/drawing-extent`, whose committed `drawing1.xml` carries two `xdr:sp` beside its two `xdr:pic`. All of them are out of `gen-features validate --gate G1`'s REG002 backlog. **Four of FS-19's five rows are `M1` since RE-1933**, because what they name is drawn, and since RE-1899 each is compared with Excel's own page; `F-LAY-shape-geometry-other` stays `M1S`, because its specified behaviour *is* the honest flag, and FS-19's own registry table carries that per row. What does **not** move with any of them is the flagging: a construct that stops being reported here has started being drawn.

**An anchor that does not state the elements its own kind is defined by yields no rectangle** — a `oneCellAnchor` with no `xdr:ext`, a `twoCellAnchor` missing a corner, an `absoluteAnchor` without both. This section states the maths over elements that are present and defines nothing for one that is not; substituting a zero would place the frame at the sheet origin, which is a position the file never gave it.

### 14.2 Slicers and timelines

A slicer is a box with a header and a button for each item, a timeline a box with a strip of dates; Excel prints both.
What they hold is FS-01 §4.14, how they look FS-01 §6.10. Every number here was read off PDFs that Excel 16.0.20625
wrote on 2026-12-31 (`tools/oracle-probe/fs03-slicers.py` writes the two workbooks of the fixtures; some two hundred
more slicers and timelines, one question to each, were printed once). Points are those of the sheet at 100 %, from the
upper left corner of the frame, and *W* and *H* are its width and height.

#### The items of a slicer

A pivot table's slicer lists them in the file, and Excel prints them in that order and as they are there: no
`@crossFilter` or `@sortOrder` moves one, and one listed twice is printed twice. Where the items without data have no
button, it prints as many from the top as have data; where those that are deleted from the source have none, as many as
are not deleted (FS-01 §4.14). A number shows in the format of its field. A date does too, but where that is `General`
it shows as a time (`6:00:00 AM`) on the day 0, as a day (`1/5/2025`), or as both (`1/5/2025 10:20`): the formats 19, 14
and 22. A number of which its format shows nothing, a negative one as a date, has a button without a text.

A table's slicer lists none, and they follow from the cells of its column, between the header row and the total row:

- **One button for each text** a cell shows, without the blanks around it and without regard to upper and lower case;
  the first spelling counts. Empty cells are one button, `(blank)`, the last one in both directions. An empty item of a
  pivot table has this text too.
- **The order:** numbers by their value; texts; FALSE, TRUE; errors. Texts go by Windows' order of words: signs, then
  digits, then letters; a hyphen and an apostrophe count only where nothing else tells two texts apart, an accent only
  after the letters. The names of the days and of the months, long or short, stand in front of the other texts in their
  own order, unless `@customListSort` is off. `descending` is the mirror image.
- **Selected** is what the column's own filter lets through: everything without one, and nothing with a filter that is
  no list and not "not empty" (FS-01 §4.11). For a pivot table the file says it.
- **With data** is an item of which a row is visible. Where the slicer's own column hides the row, it is one that the
  filters of the other columns let through.
- An item of a table without data stands behind the others, but for the three cases of FS-01 §4.14.

#### The box of a slicer

- **White**, over it the fill of the whole, then its lines, then the header with its fill and lines, then the buttons.
  A part of a style takes what it does not state from the whole, and the whole from the font of the Normal style. A fill
  that states its first colour alone, or is of the kind `none`, does not show on a button. **A gradient is straight
  lines from stop to stop**, as in a cell (FS-01 §6.5), in the whole, in the header and in a button, also one of two
  stops and one there and back (1 January 2027, Excel 16.0.20625). Behind a timeline and in its blocks it is mixed
  like that of a shape (FS-19 §4).
- **The header** is as high as its font asks: `SlicerGrid` holds the readings of 23 fonts at up to 13 sizes, 17.28 at
  least, 18.48 for Arial 10 and 19.8 for Aptos Narrow 10, both bold. The caption begins at 6.72, ends at *W* − 46.5 and
  stands in the middle of the height. The line under the header runs from 7.2 to *W* − 7.2 when the header states
  neither a fill nor a left, right or upper line, and from edge to edge when it does.
- **The buttons** begin at 6.75 and end at *W* − 6.75, 3.72 under the header, or at 6.72 without one, with 2.25 between
  two of them in both directions. What reaches below *H* − 6.75 is cut.
- **They are as high as `@rowHeight` says**, and so they are here. Excel has a second answer for the sheet that is in
  front when it opens the file, and nothing in the file tells which one comes: of one workbook it printed them at 20.07
  at once and at 20.88 after four seconds, and 3 to 5 % higher at three other heights; of two others always as stated.
- **When they do not all fit** there is a scroll bar: the buttons end 16.5 further left, and Excel prints the track of
  the bar, 13.5 wide in `F0F0F0`, without arrows. In some files it has a thumb 2 wide, which is not drawn here
  (**OPEN-68**). The first row in view is the one of `@startItem`, but never so late that a full row less than fits is
  seen.
- **The text of a button** begins 6.75 inside it, in one line, and stands in the middle of its height. One that is too
  long is cut at a letter and has `...` behind it.
- **The lines** are as wide on a page at 50 % as on one at 100 %, where everything else shrinks: 0.96 thin, 1.92 medium,
  2.88 thick. They lie inside the box.
- A `@style` that names no slicer style gets the frame of `SlicerStyleLight1` and plain buttons.

#### A timeline

- **Its font** is Aptos Narrow, whatever the workbook's is, 11 for the caption, 10 for the selection and 9 for the other
  texts, where the style states none. A part that states no font, or nothing in it but its family and its character
  set, has the one of the whole; a part that states anything else of it has nothing from the whole. No text is
  underlined, struck through, raised or lowered. A `@style` that names no timeline style gets the workbook's default.
- **Its lines:** the whole, the header, the blocks and the room behind the selected ones each have a line around them
  where the four sides of their border are the same thin one. With sides that are not alike, or a line of another kind,
  there is none. The line under the header is the one of the whole.
- **Its fills:** a part that states one is painted, in white where that has no second colour.
- **From the top:** the caption and the line under it, at 18.06 for 11 pt; the selection in words at the left, the name
  of the level with a small triangle at the right; the upper row of labels (the years, or the months over days); the
  lower one; the blocks, 12.12 high; and 18.06 under their upper edge the scroll bar. The row of the selection and of
  the level goes when both are off. Without a caption the room of one of 10 pt stays. A row of labels is as high as a
  line of its font and 4.19 more.
- **A block** is as wide as the font of the lower labels asks for. Twice the width of `2026`, `Q4`, `May` or `30`, each
  in whole pixels of 0.75, and four pixels more are a year of 365 days, a quarter of 90, a month of 30 or a day; every
  day of the axis has its share of that, and in days 0.04 more. In Aptos Narrow 9 it is 40.5, 25.5, 33 and 22.54, and of
  each block 1.98 at its end stay free. This holds for the 92 timelines that were asked, in six fonts from 6 to 18
  points.
- **The first day in view** is `@scrollPosition` as long as a part of the selection is seen from it or stands right
  beside the view. Else the selection stands in the middle. An axis that fits as a whole and has a selection begins at
  its first day; without a selection and without a day of its own a timeline shows the end of its axis.
- **The selection in words** goes by `@selectionLevel`: `2025 - 2026`, `Q1 2026`, `Q1 - Q2 2026`, `Nov 2025 - Feb 2026`,
  `Jan 5, 2026`, `Jan 5 - 9 2026`, `Jan 28 - Feb 3, 2026`; without one it is `All Periods`. A text that is too long is
  cut behind a word and has `…` behind it, or behind a letter where there is no room for a word. A label of the lower
  row is cut by the edge of the view.
- **The scroll bar** has its two arrows, a thumb as long as the part of the axis in view, 12 at least, and behind it the
  selection in a light shade of the colour of the selected blocks, the last one of a gradient, and in `E6E6E6` where
  these have a pattern or no colour. Without a scroll bar the arrows stand beside the blocks.
- Everything shrinks with the page, the lines too.

These words are the ones of an English Excel, and so is `(blank)`.

#### What the report says

One `F-LAY-slicer` for each frame, at its cell and under its name:

| status | when |
|---|---|
| `rendered` | as above |
| `approximated` | an order or a height that was not measured (**OPEN-68**); a filter of another column that is not worked out, so that a button may have data; a style that the workbook does not have; a gradient behind the slicer or the timeline, drawn in bands; a pattern, drawn as the mixture of its two colours; slicers on sheets that print at different scales, where Excel gives the text of all of them the size that suits the first |
| `unsupported`, not drawn | the file does not describe it (FS-01 §4.14), or it is one of a data model; its anchor states no rectangle; or a limit |
| `skipped` | a hidden one, one set not to print, one on a sheet in draft quality (§5.5), and one over hidden rows or columns alone: Excel prints none of them |

**The limits** are the workbook's and not one slicer's: 20 columns of a full sheet of rows to look through, 2 097 152
items, 100 000 buttons and periods on its pages, a text counting as one more for every 32 characters and a gradient as
16 more, and 10 000 periods for one timeline. The one that passes them is `unsupported`; what came before it is drawn.

A slicer in a group is FS-19 §9's, which reports it, and one on a chartsheet is §4.3's.

### 14.3 Embedded objects

An embedded object, an ActiveX control and a picture of the legacy drawing reach this layer as frames of the kind `EmbeddedObject` (FS-01 §4.13), in the order they are painted. Excel prints each as three things in one rectangle, and so does `EmbeddedObjectPainter`:

1. the **fill** of the box, over the whole rectangle;
2. the **picture** that the workbook keeps of the object, over the whole rectangle and cropped, by §14.1's rules;
3. the **line** of the box, all of it outside the rectangle (measured on Excel 16.0.20625, 31 December 2026, at 0.75, 1.5 and 3 pt, and at half the size of the page). A line that would be thinner than 0.14 pt on the paper, one without a weight among them, is 0.14 pt wide (the same day, at 60, 100 and 200 %).

The rectangle is the anchor's, by the rules of a `twoCellAnchor`. The style's `rotation`, `flip` and margins change nothing in Excel's print, and are not read.

| what stands in the workbook | `F-PARSE-embedded-objects` |
|---|---|
| a picture that is drawn, or a box without a picture | `rendered` |
| a gradient or a pattern as the fill, a dashed or a double line, a shadow, an effect of the picture, a colour name Windows does not have | `approximated`, and **W3023** names each: the fill and the line are drawn plain |
| a metafile (FS-01 §2.1 reports it too, W4102), a picture that is not in the workbook or cannot be read, no place that can be read, a shape in a group of the legacy drawing, a legacy drawing that is not well-formed | `unsupported` and **W1021**. The box is drawn where it has one and its place is known |
| a hidden object, one set not to print, one that no shape and no picture shows | `skipped`: Excel prints nothing of it, and it makes no page (§4.2(e)) |
| an object with neither a picture nor a legacy shape whose stand-in is not hidden | nothing: the stand-in is a shape and is reported as one |

The picture is a metafile nearly always, which is why most of these objects are still reported. **Not yet as in Excel**: the offsets of a legacy anchor are pixels of the display Excel wrote the file on, which the file does not name; they are read at 96 to the inch, and on a display with another scaling the object stands up to a few points beside its place.

### 14.4 Form controls

A form control reaches this layer as a frame of the kind `FormControl` (FS-01 §4.15), alone or as a member of a group. Excel prints it as it looks on the screen, without the shades of one, and `FormControlPainter` draws the same: the lengths of `FormControlPlan` were read off Excel 16.0.20625's prints on 31 December 2026, most of them whole pixels of its printer. They are those at 100 % and grow and shrink with the page.

| kind | what is drawn |
|---|---|
| check box | a square of 5.4 pt, 2.16 pt from the left and half way down, with a tick in it, or filled with grey when it is mixed; its words beside it |
| option button | the same with a circle, and a disc of 3.24 pt in the one that is chosen |
| group box | a line of 0.96 pt around it, and its title in a gap of the upper one. The gap goes by the square of the page's scale. Without a title there is no gap |
| label | its words, broken into lines and cut at its edges |
| drop-down | a thin line around it, the chosen entry, and the arrow on its button |
| list box | the entries from the first it shows, as many as it has rows, a line around each that is chosen, and its scroll bar, which has a thumb when there are more |
| scroll bar | the track with the thumb where the value stands; without the thumb when there is nothing to scroll |
| spinner | its two arrows |
| button | a box with round corners and its words, where it is set to print |

- **The state** of a check box is that of its linked cell: ticked for TRUE and for a number other than 0, its fraction not counted; empty for FALSE, 0 and an empty cell; mixed for `#N/A`; the file's own for a text that is no number and any other error. An option button keeps the file's own: Excel does not ask the cell when it opens a workbook.
- **The chosen entry** of a drop-down and of a list, and the value of a scroll bar, come from the linked cell in the same way. A number past the last entry is the last one, and 0 or less is none. A list that allows several does not ask the cell.
- **The entries** are the cells of the first column of the range, hidden rows among them, each as its cell shows it and on one line. The range may be on another sheet or behind a name. A range that is gone (`#REF!`) has no entries, in Excel as here. Where no range is stated the entries are those that stand in the file itself, as a macro leaves them there: each as it is written, on one line too. They are chosen, scrolled and counted like the others.
- **The rows** of a list are as many as the file states (`x:Page`), whatever its height, and as high as it takes to fill it: twelve in the height of eleven are lower, and none of them is lost. A list of no rows is a bold line, open on the side of its bar, and has no entry. The bar is always 15 pt wide; the width that the file may state (`@dx`) is not followed yet.
- **The words** of a check box and an option button wrap at the width of the whole control. A line that does not fit is left out.
- **It counts for the range that is printed** as any frame does (§4.2(e)).

| what stands in the workbook | `F-LAY-form-control` |
|---|---|
| a control that is drawn | `rendered` |
| a gradient or a dashed line of its box, a detail of its words | `approximated`, and **W3023** or **W4209** names it |
| a list or a drop-down whose entries are behind a name that stands for a formula | `unsupported`: it is drawn without them |
| more than 20,000 entries in the lists and drop-downs of one document | `unsupported` for the ones behind them: they are drawn without the rest |
| a field to write in or a dialog of Excel 5; a control without a place; a legacy drawing that cannot be read | `unsupported`: nothing is drawn |
| a control that is hidden, set not to print, on a sheet in draft quality (§5.5), or shown by no shape of the legacy drawing | `skipped`: Excel prints nothing of it, and it makes no page |

### 14.5 A picture's own frame

`xdr:spPr` and `xdr:style` of an `xdr:pic` are the two types a shape has (ECMA-376 Part 1 §20.1.2.2.35, §20.5.2.36), and
Excel prints them as it prints a shape's: FS-19 §2 states the outlines, §4 the fills, §5 the lines and §6 the effects,
and only what differs for a picture stands here. Read on 2026-12-31 off Excel's own export (16.0 build 20625,
`tools/oracle-probe/fs19-looks.py`, sheets "Turned", "Cut", "Effects", "Fills" and "Parts" of `IMG/picture-looks`, whose Excel
pages lie beside the workbook).

- **A turn is a turn of the pixels about the middle of the frame**, by any angle and after the mirrors. Beside the
  turned picture the page shows what is under it. In a group the group's own turn and mirrors come on top (FS-19 §9.1).
- **The outline cuts the picture.** The picture is spread over the bounds of the *outline*, not of the frame: over
  the box of a `wedgeRectCallout` with its tail. An open path cuts like a closed one. Only the paths that are filled
  count: the pointer of a `borderCallout1` is a path with `fill="none"` and takes nothing of the picture.
- **The line lies outside of the outline, whole**: a line of 6 pt begins at the edge of the picture and ends 6 pt
  beyond it, and covers nothing of the picture. Its corners are those of a stroke along a path half its width outside
  of the outline, and `@algn` changes nothing. `cap`, `dash` and `join` are FS-19 §5's. **Along a path that states
  `extrusionOk="false"` the line lies on the edge instead,** half of it on either side, as a shape's does: the edges and
  creases of `can`, `cube` and `smileyFace`, the pointer of a callout. A path that states nothing may be extruded, and its
  line lies outside; a freeform's paths go by the same rule.
- **The fill lies behind the picture** and is seen where the picture lets it through: at its transparent pixels, beside
  a crop that reaches past the raster, and beside a stated `a:fillRect`.
- **A stated `a:fillRect`** sets the picture in from each side by that share of the outline's bounds, or out over it
  where the share is negative; the outline still cuts it.
- **`a:tile`** lays the picture beside itself, by the rule of FS-19 §4.2.
- **The style's line, fill and effect** (`a:lnRef`, `a:fillRef`, `a:effectRef`, each where its index is not zero) stand in for what
  `xdr:spPr` does not state, as for a shape.
- **The effects are FS-19 §6's**, cast by everything the picture prints: a transparent pixel casts no shadow and throws
  no light, and the line and the fill count with it.

**How it is drawn.** The display list turns no picture and clips to nothing but upright rectangles (FS-08 §3), so
`ShapeFramePainter.FramedPicture` paints the pixels: the turned and cut picture is one `image` op whose payload is a PNG
with an alpha channel, the shadow, the glow and the reflection another each, and the line and the fill are paths. The
payload has as many pixels as the source has under it, or a whole multiple of them where that is fewer than 200 to the
inch, and never more than 240 to the inch; an effect has fewer, because it has no edge. A picture that is not cut and
not turned past a right angle keeps its own payload (§14.1), whatever its line and its effects. A frame that looks as an
earlier one does at the same place of its sheet is not painted again: the logo of every sheet is one payload. Every pixel
painted counts against `RENDLIO_MAX_EDITED_PIXELS` (FS-12 §5, W8115) before it is painted. Coordinates and pixels are a
function of the file alone (FS-00 §3 R4): the arithmetic uses no function of the platform's.

**What is reported.** All of this is `rendered`. `approximated` with a **W3023** that names it: `a:effectLst` where it holds an
effect without a rule, `a:scene3d`, `a:sp3d`, and an outline that cannot be evaluated or is of a preset FS-19 does not
know (the picture is then a rectangle). `approximated` with FS-19's own code: a fill or a line that a shape approximates too, a
gradient among them. An outline that encloses nothing — `line` — shows no picture, as in Excel, and without a line or an
effect that leaves nothing on the page the picture is `skipped`.

---

## 15. Links

A link of a cell becomes an area of the page that can be clicked (FS-08 §3.3); FS-07 §4.1 writes it. It changes nothing that is drawn. A link on a picture or a shape is not made yet: §15.3. A run that makes pictures of its pages (`--format png`) has nothing to click and leaves this section out, report entries included.

Everything about Excel here was read out of its own PDFs, 16.0.20625 on 2026-12-30: the workbook of `LAY/links`, five probe workbooks, and the nineteen public test workbooks whose PDF has links.

### 15.1 What a link leads to

A sheet's links are its hyperlinks and its cells with a `HYPERLINK` formula (FS-01 §4.8). Of several for the same cells the last one counts, and a hyperlink goes before a formula, both of which are Excel's answers too.

**An address** is written if it begins with `http:`, `https:` or `mailto:`, in any case (FS-12 T16). Every other one — `ftp:`, `file:`, `javascript:`, a file beside the workbook, `www.` without a scheme — is left out and reported as `F-SEC-hyperlink-scheme` `skipped`; Excel writes all of them. The report names the cell and not the address.

- White space round the address is no part of it.
- What a PDF may not hold in an address is written as its UTF-8 bytes, `%C3%BC` for `ü` and `%20` for a space; so is a `%` that begins no such byte. What is written that way already stays as it is. (Excel writes the space and the `ü` as they are, and `a%20b` as `a b`.)
- In a web address a backslash before the first `?` or `#` is a slash.
- `@location` beside an address is what stands behind its `#`, in place of anything the address has there.
- An address with nothing behind its scheme leads nowhere, below.

**A place in the workbook** is `@location` without an address, or an address that begins with `#`, which is how `HYPERLINK` and several programs that make workbooks write it: a cell or a range with or without its sheet, of which the first cell counts, or a defined name, one of the sheet itself before one of the workbook. Sheets and names are found whatever the case. It becomes a jump to the first page that has the cell in its own rows and columns, not in the repeated titles; if none has it but the sheet is printed, to the beginning of the sheet's first page, because `A1` in a list of contents means the sheet. The jump puts the cell into the upper left corner of the window; in the first row or column of a page it counts from the edge of the paper, so that the header is seen. **This is not what Excel does:** it writes `Sheet1!A1` of a formula or a shape as a web address, which leads nowhere, and of a hyperlink nothing at all.

**A link leads nowhere** if it names no target, a place the workbook does not have, or a sheet that is not printed. A chartsheet has no cells, so `Chart1!A1` is no place either; Excel does not follow such a link (`16.0.20625`, 30 December 2026). It is left out and reported as `F-PARSE-hyperlinks` `skipped`. So is a jump whose page is left out by `--pages`, or stands in another document of `--split-sheets`; that one is reported at its sheet.

**The address of a formula is read, not calculated.** Read are a text, a cell, and both put together with `&` or `CONCATENATE`; a whole number is written with all of its up to 15 digits, whatever its format, and an empty cell is nothing. Without a second argument the cell shows the address, and that is taken. Of `IF` and `IFERROR` the cell shows one of two values: if it is not what the one gives, it is the other. A formula that shows something else than its link has none, and nothing is reported. Every other formula is `F-PARSE-hyperlinks` `approximated`, **OPEN-62**.

### 15.2 Where the area lies

The area covers the cells of the link on every page that shows them, the repeated titles included, and is cut at the printable body. The first cell of a merged range stands for all of it. Hidden rows and columns have no area. Where the text of a single linked cell runs over into its neighbours (§8.8), the area reaches as far as the text does.

Excel's areas are smaller: one for each line of text, as long as the text, and one without any width for a cell that shows nothing. Ours is the whole cell, which is easier to hit and lets an empty one be clicked too. Of a link over several cells only the cells count, not a text that runs out of them.

A document has at most 100,000 areas, and no more than that many links of a sheet are looked at; Excel allows a sheet 65,530. What finds no room is `F-PARSE-hyperlinks` `approximated`, once for its sheet.

### 15.3 Links of pictures and shapes

A picture or a shape is a link if its own `xdr:cNvPr` states an `a:hlinkClick` with an `@r:id` that is not empty; a member of a group is asked for itself. Excel writes an area over the whole of it, to a web address as well as to a place in the workbook (read out of its PDFs of three public test workbooks, 2026-12-30). We write none. Each one that prints is `F-LAY-drawing-links` `approximated`, located like the frame: the picture is on the page and cannot be clicked. One that is hidden or does not print with its sheet has nothing to click and no entry. The print area is not asked for, as with every other entry of a frame, so a linked picture that stands beside it has one too, although no page shows it. A link in the text of a shape is FS-19 OPEN-52's.

## 16. Notes

A note of a cell (`xl/comments*.xml`; FS-01 §4.16 reads it) is printed where `pageSetup/@cellComments` asks for it: `atEnd` puts all notes of the sheet on pages of their own behind its other pages, `asDisplayed` prints the notes that are shown on the sheet where they stand. Without the attribute, or with `none`, no note is printed, which is `W1013` (FS-01 §4.9). Any other value is `W3016` and prints none.

What is said here was read out of Excel's own PDFs, 16.0.20625 on 2026-12-31 and 2027-01-01: 75 probe workbooks with 311 sheets, and the two workbooks of `LAY/notes-at-end` and `LAY/notes-as-displayed`. A pixel is one of the printer's, of which 600 are an inch.

**Threaded comments** are another thing in the same parts: Excel writes an ordinary note for each, for programs that do not know them. Shown on the sheet they never print, in Excel as here. At the end of the sheet Excel prints them, with a print area those of its cells, with the names of their writers and the time of every answer in the local time of the computer. We print none of it: `F-LAY-comments-print` `unsupported`, once for each comment of the sheet, those outside its print area too, and `W3016` once for the sheet (**OPEN-69**).

### 16.1 At the end of the sheet

**Which notes.** All of them, hidden ones and those of hidden rows and columns too. With a print area only those whose cell lies in it, as the file states it: `$A:$C` prints a note in `B400` although the content ends in row 4, and where nothing at all stands in the area the notes are printed alone. A sheet without a cell has its pages of notes too. A note counts for nothing else: it widens no range and changes no scale.

**The pages** follow all other pages of the sheet, once, behind the last print area. With `atEnd` a sheet prints the empty pages at its end too, also one without a note (§6.4). The pages of the notes have its paper, margins, header and footer, and count as its pages do. They have no gridlines, no row numbers, no repeated titles and are not centred. Nothing is cut at the margins.

**The lines.** Two for each note, by row and then by column, and an empty line between two notes:

```text
 Cell: B4
Note: The text of the note.
```

- The text is written in the first font of the workbook at the scale of the sheet, in its size, weight, slant and colour, and struck through if that is; the lines under an underlined font Excel paints white here, so that none are seen. What the runs of the note state does not count. The name of the author is no part of it unless the text begins with it.
- `Cell:` and `Note:` end one blank before the texts, which all begin the width of `Note: ` from the left margin. **They are bold only if the first font is, as the file states it, the one Excel gives a new workbook:** `Aptos Narrow`, 11 pt, family 2, scheme `minor`, theme colour 1, without a `charset`, neither bold nor italic, underlined or struck through; a file without styles has it too. With every other font, one that differs in a single one of these too, they are regular, also where the font is bold and the texts are.
- The text breaks at the right margin by the rules of a cell (§8.5), the name of the cell too. A line feed ends a line, and so does a carriage return, alone or before one. The blanks a note begins with are left out, those of its later lines are not. A note without a text has no line `Note:`. Where the margins leave the text no room, the two words stand alone.
- On a sheet that is read from the right everything is mirrored: the words stand at the right margin, and the texts end before them.
- The lines are as far apart as the rows of that font are high (§3.2), and the first baseline stands four pixels higher than it would in a cell at the top margin.
- A page takes every line that begins above the bottom margin. A note may be divided anywhere; the empty line between two notes begins no page.

### 16.2 As displayed

**Which notes.** Those whose box the sheet shows (`visibility` of the `v:shape`) and prints (`x:PrintObject`), those of hidden rows and columns too. None on a sheet that is printed as a draft. A box widens the printed range as the frame of a drawing does (§4.2 (d)), in a draft too; on a sheet with a scale the cell of the note does not. Excel differs from that in three cases, which are not done here: on a sheet that is fitted to pages it counts the line to that cell too; it counts a box without a size up to the cell at which it ends; and a box that is the last thing of a sheet and ends with a row at a page break does not take the page behind it. With a print area every box that takes a cell of it is printed, whole; of a box beside it nothing is, not even the line in the area.

**Where.** The box stands at its `x:Anchor` and grows with the scale. It is drawn whole on every page of which it takes a cell, a hidden one too; the row and the column at whose edge it ends are not among them. So a box that ends where its page does is not on the next one, and a box that begins in the hidden last column of a page is on that page as well. A page whose rows or columns are all hidden shows none, and a box whose corners stand the wrong way round is on no page. It lies over cells, borders, drawings and form controls, whatever `z-index` those have, and is cut by the paper alone. The notes follow each other by theirs. Each is drawn in this order: the line to its cell, the arrow, the shadow, the box, the text.

**The line** is 0.14 pt wide at every scale. It leads to a point 7.3 pixels right of the cell's right edge and 8.9 below its upper one, of merged cells the edges they have together, and ends 4 pt before it, under an arrow 6 pt long and 6 pt wide; both grow with the scale. It begins at the box's upper left corner if the box stands right of that point, else at its lower right corner if the box ends above it, else at its upper right one. A box that covers the point has no line. The line is cut where the cells of the page end. (Excel lets it go on for 8 pixels, and that of the first box of a page up to the margin. That is not drawn here: a hairline of a few points beside the cells, and a long one with its arrow where the cell of the note lies behind the last printed one.)

**The box.** Fill and outline are those of the `v:shape`: white and 0.75 pt black without any, none with `filled="f"` or `stroked="f"`; an outline without a width is one pixel. `v:fill/@opacity`, a `dashstyle` of numbers and `dash` are followed. The line and the arrow have the colour of the outline. **On the yellow of Excel's own notes, a `fillcolor` that is `#ffffe1` and nothing else, outline, line, arrow and shadow are black, whatever the file states.** Only `v:shadow/@on` casts a shadow: the box once more 2 pt to the right and down, or by the shadow's `offset`, in its opacity and its colour, `#808080` where it states none. With `obscured="t"`, as Excel writes it, only what lies outside the box is drawn if the box has no fill or lets see through it. Without it the whole shadow is seen through such a fill, and a box without a fill casts the shadow of its outline alone. A box with neither fill nor outline casts none.

**The text** has the fonts and colours of its runs; `indexed="81"`, which Excel writes for every note, is black. It keeps half the width of the outline free on every side (8 pixels where there is none), and at the sides a quarter of a digit of the first run's font besides, each in whole pixels as printed. **It is divided into lines as it is printed,** by the room and the letters at the scale of the page: at another scale the lines of the same box may end at other words. The lines are as high as in a cell at 100 %, grow with the scale, and stand four pixels higher. `x:TextHAlign` and `x:TextVAlign` are followed; the blanks at the end of a line take no room. A single line stands in the middle with a vertical `Distributed`, and at the top with `Justify`. A text that is too high for its box begins at its upper edge, and with `Bottom` the last line that begins in the box stands at the lower one. What does not fit is cut.

**Margins of its own** a box has unless it says `o:insetmode="auto"`, as Excel writes every new one; with that `v:textbox/@inset` counts for nothing. With `custom`, or without the attribute, as in a workbook that Excel for the Mac saved, the text keeps the margins of `inset` and half the width of the outline, and none of the rest above. They are the left, the upper, the right and the lower one, 7.2, 3.6, 7.2 and 3.6 pt where one is not stated, count for the dividing into lines and for every alignment, and grow with the scale. A box that they leave no room prints no text.

**Not drawn as in Excel**, `F-LAY-comments-print` `approximated` once for the note, with the name of what is missing, and `W3016` once for the sheet: a form that is no rectangle (the box is one), turned text (it stands upright), lines stretched to the width of the box (they stand at the left), a gradient (its first colour), a double outline (one line), a `dashstyle` by a name other than `dash` (no gaps). A box that states no place is `unsupported`.

## Feature registry entries

All ids live in `spec/features.yaml` before implementation (CONTRIBUTING.md rule).

| id | title | milestone |
|---|---|---|
| F-LAY-mdw | MDW measurement & px/pt conversion | M1 |
| F-LAY-col-width | Per-column widths (`cols/col`) | M1 |
| F-LAY-col-default | Default column width (defaultColWidth / baseColWidth) | M1 |
| F-LAY-col-hidden | Hidden columns & collapsed outline groups | M1 |
| F-LAY-row-height | Explicit & default row heights, zeroHeight | M1 |
| F-LAY-row-auto | Auto row height (wrap / LF / rotation / large fonts) | M1 |
| F-LAY-row-hidden | Hidden rows | M1 |
| F-LAY-print-area | `_xlnm.Print_Area` incl. multi-range | M1 |
| F-LAY-used-range | Used-range trimming | M1 |
| F-LAY-paper | Paper size, explicit paper dimensions, orientation | M1 |
| F-LAY-scale | Fixed scale 10–400 | M1 |
| F-LAY-fit | Fit-to-width/height | M1 |
| F-LAY-margins | Page + header/footer margins | M1 |
| F-LAY-titles | Print titles (repeat rows/cols) | M1 |
| F-LAY-breaks | Manual row/column breaks | M1 |
| F-LAY-pagination | Automatic pagination | M1 |
| F-LAY-page-order | downThenOver / overThenDown | M1 |
| F-LAY-centering | Horizontal/vertical centering | M1 |
| F-LAY-gridlines | Printed gridlines | M1 |
| F-LAY-headings | Printed row/col headings | M1 |
| F-LAY-halign | general/left/center/right alignment | M1 |
| F-LAY-halign-fill | Fill alignment | M1 |
| F-LAY-halign-cc | Center-continuous alignment | M1 |
| F-LAY-halign-justify | Justify/distributed (horizontal & vertical) | M1 |
| F-LAY-valign | top/center/bottom vertical alignment | M1 |
| F-LAY-indent | Indent | M1 |
| F-LAY-wrap | Wrap text | M1 |
| F-LAY-rotation | Text rotation 1–180 | M1 |
| F-LAY-stacked | Vertical stacked text (255) | M1 |
| F-LAY-shrink | Shrink-to-fit | M1 |
| F-LAY-spill | Text overflow into neighbours | M1 |
| F-LAY-merge | Merged-cell layout | M1 |
| F-LAY-borders | Border conflict resolution & painting | M1 |
| F-LAY-hf | Headers/footers with field codes | M1 |
| F-LAY-hf-variants | differentFirst / differentOddEven | M1 |
| F-LAY-hf-picture | `&G` header/footer pictures | M1 |
| F-LAY-hf-path | `&Z` path field | M4 |
| F-LAY-print-errors | `pageSetup/@errors` display | M1 |
| F-LAY-bw-draft | blackAndWhite / draft options | M1 |
| F-LAY-comments-print | Notes at the end of the sheet and as displayed | M1 |
| F-LAY-background | Sheet background image (detected, never printed) | M1 |
| F-LAY-chartsheet | Chartsheet single-page print | M1 |
| F-LAY-drawing-links | Links of pictures and shapes in the PDF | M4 |
| F-LAY-shape | DrawingML autoshape (`xdr:sp`) drawn in its anchor rectangle (consumed; owned by FS-19) | M1 |
| F-LAY-textbox | DrawingML text box (`xdr:sp` with `txBox`) and its text body (consumed; owned by FS-19) | M1 |
| F-LAY-connector | DrawingML connector (`xdr:cxnSp`) drawn in its anchor rectangle (consumed; owned by FS-19) | M1 |
| F-LAY-group-shape | DrawingML group shape (`xdr:grpSp`) and its child transform (consumed; owned by FS-19) | M1 |
| F-LAY-slicer | Slicers and timelines, drawn as Excel prints them | M1 |
| F-LAY-smartart | SmartArt diagram (`xdr:graphicFrame` over diagram `graphicData`) drawn from the finished drawing the file brings | M1 |
| F-LAY-form-control | Form-control shapes in a worksheet drawing (button, checkbox, list box) | M1 |
| F-LAY-cell-checkbox | TRUE and FALSE shown as a check box in the cell | M1 |

## Warning codes

| Code | Severity | Message template | When |
|---|---|---|---|
| W3001 | warn | `Unknown paperSize {code}; Letter substituted` | §5.1 unknown code, no explicit dimensions |
| W3002 | info | `scale {value} outside 10–400; clamped to {clamped}` | §5.3 step 1 |
| W3003 | info | `Column {col} ({pt} pt) does not fit on its page; the part past the edge is not printed (matches Excel)` | §6.6 |
| W3004 | info | `Row {row} ({pt} pt) does not fit on its page; the part past the edge is not printed (matches Excel)` | §6.6 |
| W3005 | info | `Manual page breaks ignored (fit-to-page active)` | §5.3 step 3 |
| W3006 | warn | `The print area is no plain range of this sheet and was not used; used range substituted` | §4.1 |
| W3008 | warn | `Header/footer picture (&G) not rendered: {reason}` | §11.5 |
| W3009 | info | `alignWithMargins=false treated as true` | **no longer emitted since 2026-12-30** (RE-1939): §11.4 has the rule. Allocated, not reused |
| W3010 | warn | `Alignment '{align}' is not drawn yet; '{fallback}' is used` | **no longer emitted since 2026-12-31** (RE-1944): §8.2 and §8.3 have the rules. Allocated, not reused |
| W3011 | info | `Shrink-to-fit floor reached in {ref}; text clipped` | §8.7 step 4 |
| W3012 | warn | `The print titles are no range of whole rows and columns of this sheet; ignored` | §6.1 |
| W3013 | info | `Merged range {ref} crosses a page break; drawn clipped per page` | §8.9 |
| W3014 | warn | `Fit-to-page target {fw}x{fh} unreachable at 10%; emitting {nx}x{ny} pages` | §5.3 step 7 |
| W3015 | info | `Sheet background image not printed (matches Excel)` | §10 |
| W3016 | warn | `cellComments='{value}': not every note is printed as in Excel` | §5.5, §16 |
| W3017 | info | `Rotated text emitted as outlines; not text-extractable; runs: {count}` | §8.6 step 7, once per sheet |
| W3018 | info | `The print option {option} is not supported yet and is ignored` | §5.5 blackAndWhite/draft |
| W3019 | warn | `Unparseable header/footer sequence '{seq}' rendered literally` | **no longer emitted since 2026-12-30** (RE-1939): §11.1 rule 6 has what Excel does with one. Allocated, not reused |
| W3020 | warn | `The &Z field (the folder of the workbook) prints nothing` | §11.2 |
| W3021 | info | `Sheet '{name}' has no printable content; skipped` | §4.2, and §4.1 when every whole-axis member of a print area intersects to nothing |
| W3023 | info | `Picture '{name}': {constructs} not applied; the rest of the picture is drawn` | §14.1, once per picture carrying a construct layer 7 does not reproduce yet, naming every one it carries; beside that picture's `F-IMG-picture` `approximated` occurrence. A crop is never named: layer 7 draws it, or draws nothing where it leaves no pixel visible |

Severity `warn` rows above whose feature occurrence is `unsupported` participate in exit code 2 per FS-10 §4; `approximated` + warn → exit 1.

## Fixtures

All under `spec/fixtures/LAY/<id>/` with `input.xlsx`, `README.md`, and golden `expected.ir.json` (canonical serializer, FS-08 §6) unless marked *assertions* (targeted asserts instead of full golden).

**§14.1's picture arm is asserted by fixtures under `IMG/`, and FS-01's table lists them.** `IMG/anchored-pictures` — the arm over all three anchor kinds, both faithful absences, a turned picture and one straddling a manual row break — and `IMG/picture-crop` — the crop arm over markup desktop Excel wrote: an inset, an outset, a crop under `@flipH` and a crop across a break — and `IMG/grouped-pictures` — ten groups desktop Excel wrote, a picture in each — and `IMG/picture-looks` — §14.5 over a hundred frames, held to Excel's pages of the same workbook — are FS-01's rows because `F-IMG-picture` is FS-01's id, and each golden is a **product** conversion's IR (FS-01's Fixtures preamble), which is the other reason none is a row here: every `LAY/` golden below is the run `LayoutEngineRun` writes, which reads no media table, so a picture in a `LAY/` workbook is graded there and draws nothing — `LAY/drawing-extent`'s two are the only such frames, one of them hidden, and a product conversion of that workbook draws the other.

**The `LAY/` directories of shapes are not in this table, and that is not an omission.** They are **FS-19's** fixtures and are listed in FS-19's own Fixtures table, which is where their golden/*(assertions)* disposition is decided. `LayGoldenTests` reads both tables — it is a census over the *directory listing*, so it has to — and asserts the two are disjoint: a directory listed by both modules is an ownership question and a silent last-one-wins would hide it.

**The golden debt this section used to record is closed (RE-657).** `col-width-mdw`, `col-default-base`, `col-default-explicit`, `col-hidden-outline` and `row-heights` landed with §2 and §3.1 (RE-609), which produces a `SheetGrid` and no pages — so there was no display list for a golden to be of, and their expectations were targeted assertions over that grid, deferred rather than waived. §8.1–§8.4's cell content (RE-622) filled layer 6, and §12's page assembly (RE-657) swept the directory: every row of the table below now carries `expected.ir.json` except the three marked *assertions*, and `LayGoldenTests` enforces exactly that correspondence — a directory with no golden is a finding unless its row carries the marker, and a row that carries the marker and a golden is a stale row. So the gap this paragraph used to keep visible is now held by a test rather than by prose, and the exemptions are stated in the table itself: two report-only constructs (`background-image`, `grid-color`), one tolerance (`row-auto-metrics`), and the four FS-10 §2 sheet-export rows RE-1152 added, whose expectations are file names, page counts and two documents compared against each other — none of which a byte comparison against one committed display list can carry.

| Fixture id | Exercises | Key assertions |
|---|---|---|
| col-width-mdw | §2.2 formula, Calibri 11 | width 10.7109375 → 139 display px → 503 printer px → 60.36 pt |
| mdw-probes | §2.1, over bytes **desktop Excel wrote** | eight workbooks of the sweep that first read Excel's digits (the unpublished oracle-probe record FS-03-open-1-mdw §7). `input.xlsx` is the Calibri 11 member and carries the golden: seven columns typed in Excel at 1, 2, 5, 8, 10, 20 and 50 characters, so §2.2 runs over stored widths **Excel** chose. The other seven are the same seven columns under three more families and the four bold slopes; they carry no golden of their own |
| printed-grid *(assertions)* | §2, §3, §6.3, §7 | five workbooks, one per grid font — Calibri 11, Arial 10 and 11, Aptos 11, Times New Roman 12 — each with six sheets: stated widths, default columns three ways, stated heights, and rows Excel fits. `excel.json` holds every gridline of every page of Excel's own export, in printer pixels, and the assertion is that every column and row edge here is the same pixel |
| pivot-pages *(assertions)* | §6.7, §8.12 | sixty-three sheets, each with one pivot table and what it does to the pages: ends behind its items, beside manual breaks, full pages, hidden rows, a print area and a fitted sheet; and the labels that stand once more, on the rows and over the columns. `excel.json` holds the texts and every rectangle of Excel's 335 pages, and the assertion is that ours have the same ones |
| page-windows *(assertions)* | §7, §9.3, §12 layers 2, 3 and 5 | one workbook of twenty-one sheets: what a page shows at its ends, what it repeats of its titles, which cells of one colour are one area, which lines a text takes away, and what a text at a slant opens. `excel.json` holds every rectangle Excel paints on the 75 pages, and the assertion is that both pages show the same colours along every one of them |
| printed-pages *(assertions)* | §3.2, §4.1, §4.2, §5.3, §6.1, §6.3, §6.4, §6.6, §8.3 | seven workbooks of 124 sheets: pages at the end of a sheet, columns wider and rows higher than the page, sheets fitted to three pages and more, repeated columns and rows of every size inside and outside the print area, drawings that end on an edge, rows too low for their text, print areas that are formulas. `excel.json` holds the last gridline across and down of every page Excel printed, and every sheet here has those pages |
| print-headings *(assertions)* | §7, §5.3, §6.3, §6.5, §6.6 | 29 sheets that print their row numbers and column letters, at three scales, over several pages, fitted, centered, with titles, hidden rows and columns and print areas, and read from the right. `excel.json` holds the heavy lines of every page Excel printed and which letters and numbers stand on it, and every page here has the same |
| col-default-base | §2.3 absence path | no defaultColWidth → 120 display px → 52.08 pt columns |
| col-default-explicit | §2.3 presence path | defaultColWidth 10 → px(10) of §2.2, without the padding and without the multiple of 8 |
| col-hidden-outline | §2.4, collapse | hidden + collapsed-group cols are 0 pt; pagination unaffected |
| row-heights | §3.1 | `ht` counts with customHeight only; zeroHeight default-hidden |
| row-auto-metrics *(assertions)* | §3.2 | the heights Excel gives this workbook's own rows: one to four lines in four fonts, a wrapped cell, a merged one that asks for one line, a line feed without wrap that asks for none, shrink-to-fit and spill, which move no row, `@customHeight`, 45° and stacked text; pagination is charged the fitted heights |
| links *(assertions)* | §15 | every address and place comes out as the table in the test says, or is reported; an area covers its cells on each page that shows them, merged, repeated, across a page break, and as far as the text runs over |
| show-zeros *(assertions)* | §10's `showZeros` | one zero under each kind of format on a sheet that hides them and on its twin; the texts are Excel's |
| used-range-trim | §4.2 | the block starts at `A1`; a style-only fill and an empty text extend it; font-only styling does not |
| hidden-row-extent *(assertions)* | §4.2's zero-extent rule, RE-1455 | four cells, each alone in a row stating `@hidden` — `PUB-0076`'s shape reduced to one sheet. Zero pages, `sheets[].printed=false`, one `W3021` at the sheet and `F-LAY-used-range` `rendered` at the sheet: the same report a sheet with no significant cell produces, because this is §4.2's own W3021 reached by a second road. Un-hiding row 3 makes it print, from `A1` to that row. Assertions rather than a golden because a sheet that emits no page has no display list to serialise; the oracle batch, its two must-print controls and the arms this workbook deliberately does not state are in the unpublished oracle-probe record FS-03-hidden-row-pagination |
| used-range-cf | §4.2 | a cell a conditional-formatting rule fills does not extend the block |
| drawing-extent | §4.2(e), §14, OPEN-50, OPEN-51 | the printed rectangle is `A1:D5` with §4.2(e)'s seam at its fixed point and `A1:N17` with §14 wired, and its two far edges are two different frames'; the three anchor kinds resolve to `K8:N12`, `J2:L5` and `A15:B17` on a grid the file states (60.36 pt columns, 19.92 pt rows); a `twoCellAnchor` whose `xdr:to` states `colOff="0"` counts for that column too; a frame with `cNvPr/@hidden` is read, is the fourth of four, and extends nothing |
| drawing-frame-pages | §14's fourth bullet, §12 layer 7, §5.3, ~~OPEN-30~~, OPEN-50, ~~OPEN-51~~ | two sheets and five chart frames. `Straddle` prints two pages (§4.2(e) puts its rectangle at `A1:E38`, 756.96 pt of rows against the 683.16 pt a page holds): a `twoCellAnchor` frame `C30`→`E38` is painted on **both**, clipped to `(171.12, 631.68, 120.72, 99.6)` on page 1 and to `(171.12, 54, 120.72, 59.76)` on page 2 — 99.6 + 59.76 being its whole 159.36 pt height, so the halves partition it rather than repeating the overlap; an `absoluteAnchor` frame is `(50.4, 94, 56.25, 40)` on page 1 and absent from page 2; a frame with `cNvPr/@hidden` is neither planned nor painted (OPEN-50), on a kind the painter *does* claim. `Scaled` states an 18-column print area, so §5.3's fit search lands on `s = 47` and its `oneCellAnchor` frame paints at `(78.72, 63.36, 79.3125, 37.6)`, everything at that scale; its second frame is anchored outside the area, is planned once and painted never. A **product** conversion composes FS-05's painter (`WorkbookConversion`, RE-1244), which plans four of these five frames — the hidden one is never offered to it — and puts ink on a page for the three that reach one. The golden is the run `LayoutEngineRun` writes, which composes **no chart painter** (its `Inputs` defaults `chartPainter` to null, and this assembly does not reference `Rendlio.Charts`), and is what pins that layer 7 emits nothing at all for a frame whose painter declines — not an empty `save`/`restore` — until one is |
| slicers *(assertions)* | §14.2 | five slicers of one filtered table on one page: selected or not, with data or without, both directions, one to three columns, a scroll bar, no header, a style of the workbook's own. Every text stands where Excel's PDF of the same bytes has it, and the report has nothing to say |
| timelines *(assertions)* | §14.2 | a slicer of a pivot table, whose field has its name in other letters there, and three timelines of its days, in months, days and years, with and without header and scroll bar. The same |
| slicer-flagged *(assertions)* | §14, §14.2, `F-LAY-slicer` | a table's slicer, in an `mc:AlternateContent` whose fallback holds Excel's sentence for programs that know none: the slicer is drawn at the choice's anchor, no shape, no text box, and the sentence on no page. Hidden, set not to print and without its parts it is reported and not drawn |
| shapes-flagged *(assertions)* | §14's report pass, OPEN-50 | six anchored frames in one drawing part and the occurrence each earns: two `xdr:sp` as `F-LAY-shape`, one carrying `cNvSpPr/@txBox` as `F-LAY-textbox`, an `xdr:cxnSp`, a two-member `xdr:grpSp` as one occurrence, and a sixth frame with `cNvPr/@hidden` as the package's only `skipped` entry. Exit 2 while any of the five drawable frames was undrawn; exit 1 since, for the font of its cells alone |
| form-control-flagged *(assertions)* | §14's report pass, OPEN-53 | one native form control — drawing `xdr:sp` + worksheet `controls/control` + `ctrlProp` part, which desktop Excel classifies `msoFormControl` — and no legacy drawing: Excel prints nothing of it. One `F-LAY-form-control`, `skipped`; its shape is not read as one. Nothing else stands on its sheet, so there is no page (exit 3) |
| form-controls *(assertions)* | §14.4, FS-01 §4.15 | a workbook that Excel made, with every kind of control in its states, linked and not, in a group, hidden and not set to print, and six of them at 60 %. `excel.json` has the place of every control and of every word on Excel's pages, and the state of every mark |
| form-control-entries *(assertions)* | §14.4, FS-01 §4.15 | a workbook that Excel made: lists and drop-downs whose entries stand in the file and in no cell, lists with more and with fewer rows than their height, and check boxes and option buttons with half a fill, half a line, a line without a weight and one of a pattern. `excel.json` has the place of each on Excel's page, and its fill and its line |
| form-control-entries-legacy *(assertions)* | §14.4, FS-01 §4.15 | the same with the controls in the legacy drawing alone, as in a workbook of Excel 2007 |
| cell-check-boxes *(assertions)* | §8.11, FS-01 §6.11 | a workbook that Excel made: boxes in four faces, three sizes and every alignment, at 100, 50 and 120 %, and a sheet of what changes them and what does not. `excel.json` has all 364 as Excel prints them |
| smartart-flagged *(assertions)* | §14's report pass | one `xdr:graphicFrame` whose `a:graphicData/@uri` is the diagram namespace, over four `diagram*` parts and no finished drawing, reported `F-LAY-smartart`; exit 2 |
| chartsheet-page | §4.3, §5's chartsheet arm, §12, §14 | one worksheet and one chartsheet, two pages in workbook order. The chartsheet's is its own landscape Letter page, 792 × 612 pt, under its own stated margins (0.5 / 0.5 / 0.75 / 0.75 in), so its body is `(36, 54, 720, 504)`; its one `xdr:absoluteAnchor` chart frame — `pos` (36, 18) pt, `ext` 576 × 432 pt — is planned once over that rectangle and painted once with the body's corner as the origin at scale 1, so it lands at `(72, 72, 576, 432)`, the anchor's own size with nothing fitted. Its header and footer are the chartsheet's own, `&A` and `Page &P of &N`, reading `Chart` and `Page 2 of 2`; one `F-LAY-chartsheet` `rendered`, no `F-LAY-scale`. The golden is the run `LayoutEngineRun` writes, which composes no chart painter, so its page 2 is the background, the body clip and the header and footer with no chart ink; `CHT/chartsheet-chart` is the product conversion of a chartsheet that draws one |
| print-area-multi | §4.1 | two ranges → pages concatenated in listed order; no trimming inside explicit area |
| print-area-whole-column | §4.1's whole-axis rule | `Columns!$A:$H` over cells spanning rows 4–43 and columns B–D prints `A1:H43` — the rows from 1 to the last value, and all eight stated columns kept though five hold nothing; `Rows!$3:$9` over cells spanning columns C–F and rows 5–6 prints `A3:F9`, the same rule transposed. One page each, so a rule written for one axis only, or one that trimmed the stated axis too, moves a golden |
| stray-cell *(assertions)* | §4.1, §4.2 | three workbooks around one page of texts in `A1:E32` with a stray cell in the last row or column: 1 page with a print area and 2 with two; 1 for an area over all rows, all columns or the whole sheet; 1 where the stray cell is only bold or a whole column is filled. Without an area, or with one that ends a row above the last, Excel prints 20,972 pages and W8113 names that count. `excel.json` holds Excel's counts, read off its export |
| paper-orientation | §5.1–5.2 | A4 landscape pages are 841.89 × 595.28 pt; unknown code 99 → Letter + W3001 |
| default-paper *(assertions)* | §5.1's sheets that name no paper, FS-10 §2's `--default-paper`, codes 2 and 10 | no `pageSetup`, no `@paperSize` and code 0 → Letter, and A4 under `--default-paper a4`; code 2 → Letter, 10 → A4 and 5 → Legal in both runs; no warning |
| fit-to-width | §5.3 | fitToWidth=1,fitToHeight=0 → 1 strip; scale = largest passing integer; the row break counts, the column break is ignored + W3005 |
| scale-clamp | §5.3 | scale=500 → 400 + W3002 |
| titles-repeat | §6.1 | rows 1–2 repeat on pages 2+; page-1 no duplication; titles reduce body budget |
| manual-breaks | §6.2 | brk id=10 → last row of page 1 is row 10; non-manual brk ignored |
| pagination-basic | §6.3 | break falls before overflowing column; hidden cols contribute 0 |
| oversize-column | §6.3 step 4, §6.6 | a column of 859.44 pt on A4 portrait → a strip of its own, as wide as the page, and W3003 once |
| page-order | §6.4 | same grid emitted in both orders; page sequence differs as specified |
| centering | §6.5 | hCentered block x-offset = (printableW − blockW)/2 |
| gridlines-print | §7 | line ops only inside the used range, from `A1`; none where borders/fills sit; color = constant; one sheet with headings and without gridlines |
| number-room *(assertions)* | §8.1 | numbers under ten codes, eight alignments and six fonts, in columns a few pixels narrower and wider than they need, at 100 % and 60 %, in columns of a few pixels and in merged ranges. `excel.json` holds what Excel's own print shows in every cell, and the assertion is that every cell here shows the same |
| turned-cells *(assertions)* | §8.1, §8.2, §8.6 | a text, a number, a date, `TRUE` and `#N/A` that state no alignment, with an indent and under `fill`, upright, at ±45°, ±75° and ±90° and stacked; hashes of a turned number; a filling number format at ±90°; two lines under eight alignments. `excel.json` holds how far the ink of each keeps from the sides of its cell in Excel's own print, and the assertions compare ours |
| turned-lines *(assertions)* | §8.2, §8.3, §8.6, §9.3 | a text that wraps at six angles under eight alignments; stacked text in several columns under the same; rows of slanted cells with borders and fills side by side; lines at ±90° with one word, two blanks, a number in several parts, an indent and `fill`; stacked columns with blanks, an indent and East Asian letters. `excel.json` holds where Excel prints each word, which way each border goes and which colour stands where, and the assertion is that ours are there, to 1.1 pt (2.5 pt at the end of a long line at 15°) |
| spread-text *(assertions)* | §8.2, §8.3 | `justify` and `distributed`, across and down, with a line feed, an indent and a single word, in two fonts; `fill` over empty neighbours, before a value, over a text longer than its cell and turned; blanks side by side, at the ends of a line and in number formats; repeated and centred text over three pages. The same assertion |
| hash-hinting-budget *(assertions)* | §8.1 | the Excel-authored bytes of `CHT/date-axis`: three sheets whose date column Excel fitted to its six dates (`bestFit="1"`). All eighteen print |
| halign-general | §8.2 | text left, number right, bool/error centered (uses FS-02 classification) |
| halign-fill | §8.2 | 3 whole copies drawn, no partial; a text longer than its cell drawn once and cut there |
| center-continuous | §8.2, OPEN-15 | text centered across 3-cell run; blocked by non-empty cell |
| indent-units | §8.4, OPEN-2 discovery | indent 1..5 across 3 fonts; measured offsets encode the constant |
| wrap-greedy | §8.5 step 2, OPEN-40 | lines end behind a space or a hyphen, a hyphen between two digits too, and not behind an en dash; hard LF honored; a token wider than the column is cut where the line is full; indent narrows the filled width; justify/distributed fill without stating `wrapText`, and their lines go from margin to margin |
| wrap-hard-lf | §8.5 step 1, OPEN-7 | a hard LF divides with `wrapText` set and is nothing with it cleared; an empty line occupies the block |
| wrap-dictionary-script | §8.5's closing paragraph, FS-06 OPEN-16 (b) probe | four Thai words as one break unit — cut where the line is full — and the same four spaced, divided only at the spaces: `F-TXT-linebreak` `approximated` at those two cells and no other, the `detail` naming `Thai`, no `W3xxx`. Two controls carry the conjunction: a Thai word that fits its column and Latin prose the fill divided, neither of which reports. `F-LAY-wrap` stays one `rendered` row throughout |
| rotation-45 | §8.6 steps 1, 3 and 7 | the signed-angle mapping at `@textRotation` 45/90/91/180; the emission: each of the five angled cells' runs is a `nonzero` `fillPath` in the text colour and only the unrotated control `A1` is still a `text` op. A line feed in a cell that does not wrap makes no second line. Every angled cell `F-LAY-rotation` `rendered`; one **W3017** for the sheet, count **5** |
| rotation-wrap | §8.6 steps 1, 2 and 5 | rotation 45, `wrapText=1`, a long text and a low row of a fixed height: the text is divided into lines as long as the row lets them be, side by side, and what stands above and below the row is cut; the unrotated control beside it, same text and same wrap, is divided into three lines that fit |
| rotation-stacked | §8.6 stacked, FS-06 §8 | one upright text op per grapheme cluster, vertical pitch = lineHeight and every baseline `first + k × pitch`; each cluster centred on the stack axis by its own advance; `e` + U+0301 + `x` drawing **two** ops from three code units; §8.2's three edges, §8.3's three placements and §8.4's indent applied to the column; `clusters × lineHeight` published to §3.2. Second sheet: FS-06 §8's rules as `fillRect`s after the runs they cross — spanning `wRun` for single and strike, `wIn − indent` for `singleAccounting`, one per line for a wrapped cell and none under stacked letters |
| shrink-to-fit | §8.7, OPEN-4 discovery | shrunk size quantized to **1 % of the cell's own font size** — step 3's measured rule, 2026-11-28; the 0.25 pt this row stated until then is refuted, not merely unconfirmed; floor behavior + W3011 |
| spill | §8.8 | left/center/right spill directions; blocked by value cell; a number never spills — `Directions!A7` is wider than its column and prints as hashes beside two empty neighbours |
| merged-layout | §8.9 | union rect; anchor content; a box whose cells state their own sides; break-crossing merge clipped per page + W3013 |
| border-conflict | §9.1–§9.3 | 14×14 conflict grid; each edge drawn once with §9.1's winner, on the page of the cell that states it |
| background-image *(assertions)* | §10 | a sheet stating `picture` → exactly one W3015 (info) + one `F-LAY-background` (`skipped`); a sheet stating none → neither |
| hf-field-codes | §11.1–11.2 | every M1 code expands; && literal; &12 sizes; toggles nest |
| hf-variants | §11.3 | differentFirst + differentOddEven by the page's place in the print, beside Excel's own page |
| hf-align-margins | §11.4 | asymmetric margins, `alignWithMargins` 1 and 0, beside Excel's own page |
| STY/workbook-themes *(assertions)* | §2.1, §11.1 rule 3, §11.4 | the height of a row under Excel's own default font, `&"-,…"` and `&"+,…"`, and a header under a bold, underlined and red first font, beside Excel's own page |
| hf-letterhead *(assertions)* | §11.1 rule 6, §11.3–§11.5, §12 | ten sheets in one print: a first header with a picture and theme colors, odd and even after a sheet that prints nothing, lines that divide, a scaled header, a `&G` without a picture, a header under filled cells and a footer over them, each beside Excel's own page |
| hf-footer-color *(assertions)* | §11.4 | when Excel prints the first text of a footer in black under a first font in dark red: 44 sheets, one question each, beside Excel's own page |
| grid-color *(assertions)* | §7, OPEN-5 discovery | Excel print-to-PDF sampled for gridline RGB + width |
| cli-split-sheets *(assertions)* | FS-10 §2's `--split-sheets`, and its composition with `--format png` | one document per selected sheet under `{stem}-{NN}-{sheet}`, named by the **workbook's** index; one report whose `pages.count` is the sum and whose `sheets[].output` names each file; four pairings refused (`-o -`, `--pages`, `--emit-ir`, a piped input); a deterministic split's documents carry four different `/ID`s (FS-10 OPEN-26). The golden is **waived**: this row's expectation is a set of file names and a report, and the fixture's workbook is a byte copy of `paper-orientation`, whose own golden already pins the display list these documents are slices of |
| cli-active-sheet *(assertions)* | FS-10 §2's `--active-sheet` over a workbook whose `@activeTab` is 1 | exactly the `@activeTab` sheet prints and the default selection still prints all three; `--active-sheet --sheets` is exit 3 (FS-10 OPEN-24); an `@activeTab` that names no sheet is exit 3, where one naming a sheet past FS-01 OPEN-20's dropped-element gap prints it. The golden is **waived**: the expectation is *which sheet* printed, which `sheets[].printed` carries and a display list restates |
| cli-range-override *(assertions)* | FS-10 §2's `--range` against a sheet declaring its own §4.1 print area | the flag's rectangle prints and the file's does not (5 pages, where ignoring it is 1 and unioning it is 6); repeated occurrences union in the order typed; the qualifier selects, where a stored area on another sheet counts for none (§4.1); an override for an unselected sheet is inert. The golden is **waived**: the expectation is a page *count* that separates three readings, and a byte comparison cannot state which of the three it failed |
| hidden-sheet-selection *(assertions)* | FS-10 §2's `--sheets` over hidden and very-hidden sheets — ~~OPEN-18~~'s own fixture | a named hidden or very-hidden sheet **prints**, and its `sheets[]` row reads `hidden: true` with `printed: true`; one the selection does not name still prints nothing; the default selection skips both; two orders of one selection lay out one document (**OPEN-18(b)**). The golden is **waived**: (b)'s claim is that two *runs* agree, which is a comparison of two documents rather than of one against committed bytes |
| notes-at-end *(assertions)* | §16.1 | fourteen sheets in the font of a new workbook: order, runs that do not count, pages that end within a note, print areas, hidden cells, no cells, a fitted sheet, one read from the right, margins without room, empty pages at the end with a note and without one, beside Excel's own pages |
| notes-as-displayed *(assertions)* | §16.2 | twenty sheets: the corner a line begins at and what has none, fills, outlines and shadows, the text in its box, its margins and its alignments, texts divided otherwise at 130 % and at 50 %, what a box widens, a print area, a scale, repeated rows, the order, hidden rows, a draft, boxes at the edge of a page and in its hidden last row and column, beside Excel's own pages |
| assembly-order | §12 | op sequence per page matches layers 1–9 exactly (golden IR) |

## Traceability

| URS item | Covered by |
|---|---|
| M1 scope: "row/col sizing incl. MDW font-metrics" | §2, §3 |
| M1 scope: "hidden rows/cols" | §2.4, §3.3 |
| M1 scope: "complete print pipeline — print areas" | §4 |
| M1 scope: "manual + auto page breaks" | §6.2, §6.3 |
| M1 scope: "fit-to-page, margins" | §5.3, §5.4 |
| M1 scope: "headers/footers with field codes" | §11 |
| M1 scope: "repeat rows/cols (print titles)" | §6.1 |
| M1 scope: "page order" | §6.4 |
| M1 scope: cell styles — alignment/rotation layout aspects | §8 |
| M1 scope: merged cells (layout aspects; styles in FS-01) | §8.9 |
| ENG-10..13 (honest report, no silent approximation) | every W3xxx emission point; §Scope OUT rows |
| ENG-33 (determinism) | §1, §5.3 scale maths, §9.1 tie-breaks, EPS rules |
| ENG-60 (language-neutral IR) | §8.6 step 5, §12 (emission stays within FS-08 ops) |

## Open decisions

| # | Question | Discovery task |
|---|---|---|
| ~~OPEN-1~~ **RESOLVED** (RE-1890) | MDW of any grid font. First answered on 2026-11-28 with a table of 96-dpi digits, which printed every column 7 to 8 % too narrow: Excel measures at the display's own resolution and then again on the printer. | Measured 2026-12-28 on 378 workbooks (the unpublished oracle-probe record FS-03-printed-grid); the rule is §2.1's and the numbers are `spec/fonts/excel-line-metrics.txt`'s. |
| OPEN-2 | **Resolved 2026-11-28.** Exact width of one indent unit. Discovery task as issued: "Fixture LAY/indent-units: Excel-print to PDF, measure text x-offsets for indent 1..5 across fonts/sizes; encode the constant (candidate hypotheses: 2× space advance; 3× space advance; MDW-based)". | Done on the FS-13 §2.1 rig; driver `tools/oracle-probe/fs03-open-2-3-4-5.ps1`, record the unpublished oracle-probe record FS-03-open-2-3-4-5 §2. **One indent unit = 3 × the space advance of the workbook's `Normal` font**, and the row's third candidate is nearer the answer than its first: the multiplier is 3, but the font the advance is measured on is the workbook's, not the cell's. Nine cells (Calibri / Arial / Times New Roman × 8 / 11 / 14 pt) gave one step of 6.12 pt in a single workbook against measured cell advances of 1.80–3.96 pt, which rules out any cell-relative rule before a multiplier is in question; three workbooks with the cell font fixed at Calibri 11 and only the `Normal` style varied gave 7.56 / 8.28 / 7.20 pt, each exactly 3 × that workbook's own Normal advance. The committed fixture (Normal = Calibri 11) prints 7.56 pt, and its page also puts §8.1's horizontal inset at 1.944 pt — the stated 1.5 pt quantized up one printer pixel and carrying the block's half-gridline. `LayoutConstants.IndentSpaceAdvances` is 3.0 and `CellContentLayout` measures it on `CellFonts.Normal`. |
| ~~OPEN-3~~ **RESOLVED** (RE-1890) | Auto row height: line-height formula, padding, rounding, and whether a stored `ht` is a minimum. | Measured 2026-12-28 (the unpublished oracle-probe record FS-03-printed-grid): §3.2's five steps, and a stored height is not kept without `@customHeight`; only what is turned or stacked and wraps reads it (§3.2 step 3, measured 2027-01-01). There is no additive padding; the earlier probes of FS-06 OPEN-2 had found that none could be exact. |
| OPEN-4 | **Narrowed to the floor, 2026-11-28.** Shrink-to-fit minimum size ~~and step quantization~~. Discovery task as issued: "Fixture LAY/shrink-to-fit: very long strings in 30/20/10 px cells; measure rendered glyph sizes in Excel PDF output". | **The quantization is settled and §8.7 step 3 carries it: 1 % of the cell's own font size.** Record the unpublished oracle-probe record FS-03-open-2-3-4-5 §4.2 — thirteen distinct sizes from an 11 pt sweep, every one a whole percent of 11, and nine more from a 72 pt sweep where a 1 % step is six times the export's own 0.12 pt quantum and the percents come out exact. The 0.25 pt it replaced is refuted, not merely unconfirmed: two of the thirteen sit 0.09 and 0.10 pt off the nearest quarter-point. **The floor is still open and is now the whole of this row.** Excel rendered 1.2 and 0.24 pt at a 72 pt base, so it does not stop at the provisional 1 pt — but those cells are the only non-monotonic ones in either sweep (a wider column gave a smaller size) and the only ones that are not whole percents, so they refute 1 pt without measuring a replacement. *Remaining task:* a sweep designed for the extreme, at several bases, that establishes what Excel does once the fitting scale goes below a few percent — and whether the floor is a size, a scale, or the point at which Excel stops shrinking and clips. |
| OPEN-5 | **Resolved 2026-11-28.** Printed gridline RGB and stroke width. Discovery task as issued: "Fixture LAY/grid-color: print to PDF from Excel, sample stroke color/width objects". | Done on the FS-13 §2.1 rig against the committed `LAY/grid-color` bytes; driver `tools/oracle-probe/fs03-open-2-3-4-5.ps1`, record the unpublished oracle-probe record FS-03-open-2-3-4-5 §3. **Colour: sRGB (0,0,0)** — all twenty-four paints (twelve strokes, twelve fills) carry `0 G`/`0 g`, against a same-run swatch control that reads sRGB (128,128,128) back as `0.502 g` and (217,217,217) as `0.851 g`, so the instrument resolves greys and the gridlines have none. The provisional grey is Excel's *on-screen* gridline colour, which is not what §7 is about. **Width: unchanged at 0.75 pt**, because the reading confirms the rule rather than the number — the sliver under each stroke is 0.12 pt in *both* axes, exactly one pixel at the export printer's 600 dpi, so "(1 px)" is the normative half of §7's sentence and the points are derived from it. **What the run found that §7 does not model, carried forward rather than folded in:** Excel redraws the four outer edges of the printed block at 8 device pixels (0.96 pt on that export), just outside the thin gridline on the same edge. |
| ~~OPEN-6~~ **RESOLVED** (RE-1939) | `alignWithMargins=0` true semantics | Measured 2026-12-30 (Excel 16.0.20625, `tools/oracle-probe/fs03-headers.py`): 0.75 in from both edges of the paper, whatever the margins, the width and the scale. §11.4. |
| ~~OPEN-7~~ **RESOLVED** (RE-1890) | Hard LF when `wrapText=0` — does Excel break the line? | No: it ends no line, and the row is one line high (the unpublished oracle-probe record FS-03-printed-grid). §8.5 says so now. |
| ~~OPEN-8~~ **RESOLVED** (RE-1944) | `fill` alignment: whole copies only, or clipped partial final copy? Behaviour when one copy doesn't fit. | Whole copies, and one in any case, which the end of the run cuts (measured 2026-12-31 in eight strings, 14 widths, four fonts and three scales, all as in Excel). §8.2 |
| ~~OPEN-9~~ | ~~Border precedence: §9.1's rank order and Excel's equal-rank tie-break.~~ **Resolved 2026-12-30** (Excel 16.0.20625, `tools/oracle-probe/fs03-borders.py`): two places of the order were wrong — `slantDashDot` ranks below `mediumDashed` and `mediumDashDot`, and `dotted` above `dashDot` and `dashDotDot` — and a tie goes to the darker colour and not to the upper or the left cell. §9.1. | Done. |
| ~~OPEN-10~~ | ~~Exact dash patterns for the dashed styles, and `slantDashDot`'s slant.~~ **Resolved 2026-12-30** (Excel 16.0.20625, `tools/oracle-probe/fs03-borders.py`): §9.2 states every width, dash and gap, how the print scale changes them, and where a dash begins. `hair` is a solid black line of one printer pixel, and `slantDashDot` is drawn with its slant, so nothing in the section is an approximation any more. | Done. |
| ~~OPEN-11~~ **RESOLVED** (RE-1944) | Rotated text interactions: soft wrap suppressed? overhang/clipping at cell bounds? | Excel divides it by the height of its row, and only its row, the page and a merged range cut it (measured 2026-12-31). §8.6 steps 1 to 5 |
| OPEN-12 | Keep fillPath flattening for rotated runs vs propose `rotate` op in IR 1.1 (with FS-08) | Measure corpus PDF size + extractability impact of outline flattening; joint decision with FS-08 before M4. **Flattening is what is implemented** (§8.6 step 5), and the size half of the discovery task now has its first measurement: emitting `LAY/rotation-45`'s five angled cells as outlines took its canonical IR from **8 401 to 252 913 bytes** and `LAY/rotation-wrap`'s single angled cell took its own from **17 466 to 307 220** — 239 path segments for one seven-letter word at 11 pt, 1 375 for one long line. The extractability half needs no measurement: an outline carries no text, so a turned cell is absent from the PDF text layer by construction, which is what **W3017** tells the reader. Neither number closes the row — the decision is FS-08's too and is due before M4 — but a `rotate` op would trade a two-order-of-magnitude IR growth on rotated cells for one FS-08 §3.1 op, and that is the trade to weigh. **Nothing here anticipates it:** no IR op was added, `Rendlio.Ir` is untouched, and the nine-op set stays frozen. |
| ~~OPEN-13~~ **RESOLVED** (RE-1957) | Default header/footer font family & size when the string sets none | Measured 2026-12-31 (Excel 16.0.20625, `tools/oracle-probe/fs01-themes.py`): the first font of the workbook, with its marks and its color; where the first text of a footer is black instead, `tools/oracle-probe/fs03-footer-color.py` (RE-1965). §11.4. |
| ~~OPEN-14~~ **RESOLVED** (RE-1939) | `&K` theme-color syntax exact grammar | Measured 2026-12-30 (Excel 16.0.20625, `tools/oracle-probe/fs03-headers.py`): `&KttSnnn`, and what is read from everything else. §11.1 rule 6. |
| OPEN-15 | centerContinuous run membership: must run cells be value-empty? do style-only cells qualify? does it extend left? | Fixture LAY/center-continuous variants; observe Excel print |
| OPEN-16 | §5.1's override is stated for `@paperWidth`/`@paperHeight` **both present**, and the section gives no rule for a pair that is half-stated, or whose value is not a readable `ST_PositiveUniversalMeasure` (unknown suffix, no suffix, a sign or exponent, or a magnitude of zero). Implemented: such a pair reads as **not stated**, so `@paperSize` governs and its own unknown-code rule (Letter + `W3001`) still decides the outcome. No new warning code, because the sheet is then in exactly the state §5.1's "unknown code without explicit dimensions" branch already describes. | Author one workbook per shape (`210xx`, `210`, `-5mm`, `1e2mm`, `0mm`, a width with no height) directly in the XML; open each in Excel and print to PDF; measure the page box against Letter and against the stated `@paperSize`. If Excel refuses a shape outright, the row closes as "out of contract, the code governs" and the fixture declares the refusal per `spec/fixtures/README.md` §1. |
| OPEN-17 | An enumerated print attribute carrying a value outside its declared set — `pageSetup/@orientation` (§5.2), `@errors` (§5.5), `@pageOrder` (§6.4). FS-01 §4.10 carries all three as raw strings precisely because "FS-03 §5.2 owns the value set … and therefore what a value outside the set means", and this document states no rule. Implemented: the schema's own default for each — `portrait`, `displayed`, `downThenOver` — with no report entry, because the value names no behaviour to approximate and the W3xxx table has no code for it (adding one would be an FS change, not an implementation choice). | Author each attribute with an out-of-set value; observe whether Excel opens the file, and if it does, which member it prints as. Then either state the defaults in §5.2/§5.5/§6.4, or add a code to the table if the silence turns out to hide a real deviation. |
| OPEN-18 | §5.4's Normal preset is keyed on the **element** ("if the element is absent"), and the section states nothing for a `pageMargins` that is present with only some of its six attributes. Implemented: the preset is applied **per attribute**, so a `pageMargins` stating only `@left` takes the preset for the other five. | Not a probe: the shape is out of contract in both directions — each of the six attributes is individually required, measured in the unpublished oracle-probe record FS-01-merged-overlap-and-print-settings-refusals §3, and Excel refuses such a file. So the discovery is a wording change agreed with the FS-03 owner: state the per-attribute reading in §5.4, or state the whole-element fallback instead. |
| ~~OPEN-19~~ **RESOLVED** (RE-1950) | The feature status a `pageSetup/@blackAndWhite`/`@draft` occurrence carries. | `rendered`, since both are followed (§5.5, measured 2026-12-31). What still prints otherwise has an entry of its own, as the patterns of a chart's series in FS-05 §7.2 have, but for the texts of headers and footers that §5.5 names. |
| ~~OPEN-20~~ **RESOLVED** (RE-1890) | Does a gradient-filled cell with no value extend the used range? | Yes: a gradient alone in `D4` prints four columns and four rows (the unpublished oracle-probe record FS-03-range-start). §4.2(b). |
| ~~OPEN-21~~ **RESOLVED** (RE-1908) | A stored `_xlnm.Print_Area` whose rectangle is on another sheet than the one `@localSheetId` names. | It is no print area, and neither is a name that has one such rectangle among others: Excel prints the automatic range (measured 2026-12-30, Excel 16.0.20625, the unpublished oracle-probe record FS-03-pages). §4.1 says so now. Before, the qualifier was ignored and the rectangle applied to the sheet. |
| ~~OPEN-22~~ **RESOLVED** (RE-1890) | Does a cached empty string extend the used range? | Yes: the empty result of a formula in `D4`, and an inline text without characters, print four columns and four rows, and the text of a cell before one stops at it (the unpublished oracle-probe record FS-03-range-start). §4.2(a) and §8.8. |
| ~~OPEN-23~~ | ~~Over which cells does conditional formatting make a cell significant?~~ **Resolved 2026-12-29** (Excel 16.0.20625, `tools/oracle-probe/fs04-cf-paint-author.py`): over none. What a rule paints never extends the block, so §4.2 does not ask FS-04 about a rule at all. | Done. |
| OPEN-24 | §6.2 reads a break's position off `brk/@id` and states no rule for a `brk` that carries no `@id` — the attribute is schema-required, so the element is out of contract. Implemented: an element that states no position is not a break and is dropped, with no report entry, because the W3xxx table has no code for it and adding one is an FS change rather than an implementation choice (OPEN-17's disposition). `ManualBreaks.After` is the one arm a ruling moves. | Author a workbook whose `rowBreaks` holds one `brk` with `@man="1"` and no `@id`; open it in Excel and print to PDF; read whether Excel repairs the file, drops the break, or places it somewhere. A placement moves `ManualBreaks.After`; a repair closes the row as "out of contract, dropped". |
| OPEN-25 | §6.3 step 1 runs over hidden columns and rows, "which simply add 0", so a strip or band can consist of zero-extent entries alone: the hidden columns after an oversized column at the area's right edge (step 4 gives the oversized column its own strip and step 3 opens the next at the first hidden one), or a print area that covers hidden columns only. Read verbatim the algorithm emits that strip and §6.4 emits a blank page for it. Implemented: verbatim — the page is emitted, with no report entry, since no code describes it. | Author two workbooks — a print area over hidden columns only, and an 800-pt column followed by two hidden columns at the area's right edge — print each from Excel and count the pages. If Excel prints no page for a zero-extent strip, step 3 gains a clause and `PaginationAxis` skips such a strip; if it does print one, the row closes as verbatim. |
| OPEN-26 | **Where an axis repeats titles a larger scale can cut fewer pages.** A strip that starts inside the titles pays nothing for them and one behind them pays all, so moving where the strips start can save one: with titles wider than the budget, and with an area that starts before its titles. `PaginationAxisTests` holds a case of each. Excel's way to a scale (§5.3) does not rest on it. The lower bound of the page limit (FS-12 §5) does: `FitScale.PageFloor` takes the pages at 10 % for the smallest number only where the count is known to rise with the scale, and asks all 91 scales elsewhere. | Not a question about Excel. |
| ~~OPEN-27~~ **RESOLVED** (RE-1908) | Where a centered block begins that is wider or higher than the page. | Before the margin: it is centered as any other (§6.5; measured 2026-12-30, Excel 16.0.20625, the unpublished oracle-probe record FS-03-pages). Before, it was anchored at the margin. |
| OPEN-28 | §5.4 states the printable body as `[left, pageW − right]` and `[top, pageH − bottom]` and states nothing for margins whose sum exceeds the page — `xsd:double` admits them and no reader rejects them — which makes the body a negative rectangle and every §6.3 budget negative. Implemented: both printable extents are floored at zero, so the body clip is empty, every column and row **of non-zero extent** is §6.3 step 4's own strip or band and raises W3003/W3004 once; no code of its own (OPEN-17's disposition). The qualifier is not a second decision — step 4's test is `extent > avail + EPS`, and a hidden column or a `zeroHeight` row has extent 0, which is not greater than 0.005 however small the budget — so consecutive zero-extent entries share a strip and are not warned about. A print area over hidden columns only is therefore **one** blank page here and not one per column, which is the same answer OPEN-25 reaches from the other side. | Author a workbook with `pageMargins left="5" right="5"` (inches) on A4 portrait; open it in Excel and print to PDF; read whether Excel refuses the margins, clamps them, or prints one empty page per cell. A clamp moves `PageGeometry.PrintableWidthPt` and its height twin to the same clamp; a refusal closes the row as out of contract. |
| ~~OPEN-29~~ | ~~Whose borders a merged range has, and how often its diagonal is drawn.~~ **Resolved 2026-12-30** (Excel 16.0.20625, `tools/oracle-probe/fs03-borders.py`): every cell on the edge gives its own side, and the diagonal is the anchor's, once, across the union. The reading that stood here, the anchor's four sides for the whole range, lost the right side and the bottom of every box that Excel wrote. §8.9. | Done. |
| ~~OPEN-30~~ **RESOLVED** (RE-1940) | Which layers of §12 paint the title rows and columns a page repeats (§6.1). Until 2026-12-30 it was the text, and with §9.3 the borders; a fill or a gridline did not repeat, so white words on a dark heading were white on white from page 2 on. | All of them. Excel repeats the band whole: fills, the fills and the data bars of rules, borders, gridlines, turned headings, and a text that runs on from a repeated column into the page (measured 2026-12-30, Excel 16.0.20625, `tools/oracle-probe/fs03-borders.py`, sheets `Titles`, `EndTitleRow`, `EndTitleColumn`, `Band`, `BandBar`, `GridColumn`, `GridRow`; `LAY/page-windows` holds them). §7, §9.3 and §12 say how the band and the page's own cells meet. |
| ~~OPEN-31~~ | ~~On which axis the two lines of a `double` diagonal are apart.~~ **Resolved 2026-12-30** (Excel 16.0.20625, `tools/oracle-probe/fs03-borders.py`, sheet `Diagonal`, on a wide cell and on a tall one): across the line. Excel draws a thick line and a white thin one on it. §9.3 step 5. | Done. |
| OPEN-32 | **§7's zero-extent clause reads two ways, and one of them puts a gap in the grid.** §7 closes its suppression bullet with "edges adjacent to hidden rows/cols with zero extent don't exist". Read as *an edge adjacent to a hidden entry does not exist*, a hidden row between two visible ones deletes both of the coincident edges at its y and no gridline is drawn where the two visible rows meet — while §9.3 step 2 draws a border there, once. Nor does §7 say whether a zero-extent neighbour's fill suppresses under rule (b): a hidden *and* filled column would, on the literal reading of "either adjacent cell has an effective fill", delete both boundaries beside it and leave no gridline where the two visible columns meet. Implemented: **an edge exists iff its own entry has extent** — a horizontal edge needs its column's width, a vertical edge its row's height — and **a suppressor has to paint ink**, so a cell with zero width or zero height suppresses nothing, while a filled cell on another page suppresses like one on this page (measured, §7). Both coincident edges are then drawn. No report entry: the section states the behaviour and the W3xxx table has no code for it, which is **OPEN-17**'s disposition. `GridlinePage.Horizontal`, `GridlinePage.Vertical` and `GridlinePage.PaintsFill` are the three expressions a ruling moves. | Author a workbook with `printOptions gridLines="1"` and a small block in which one interior row and one interior column are hidden, the hidden pair carrying a fill and the rest of the block carrying none; print from Excel and read at high zoom whether a gridline is drawn where the two visible rows meet and where the two visible columns meet. Repeat with the hidden pair unfilled, which separates the two halves of the row: a gap in the *unfilled* case is the "adjacent" reading of the clause, and a gap only in the *filled* case is rule (b) reaching a cell that paints nothing. Measured so far for one place (2026-12-31, Excel 16.0.20625): where the repeated titles meet the page and the last title or the page's first row is hidden, Excel asks the next row that shows and not the hidden one, so ours can have a line too many there when the rows round the hidden one are filled. `LAY/gridlines-print`'s `Hidden` sheet is the shipped reading in both directions and its golden fails if either moves. |
| ~~OPEN-33~~ | ~~§7 states no rule for a merged range.~~ (i) Its interior edges have no gridline: §8.9 says so. (ii) ~~Does a member whose own format states no fill count as filled under rule (b)?~~ **Resolved 2026-12-30** (Excel 16.0.20625, `tools/oracle-probe/fs03-borders.py`, sheet `Grid`): the anchor answers for every member. A range whose anchor alone is filled has no gridline on any side, exactly like one whose members are all filled. | Done. |
| OPEN-34 | **§7 states no coalescing and its sibling states one, so layer 2 is one `line` op per edge.** §9.3 step 3 coalesces "collinear consecutive edges with identical style+color into single `line` ops" and FS-08 §5 repeats the note on layer 5 alone ("borders (deduplicated shared edges, FS-03)"); §7 says gridlines are "drawn as `line` ops on every interior and boundary cell edge" and neither document says it anywhere for layer 2. Implemented as written — one op per surviving edge — which also makes a golden of this layer a direct reading of §7's suppression rules rather than of a run-length encoding of them. The consequence is stated rather than left to be discovered: an A4 page of default columns and rows carries about a thousand gridline ops where a coalesced layer would carry twenty-one. Not a fidelity question — every gridline is the same opaque solid stroke at the same width, so the two readings paint the same page and no report entry arises (OPEN-17's disposition) — but it is the IR every emitter downstream of FS-08 has to carry. | Not an Excel question. It is a wording decision for the FS-03 owner, taken with FS-08's: either state in §7 that layer 2 coalesces as §9.3 step 3 does and add the note to FS-08 §5's layer 2, or state that it does not and record the op-count consequence beside it. `GridlinePage`'s two callbacks are the one place a ruling moves, and `LAY/gridlines-print`'s golden is what re-records. |
| OPEN-35 | §11.2 states `&T` as "current time — deterministic: 00:00:00" and states no pattern for the time a non-deterministic run injects through FS-10's `--reference-date`; and neither `&D` nor `&T` says what to print for a reference date the workbook's date system has no serial for — before its epoch, where FS-01 §4.4's inverse returns nothing (1899 under 1900, 1903 under 1904). Implemented: both modes format `&T` through FS-02's `hh:mm:ss`, the one code that spells the deterministic pin exactly, so the two modes cannot disagree about the pattern; `&D` is FS-02's built-in 14 as §11.2 states, fed the calendar date alone because FS-02 §10.2 step 2 rounds a date-only serial to the nearer day; a date or time with no serial expands to nothing, with no report entry (OPEN-17's disposition — the table has no code for it, and the value is one the host injected). `HeaderFooterFields.TimeFormatCode` and its `Render` are the arms a ruling moves. | Author a workbook with `&D &T` in a footer; print it from desktop Excel on a rig whose regional short time is `h:mm tt`, and again where it is `HH:mm:ss`, and read which pattern the footer took — the machine's short time, a fixed one, with or without seconds. Then decide whether FS-03 pins one pattern (the reading shipped here) or declares `&T` machine-composed the way FS-02 §16.3 declares its id 21, which would owe a W3xxx row of its own. The out-of-epoch date needs no rig: it is out of contract for every workbook Excel writes, and the FS-03 owner states the fallback. |
| ~~OPEN-36~~ **RESOLVED** (RE-1939) | Where the baseline sits in a header's line, how high a line of several sizes is, and one without a text | Measured 2026-12-30 (Excel 16.0.20625, `tools/oracle-probe/fs03-headers.py`, 14 fonts and sizes, and six families at nine sizes): §11.4's vertical rule. The ascent of a font with height tables of its own (Arial, Times New Roman and their like) is taken from its measured line and is up to two printer pixels off, up to four in Arial Narrow, and up to eleven in the bold styles whose line was not measured; there the line after it is up to fifteen off. |
| OPEN-37 | §11.1 names the section as the unit the tokenizer fills ("switch the current section … later repeats append") and states nothing about the run state across a section switch; and its grammar has edges the nine rules do not word: an `&"…"` with no comma, with no closing quote, or with an empty family; and a trailing lone `&`. Implemented: run state is per section — a section's stream is the concatenation of its pieces and starts from the default; no comma is a family with rule 3's unknown (Regular) style; no closing quote is rule 8 with `x = "`; an empty family is the default family; a trailing `&` is dropped. (`&U` and `&E` one after the other are measured, §11.4.) No report entry for any of them (OPEN-17's disposition); `HeaderFooterTokenizer` and `HeaderFooterComposer.RunState` are the arms. | Author one header per edge by hand (`&L&BLeft&CCenter`, `&"Arial"x`, `&"Arial,Bold`, `&",Bold"x`, `x&`), open the workbook in desktop Excel, and read the header dialog and the print preview for each: whether Center is bold, which face `x` takes, whether the file is repaired on open. Each reading either confirms an arm or moves it, and the FS-03 owner words the rule. |
| ~~OPEN-38~~ **RESOLVED** (RE-1484) | Whose line height and whose ascent a line has that holds runs of several sizes. | Each line is as high as its highest run and as deep as its deepest; the cell's own font has no part where every run states one (measured 2026-12-30, build `16.0.20625`, the unpublished oracle-probe record FS-03-cell-text). §8.3 says so now, and §3.2 for the height of the row. |
| ~~OPEN-39~~ **RESOLVED** (RE-1890) | Whether an indent counts when a number is asked whether it fits its column: FS-02 §17 rule 2 took it off, §8.1 did not. | It counts (measured in six fonts, the unpublished oracle-probe record FS-03-printed-grid). The hashes that take the number's place do not know it. §8.1 says so now. |
| ~~OPEN-40~~ **RESOLVED** (RE-1890, RE-1937) | Does Excel start a line at the other characters where UAX #14 requires a break, and do the spaces a line ends in weigh anything? | No, twice. A wrapped cell with `before` + U+2028 + `after` stays on one line where there is room, and so it does with U+2029, U+0085, a lone CR, U+000B and U+000C (Excel 16.0.20625, 31 December 2026). The spaces a line ends in weigh nothing. §8.5 says both. |
| OPEN-41 | ~~**How step 2 fills a display that a skip or a fill divides into several stretches of text.**~~ **Resolved** (2026-12-31, RE-1966): in a cell that wraps Excel has such a display as one text, with a blank in the place of every skip, and its lines end at those blanks. §8.5 states the rule, and §8.1 where else it holds: turned, stacked, justified and repeated (measured 2027-01-01). | Done, on 19 codes and texts in up to twelve column widths each. `FilledCellTests.In_a_cell_that_wraps_a_line_ends_at_a_skip_as_at_a_blank` holds it. |
| ~~OPEN-42~~ **RESOLVED** (RE-1890) for a value, **open** for a merged range | Does a hidden column that holds a value stop a text that runs over it? And a merged range that lies only in hidden columns? | A value does not: a text in `A1` with a value in the hidden column `B` prints over `C`, `D` and `E` (the unpublished oracle-probe record FS-03-range-start). §8.8 step 2. A merged range does: with `B:C` hidden and `B4:C4` merged, Excel cuts the text of `A4` at the edge of `A`, and so with a range that holds a value, with one of two rows, and with a text that runs to the left or to both sides (measured 2026-12-31, build `16.0.20625`). Not followed yet: the text is drawn on over the range, and the report does not say so. |
| OPEN-43 | **§8.9 lays a merged range out "once in sheet space" and §6.1 repeats title rows and columns, and on a page that repeats them no single rectangle is both.** A page that repeats titles draws one sheet row twice and puts two non-adjacent sheet rows next to each other in page space (§6.5's content block is titles then body), so a range spanning the seam — rows `t..t+1` where the titles end at `t` — has a sheet-space union that is not the box its drawn members occupy, and the two differ by the extent of every row between the title band and the body slice. §8.9 states neither. Implemented: the rect runs from the first member the page draws to the last, with the members outside that run extrapolated over the grid — which **is** the sheet-space union for every range that does not span the seam, and for one that does is the rectangle covering exactly the members this page holds. `PageAxis.TryProject` is the one expression a ruling moves. **It moves four report cadences with it** — the four of the six that paragraph words that way whose input is the *box*, §8.8's other two being keyed on the page segment instead — which is §8's opening paragraph: for a range spanning a title-**column** seam the same anchor cell is measured against a different `wIn` on each page, so every record whose trigger or status reads that width is owed by the drawings that **take** it and not by the one that drew the cell first. §8.7 step 4 searches against `wIn − indent`, so the cell can fit on one page and reach `OPEN-4`'s floor on another; §8.5 step 2 fills to the same width and step 4 measures its drawn lines against it, so `F-LAY-wrap`'s forced spill and §8.5's dictionary break can arise on one page and not the other. Those three are worded over their own arm for the same reason as §8.1's and a fourth reason besides: each has a **`rendered`** or absent complement on the wider page, so answering them from the cell's first drawing would replace an inflated count with **no row at all** for a page that drew the deviation — the one direction FS-00 §3 R2 does not admit. The mirror of the §8.1 ordering is not a silence — a page whose `wIn` fits the number records nothing, and the rescue a later, narrower page earns is still the one record. What the split costs instead is that one cell can carry both statuses of one id across the seam, which §8's opening paragraph states. A ruling that gives the range one rect per sheet removes the silence, the split and that cost together. | Author a workbook whose `_xlnm.Print_Titles` repeats row 1, with a merged range over `A1:A2` and enough rows below to force a second page; print it from Excel and read what the second page draws at the top of its title band — the whole range's height, the title row's alone, or nothing. Repeat with the range at `A1:B1` and a title *column*, which is the same question transposed. |
| OPEN-44 | **What §8.5 and §8.2 do to stacked text.** Measured 2026-12-31 and in §8.6: `wrapText` divides it into columns, `justify` and `distributed` spread these over the cell and the letters over its height, each run keeps its format, an indent moves it up or down, the cell cuts it. Measured 2027-01-01: how a number is shortened (§8.1), and `centerContinuous`, which is as in Excel for one word that fits its row and reported for the rest. `fill` reduces to its edge, one column in the cell itself, as in Excel (fixture `turned-cells`). | Author stacked text that wraps under `centerContinuous`, over two to five empty neighbours, and print it |
| ~~OPEN-45~~ **RESOLVED** (RE-1944) | What does an underline or a strikethrough do to an angled run? | It turns with it, as it was done here (measured 2026-12-31). An accounting underline is as long as the text. §8.6 |
| ~~OPEN-46~~ **RESOLVED** (RE-1890) | Does an overflowing text cell widen the automatic print range, and how far? | To the last column the text touches, measured 2026-12-29 over left, right and centred, turned, wrapped, filled, merged and hidden neighbours (the unpublished oracle-probe record FS-03-range-start). §4.2(f). |
| ~~OPEN-47~~ **RESOLVED** (RE-1961) | Where a shorter line sits inside a turned block of several lines: §8.6 step 3 anchored the box and said nothing about it. | By §8.2's edge at a slant, as it was done, and by the vertical alignment at exactly ±90° (measured on 2026-12-31 with two lines at fourteen angles under eight alignments). §8.6 step 3 says so now. |
| ~~OPEN-48~~ **RESOLVED** (RE-1890) | **What a whole-column or whole-row print area prints on the axis it leaves open.** The first reading (RE-1146) met that axis with FS-01 §3's used range, from one file: the Vertex42 *Milestone and task project timeline* template declares `Timeline!$A:$H` over cells in rows 4–49 and paginated here to **29,960 pages**, where Excel's own export is **3**. | Measured 2026-12-29 (the unpublished oracle-probe record FS-03-range-start), on both axes: the area begins at row 1 (column `A`), ends at the last cell that counts in its own columns (rows), keeps every column (row) it names, and prints nothing when nothing stands in them. The rule is in §4.1; `PrintRegions.BandEnds` applies it. |
| OPEN-49 | **What else reaches past a frame's anchor, and is not followed.** §4.2(e) counts a frame by its anchor's rectangle, turned with it. Excel counts what it draws (2026-12-30, Excel 16.0 build 20625, `tools/oracle-probe/fs19-shapes.py`, sheets "Group with less in it", "Group with more in it" and "11 pt in 4" to "48 pt in 200"). (a) **A text counts by its letters**, half a line of its own font further on every side: a body that overflows its shape, or stands at its very edge, makes Excel print one or more rows or columns more. Measured under a shape's lower edge at 11, 24 and 48 pt: 5–7, 13–15 and 26–28 pt below the letters. (b) **A group counts by its members**, not by its own box: a group whose one member covers 70 % of its child space ends where the member does. In a file Excel wrote the two are the same box. (c) **A frame counts by its ink** (2026-12-31, the same build, `tools/oracle-probe/fs19-looks.py`, book "reach": one frame a point over or under the end of a row). A line reaches half its width past the box and a picture's line its whole width; a shadow its distance and its whole `@blurRad`, a glow its whole `@rad`, a reflection the height of what it mirrors however soon it fades; a glow and the shadow it throws add up. A soft edge takes nothing back, an outline smaller than its box counts by the outline, and a shape that prints nothing by its box. | **None of the three is followed.** §4.2 runs before any text is laid out. What is cut that way is reported: **W4214** names its frame (FS-19 §10.1). A group whose members do not fill it is counted by its box, and no code says so. | (a) needs the shaper where §4.2 runs, or the extent corrected after layer 7 is laid out. (b) is FS-19 §9.1's mapping, asked without a page. (c) needs the outline and the effects, which FS-19's painter knows without a page. |
| OPEN-50 | ~~**`xdr:cNvPr/@hidden` on a drawing frame, which §14 does not mention and §4.2(e) does not exclude.** Whether a hidden frame's anchor rectangle still extends the *printed* extent.~~ **Resolved 2026-11-28 (RE-1241), and the implemented arm was right: a hidden frame extends nothing, and is not drawn either.** The row stays because its value was that the negative is a claim about a real frame rather than an omission: `DrawingAnchorBounds` keeps its `frame.Hidden` guard, §4.2(e) now states the rule instead of recording the silence, and nothing is reported for the flag on the same reasoning as before — an undrawn frame's honest flag is the drawing front's (FS-01 §2.1). §14.1 adds the half the original question did not ask: a hidden frame paints nothing on a page that does print. **`xdr:clientData/@fPrintsWithSheet="0"` is the same** (RE-1913, 31 December 2026, Excel 16.0.20625): a picture, a shape, a group, a chart and an embedded object that are set not to print make no page beside the cells or below them, and a sheet that holds nothing else is not printed at all. | Done on the FS-13 §2.1 rig, exactly as the task asked. Desktop Excel authored two identical 120 × 60 pt pictures anchored at `Top = 900` — past the first page's body height on Letter with default margins, so the comparison can decide rather than giving both arms one page — one with `cNvPr/@hidden="1"` and one without, and printed each: **two pages visible, one page hidden**. Record: the unpublished oracle-probe record FS-03-pictures §7.1. Task as issued: Author one workbook with two identical pictures anchored below the last cell, one with `cNvPr/@hidden="1"` and one without, and print each from Excel. Read the page count of each: if the hidden one paginates like the visible one, the implemented arm inverts and `DrawingAnchorBounds` drops its `frame.Hidden` guard; if it paginates like a sheet with no picture, this row closes as measured and the sentence goes into §4.2(e). Pinned meanwhile by `DrawingExtentFixtureTests.A_hidden_frame_is_read_and_extends_nothing`, which states the rectangle the frame *would* have contributed so the negative is a claim about a real frame. |
| ~~OPEN-51~~ **RESOLVED** (RE-1163) | **§14's `colX`/`rowY` are "the cumulative grid-metric offsets of this module (§2/§3)" and §14's second bullet adds "including auto-grown rows" — but §4.2(e), §14's only consumer until layer 7, runs before §4 has chosen a range and therefore before §3.2 has measured one.** The two sections are consistent only if §14 is read twice: once against §3.1's base heights, to decide a range, and once against the grown ones, to paint. | **Resolved on the first of the two dispositions this row listed — the two readings, both stated — now that the drawing renderer has landed and made it answerable.** §14 carries both sentences: §4.2(e)'s anchor → *cell* mapping at §3.1's base heights, the fourth bullet's anchor → *page* mapping at the paginated grid's grown ones. Not an Excel question and no probe answers it; what settles it is that the second disposition's premise turned out to cost more than it buys. Running §3.2 over FS-01 §3's used range before §4 would buy one set of metrics and pay a second full auto-height pass over every sheet with a drawing — and it would still not be one reading, because §3.2's measurement depends on §2's column widths, which §4 has not chosen a range for either. **What makes the two readings safe to hold at once is a property of §3.2 rather than a convention adopted here:** a row's grown height is a fact about the *sheet* — the candidate set is "for each visible cell in the row", with no area qualifier, and `RowAutoHeight` memoises it per row across a sheet's print areas precisely so that a sheet whose `_xlnm.Print_Area` names two ranges over one row does not print that `row` element at two heights. So the page mapping's metrics are §3.1's with the grown rows substituted, they agree with every area's grid exactly, and the divergence the row worried about is confined to what it always was: a `oneCellAnchor` or an `absoluteAnchor` over rows §3.2 grew covers *fewer* cells in §4.2(e) than the painted frame spans. The corpus measurement the task offered (how often the two differ) is not needed to choose — both readings are implemented and neither is an approximation of the other — and is not taken. Pinned by executable assertion in `DrawingLayerMetricsTests`, over a sheet with one grown row and a frame anchored below it. |
| OPEN-52 | **§14's clamp and §4.2(e)'s coverage agree on every sheet whose grid has extent, and on one whose axis has run out of it they meet an ordinary frame at the sheet origin.** §14 clamps a frame hanging past the grid to it; a hidden column or row has no place for a frame to stand in, so it is covered by nothing at all. A single `<col min="1" max="16384" hidden="1"/>` — what Excel writes when every column is hidden — makes the sheet 0 pt wide, and `sheetFormatPr/@zeroHeight` with two stated rows makes it about 30 pt tall, so a picture in the top-left corner is past the end of that axis **at the origin** and a clamp to the last addressable index reports it as covering `XFD`, or row 1 048 576, where it is not. Neither section states which of the two rules wins. Implemented: **the clamps name the outermost column that has width and row that has height** — `XFD`/1 048 576 wherever the grid reaches its own far edge, so no ordinary sheet moves — **and an axis with no extent at all is covered by nothing**. No report entry: under this reading the rectangle is faithful rather than approximated, §16's table has no code for it, and adding one would be an FS change rather than an implementation choice — **OPEN-17**'s disposition. Two consequences are worth recording, because they are what makes the choice more than arithmetic. The clamped answer was a **shipped** number: `F-LAY-used-range`'s location, which FS-09's report carries, named `A1:C1048576` for a 100 pt square in the corner of a two-row sheet. And it was one a four-byte attribute could buy: the grid is then built over 1 048 576 rows, which neither FS-12 budget in force refuses — `MaxUsedRangeCells` is charged in `Rendlio.Ooxml` against the *parsed* used range, a stage before this rectangle exists, and 3 × 1 048 576 grid entries are inside `MaxGridEntries`' 10 000 000 — and which measured 1 508 ms against 0 ms for the same sheet with its one frame removed. | Author two workbooks in Excel and print each: (i) a small block with every column hidden and one picture anchored at the top-left corner, and (ii) a sheet with `zeroHeight="1"`, two rows of content and a picture taller than both. Read the printed extent and the page count of each, and whether the picture prints at all. If Excel paginates the rows or columns the picture visually spans, the implemented arm inverts and both clamps move back to the addressable edge; if it prints the content rows only, this row closes as measured and the sentence goes into §4.2(e). `SheetAxisMetrics.ColumnAt` and `RowAt` hold the clamps and `AnchorGeometry.Cells` the no-extent arm; `AnchorGeometryCollapsedAxisTests` pins both, and pins separately the thing no reading makes true — that a frame at the sheet origin *begins* at the last addressable index. **Half measured 2026-11-28 (RE-1241):** the rig was asked arm (i) — a small block with every column hidden and a 100 pt picture at the top-left corner — and Excel printed **no page at all** (`PageSetup.Pages.Count` = 0, and the exported PDF carries no page for the sheet). So "an axis with no extent at all is covered by nothing" holds, and such a sheet is one §4.2 skips outright (W3021) rather than one with a narrower extent; §4.2(e) now says so. **What stays open is the clamp half** — which column and row a frame hanging past a grid that still *has* extent is clamped to — because a sheet that prints no page cannot exhibit a clamp. Arm (ii) was authored too and is not a second reading of the same thing: a `zeroHeight` sheet with two visible rows prints one page and its picture prints at the height its anchor spans over those rows, which is §14's "hidden rows/cols contribute 0" and is confirmation rather than news. Record: the unpublished oracle-probe record FS-03-pictures §7.2. |
| OPEN-53 | **RESOLVED (30 and 31 December 2026, RE-1913 and RE-1954): the shape of a form control is the one whose `cNvPr/@id` is the `@shapeId` of a `control` in the sheet's `controls`.** Read off 384 workbooks that Excel 16.0.20625 saved in both forms of the format: in every strict sheet each `control/@shapeId`, and each `oleObject/@shapeId`, has a shape with that id in the sheet's drawing part. The other two marks are not reliable: the `a14:compatExt` under the `cNvPr` is often missing in a strict workbook, and on a copied sheet it names the shape of the first one; and an id from 1025 up stands on ordinary shapes too. The common form keeps the same shape, hidden, inside an `mc:Choice` for `a14` beside an empty `mc:Fallback` (FS-01 §2.3). **Implemented:** the shape is the stand-in of the control, which is drawn in its place (`SheetObjects`, FS-01 §4.15, §14.4). A control on a **chart sheet** is not read, and Excel prints none there either (a check box, a label and a drop-down, 31 December 2026). | Closed. `StrictFormTests` holds the rule and `DrawingFlaggingFixtureTests` the one occurrence of `LAY/form-control-flagged`. |
| OPEN-54 | ~~**`a:lum`'s `@bright` and `@contrast` map to a transfer function this module states at one attribute pair only.**~~ **Resolved** (2026-12-29, RE-1857): §14.1's table states the rule for every pair. | Done — `tools/oracle-probe/fs03-grouped-pictures.ps1 -Verb probe`, workbook `lum`: eleven pairs, 256 steps of each channel, no sample off. |
| OPEN-55 | **`a:duotone` and `a:alphaRepl`: measured, and not drawn.** ~~A group's own `a:xfrm` composing with a member picture's, and a turn beside a flip on one frame~~ are resolved (2026-12-29, RE-1857, and for every angle 2026-12-31, FS-19 §3): flip, then turn, about the box's own centre, the innermost frame first — FS-19 §9.1 states it for every kind of member. | Read on the same day: a duotone gives each component `c1 + (c2 − c1) · grey / 255`, `grey` being `a:grayscl`'s, within one step of every sample; its colours are two DrawingML colours with their transforms, which FS-01 §6.7 resolves and the picture arm does not ask for yet. `a:alphaRepl` was read on an opaque picture, where replacing the alpha and multiplying it are one thing; a raster with an alpha of its own has to be asked. No file of either corpus states one. Until then a picture carrying either ships without it and one `F-IMG-picture` `approximated` naming the element. |
| OPEN-56 | **`a:stretch/a:fillRect` with stated sides, and `a:tile`: measured, and not drawn.** Read 2026-12-29 (RE-1857, build 20625): the blip fills the rectangle the four sides leave of the frame, `@l` and `@r` of its width and `@t` and `@b` of its height, and a negative side reaches past the frame, which cuts it. A tile is the raster at 96 dpi — 64 × 32 px are 48 × 24 pt — times `@sx` and `@sy`, repeated over the frame from the corner or the middle `@algn` names, moved by `@tx` and `@ty`; `@flip` changes nothing. | Nothing to measure for `tl` and `ctr`; the other seven `@algn` were not asked. Neither is drawn because no file of either corpus states one — all 150 pictures of RE-1241's census and all 78 of the public one fill their frame — so a stated `fillRect` or a tile is drawn as the identity and reported `approximated` under §14.1's fallback. |
| ~~OPEN-57~~ **RESOLVED** (RE-1890) | Which numbers print as `####`, and what `General` does before? | §8.1 states both, measured 2026-12-29 (the unpublished oracle-probe record FS-03-printed-grid). They replace a provisional budget and the warning `W3022`, which this module no longer raises. |
| OPEN-58 | **A column whose stated width is above zero and comes to no pixel.** Excel prints no page for a sheet whose one value stands in a column of `width="0.03"` (measured 2026-12-29, RE-1890, the unpublished oracle-probe record FS-03-range-start), so for §4.2 such a column has no extent. This engine reads §2.4 step 2's two tests there, `@hidden` and a width written as `0`, which are facts of the file; how many pixels a small width comes to depends on the grid font, and §4.2 runs before the grid is built. So such a sheet prints one empty page here. The other three arms this row held are measured and closed: `zeroHeight` over rows the file does not state, `width="0"` and `ht="0"` all count as hidden. | Not an Excel question any more. Give `PrintRegions` the sheet's column widths (`SheetColumnWidths` answers for any column) and ask `NextShownColumn` of them instead of `ColumnIsHidden`. |
| OPEN-59 | **How far slanted content reaches** is settled (§8.6 step 5, measured 2026-12-29 and 2026-12-31): over the cells beside it, whatever they hold, to the end of its row and of the page. What is left is the fill of a number format (`*`) in a turned cell higher than 409.5 pt, which only a merged range is: here it ends there, and is reported. | A turned accounting format in merged ranges of 400 to 1,000 pt |
| OPEN-60 | ~~**An inset crop whose edges fall between source pixels: layer 7 drew the exact window, Excel's export a pixel-snapped one.**~~ **Resolved** (2026-12-29, RE-1857): layer 7 draws Excel's window. §14.1 states the rule with the three cells that were missing: a window of exactly one pixel is drawn, a width at an exact half pixel rounds up, and an inset beside an outset on one axis keeps the raster's visible part by the same rounding and ends inside the frame. | Done — `tools/oracle-probe/fs03-grouped-pictures.ps1 -Verb probe`, workbooks `windows` and `ties`, read back column by column; `PictureFramePainterTests.A_crop_keeps_the_columns_Excel_keeps` holds every row. An edge at an exact half pixel is the one cell left, and it is Excel's arithmetic that decides it, not a rule. |
| OPEN-61 | **With which texts Excel goes on on the next page.** With every one that runs on, unstopped, into the last printed column (69 of 69 rows read on the pages behind a text's own, in 53 workbooks), and with a text that runs back to the left. Two public files stand against the first of these: in PUB-0006 and PUB-0007 the footnote in `A48` of the sheet *Hires by Location* ends in column `I`, which holds nothing and is printed for that text alone, and Excel prints the page without the rest of it. This engine prints the rest, one word, and has no entry for it. The `spans` of a row do not tell the two apart: PUB-0312 states them too, and there Excel goes on. With any other in some sheets and not in others: 22 rows go on and 69 do not. A text that ends before a value goes on when its row stands among fourteen, and not when it is alone; one that ends in the middle of the range goes on beside seven others, and not when nothing else is on the page. No rule was found that gives all of them. Implemented: the text always goes on, because in the public files that is right more often than wrong (in PUB-0207 1,660 words more of Excel's, and 293 it does not have), and a text of the second kind is reported, `F-LAY-spill` `approximated`. | The groups `edge-*` and `next-*` of `tools/oracle-probe/fs03-range-start.py`. Look at what Excel measures while it looks for the end of the range: the texts it goes on with may be those it has measured there. |
| OPEN-62 | **A `HYPERLINK` formula whose address takes calculating (§15.1).** Not followed are functions other than `CONCATENATE`, `IF` and `IFERROR`, a number with decimals or a truth value put into the address (Excel writes both in the language it runs in), a condition whose two values look alike, and a formula of more than 1,024 characters. The cell prints and cannot be clicked, `F-PARSE-hyperlinks` `approximated`. Excel calculates all of them: `HYPERLINK("https://shop.example/"&TEXT(C3,"0"),"x")` is a link in its PDF (measured 2026-12-30, `LAY/links`). | None about Excel; ask the formula engine for the first argument when FS-11 evaluates cells. |
| ~~OPEN-63~~ **RESOLVED** (RE-1908) | How far Excel shrinks a sheet that is to fit three or more pages on an axis. | By the steps of §5.3, which are the same for one page and for many, measured 2026-12-30 and 2026-12-31 (the unpublished oracle-probe record FS-03-pages). What is left of the question is OPEN-65. |
| OPEN-64 | **A chartsheet Excel does not open** (§4.3): one without a `drawing`, one with an empty drawing or a drawing without a chart, one with two charts. Excel's page cannot be measured. **Implemented:** without a chart (or with one in a part that cannot be read) the sheet prints no page and is `F-LAY-chartsheet` `unsupported`, located on the sheet; of several charts the first in document order is drawn and every other one is `unsupported`. | Decided unless a producer turns up that writes such a file and says what it means by it |
| OPEN-65 | **How far Excel shrinks a sheet whose titles fill the page, when it is to fit two pages or more** (§5.3). It is another law from the page's own width on: on Letter, 3,893 printer pixels wide, a repeated column of 82.7 characters is still at the scale of §5.3, one of 83 characters is not, and fitted to two pages with eight default columns Excel prints it at 31 %, where §5.3 gives 51 %. Of 23 such sheets, measured 2026-12-31 with Excel 16.0.20625, one is at the scale of §5.3 and 22 are printed smaller. Fitted to one page they follow §5.3 (12 of 12). No law was found that gives all 23. **Implemented:** the scale of §5.3, and `F-LAY-fit` `approximated`. | The groups `fit-titles` and `fit-titles-near` of `tools/oracle-probe/fs03-pages.py` with titles of more sizes. Each answer so far is one guess away from 100 %, so what is wanted is what Excel takes for the free room of a page that its titles fill. |
| OPEN-66 | **The hyphen without room, after a text that needs shaping.** Excel lets it stand over the edge (§8.5 step 2) until it lays out a cell with Arabic, Hebrew, Thai, Devanagari or old Hangul, with a character outside the basic plane (an emoji, a rare Han character), a combining mark, a joiner or a direction mark. From the next cell on the hyphen goes to the next line with its word, in the other workbooks that are opened too, until that Excel is closed. Measured 2026-12-31 (Excel 16.0 build 20625): four texts with hyphens in 28 widths, behind each of 30 other texts, each workbook printed by an Excel just started. All 16 hyphens without room stand over the edge, or none does. Arrows, ticks, a line feed in a cell that does not wrap, a soft hyphen, Vietnamese, Georgian and Armenian letters change nothing, nor does such a text in a page header or in a hidden row. A row without a stored height is measured when the file is opened, so there such a text counts wherever it stands. A Hebrew or an Arabic letter also makes the blanks at the end of a line count, from the next cell on: a justified line ends before the edge, which this engine follows (§8.2); a centred line stands half a blank to the left, and a line of justified or distributed text with no room for the blanks behind its last word gives that word to the next one, which it does not. **Implemented:** the hyphen always stands over the edge, as in an Excel just started and a workbook without such a text. | Follow it inside one workbook, when a real one shows it: 4 of 359 public workbooks hold such a character, and none of these has a hyphen and a cell that wraps |
| OPEN-67 | **How far a text reaches on a sheet that is fitted to pages (§4.2 f).** Excel takes the scale from the columns counted at 100 % and then counts them once more at that scale: of 15 sheets fitted to one page across, 11 print the columns of that second count, and the four whose text runs up to the paper's edge are one to four columns beside it. **Implemented:** counted once, at 100 %; the 15 are 11 to 39 columns off. | The second count needs the scale before the print range is final, and the scale comes from the range. Measured 2026-12-31, build `16.0.20625`: texts of 385 to 415 letters in columns two characters wide. Ask it for ordinary columns, where a text ends a column or two after the last value, before the order of the steps is changed. |
| OPEN-68 | **What §14.2 did not ask of Excel, or asked and found no rule for.** (a) The order of items that are names out of more than one of the lists of days and months: no rule was found that gives Excel's order; here they stand list by list. (b) The order of letters outside the Latin, Greek and Cyrillic ones; only the place of kana, Hebrew, Arabic, Hangul and Chinese characters among each other is known, and within one of them the number of the character decides. (c) The height of a slicer's header in a font that `SlicerGrid` has no reading for: it is worked out from the font's height and depth. (d) How high the rows of a timeline are where its style states another font or another size for a label, or a caption above 28: they are worked out from the lines of the font, and the blocks stood up to 2.6 from Excel's in the fonts that were asked. These are `approximated`, and the entry says which. In no entry are: (e) a part of a timeline style whose font states nothing but an outline, a shadow, `condense` or `extend`, which has nothing from the whole in Excel and all of it here; (f) the thumb in a slicer's scroll bar, of which it is not known which files have it. | Print slicers over such columns and in such fonts, one question to a slicer. |
| OPEN-69 | **A threaded comment at the end of a sheet (§16.1).** Excel prints `Cell:`, then `Comment:` with the name of the writer, the text, and its date and time, then every answer likewise under `Reply:`; the texts of the sheet's other notes then begin as far to the right as those. The file states the time in UTC and Excel prints it in the time zone of the computer, in the date format of its region (measured 2026-12-31, 16.0.20625), and neither is in the file. **Implemented:** not printed, `F-LAY-comments-print` `unsupported` at its cell. | Decide whose time zone a conversion has: the same input has to give the same bytes on every computer |
| OPEN-72 | **The row of a long text at exactly ±90° (§3.2 step 3).** Measured 2027-01-01, build `16.0.20625`: beside the padding of a column in the cell's own font Excel adds `max(2, Floor(width / (4 * MDW)))` display pixels, by the digit of the grid font and not of the cell's. 760 rows, 19 headings of 6 to 75 letters in four fonts, both ways, under the grid fonts Calibri 8, 11 and 16, Verdana 10 and Arial 14: with this rule every row is within half a point of Excel's. With the 2 of today 224 are, and the row of a heading in Calibri 11 is lower than Excel's by 1.3 pt at 24 letters, 2.4 pt at 36 and 6 pt at 75. Numbers and dates follow the same rule (3,360 in 16 fonts from 8 to 36 pt), and one that has room in Excel's row and not in the lower one prints as hashes here, without an entry in the report: `15 September 2019` and `$1,234,567.89` in Calibri 12, `1/1/2019` in Calibri 24. Given Excel's height, §8.1 decides like Excel in all of them but one, and but for `2019` under `General` in fonts whose digits are not all as wide (Georgia, bold Garamond), which Excel prints and the count of characters hashes. **In a cell that wraps** the blanks that the format adds to the end of a text (`_(@_)`, formats 43 and 44) do not make Excel's row higher at ±90°; here it is 2 to 6 pt higher than Excel's. | Nothing is left to ask of Excel. Where the rows move, everything below them does |
