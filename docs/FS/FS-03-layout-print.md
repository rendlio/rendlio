# FS-03 — Layout & Print

**Status:** normative. This module owns page fidelity end-to-end: grid metrics (MDW column maths, row heights), cell content layout, the print model (`pageSetup`, print areas, titles, breaks), pagination, and the per-page IR assembly order (FS-08 §5 delegates ownership of that order here).
**Traceability:** URS §3 M1 engine scope — row/col sizing incl. MDW font metrics; hidden rows/cols; complete print pipeline (print areas, manual+auto page breaks, fit-to-page, margins, headers/footers with field codes, repeat rows/cols, page order) — plus ENG-10..13 (report duty), ENG-33 (determinism). See final Traceability section.

## Purpose

Defines exactly how a resolved workbook model becomes a sequence of fixed-size pages: how columns and rows get their physical sizes, which cells are printed, where page breaks fall, and where every glyph, fill, border, gridline and header lands on the page. A contributor must be able to implement `Rendlio.Layout` from this text alone; every rule is either stated exactly or carried as an OPEN item with a discovery task.

## Scope

| Milestone | In scope in this module |
|---|---|
| M1 | Column width model (MDW), row height model incl. auto-height, hidden rows/cols, outline-collapse effects, print areas & used-range trimming, paper sizes, orientation, scale 10–400, fit-to-width/height, margins, print titles, manual breaks, automatic pagination, page order, centering, printed gridlines, all horizontal/vertical alignments except justify/distributed, indent (provisional constant, OPEN-2), wrap, rotation 1–180 & 255, shrink-to-fit, spill, merged-cell layout, border conflict resolution & painting, headers/footers with field codes incl. differentFirst/differentOddEven, `pageSetup/@errors`, per-page assembly order |
| M1S | Placement/z-order slot for images & charts (geometry in FS-05); chartsheet as a single full page |
| M4 | Row/column headings band (`printOptions/@headings`), justify & distributed alignment (h+v), header/footer pictures (`&G`), `&Z` path field |
| M5 | `blackAndWhite`, `draft` print options; CJK/RTL interactions hardened (shaping itself is FS-06) |
| M6 | Printing cell comments/notes (`pageSetup/@cellComments` ≠ `none`) — feature `F-LAY-comments-print`; until then detected & reported (W3016) |
| OUT | VML print artefacts |
| Ignored by design (no report entry) | Everything with zero print semantics: `sheetView` panes/freeze, selection, zoom, `printerSettings*.bin` parts, `tabColor` — see §10 |

## 1. Position in the pipeline

- **Inputs:** the immutable workbook model (FS-01: styles flattened, colors already sRGB), per-cell display strings + classification (FS-02), CF facets already evaluated to fills/borders/icons/bars (FS-04), text shaping & font metrics services (FS-06 / `Rendlio.Text`), drawing geometry (FS-05, M1S), render options (FS-10).
- **Output:** `DocumentIr` (FS-08) plus per-sheet page maps for the compat report (FS-09 `pages`, `sheets[]`).
- **Units:** points (`double`) everywhere; top-left origin, +y down. All MDW/pixel maths is defined at **96 dpi** and converted with `pt = px * 0.75` at the last step (FS-00 §6).
- **Determinism:** layout is a pure function of (model, options). No clock, no locale, no randomness. All comparisons that could be FP-sensitive use the tolerance `EPS = 0.005 pt` stated where they occur (ENG-33).
- Every deviation decided in this module (clip, substitution, approximation) is written to the `ReportBuilder` at the moment of decision with a feature id + warning code from the tables at the end.

## 2. Column width model

### 2.1 MDW — Maximum Digit Width

The file stores column widths in units of 1/256 of the **Maximum Digit Width (MDW)** of the Normal cell style's font, measured in pixels at 96 dpi.

Algorithm `MeasureMdw(normalFont)`:

1. Resolve the Normal font: `styles.xml` `cellStyles/cellStyle[@builtinId="0"]` → its `xfId` into `cellStyleXfs` → `fontId` → font record (family, size pt, bold, italic). Resolution and font matching are FS-01/FS-06; this module receives the resolved physical font.
2. If `(familyName, sizePt, bold, italic)` is in the built-in calibration table, use the constant. M1 table: `Calibri, 11, regular → 7 px`. (Grown via OPEN-1.)
3. Otherwise shape each of the ten digits U+0030..U+0039 individually with FS-06 (HarfBuzz, default features) at `sizePt`; convert each advance to pixels: `advPx = advPt * 96 / 72`; `MDW = max(1, Ceiling(max(advPx)))` — round **up** to a whole pixel.

Hinting differences between GDI (what Excel measured with) and unhinted HarfBuzz metrics can shift MDW by ±1 px, which shifts every column — hence the calibration table and OPEN-1.

### 2.2 File width → pixels → points

Given `w` = `col/@width` (or `sheetFormatPr/@defaultColWidth`), a `double` in character units (already includes the 5 px padding folded in by the writer):

```
px(w)  = Truncate(((256 * w + Truncate(128 / MDW)) / 256) * MDW)   // whole pixels, truncate toward zero, double math
pt(px) = px * 0.75                                                  // exact, no further rounding
```

Worked example (Calibri 11, MDW 7): stored `width="10.7109375"` (a 10-character column) → `256*w = 2742`; `Truncate(128/7) = 18`; `(2742+18)/256 = 10.78125`; `*7 = 75.46…` → **75 px** → **56.25 pt**.

The reverse formula (character count → stored width), needed only by the harness when building fixtures programmatically: `width = Truncate((chars * MDW + 5) / MDW * 256) / 256`.

### 2.3 Default column width

1. If `sheetFormatPr/@defaultColWidth` is present: `defaultPx = px(defaultColWidth)` per §2.2. **No** multiple-of-8 rounding on this path (the stored value is used verbatim; note it deliberately contains no +5 padding — this asymmetry is the file format's, not ours).
2. If absent: `base = sheetFormatPr/@baseColWidth` (default **8**); `rawPx = base * MDW + 5` (2 px padding each side + 1 px gridline); `defaultPx = RoundUpToMultipleOf(rawPx, 8)`.

Worked example (Calibri 11): `8*7+5 = 61 → 64 px → 48 pt`. Excel's displayed "8.43" default is exactly `(64−5)/7` rounded to 2 dp — our pixel result must be 64.

### 2.4 Per-column resolution

For each column index c (1-based), in this order:

1. Find the innermost `cols/col` entry with `@min ≤ c ≤ @max` (last one in document order wins if writers overlap ranges).
2. `@hidden="1"` or `@width="0"` → width **0 pt** (F-LAY-col-hidden).
3. Else `@width` present → `pt(px(@width))` (the `@customWidth`/`@bestFit` flags are UI metadata and change nothing).
4. Else → default column width (§2.3).
5. Clamp stored widths to [0, 255] character units before conversion.

Outline collapse needs no logic: when Excel collapses a group it writes `hidden="1"` on the member columns themselves; `@collapsed` marks only the summary column and hides nothing. We honor `@hidden` only. The same rule applies to rows.

## 3. Row height model

### 3.1 Sources and precedence

- Row heights are stored **directly in points**: `row/@ht` (double, clamp to [0, 409.5]).
- Default: `sheetFormatPr/@defaultRowHeight` (required by the schema when the element exists. **Do not treat 15 as a constant Excel always writes**: Excel computes this default as a whole number of device pixels at the authoring display's DPI, so Calibri 11 stores 14.6 from a 168-dpi box — measured, on eight Excel-authored workbooks, FS-06 OPEN-2's probe record. The familiar 15 is that same model evaluated at 96 dpi, and this repo holds no Excel reading of it: the committed workbooks that do state 15 are our own generator's output and one hand-authored fixture, so 15 is **predicted here rather than observed**. Nothing here reads the value differently — the stored number is used as stored). If `sheetFormatPr` is absent entirely, use `AutoHeight` of an empty single line of the Normal font (§3.2 step 4 with lines=1).
- `sheetFormatPr/@zeroHeight="1"`: rows **without** an explicit `row` entry have height 0 (hidden-by-default sheets).
- `row/@hidden="1"` → height 0 pt.
- `row/@customHeight="1"` → `@ht` is user-fixed: use it exactly, never auto-grow or shrink.
- `@customHeight` absent/0: base height = `@ht` if present, else default. Auto-height (§3.2) may then **grow** the row above the base, never shrink below it. Rationale: Excel-written files carry Excel's own computed heights in `@ht` (maximum fidelity: trust them); generator-written files (openpyxl etc.) omit `@ht`, so wrapped content must be able to grow the row. Validated by OPEN-3.

### 3.2 Auto row height

Applies per row when `customHeight` is false and any cell in the row has: wrap with >1 laid-out line, a hard LF, rotation ≠ 0, or a font whose single-line height exceeds the base height.

1. For each visible cell in the row that is **not** part of any merged range (merged cells never trigger auto-height — Excel rule) and has a display string:
2. `lineHeightPt(font) = (ascent + descent + lineGap) / unitsPerEm * sizePt` from FS-06 hhea metrics.
3. `contentH` = `lines * lineHeightPt` for wrapped/LF text (line count from §8.5 at the cell's inner width); for rotated text the rotated bounding-box height h′ from §8.6; for plain text `1 * lineHeightPt`.
4. `need = RoundUpToMultipleOf((contentH + 1.5), 0.75)` — 1 px padding top + bottom, rounded up to a whole 96-dpi pixel (0.75 pt). Provisional; exact Excel padding/rounding is OPEN-3.
5. Row height = `max(baseHeight, max(need over cells))`.

Sanity anchor: Calibri 11 (hhea 1950+512? — metrics come from the actual font; with lineHeight ≈ 13.4 pt) → need ≈ 14.9 → 15 pt = Excel's default. Fixture LAY/row-auto-metrics asserts this within ±0.75 pt until OPEN-3 closes.

Shrink-to-fit never affects row height. Spill never affects row height.

### 3.3 Hidden rows

Height 0; they are kept in the range (harmless), contribute nothing to pagination budgets, paint nothing, and their cells never spill or receive spill.

## 4. What gets printed

### 4.1 Print areas

- Per sheet: defined name `_xlnm.Print_Area` with matching `@localSheetId`. Value may be a comma-separated union: `'Sheet1'!$A$1:$F$40,'Sheet1'!$H$1:$M$40`.
- FS-10 §2's `--range` replaces that name for the sheets it qualifies, **for one run**: a sheet with an override paginates over the override's rectangles and its own `_xlnm.Print_Area` is not read at all — not unioned with it, and not consulted when the override turns out to be empty. Everything below this bullet then governs the override exactly as it governs the stored name, because the rectangles arrive through the same grammar (FS-01 §4.6) and reach this clause as the same `NameArea` list. The one rule that does *not* carry across is OPEN-21's: a `--range` qualifier **selects**, where a stored name's is ignored.
- Each range is paginated **separately, in the order listed**; the resulting pages are concatenated. Ranges are clamped to sheet limits (XFD / 1048576).
- Explicit print areas are **not trimmed** — an explicit area that is mostly empty still produces its full page grid (pages may be blank).
- **A whole-column (`$A:$H`) or whole-row (`$3:$9`) member is met with the used range on the axis it left unstated.** Such a reference names one axis and says nothing about the other; FS-01 §4.6 fills the silence with the grid's own extent — rows 1–1,048,576 for a column range, columns 1–16,384 for a row range — so that axis is the *format's* and not the workbook's. Before the member is paginated it is intersected with **FS-01 §3's used range** (the extent the sheet's cells span, `dimension` ignored) on that axis alone: a column range's rows meet the used range's rows, a row range's columns meet its columns. The *stated* axis is untouched — the bullet above governs it, so `$A:$H` on a sheet whose cells stop at column C still pages out all eight columns, blank ones included. A member whose intersection is empty — which is exactly a sheet holding no cell at all — yields no rectangle at all; when no member of the union leaves one, the sheet emits zero pages, `sheets[].printed=false` and **`W3021`**, and each such member records `F-LAY-print-area` **`approximated`**. A member the intersection merely *shrinks* records nothing: the rows it lost were never in the reference. This is **OPEN-48**, which owns the measurement basis and the two arms still unmeasured.
- A union's members are bounded in number only by the length of the name's text, and each member costs §2–§3 a grid of its own — one record per row and per column of the member, title bands included — however few pages it cuts to. FS-12 §5's `RENDLIO_MAX_GRID_ENTRIES` row (default 10,000,000; W8114, exit 4) is a **workbook total** charged with the sheet's whole sum before the first of its grids is built; §6.3 states the charge, and FS-12 §2 T18 the union of full-height areas under §3.1's `zeroHeight` that it exists to refuse.
- Unresolvable/#REF!/malformed value → `W3006`, fall back to §4.2.
- The name is selected by `@localSheetId`, and this clause states no rule for a value whose own sheet qualifier then names a *different* sheet (`'Other'!$A$1:$B$2` stored against this sheet) — **OPEN-21**, implemented as "the qualifier is ignored and the rectangle is applied to this sheet's grid".

### 4.2 Used-range trimming (no print area)

A cell is **significant** iff any of:

a. it exists in `sheetData` with a cached value, inline string, or non-empty rich text (whitespace-only counts). "Non-empty" is written on the third item alone, so a cached *empty* string is inside the first item's words and outside the third's — **OPEN-22**, implemented as "non-empty applies to every text cell", because a shared string, an inline string and a formula's cached string all reach the model as one type (FS-01 §4.3) and one reading therefore has to cover all three;
b. its cell-level `@s` style resolves to fill patternType ≠ none, or any of its four borders ≠ none (font-only or number-format-only styling does **not** count). A `gradientFill` states no `patternType` at all, so this clause neither includes nor excludes one — **OPEN-20**, implemented as "a fill that paints anything at M1", which is this clause verbatim for a `patternFill`;
c. it lies inside a merged range that contains a cell significant under (a) or (b);
d. an evaluated CF rule (FS-04, from cached values) currently applies a fill, border, icon, or data bar to it. This clause names no set of cells to ask about, and a rule's `@sqref` may cover a whole column — **OPEN-23**, implemented as "the rules' ranges intersected with FS-01 §3's used range", which is the same clip FS-04 §4 applies to the same rules and the only candidate that is a function of the input alone;
e. (M1S) a drawing anchor rectangle (FS-05) intersects it.

Row/column **default** styles (`col/@style`, `row/@s` with `customFormat`) do NOT make their cells significant — otherwise fully-styled columns would explode the range.

Print range = the tight bounding rectangle of all significant cells (trimmed on all four sides — leading empty rows/cols are excluded too). No significant cells → the sheet emits zero pages, `sheets[].printed=false`, `W3021`.

Every one of the five clauses asks about the cell itself — what it holds, how it is styled, what covers it, what is anchored over it — and none of them reaches a cell because a *different* cell's content would be drawn across it. So a §8.8 text cell in the last significant column, wider than that column, is trimmed to it: §8.8 step 2's walk has no neighbour inside the range to admit the overflow, and §8.10 clips the text at the range's own edge. That edge is this section's arithmetic rather than anything the workbook states, and whether Excel widens the automatic range for overflow text is unmeasured — **OPEN-46**. Implemented as written (the five clauses are the whole list, so the range does not widen), with the deviation recorded where it is decided: a §8.8 candidate whose walk ran out of columns at a trimmed range's own edge with text still exceeding the allowed rect is one `F-LAY-spill` **`approximated`** occurrence naming the row (FS-00 §3 R2). No warning code accompanies it — §16's table has no row for a clipped overflow and FS-00 §15 rule 2 bans inventing one. A cell stopped by a neighbour that holds a value, or by a page break *inside* the range, is clipped by the same step and records nothing: both are edges the file itself drew. An explicit §4.1 print area is likewise outside the row — that rectangle is stated, and §8.8 step 3's "clipped to the page body" already governs it. **And so is the grid's own bound, for a stronger reason than any of those three**: the row asks about the cells the overflow *reaches*, so it needs one out there to ask about, and a leftward overflow from a range beginning at `A` — or a rightward one from a range ending at `XFD` — has none. This section removed nothing on that side, every candidate answer leaves that clip exactly where it is, and an edge the **format** draws is as faithful as one the workbook drew. The record therefore requires a column to exist past the edge, which is the difference between a right-aligned label in column `A` (silent) and the same label in column `C` of a range `C1:C1` (recorded — `A` and `B` were trimmed away and the overflow reaches them).

### 4.3 Sheets and chartsheets

Sheet selection and order come from FS-10 (`--sheets`, `--active-sheet`; **default**: all visible worksheets in workbook order). The word *visible* qualifies the **default** and not the flags: an explicit selection — a name given to `--sheets`, or the `@activeTab` sheet `--active-sheet` resolves — selects its sheet whatever the workbook's `@state` says, which is FS-10 §2's ruling on ~~OPEN-18(a)~~ and is stated here because this clause owns the set the flags narrow and the two may not say different things about it. Order is still never the flags' — that half is FS-10 **OPEN-18(b)** and the walk is over the workbook. `--range` changes no sheet's membership of the set; it replaces the §4.1 rectangles of a sheet already in it. A chartsheet (M1S, with charts) produces exactly one page: the chart scaled proportionally to fill the printable area.

Until M1S a chartsheet in the selection contributes **zero pages** and `sheets[].printed=false` — however it got into the selection, so a chartsheet named by `--sheets`, resolved by `--active-sheet` or reached by `--split-sheets` is this clause's case and not a new one, and the split mode writes no document for it because a sheet with no pages has no document to write. It raises no warning code of this module's — the table below has no row for a chartsheet — and **no feature occurrence of this module's either**: FS-01 §4.9 already records `F-LAY-chartsheet` `unsupported` (beside `W1024`, exit 2) for exactly the chartsheets that are in the print selection, and that occurrence is §4.3's honest flag for gate G1. A second one under the same id, status and location is never additive — it doubles the entry's `count` and names the sheet twice.

## 5. Page setup

All from `xl/worksheets/sheetN.xml` `pageSetup`, `pageMargins`, `printOptions`, `sheetPr/pageSetUpPr`. The `r:id` link to `printerSettings*.bin` is ignored (device-specific binary; everything print-semantic is in the XML).

### 5.1 Paper size

`pageSetup/@paperSize` (default **1**). If `@paperWidth`/`@paperHeight` are both present (ST_PositiveUniversalMeasure, e.g. `210mm`, `8.5in`; units mm|cm|in|pt|pc|pi), they override the code. Unknown code without explicit dimensions → Letter + `W3001`.

| Code | Name | Size | Points (w × h, portrait) |
|---|---|---|---|
| 1 | Letter | 8.5 × 11 in | 612 × 792 |
| 3 | Tabloid | 11 × 17 in | 792 × 1224 |
| 4 | Ledger | 17 × 11 in | 1224 × 792 |
| 5 | Legal | 8.5 × 14 in | 612 × 1008 |
| 6 | Statement | 5.5 × 8.5 in | 396 × 612 |
| 7 | Executive | 7.25 × 10.5 in | 522 × 756 |
| 8 | A3 | 297 × 420 mm | 841.89 × 1190.55 |
| 9 | A4 | 210 × 297 mm | 595.28 × 841.89 |
| 11 | A5 | 148 × 210 mm | 419.53 × 595.28 |
| 12 | B4 (JIS) | 257 × 364 mm | 728.50 × 1031.81 |
| 13 | B5 (JIS) | 182 × 257 mm | 515.91 × 728.50 |
| 14 | Folio | 8.5 × 13 in | 612 × 936 |
| 15 | Quarto | 215 × 275 mm | 609.45 × 779.53 |
| 16 | 10×14 | 10 × 14 in | 720 × 1008 |
| 20 | Envelope #10 | 4.125 × 9.5 in | 297 × 684 |
| 27 | Envelope DL | 110 × 220 mm | 311.81 × 623.62 |
| 28 | Envelope C5 | 162 × 229 mm | 459.21 × 649.13 |
| 37 | Envelope Monarch | 3.875 × 7.5 in | 279 × 540 |
| 43 | Japanese postcard | 100 × 148 mm | 283.46 × 419.53 |
| 66 | A2 | 420 × 594 mm | 1190.55 × 1683.78 |
| 70 | A6 | 105 × 148 mm | 297.64 × 419.53 |

mm → pt conversion constant: `72 / 25.4` exactly; table values are rounded to 2 dp for display, the implementation computes from the exact constant.

### 5.2 Orientation

`pageSetup/@orientation ∈ {default, portrait, landscape}`; `default` = portrait. Landscape swaps width and height of the resolved paper size.

### 5.3 Scale and fit-to-page

Effective scale `s` (integer percent):

1. If `sheetPr/pageSetUpPr/@fitToPage` ≠ true: `s = clamp(pageSetup/@scale default 100, 10, 400)`; out-of-range values clamp with `W3002`. Done.
2. Fit mode: `fw = @fitToWidth` (default 1), `fh = @fitToHeight` (default 1). `0` means that axis is unconstrained. Both 0 → `s = 100`.
3. Manual page breaks are **ignored** in fit mode (`W3005` info if any existed).
4. Fit never enlarges: the search range is [10, 100].
5. `sX`: if `fw = 0` → 100; else the **largest** integer `s` in [10, 100] with `CountColStrips(s) ≤ fw` (the strip count from §6.3 including title-column budgets — monotone non-increasing in s, so binary-search the largest satisfying value). If even `s = 10` fails, `sX = 10` and flag. The monotonicity claim in this step is corrected by **OPEN-26**: the count is non-*decreasing* in `s`, and only while the title extent fits the budget.
6. `sY` symmetrically with `CountRowBands(s) ≤ fh`.
7. `s = min(sX, sY)`. If at final `s` either axis still exceeds its limit (only possible when step 5/6 flagged), emit `W3014` and proceed at `s = 10`.

Scale application: pagination runs in unscaled "sheet space" against inflated budgets `printable / (s/100)`; at emission every coordinate, font size and glyph advance is multiplied by `s/100`. Because scaling is uniform, wrapping and pagination computed in sheet space are exact.

### 5.4 Margins and the header/footer bands

`pageMargins` attributes `left,right,top,bottom,header,footer` are **inches**; × 72 → pt. If the element is absent use Excel's Normal preset: left/right 0.7″ (50.4 pt), top/bottom 0.75″ (54 pt), header/footer 0.3″ (21.6 pt).

- Printable body rect: `x ∈ [left, pageW − right]`, `y ∈ [top, pageH − bottom]`.
- Header band: the header block's **top** edge sits at `y = header` (distance from page top). Lines stack downward. The body does not move for it — if `header ≥ top` the header can overlap body content; render both, no warning (matches the format's semantics).
- Footer band: the footer block's **bottom** edge sits at `y = pageH − footer`. Lines stack upward.

### 5.5 Remaining attributes

| Attribute | Rule | Milestone |
|---|---|---|
| `pageSetup/@firstPageNumber`, `@useFirstPageNumber` | see §11.3 | M1 |
| `pageSetup/@pageOrder` | see §6.4 | M1 |
| `pageSetup/@errors` | error-cell display text: `displayed` → FS-02 string as-is; `blank` → empty; `dash` → `--`; `NA` → `#N/A` | M1 |
| `pageSetup/@blackAndWhite`, `@draft` | ignored with `W3018` info; grayscale/skip-drawings at M5 | M5 |
| `pageSetup/@cellComments` ≠ `none` | comments not printed until M6; detect → `W3016`, feature `F-LAY-comments-print` `unsupported` | M6 |
| `pageSetup/@horizontalDpi`, `@verticalDpi`, `@copies`, `@useprinterDefaults` | no PDF semantics; PNG dpi comes from FS-10 options; ignored silently | — |
| `printOptions/@horizontalCentered`, `@verticalCentered` | §6.5 | M1 |
| `printOptions/@gridLines`, `@gridLinesSet` | §7 (print iff `gridLines="1"`; `gridLinesSet` is legacy and ignored) | M1 |
| `printOptions/@headings` | §7, M4; until then `W3007`, feature `unsupported` | M4 |

Four silences in §5.1–§5.5 that this table and its neighbours do not settle are recorded as **OPEN-16** (explicit paper dimensions that are half-stated or unreadable), **OPEN-17** (an enumerated print attribute outside its declared set), **OPEN-18** (a `pageMargins` present with only some of its six attributes) and **OPEN-19** (the feature status `@blackAndWhite`/`@draft` records). Each names the fallback that ships meanwhile; none is an inferred Excel behaviour.

## 6. Pagination

### 6.1 Print titles

`_xlnm.Print_Titles` per sheet; value may hold a row range (`$1:$2`), a column range (`$A:$B`), or both (comma-separated). Invalid → `W3012`, titles ignored.

- Title rows print at the top of every page whose first body row is **after** the last title row; pages that naturally contain the title rows do not duplicate them; pages entirely above/left of the titles get none.
- Title columns symmetrically for column strips.
- Titles are taken from the sheet even when the print area excludes them; hidden title rows/cols have size 0 (effectively skipped).
- Titles consume budget on every page they appear on: `bodyBudgetH(page) = printableH/(s/100) − Σ heights(titleRows)` (sheet-space), same for widths. They therefore also count inside the fit-mode strip/band counting (§5.3).

### 6.2 Manual breaks

`rowBreaks`/`colBreaks` with `brk` children. `@id` is zero-based per ECMA-376 §18.3.1.3 — "breaks occur above the specified row / left of the specified column" — which means: **a break after 1-based row/column number `@id`**. Only `@man="1"` breaks are honored (non-manual ones are Excel's cached auto-breaks; we recompute our own). `@min/@max` spans are ignored — every break is treated as full-width/full-height. Breaks at or outside the print range edges are no-ops. Ignored entirely in fit mode (§5.3 step 3). A break referencing a hidden row/col is still honored positionally.

### 6.3 Automatic pagination algorithm

Run per print area (§4.1), in sheet space. Let `budgetW = printableW/(s/100)`, `budgetH = printableH/(s/100)`, `titleW = Σ` visible title-column widths, `titleH = Σ` visible title-row heights, `EPS = 0.005 pt`.

Column strips (row bands are the identical algorithm transposed):

1. `cols` = the area's columns left→right, **including** width-0 (hidden) columns, which simply add 0.
2. Start strip 1 with the area's first column. For each strip: `avail = budgetW − (stripFirstCol > lastTitleCol ? titleW : 0)`.
3. For each next column c with width w: if the strip is non-empty and `used + w > avail + EPS` → close the strip **before** c (never split a column) and start a new strip at c.
4. If a strip's very first column alone exceeds `avail`: it gets a strip of its own and is clipped at the printable width — `W3003` (rows: `W3004`).
5. A manual column break after column k forces the current strip to close after k (non-fit mode only).
6. Trailing strip closes at the area's last column.

Result: ordered lists `colStrips[]` and `rowBands[]`; pages = their cross product. A page slice records `{r1,r2,c1,c2, hasTitleRows, hasTitleCols}`.

**The cross product is capped.** Strips are bounded by the area's column count and bands by its row count, so the page count is bounded only by the addressable sheet — an explicit print area over the whole of it (§4.1 prints explicit areas untrimmed) is tens of millions of pages before any emitter runs. FS-12 §5's `RENDLIO_MAX_PAGES` row (default 10,000; W8113, exit 4) is a **workbook total** charged with each area's `strips × bands` the moment both axes are cut and before any of that area's pages is materialised, so a breaching area allocates nothing beyond its grid and its two axis passes; the run ends under FS-12 §10's no-partial-output protocol rather than emitting a clamped document. The count W8113 quotes is the total the pagination reached, including the area that breached it.

**So is the grid.** The cost the page cap leaves — one `RowMetric` per row and one `ColMetric` per column of each area's grid range (§2, §3, §13), built before the axes are cut — is linear in the area's extent but not in its page count: §3.1's `zeroHeight` makes every unstated row a zero-height row, so a full-height area is one page under step 3 and 1,048,576 records under §3, and a §4.1 union repeats it per member (FS-12 §2 T18). FS-12 §5's `RENDLIO_MAX_GRID_ENTRIES` row (default 10,000,000; W8114, exit 4) is a **workbook total** charged with the sum over a sheet's areas of (rows + columns of the grid range, §6.1's title band included) the moment §4 has decided the rectangles and §6.1 the titles — before the first grid of the sheet is built and before any `F-LAY-row-hidden` occurrence is recorded for it — so a breaching sheet allocates nothing; the run ends under FS-12 §10's protocol. The sum is charged per sheet rather than per area because every area's grid range is known at that point and every area's grid of a sheet is retained together until the sheet's pages are built. The count W8114 quotes is the total the layout stage reached, including the sheet that breached it.

### 6.4 Page emission order

`pageSetup/@pageOrder ∈ {downThenOver (default), overThenDown}`.

- `downThenOver`: `for j in colStrips: for i in rowBands: emit(i,j)` — the whole first strip top-to-bottom, then the next strip.
- `overThenDown`: `for i in rowBands: for j in colStrips: emit(i,j)`.
- Multiple print-area ranges: all pages of range 1 (in the sheet's page order), then range 2, etc. Fit-mode strip/band counting (§5.3) sums across all ranges.

### 6.5 Centering

Per page: content block = titles + body slice at final scale. `horizontalCentered` → translate the block so its width is centered inside `[left, pageW−right]`; `verticalCentered` likewise. Otherwise the block is anchored top-left at `(left, top)`. Headers/footers are never affected by centering.

### 6.6 Oversized single cells

A column wider / row taller than the printable area is clipped at the page edge (§6.3 step 4). Its content lays out against its true cell size and is clipped with the page's body clip; the warning (`W3003`/`W3004`) is emitted once per column/row, not per page.

## 7. Gridlines and headings

**Gridlines** (`printOptions/@gridLines="1"`, M1): drawn as `line` ops on every interior and boundary cell edge of the page's body region — the page slice of the trimmed used range (auto) or of the full explicit print area. Never outside that region.

- Color: provisional **sRGB (128,128,128)**, width **0.75 pt** (1 px), solid. Exact Excel print gray + width is OPEN-5; the constant lives in one place (`LayoutConstants.GridlineRgba`).
- Suppression: an edge is not drawn as a gridline where (a) a border (any style ≠ none, incl. CF borders) paints that edge, or (b) either adjacent cell has an effective fill (fills paint over gridlines anyway — layer order §12 — but suppressing avoids hairline bleed at fill boundaries); edges adjacent to hidden rows/cols with zero extent don't exist.

**Headings** (`printOptions/@headings="1"`): row numbers and column letters in a band left of / above the body. **M4.** Until then: feature `F-LAY-headings` reported `unsupported`, `W3007`, exit code path 2 per FS-10.

## 8. Cell content layout

### 8.1 The cell inner box

For cell rect `[x, y, w, h]` (pt, at scale 1 in sheet space):

- Horizontal text insets: **1.5 pt (2 px) on each side** → inner width `wIn = w − 3`.
- Vertical insets: **0.75 pt (1 px)** top and bottom → `hIn = h − 1.5`.
- Borders and gridlines are stroked centered on the cell boundary coordinates and do not move the inner box.
- The number-format `*` fill marker (FS-02 hands layout an `OutFill(char)` segment, FS-02 §17) expands here: `copies = max(0, Floor((wIn − otherContentW + EPS) / adv(char)))`.
- The FS-02 **hash rule** trigger lives here: numeric/date/time classified cell (FS-02), not wrapped, no shrink-that-fits, and formatted width `> wIn + EPS` → ask FS-02 for the hash-fill string (`#` repeated to `max(1, Floor(wIn / adv('#')))`, FS-02 §17), render that instead. Numbers never spill.

### 8.2 Horizontal alignment

Effective `horizontal` from the resolved xf (`alignment/@horizontal`), exhaustively:

| Value | Rule | Milestone |
|---|---|---|
| `general` | by FS-02 classification: text → left; numbers/dates/times → right; booleans and errors → center | M1 |
| `left` | left edge of inner box + indent (§8.4) | M1 |
| `center` | centered in inner box; indent ignored | M1 |
| `right` | right edge of inner box − indent | M1 |
| `fill` | draw `k = Floor((wIn + EPS)/textW)` whole copies of the string, left-packed from the left inner edge; `k = 0` → draw nothing; never spills. Whole-copies rule is OPEN-8 | M1 |
| `centerContinuous` | run = this cell plus consecutive cells to the right whose style is also `centerContinuous` **and** which have no value; center the anchor's text across the union of the run's inner boxes; clip to the union; never crosses a merge, a non-empty cell, or a page-strip edge. Run conditions verified by OPEN-15 | M1 |
| `justify` | wraps (implies wrap even if wrapText=0) and justifies interior lines, last line left. M4; until then: render as `left`+wrap, feature `approximated`, `W3010` | M4 |
| `distributed` | like justify but last line distributed too; `@justifyLastLine` honored. M4; until then as justify's fallback | M4 |

### 8.3 Vertical alignment

`alignment/@vertical`: `top` | `center` | `bottom` (**default**) | `justify` | `distributed`. Content block height = `lines × lineHeightPt`. `top`: block top at inner-box top; `center`: centered; `bottom`: block bottom at inner-box bottom. First line's baseline = block top + ascent. `justify`/`distributed` are M4 (extra leading distributed between lines); until then rendered as `top`, `approximated`, `W3010`.

### 8.4 Indent

`alignment/@indent` (clamp 0–250). Applies to `left`, `right`, and `distributed` alignments only. **Provisional:** 1 indent unit = 2 × the advance of U+0020 in the cell's font at its size. The exact Excel constant is **OPEN-2** (do not silently trust the provisional value: the fixture task encodes it). Indent reduces `wIn` for wrapping and shrink-to-fit purposes.

### 8.5 Wrapping and line breaking

When effective `wrapText=1` (or alignment implies wrap — justify/distributed):

1. Hard breaks: literal LF (U+000A) in the string always ends a line.
2. Soft breaks: compute UAX #14 line-break opportunities over the logical string; greedy fill: place the longest prefix of break-units whose shaped width ≤ `wIn − indentPt + EPS`; a single break-unit wider than the line is placed alone and overflows (clipped by §8.10).
3. Shape each line separately via FS-06 (runs split by font fallback/direction are FS-06's job; layout consumes shaped runs with widths).
4. Wrapped cells never spill; auto row height per §3.2.

Hard LF with `wrapText=0`: **provisionally** still breaks lines (OPEN-7); such a cell doesn't spill and is clipped to its cell rect.

**All four steps are applied, and the classification comes from FS-06.** Step 2 consumes `Rendlio.Text`'s UAX #14 line-break-opportunity API (FS-06 §12) and derives no break class of its own: Unicode segmentation belongs to the FS-06 front (UAX #29 already lives there, as `GraphemeSegmenter`, and §8.6's stacked rule consumes it through the shaper), and a break class derived inside this module would move a line count, which moves a row height (§3.2 step 3), which moves a page count. A candidate prefix is measured as one shaped stretch and not as a sum of its units' widths, because shaping is contextual. **The one line the fill cannot narrow — a single break-unit wider than the box — is `rendered` and not a deviation**: drawing it whole and clipping it is what step 2 itself says to do with it, so no `ReportBuilder` entry beyond §8.5's own `F-LAY-wrap` `rendered` is owed (FS-00 §3 R2), and no `W3xxx` is raised because this table has no row for one and none may be invented (FS-00 §15 rule 2). Fixture `wrap-hard-lf` pins step 1 under `wrapText` set and cleared; `wrap-greedy` pins step 2, its indent arithmetic and §8.2's two M4 rows reaching this section without stating the flag.

**A display of more than one piece — OPEN-41.** Step 2 is worded over "the logical string", and a cell whose number-format code puts an FS-02 §17 skip between two stretches of text does not have one: FS-02 §1 makes a display a *sequence*, so step 2 is reached once per stretch with a pen movement between them that draws nothing. The rule implemented, so that step 2's own comparison and step 4's "wrapped cells never spill" both hold of the **line** rather than of one piece of it: each stretch is filled to what is left of `wIn − indentPt` on the line it begins on and to the whole of it on every line the fill opens after that; a stretch whose first break-unit does not fit the room left starts the next line rather than overflowing this one — **except on a line carrying nothing but skips**, which keeps the stretch, because step 2 never answers with an empty line and a line must carry at least one break-unit; and the fill reserves the advance of the skips that follow a stretch, which stand on the line it ends. No break class and no break opportunity is derived to do any of it — the units remain FS-06 §12's, and the only new judgement is that a boundary the display itself drew is a place a line may end. OPEN-41 owns all three and names the probe.

**And this is where §8.5 deviates.** Step 2 places a line's first break-unit *unmeasured* — its own rule, and what stops the fill choosing the empty prefix and looping — so the line a break opens is compared with nothing, at **either** end of a stretch: the skips before it narrow the fill without ever being weighed against the unit that lands beside them, and the skips after it glue onto whatever the last break opened. A skip belongs to the line it was reached on, so the narrowest such a line can be made is `skips + one unit`; when that exceeds `wIn − indentPt` **no division of the text avoids it** and §8.10 clips what falls out. Such a cell records `F-LAY-wrap` **`approximated`** (no `W3xxx`: §16 has no row and FS-00 §15 rule 2 bans inventing one). The engine detects it on the **finished width of every drawn line** and not per stretch — a per-stretch check answers one end and silently misses the other — by the one subtraction that separates this from step 2's own overflow clause: a line over the box whose *own text* would have fitted is a line its skips put outside. Every line that is not that one satisfies step 2's comparison.

**Two things step 2 does not say, implemented as its words read — OPEN-40.** (a) UAX #14 marks some opportunities *mandatory* (LB4/LB5); step 2 is a fill that chooses among opportunities by width, and step 1 is where this section names the characters that end a line unconditionally — "literal LF (U+000A)", exactly one. So the fill does not read mandatoriness, and U+0085, U+2028, U+2029 and a lone CR reach the shaper exactly as they do in a cell that does not wrap (U+000B and U+000C are already dropped by FS-06 §6.1). (b) LB7 does not break before a space, so a space is glued to the end of the unit it follows and is inside the prefix whose "shaped width" step 2 compares; subtracting a trailing space's advance before comparing would be a rule this section does not state, and would move line counts. Both are unmeasured against Excel, and OPEN-40 owns them.

**The dictionary scripts are reported from step 2.** FS-06 §12 classifies the opportunities and owns one documented deviation: UAX #14 leaves Thai, Lao, Khmer, Burmese and their neighbours to a dictionary this engine does not have, so a run of one of them offers no interior opportunity and overflows under step 2's single-unit rule rather than wrapping. §12 puts the entry here because a report entry needs a location and its own front is handed a bare string: a cell that **needed a soft break** — step 2's greedy fill broke one of step 1's segments into more than one line, or placed a single break-unit alone and let it overflow — and whose text carries an `SA`-derived character records `F-TXT-linebreak` as `approximated`, with a `detail` naming the script (`LineBreaker.DictionaryScripts` answers which, and is empty for text this engine breaks correctly). **Needed, not took.** The overflowing arm is the deviation itself — a dictionary-script run with no interior opportunity needs a break and gets none — so a trigger asking whether one was *taken* would exempt the very cell the entry exists for; a cell whose every segment fits on one line took none and needed none, and reports nothing. No warning code — FS-00 §8 closes the W5xxx set and W3xxx has none for it. What Excel does with the same cell is unmeasured and is FS-06 OPEN-16. **The two arms are decided from the two places that already know them, and neither costs a measurement**: whether the fill broke a segment is the division's own count, and whether a lone unit overflowed is the finished width of a drawn line, which §8.10's no-spill check reads anyway — the same subtraction that separates a skip-caused overflow from a text-caused one above, taken the other way. Fixture `wrap-dictionary-script` pins both arms with the two controls that give the conjunction its meaning, and is FS-06 OPEN-16 (b)'s printable probe.

### 8.6 Text rotation

`alignment/@textRotation`: `0` none; `1..90` = counterclockwise degrees; `91..180` = clockwise by `(value − 90)` degrees; `255` = vertical stacked.

Angled (θ ≠ 0, signed: `v ≤ 90 → θ = +v` CCW, `v ≥ 91 → θ = −(v − 90)`):

1. Lay out the text as unrotated lines (hard LF only; soft wrap is **not** applied to rotated text — OPEN-11 verifies). Block size: `wB = max line advance`, `hB = lines × lineHeight`.
2. Rotated bounding box: `w′ = wB·|cosθ| + hB·|sinθ|`, `h′ = wB·|sinθ| + hB·|cosθ|`.
3. Anchor the box in the cell per §8.2/§8.3 alignment (box, not baseline). Compute the block's transform: rotate by −θ (screen y-down makes CCW negative in matrix terms) about the block origin, then translate so the transformed corner extrema coincide with the anchored box.
4. `h′` feeds auto row height (§3.2); rotated text is clipped to its cell rect (no spill, no overhang).
5. **IR emission:** the IR has no transforms (FS-08 §3.2). Stacked and 0° use `text` ops. Angled runs are flattened producer-side: FS-06 provides glyph outlines; layout transforms the outline points by the rotation matrix and emits `fillPath` ops (fill = text color). Emit `W3017` info once per sheet (with count): rotated text is not text-extractable in the PDF. Revisit as OPEN-12 (possible `rotate` op in IR 1.1, jointly with FS-08).

**The angled arm is whole: an angled run is drawn turned.** Step 1's division, step 2's box, step 3's transform, step 4's handoff to §3.2 and step 5's emission are all in force on a drawn page. Step 5 takes each of the cell's runs, asks FS-06 §13 for the outline of every glyph the shaper placed, moves each outline's points into the block's own frame, puts them through step 3's transform and emits **one `fillPath` per run** — `nonzero`, because a `glyf` record's contours are wound for it, and filled in the run's own text colour, which is what "(fill = text color)" asks for. The outline is **not derived here**: that is the ruling §8.5 step 2 took for UAX #14, for the same reason — parsing font tables in the layout stage would put font work downstream of where FS-00 §4 puts it, and FS-00 §3 R1 makes the IR the only interface below. A run whose every glyph draws nothing emits no op at all, since FS-08 §3.1 has no empty path. Such a cell records feature `F-LAY-rotation` **`rendered`**, and the sheet it sits on owes **`W3017`** — see the cadence paragraph below. The transform is now constructed for every angled cell a page draws, `w′` anchors the box, and `h′` is still **published to §3.2 as one expression** rather than re-derived there, so the height a row grows to and the box its cell is drawn in cannot be two arithmetics free to disagree.

**Step 3 anchors the box; step 4 clips the ink, so §8.10 measures the block as drawn, turned.** Step 3's second half places `w′` × `h′` by §8.2 and §8.3 — the same three edge rules and the same three vertical rules, asked of the rotated box's sides instead of a line's advance and the block's height — and step 4 then clips to the cell rect. §8.10's "provably fits" is therefore asked of the turned content for an angled cell, and not of the upright advance box the runs were laid out in: the two are different rectangles, and measuring the second would spare the wrapper a turned cell whose ink leaves its rect, which is step 4's "no spill, no overhang" going unenforced. Step 4 is worded over *rotated text*, not over step 2's rectangle, so what is measured is everything the cell **draws**, put through step 3's transform: the four corners of its block-local extent mapped, and their bounding box. Four corners because the map is a rotation — the image of an axis-aligned rectangle is not axis-aligned, and which corner is extreme depends on θ's quadrant — and four are enough because the map is affine.

**Two things reach past step 2's box, and each is a row of a different section.** The first is §8.2's **`fill`**: step 2 sizes the box from `wB = max line advance`, a single copy, while `fill` draws `k` whole copies left-packed across the inner box, so the ink spans `k · wB` and every copy past the first is turned clean out of that box. The second is FS-06 §8's **accounting** underline kinds, which span the *content box* — the inner box less indent — and not the run they decorate, so a short word in a wide column carries a rule running far past the text's own extremes. **Upright, neither could leave the cell**: the copies are inside the drawn extremes the wrapper already measures, and the content box is inside the inner box by construction. That second guarantee is what a rotation destroys — "inside the inner box" stops implying "inside the cell" once the ink is turned about a corner of it — which is why the turned arm measures what was emitted rather than reusing the upright arm's reasoning. Wherever a cell draws neither, the mapped corners come out at exactly `w′` × `h′`, so the readings agree on every other cell. Where the copies *sit* along the block is **OPEN-47** and what the rule *does* to a turned run is **OPEN-45**; that whatever is drawn is clipped to the cell rect is this step, stated and normative, and waits on neither row. §8.8 already excludes a rotated cell from spill by its own precondition list, so the allowed rect is the cell's own inner box widened by nothing. **The consequence, stated because it is severe and nothing on the page shows it:** a cell whose row cannot grow keeps a box several times its own height — `rotation-wrap`'s `A1` is 185 pt square in a 60 pt row, because every row of that workbook states `customHeight="1"` — and step 4 then leaves **none of its ink at all**. Not almost none: the clip rect and the turned run are disjoint, and the run does not enter the cell at any point. The reason is worth stating, because the intuition of a run that starts inside its cell and exits is the wrong picture: step 3 anchors the box at the inner box's top-left (that workbook states `vertical="top"`), a `+45°` run occupies the box's anti-diagonal from the **bottom**-left corner to the top-right one, and that bottom-left corner is some 125 pt *below* a 60 pt row. The run therefore begins outside the cell and **passes** it rather than travelling away from it: a `+45°` turn leaves `x + y` constant *along* the run, so the run is parallel to the cell's anti-diagonal frontier — over this golden it opens 123 pt clear of the row, closes on the cell over roughly its first two thirds, comes nearest the clip rect's far corner at about 12 pt, and only then draws away, crossing at no point. Measured, not reasoned: `RotationFixtureTests.What_survives_this_cells_clip_is_measured_and_it_is_none_of_it` separates the two along `x + y`, a quantity a `+45°` turn leaves constant *along* the run and growing *across* it, so one line of that family holds the whole block on its far side — exact for a path of cubics where a scan of sampled points would not be, because a half-plane is convex and a Bézier lies inside the hull of its control points; and `RotationFixtureTests.The_turned_run_passes_this_cell_rather_than_receding_from_it` reads the other diagonal, `x − y`, which is what fixes the block's place along that frontier, and pins the nearest approach strictly between the run's two ends rather than at one of them. That is step 4 read as written, and it is the strongest case for **OPEN-11**: the row asks what Excel does with this cell, and this engine currently prints an empty one. The row a free-growing sheet gives the same cell is `h′` tall (§3.2 step 3) and carries the block whole.

**One angled cell is still a deviation, and it is a property of the face.** FS-06 §13 reads TrueType `glyf` records and not CFF charstrings, so a face whose outlines are Type 2 charstrings — an `OTTO` face — offers step 5 nothing to flatten (FS-06's own **OPEN-17**, whose named remedy is a charstring reader). Such a cell is **drawn upright** and records `F-LAY-rotation` **`unsupported`** with a detail naming the face. No `W3xxx` accompanies it: this table has no row for an un-rotated cell and one may not be invented (FS-00 §15 rule 2), and **`W3017` is not it** — that row's trigger is a run that *was* emitted as outlines. The fallback is per **cell** and not per run: a cell one of whose runs has no outline is drawn upright entire, because half a cell turned and half upright is a page no reading of this section produces. No face FS-06 §2 bundles is CFF-flavoured and §1 admits one only through `--fonts-dir` or the opt-in system scan, so the arm is stated rather than measured.

**`W3017`'s cadence is the sheet, and it is decided from the sheet's cells and not from its pages.** This section's pass runs per cell **and per page**: §6.1's repeated title band lays one sheet row out again on every page that repeats it, and §8.9's merged range is drawn by every page its union reaches. A count taken where the ops are emitted would therefore depend on how the sheet paginated, which §8.9's own paragraph already refuses for **W3013** in so many words — "a cardinality cannot depend on how many pages then draw the range". So a cell is counted **once for the sheet, by its reference**, however many pages draw it, and the warning is written after the sheet's last page beside §7's, §9's and §8.9's records. The number it carries is the count of **runs**, which is what the row's own wording says and what §8.10 calls "the cell's text runs": a two-line angled cell counts two, `rotation-45` counts six over its five angled cells, and the number is a reading of the page rather than a second spelling of `F-LAY-rotation`'s occurrence count, which is per cell and stands beside it. §3.2's own measuring pass runs this same section over every candidate cell and must not reach the warning; it does not, because it writes to the accumulator that pass discards.

**Step 1's suppression of the soft fill is in force and is not conditional on step 5:** a rotated cell is divided at its hard breaks whatever `wrapText` says, so it is never a §8.5 step 2 occurrence, and an angled cell is emitted as one overflowing run where the same text without the angle is divided into several that fit. Fixture `rotation-45` pins the mapping, the box arithmetic across the 90/91 boundary, the flattening and W3017's count; `rotation-wrap` pins the suppression against an unrotated control, the clip a box larger than its cell earns, and is OPEN-11's probe. **Two things step 3 does not say are OPEN-45 and OPEN-47** — what a decoration does to a turned run, and where a shorter line sits inside a multi-line block — and both are implemented as those rows record.

Stacked (255): split into grapheme clusters (UAX #29); shape each cluster; stack top→bottom, each cluster horizontally centered in a column as wide as the widest cluster; vertical pitch = lineHeight; emitted as ordinary upright `text` ops (one per cluster, `dxPt/dyPt` positioning). Row auto-height need = `clusters × lineHeight`.

**The stacked branch is whole, and unlike the angled one it draws what it measures.** The division, the shaping, the pitch, the centring and the emission are all FS-06 §9's, which states the same algorithm and adds the baseline this paragraph leaves implicit — `yBaseline` of cluster *k* = `stackTop + Ascent × sizePt + k × pitch` — and this module consumes that routine rather than re-deriving any of it: a cluster boundary settled here would be a second Unicode segmentation beside `LineBreaker`'s, and a wrong one moves a cluster count, which moves a row height (§3.2 step 3), which moves a page count. What §8.6 keeps is the placement FS-06 §9 explicitly declines to make, because the cell rect, its insets and its alignment are this document's: the column is `widest cluster` wide and `clusters × lineHeight` tall, and **that block is anchored exactly as a block of lines is** — §8.3 for the stack's top edge with the same M4 fallback and the same **W3010**, §8.2's edge for its left, from which the stack axis is the middle. `clusters × lineHeight` is published to §3.2 as one expression the page pass carries out, on the same terms `h′` is: no row grows for any cell yet. The hard break needs no rule of its own — FS-06 §6.1 drops C0 controls before §9 cuts anything, so `U+000A` never reaches the segmenter and a stacked cell has no empty cluster where its LF was, which is the only reading a paragraph counting *clusters* supports. A stacked cell records `F-LAY-stacked` **`rendered`**; FS-06 §9's own `F-TXT-vertical` is recorded by the routine, once, and is not written a second time here (FS-09 §6 aggregates by (id, status) with locations, so a second entry at one location would count the cell twice). **What it costs is rich text.** §9 places a stack from a single `sizePt` and a single `Ascent`, so a stack whose runs differ in face, size, colour, `vertAlign`, underline or strike has no baseline the FS states; such a cell is drawn in the cell font (FS-02 §12 rule 3's concatenated characters) and records `F-LAY-stacked` **`approximated`** with a detail naming §9 — a deviation this pass decides, and so an entry at the decision (FS-00 §3 R2), with no **W3xxx** beside it because §16's table has no row for it. Several rules this section states about horizontal *strings* do not compose with a column of clusters and are not applied to one; the readings are **OPEN-44**. Fixture `rotation-stacked` pins the op sequence, the pitch, the segmentation, §8.2/§8.3/§8.4's placement of the column and the published height.

**Decorations reach the drawn page here, and they are FS-06 §8's.** Underline and strikethrough are `fillRect` ops emitted *after* the `TextRun` they cross, with `pos`, `t` and the strike's offset from that section's own table, and this module draws none of that geometry: it calls the routine and supplies the two inputs §8 says are FS-03's — where each run was placed, and, for the two accounting kinds, the **full cell content width**, which is §2's cell rect less §8.1's insets and §8.4's indent on the edge §8.2 puts it. That span is why §8 takes it as an argument rather than deriving it: FS-06 owns no notion of a cell, and a width computed there would be a second definition of this document's content box. It is asked once per cell over every placement the section made — so a `fill` alignment, which draws one shaped segment several times, still records one occurrence — and the two ids `F-TXT-underline` and `F-TXT-strike` are the routine's, recorded for what was drawn rather than for what was asked for. Every emission path this section has is covered: §8.2/§8.3's plain block, §8.5's divided lines (one rule per line, spanning that line), §8.7's shrunk cell, and the stacked column above (one rule per cluster, which is §8 applied to §9's own "one `TextRun` per cluster"). An **angled** run is the one shape neither document states a rule for, and it is **OPEN-45**. `rotation-stacked`'s `Decorated` sheet pins the four cell-level cases and `TXT/underline-variants` pins the geometry.

### 8.7 Shrink-to-fit

Applies when `shrinkToFit=1`, `wrapText=0`, rotation = 0. Multi-line (hard LF) content shrinks so the **widest** line fits.

1. Shape at natural size; if `widest ≤ wIn − indent + EPS` → done.
2. Binary-search scale `f ∈ [fMin, 1]` (20 iterations), reshaping at `sizePt × f` each probe (advances are not assumed linear), for the largest f that fits.
3. Quantize the final size **down** to 0.25 pt steps. Provisional floor `fMin`: final size ≥ 1 pt. Excel's true floor and quantization are **OPEN-4**.
4. If the floor is hit and text still doesn't fit: render at floor, clip, `W3011` info.
5. Never changes row height; shrunk cells never spill.

### 8.8 Overflow into neighbours (spill)

Applies only to: FS-02-classified **text** (never numbers/dates — §8.1 hash rule), `wrapText=0`, no shrink, rotation = 0, not merged, cell's own value non-empty, text wider than `wIn`.

1. Spill direction(s): left-aligned → right; right-aligned → left; center → both, half the overhang each side; `fill`/`centerContinuous` → never.
2. A neighbour admits spill iff it has **no cached value/inline string** (style-only cells admit spill) and is not part of a merged range and is not hidden (width 0 blocks nothing — skip over it, it contributes 0 width). Extend cell by cell until the first non-admitting cell or the edge of the page strip. Where that edge is also the edge of a print range **§4.2 trimmed**, the walk stopped at a rectangle this document derived rather than at anything the workbook drew, and **OPEN-46** owns what it costs.
3. Allowed paint rect = the union of the own inner box and the admitted neighbours' full widths, then clipped to the page body. Text never crosses a page/strip boundary.
4. Text exceeding the allowed rect is clipped (§8.10). Vertically, text is always clipped to the cell rect. Both sentences say *text* deliberately: this step never reached non-text cell content, and §8.10's wrapper does not cover it.
5. Spilled text paints in the content layer (over neighbours' fills and gridlines), exactly like Excel's print output. Two spilling cells cannot collide: each stops at the other (a spilling cell has a value, so it never admits spill).

**All five steps are in, and the section widens one rectangle and moves no text.** §8.2 has already placed each line against the cell's own inner box, and step 3 makes the allowed rect "the union of the own inner box and the admitted neighbours' full widths" without saying anything about where the pen goes — so a union of rectangles is their bounding box, an admitted neighbour carries the edge out to its own *outer* boundary past §8.1's inset, and the side that admitted nothing keeps that inset. Step 1's "half the overhang each side" is therefore what centring already did: a centred cell whose two sides admit different widths still draws centred in its own box, and the side that ran out of admitting neighbours is the side §8.10 clips. That is the only reading under which steps 1 and 3 describe one behaviour rather than two. Step 2's walk is bounded by the page segment the cell sits in — the repeated title band or the body strip — which is what step 3's "then clipped to the page body" and "text never crosses a page/strip boundary" come to on a page that draws only its own slice, and is why no second intersection is taken afterwards. Step 5's mutual stop is enforced by nothing: it falls out of step 2's first clause, and `LAY/spill` pins it directly. The **feature occurrence is the overflow and not the candidacy** — `F-LAY-spill` is "text overflow into neighbours" and no markup selects it (FS-13 `OPEN-18` classes it among the "layout consequences no markup selects"), so what is recorded is that a neighbour took this cell's text; a cell whose every neighbour *refused* is one §8.10 clips to its own inner box, which is what it would have done had this section never been written, and it records nothing. **That last sentence is about a neighbour that refused and not about a walk with no neighbour to ask**: a refusal is a cell holding something, which is an edge the workbook drew, while a walk that simply ran out of columns stopped wherever §4 put the range's edge — faithful at a page break inside the range, and `OPEN-46`'s question at the outer edge of a range §4.2 trimmed, where it is one `F-LAY-spill` `approximated` occurrence instead. **The one thing step 2 leaves open besides that is `OPEN-42`**: it lists "is not hidden" among the admission conditions and then says a width-0 column "blocks nothing", and the two read opposite ways for a hidden column that *holds a value*. Fixture `LAY/spill` carries every clause of the section; the hidden-column case with a value is `CellSpillTests`'.

### 8.9 Merged cells

From `mergeCells/mergeCell/@ref`:

- Layout rect = union of the member cell rects (including hidden members' zero sizes). Content, alignment, wrap, rotation come from the **top-left anchor** cell only; values stored in non-anchor members are ignored.
- Fill: the anchor's effective fill paints the whole union rect. Borders: the range perimeter takes the border resolved per FS-01's merged-range rule; interior edges have no borders and no gridlines.
- Wrapping width = union inner width; auto row height is **not** triggered by merged cells (§3.2).
- A merge crossing a strip/band boundary is laid out once in sheet space; every page draws it clipped to that page's slice (`W3013` info, once per merge). Content may therefore appear partially on two pages — this is faithful.

**In, and the union rect is the only thing the cell pass is told.** The anchor arrives at §8.1 with the union's width and height rather than its own cell's, which is how "content, alignment, wrap, rotation come from the top-left anchor cell only" and "wrapping width = union inner width" reach every rule of §8.1–§8.7 without either being restated: §8.1 takes its inner box from the union, §8.5 fills to that width, §8.3 centres in that height, and §8.10's allowed rect is that box. "Values stored in non-anchor members are ignored" is one membership lookup at the top of the pass. The **borders** half landed with §9 and is `OPEN-29`'s reading — the anchor's four sides are the union's four sides, interior sides declare nothing; the **"and no gridlines"** half is §7's layer applying this sentence, and it is not the same rule seen twice, because an interior edge whose two members declare no border wins §9.1 with `none` and would otherwise be drawn as an ordinary gridline (`OPEN-33` recorded the opposite reading and quoted this sentence with the gridline clause elided; that row now carries the correction). The **fill** half is geometry this module exposes and §12's layer 3 will paint. **A range whose anchor is off the page is the point of "every page draws it":** a range crossing a strip boundary has its anchor on one page and the rest of its union on the next, so the ranges are walked per page rather than reached through the cell walk, and each page's slice clip is §8.10's wrapper around the union's allowed rect cut to what that page holds — a range the page draws whole pays for no clip at all. **W3013's "once per merge" is decided from the pagination and not from the pages**, because a cardinality cannot depend on how many pages then draw the range; the print area's own edges are not boundaries, since §4.1 paginates each area separately and this row is worded over a strip or band boundary. What is not stated is a range that reaches §6.1's **repeated title band**, which draws one sheet row twice and puts two non-adjacent sheet rows next to each other in page space: `OPEN-43`. Fixture `LAY/merged-layout`.

### 8.10 Clipping and IR emission for content

Per cell with potential overflow (text wider/taller than its allowed rect): emit `save` → `clipRect(allowedRect)` → text ops → `restore`. Cells whose content provably fits skip the clip (op-count economy; determinism holds because "fits" is a pure computation). Page body as a whole is additionally clipped to the printable body rect.

**The predicate, and where the rect comes from.** "Provably fits" is the block's advance box inside the allowed rect to `EPS` on every side — advances and line height, which is the pure computation this section says it is, and not ink: a glyph's side bearing or a swash may still cross the box by a fraction of a point, which the section accepts in exchange for the economy. The allowed rect is §8.8 step 3's — the own inner box widened by whatever neighbours that section admitted, cut to §8.9's page slice for a merged range that crosses a boundary, and §8.8 step 4's cell rect (the union's, for a merged anchor) vertically. So a cell that spills is a cell whose *rect* moved and whose wrapper may therefore disappear: text that overran a 53.25 pt inner box and fits three columns of it is drawn with no wrapper at all, which is what the §6 fixtures' goldens show since §8.8 landed.

**Scope — the wrapper is text-only.** It covers the cell's text runs and the `fillPath` ops of rotated text, and it reaches nothing else in §12's layer 6. A CF icon is never wrapped and is never clipped to the cell rect, even where its box exceeds the cell: FS-04 §5.10 measures Excel drawing such a glyph whole, so clipping it here would discard ink Excel draws. The exception is deliberate, and it is free — an unclipped icon is faithful rendering, not an approximation, so no `ReportBuilder` entry is owed for it (FS-00 §3 R2), and with no deviation recorded there is no warning code and no `spec/features.yaml` row to owe either (FS-00 §15, rule 2). Layer 6 lists CF icons to fix their z-order; placement in that list is not wrapper scope and never widened it.

## 9. Borders

### 9.1 Conflict resolution — precedence of the 14 styles

Every interior edge is shared by two cells; each may declare a border for it (after FS-01 style resolution, FS-04 CF borders, and merge perimeter mapping). The winner is the higher rank below; rank 0 never draws. This total order is normative for determinism; its match to Excel is verified by OPEN-9.

| Rank | Style | Weight class |
|---|---|---|
| 13 | `double` | 3 px total (1-1-1) |
| 12 | `thick` | 3 px |
| 11 | `medium` | 2 px |
| 10 | `slantDashDot` | 2 px |
| 9 | `mediumDashed` | 2 px |
| 8 | `mediumDashDot` | 2 px |
| 7 | `mediumDashDotDot` | 2 px |
| 6 | `thin` | 1 px |
| 5 | `dashed` | 1 px |
| 4 | `dashDot` | 1 px |
| 3 | `dashDotDot` | 1 px |
| 2 | `dotted` | 1 px |
| 1 | `hair` | 1 px |
| 0 | `none` | — |

Tie (equal rank, different color): for a horizontal edge the **upper** cell wins; for a vertical edge the **left** cell wins (normative tie-break; OPEN-9 fixture also probes Excel's).

### 9.2 Stroke geometry (provisional dash arrays — OPEN-10)

Widths: 1 px = 0.75 pt, 2 px = 1.5 pt, 3 px = 2.25 pt. `double` = two 0.75 pt lines with a 0.75 pt gap, centered on the edge (offsets ±0.75 pt). Dash arrays in pt (on/off): `dashed` [2.25, 0.75]; `dotted` [0.75, 0.75]; `hair` [0.75, 1.5]; `dashDot` [2.25, 0.75, 0.75, 0.75]; `dashDotDot` [2.25, 0.75, 0.75, 0.75, 0.75, 0.75]; medium variants use the same arrays at 1.5 pt width; `slantDashDot` uses the `dashDot` array (the slant hatching is a raster-era artefact; approximation recorded per occurrence as `approximated`).

### 9.3 Painting algorithm

1. For the page slice (r1..r2, c1..c2) build two edge grids: horizontal edges `(r2−r1+2) × (c2−c1+1)`, vertical edges `(r2−r1+1) × (c2−c1+2)`.
2. For each edge, gather the ≤2 adjacent cells' effective borders for that side; pick the winner by §9.1; record style+color.
3. Coalesce collinear consecutive edges with identical style+color into single `line` ops (deduplicated shared edges, FS-08 §5 layer 5 — each edge drawn exactly **once**).
4. Diagonals (`diagonalUp`/`diagonalDown`) are per-cell, no conflict; drawn in the border layer after edges, as `line` ops across the cell rect corners.
5. Border ops are clipped to the page body rect; an edge on a strip boundary is drawn on **both** adjacent pages (each page shows the full boundary of its cells).

## 10. Screen-only artefacts — ignored, and why no report entry

`sheetView` (frozen/split panes, selection, `zoomScale*`, `topLeftCell`, `showGridLines`, view type), `sheetPr/@tabColor`, and `printerSettings*.bin` have **zero print semantics**: Excel's own printout is identical whatever their values. Ignoring them therefore loses no fidelity — there is nothing to "not render". Per FS-00 §7 the report lists deviations; a no-op is not a deviation, so these produce no feature occurrence and no warning. (`showGridLines` is the *screen* toggle; printing is governed solely by `printOptions/@gridLines`, §7.) The sheet **background image** (`picture` element) is likewise never printed by Excel; we detect it and emit `W3015` info once so report consumers see we saw it.

That one exception is stated in full here rather than left to the implementation. Its input is `SheetDetections.Background`, which FS-01 §3's `picture` row sets from the element's presence alone — the relationship is never resolved, because nothing prints it. Per sheet that states the element, exactly **one** `W3015` (info) and **one** `F-LAY-background` occurrence at status **`skipped`**. `skipped` and not `unsupported`: FS-09 §3 defines it as "present but intentionally outside conversion semantics (not a fidelity gap)", and Excel does not print a background either — so the page Rendlio Sheets draws *is* the page Excel draws, and nothing is lost. `unsupported` would claim a gap that does not exist and would cost the run exit 2 (FS-10 §4) for a construct that changes no pixel. A sheet that states no `picture` produces neither entry, which is the rest of §10's rule and is asserted as hard as the exception.

## 11. Headers & footers

### 11.1 Content model and parsing

`headerFooter` element: `oddHeader`, `oddFooter`, `evenHeader`, `evenFooter`, `firstHeader`, `firstFooter` strings; attributes `differentFirst`, `differentOddEven` (both default false), `scaleWithDoc` (default true), `alignWithMargins` (default true).

Parse each string with this tokenizer (single pass, case-insensitive on the code letter):

1. `&L`, `&C`, `&R` switch the current section (left/center/right; initial = center — a string with no marker is a center section). Later repeats of a marker append to that section.
2. `&&` → literal `&`.
3. `&"Family,Style"` → font change; `Style ∈ {Regular, Bold, Italic, Bold Italic}` (unknown style string → Regular); `&"-,Style"` keeps the family, `&"Family,-"`? — not a real form; family `-` means "default family".
4. `&` followed by 1–3 digits → font size in pt, clamp 1–409.
5. Toggles (flip state): `&B` bold, `&I` italic, `&U` underline, `&E` double underline, `&S` strikethrough, `&X` superscript, `&Y` subscript (X and Y are mutually exclusive: enabling one disables the other).
6. `&K` + 6 hex digits → sRGB text color; `&K` + theme form → theme color (exact syntax OPEN-14; until closed, unparseable `&K` sequences render as literal text minus the `&`, `W3019`).
7. Field codes per §11.2.
8. Any other `&x` → drop the `&`, keep `x` (lenient, matches observed Excel tolerance).
9. Literal LF inside a section = line break (multi-line sections).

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
| `&G` | header/footer picture from `legacyDrawingHF` — M4; until then `W3008` warn, feature `unsupported` | M4 |

### 11.3 Variant selection and page numbering

- Logical page numbers run 1..N across the whole print job (all printed sheets, in output order). A sheet with `useFirstPageNumber=1` restarts the counter at its `firstPageNumber` for its first page; subsequent sheets continue from wherever the counter is. `&N` = the **physical** total page count of the document.
- Per sheet: page 1 of the sheet uses first header/footer when `differentFirst=1`; otherwise (and for all other pages) `differentOddEven=1` selects odd/even by the **logical** page number's parity; plain `oddHeader`/`oddFooter` serve all pages when `differentOddEven=0`. Empty string = no header/footer.

### 11.4 Geometry

- Horizontal span: `[leftMargin, pageW − rightMargin]` when `alignWithMargins=1`. `alignWithMargins=0`: **provisionally treated the same**, `W3009` info — exact semantics is OPEN-6.
- Left section left-aligned at span start; center section centered on the span's midpoint; right section right-aligned at span end. Sections that collide simply overlap (no reflow — faithful).
- Vertical: §5.4. Line pitch = lineHeight of each line's largest font.
- Default font when no `&"…"`/`&nn` appears: the Normal style font at its size — **provisional**, OPEN-13.
- `scaleWithDoc=1`: multiply header/footer font sizes by `s/100`; `=0`: always 100%.
- Headers/footers are never clipped against the body and ignore centering (§6.5).

Three silences in §11.1–§11.4 that these sections do not settle are recorded as **OPEN-35** (`&T`'s pattern outside deterministic mode, and a reference date the date system has no serial for), **OPEN-36** (where the baseline sits inside a line box, and the two tie-breaks "largest font" needs) and **OPEN-37** (§11.1's run state across section markers, and the grammar's unworded edges). Each names the fallback that ships meanwhile; none is an inferred Excel behaviour.

## 12. Page assembly — IR emission order

Normative op order per page (this module owns it; FS-08 §5 mirrors it):

1. Page background: explicit white `fillRect` covering the page (never assumed).
2. Printed gridlines (§7), if enabled.
3. Cell fills, row-major over the page slice (incl. merged-union fills).
4. CF fills / data bars / color scales (FS-04 geometry), over cell fills.
5. Borders (§9.3), deduplicated, after fills so strokes stay crisp.
6. Cell content: text runs (+ `fillPath` for rotated), CF icons, in row-major cell order; per-cell clip wrappers per §8.10 — **around the cell's text content only**, which is both kinds of ink this line names for text: the text runs *and* rotated text's `fillPath` ops, which §8.6 step 4 clips to the cell rect with no spill and no overhang. It is only the icon that is out of scope: a CF icon is listed here for its z-order and is never wrapped, so a glyph that exceeds its cell overhangs it (§8.10 scope, FS-04 §5.10).
7. Images then charts (M1S), in sheet drawing order (FS-05).
8. Header & footer text runs.
9. Reserved; nothing is drawn at this layer.

The body layers 2–7 are wrapped in `save`/`clipRect(printable body rect)`/…/`restore`. Layers 8–9 emit outside that clip.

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
of those takes a `ReportBuilder`, and `StyleTable.Synthetic` is FS-01 §6.1's table for a workbook with
no `styles.xml` rather than a route to a real one's styles. So a consumer under the `HrnTableTests`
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

- `xdr:oneCellAnchor`: top-left corner = `(colX(from.col) + from.colOff/12700, rowY(from.row) + from.rowOff/12700)` where `colX`/`rowY` are the cumulative grid-metric offsets of this module (§2/§3, hidden rows/cols contribute 0); size = `xdr:ext` `@cx/@cy` / 12700.
- `xdr:twoCellAnchor`: both corners resolved as above from `xdr:from`/`xdr:to`; the rect is their bounding box (its size therefore tracks row/column sizing, including auto-grown rows).
- `xdr:absoluteAnchor`: `xdr:pos` and `xdr:ext` taken directly (EMU/12700), relative to the sheet origin.
- The resulting `frameRect` is mapped through pagination (§6) to page coordinates; drawings paint in layer 7 of §12 and are clipped to the page body rect. `@editAs` has no print semantics and is ignored.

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
| F-LAY-headings | Printed row/col headings | M4 |
| F-LAY-halign | general/left/center/right alignment | M1 |
| F-LAY-halign-fill | Fill alignment | M1 |
| F-LAY-halign-cc | Center-continuous alignment | M1 |
| F-LAY-halign-justify | Justify/distributed (horizontal & vertical) | M4 |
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
| F-LAY-hf-picture | `&G` header/footer pictures | M4 |
| F-LAY-hf-path | `&Z` path field | M4 |
| F-LAY-print-errors | `pageSetup/@errors` display | M1 |
| F-LAY-bw-draft | blackAndWhite / draft options | M5 |
| F-LAY-comments-print | Printed cell comments (`cellComments` ≠ none) | M6 |
| F-LAY-background | Sheet background image (detected, never printed) | M1 |
| F-LAY-chartsheet | Chartsheet single-page print | M1S |

## Warning codes

| Code | Severity | Message template | When |
|---|---|---|---|
| W3001 | warn | `Unknown paperSize {code}; Letter substituted` | §5.1 unknown code, no explicit dimensions |
| W3002 | info | `scale {value} outside 10–400; clamped to {clamped}` | §5.3 step 1 |
| W3003 | warn | `Column {col} ({pt} pt) exceeds printable width; clipped` | §6.3 step 4 |
| W3004 | warn | `Row {row} ({pt} pt) exceeds printable height; clipped` | §6.3 step 4 (rows) |
| W3005 | info | `Manual page breaks ignored (fit-to-page active)` | §5.3 step 3 |
| W3006 | warn | `Print area '{ref}' invalid; used range substituted` | §4.1 |
| W3007 | warn | `Row/column headings printing not supported until M4` | §7 |
| W3008 | warn | `Header/footer picture (&G) not rendered until M4` | §11.2 |
| W3009 | info | `alignWithMargins=false treated as true (OPEN-6)` | §11.4 |
| W3010 | warn | `Alignment '{align}' approximated as '{fallback}' until M4` | §8.2/§8.3 |
| W3011 | info | `Shrink-to-fit floor reached in {ref}; text clipped` | §8.7 step 4 |
| W3012 | warn | `Print titles '{ref}' invalid; ignored` | §6.1 |
| W3013 | info | `Merged range {ref} crosses a page break; drawn clipped per page` | §8.9 |
| W3014 | warn | `Fit-to-page target {fw}x{fh} unreachable at 10%; emitting {nx}x{ny} pages` | §5.3 step 7 |
| W3015 | info | `Sheet background image not printed (matches Excel)` | §10 |
| W3016 | warn | `cellComments='{value}' not supported until M6; comments not printed` | §5.5 |
| W3017 | info | `{count} rotated text runs emitted as outlines; not text-extractable` | §8.6 step 5, once per sheet |
| W3018 | info | `{option} print option ignored until M5` | §5.5 blackAndWhite/draft |
| W3019 | warn | `Unparseable header/footer sequence '{seq}' rendered literally` | §11.1 step 6/8 |
| W3020 | warn | `&Z path field rendered empty until M4` | §11.2 |
| W3021 | info | `Sheet '{name}' has no printable content; skipped` | §4.2, and §4.1 when every whole-axis member of a print area intersects to nothing |

Severity `warn` rows above whose feature occurrence is `unsupported` participate in exit code 2 per FS-10 §4; `approximated` + warn → exit 1.

## Fixtures

All under `spec/fixtures/LAY/<id>/` with `input.xlsx`, `README.md`, and golden `expected.ir.json` (canonical serializer, FS-08 §6) unless marked *assertions* (targeted asserts instead of full golden).

**The golden debt this section used to record is closed (RE-657).** `col-width-mdw`, `col-default-base`, `col-default-explicit`, `col-hidden-outline` and `row-heights` landed with §2 and §3.1 (RE-609), which produces a `SheetGrid` and no pages — so there was no display list for a golden to be of, and their expectations were targeted assertions over that grid, deferred rather than waived. §8.1–§8.4's cell content (RE-622) filled layer 6, and §12's page assembly (RE-657) swept the directory: every row of the table below now carries `expected.ir.json` except the three marked *assertions*, and `LayGoldenTests` enforces exactly that correspondence — a directory with no golden is a finding unless its row carries the marker, and a row that carries the marker and a golden is a stale row. So the gap this paragraph used to keep visible is now held by a test rather than by prose, and the exemptions are stated in the table itself: two report-only constructs (`background-image`, `grid-color`), one tolerance (`row-auto-metrics`), and the four FS-10 §2 sheet-export rows RE-1152 added, whose expectations are file names, page counts and two documents compared against each other — none of which a byte comparison against one committed display list can carry.

**Two goldens in the table are height-fragile, and they are named here.** §3.2's auto row height is provisional under **OPEN-3** (step 4's padding), so a golden encoding a row §3.2 *grew* is re-baselined on the day that row closes — for a reason that is not a change to the section the fixture exists for. Exactly three rows record an `F-LAY-row-auto` occurrence, and the distinction that matters is whether the row also carries a golden: `indent-units` (one grown row, `Indent!A3:E3`) and `spill` (one, `Edges!A7:J7`) **do**, so both bake one §3.2-computed height — step 4's padding included — into committed bytes; `row-auto-metrics` records 41 and carries no golden, so it has nothing to re-baseline, which is the same tolerance argument that waived it. Every other row's heights are a stated `@ht` (§3.1) or the sheet default, including all twelve RE-657 wrote or regenerated (eleven new, plus `gridlines-print`).

That is a claim about 43 directories, so it is **held by a test rather than by prose**: `LayGoldenTests` runs every fixture and asserts that it records an `F-LAY-row-auto` occurrence if and only if it is one of those three, each with its reason. A fixture that starts growing a row fails it, and so does an allow-list entry that stops — the same two directions the golden/*(assertions)* correspondence above is checked in, and for the same reason: this section has just retired one prose universal over the directory listing and should not introduce another.

| Fixture id | Exercises | Key assertions |
|---|---|---|
| col-width-mdw | §2.2 formula, Calibri 11 | width 10.7109375 → 75 px → 56.25 pt exactly |
| col-default-base | §2.3 absence path | no defaultColWidth → 64 px → 48 pt columns |
| col-default-explicit | §2.3 presence path | defaultColWidth 10 → 70 px → 52.5 pt |
| col-hidden-outline | §2.4, collapse | hidden + collapsed-group cols are 0 pt; pagination unaffected |
| row-heights | §3.1 | ht honored; customHeight never grows; zeroHeight default-hidden |
| row-auto-metrics *(assertions)* | §3.2, OPEN-3 discovery | wrapped 3-line cell grows row to 3×lineHeight+pad ±0.75 pt; merged cell does NOT grow; shrink-to-fit and spill move no row; `@customHeight` is used exactly; §8.6's `h′` and `clusters × lineHeight` reach §3.2; pagination is charged the grown heights. The golden is **waived**, not deferred: step 4 is provisional under OPEN-3 and this row's expectation is a tolerance, which a byte comparison cannot carry |
| used-range-trim | §4.2 | style-only fills extend range; font-only styling does not; leading empty rows trimmed |
| used-range-cf | §4.2(d), OPEN-23 | a CF-painted blank cell extends the range and a font-only dxf does not; the rectangle differs between the two implementations of the facets seam |
| print-area-multi | §4.1 | two ranges → pages concatenated in listed order; no trimming inside explicit area |
| print-area-whole-column | §4.1's whole-axis rule, OPEN-48 | `Columns!$A:$H` over cells spanning rows 4–43 and columns B–D prints `A4:H43` — both corners of the *rows* met with FS-01 §3's used range, and all eight stated columns kept though five hold nothing; `Rows!$3:$9` over cells spanning columns C–F and rows 5–6 prints `C3:F9`, the same rule transposed. One page each, so a clip written for one axis only, or one that met the stated axis too, moves a golden |
| paper-orientation | §5.1–5.2 | A4 landscape pages are 841.89 × 595.28 pt; unknown code 99 → Letter + W3001 |
| fit-to-width | §5.3 | fitToWidth=1,fitToHeight=0 → 1 strip; scale = largest passing integer; manual breaks ignored + W3005 |
| scale-clamp | §5.3 | scale=500 → 400 + W3002 |
| titles-repeat | §6.1 | rows 1–2 repeat on pages 2+; page-1 no duplication; titles reduce body budget |
| manual-breaks | §6.2 | brk id=10 → last row of page 1 is row 10; non-manual brk ignored |
| pagination-basic | §6.3 | break falls before overflowing column; hidden cols contribute 0 |
| oversize-column | §6.3 step 4 | 800-pt column on A4 portrait → own strip + W3003, clipped |
| page-order | §6.4 | same grid emitted in both orders; page sequence differs as specified |
| centering | §6.5 | hCentered block x-offset = (printableW − blockW)/2 |
| gridlines-print | §7 | line ops only inside used range; none where borders/fills sit; color = constant |
| halign-general | §8.2 | text left, number right, bool/error centered (uses FS-02 classification) |
| halign-fill | §8.2, OPEN-8 | 3 whole copies drawn, no partial; k=0 → nothing |
| center-continuous | §8.2, OPEN-15 | text centered across 3-cell run; blocked by non-empty cell |
| indent-units | §8.4, OPEN-2 discovery | indent 1..5 across 3 fonts; measured offsets encode the constant |
| wrap-greedy | §8.5 step 2, OPEN-40 | UAX-14 breaks; hard LF honored; long unbreakable token overflows+clips; indent narrows the filled width; justify/distributed fill without stating `wrapText` |
| wrap-hard-lf | §8.5 step 1, OPEN-7 probe | hard LF divides with `wrapText` set and cleared; empty line occupies the block; every cell of the page fits, so none carries §8.10's wrapper |
| wrap-dictionary-script | §8.5's closing paragraph, FS-06 OPEN-16 (b) probe | four Thai words as one break unit — placed alone, overflowing, clipped — and the same four spaced, divided only at the spaces: `F-TXT-linebreak` `approximated` at those two cells and no other, the `detail` naming `Thai`, no `W3xxx`. Two controls carry the conjunction: a Thai word that fits its column and Latin prose the fill divided, neither of which reports. `F-LAY-wrap` stays one `rendered` row throughout |
| rotation-45 | §8.6 steps 1–5 | the signed-angle mapping at `@textRotation` 45/90/91/180; bbox math: w′/h′ per the formulas, exact side swap at both quarter turns; `h′` published to §3.2; step 5's emission — each of the five angled cells' runs is a `nonzero` `fillPath` in the text colour and only the unrotated control `A1` is still a `text` op, six paths over five cells because `A2`'s hard break makes it two runs. Every angled cell `F-LAY-rotation` `rendered`; one **W3017** for the sheet, count **6**; every turned box inside its own cell, so the page carries no §8.10 wrapper |
| rotation-wrap | §8.6 step 1 and step 4, OPEN-11 probe | rotation 45 + `wrapText=1` + long text + fixed row height: the soft fill is suppressed, the cell is emitted as one overflowing run and earns no `F-LAY-wrap` entry; the unrotated control beside it, same text and same wrap, is divided by step 2 into three lines that fit and earns `rendered`. Step 4's clip at its extreme — the turned box is 185 pt square in a 60 pt row that `customHeight="1"` forbids growing, so §8.10's wrapper is owed and leaves **none** of the cell's ink: the run travels along the box's anti-diagonal from a corner some 125 pt below the row, so it never enters the cell and the clip rect is disjoint from it (measured, §8.6 step 4's paragraph). One **W3017**, count **1** |
| rotation-stacked | §8.6 stacked, FS-06 §8 | one upright text op per grapheme cluster, vertical pitch = lineHeight and every baseline `first + k × pitch`; each cluster centred on the stack axis by its own advance; `e` + U+0301 + `x` drawing **two** ops from three code units; §8.2's three edges, §8.3's three placements and §8.4's indent applied to the column; `clusters × lineHeight` published to §3.2. Second sheet: FS-06 §8's rules as `fillRect`s after the runs they cross — spanning `wRun` for single and strike, `wIn − indent` for `singleAccounting`, one per line for a wrapped cell and one per cluster for a stacked one |
| shrink-to-fit | §8.7, OPEN-4 discovery | shrunk size quantized to 0.25 pt; floor behavior + W3011 |
| spill | §8.8 | left/center/right spill directions; blocked by value cell; number never spills (hash rule) |
| merged-layout | §8.9 | union rect; anchor content; break-crossing merge clipped per page + W3013 |
| border-conflict | §9.1, OPEN-9 discovery | 14×14 conflict grid; each edge drawn once with §9.1 winner |
| background-image *(assertions)* | §10 | a sheet stating `picture` → exactly one W3015 (info) + one `F-LAY-background` (`skipped`); a sheet stating none → neither |
| hf-field-codes | §11.1–11.2 | every M1 code expands; && literal; &12 sizes; toggles nest |
| hf-variants | §11.3 | differentFirst + differentOddEven selection by logical page parity |
| hf-align-margins | §11.4, OPEN-6 discovery | asymmetric margins; measure Excel's header x-extent |
| grid-color *(assertions)* | §7, OPEN-5 discovery | Excel print-to-PDF sampled for gridline RGB + width |
| cli-split-sheets *(assertions)* | FS-10 §2's `--split-sheets`, and its composition with `--format png` | one document per selected sheet under `{stem}-{NN}-{sheet}`, named by the **workbook's** index; one report whose `pages.count` is the sum and whose `sheets[].output` names each file; four pairings refused (`-o -`, `--pages`, `--emit-ir`, a piped input); a deterministic split's documents carry four different `/ID`s (FS-10 OPEN-26). The golden is **waived**: this row's expectation is a set of file names and a report, and the fixture's workbook is a byte copy of `paper-orientation`, whose own golden already pins the display list these documents are slices of |
| cli-active-sheet *(assertions)* | FS-10 §2's `--active-sheet` over a workbook whose `@activeTab` is 1 | exactly the `@activeTab` sheet prints and the default selection still prints all three; `--active-sheet --sheets` is exit 3 (FS-10 OPEN-24); an `@activeTab` that names no sheet is exit 3, where one naming a sheet past FS-01 OPEN-20's dropped-element gap prints it. The golden is **waived**: the expectation is *which sheet* printed, which `sheets[].printed` carries and a display list restates |
| cli-range-override *(assertions)* | FS-10 §2's `--range` against a sheet declaring its own §4.1 print area | the flag's rectangle prints and the file's does not (5 pages, where ignoring it is 1 and unioning it is 6); repeated occurrences union in the order typed; the qualifier selects, unlike a stored area's (**OPEN-21**); an override for an unselected sheet is inert. The golden is **waived**: the expectation is a page *count* that separates three readings, and a byte comparison cannot state which of the three it failed |
| hidden-sheet-selection *(assertions)* | FS-10 §2's `--sheets` over hidden and very-hidden sheets — ~~OPEN-18~~'s own fixture | a named hidden or very-hidden sheet **prints**, and its `sheets[]` row reads `hidden: true` with `printed: true`; one the selection does not name still prints nothing; the default selection skips both; two orders of one selection lay out one document (**OPEN-18(b)**). The golden is **waived**: (b)'s claim is that two *runs* agree, which is a comparison of two documents rather than of one against committed bytes |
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
| OPEN-1 | MDW calibration for non-Calibri Normal fonts (GDI hinting vs HarfBuzz ±1 px) | Collect Excel-written files with Normal = Arial 10, Times 12, Aptos 11, Calibri 11 (+bold variants); derive Excel's MDW from stored widths of known-char columns; diff against §2.1 step 3; extend the calibration table |
| OPEN-2 | Exact width of one indent unit | Fixture LAY/indent-units: Excel-print to PDF, measure text x-offsets for indent 1..5 across fonts/sizes; encode the constant (candidate hypotheses: 2× space advance; 3× space advance; MDW-based) |
| OPEN-3 | Auto row height: exact line-height formula, padding, rounding; and validation of the "stored ht as minimum" trust rule | Fixture LAY/row-auto-metrics grid (fonts × sizes × 1–4 lines), compare Excel-printed row extents; also run generator-written corpus (no `@ht`) through Excel and diff. **§3.2 step 4's padding is FS-06 §5's `ROW_PADDING_PX` in this module's units** (`1.5` pt = 2 px), so the two rows share evidence and want closing in one edit: FS-06 OPEN-2's oracle sweep (RE-479) is tabled in [`docs/internal/oracle-probes/FS-06-open-2-row-padding.md`](../internal/oracle-probes/FS-06-open-2-row-padding.md) and bears directly here. It found (a) that Excel stores a whole number of **device** pixels at the host display's DPI, so a padding fitted on readings from a scaled display encodes that display — the sweep box was at 168 dpi and its Calibri 11 pt reading is 14.6 pt, not the 15.0 this module's §3.1 states; and (b) that Excel gives Arial and Times New Roman different heights although FS-06 §5 derives one line height for both, so no additive padding — here or there — can be exact across families. Step 4 stays as written and stays provisional; a refit must move both modules together. |
| OPEN-4 | Shrink-to-fit minimum size and step quantization | Fixture LAY/shrink-to-fit: very long strings in 30/20/10 px cells; measure rendered glyph sizes in Excel PDF output |
| OPEN-5 | Printed gridline RGB and stroke width | Fixture LAY/grid-color: print to PDF from Excel, sample stroke color/width objects |
| OPEN-6 | `alignWithMargins=0` true semantics | Fixture LAY/hf-align-margins: asymmetric margins (0.3/1.5 in), toggle attribute, measure header section x-positions in Excel output |
| OPEN-7 | Hard LF when `wrapText=0` — does Excel break the line? | Fixture: Alt+Enter text, wrap cleared; observe Excel print; encode |
| OPEN-8 | `fill` alignment: whole copies only, or clipped partial final copy? Behaviour when one copy doesn't fit | Fixture LAY/halign-fill with widths between k and k+1 copies |
| OPEN-9 | Border precedence: verify §9.1 rank order and Excel's equal-rank tie-break | Fixture LAY/border-conflict: 14×14 grid of adjacent conflicting borders, zoomed print comparison |
| OPEN-10 | Exact dash patterns (px on/off) for the 8 dashed styles + slantDashDot's slant | Zoomed Excel print-to-PDF sampling per style; replace §9.2 provisional arrays |
| OPEN-11 | Rotated text interactions: soft wrap suppressed? overhang/clipping at cell bounds? | Fixture LAY/rotation-wrap: rotation 45 with wrapText=1, long text, fixed row height |
| OPEN-12 | Keep fillPath flattening for rotated runs vs propose `rotate` op in IR 1.1 (with FS-08) | Measure corpus PDF size + extractability impact of outline flattening; joint decision with FS-08 before M4. **Flattening is what is implemented** (§8.6 step 5), and the size half of the discovery task now has its first measurement: emitting `LAY/rotation-45`'s five angled cells as outlines took its canonical IR from **8 401 to 252 913 bytes** and `LAY/rotation-wrap`'s single angled cell took its own from **17 466 to 307 220** — 239 path segments for one seven-letter word at 11 pt, 1 375 for one long line. The extractability half needs no measurement: an outline carries no text, so a turned cell is absent from the PDF text layer by construction, which is what **W3017** tells the reader. Neither number closes the row — the decision is FS-08's too and is due before M4 — but a `rotate` op would trade a two-order-of-magnitude IR growth on rotated cells for one FS-08 §3.1 op, and that is the trade to weigh. **Nothing here anticipates it:** no IR op was added, `Rendlio.Ir` is untouched, and the nine-op set stays frozen. |
| OPEN-13 | Default header/footer font family & size when the string sets none | Fixture: bare `&P` header across workbooks with different Normal fonts; measure Excel output glyph sizes |
| OPEN-14 | `&K` theme-color syntax exact grammar | Author theme-colored header in Excel UI; inspect stored string; encode grammar |
| OPEN-15 | centerContinuous run membership: must run cells be value-empty? do style-only cells qualify? does it extend left? | Fixture LAY/center-continuous variants; observe Excel print |
| OPEN-16 | §5.1's override is stated for `@paperWidth`/`@paperHeight` **both present**, and the section gives no rule for a pair that is half-stated, or whose value is not a readable `ST_PositiveUniversalMeasure` (unknown suffix, no suffix, a sign or exponent, or a magnitude of zero). Implemented: such a pair reads as **not stated**, so `@paperSize` governs and its own unknown-code rule (Letter + `W3001`) still decides the outcome. No new warning code, because the sheet is then in exactly the state §5.1's "unknown code without explicit dimensions" branch already describes. | Author one workbook per shape (`210xx`, `210`, `-5mm`, `1e2mm`, `0mm`, a width with no height) directly in the XML; open each in Excel and print to PDF; measure the page box against Letter and against the stated `@paperSize`. If Excel refuses a shape outright, the row closes as "out of contract, the code governs" and the fixture declares the refusal per `spec/fixtures/README.md` §1. |
| OPEN-17 | An enumerated print attribute carrying a value outside its declared set — `pageSetup/@orientation` (§5.2), `@errors` (§5.5), `@pageOrder` (§6.4). FS-01 §4.10 carries all three as raw strings precisely because "FS-03 §5.2 owns the value set … and therefore what a value outside the set means", and this document states no rule. Implemented: the schema's own default for each — `portrait`, `displayed`, `downThenOver` — with no report entry, because the value names no behaviour to approximate and the W3xxx table has no code for it (adding one would be an FS change, not an implementation choice). | Author each attribute with an out-of-set value; observe whether Excel opens the file, and if it does, which member it prints as. Then either state the defaults in §5.2/§5.5/§6.4, or add a code to the table if the silence turns out to hide a real deviation. |
| OPEN-18 | §5.4's Normal preset is keyed on the **element** ("if the element is absent"), and the section states nothing for a `pageMargins` that is present with only some of its six attributes. Implemented: the preset is applied **per attribute**, so a `pageMargins` stating only `@left` takes the preset for the other five. | Not a probe: the shape is out of contract in both directions — each of the six attributes is individually required, measured in the unpublished oracle-probe record FS-01-merged-overlap-and-print-settings-refusals §3, and Excel refuses such a file. So the discovery is a wording change agreed with the FS-03 owner: state the per-attribute reading in §5.4, or state the whole-element fallback instead. |
| OPEN-19 | The feature status a `pageSetup/@blackAndWhite`/`@draft` occurrence carries. §5.5 names one explicitly for the row above it ("feature `F-LAY-comments-print` `unsupported`") and names none here, giving only "ignored with `W3018` info". Implemented: **`approximated`** on `F-LAY-bw-draft` — FS-09 §3's definition fits ("rendered, but a documented deviation applies": the page is drawn in colour, with its drawings, where the file asked for grayscale or a draft), and it is the reading the row's `info` severity implies beside the `warn` the comments row takes. FS-01 **OPEN-25** is the same question answered for the sibling id. | Decide with the FS-03 owner and state the status in §5.5's row, as the `cellComments` row already does. The exit code turns on it and severity does not: FS-09 §4 makes any `unsupported` occurrence exit 2 whatever the warning's severity, while `approximated` is exit 1. |
| OPEN-20 | §4.2(b) is stated over `patternType` and a `gradientFill` states none: does a gradient-filled cell with no value extend the used range? | Author a sheet whose only content beyond a small data block is one gradient-filled empty cell, print it from Excel and read whether that cell's row and column are inside the printed range; repeat with a `gradientFill` that declares no usable stop. The implemented reading is "the fill paints something at M1" — §4.2(b) verbatim for a `patternFill`, since FS-01 §6.5 gives every pattern but `none` a colour and `none` none, and for a gradient it keeps a cell whose colour would otherwise be trimmed away. Both directions are wrong for some file and only one of them loses paint. A measurement that disagrees moves one arm of `PrintRegions.StatesAFill` |
| OPEN-21 | §4.1 selects `_xlnm.Print_Area` by `@localSheetId` and says nothing about a value whose sheet qualifier names a *different* sheet: is such an area honoured against this sheet's grid, treated as `W3006` malformed, or ignored? | Author a workbook, then edit `xl/workbook.xml` by hand so Sheet2's `_xlnm.Print_Area` reads `'Sheet1'!$A$1:$B$2`; open in Excel, print Sheet2 and read which rectangle came out — and whether Excel repairs the file on open, which would answer it a fourth way. Repeat with the qualifier naming a sheet that does not exist. The implemented reading is "the qualifier is ignored and the rectangle is applied to this sheet's grid" — FS-01 §4.6 parses it and declines to resolve it, and this is the only arm that needs no rule §4.1 does not state. A measurement that disagrees moves `PrintRegions.ExplicitAreas`, and the `W3006` answer moves it into `PrintNames` instead |
| OPEN-22 | §4.2(a) hangs "non-empty" on rich text alone, so a **cached empty string** (`t="str"` with an empty `<v>`, which `=IF(A1="","",…)` writes constantly) is inside "a cached value" and outside "non-empty rich text": does it extend the used range? | Author a sheet with a small data block and one far-away cell holding `=IF(A1="","","")`, print it from Excel and read whether that cell's row and column are inside the printed range; repeat with a shared-string entry of `""` and with an empty inline `<is><t/></is>`, which the model cannot tell apart (FS-01 §4.3) and which therefore have to be answered together. The implemented reading is "non-empty applies to every text cell", so none of the three is significant on its own. A measurement that disagrees moves the `CellValue.Text` arm of `PrintRegions.HasContent` |
| OPEN-23 | §4.2(d) states which cells conditional formatting makes significant and **not which cells it is evaluated over**, and the two are different questions the moment a rule's `@sqref` runs past the sheet's content — FS-01 §4.6 expands a bare `A:C` to rows 1–1 048 576, and FS-04's **W2509** ("whole-column CF range evaluated over rendered cells only") shows the CF module expecting that shape to arrive. Read literally, a `containsBlanks` rule over one whole column with a fill dxf makes every one of those 1 048 576 cells significant, and the printed range becomes a column of blank pages — the explosion this very section's row/column carve-out exists to stop, reached by a different clause. Note that the *other* half of the apparent circularity is already settled and is **not** what this row asks: FS-04 §4 states in its own text that a rule's statistics are intersected with FS-01 §3's used range "and not FS-03 §4.2's trimmed print range", so evaluation is a function of the model alone, (d) reads its output, and neither pass waits on the other. Implemented: (d) is evaluated over **the rules' ranges intersected with FS-01 §3's used range** — the extent the sheet's cells span. It is the clip FS-04 §4 already applies to the same rules for the same reason, it is the only candidate that is a function of the input alone, and it leaves a CF-painted cell able to extend the range wherever the sheet has cells (`LAY/used-range-cf`). No report entry: under this reading the rectangle is faithful rather than approximated, the W3xxx table has no code for it, and adding one would be an FS change rather than an implementation choice — the same disposition **OPEN-17** takes. A consequence worth stating, because FS-04 §8 does not contemplate this pass: (d)'s walk spends the same **per-sheet** evaluation budget §8 gives §7's. That budget bounds the cells the walk *evaluates* and not the walk itself — a cell the sweep can skip without evaluating skips the charge with it, so a sweep that skips one row or one column at a time does work no cap meters, and an `@sqref` restating one area N times cost N times its extent in unmetered iterations for N charges. Both loops therefore leave a covered run in a single step, which makes the work the budget plus one step per area the sheet's own `@sqref`s declare — and nothing about what those areas cover. | Author one workbook per arm and print each from Excel: a small data block plus (i) a `containsBlanks` rule with a fill dxf whose `@sqref` is one whole column, (ii) the same rule whose `@sqref` ends a few rows past the last cell, and (iii) the same rule ending a few rows *before* it. Read the printed page count and the printed extent of each. (i) separates the two readings outright — unclipped it is ~65 000 pages and clipped it is one; (ii) says whether Excel's own trimming stops at the last cell or at the end of the `@sqref`. If Excel prints past the extent, the clip moves to whatever bound (ii) measures and `CfPaintedBounds.Clip` is the one arm that changes; if it does not, this row closes as measured and the sentence goes into §4.2(d). Cross-referenced from FS-04 §4, which owns the other used range. |
| OPEN-24 | §6.2 reads a break's position off `brk/@id` and states no rule for a `brk` that carries no `@id` — the attribute is schema-required, so the element is out of contract. Implemented: an element that states no position is not a break and is dropped, with no report entry, because the W3xxx table has no code for it and adding one is an FS change rather than an implementation choice (OPEN-17's disposition). `ManualBreaks.After` is the one arm a ruling moves. | Author a workbook whose `rowBreaks` holds one `brk` with `@man="1"` and no `@id`; open it in Excel and print to PDF; read whether Excel repairs the file, drops the break, or places it somewhere. A placement moves `ManualBreaks.After`; a repair closes the row as "out of contract, dropped". |
| OPEN-25 | §6.3 step 1 runs over hidden columns and rows, "which simply add 0", so a strip or band can consist of zero-extent entries alone: the hidden columns after an oversized column at the area's right edge (step 4 gives the oversized column its own strip and step 3 opens the next at the first hidden one), or a print area that covers hidden columns only. Read verbatim the algorithm emits that strip and §6.4 emits a blank page for it. Implemented: verbatim — the page is emitted, with no report entry, since no code describes it. | Author two workbooks — a print area over hidden columns only, and an 800-pt column followed by two hidden columns at the area's right edge — print each from Excel and count the pages. If Excel prints no page for a zero-extent strip, step 3 gains a clause and `PaginationAxis` skips such a strip; if it does print one, the row closes as verbatim. |
| OPEN-26 | §5.3 step 5 calls `CountColStrips(s)` "monotone non-increasing in s, so binary-search the largest satisfying value". The direction is reversed — a larger `s` is a smaller budget and cuts more strips, so the count is non-*decreasing* in `s`, and it is the predicate `Count(s) ≤ fw` that is monotone — and the premise holds only while the title extent fits the budget: where the title columns or rows alone exceed `printable/(s/100)`, a strip that starts inside the titles pays nothing while one that starts after them pays all of them, and `PaginationAxisTests` pins a case where the larger budget cuts more strips. A second shape the premise fails in, measured by the fit child in `PaginationAxisTests`: an area that **starts before** its title band. There a strip beginning inside the titles pays nothing while one beginning after them pays all of them, so a larger budget can carry strip 1 past the band and make strip 2 pay a deduction it did not pay under the smaller one — **two** strips at budget 100 and **three** at 110, with a 60 pt band that fits either several times over, so this shape is not covered by the counterexample above and a regime test that asked only whether the titles fit would admit it. Step 7's parenthetical is the same premise again: "only possible when step 5/6 flagged" assumes `Count(min(sX, sY)) ≤ fw` whenever `Count(sX) ≤ fw`, which is monotonicity, and outside the regime `min(sX, sY)` can exceed a target neither step flagged. Implemented: **disposition (a)**, by `FitScale`, which the fit child has landed. `PaginationAxis.Count` is exact and pure at every `s`; the search binary-searches only where the summed count is provably monotone on every axis — no titles; a band the area starts *after*, where every strip pays the same deduction; or a band beginning at or before the area's first entry whose extent fits the budget at 100 %, hence at every smaller `s`, so strip 1 always carries the whole band and every later strip pays it — and scans the 91 candidates everywhere else, which is step 5's definition rather than an approximation of it. `FitScaleTests` holds the two to the same answer on every grid it builds. Step 7's drop to 10 runs where its parenthetical does not hold, and the "either axis still exceeds its limit" test that decides W3014 is read off the counts **at 10** rather than at `min(sX, sY)` — because the drop can land inside both targets, and a warn reading "target 2x1 unreachable at 10%; emitting 1x1 pages" would be contradicted by its own numbers and would grade `F-LAY-fit` `approximated` over a faithful page count. `FitScaleTests` constructs that corner. | Not an Excel question, and the two rulings left are wording. First: step 5's direction is stated backwards and the regime clause it needs — the band begins at or before the area's first entry, and its extent fits the budget at `s = 100` — is not in the step at all; the owner either writes both into step 5 or states the scan outright, which is exact and costs `CountColStrips` 91 times. Second: step 7's parenthetical is false outside that regime, so the owner either deletes it — and states which scale the W3014 test is read at, the implemented reading being the emitted one — or replaces steps 5–7 with a joint search for the largest `s` meeting both targets, which is the exact generalisation. Nothing implements that reading, and no behaviour above changes if the owner only fixes the prose. |
| OPEN-27 | §6.5 translates the content block so it is centered inside the printable body and states nothing for a block wider or taller than the body, which only an oversized column or row (§6.3 step 4) produces: the literal translation is negative and moves the block's left or top edge off the body, discarding the start of the very column §6.6 says is "clipped at the page edge". Implemented: the offset is floored at zero, so an oversized strip or band is anchored at the body's near edge and clipped at the far one (§6.6's reading); no report entry beyond step 4's own W3003/W3004. | Author a workbook with `horizontalCentered="1"` and one 800-pt column on A4 portrait; print from Excel and read whether the column's left edge sits at the left margin or is cut. A cut edge removes `PageGeometry.Place`'s floor. |
| OPEN-28 | §5.4 states the printable body as `[left, pageW − right]` and `[top, pageH − bottom]` and states nothing for margins whose sum exceeds the page — `xsd:double` admits them and no reader rejects them — which makes the body a negative rectangle and every §6.3 budget negative. Implemented: both printable extents are floored at zero, so the body clip is empty, every column and row **of non-zero extent** is §6.3 step 4's own strip or band and raises W3003/W3004 once; no code of its own (OPEN-17's disposition). The qualifier is not a second decision — step 4's test is `extent > avail + EPS`, and a hidden column or a `zeroHeight` row has extent 0, which is not greater than 0.005 however small the budget — so consecutive zero-extent entries share a strip and are not warned about. A print area over hidden columns only is therefore **one** blank page here and not one per column, which is the same answer OPEN-25 reaches from the other side. | Author a workbook with `pageMargins left="5" right="5"` (inches) on A4 portrait; open it in Excel and print to PDF; read whether Excel refuses the margins, clamps them, or prints one empty page per cell. A clamp moves `PageGeometry.PrintableWidthPt` and its height twin to the same clamp; a refusal closes the row as out of contract. |
| OPEN-29 | **§8.9's merged-range border rule is named in two documents and stated in neither, and its diagonal half is not stated at all.** §8.9 says "the range perimeter takes the border resolved per FS-01's merged-range rule", while FS-01 §6.6 hands "merge-range edge composition" back to this module and FS-01 §4.7 says only that "border edges are composed by the layout module" — so the cross-reference names a rule FS-01 does not carry. Implemented: the **anchor's four sides are the union's four sides**, which is the composition of the two rules the documents do state (FS-01 §4.7: "the top-left (anchor) cell supplies value and xf"; §8.9: "the anchor's effective fill paints the whole union rect"), with §8.9's other half verbatim — interior edges declare nothing. A cell outside the range still competes for a perimeter edge under §9.1, so this is a mapping and not an override. The **diagonal** is the second half: §9.3 step 4 makes diagonals "per-cell, no conflict … across the cell rect corners" and §8.9's border sentence covers the perimeter and the interior edges only, so a `diagonal` declared on a merged range is drawn per member cell across that member's own rect rather than once across the union — which for a range formatted through the Excel UI, where every member carries the anchor's `@s`, is one diagonal per member. Both readings are `BorderLayer`'s and each is one expression. | Author one workbook per half and print each from Excel. Perimeter: a 3×3 merge whose anchor states four different edge styles and whose eight non-anchor members state four others, inside a 5×5 block whose surrounding cells state a fifth — then read which style each of the twelve perimeter edges came out as, and whether any interior edge printed at all. Diagonal: the same merge with `diagonalDown="1"` and a `diagonal` style, read as one line corner to corner of the union or as nine. A perimeter answer that is not the anchor's moves the mapping in `BorderLayer.PagePass.EdgesAt`; a union diagonal moves `BorderLayer.PagePass.Diagonals` and needs union geometry from §8.9's own child, so the two want closing together. Then state both in §8.9 and delete the FS-01 cross-reference, or state the rule in FS-01 §6.6 and keep it. |
| OPEN-30 | **The title band a page repeats is painted by layer 6 and by no other §12 layer.** §6.1 repeats the title rows and columns on pages 2+ and §6.5's content block reserves their extent, so the band occupies page space; and every *other* body layer of §12 is scoped to "the page slice" — layer 2's gridlines over §7's "page slice of the trimmed used range", layer 3's "cell fills, row-major over the page slice", §9.3 step 1's edge grids over "(r1..r2, c1..c2)" — where `PageSlice`'s `R1..R2`/`C1..C2` exclude the repeated titles by construction (its own member docs say so). **Layer 6 is not one of them, and never was:** §12 words it "in row-major cell order" with no slice qualifier, §8 states its rules per cell rather than per slice, and §6.1 says the title rows *print*. Implemented that way (RE-622) — the content pass walks the repeated band before the body slice, which `LAY/titles-repeat`'s golden shows: its pages 2 and 3 carry both title rows' text at page 1's x. So the band's **text** repeats and a fill, a gridline or a border a title cell declares does not repeat with it. What is not done is widening the slice-scoped layers' grids to the union of the band and the slice: that contradicts §9.3 step 1's stated dimensions and would have to be invented for five layers at once. No report entry: the W3xxx table has no code for it and adding one is an FS change rather than an implementation choice (OPEN-17's disposition), and what is left of the gap belongs to §12 as a whole rather than to any one layer. | Not an Excel question — Excel plainly prints the repeated titles, which is what §6.1 is for. What is left is a wording decision for the FS-03 owner, and only for the body layers other than 6: either scope them to the union of the repeated title band and the body slice, restating §9.3 step 1's two grid dimensions over that union, or add a layer of its own for the band. Layer 6 needs no ruling — its own line already admits the band — but §12's line 3 and §9.3 step 1 still say "page slice", so a title cell's fill and its border stay unpainted on a page that repeats it until one of the two is written. The child that lands §12's assembly implements whichever is ruled and cites this row; `LAY/titles-repeat`'s README states which half of the band its golden shows. |
| OPEN-31 | **§9.2 states `double`'s offset magnitude and no axis, and a diagonal is along neither axis.** §9.2 makes `double` "two 0.75 pt lines with a 0.75 pt gap, centered on the edge (offsets ±0.75 pt)"; every edge §9.3 steps 1–3 draws is axis-aligned, so the offset axis is implied by the edge's own direction. §9.3 step 4's diagonals are "across the cell rect corners" and are along neither axis, so for a cell declaring `diagonal` at style `double` the section states the magnitude and not the direction. Implemented on **y** — `BorderLayer.PagePass.Emit`'s reading of any segment that is not a vertical edge — so the two lines stay parallel to the diagonal and straddle it at a perpendicular separation of `0.75 × cos θ` rather than 0.75 pt. No report entry: §9.2 states the approximation it wants recorded (`slantDashDot`'s hatching) and this is a geometry gap rather than a deviation from a stated rule, and the W3xxx table has no code for it (OPEN-17's disposition). | Author a workbook with one cell at `diagonalDown="1"` and `diagonal style="double"`, on a wide short cell and again on a tall narrow one so the diagonal's angle differs, and print each from Excel; read at high zoom whether the pair's separation is constant along the line (a perpendicular offset) or constant in y (this implementation), and whether Excel draws a double diagonal as two lines at all. A perpendicular answer gives `Emit` an offset normal to the segment for the diagonal case and leaves the two edge grids alone, since for them the two readings coincide. |
| OPEN-32 | **§7's zero-extent clause reads two ways, and one of them puts a gap in the grid.** §7 closes its suppression bullet with "edges adjacent to hidden rows/cols with zero extent don't exist". Read as *an edge adjacent to a hidden entry does not exist*, a hidden row between two visible ones deletes both of the coincident edges at its y and no gridline is drawn where the two visible rows meet — while §9.3, which has no such clause, still draws a border across that same seam (`BorderLayer`'s remarks: "a hidden row between two visible ones contributes two distinct shared edges, its own top and its own bottom, at the same y and each drawn once"). Nor does §7 say whether a zero-extent neighbour's fill suppresses under rule (b): a hidden *and* filled column would, on the literal reading of "either adjacent cell has an effective fill", delete both boundaries beside it and leave no gridline where the two visible columns meet. Implemented: **an edge exists iff its own entry has extent** — a horizontal edge needs its column's width, a vertical edge its row's height — and **a suppressor has to paint ink**, so a cell with zero width or zero height suppresses nothing, and neither does a cell outside the page slice (§12 scopes layer 3 to the slice, so no fill of one lands on this page to bleed). Both coincident edges are then drawn, which is what keeps §7 and §9.3 agreeing about which seams exist. No report entry: the section states the behaviour and the W3xxx table has no code for it, which is **OPEN-17**'s disposition. `GridlinePage.Horizontal`, `GridlinePage.Vertical` and `GridlinePage.PaintsFill` are the three expressions a ruling moves. | Author a workbook with `printOptions gridLines="1"` and a small block in which one interior row and one interior column are hidden, the hidden pair carrying a fill and the rest of the block carrying none; print from Excel and read at high zoom whether a gridline is drawn where the two visible rows meet and where the two visible columns meet. Repeat with the hidden pair unfilled, which separates the two halves of the row: a gap in the *unfilled* case is the "adjacent" reading of the clause, and a gap only in the *filled* case is rule (b) reaching a cell that paints nothing. `LAY/gridlines-print`'s `Hidden` sheet is the shipped reading in both directions and its golden fails if either moves. |
| OPEN-33 | **§7 states no rule for a merged range, and one of the two halves this row was filed over turned out to be stated elsewhere.** §8.9 gives merged ranges a border sentence and a fill sentence and §7 restates neither, so this row asked (i) whether a gridline is drawn on a merged range's *interior* cell edges and (ii) whether a member cell whose own effective format states no fill counts as "having an effective fill" under rule (b). **Half (i) is closed, and it was never open**: §8.9's sentence reads "interior edges have no borders **and no gridlines**", and this row's own quotation of it elided the gridline clause — so the reading it recorded ("§7 draws on every edge with no merge carve-out, so a merged range's interior edges are drawn like any other") contradicted a rule the document states in so many words. RE-644 corrected it: an interior edge is one whose two adjacent cells belong to one and the same range, and it draws neither a border nor a gridline; a perimeter edge separates a member from a non-member and keeps both. `LAY/merged-layout` pins it on a range with a border and on one without, which is what separates this sentence from §7's own rule (a). **Half (ii) is open.** Rule (b) is read over each cell's own FS-01 §6.2 effective format (`SheetFills`), because §8.9's fill sentence is about what layer 3 *paints* and §7 asks what a cell *has*; inferring a carve-out would be inferring Excel behaviour the section does not state (CONTRIBUTING.md's first hard rule), and for a range formatted through the Excel UI — where every member carries the anchor's `@s`, as **OPEN-29** notes — it is the same answer either way. No report entry, on OPEN-17's disposition. | Author a workbook with `printOptions gridLines="1"` and a 3 × 3 merged range inside a plain block, once with no fill anywhere and once with a solid fill on the anchor alone; print each from Excel and read whether the gridlines on the range's perimeter survive in the filled case, which is what separates half (ii) from §8.9's union reading. The interior half is no longer a question — §8.9 states it — but the same print answers it as a control, and a print that drew interior gridlines inside a merged range would be a finding against §8.9 rather than against §7. Wants closing with **OPEN-29**, which is the same range measured for its borders. |
| OPEN-34 | **§7 states no coalescing and its sibling states one, so layer 2 is one `line` op per edge.** §9.3 step 3 coalesces "collinear consecutive edges with identical style+color into single `line` ops" and FS-08 §5 repeats the note on layer 5 alone ("borders (deduplicated shared edges, FS-03)"); §7 says gridlines are "drawn as `line` ops on every interior and boundary cell edge" and neither document says it anywhere for layer 2. Implemented as written — one op per surviving edge — which also makes a golden of this layer a direct reading of §7's suppression rules rather than of a run-length encoding of them. The consequence is stated rather than left to be discovered: an A4 page of default columns and rows carries about a thousand gridline ops where a coalesced layer would carry twenty-one. Not a fidelity question — every gridline is the same opaque solid stroke at the same width, so the two readings paint the same page and no report entry arises (OPEN-17's disposition) — but it is the IR every emitter downstream of FS-08 has to carry. | Not an Excel question. It is a wording decision for the FS-03 owner, taken with FS-08's: either state in §7 that layer 2 coalesces as §9.3 step 3 does and add the note to FS-08 §5's layer 2, or state that it does not and record the op-count consequence beside it. `GridlinePage`'s two callbacks are the one place a ruling moves, and `LAY/gridlines-print`'s golden is what re-records. |
| OPEN-35 | §11.2 states `&T` as "current time — deterministic: 00:00:00" and states no pattern for the time a non-deterministic run injects through FS-10's `--reference-date`; and neither `&D` nor `&T` says what to print for a reference date the workbook's date system has no serial for — before its epoch, where FS-01 §4.4's inverse returns nothing (1899 under 1900, 1903 under 1904). Implemented: both modes format `&T` through FS-02's `hh:mm:ss`, the one code that spells the deterministic pin exactly, so the two modes cannot disagree about the pattern; `&D` is FS-02's built-in 14 as §11.2 states, fed the calendar date alone because FS-02 §10.2 step 2 rounds a date-only serial to the nearer day; a date or time with no serial expands to nothing, with no report entry (OPEN-17's disposition — the table has no code for it, and the value is one the host injected). `HeaderFooterFields.TimeFormatCode` and its `Render` are the arms a ruling moves. | Author a workbook with `&D &T` in a footer; print it from desktop Excel on a rig whose regional short time is `h:mm tt`, and again where it is `HH:mm:ss`, and read which pattern the footer took — the machine's short time, a fixed one, with or without seconds. Then decide whether FS-03 pins one pattern (the reading shipped here) or declares `&T` machine-composed the way FS-02 §16.3 declares its id 21, which would owe a W3xxx row of its own. The out-of-epoch date needs no rig: it is out of contract for every workbook Excel writes, and the FS-03 owner states the fallback. |
| OPEN-36 | §11.4 states the line pitch — "lineHeight of each line's largest font" — and not where the baseline sits inside that line box, nor which run is "largest" when two share the largest size, nor what pitch a line with no run (two consecutive line breaks) takes. Implemented: baseline = the line's top + `Ascent × sizePt` of the largest run's face — FS-06 §9's own placement for a stacked line — the first run wins a tie, and an empty line takes the run state in force at its start. `HeaderFooterComposer.Shape` and `Block` are the arms. | Extend `LAY/hf-align-margins`'s rig task, which already measures header x-positions, with y readings: the baseline of `Left` on both sheets against `header + Ascent × 11` for Carlito, and a two-line left section whose first line mixes 11 pt and 20 pt runs. If the baseline is not top-plus-ascent — a line box centred on its text, or placed by descent, are the other candidates — `Shape`'s one expression moves and §11.4 gains the sentence. |
| OPEN-37 | §11.1 names the section as the unit the tokenizer fills ("switch the current section … later repeats append") and states nothing about the run state across a section switch; and its grammar has edges the nine rules do not word: an `&"…"` with no comma, with no closing quote, or with an empty family; a trailing lone `&`; both underline toggles on at once; and how far an unparseable `&K` literal (rule 6) extends. Implemented: run state is per section — a section's stream is the concatenation of its pieces and starts from the default; no comma is a family with rule 3's unknown (Regular) style; no closing quote is rule 8 with `x = "`; an empty or `-` family is the default family; a trailing `&` is dropped; both underlines on is the double rule; the `&K` literal is at most six characters and stops at the next `&` or LF, so it cannot swallow a field code. No report entry for any of them (OPEN-17's disposition); `HeaderFooterTokenizer` and `HeaderFooterComposer.RunState` are the arms. | Author one header per edge by hand (`&L&BLeft&CCenter`, `&"Arial"x`, `&"Arial,Bold`, `&",Bold"x`, `x&`, `&U&Ex`, `&KZZ&P`), open the workbook in desktop Excel, and read the header dialog and the print preview for each: whether Center is bold, which face `x` takes, whether the file is repaired on open. Each reading either confirms an arm or moves it, and the FS-03 owner words the rule. |
| OPEN-38 | §8.3 gives the content block as `lines × lineHeightPt` and the first baseline as `block top + ascent`, and names no font for either. A cell whose rich runs differ in size (FS-01 §5) has no single line height and no single ascent, so the section is silent exactly where a mixed-size line needs it. Implemented: both are the **cell font's** — the xf's `fontId` at its size — so a larger run shares the line's baseline and may overhang the block, and §8.10's clip is what keeps it inside the cell. That is the one reading §8.3's own words support, and it is not an inferred Excel behaviour; no code of its own (OPEN-17's disposition). | Author a cell whose runs are 8 pt and 24 pt under each vertical alignment, Excel-print to PDF, and read the baseline's y and the row's occupied height against the same cell set to each run's size alone. A baseline that tracks the largest run moves the ascent to `max` over the runs and the block height with it; one that tracks the cell font closes the row as implemented. |
| OPEN-39 | FS-02 §17 rule 2 computes the available content width `A` as "column width minus padding **and indent** (FS-03)", and §8.1 words both of the triggers that consume it against `wIn` alone — `> wIn + EPS` for the hash rule, `(wIn − otherContentW + EPS)` for the `*` fill — while §8.4 gives the indent a narrower job: it "reduces `wIn` for wrapping and shrink-to-fit purposes", neither of which is a §17 trigger. The two sentences disagree for a `left`- or `right`-aligned numeric cell that states an indent: under FS-02's parenthetical it hashes sooner and fills less, under §8.1's arithmetic it does neither. Implemented: **§8.1's**, on the reading that FS-02 rule 2's own "Who computes what" paragraph assigns `A` to FS-03, so FS-03's words are the ones that define it and the parenthetical is a description of them rather than a second rule. Observable, so not a silence that can be left: `LAY/indent-units` would show it if its columns were narrow enough. No code of its own (OPEN-17's disposition), and nothing is approximated on either reading — both are a faithful rendering of one of two texts. | Decide it as a spec question rather than at the rig, since it is two FS texts and not an Excel behaviour: if FS-02's parenthetical is the intent, §8.1's two formulas and §8.4's sentence take the indent and `CellContentLayout` subtracts it before both triggers; if §8.1's is, FS-02 rule 2's parenthetical drops "and indent". Either way the outcome lands in **both** modules in one change (FS-00 §15), and an Excel print of a `right`-aligned `0` at `indent="5"` in a column just wide enough for the number settles which reading Excel itself shows, if the FS owners want the tie broken that way. |
| OPEN-40 | §8.5 step 2 states the greedy fill as "place the longest prefix of break-units whose shaped width ≤ `wIn − indentPt + EPS`" and leaves two things unsaid, both of which move a line count — and so a row height (§3.2 step 3) and a page count. **(a) Mandatory opportunities.** UAX #14's LB4/LB5 *require* a break at U+000B, U+000C, U+0085, U+2028, U+2029 and CR, and the API reports which opportunities are mandatory; step 2 is a fill that chooses among opportunities by width, and step 1 is where this section names what ends a line unconditionally — "literal LF (U+000A)", exactly one character. Implemented as written: the fill does not read mandatoriness, so those characters reach the shaper exactly as they do in a cell that does not wrap (U+000B and U+000C never get there — FS-06 §6.1 drops C0). Nothing is approximated on this reading: it is a faithful rendering of the section's own words, so no entry and no `W3xxx` is owed either way. **(b) Trailing spaces.** LB7 does not break before a space, so a run of spaces is glued to the end of the unit it follows and is inside the prefix whose "shaped width" the step compares. Implemented as written: the space is measured. Subtracting it would break later and is what most typography does, so the two readings differ on real prose. | Two cells in one Excel print, since both are questions about Excel and not about the FS. **(a)** A wrapped cell whose text is `before` + U+2028 + `after`, in a column wide enough for both, beside the same text with U+0085 and with a lone CR: if Excel starts a new line at any of them, step 2 (or step 1) gains those characters and this module reads `LineBreakUnit.Mandatory`. **(b)** A wrapped cell in a column exactly wide enough for `word word` and not for `word word ` — the trailing space of the second unit is the only thing between the two readings, so whether Excel puts the third word on line 1 settles it. Fixture `LAY/wrap-greedy` is where both land once measured; until then it pins the documented reading. |
| OPEN-41 | §8.5 step 2 states the greedy fill over "**the logical string**", and a cell whose number-format code puts an FS-02 §17 skip (`_x`) or fill (`*x`) between two stretches of text has no single one: FS-02 §1 makes a display a *sequence* of segments, so such a cell arrives at this step as two or more strings with a pen movement between them that draws nothing. Four things the section therefore does not say; the first three move a line count — and so a row height (§3.2 step 3) and a page count — and the fourth is the deviation they cost between them. **(a) Which width each piece is filled to.** Step 2 compares against `wIn − indentPt`, which is a whole line's width, while a piece after the first begins on the line its predecessor left open. Implemented: each piece is filled to what is left of `wIn − indentPt` on the line it begins on, and to the whole of it on every line the fill opens after that — the same arithmetic §8.10 measures the block with and §8.2 places each line by, so the three cannot disagree. **(b) Whether a line may end at a piece boundary.** Implemented: **yes, with one stated exception** — a piece whose first break-unit does not fit the room its predecessors left starts the next line instead of overflowing this one, because §8.5 step 4 is "wrapped cells never spill" and step 2's overflow clause is for "a single break-unit wider than **the line**", which a unit that fits a line of its own is not. **The exception is a line carrying only skips**: the piece stays on it, because moving it would leave a line with no break-unit on it and step 2 never answers with an empty line. Such a line therefore *can* spill, which is arm (d). No break class and no UAX #14 opportunity is derived to do any of it: the units stay FS-06 §12's, and what is decided is whether a boundary the display already drew is a place a line may end. **(c) Whether the fill must leave room for a skip that follows the text.** Implemented: **yes** — a skip belongs to the line it was reached on (§8.5 breaks at no skip), so the skips after a piece stand on the line that piece ends whatever the fill decides, and the fill reserves their advance on that line. Ignoring (a) drew a seam line 33.07 pt wide in a 16.50 pt box, starting 16.57 pt outside the cell, at a line count one *below* the same characters undivided; ignoring (c) alone left 23.59 pt and lost a character off the box's left edge under a `general` numeric alignment. **(d) A line a skip shares with text can spill, and that is this section's one deviation.** It is the cost of (a)–(c) together and it is unavoidable, because step 2 places a line's first break-unit *unmeasured* — its own rule, and what stops the fill choosing the empty prefix and looping. So the line a break opens is compared with nothing, at **either** end of a stretch: the skips *before* it narrow the fill (arm (a)) without ever being weighed against the unit that lands beside them, and the skips *after* it (arm (c)) glue onto whatever the last break opened. A skip belongs to the line it was reached on and a line must keep at least one break-unit, so the narrowest such a line can be made is `skips + one unit`; when that exceeds `wIn − indentPt`, **every** division of the text overflows. Measured on this implementation, `wIn` 16.500 pt: trailing — `"a b c ab"_W"g h"0` draws `[ab]` at 11.048 + 9.786 = **20.834 pt**, 4.334 pt outside, and `"a b c d e f "_W_W"g h i j k l "0` draws `[f ]` at 5.844 + 2×9.786 = **25.416 pt**; leading — `_W"c"0` draws `[c7]` at 9.786 + 10.227 = **20.013 pt**, 3.513 pt outside, and `_W"a b c ab"0` draws `[a ]` at 9.786 + 7.756 = **17.542 pt**. §8.10 clips what falls out. So such a cell records `F-LAY-wrap` **`approximated`**, with a detail naming the skip — the deviation is forced rather than chosen, which is exactly what obliges the entry (FS-00 §3 R2). **No `W3xxx` accompanies it**: §16's table has no row for a wrapped line that overflows and FS-00 §15 rule 2 bans inventing one. It is **not** step 2's own overflow clause, and the two are separated by one subtraction: a line over the box whose *own text* would have fitted is a line its skips put outside, whereas a line that is a single break-unit wider than the box is step 2's own clause and owes nothing. Every line that is not the first of those satisfies step 2's comparison. The detection is over the **finished width of every drawn line**, at the size it is drawn at, and deliberately not per stretch — a per-stretch check answers one end of a stretch and silently misses the other, which is how the leading-skip arm was first shipped `rendered`. The arms are `CellLines.OpensItsOwnLine`, `LineShare`, `CellContentLayout.Pieces.Of`'s `Consumed`/`Reserved`, and `Pieces.SkipsWidth` beside `Pieces.Width` for (d); no committed fixture reaches this shape, because a fixture cell's display is a single piece of text, so `CellContentLayoutTests` pins it over a model built by hand. | Author one workbook and print it from Excel: a narrow wrapped column carrying (i) `"a b c d e f "_W"g h i j k l "0` at some value, (ii) the same characters with no skip, (iii) a trailing-skip code (`"a b c d e f "_W`) whose text just fills a line, and (iv) a **leading**-skip code (`_W"c"`) whose skip plus text exceeds the column although the text alone does not. Read the line count and each line's extent for each. (i) against (ii) says whether Excel counts the skip's width at all when it wraps; (iii) says whether a trailing skip is allowed to push a line past the column, which is (c); whether Excel ever starts a piece on the line before it fits is (b); and (iv) is (d) at the leading edge — whether Excel lets a skip push the first unit beside it out of the column, or moves the text down, or clips the skip instead. If Excel wraps such a display as one string with the skip's advance inside it, all four close together and §8.5 gains the sentence; if it does not wrap multi-piece displays at all, this row closes as a different rule and `Pieces.Of` loses the seam logic. |
| OPEN-42 | **§8.8 step 2 says a hidden neighbour does not admit spill and that a width-0 column blocks nothing, and the two read opposite ways for a hidden column that holds a value.** The clause list is "has **no cached value/inline string** … and is not part of a merged range and is not hidden", and the parenthesis on the last of them is "(width 0 blocks nothing — skip over it, it contributes 0 width)". A hidden column holding a value satisfies neither the value clause nor the hidden one, so under the list it is the first non-admitting cell and ends the extension, while under the parenthesis it is a column of no width and blocks nothing. Implemented: **the parenthesis**, which is the more specific sentence and the one written about width rather than about content — a column of no width is neither admitted nor the first non-admitting cell, whatever it holds, and the walk passes over it. `CellSpill.Walk` is the one arm a ruling moves; `CellSpillTests` pins the case and `LAY/spill`'s `Edges` sheet carries only the uncontested shape (a hidden column with nothing in it). | Author a workbook with a long left-aligned string in `A1`, nothing in `B1`, a value in `C1`, nothing in `D1` and a value in `E1`, and hide column C; print it from Excel and read whether the string reaches into D. Repeat with C empty as the control, so that the answer separates "a hidden column blocks nothing" from "a hidden column blocks when it holds a value". Wants running beside **OPEN-15**'s rig, whose `centerContinuous` run asks the same question about the same kind of neighbour. |
| OPEN-43 | **§8.9 lays a merged range out "once in sheet space" and §6.1 repeats title rows and columns, and on a page that repeats them no single rectangle is both.** A page that repeats titles draws one sheet row twice and puts two non-adjacent sheet rows next to each other in page space (§6.5's content block is titles then body), so a range spanning the seam — rows `t..t+1` where the titles end at `t` — has a sheet-space union that is not the box its drawn members occupy, and the two differ by the extent of every row between the title band and the body slice. §8.9 states neither. Implemented: the rect runs from the first member the page draws to the last, with the members outside that run extrapolated over the grid — which **is** the sheet-space union for every range that does not span the seam, and for one that does is the rectangle covering exactly the members this page holds. `PageAxis.TryProject` is the one expression a ruling moves. | Author a workbook whose `_xlnm.Print_Titles` repeats row 1, with a merged range over `A1:A2` and enough rows below to force a second page; print it from Excel and read what the second page draws at the top of its title band — the whole range's height, the title row's alone, or nothing. Repeat with the range at `A1:B1` and a title *column*, which is the same question transposed. |
| OPEN-44 | **§8.6's stacked paragraph counts grapheme clusters, and half a dozen rules of this section are written about a horizontal string; §8.6 states none of the interactions.** A column of clusters has no line for §8.5's fill to fill, no formatted width for §8.1's hash trigger to compare, no string for §8.2's `fill` to repeat or its `centerContinuous` to centre across a run, no advance for §8.8's spill to overflow with, and no place for an FS-02 §17 skip's horizontal pen movement to move anything; and FS-06 §9, which this section consumes for the stack itself, places one from a single `sizePt` and a single `Ascent` and so has nowhere to put a cell's rich runs. Implemented, and each is the narrower rule read as written rather than an inference about Excel: **§8.5 does not run** — §8.6 divides this cell into clusters instead, so a stacked cell earns no `F-LAY-wrap` however it states `wrapText`, and `CellContentLayout.WrapApplies` says so rather than relying on the order of two branches; **§8.1's width rules do run**, unchanged and before the branch is taken, because §8.1 words no rotation exception and inventing one would be the guess (a stacked numeric cell too wide for its column is hashed, and the `#` repeats are then stacked); **§8.2's `fill` and `centerContinuous` reduce to their edge** — one column, in the anchor's own inner box, since both rows are written about repeating or joining a *string* horizontally, and such a cell still earns the `F-LAY-halign-fill` or `F-LAY-halign-cc` entry its *stated* alignment does, on the reading those two ids already take (`F-LAY-halign-cc`'s own note: the id counts a cell that states the row, whether or not a run joined it) — so the entry says what the workbook asked for and this row says what the page shows; **§8.8 does not run**, its subject being a line wider than `wIn`, so a column wider than the inner box is clipped by §8.10, which is what a cell whose every neighbour refused comes to anyway; **a §17 skip contributes no cluster**, drawing nothing being its own stated effect; and **rich runs demote to the cell font** and are the one arm that is *reported* — `F-LAY-stacked` `approximated` with a detail naming §9, because that one is a deviation visible on the page. `CellContentLayout.Stacked`, `StackedText`, `ReportStacked` and `WrapApplies` are the arms a ruling moves; `LAY/rotation-stacked` pins the shipped readings and holds no cell that reaches the unreported ones. | Author one workbook and print it from Excel: a stacked cell stating `wrapText="1"` over text wider than its column, beside the same text unstacked; a stacked numeric cell in a column too narrow for its number, beside the same number unstacked, which is §8.1's arm; a stacked cell under `horizontal="fill"` and another under `centerContinuous` with empty neighbours to its right; a stacked cell whose text is long enough to overflow its row and whose right neighbour is empty, which is §8.8's; and a stacked cell whose rich text mixes 8 pt and 24 pt runs. Read for each whether Excel divides, hashes, repeats, joins, spills, and what it does with the two sizes — the last is the one that may move FS-06 §9's signature rather than this section's text. |
| OPEN-45 | **Neither this section nor FS-06 §8 states what an underline or a strikethrough does to an *angled* run.** §8.6 step 5 flattens an angled run to `fillPath` ops from glyph outlines, and FS-06 §8's table is written in a segment's own axis-aligned coordinates — `y = yB + pos`, height `t`, span `wRun` — which describes a rectangle that is horizontal in the *unrotated* block. Whether the rule turns with the block (a rotated rectangle, which the IR has no op for — FS-08 §3.2 has no transform, so it would be a fourth `fillPath`), stays axis-aligned under the turned glyphs, or is not drawn at all, is stated nowhere. **Implemented: the rule turns with the block** — its rect's four corners go through step 3's transform and it is emitted as that fourth `fillPath`, `M L L L Z`, in the rect's own colour. The reasons are that FS-06 §8's geometry is stated *in the segment's own coordinates* and step 3 is exactly the map from those coordinates to the page, so turning the rect is §8 applied rather than a rule invented for it; that an axis-aligned bar across 45°-turned glyphs is not a rendering of an underline of that text under any reading; and that not drawing it loses ink the workbook asked for, which FS-00 §10 forbids doing silently. No report entry and no `W3xxx`: nothing is approximated on this reading — the same rectangle is drawn, in the same place relative to the same glyphs — and §16 has no row for it (FS-00 §15 rule 2, **OPEN-17**'s disposition). The stacked arm is *not* open — §8 draws "after the corresponding `TextRun`" and §9 emits "one `TextRun` per cluster", so the two compose without a rule being invented for either. `RotatedRuns.Quadrilateral` is the one expression a ruling moves, and `LAY/rotation-45` is the fixture that would gain the cell — it holds none today, so the arm is stated and unit-tested rather than pinned by a golden. | Author a workbook with an underlined and a struck cell at `textRotation="45"` and at `"90"`, print from Excel and read at high zoom whether the rule turns with the text, and whether its ends are cut square or perpendicular to the baseline. The reading then lands in **both** documents in one change (FS-00 §15) — FS-06 §8 gaining the sentence about a rotated segment and this section gaining the step-5 clause. A measurement agreeing with the implemented reading closes the row by stating it; one that says Excel keeps the rule axis-aligned, or draws none, moves `RotatedRuns`' `fillRect` arm and nothing else. The *ends* are the half no candidate above settles: this implementation cuts them square in the block's own frame, so they are perpendicular to the baseline after the turn, and a rig reading square-to-the-page would owe a rule neither document has. |
| OPEN-46 | **§4.2's five clauses ask only about the cell itself, so an overflowing §8.8 text cell in the range's last significant column is trimmed to that column and §8.10 clips its text at an edge this document derived.** Does an overflowing text cell make the cells its overflow reaches significant for used-range trimming — and if so how far, to the end of the text or to the last column it touches? Implemented as the five clauses are written (the range does not widen), with the deviation recorded where it is decided: one `F-LAY-spill` **`approximated`** occurrence per such cell, detail naming this row, and no warning code (§16's table has no row for a clipped overflow; FS-00 §15 rule 2). The scope is exactly the shape §4.2 derives — a walk stopped by a neighbour that holds a value, a walk cut at a page break *inside* the range, and every edge of an explicit §4.1 print area stay silent, because each of those is an edge the workbook itself drew. **The grid's own bound is a fourth silent case and its reason is stronger than those three**: this row's subject is the cells the overflow reaches, and leftwards from a range beginning at `A` — or rightwards from one ending at `XFD` — there are none, so §4.2 removed nothing on that side and no answer to this row can move the clip. An edge the *format* draws is faithful, not derived. The record therefore requires a column to exist past the edge, and a right-aligned label in column `A` is silent where the same label in column `C` of a range `C1:C1` is recorded. `CellSpill.Extend`'s `LeftAtTrimEdge`/`RightAtTrimEdge` are the one arm a ruling moves, and the `> 1` / `< XFD` clauses in them are where that fourth case lives. | Author a workbook whose only cells are long left-aligned texts in what would be the last used column — say `A1:A3`, each string three or four times the column's width, nothing anywhere in `B` onwards — and print it from Excel at the FS-13 §2 rig. Read the printed page width, the page count, and whether the text past column A's right edge is on the paper. Then repeat with the overflow long enough to reach past the printable width, which separates the two widening answers: "to the end of the text" pays a second page and "to the last column it touches" does not. A third arm — the same strings right-aligned in the *first* column of a range that starts at `C`, with `A` and `B` left empty so §4.2 trims them away — says whether the answer is a property of the range or of one side of it. It has to start at `C` rather than at `A`: right-aligned in column `A` the overflow reaches no cell, so that arm would have no answer to give and would separate none of the three candidates. If Excel clips as this engine does, the row closes by stating that sentence in §4.2 and the occurrence goes; if it widens, §4.2 gains a sixth clause and `PrintRegions` grows the pass that applies it. |
| OPEN-47 | **§8.6 step 3 anchors the *box* and says nothing about where a shorter line sits inside a multi-line block.** Step 1 lays the text out "as unrotated lines" and gives the block a size — `wB = max line advance` — and step 3 then places that block's rotated extent "per §8.2/§8.3 alignment (box, not baseline)". Between them nothing states the offset of a line narrower than `wB` along the block's own x axis, and after step 5 that offset is visible ink: at 45° it moves a short line perpendicular to the text direction. A single-line cell never asks, which is why the question surfaces only with step 5 and a hard break. Implemented: **§8.2's own edge rule, against the block's width `wB` instead of the inner box's `wIn`** — so a `left` cell's lines are flush at block-local `x = 0`, a `center` cell's are centred in `wB` and a `right` cell's end flush. It costs no second arithmetic: the pass places each line against the inner box exactly as an unrotated cell's, and the block's left edge is the leftmost of those placements, so the block-local offset *is* what §8.2 already gave the line. Every other candidate — every line flush left whatever the alignment, or every line centred — would be a rule this document does not state, and would make one cell's lines sit differently turned and upright. Two constructs the same silence covers and neither row contemplates a turn: **`fill`**, whose copies span `k × wB` and so leave the block step 1 defines (the box is anchored at the left inner edge, which is where that row starts packing), and **`centerContinuous`**, whose box is the run's union rather than the anchor's. `CellContentLayout.RotatedBoxLeft` and the `contentLeft` the flattener is handed are the two expressions a ruling moves. | Author a workbook with a `textRotation="45"` cell whose text is `long line here` + Alt+Enter + `x`, once per §8.2 row (`left`, `center`, `right`, and `general` over text), in a column and row wide enough that nothing is clipped; print from Excel and read at high zoom where the short second line sits along the first — flush with its start, centred against it, or flush with its end. That separates the three candidates outright, and the four alignments say whether the answer tracks §8.2 at all or is one placement for every cell. `LAY/rotation-45`'s `A2` is the shipped reading's own probe: it is `general` over text, so its two lines are flush at the block's left, and a golden of it changes under any other answer. Run it beside **OPEN-45**, which is the same cell measured for its decorations, and beside **OPEN-11**, whose rig already prints rotated cells. |
| OPEN-48 | **§4.1 states no rule for a whole-column or whole-row print area, and the two readings differ by four orders of magnitude on a real file.** A `$A:$H` reference names eight columns and no rows; FS-01 §4.6 fills the silence with rows 1–1,048,576, and §4.1's "explicit print areas are **not trimmed**" then reads either as governing the whole rectangle — pages for a million rows — or as governing only what the producer actually wrote. Measured, not argued: the Vertex42 *Milestone and task project timeline* template declares `Timeline!$A:$H` over a sheet whose cells span rows 4–49, and this engine paginated it to **29,960 pages**, met `RENDLIO_MAX_PAGES` and emitted no document (RE-1146), where Excel's own export of the same bytes is **3 pages**. Implemented: the filled-in axis is intersected with FS-01 §3's used range and the stated axis is not, which is that measurement and the smallest rule that produces it — it is also the clip §4.2(d) already applies to a whole-column `@sqref` for the same reason (**OPEN-23**), so the module derives one used range and clips both against it (`SheetExtent`). `PrintRegions.WholeAxisIntersection` is the one expression a ruling moves. Two arms are **unmeasured** and are implemented by extension rather than by evidence: the **row-range** case (`$3:$9`), where the oracle has printed nothing, and the **empty-sheet** case, where the intersection is empty and the reading taken is zero pages plus §4.2's own `W3021` rather than blank pages over the whole grid. The shrink itself is deliberately silent — Excel's 3 pages *are* the clipped rendering, so a report entry would flag a faithful page — while the empty arm records `F-LAY-print-area` `approximated`, because there the declared area printed nothing at all. | Author one workbook and print it from Excel at the FS-13 §2 rig, four sheets. **(a)** `$A:$H` over a block at rows 4–49 with nothing above row 4 — the template's own shape reduced to a fixture — and read the page count and whether page 1 starts at row 1 or at row 4, which separates "meet both corners" from "cut the bottom only". **(b)** `$3:$9` over a block spanning columns B–K, the transposed question, which is the arm no measurement covers today. **(c)** `$J:$K` on a sheet whose cells stop at column C, which says whether the *stated* axis is trimmed too — if Excel prints nothing there, the rule is an intersection on both axes and the not-trimmed bullet loses its whole-axis case. **(d)** `$A:$A` on a sheet with no cells at all, which settles the empty arm: zero pages, one blank page, or a repair on open. (a) closes the row by stating the sentence §4.1 now carries; (b) and (c) can each move `WholeAxisIntersection`; (d) moves the `W3021` arm and the `approximated` occurrence with it. Fixture `LAY/print-area-whole-column` carries (a) and (b) and pins the implemented reading until then. |
