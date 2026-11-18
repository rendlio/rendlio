# FS-06 — Fonts and text

## Purpose

Defines how Rendlio resolves requested fonts to concrete font binaries, measures text, shapes Unicode runs into positioned glyphs for the IR, and reports every substitution honestly. It is the single authority for font metrics consumed by FS-03 (layout, MDW, row heights) and for the glyph/subsetting contract consumed by FS-07 (PDF/PNG emission). Implemented in `Rendlio.Text` (HarfBuzzSharp + SkiaSharp).

## Scope

| Area | M1 | M1S | M4 | M5 | OUT |
|---|---|---|---|---|---|
| Font resolution pipeline (fonts-dir, bundled, metric substitution, fallback, last resort) | In | | | | |
| System font lookup behind `--use-system-fonts` | In (default OFF) | | | | |
| Bundled Carlito + Caladea (OFL) | In | | | | |
| Shaping: LTR scripts, kerning, standard ligatures | In | | | | |
| Superscript/subscript, underline (all 4 kinds), strikethrough | In | | | | |
| Vertical text (rotation 255) | In | | | | |
| RTL/bidi rendering (UAX#9) | Detect only (W5005) | | In | | |
| CJK rendering with user-supplied fonts | Detect only (W5006) | | | Hardened | |
| Deterministic font fallback configuration | | | | In | |
| Liberation-family bundling | | | Evaluate (OPEN-1) | | |
| Synthetic bold/oblique generation | | | | | Out |
| Font hinting / subpixel LCD rendering | | | | | Out |

## 1. Font resolution pipeline

A font request is the key produced by FS-01 §6 style resolution:

```csharp
public sealed record FontKey(string Family, bool Bold, bool Italic);

public enum FontSource { UserDir, System, Bundled, MetricSubstitute, ScriptFallback, LastResort }

public sealed record ResolvedFont(
    int IrFontId,               // dense, 0-based, assigned in first-use order -> IR fonts[].id (FS-08 §3)
    FontKey Requested,
    string UsedFamily, bool UsedBold, bool UsedItalic,
    FontSource Source,
    string? SubstitutionReason, // null | "metric-substitute" | "fallback" | "missing-default"
    byte[] FontBytes,
    string SourceSha256);       // lowercase hex SHA-256 of the font file bytes -> IR fonts[].sourceSha256
```

Resolution is memoised per conversion in `Dictionary<FontKey, ResolvedFont>`. Resolution order — first hit wins:

1. **User fonts directory.** All `.ttf`/`.otf`/`.ttc` files under `--fonts-dir` (CLI) or `RENDLIO_FONTS_DIR` (env; CLI flag wins), scanned once, non-recursive, ordinal-case-insensitive filename sort for deterministic scan order. Unreadable/unparseable files emit W5007 and are skipped.
2. **System fonts**, only if `--use-system-fonts` is passed. Default OFF because determinism is a product promise: the same input plus the same options must produce byte-identical output on every machine, and system font sets differ by OS, OS version and user installs. Machine state must never leak into output unless the user explicitly opts in.
3. **Bundled fonts** (§2).
4. **Metric-substitution table** (§3). Reason = `metric-substitute` (or `missing-default` for the Aptos rows).
5. **Per-script fallback chain** (§6 step 5). Reason = `fallback`.
6. **Last resort**: bundled Carlito Regular. Reason = `fallback`. Characters with no glyph even here render `.notdef` and emit W5004.

**Sandbox mode.** Under `RENDLIO_SANDBOX=1` steps 1 and 2 are skipped entirely — resolution starts at step 3, bundled fonts only (FS-12 §16 items 1–2, §12.4). Whichever code assembles the sources for step 1 reads `SandboxPolicy.AllowsUserFontDirectories` and `SandboxPolicy.AllowsSystemFonts` rather than inferring it from the options: `RENDLIO_FONTS_DIR` arrives from the environment, so an option-level check alone would leave a route to a non-bundled font open. The flags that ask for either source are also refused up front (W8112, exit 3).

**Family matching (steps 1–3):** compare the requested family against OpenType `name` IDs 16 then 1 (typographic family, then family), Unicode case-fold, trimmed. **Style matching:** exact (Bold, Italic) match on `OS/2.fsSelection`/`head.macStyle`; if the family matches but the exact style face is absent, pick by preference order Regular → Bold → Italic → BoldItalic (first available), emit W5009 (info), reason stays `null` (family honoured). No synthetic bold/oblique ever (OUT).

**Reporting contract:** every resolution whose `UsedFamily != Requested.Family` appends to compat-report `fonts.substitutions[{requested, used, reason}]` (reason exactly one of `metric-substitute`, `fallback`, `missing-default`) and emits the matching W5xxx once per (requested family, reason) pair per conversion. Fonts requested but resolved only by step 5/6 also append the family to `fonts.missing[]`.

**fsType gate:** during steps 1–2, a font whose `OS/2.fsType` has bit 0x0002 set (restricted embedding) and no installable/editable bit is rejected for resolution, W5008 emitted, and resolution continues to the next step. Bundled fonts are OFL (installable embedding) and always eligible.

This front also exposes the `IrFontId` → `ResolvedFont` (bytes / `SKTypeface`) accessor FS-07 §11 names — `FontResolver.GetFace(int irFontId)` — so the PNG rasteriser can draw glyphs before layout exists. §11 item 7 records that handoff and points at FS-07 §11 for how the rasteriser reaches it without taking a project reference on this assembly.

## 2. Bundled fonts

| Family | Faces | Licence | Role |
|---|---|---|---|
| Carlito | Regular, Bold, Italic, BoldItalic | SIL OFL 1.1 | Calibri metric substitute; last-resort font |
| Caladea | Regular, Bold, Italic, BoldItalic | SIL OFL 1.1 | Cambria metric substitute |

Licence handling: the full OFL 1.1 texts (one per family, with copyright headers) ship inside every distribution — NuGet package `licenses/` content, Docker image `/usr/share/rendlio/licenses/`, CLI archive `licenses/`. They are **not** embedded in produced PDFs: the OFL does not require notices in documents that embed the fonts, and Rendlio does not rename the fonts, so Reserved Font Name rules are not triggered. Subsetting and embedding in PDFs is explicitly permitted by OFL §1.

## 3. Metric-substitution table (M1, normative)

| Requested family | Used | Reason | Warning | Compat status of affected text |
|---|---|---|---|---|
| Calibri | Carlito (matching style) | metric-substitute | W5002 (info) | `approximated` |
| Cambria | Caladea (matching style) | metric-substitute | W5002 (info) | `approximated` |
| Aptos | Carlito | missing-default | W5001 (warn) | `approximated` |
| Aptos Narrow | Carlito | missing-default | W5001 (warn) | `approximated` |
| Arial, Helvetica | Carlito | fallback | W5003 (warn) | `approximated` |
| Times New Roman | Caladea | fallback | W5003 (warn) | `approximated` |

Aptos and Aptos Narrow have **no metric-compatible open substitute**; W5001's message must state that column widths and line breaks will drift from Excel's output. Arial/Times mappings are stop-gaps: Liberation Sans/Serif (metric-compatible with Arial/Times) are licensed SIL OFL 1.1 since Liberation 2.x — verify and evaluate bundling at M4 (OPEN-1). Family comparison for this table is case-insensitive, exact string (no prefix matching).

## 4. MDW interaction (cross-reference FS-03)

FS-03 computes MDW (maximum digit width) from the **resolved** Normal-style font — i.e. from the `ResolvedFont` returned by §1 for the workbook's Normal cell style, not from the requested name. FS-06 exposes:

```csharp
// Max advance of U+0030..U+0039 in physical pixels at 96 dpi, ceiled to an integer.
public static int MeasureMaxDigitWidthPx(ResolvedFont font, double sizePt)
// pxAdvance(d) = hmtx.advance(gid(d)) / head.unitsPerEm * sizePt * 96.0 / 72.0
// return (int)Math.Ceiling(max over d in '0'..'9')
```

Read from the font's own `head`, `cmap`, `hhea`, `maxp` and `hmtx` tables in design units. No hinting, no device-space measurement, and no intermediate rounding: the ceiling is the only rounding in the formula, because a ±1 px MDW shifts every column width FS-03 §2 derives and can move a page break.

**`gid(d)`** is the chosen `cmap` subtable's mapping of the code point. Only Unicode subtables of format 4 (BMP segment mapping) or 12 (segmented coverage of the full repertoire) are read — platform 3 encoding 1 or 10, or platform 0, any encoding; platform 3 encoding 0 is a Symbol subtable over the U+F000 private-use block and platform 1 is a byte encoding, so neither is Unicode. Preference, highest first: format 12 over format 4, then platform 3 over platform 0, then the earlier encoding record. Stated rather than "the first usable one" because fonts routinely ship several subtables describing the same mapping, and a font whose subtables are reordered by a re-vendoring is the same font (FS-00 §3 R4).

A digit with **no entry** in the chosen subtable resolves to glyph 0 and the formula applies to it literally — `hmtx.advance(0)` is a defined advance — as does a font offering no eligible subtable at all. So every font that can be read has an MDW. Whether a font *covers* the text is §6.4's question, answered where the fallback chain and W5003/W5004 are; MDW does not duplicate it. `hmtx` is read through `hhea.numberOfHMetrics`: glyphs at or above that count take the last entry's advance (the trailing-advance run), so reading `hmtx` as a flat array returns a left side bearing for them.

A font whose tables cannot be read — an absent or truncated `head`/`cmap`/`hhea`/`maxp`/`hmtx`, a directory record outside the file, `unitsPerEm` 0, `numberOfHMetrics` 0 or above `numGlyphs` — is refused rather than measured; §1 step 1 is the boundary that turns that into W5007 and skips the file. All subsequent MDW pixel math and the ×0.75 px→pt conversion live in FS-03.

## 5. Font metrics and line height

```csharp
// All values are ratios of the em (design units / unitsPerEm); multiply by sizePt.
public sealed record FontMetrics(
    double Ascent, double Descent /*positive*/, double LineGap,
    double CapHeight, double XHeight,
    double UnderlinePos /*negative = below baseline*/, double UnderlineThickness,
    double StrikePos, double StrikeThickness);
```

Source precedence — **hhea wins**:

1. If `hhea.ascender > 0` and `hhea.descender < 0`: Ascent = ascender/upem, Descent = −descender/upem, LineGap = max(0, lineGap)/upem.
2. Otherwise fall back to `OS/2.usWinAscent`/`usWinDescent` with LineGap = 0.
3. UnderlinePos/Thickness from `post`; StrikePos/Thickness from `OS/2.yStrikeoutPosition`/`yStrikeoutSize`; CapHeight/XHeight from `OS/2` (`sCapHeight`/`sxHeight`, fall back to 0.7/0.5 em if zero).

`lineHeightPt(sizePt) = (Ascent + Descent + LineGap) × sizePt`.

**Default row height derivation (consumed by FS-03):** when `sheetFormatPr/@defaultRowHeight` is absent and `@customHeight` is not set, FS-03 derives it as:

```
lineHeightPx      = ceil(lineHeightPt(normalFontSizePt) * 96 / 72)
defaultRowHeightPx = lineHeightPx + ROW_PADDING_PX      // ROW_PADDING_PX = 2 (provisional, OPEN-2)
defaultRowHeightPt = defaultRowHeightPx * 0.75
```

Acceptance anchor for OPEN-2: Calibri/Carlito 11pt must yield 20 px = 15 pt. **The rule above reaches that anchor exactly** — the bundled Carlito's own `hhea` (upem 2048, ascender 1950, descender −550, lineGap 0) gives `lineHeightPt(11) = 13.427734375` and `lineHeightPx = 18`, and `18 + 2 = 20 px = 15.0 pt`. It reaches it only because the padding is 2 rather than the 5 this section carried until RE-392: **see OPEN-13** for that reconciliation, which is also what makes this section agree with FS-03 §3.2 step 4's "1 px padding top + bottom". What remains provisional under OPEN-2 is whether the padding is a constant across sizes at all — 2 is fitted at this one anchor — so the constant is still not to be tuned to close any other gap. Baseline placement of text inside a cell is FS-03's responsibility; FS-06 only supplies `FontMetrics`.

**The anchor is reached by arithmetic, not by observation, and the rule above is known to be an approximation.** RE-479 ran OPEN-2's oracle sweep; the evidence is `spec/fixtures/TXT/default-row-height-excel-sweep/` and the readings are tabled in the probe record. Two results bear on this section. First, **the sweep could not see this section's pixel grid, and no workbook committed here can**: Excel stores the default row height as a whole number of **device** pixels at the authoring display's DPI, so the sweep box's 168 dpi stored 14.6 pt for Calibri 11, and only at 96 dpi does that model reduce to the whole number of 96-dpi pixels this section assumes. At 96 dpi it gives `N = 20` → 15.0 pt — this section's anchor, but as a **prediction of the derivation above**, not as an independent reading of Excel. The four committed workbooks that state `defaultRowHeight="15"` over a Calibri 11 Normal style are not evidence for it: three are our own generator's output and one is declared hand-authored by `spec/excel-verdicts.json`, and the only committed workbooks carrying Excel's own `docProps/app.xml` are this sweep's eight, every one of them authored at 168 dpi. **OPEN-2 (a) is therefore wholly unmeasured** — the padding is still fitted at this one anchor, and a 96-dpi re-take is the whole of what closing it costs. Second, and independently of any display: Excel gives **Arial and Times New Roman different row heights** although the two faces are identical in every field this derivation reads (both take rule 1; both sum to 2355 design units over a 2048 em). A rule of the form `lineHeightPx + ROW_PADDING_PX` is a function of the line height, so one line height must give one row height — therefore no value of the padding, constant or not, makes this derivation reproduce Excel across families. The derivation stays as written: it is only reached when a file omits `sheetFormatPr` entirely (FS-03 §3.1), Excel-written files never do, and it reproduces the anchor exactly. What it is *not* is exact, and OPEN-2 carries that.

`ROW_PADDING_PX` lives in FS-06 and only there. FS-03 consumes the derived `defaultRowHeightPt` and never re-derives it, so that when OPEN-2 moves the padding there is one place it moves.

## 6. Shaping pipeline

Input: one visual line segment (FS-03 has already applied wrapping and produced line breaks) consisting of styled runs from FS-02 rich text: `(text, FontKey, sizePt, rgba, vertAlign, underline, strike)`. Output: one or more IR `TextRun` ops plus underline/strike `FillRect` ops.

1. **Character filtering.** No Unicode normalisation (render text as stored). Strip C0 controls except U+0009; U+0009 in cell text is replaced by a single U+0020 (provisional, OPEN-6).
2. **Script itemization.** Split each styled run into maximal subruns of uniform Unicode Script property. Common/Inherited characters take the script of the preceding strong character; if none, the following strong character; if none, Latin.
3. **Bidi.**
   - **M1:** no reordering. If any character in the cell has Bidi_Class R or AL, emit W5005 once per cell and record feature `F-TXT-rtl` with status `unsupported` at that location; render in logical order, `dir = ltr`.
   - **M4:** full UAX#9 — compute embedding levels with base direction = RTL when `sheetView/@rightToLeft="1"` or the cell's `alignment/@readingOrder=2`, else LTR; reorder subruns by level; set `TextRun.dir = rtl` for odd-level runs. **RTL alignment flip rule:** under `rightToLeft="1"`, horizontal alignment `general` maps text cells to right-aligned and numeric cells to left-aligned, and explicit left/right alignments are mirrored; `indent` applies from the mirrored edge.
4. **Font itemization (after script itemization).** For each script subrun, walk clusters; a maximal contiguous cluster range not covered by the resolved font's `cmap` is re-resolved through §1 steps 3→6 restricted to fonts covering that range (M1 chain: bundled Carlito → Caladea → last resort). Each distinct font produces a separate shaping run and, if the family differs from the request, a `fallback` substitution record + W5003. A family reached this way is appended to `fonts.missing[]` **only when this conversion resolved it only by step 5/6** — §1's reporting contract, whose word *only* is load-bearing. A hop re-resolves an uncovered **range**, not the request: a family steps 1–4 already answered is in `fonts[]`, in use and embedded, so naming it missing would tell the user to install a font that is present and would put one family on both lists of one report. The substitutions row and the W5003 beside it are a different question and still fire, because §1 hangs those on `UsedFamily != Requested.Family` and for that range the family really did change.
   **The clusters are shaped clusters, not characters.** The subrun is shaped once with the resolved font (step 5) and a cluster that comes back carrying `.notdef` is the uncovered one: a cluster, not a character, is what a font can or cannot draw. Carlito's `cmap` maps no U+0301 yet Carlito draws `e`+U+0301 as one composed glyph, so a character-level `cmap` walk would send the accent alone down the chain and put one family's letter under another family's accent. The `cmap` is the oracle on the *other* side of the question: "restricted to fonts covering that range" is a `cmap` query over the candidate faces, answered by the same subtable-preference rule §4 states for `gid(d)`. Ranges that end on the same face are then merged, because "each distinct font produces a separate shaping run" splits where the font changes and not where the question was asked.
5. **Shape** each (script, font, style) run with HarfBuzzSharp: direction LTR (M1) or per bidi level (M4); script and language from itemization; features `kern=1, liga=1, calt=1, dlig=0, hlig=0, smcp=0` — no optional/discretionary ligatures. This mirrors observed Excel behaviour but is recorded as a decision to verify: OPEN-3 builds a fixture with a diagnostic font whose kern/liga/dlig substitutions are visually distinct, renders it in Excel, and encodes the confirmed feature set here.
6. **Emit glyphs.** For each shaped run create IR `TextRun{fontId, sizePt, rgba, xPt, yBaselinePt, dir, unicode, glyphs[]}` where `unicode` is the run's original UTF-16 substring (for FS-07 ToUnicode), and each glyph is `{gid, advPt, dxPt, dyPt}` with `advPt = hb_advance/upem × sizePt` and offsets likewise. The cluster map (glyph→character range) is retained internally for §8 and for FS-07's gid→unicode mapping.
7. **Missing glyphs** after the full chain render gid 0 of the last-resort font; count per cell, one W5004 per cell with the count.

Rotated text (1–180 encoding) is not handled here: FS-03 computes the rotated baseline and emits the run using the coordinate mechanism defined in FS-08; FS-06's contract is to shape horizontally and hand back glyphs + metrics.

## 7. Superscript / subscript (`vertAlign` runs)

- Effective size = `2/3 × sizePt` (glyphs shaped at the reduced size).
- Baseline shift, IR y-down convention: superscript `yBaselinePt −= 0.33 × sizePt`; subscript `yBaselinePt += 0.25 × sizePt` (shifts computed from the **original** run size).
- All three factors are provisional: OPEN-4 fixture measures Excel's rendering at high zoom and fixes the constants. ("Three", because OPEN-4's row is "scale **and** baseline-shift factors" — the scale is as unmeasured as the two shifts.)
- Underline/strike geometry for such runs uses the reduced size's metrics at the shifted baseline.
- Nothing here substitutes a glyph. §6.5's feature set is closed and carries no `sups`/`subs`, and the two rules above are a scale and a shift, so a super/subscript run draws the glyph its text would draw on the baseline, at the reduced size. A designed superior figure is not reached for, and reaching for one would be a rule this section does not state.

## 8. Underline and strikethrough geometry

All decorations are emitted as `FillRect` ops **after** the corresponding `TextRun` (paint order: line over glyph descenders). Let `pos = |UnderlinePos| × sizePt`, `t = max(UnderlineThickness × sizePt, 0.5pt)`, baseline `yB`, run advance width `wRun` (including interior and trailing spaces — OPEN-6 verifies trailing-space behaviour).

| Kind | Rect(s), y-down | Span |
|---|---|---|
| single | y = yB + pos, height t | run width `wRun` |
| double | y₁ = yB + pos; y₂ = y₁ + 2t; each height t | run width |
| singleAccounting | y = yB + pos + t (provisional) | full cell content width (cell inner rect minus FS-03 text insets and indent) |
| doubleAccounting | accounting y as above, second line +2t | full cell content width |

Accounting variants' exact vertical position and edge gaps are OPEN-5 (fixture in Excel, measure at 400% zoom). Strikethrough: y = yB − StrikePos × sizePt, height = StrikeThickness × sizePt, span = run width. All decoration rects use the run's rgba.

**Only `t` has the floor.** The 0.5 pt minimum is stated inside `t` and the strikethrough's height is stated without one, so a small enough size gives a floored rule under a sub-half-point strike. That is the rule as written and it is not to be "fixed": one floor for both would be a claim about Excel's rendering this section does not make.

**The accounting span is an input to this front, not a derivation inside it.** "Full cell content width" is FS-03's notion in every term — its §2 cell rect, its §8.1 insets, its §8.4 indent unit — and §6's input is one visual line segment whose coordinates carry no cell. So the span arrives from the caller (`CellContentSpan(xPt, widthPt)`, stated in the *segment's* coordinates, since a wrapped and centred cell gives its segments different origins over one content box) and the four ordinary spans stay `wRun`. A span this front derived would be a second private definition of a cell's content box, and the two would part company the first time FS-03 §8.4's provisional indent unit moved.

**What the paint order means for the op list.** The IR paints ops in list order (FS-08 §3.1) and "the corresponding `TextRun`" is a run rather than a line, so the rules are interleaved per run — each run's `text` ops, then that run's rects, then the next run's. Appending every rect at the end of the segment would satisfy the sentence read loosely and paint an underlined run's rule over the glyphs of the runs after it. The order between a run's own underline rules and its strikethrough is underline-first, and nothing observable turns on it: both carry the one colour the last sentence above fixes, and alpha compositing of one colour over itself is commutative. It is fixed for determinism (FS-00 §3 R4).

**What is reported is what was drawn, and per kind.** A rect that would paint nothing is not emitted, and three inputs reach that state: an accounting kind whose supplied span is zero-width, a run whose glyphs all had zero advance, and a face stating `yStrikeoutSize` 0, which gives a zero-height strike at every size (`t` cannot reach zero — it has the floor above). So one run can ask for both decorations and draw only one of them, and the two feature entries are independent: `F-TXT-underline` and `F-TXT-strike` are recorded `rendered` once per cell that drew at least one rule of *that* kind, and a cell that drew none records neither. FS-09 §6 aggregates by (id, status) with locations, so an entry taken from what a run *asked for* would send a reader to a cell to see a rule that is not there. No warning either way: FS-00 §8 closes the W5xxx set and this section has no code for a decoration, a rule drawn per this table being faithful rendering. A caller that asks for an accounting kind while passing no content box gets no rule **and** no entry — the span is that caller's to compute (above), so the diagnostic for its absence is its own to make, at the moment it decides it has none (FS-00 §10).

Implemented in `Rendlio.Text` as `TextDecorator` over `ShapedLine`, with the table and its constants in `DecorationGeometry`; the two numbers OPEN-5 owns and the one OPEN-6 owns are named constants there and nowhere else. **What this section does not choose is the *unit* — see OPEN-15.**

## 9. Vertical text (rotation 255)

Upright glyphs stacked top-to-bottom. Algorithm: split the text into grapheme clusters; shape each cluster in isolation (no cross-cluster ligatures/kerning); vertical pitch = `lineHeightPt(sizePt)` per cluster; each cluster is horizontally centred on the stack axis using its shaped advance width; `yBaselinePt` of cluster *k* = stackTop + Ascent×sizePt + k×pitch. Emitted as one `TextRun` per cluster (or merged runs with per-glyph dx/dy — implementation's choice, IR output must be position-identical). Feature `F-TXT-vertical`, M1, status `rendered`.

## 10. CJK (M5)

No CJK font is bundled (Noto Sans CJK is ~35 MB per weight; bundling would triple package size). Behaviour by milestone:

- **M1–M4:** Han/Hiragana/Katakana/Hangul/Bopomofo script runs that no resolved font covers emit W5006 once per sheet and feature `F-TXT-cjk` status `unsupported`; glyphs render as `.notdef`.
- **Guidance (documented in user docs from M2):** place Noto Sans CJK (SC/TC/JP/KR as needed, OFL) in `--fonts-dir`; Rendlio then resolves it via §1 step 1 and renders normally.
- **M5:** hardened — deterministic per-script fallback chain configurable via `--fallback-font <script>=<family>` (FS-10), vertical CJK metrics honoured, CI corpus includes CJK workbooks.

## 11. Subsetting contract for PDF (consumed by FS-07)

1. Subset per `IrFontId`, over the union of gids used in the whole document; gid 0 always retained.
2. Retained TrueType tables: `glyf`, `loca`, `head`, `hhea`, `hmtx`, `maxp`, `cmap` (format 4, plus 12 if any retained mapping >U+FFFF), `name` (IDs 1,2,6 only), `post` (version 3.0), `OS/2`. CFF-flavoured fonts keep the analogous CFF/`hmtx` set. A retained `glyf` record keeps its contours, its components and its glyph ids and **drops its hinting program**: `fpgm`, `prep` and `cvt ` are not in the list above, so a program carried over would `CALL` function definitions and read control values the subset no longer defines, and the format states no answer for that — a lenient interpreter abandons hinting, a strict one faults on the glyph, and "whichever the viewer does" is not a deterministic rendering (FS-00 §3 R4). The unhinted outline is also the one both fronts are specified to draw: the Scope table above puts font hinting **Out** at every milestone, and FS-07 §11 draws every PNG text run from the face's own `glyf` outlines, unhinted, precisely so that raster geometry stays identical to the PDF outlines. Concretely: `instructionLength` becomes 0 on a simple glyph, `WE_HAVE_INSTRUCTIONS` is cleared and the trailing program dropped on a composite, and `maxp` is copied verbatim so its instruction limits remain a valid superset.
3. **No gid renumbering at M1**: unused `glyf` entries become empty; original gids survive so FS-07's ToUnicode and CIDSet math is trivial and deterministic. File-size cost accepted; revisited under ADR-001 criterion 4 at M4.
4. The retained `cmap` maps every retained gid's original code point(s), preserving text extraction even without ToUnicode.
5. Subset tag: `tag = concat over i in 0..5 of char('A' + SHA256(sourceSha256Bytes ∥ sortedGidListBigEndian)[i] mod 26)`, used as `TAG+Family` (e.g. `BCDEFG+Carlito`). Content-derived, never random. Both operands are pinned, so the formula has one answer on every machine: `sourceSha256Bytes` is the 32 raw digest bytes, not the UTF-8 of `ResolvedFont.SourceSha256`'s hex text; `sortedGidListBigEndian` is the retained gid set — the used gids plus the always-retained gid 0 of rule 1 — ascending, each gid two bytes big-endian. Neither reading has an external oracle to consult; they are fixed here because a tag derived two ways is two tags.
6. FS-06 hands FS-07, per font: subset bytes, the §11.5 subset tag, used-gid set, `gid → unicode string` map (from cluster maps; multi-char clusters map the whole cluster string to its lead glyph, ligature-safe), `gid → advance` map — the face's own advance for each retained gid, in font design units, carried with the face's `unitsPerEm` so that the units mean something on the far side — and the subset program's `maxp.numGlyphs`. **The glyph count rides along for the same reason and one table further on (RE-690):** ISO 19005-2 §6.2.11.4.2 makes FS-07 §7 row 6's `CIDSet` identify every CID *present in the font program* rather than every one the document drew, and §11.3 keeps the face's original ids — a dropped glyph loses its outline, not its slot — so the far side needs the count and cannot derive it from the used-gid set. It is in `maxp`, so reading it there would be the second sfnt reader this item exists to avoid. The tag is part of the handoff because FS-07 consumes it and never derives it: `IPdfEmitter.EmbedFont(IrFont font, ReadOnlyMemory<byte> subsetBytes, string subsetTag, IReadOnlyList<ushort> usedGids, IReadOnlyDictionary<ushort, string> gidToUnicode, IReadOnlyDictionary<ushort, ushort> gidToAdvance, ushort unitsPerEm, ushort glyphCount)` (FS-07 §1) takes it as a parameter — the first argument is the FS-08 §3 `fonts[]` record the subset belongs to, whose `family` is the second half of §11.5's `TAG+Family`, so handing over the bytes without it would leave one tag to be computed twice from a formula neither front owns end to end. The lead-glyph rule is stated per cluster and the map is per document, which are not the same scope: where two clusters of one document reach one gid with different strings, OPEN-14 states the tiebreak.

   **The advance is in this list for the tag's own reason, and neither alternative is the cheaper route it looks like** (RE-765; it closes FS-07 OPEN-6). FS-07 §4 emits a run's glyphs as a `TJ` array whose adjustments encode `(nominalAdvance − adv_k) × 1000 / size`, and records a CIDFont `/W` array beside it. `adv_k` is the IR's own shaped advance (FS-08 §3.1), so `nominalAdvance` can only be the **font's** advance for that gid — the width a viewer applies by itself — because that is the only quantity a `TJ` adjustment corrects; read as `adv_k` every adjustment is identically zero and the rule is vacuous. The number is inside the bytes FS-07 already receives, since §11.2 retains `head`, `hhea` and `hmtx`. What FS-07 has no way to do is read them. An `InternalsVisibleTo` grant onto this front's sfnt reader would not give it one — FS-07 §1 puts `Rendlio.Render.Pdf` on `Rendlio.Ir` and `Rendlio.Report` alone and never on `Rendlio.Text`, and visibility is not a reference — and parsing `hmtx` on the far side would put a second sfnt reader in the tree, two implementations of one format free to disagree about a face both fronts have to agree on. So the advance travels with the bytes exactly as the tag does: FS-07 consumes it and never derives it. **Exactly one sfnt reader exists in the tree** — this front's, the one `Rendlio.Text.csproj` keeps internal — and this clause is what keeps it the only one.

   **Design units, and `unitsPerEm` travels with them.** A `/W` array wants `advance × 1000 / unitsPerEm`, and that scaling is FS-07's to do rather than this front's. Design units are what the retained `hmtx` inside the subset holds, so the handoff and the embedded font program state one number instead of two — which is the agreement PDF requires between a `/W` array and the font file it describes, and is why the map is read out of the **subset** rather than out of the source face. (§11.2 copies `hmtx` verbatim and §11.3 keeps original glyph ids, so today the two are the same numbers; reading the subset is the reading that stays true if either rule ever moves.) Scaling here would also round-trip an exact integer through binary floating point for every face whose em is already 1000, where the design units *are* the `/W` values. The em is not recoverable on the far side either — it is one more table read, `head.unitsPerEm` — so it is handed over beside the advances.

   **The map is total over the retained gid set**, unlike the `gid → unicode` one, which is partial because only a cluster's lead glyph has a string. `hmtx` defines an advance for every glyph a face declares — past `hhea.numberOfHMetrics` the trailing-advance run repeats the last entry, as §4 already states for the MDW — so totality costs nothing, and it is what lets FS-07 write a `/W` entry for every glyph the document draws rather than leaving one of them to PDF's `/DW` default.
7. FS-07 §11 also needs the **face behind an `IrFontId`** — a second handoff, distinct from item 6's per-font subset one and with a different consumer: the PNG rasteriser builds an `SKTypeface` from the bytes and has no `EmbedFont` call to receive them through. This front's side of it is the accessor named in §1, `FontResolver.GetFace(int irFontId)` → `ResolvedFont`. What it is **not** is a project reference on this assembly — `Rendlio.Text` references `Rendlio.Model` and `Rendlio.Ooxml`, so one would hand the rasteriser a transitive path to the spreadsheet model against FS-00 §3 R1. How the rasteriser does reach it is **FS-07 §11's rule and is stated there, not restated here** (RE-661).

## 12. Line-break opportunities (UAX #14, consumed by FS-03 §8.5)

Where a line **may** be broken. This section classifies opportunities; it does not take them — FS-03 §8.5 does, because only it knows the column width, the indent and the shaped advance of a candidate prefix. FS-06's §6 input is "one visual line segment (FS-03 has already applied wrapping)", and this section is the service that lets FS-03 get there.

**The unit is UAX #14's, at Unicode 15.1.0** — the version §6.2's script itemization already answers about (HarfBuzz 8.3.1's own tables) and the version §6.3's `Bidi_Class` table is derived from, so the three are answering about one Unicode. `Line_Break` is a committed table in `Rendlio.Text`, derived from the UCD by the same procedure and reviewed as the same kind of data diff; the licence of the Unicode data it is derived from is ADR-017's subject.

1. **Classify.** Every code point gets its `Line_Break` class with rule LB1 already applied: `AI`, `SG` and `XX` become `AL`; `SA` becomes `CM` where General_Category is `Mn` or `Mc` and `AL` otherwise; `CJ` becomes `NS`. `CB` is the one of the six the annex resolves inside the rules (LB20) and is left alone. LB1's resolution is applied **at derivation time and not per call**, because the alternative reads a locale and this engine has none (FS-00 §3 R4).
2. **Fold.** LB9 and LB10: `X (CM | ZWJ)*` is one unit of class `X`, and a mark that could not attach is `AL`.
3. **Decide.** Rules LB2–LB31 in the annex's order, first match wins, with **one tailoring** (below).
4. **Report** the text as break units, in order: the string tiled by the pieces between consecutive opportunities, each a `(start, length)` into **the string the caller passed** — not into §6.1's filtered form, because §8.5 breaks the logical string and shapes each resulting line afterwards (its step 3). Each unit also carries whether the break at its end is a **hard** one (LB4/LB5: `BK`, `CR`, `LF`, `NL`); the end of the text is not reported that way, LB3's break there being a position rather than a character.

**Mandatory breaks are reported here even though FS-03 §8.5 step 1 splits on LF itself.** Not a duplication: LB4, LB5 and LB6 are in the annex's non-tailorable section and the soft opportunities around a hard break are computed from them, so a front that suppressed them would silently answer a different question at those positions. The two rules are also not the same set — U+000B, U+000C, U+0085, U+2028 and U+2029 are hard breaks to UAX #14 and are not U+000A — so a caller that has split on LF alone still meets them here. §8.5 step 1 stays as FS-03 writes it; the two agree on U+000A by construction.

**The one tailoring: numbers follow UAX #14 §8.2 Example 7, not the annex's default LB25.** Example 7 replaces LB25 with five regular-expression rules and tailors LB13 alongside them, and Unicode's own conformance data (`LineBreakTest.txt`, whose header says so) is generated under it. Two reasons, in this order. It is the only executable oracle UAX #14 has, so implementing anything else would make "conformant" a claim nothing in the tree could check. And it is the better rule for a spreadsheet: the annex itself calls the default LB25 an approximation of the number pattern, and this is the pattern — `$(12.35)`, `2,1234` and `2026-11-17` stay whole where the approximation would let a line break inside them. **No other tailoring is applied**, and the locale-dependent ones the annex describes (§8's Korean and Japanese modes) are not reachable: two boxes must break one cell in one place (FS-00 §3 R4).

**The dictionary languages, and the one deviation this section owns.** UAX #14 class `SA` covers the scripts whose line breaking the annex leaves to a dictionary — Thai, Lao, Khmer, Burmese and their neighbours — and LB1 resolves them here to `AL`/`CM`, which is the annex's own stated default for an implementation without one. This engine has no dictionary and will not acquire one by reading the host's (ICU is host state; FS-00 §3 R4), so a run of Thai offers **no interior opportunity**: such a cell breaks at its spaces and nowhere else, and a long enough run overflows under §8.5 step 2's single-unit rule rather than wrapping. That is a documented deviation from correct breaking for those scripts and it is not silent (FS-00 §10). The entry belongs at the point of use, since a report entry needs a location and this front is handed a string: **the consumer records `F-TXT-linebreak` as `approximated`** for a cell that needed a soft break and whose text carries an `SA`-derived character, with a `detail` naming the script. No warning code — FS-00 §8 closes the W5xxx set and this section adds none. What Excel does with the same cell is unmeasured and is OPEN-16.

**Determinism.** The answer is a function of the string and the committed tables alone: no network, no clock, no host locale, no ICU break iterator (FS-00 §3 R4, RENDLIO001/002).

Implemented in `Rendlio.Text` as `LineBreaker.Segment` over `LineBreakUnit`, with the `Line_Break` table and the three side tables LB15a/LB15b, LB30 and LB30b consult in `LineBreakProperty`. The deviation above needs a fourth table that no rule consults, because LB1 is applied at derivation time and `Line_Break` alone can no longer say which letters were `SA`: the pre-LB1 extent and the script each part of it belongs to are kept beside the others, and `LineBreaker.DictionaryScripts` is what the consumer asks for the `detail` — empty for text this engine breaks correctly, which is the ordinary case. `LineBreakProperty` also holds the five UCD source URLs and their SHA-256s, so a re-derivation can prove it read the same bytes.

## Feature registry entries

| id | title | milestone |
|---|---|---|
| F-TXT-resolution | Font resolution pipeline with honest substitution reporting | M1 |
| F-TXT-fonts-dir | User fonts via --fonts-dir / RENDLIO_FONTS_DIR | M1 |
| F-TXT-system-fonts | Opt-in system font lookup | M1 |
| F-TXT-bundled | Bundled Carlito/Caladea OFL faces | M1 |
| F-TXT-metric-subst | Metric substitution map (Calibri, Cambria, Aptos, Arial, Times) | M1 |
| F-TXT-shaping | HarfBuzz shaping, kerning, standard ligatures | M1 |
| F-TXT-vertalign | Superscript/subscript runs | M1 |
| F-TXT-underline | Underline single/double/accounting variants | M1 |
| F-TXT-strike | Strikethrough | M1 |
| F-TXT-vertical | Vertical stacked text (rotation 255) | M1 |
| F-TXT-rtl | UAX#9 bidi + RTL alignment flip | M4 |
| F-TXT-cjk | CJK rendering (user fonts; hardened chain) | M5 |
| F-TXT-fallback-config | Deterministic configurable fallback chain | M5 |
| F-TXT-linebreak | UAX#14 line-break opportunities for wrapping | M1 |
| F-TXT-subset | Deterministic glyph subsetting for embedding | M1 |
| F-TXT-synthetic-style | Synthetic bold/oblique | OUT |

## Warning codes

| Code | Severity | Message template | When |
|---|---|---|---|
| W5001 | warn | Font '{requested}' has no metric-compatible substitute; used '{used}'. Column widths and line breaks may drift from Excel. | Aptos/Aptos Narrow (or any missing-default mapping) resolved |
| W5002 | info | Font '{requested}' substituted by metric-compatible '{used}'. | metric-substitute rows |
| W5003 | warn | Font '{requested}' not available; fell back to '{used}'. | fallback resolution (step 5/6, Arial/Times rows) |
| W5004 | warn | {count} character(s) in {location} have no glyph in any available font; rendered as placeholder. | missing glyphs after full chain |
| W5005 | warn | Right-to-left text detected in {location}; rendered left-to-right (RTL support arrives in a later release). | M1/M2 only; retired at M4 |
| W5006 | warn | CJK text detected in {location} with no covering font; supply one via --fonts-dir (e.g. Noto Sans CJK). | uncovered CJK runs |
| W5007 | warn | Font file '{file}' in fonts directory could not be read; ignored. | unparseable file in step 1 |
| W5008 | warn | Font '{family}' forbids embedding (fsType); not used. | restricted-embedding font rejected |
| W5009 | info | Style {bold/italic} of '{family}' not available; used '{style}'. | family matched, style face missing |

## Fixtures

| Fixture id | Exercises | Key assertions |
|---|---|---|
| TXT/resolve-fonts-dir | step-1 resolution beats bundled | IR fonts[0].sourceSha256 = user font hash; no substitutions in report |
| TXT/resolve-metric-subst | Calibri/Cambria mapping | substitutions has both entries, reason metric-substitute; W5002 ×2 |
| TXT/resolve-aptos | missing-default path | used=Carlito, reason missing-default, W5001, status approximated |
| TXT/resolve-fstype-restricted | fsType gate | restricted font skipped, W5008, next source used |
| TXT/shape-kern-liga | feature set of §6.5 | golden IR glyph gids/advances stable; ties to OPEN-3 |
| TXT/metrics-default-row-height | §5 metrics + derivation | all nine `FontMetrics` ratios of all eight vendored faces; hhea-wins on Caladea (the face that can discriminate); the `OS/2` fallback and the zero-fallbacks on synthetic faces; Carlito 11pt → 18 px → 20 px → **defaultRowHeightPt = 15.0**, which is §5's acceptance anchor reached exactly (OPEN-13) |
| TXT/default-row-height-excel-sweep | §5 derivation vs Excel (OPEN-2) | eight **Excel-authored** workbooks, Normal = Calibri at 8/9/10/11/12/14/18/24 pt, each stating its own `sheetFormatPr/@defaultRowHeight` — the oracle side of §5, not a parse fixture. Every reading is a whole number of device pixels at the authoring display's DPI (`ceilToTwip(N × 72/dpi)`); the eight SHA-256s are pinned in the probe record and asserted against the committed bytes |
| TXT/vertalign-super-sub | §7 factors | glyph size = 2/3, baseline offsets per §7 in golden IR |
| TXT/underline-variants | §8 all four kinds + strike | FillRect geometry matches the table formulas exactly, in a canonical golden op list: op order run-then-rules, the double's `+ 2t` gap, the 0.5 pt floor engaged at 5 pt with the strike beside it unfloored, the accounting spans equal to the supplied `CellContentSpan`, §7's reduced size and shifted baseline on a struck superscript, and OPEN-6's trailing space inside `wRun`. Ties to OPEN-5 and OPEN-6; listed under `F-TXT-underline` **and** `F-TXT-strike` |
| TXT/vertical-255 | §9 stacking | per-cluster yBaseline pitch = lineHeightPt; centred x |
| TXT/rtl-detect-m1 | M1 bidi detection | W5005 present, F-TXT-rtl unsupported, dir=ltr |
| TXT/cjk-detect | §10 detection | two sheets, all five scripts: W5006 once per **sheet**, F-TXT-cjk `unsupported` once per **cell** with the §10 detail, gid 0 glyphs, W5004 beside it; with a covering face in fonts-dir: real gids, no W5006, `rendered`. The face is a purpose-built fixture-local stand-in for the Noto guidance — a bundled or vendored CJK font is what §10 rules out |
| TXT/linebreak-uax14 | §12's classification, both halves | **Unicode's own `LineBreakTest.txt` for 15.1.0, whole and unedited** — all 10,274 cases, its SHA-256 pinned in the suite, so "UAX #14 conformant" is a measurement and not a claim; beside it seven workbook cells whose break units are the ones a spreadsheet produces, each written out in full rather than counted: an ordinary sentence, `$1,234.56` and `2026-11-17` held whole by the Example 7 tailoring, `person(s)` (LB30), `state-of-the-art` (LB21, the hyphen that *does* break), a no-break space (LB12/LB12a), and two ideographs (LB31). The workbook's cells are read back out of the committed bytes and held to the strings the assertions break, so the no-break space cannot be lost in the round trip |
| TXT/subset-determinism | §11 tag + bytes | two runs → byte-identical subset, same TAG; both pinned by constant, so win-x64 and linux-x64 assert against the same two values; gid 0 retained, unused `glyf` entries empty at their original ids, `cmap` round-trips the retained code points, `name` ids 1/2/6 only, `post` v3.0 |

## Traceability

| URS requirement | Covered by |
|---|---|
| URS-ENG-FNT-01 (faithful font resolution, no silent substitution) | §1, §3, Warning codes |
| URS-ENG-FNT-02 (self-contained: bundled open fonts, no system dependency) | §1 step 2 rationale, §2 |
| URS-ENG-FNT-03 (deterministic output) | §1 scan order, §11.5, §12 (committed Unicode tables, no host ICU) |
| URS-ENG-TXT-01 (rich-text runs, vertAlign, underline, strike) | §6–§8 |
| URS-ENG-TXT-02 (rotation incl. 255) | §9 |
| URS-ENG-TXT-03 (RTL first pass M4, CJK M5) | §6.3, §10 |
| URS-RPT-01 (compat report lists every approximation) | §1 reporting contract |

Exact URS clause numbers are bound in the FS-00 traceability matrix; IDs above use FS-00's naming scheme.

## Open decisions

| # | Decision | Discovery task |
|---|---|---|
| OPEN-1 | Bundle Liberation Sans/Serif (Arial/Times metric substitutes) at M4? | Verify Liberation 2.x licence is SIL OFL 1.1; measure package-size delta; if accepted, move Arial/Times rows in §3 to metric-substitute and retire their W5003. |
| OPEN-2 | ROW_PADDING_PX constant (provisional 2), and — since RE-479 — whether §5's derivation can be exact at all | **The sweep has been run (RE-479) and the constant is unchanged at 2.** Evidence: `spec/fixtures/TXT/default-row-height-excel-sweep/` (eight Excel-authored workbooks, Normal = Calibri at 8/9/10/11/12/14/18/24 pt), driver `tools/oracle-probe/fs06-open-2.ps1`, record [`docs/internal/oracle-probes/FS-06-open-2-row-padding.md`](../internal/oracle-probes/FS-06-open-2-row-padding.md) §§6–10. It split OPEN-2 into two rows' worth of question and answered neither in full, so the row stays. **(a) The constant is still unmeasured, for a reason worth knowing:** every one of 57 readings across eight families and 29 sizes is `ceilToTwip(N × 72/dpi)` for an integer `N` — Excel stores a whole number of *device* pixels at the host display's DPI, and the sweep box was at 168 dpi, so its readings are not on §5's 96-dpi pixel grid and the padding they imply (0.2 to 1.6 px, and −0.13 to +4.33 over a wider size range) is a difference between two grids rather than a padding. At 96 dpi the same model reduces to a whole number of 96-dpi pixels, which is §5's own shape. Re-take on a display at 100% scaling — including half-point sizes, which this Excel build's COM refused — and `padPx96` becomes an integer per size, making "is it constant" a yes/no. **(b) A finding against the rule's shape, which no re-take can rescue:** Excel gives Arial 52 device px and Times New Roman 53 at 18 pt (and 24/25 at 8 pt, 70/71 at 24 pt) although both faces take rule 1 and both sum to 2355 design units over a 2048 em, so §5 derives one line height for them. One line height cannot yield two row heights, so no padding value makes §5 exact across families; Excel is measuring something outside the metric tables. Deciding what §5 should do about that — documented approximation with a report entry at the point of use, or a narrower derivation — is a plan-level call and the reason this row is no longer only about a constant. |
| OPEN-3 | Excel's OpenType feature set (kern/liga/calt) | Author a diagnostic font where each feature substitutes visually distinct glyphs; render in Excel; encode confirmed flags in §6.5. |
| OPEN-4 | Super/subscript scale and baseline-shift factors | Excel fixture, 400% zoom screenshots, measure glyph size and shift; replace §7 constants. **§7 is implemented and the fixture is committed** (RE-398): `spec/fixtures/TXT/vertalign-super-sub` renders the x² / H₂O pattern at 11 pt and, in a third cell, both directions at 24 pt beside 11 pt baseline runs — which is what makes "computed from the **original** run size" falsifiable, since at one size a shift taken off the reduced size is still a plausible superscript. All three factors live behind named constants in one place, `VertAlignGeometry` in `Rendlio.Text`, so OPEN-4 has exactly one place to move them; what the rig has to measure and the table its readings go in are [`docs/internal/oracle-probes/FS-06-open-4-vertalign-factors.md`](../internal/oracle-probes/FS-06-open-4-vertalign-factors.md). The four documents that must move together are listed there, and an executable assertion holds three of them to the constants the code applies. **Still open**, and only the rig can close it: nothing in the tree has compared any of the three against Excel. |
| OPEN-5 | Accounting underline exact position and edge gaps | Excel fixture with accounting underlines at several sizes/column widths; measure; encode §8 rows. **§8 is implemented and the fixture is committed** (RE-399): `spec/fixtures/TXT/underline-variants` carries `singleAccounting` and `doubleAccounting` beside `single` and `double` at one size, so the accounting offset is measurable as a *difference* from the ordinary one rather than as an absolute reading. Two numbers are provisional and live behind named constants in one place, `DecorationGeometry` in `Rendlio.Text` — the `+ t` offset (`AccountingOffsetThicknesses`) and the zero edge gap (`AccountingEdgeGapPt`), the second of which is this front's reading of "full cell content width" and not a measured value. What the rig has to measure and the table its readings go in are [`docs/internal/oracle-probes/FS-06-open-5-accounting-underline.md`](../internal/oracle-probes/FS-06-open-5-accounting-underline.md); the four documents that must move together are listed there, and an executable assertion holds three of them to the constants the code applies. The rig needs a **second size** the fixture does not carry, because the engine needs none — the probe sheet says how to make one. **Still open**, and only the rig can close it: nothing in the tree has compared either number against Excel. |
| OPEN-6 | Tab character rendering and trailing-space underline span | Excel fixture with embedded tabs and trailing spaces under single underline; observe; encode in §6.1/§8. **The §8 half is implemented and its fixture is committed** (RE-399): `spec/fixtures/TXT/underline-variants` cell `A8` is `trail ` under a single underline, and its rule spans the trailing space because `wRun` includes it. The inclusion is made by *not* being made — the advance arrives already summed over the run's glyphs and a space is a glyph like any other — so it is named anyway, as `DecorationGeometry.SpanIncludesTrailingSpace`, and that constant plus `TextDecorator` are the one place a trim would go. The §6.1 half is `TextFilter.TabReplacement`, unchanged. Still open in both halves: nothing has compared either against Excel. |
| OPEN-7 | Which face of a `.ttc` collection does resolution use? | §1 step 1 scans `.ttc`, but `ResolvedFont` carries no face index and `FontBytes` is "the complete font file", so a collection has no stated resolution. Decide whether §1 enumerates every face of a collection as its own candidate (adding a face index to `ResolvedFont`, which §11's subset tag then has to include) or refuses collections with W5007; encode in §1 step 1 and in the `ResolvedFont` record. Until then `Rendlio.Text`'s sfnt reader refuses a `ttcf` header rather than defaulting to face 0. |
| OPEN-8 | Which `name` record does §1's family matching read, and does an ID-16 match outrank an ID-1 one? | §1 says "compare the requested family against OpenType `name` IDs 16 then 1", and a font may declare either id several times — once per platform, encoding and language. Two sub-decisions follow and neither is stated: which of several records of one id counts, and which candidate wins when one file matches on ID 16 and another on ID 1. Until settled, `Rendlio.Text` matches against **every** readable record of both ids and lets §1 step 1's scan order break the tie, so no preference is invented in code; the §4 `cmap` preference is the shape a resolution should take. Discovery: assemble a face declaring a different family in ID 16, ID 1 and a second ID 1 localisation, render a workbook naming each in Excel, and encode which one it honours in §1. |
| OPEN-9 | When a font declares both `OS/2.fsSelection` and `head.macStyle` and they disagree, which does §1's style matching read? | §1 writes the two sources as "`OS/2.fsSelection`/`head.macStyle`" and says nothing about the disagreement, which real fonts do carry. Until settled, `Rendlio.Text` reads `fsSelection` whenever the font has an `OS/2` table long enough to hold it and `head.macStyle` otherwise, so every font has an answer and it does not depend on which table was looked at first. Discovery: build a face whose two fields contradict each other, request its family in Excel in both styles, observe which face is drawn, and encode the precedence in §1. |
| OPEN-10 | Is §1's "Unicode case-fold" simple or full folding? | The two differ on exactly the characters a family name can carry — full folding maps `ß` to `ss` and `ﬁ` to `fi`, simple folding leaves both — so "Straße" and "STRASSE" are one family under one reading and two under the other. Until settled, `Rendlio.Text` uses `StringComparer.OrdinalIgnoreCase`, which is simple folding and, unlike every culture-aware comparison the framework offers, is independent of the host's ICU build — FS-00 §3 R4 rules out a match whose answer depends on the machine. Discovery: name a face `Straße`, request `STRASSE` in Excel, observe whether it resolves, and encode the folding in §1. |
| OPEN-11 | Does one face reached by two spellings of one honoured family get one `fonts[]` row or two? | §1 honours the requested spelling — `UsedFamily` is what the workbook asked for, so a case difference is not a substitution — and FS-08 §3 makes `fonts[].family` the family actually used. The two together make `Arial` and `ARIAL` over one file two rows and two `IrFontId`s, and §11 subsets and embeds per font id, so that face is embedded twice. Neither §1 nor FS-08 §3 says whether that is intended. Until settled, `Rendlio.Text` keeps the spelling and takes the second row; padding alone does not split a family, because §1 matches trimmed and the trimmed spelling is what reaches the IR. Discovery: name one family in two cases across two cell styles of one workbook, convert, and weigh the second row against the embedded bytes; if it is not worth them, encode in §1 that the id folds case while `fonts[].family` keeps the first spelling seen, and say so in §11. |
| OPEN-12 | What does §1's scan cost, and does FS-12 §5 need a bound for it? | §1 matches on a face's own `name`, `OS/2` and `head` tables, so both scanned steps must open every file their source offers before they can answer anything — on a stock Windows install ~579 `.ttf` and ~15 `.ttc`, and a collection is opened once per face it contributes and then refused (OPEN-7). `Rendlio.Text` keeps none of those bytes — one file at a time while scanning, then only the faces the IR carries — so nothing accumulates against FS-12 §5's memory cap; the reads themselves are unbounded, and FS-12 §5, the single source of truth for every quantitative limit, has no row for either font source. Discovery: measure the wall-clock and byte cost of `--use-system-fonts` on stock Windows and Ubuntu installs; decide whether step 2 may read only the table directory and the three tables it matches on, and whether FS-12 §5 gains a scan bound. |
| ~~OPEN-13~~ **RESOLVED** (RE-392) | **§5's default-row-height derivation did not reach §5's own acceptance anchor, and FS-03 §3.2 stated a different padding.** Measured against the committed `Carlito-Regular.ttf` (upem 2048, `hhea` 1950/−550/0, sha256 `f6418f70…`): rule 1 applies, `lineHeightPt(11) = 2500/2048 × 11 = 13.427734375`, `lineHeightPx = ceil(17.903645833…) = 18`, so the then-provisional `ROW_PADDING_PX = 5` gave **23 px = 17.25 pt** against the anchor's 20 px = 15 pt, with no rounding reading that rescued it. The padding that reaches the anchor from that line height is **2**, which is also what FS-03 §3.2 step 4 independently states ("1 px padding top + bottom", `need = RoundUpToMultipleOf((contentH + 1.5), 0.75)`), and whose own sanity anchor — "lineHeight ≈ 13.4 pt → need ≈ 14.9 → 15 pt = Excel's default" — is the same 13.4 computed here. Two normative texts disagreed on one constant while agreeing on the line height, on the 15.0 pt answer and on Excel's behaviour; the likely origin of the 5 is FS-03's *column*-width formula (`base × MDW + 5`: 2 px each side plus a gridline), which a row has no gridline term for. | **Resolved: `ROW_PADDING_PX = 2`**, on arithmetic alone and with no Excel probe — 2 reconciles §5 with its own anchor and with FS-03 §3.2 everywhere, and §5's `hhea` precedence is untouched (the `sTypo` reading that would rescue 5 contradicts §5's stated source order and its inclusion of `LineGap`, and stays rejected). Pinned by executable assertion — `DefaultRowHeightTests.The_derivation_reaches_FS06_5s_acceptance_anchor_FS06_OPEN13` — rather than by prose, and `ROW_PADDING_PX` is internal to `Rendlio.Text` so there is exactly one place for OPEN-2 to move it again. **What is not resolved is OPEN-2**: 2 is fitted at a single size, and whether the padding is a constant across sizes is the eight-size sweep, tracked as RE-479. Full working, including the table the rig's readings go beside: `docs/internal/oracle-probes/FS-06-open-2-row-padding.md`. |
| OPEN-14 | §11.6 states the `gid → unicode string` rule per cluster, and the map it builds is per document. Which string wins when two clusters of one document reach one gid with different ones? | The two scopes really do differ, and §6.4's own example is the case: Carlito's `cmap` maps no U+0301 yet Carlito draws `e`+U+0301 as the one composed glyph U+00E9 also maps to, so a workbook carrying both spellings reaches gid 2007 from a one-character cluster and from a two-character one. Both are truthful `ToUnicode` entries for that glyph and the clause chooses neither. Until settled, `Rendlio.Text` keeps the **shortest** string and breaks a length tie **ordinally** — a property of the strings rather than of the order the cells were shaped in, which is what FS-00 §3 R4 needs of a map a deterministic `ToUnicode` CMap is written from; first-seen would make two sheet orders two PDFs. **Shortest is chosen for determinism alone, and it is not the better extraction in general** — the vendored Carlito's `fi` ligature is the counterexample, and it is reachable rather than hypothetical: gid 67 is led both by the one-character cluster U+FB01, which the face's `cmap` maps straight to it, and by the two-character cluster `f`+`i`, which `GSUB` reaches. Nothing in the pipeline normalises (§6.1's filter touches C0 alone), so a workbook spelling it both ways keeps U+FB01, and FS-07 §7 then extracts the presentation form from text a reader typed as two letters — which is the outcome §11.6's ligature-safe lead-glyph rule exists to prevent. No monotone length rule is right for both cases: longest-wins would take `f`+`i` here and the decomposed `e`+U+0301 there. Pinned by executable assertion — `FontSubsetterTests.A_gid_two_clusters_disagree_about_takes_the_shortest_string_FS06_OPEN14`, which asserts both orders of arrival, and `FontSubsetterTests.The_fi_ligature_is_the_case_where_shortest_wins_is_the_worse_extraction_FS06_OPEN14`, which pins the counterexample on the real face. Discovery: this is not an Excel question and no probe answers it — what settles it is FS-07 §7's `ToUnicode` writer meeting a real corpus workbook that carries both spellings, and a reader's judgement of what the extracted text should say. Both cases have to be weighed together, because they pull opposite ways: the composed/decomposed letter, where the shorter string is what a reader wants, and the ligature, where it is not. A rule that satisfies both is not a length rule — the shape to test is likely "prefer the spelling that is not a compatibility/presentation form", which is content-derived and therefore still deterministic. Encode the answer in §11.6 and delete this row. |
| OPEN-15 | What is §8's decoration *unit* — the styled run, the shaped run, or the cell? | §8's first sentence hangs the rects on "the corresponding `TextRun`", which §6.6 makes a **shaped** run, while its `wRun` is the advance of a **styled** run — the run whose `u` and `strike` asked for the decoration in the first place. The two differ in two reachable cases and the clause chooses neither. (a) **A styled run §6.4 split across two faces**: mixed-script underlined text is ordinary, and the two faces state different `post.underlinePosition` and `underlineThickness`, so per-shaped-run gives one rule per face — with a visible step where they meet — and per-styled-run gives one rule and has to pick a face to measure it from. (b) **A cell whose several runs each ask for an accounting kind**: the span is the *cell's*, so per-run gives several identical full-span rects, which rasterise as one line when the runs share a colour and as the last run's colour when they do not. Until settled, `Rendlio.Text` takes the **styled run**, spanning `ShapedLine.RunAdvancesPt` and measured from the metrics of the face that drew the run's first glyph, and emits (b)'s duplicates as the table literally states. Chosen because `underline`/`strike` are properties of a styled run in §6's own input tuple, and because §8's `wRun` is that run's advance; the face is the drawing one rather than the requested one so that every decorated run has an answer without a second resolution. Discovery: two Excel observations, both cheap and both visible at 400% zoom on the OPEN-5 rig — an underlined cell whose text forces a font fallback mid-run (does the rule step, or run straight?), and a two-run `singleAccounting` cell with two different run colours (one line or two?). Encode the unit in §8, and if it is the cell for the accounting kinds, say so there rather than leaving it to the caller. |
| OPEN-16 | Does Excel wrap a cell where §12 says a line may break — and what does it do with the two cases §12 decides on its own authority? | §12 is conformant to UAX&nbsp;#14 and conformance is not the same as agreeing with Excel, so two decisions in it are unmeasured against the oracle that matters. **(a) The Example 7 number tailoring.** `$1,234.56` and `2026-11-17` come back as one break unit each; under the annex's default LB25 they would offer interior opportunities. A narrow column holding either is the discovery: author one in Excel at a width that forces a wrap, print it, and read where the line fell. **(b) The dictionary languages.** A Thai run offers no interior opportunity at all, so a wrapped Thai cell overflows where Excel — which ships a dictionary — very likely wraps. Same rig, a Thai sentence in a narrow column. Whatever (b) returns, this engine will not follow it by reading the host's ICU (FS-00 §3 R4); what the answer decides is whether the `approximated` entry §12 obliges the consumer to record is the right remedy, or whether a bundled break table for those scripts earns its bytes. Neither half blocks §12: both are cases where the FS states a rule and the rule is honest about being one. |
