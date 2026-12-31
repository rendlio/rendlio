# `spec/fuzz-seeds/` — starting corpora for the FS-12 §14 fuzz targets

One directory per harness target, holding the inputs `afl-fuzz -i` starts from:

```
spec/fuzz-seeds/<Target>/<seed>
```

`<Target>` matches the harness target name exactly — the same string in
`tests/Rendlio.Fuzz/FuzzTargets.cs`, in the `.github/workflows/fuzz-nightly.yml` matrix, and here.
The nightly job fails the whole target outright when its seed directory is missing, and
`tests/Rendlio.Fuzz.Tests` asserts the three-way agreement on every PR so that failure is never
the first time anyone notices.

**Every file in a target directory is a seed.** `afl-fuzz` feeds the directory wholesale, so
nothing else may live in one — that is why this README sits at the root rather than one per
target.

**Every FS-12 §14.1 M1 target has a directory here.** A directory with no target behind it is
rejected by `tests/Rendlio.Fuzz.Tests`, and the nightly job treats an empty one as a hard error, so
neither an empty nor a placeholder directory is a way to reserve a name — the next `pending` target's
directory lands with its entry point, not before. See `tests/Rendlio.Fuzz/README.md` and
the unpublished fuzzing-ops note §1.

## Choosing seeds

FS-12 §14.2 seeds from `spec/fixtures/**`, extracted parts included. Three properties matter more
than volume:

1. **Small.** AFL's mutation budget is spent per byte. Every seed here is under 4 KB.
   The cap read 2 KB until RE-719 packed every generated fixture **stored** rather than deflated,
   so that a fixture's bytes are a function of its content and not of the .NET runtime that
   happened to pack it. A container seed is a whole OPC package, and storing put
   `traversal-part-names.xlsx` at 2,501 bytes; both seeds are still an order of magnitude below
   anything AFL would call a large input, and holding one fixture at 2 KB by leaving it deflated
   would have bought a round number at the price of the property.
2. **On the boundary.** A corpus of nothing but valid documents leaves the guards unexplored, and
   a corpus of nothing but rejects never reaches the code past them. Each target gets at least one
   clean input, and where a fixture already encodes a specific attack, that too.
3. **Distinct.** The budget is divided across the corpus, so a second seed that starts where
   another already starts buys nothing. No two seeds for one target hold the same bytes, and for
   `NumberFormatParser` no two rows of the provenance table below claim the same format code —
   both enforced, because the table grows by hand as fixtures land and the codes a new fixture
   repeats are the plain ones already here.

Deliberately *not* seeded: `spec/fixtures/SEC/ratio-bomb/`. Its `xl/sharedStrings.xml` inflates to
4 MB from 4 KB, and paying that on every execution would cost more fuzzing throughput than the
one ratio-guard branch it reaches is worth. The guard has a fixture; it does not need a seed.

## What is here, and where it came from

| Target | Seed | Provenance | Reaches |
|---|---|---|---|
| `OoxmlPackage` | `minimal-workbook.xlsx` | `spec/fixtures/PARSE/report-locations-truncate/input.xlsx`, byte-for-byte | The full §3 walk over a valid 5-part container |
| `OoxmlPackage` | `traversal-part-names.xlsx` | `spec/fixtures/SEC/zip-slip/input.xlsx`, byte-for-byte | §3.2 part-name validation — W8005 (`../../evil.xml`, `%2e%2e%2f…`) |
| `PackageParts` | `values-and-styles.parts` | Hand-authored (see below) | Content types, relationships, two sheets, styles, shared strings and a calculation chain that name each other: a clean read of the whole MODEL stage |
| `PackageParts` | `drawing-and-chart.parts` | Hand-authored (see below) | The same for core properties, a theme, a picture, a chart, and a macro part that is named and not there |
| `WorkbookXml` | `minimal-workbook.xml` | `xl/workbook.xml` extracted from the PARSE fixture above | A clean read to EOF |
| `WorkbookXml` | `technical-data-sheet-workbook.xml` | `xl/workbook.xml` extracted from `spec/fixtures/REAL/technical-data-sheet/input.xlsx`, byte-for-byte | The workbook part as Excel writes it, with its views and defined names |
| `SheetXml` | `minimal-sheet1.xml` | `xl/worksheets/sheet1.xml` from the PARSE fixture above | 25 rows of `<c><f>` — a clean read to EOF |
| `SheetXml` | `deep-nesting-sheet1.xml` | `xl/worksheets/sheet1.xml` from `spec/fixtures/SEC/deep-xml/` | §4.2 depth cap — W8010 |
| `SheetXml` | `doctype-sheet1.xml` | `xl/worksheets/sheet1.xml` from `spec/fixtures/SEC/xxe/` | §4.1 DTD prohibition and its W8009-vs-W1004 classification |
| `SheetXml` | `detect-only-parts-sheet1.xml` | `xl/worksheets/sheet1.xml` extracted from `spec/fixtures/PARSE/detect-only-parts/input.xlsx`, byte-for-byte | Hyperlinks, data validation, protection, an auto filter and columns: the content that is only noted (FS-01 §2.2) |
| `SheetXml` | `print-settings-sheet1.xml` | `xl/worksheets/sheet1.xml` extracted from `spec/fixtures/PARSE/print-settings/input.xlsx`, byte-for-byte | Every print setting of a sheet: page setup, margins, breaks, headers and footers (FS-01 §4.8) |
| `SheetXml` | `cell-types-all-sheet1.xml` | `xl/worksheets/sheet1.xml` extracted from `spec/fixtures/PARSE/cell-types-all/input.xlsx`, byte-for-byte | A cell of every type (FS-01 §4.3) |
| `SheetXml` | `priority-stop-sheet1.xml` | `xl/worksheets/sheet1.xml` extracted from `spec/fixtures/CF/priority-stop/input.xlsx`, byte-for-byte | Conditional formatting: rules with priorities, `stopIfTrue` and formulas, over merged cells |
| `SheetXml` | `x14-cfvo-twin-sheet2.xml` | `xl/worksheets/sheet2.xml` extracted from `spec/fixtures/CF/open-13-x14-cfvo-twin/input.xlsx`, byte-for-byte | A data bar stated twice, in the sheet and in its `x14` extension |
| `SheetXml` | `sparkline-winloss-sheet1.xml` | `xl/worksheets/sheet1.xml` extracted from `spec/fixtures/CF/sparkline-winloss/input.xlsx`, byte-for-byte | A group of sparklines in the extension list |
| `StylesXml` | `minimal-styles.xml` | Hand-authored (see below) | A clean read to EOF |
| `StylesXml` | `dxf-records-styles.xml` | `xl/styles.xml` extracted from `spec/fixtures/STY/dxf-records/input.xlsx`, byte-for-byte | Differential formats with every facet a rule can claim (FS-01 §6.2) |
| `StylesXml` | `gradient-m1-styles.xml` | `xl/styles.xml` extracted from `spec/fixtures/STY/gradient-m1/input.xlsx`, byte-for-byte | Gradient fills, linear and by path (FS-01 §6.5) |
| `StylesXml` | `fonts-theme-scheme-styles.xml` | `xl/styles.xml` extracted from `spec/fixtures/STY/fonts-theme-scheme/input.xlsx`, byte-for-byte | Fonts with every member, theme colours with tints, and both schemes (FS-01 §6.4, §6.7) |
| `StylesXml` | `colors-styles.xml` | `xl/styles.xml` extracted from `spec/fixtures/NUM/colors/input.xlsx`, byte-for-byte | A palette of the workbook's own (FS-01 §6.7.1) |
| `SharedStrings` | `minimal-sharedStrings.xml` | Hand-authored (see below) | A clean read to EOF, including `<r>`/`rPr` rich runs and `xml:space` |
| `SharedStrings` | `rich-text-escapes-sharedStrings.xml` | `xl/sharedStrings.xml` extracted from `spec/fixtures/PARSE/rich-text-escapes/input.xlsx`, byte-for-byte | Runs with properties, `_xHHHH_` escapes and phonetic runs (FS-01 §5) |
| `ThemeXml` | `cf-blocks-parse-theme1.xml` | `xl/theme/theme1.xml` extracted from `spec/fixtures/PARSE/cf-blocks-parse/input.xlsx`, byte-for-byte | A whole colour scheme, both font schemes and a format scheme (FS-01 §6.7.2) |
| `CalcChainXml` | `minimal-calcChain.xml` | Hand-authored (see below) | A clean read to EOF over a `<c>` chain using every attribute the part defines (`r`, `i`, `s`, `l`, `t`, `a`) |
| `TableXml` | `tables-table2.xml` | `xl/tables/table2.xml` extracted from `spec/fixtures/PARSE/tables/input.xlsx`, byte-for-byte | A clean read of a table with a total row and every flag stated |
| `PivotTableXml` | `tables-pivotTable2.xml` | `xl/pivotTables/pivotTable2.xml` extracted from `spec/fixtures/PARSE/tables/input.xlsx`, byte-for-byte | A clean read of a pivot table with a page field, from its `location` to the style that comes last |
| `DrawingXml` | `extent-drawing1.xml` | `xl/drawings/drawing1.xml` extracted from `spec/fixtures/LAY/drawing-extent/input.xlsx`, byte-for-byte | A clean read to EOF over all three anchor kinds (`twoCellAnchor`, `oneCellAnchor`, `absoluteAnchor`) across three namespaces (`xdr:`, `a:`, `r:`) — the anchor shell as a real producer writes it, with two `xdr:pic` carrying `r:embed`, an `xdr:sp` with an empty `txBody`, and a `cNvPr/@hidden` frame |
| `DrawingXml` | `shapes-drawing1.xml` | Hand-authored (see below) | FS-19 §1's shape half: an `xdr:sp` with `a:xfrm`, a preset geometry and its `a:avLst`, an `a:gradFill` whose stop carries three colour transforms, an `a:ln` with every enumerated attribute and both line ends, an `a:effectLst` and `a:sp3d`, and an `xdr:style`; an `xdr:cxnSp` with `a:stCxn`/`a:endCxn` and an `a:custDash`; and an `xdr:grpSp` nesting a second group over a member carrying `a:grpFill`, a hidden member and an `a:custGeom` with all five path commands |
| `DrawingXml` | `textbox-drawing1.xml` | Hand-authored (see below) | FS-19 §7's text half: an `a:bodyPr` stating every attribute and an `a:normAutofit`, paragraphs carrying `a:lnSpc`/`a:spcBef`/`a:spcAft` and all three bullet elements, an `a:br`, two `a:fld` (one with cached text and one without), an `a:endParaRPr`, both `+mn-lt`/`+mj-lt` faces — plus the three colour forms FS-19 states no rule for (`a:scrgbClr`, `a:hslClr`, `a:prstClr`) and two values outside their sets (`@w="-1"`, `@cap="slanted"`), so the seed starts on the W2002/W2010 boundary as well as on the clean one |
| `LegacyDrawingXml` | `embedded-objects-vmlDrawing2.vml` | `xl/drawings/vmlDrawing2.vml` extracted from `spec/fixtures/IMG/embedded-objects/input.xlsx`, byte-for-byte | A clean read of four shapes and the two shape types that Excel writes (FS-01 §4.13) |
| `LegacyDrawingXml` | `box-picture-and-controls.vml` | Hand-authored (see below) | Every attribute the reader takes, in each of its spellings: a box with a gradient and dashes, a cropped picture, a group, a button with a `<br>` in its text, a note, and types behind their shapes |
| `ChartXml` | `minimal-chart2.xml` | `spec/fixtures/CHT/detect-families/input.xlsx`, its `xl/charts/chart2.xml` byte-for-byte | FS-05 §12's detection table and §1–§2's model read over a clustered column: a series with both caches, a category axis and a value axis with their ids and crossings, gridlines and an axis number format |
| `SvgTranslate` | `icon-paths.svg` | Hand-authored (see below) | A clean icon read to EOF: a `<style>` block with two `MsftOfcThm_*` hooks and an `#id` rule, cubics, a smooth-curve shorthand, a relative command and a group transform |
| `SvgTranslate` | `shapes-transforms.svg` | Hand-authored (see below) | Every basic shape, a rotate-and-skew CTM, a non-default `preserveAspectRatio` and a dash array with an offset — three of FS-01 §2.1.1's `approximated` rows at once |
| `SvgTranslate` | `use-symbol-clip.svg` | Hand-authored (see below) | `defs`/`symbol`/`use` with a nested viewport, a `clipPath` of one axis-aligned rect, and a nested `svg` — the three constructs that need random access to an element the reader has passed |
| `SvgTranslate` | `not-carried.svg` | Hand-authored (see below) | §2.1.1's not-carried path: a gradient, a `filter`, `text` and `image` in one part, so the fallback branch and its single-entry rule are reached |
| `NumberFormatParser` | `literal-c0.fmt` | `spec/fixtures/NUM/cache-determinism/expected-strings.json`, the `formatCode` of a case there | A clean compile and a completed `Format`: literal-only section, no diagnostic |
| `NumberFormatParser` | `literal-c5000.fmt` | `spec/fixtures/NUM/cache-determinism/expected-strings.json`, the `formatCode` of a case there | As above; the fixture's three codes differ only in their literal |
| `NumberFormatParser` | `literal-c10000.fmt` | `spec/fixtures/NUM/cache-determinism/expected-strings.json`, the `formatCode` of a case there | As above |
| `NumberFormatParser` | `general.fmt` | `spec/fixtures/NUM/general-11char/expected-strings.json`, the `formatCode` every case there carries | §11's General algorithm reached through §16's numFmtId 0 — a clean compile, and the only seed whose section is General because the code asked for it |
| `NumberFormatParser` | `five-sections.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §3's four-section cap — W2101, General substituted |
| `NumberFormatParser` | `unterminated-quote.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §4's quoted-literal scan running off the end — W2101 |
| `NumberFormatParser` | `over-255-units.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §4's hostile limit — W2109, rejected on the length read before tokenizing |
| `NumberFormatParser` | `condition-on-section-3.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §4's "a condition on section 3+ is invalid" — W2101 |
| `NumberFormatParser` | `text-at-after-digit.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §3's text-section rule against a mixed section — W2101 |
| `NumberFormatParser` | `subsecond-overlong.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §4's `s.0` row — W2107, precision clamped to 3 digits |
| `NumberFormatParser` | `two-fill-tokens.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §4's `*x` row — W2108, the second fill emits nothing |
| `NumberFormatParser` | `cjk-era.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §4's `g`/`e` era tokens — W2102 twice, tokens dropped |
| `NumberFormatParser` | `thai-calendar-date.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §4's `B2` before a date — the Muslim calendar |
| `NumberFormatParser` | `lang-modifier.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §4's `[ENG]` rule stated by exclusion — W2102, token dropped |
| `NumberFormatParser` | `bracket-not-letters.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | the same rule's non-letters boundary — W2101, not W2102 |
| `NumberFormatParser` | `color-out-of-range.fmt` | `spec/fixtures/NUM/invalid-formats/expected-strings.json`, the `formatCode` of a case there | §14's `[ColorN]` operand range — W2101, the recognised-form-bad-operand boundary |
| `NumberFormatParser` | `currency-locale.fmt` | `spec/fixtures/NUM/locale-lcid/expected-strings.json`, the `formatCode` of a case there | §18 **row 43** — a non-empty currency literal, and rule 4's snapshot hit: LCID `0407` resolves to de-DE and replaces the section culture, no diagnostic. Hand-authored until `NUM/locale-lcid` landed the same code |
| `NumberFormatParser` | `unknown-locale.fmt` | Hand-authored (see *The `NumberFormatParser` corpus* below) | §15's other spelling, `[$-` LCID `]` with the currency literal empty, and rule 3's miss: LCID `0FFF` is unassigned, so W2104 and the engine culture |
| `NumberFormatParser` | `thai-calendar-bare.fmt` | Hand-authored (see *The `NumberFormatParser` corpus* below) | `B2` with nothing after it — a LiteralOnly section, a different path from `thai-calendar-date.fmt` |
| `NumberFormatParser` | `four-section-numeric.fmt` | Hand-authored (see *The `NumberFormatParser` corpus* below) | a clean four-section code — grouping, a skip, `[Red]`, a quoted literal and a text section |
| `NumberFormatParser` | `date-elapsed-fraction.fmt` | Hand-authored (see *The `NumberFormatParser` corpus* below) | a clean three-section code — an Elapsed, a Fraction with a fixed denominator, and a Scientific section |
| `NumberFormatParser` | `lone-surrogate.fmt` | Hand-authored (see *The `NumberFormatParser` corpus* below) | an unpaired high surrogate — W2101, and the proof the decode is total |
| `NumberFormatParser` | `colour-without-a-number.fmt` | Hand-authored (see *The `NumberFormatParser` corpus* below) | §14's `[ColorN]` with a blank where the number belongs — W2101 |
| `NumberFormatParser` | `fraction-percents-past-a-double.fmt` | Hand-authored (see *The `NumberFormatParser` corpus* below) | §9 step 1 past the end of a double: 153 `%` carry 1234.5 over it, where the search for a fraction once had no end |
| `NumberFormatParser` | `minute-second-subsecond-unseparated.fmt` | No fixture — was §16 id 47 until RE-777 corrected it to `mm:ss.0` | `mmss.0`: no separator at all between two date fields, so `mmss` is four letters the tokenizer splits unaided and §10.3 reaches minutes with nothing to lean on. Kept for that walk, which no other seed has, rather than for the id it used to carry |
| `NumberFormatParser` | `grouping-only.fmt` | `spec/fixtures/NUM/grouping-scaling/expected-strings.json`, the `formatCode` of a case there | §7 step 7's grouping over the full digit run, surplus included — a clean compile, no scaling |
| `NumberFormatParser` | `scale-thousands.fmt` | `spec/fixtures/NUM/grouping-scaling/expected-strings.json`, the `formatCode` of a case there | §7 step 2's one trailing comma — ÷10³, with §4's `,` reached in both of its meanings by one code |
| `NumberFormatParser` | `grouping-and-scale-millions.fmt` | `spec/fixtures/NUM/grouping-scaling/expected-strings.json`, the `formatCode` of a case there | §4's own `,` example — grouping and ÷10⁶ together, the two meanings at their largest separation |
| `NumberFormatParser` | `scale-millions-after-fraction.fmt` | `spec/fixtures/NUM/grouping-scaling/expected-strings.json`, the `formatCode` of a case there | step 2's commas trailing a *fraction* placeholder rather than an integer one |
| `NumberFormatParser` | `grouping-with-forced-pad.fmt` | `spec/fixtures/NUM/grouping-scaling/expected-strings.json`, the `formatCode` of a case there | step 7 counting a forced `0` pad as an emitted integer digit — grouping inside the pad |
| `NumberFormatParser` | `percent-trailing.fmt` | `spec/fixtures/NUM/percent/expected-strings.json`, the `formatCode` of a case there | §7 step 3's ×100 scale in its shortest spelling — one placeholder, one `%` |
| `NumberFormatParser` | `percent-after-fraction.fmt` | `spec/fixtures/NUM/percent/expected-strings.json`, the `formatCode` of a case there | step 3 with a fraction placeholder, so the scale runs before step 5's rounding |
| `NumberFormatParser` | `percent-twice.fmt` | `spec/fixtures/NUM/percent/expected-strings.json`, the `formatCode` of a case there | step 3's per-token multiplication — two `%` tokens, ×10⁴ |
| `NumberFormatParser` | `percent-quoted.fmt` | `spec/fixtures/NUM/percent/expected-strings.json`, the `formatCode` of a case there | §4's quoted-literal scan taking a `%` out of step 3 — the boundary a percent seed needs a partner for |
| `NumberFormatParser` | `percent-leading.fmt` | `spec/fixtures/NUM/percent/expected-strings.json`, the `formatCode` of a case there | a `%` *before* the placeholders — step 3 scales wherever the token sits, step 10 emits it where it sits |
| `NumberFormatParser` | `one-forced-digit.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | §18 row 7 — step 5's half-away-from-zero rounding, on the shortest numeric code there is |
| `NumberFormatParser` | `forced-digit-and-fraction.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | step 5's carry propagating out of the fraction into the integer digits |
| `NumberFormatParser` | `grouping-two-fraction-digits.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | §18 row 9 — rounding, grouping and two forced fraction digits in one code |
| `NumberFormatParser` | `optional-digits-only.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | step 6's own example — `#` only, so a zero integer part emits nothing |
| `NumberFormatParser` | `no-integer-placeholder.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | OPEN-18's shape — a section with no integer digit placeholder at all |
| `NumberFormatParser` | `space-pads-both-sides.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | §4's `?` on both sides of the decimal — step 6 and step 9's pads at once |
| `NumberFormatParser` | `space-pads-left-of-digit.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | OPEN-16's shape — `?` pads left of the first digit, so step 8's minus has to choose |
| `NumberFormatParser` | `forced-pads-both-sides.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | step 8's minus against forced `0` pads, which *are* integer digits |
| `NumberFormatParser` | `eight-forced-digits.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | §18 row 24 — eight forced digits over a five-digit value, so three placeholders pad |
| `NumberFormatParser` | `literal-before-digits.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | §18 row 47 — step 8's minus landing *after* a leading quoted literal |
| `NumberFormatParser` | `literal-between-digits.fmt` | `spec/fixtures/NUM/placeholders/expected-strings.json`, the `formatCode` of a case there | step 6's right-to-left assignment, told apart from the two wrong ones by a literal mid-run |
| `NumberFormatParser` | `date-iso.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §18 row 25 — §10.1 rule 4's arithmetic, and §10.3 reading `mm` as a month because no hour token precedes it |
| `NumberFormatParser` | `date-time-12-hour.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §18 row 26 — §10.4's 12-hour switch and the culture designators, in the one code where §10.3 has to answer month *and* minute |
| `NumberFormatParser` | `month-initial.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §10.3's `mmmmm` — the first *grapheme* of the month name rather than its first `char` |
| `NumberFormatParser` | `date-us.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §18 rows 29–30 — the code both fictitious 1900 dates are asserted through, and the only one whose day token can print `0` |
| `NumberFormatParser` | `time-seconds.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §18 row 31 — §10.2 step 1's finest displayed unit at the second, `mm` a minute after an hour token |
| `NumberFormatParser` | `time-hour-minute.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §18 row 35 — §10.2 step 2's rounding at the displayed minute, the step's whole point |
| `NumberFormatParser` | `minute-second.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §10.3's other direction — `mm` is a minute before a seconds token, in a section with no hour at all |
| `NumberFormatParser` | `date-time-24-hour.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §10.3's matrix at its widest — one section where the first `m` is a month and the second a minute |
| `NumberFormatParser` | `hour-only.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §10.2 step 1 above the minute — a section that rounds to the whole hour, which is what makes step 2 visible |
| `NumberFormatParser` | `overlong-runs.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §10's "a run of three or more behaves as the two-run", on the numeric hour and second tokens |
| `NumberFormatParser` | `overlong-name-runs.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | the same rule where the two-run is already a name — `ddddd` is `dddd`, `mmmmmm` is `mmmm` |
| `NumberFormatParser` | `weekday-abbr.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §10.1's weekday table through the abbreviated name, at serial 0 — where there is no real weekday to compute |
| `NumberFormatParser` | `weekday-full.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | the same table through the full name |
| `NumberFormatParser` | `weekday-and-date-abbr.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | the weekday table beside the date it comes from, across the leap-bug ladder's serial 59/60 step |
| `NumberFormatParser` | `weekday-and-date-full.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | the same pairing spelled out — the fictitious 1900-02-29 with its table weekday and its month name |
| `NumberFormatParser` | `long-date-us.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | ECMA-376's long-date shape, and the only date seed carrying a literal `,` inside the section |
| `NumberFormatParser` | `time-hour-minute-padded.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §10.1 rule 1's hash fill reached from a *date* section (a negative serial under 1900), and `hh` where `h` would not pad |
| `NumberFormatParser` | `time-12-hour.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §10.4's `AM/PM` with no date field in the section — the switch is the section's, not the date's |
| `NumberFormatParser` | `designator-upper-short.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | §10.4's `A/P` — the short designator rendered as written, upper case |
| `NumberFormatParser` | `designator-lower-short.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | the same token lower case, which is what makes "as written" observable rather than assumed |
| `NumberFormatParser` | `designator-lower-long.fmt` | `spec/fixtures/NUM/date-tokens/expected-strings.json`, the `formatCode` of a case there | OPEN-7's shape — a lower-case `am/pm`, shipped as the culture designators until the probe says otherwise |
| `NumberFormatParser` | `negative-parens-red.fmt` | `spec/fixtures/NUM/sections-basic/expected-strings.json`, the `formatCode` of a case there | §18 row 10 — §6 step 2.2's negative branch on \|v\|, with the parens and the `[Red]` the section supplies in place of a sign |
| `NumberFormatParser` | `grouping-one-fraction-digit.fmt` | `spec/fixtures/NUM/sections-basic/expected-strings.json`, the `formatCode` of a case there | step 2.1 — one section, so the minus is §7 step 8's rather than a section's |
| `NumberFormatParser` | `three-sections-zero-literal.fmt` | `spec/fixtures/NUM/sections-basic/expected-strings.json`, the `formatCode` of a case there | §18 row 11 — step 2.3's zero section, handed the literal `0` |
| `NumberFormatParser` | `empty-sections-hide-value.fmt` | `spec/fixtures/NUM/sections-basic/expected-strings.json`, the `formatCode` of a case there | §3's empty section — the value hidden, on the negative branch and the zero branch alike |
| `NumberFormatParser` | `negative-section-no-minus.fmt` | `spec/fixtures/NUM/sections-basic/expected-strings.json`, the `formatCode` of a case there | step 2.2 at its sharpest — \|v\| through a section that supplies no sign at all, so nothing prints one |
| `NumberFormatParser` | `negative-section-literal-minus.fmt` | `spec/fixtures/NUM/sections-basic/expected-strings.json`, the `formatCode` of a case there | the same shape with the `-` inside the section, where step 8 must not add a second one |
| `NumberFormatParser` | `three-literal-sections.fmt` | `spec/fixtures/NUM/sections-basic/expected-strings.json`, the `formatCode` of a case there | step 2.3 over three literal-only sections — selection with no digit placeholder anywhere in the code |
| `NumberFormatParser` | `red-number-and-text-section.fmt` | `spec/fixtures/NUM/sections-basic/expected-strings.json`, the `formatCode` of a case there | §3's removal of the text section from the positional list, so `k = 1`, and §14's colour on the section that survives it |
| `NumberFormatParser` | `text-section-after-zero-section.fmt` | `spec/fixtures/NUM/sections-basic/expected-strings.json`, the `formatCode` of a case there | §3's four-section table — the `@` removed leaves exactly the three numeric positions |
| `NumberFormatParser` | `unconditional-second-section.fmt` | `spec/fixtures/NUM/conditions/expected-strings.json`, the `formatCode` of a case there | §18 row 37 — §6 step 1.3's first unconditional later section, applied sign-preserved |
| `NumberFormatParser` | `two-conditions-literal-sections.fmt` | `spec/fixtures/NUM/conditions/expected-strings.json`, the `formatCode` of a case there | §18 rows 38 and 39 — steps 1.1, 1.2 and 1.4 from one code, three values apart |
| `NumberFormatParser` | `condition-on-first-section-only.fmt` | `spec/fixtures/NUM/conditions/expected-strings.json`, the `formatCode` of a case there | step 1's positional question answered by `S[0]` alone, and 1.1's match applied without negating |
| `NumberFormatParser` | `conditions-on-both-sections.fmt` | `spec/fixtures/NUM/conditions/expected-strings.json`, the `formatCode` of a case there | step 1.2 — the second section matching, also sign-preserved |
| `NumberFormatParser` | `unconditional-third-section.fmt` | `spec/fixtures/NUM/conditions/expected-strings.json`, the `formatCode` of a case there | step 1.3 reaching past a conditional `S[1]` to `S[2]` |
| `NumberFormatParser` | `coloured-conditions-no-match.fmt` | `spec/fixtures/NUM/conditions/expected-strings.json`, the `formatCode` of a case there | step 1.4 with a colour on every section — W2105 and the hash fill §14 has no selected section to colour |
| `NumberFormatParser` | `condition-equals-zero.fmt` | `spec/fixtures/NUM/conditions/expected-strings.json`, the `formatCode` of a case there | step 3's `=` as exact `double` equality |
| `NumberFormatParser` | `condition-not-equal-zero.fmt` | `spec/fixtures/NUM/conditions/expected-strings.json`, the `formatCode` of a case there | step 3's `<>` as `!=`, and 1.3 taking over where it is false |
| `NumberFormatParser` | `condition-with-scale-comma.fmt` | `spec/fixtures/NUM/conditions/expected-strings.json`, the `formatCode` of a case there | step 3 comparing the **raw** value against a section that then divides by 10³ |
| `NumberFormatParser` | `condition-with-percent-scale.fmt` | `spec/fixtures/NUM/conditions/expected-strings.json`, the `formatCode` of a case there | the same rule in the other scaling direction, against a ×100 section |
| `NumberFormatParser` | `era-ggg-e-date.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | §4's era row in the spelling the FS table prints, inside a **Date** program, which `cjk-era.fmt`'s LiteralOnly cannot reach |
| `NumberFormatParser` | `era-gg-e-date.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | the `gg` run — §4's longest match at length two |
| `NumberFormatParser` | `era-g-e-date.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | the `g` run at length one, the shortest era token there is |
| `NumberFormatParser` | `era-ggg-ee-date.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | the `ee` run — the last of the five spellings §4's era row names |
| `NumberFormatParser` | `era-ee-literal.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | an era token whose section is otherwise one literal — the LiteralOnly path reached through `e` rather than `g` |
| `NumberFormatParser` | `era-overlong-run.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | a run of four `g`, one token |
| `NumberFormatParser` | `era-bare.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | the era token as the whole code — a date section that prints nothing |
| `NumberFormatParser` | `dbnum1-number.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | §4's `[DBNumN]` half over a Number section — a bracketed modifier that changes no digit without a locale |
| `NumberFormatParser` | `dbnum2-grouping.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | the same before grouping and a fraction digit |
| `NumberFormatParser` | `dbnum3-forced-fraction.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | the same before forced decimals |
| `NumberFormatParser` | `dbnum4-date.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | the same at the operand's upper bound, before a Date section |
| `NumberFormatParser` | `thai-calendar-b1-iso.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | §4's `B1` spelling — the half of the row neither `thai-calendar-date.fmt` nor `thai-calendar-bare.fmt` carries |
| `NumberFormatParser` | `era-and-thai-calendar.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | an era token and a `B2` in one code, which desktop Excel refuses to load (the unpublished oracle-probe record FS-02-era-fixture-load §3) |
| `NumberFormatParser` | `dbnum-repeated-with-thai.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | two `[DBNumN]` in one section — W2101 |
| `NumberFormatParser` | `era-with-colour.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | §14's colour beside an era — two bracket families in one code |
| `NumberFormatParser` | `bracket-typo-letters.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | §4's by-exclusion row on a spelling that is simply a typo — the widening the note calls deliberate rather than a slip |
| `NumberFormatParser` | `condition-on-second-section-only.fmt` | `spec/fixtures/NUM/conditions/expected-strings.json`, the `formatCode` of a case there | **OPEN-21**'s shape — conditional mode entered from `S[1]`, with no later unconditional section for 1.3 to find |
| `NumberFormatParser` | `blue-with-trailing-literal.fmt` | `spec/fixtures/NUM/colors/expected-strings.json`, the `formatCode` of a case there | §18 row 42 — a named colour's fixed sRGB from §14's table, over a section carrying a quoted literal |
| `NumberFormatParser` | `colorn-off-by-one.fmt` | `spec/fixtures/NUM/colors/expected-strings.json`, the `formatCode` of a case there | §14's `palette[N − 1]` — `[Color3]` resolving to index 2 of the 56 entries `Compile` is handed |
| `NumberFormatParser` | `colorn-lowercase.fmt` | `spec/fixtures/NUM/colors/expected-strings.json`, the `formatCode` of a case there | §14's case-insensitivity on the `[ColorN]` spelling |
| `NumberFormatParser` | `named-colour-mixed-case.fmt` | `spec/fixtures/NUM/colors/expected-strings.json`, the `formatCode` of a case there | the same on a name, which takes §14's fixed table rather than the palette |
| `NumberFormatParser` | `colorn-lower-bound.fmt` | `spec/fixtures/NUM/colors/expected-strings.json`, the `formatCode` of a case there | the bottom of §14's `1…56` |
| `NumberFormatParser` | `colorn-upper-bound.fmt` | `spec/fixtures/NUM/colors/expected-strings.json`, the `formatCode` of a case there | the top of it — the index that makes `Compile`'s 56-entry contract load-bearing |
| `NumberFormatParser` | `text-at-in-fourth-section.fmt` | `spec/fixtures/NUM/text-at/expected-strings.json`, the `formatCode` of a case there | §18 row 40 — §3's count table making the fourth of four sections a text section, two of the three before it empty |
| `NumberFormatParser` | `text-at-after-literal.fmt` | `spec/fixtures/NUM/text-at/expected-strings.json`, the `formatCode` of a case there | §18 row 41 — a text-*only* code, so §12 rule 4 routes a number through §11's General string |
| `NumberFormatParser` | `text-at-twice.fmt` | `spec/fixtures/NUM/text-at/expected-strings.json`, the `formatCode` of a case there | §12 rule 2's "each `@` emits the cell text in full" — two of them in one section |
| `NumberFormatParser` | `fourth-section-literal-only.fmt` | `spec/fixtures/NUM/text-at/expected-strings.json`, the `formatCode` of a case there | rule 2's other half — a text section with no `@`, reached with three empty sections in front of it |
| `NumberFormatParser` | `text-at-inside-colored-literals.fmt` | `spec/fixtures/NUM/text-at/expected-strings.json`, the `formatCode` of a case there | §14's colour on a Text section rather than a Number one, with a quoted literal either side of the `@` |
| `NumberFormatParser` | `text-at-then-fill.fmt` | `spec/fixtures/NUM/text-at/expected-strings.json`, the `formatCode` of a case there | §4's `*` fill inside a text section — one fill token, so the clean side of `two-fill-tokens.fmt`'s W2108 |
| `NumberFormatParser` | `skip-width-then-text-at.fmt` | `spec/fixtures/NUM/text-at/expected-strings.json`, the `formatCode` of a case there | §4's `_` skip-width inside a text section, and the only seed here that carries one |
| `NumberFormatParser` | `text-at-alone.fmt` | `spec/fixtures/NUM/text-at/expected-strings.json`, the `formatCode` of a case there | a section that is nothing but `@` — §12 with no literal to hide a mistake in, and rule 4 over §11's whole branch table |
| `NumberFormatParser` | `two-fraction-digits.fmt` | `spec/fixtures/NUM/bool-error/expected-strings.json`, the `formatCode` eighteen of its cells carry | the plainest Number section §4 spells, which is what §13's cases exist to have *ignored*; `#,##0.00` and `000.00` were standing in for it |
| `NumberFormatParser` | `text-at-after-colored-literal.fmt` | `spec/fixtures/NUM/bool-error/expected-strings.json`, the `formatCode` of a case there | §14's colour behind a leading quoted literal — a code §13 ignores entirely and §12 would not |
| `NumberFormatParser` | `text-at-with-color.fmt` | `spec/fixtures/NUM/bool-error/expected-strings.json`, the `formatCode` of a case there | §14's `[Blue]` on a bare `@`, the shortest coloured code, and the only seed reaching that table row |
| `NumberFormatParser` | `colored-literal-only.fmt` | `spec/fixtures/NUM/bool-error/expected-strings.json`, the `formatCode` of a case there | §14's modifier on a LiteralOnly section — a colour with no placeholder of any kind to carry it |
| `NumberFormatParser` | `elapsed-hour-minute.fmt` | `spec/fixtures/NUM/elapsed/expected-strings.json`, the `formatCode` of a case there | §18 row 32 — §10.5 rule 1's absorbing `[h]` beside rule 2's `mm`, and the corpus's first bracketed elapsed token in a section of its own |
| `NumberFormatParser` | `elapsed-minute-second.fmt` | `spec/fixtures/NUM/elapsed/expected-strings.json`, the `formatCode` of a case there | §18 row 33 — rule 1 at the minute, and rule 3's two-letter form emitting four digits through a two-digit pad |
| `NumberFormatParser` | `elapsed-hour-minute-second.fmt` | `spec/fixtures/NUM/elapsed/expected-strings.json`, the `formatCode` of a case there | rule 2's whole modulo chain in one section — an absorbing hour, a minute and a second |
| `NumberFormatParser` | `elapsed-hour-literals.fmt` | `spec/fixtures/NUM/elapsed/expected-strings.json`, the `formatCode` of a case there | §4's quoted literals between elapsed fields — the one elapsed seed where the bracket is not adjacent to a `:` |
| `NumberFormatParser` | `elapsed-hour-padded.fmt` | `spec/fixtures/NUM/elapsed/expected-strings.json`, the `formatCode` of a case there | rule 3's zero-pad, `[hh]` where `[h]` would not pad — the elapsed twin of `time-hour-minute-padded.fmt` |
| `NumberFormatParser` | `elapsed-minute-only.fmt` | `spec/fixtures/NUM/elapsed/expected-strings.json`, the `formatCode` of a case there | rule 1 at the minute with nothing else in the section — the shortest elapsed code there is, and one byte from `[m]`'s four bracket-content neighbours |
| `NumberFormatParser` | `elapsed-second-only.fmt` | `spec/fixtures/NUM/elapsed/expected-strings.json`, the `formatCode` of a case there | rule 1 at the second, and the one bracket content whose scan continues past the `]` looking for a §10.6 run |
| `NumberFormatParser` | `subsecond-two-digits.fmt` | `spec/fixtures/NUM/subseconds/expected-strings.json`, the `formatCode` of a case there | §18 row 34 — §10.6's legal `.00` run, where `subsecond-overlong.fmt` carries only the clamped one |
| `NumberFormatParser` | `subsecond-one-digit.fmt` | `spec/fixtures/NUM/subseconds/expected-strings.json`, the `formatCode` of a case there | the same run one digit shorter, so §10.2 step 1's `10⁻ⁿ s` is reachable at two values of n |
| `NumberFormatParser` | `elapsed-subsecond.fmt` | `spec/fixtures/NUM/subseconds/expected-strings.json`, the `formatCode` of a case there | §10.6's run following a *bracket* rather than an `ss` — the other branch of the tokenizer's subsecond scan |
| `NumberFormatParser` | `date-time-padded.fmt` | `spec/fixtures/NUM/subseconds/expected-strings.json`, the `formatCode` of a case there | §10.2 step 2's rounding carrying a displayed minute into the calendar day — a date and a time in one section, with `mm` both a month and a minute |
| `NumberFormatParser` | `scientific-normalised.fmt` | `spec/fixtures/NUM/scientific/expected-strings.json`, the `formatCode` of a case there | §18 row 17 — §8's plain normalised form (`i = 1`), and step 6's exponent zero-padded to two digits |
| `NumberFormatParser` | `scientific-engineering-snap.fmt` | `spec/fixtures/NUM/scientific/expected-strings.json`, the `formatCode` of a case there | §18 row 18 — step 3's engineering snap, where `i = 3` makes the exponent a multiple of 3 |
| `NumberFormatParser` | `scientific-single-exponent-digit.fmt` | `spec/fixtures/NUM/scientific/expected-strings.json`, the `formatCode` of a case there | §18 row 48 — step 5's re-round overflow, the mantissa reaching `10^i` and bumping the exponent |
| `NumberFormatParser` | `scientific-minus-marker.fmt` | `spec/fixtures/NUM/scientific/expected-strings.json`, the `formatCode` of a case there | step 6's `E-` rule — the marker that signs a negative exponent only, against `E+`'s always |
| `NumberFormatParser` | `scientific-three-exponent-digits.fmt` | `spec/fixtures/NUM/scientific/expected-strings.json`, the `formatCode` of a case there | step 6's `MinDigits` pad at its widest, and the "more digits emitted if needed" clause beside it |
| `NumberFormatParser` | `fraction-one-digit.fmt` | `spec/fixtures/NUM/fractions/expected-strings.json`, the `formatCode` of a case there | §18 rows 19, 20 and 23 — §9 step 3's search at `Dmax = 9`, and step 4's blanked fraction area |
| `NumberFormatParser` | `fraction-two-digits.fmt` | `spec/fixtures/NUM/fractions/expected-strings.json`, the `formatCode` of a case there | §18 row 21 — step 3.3's semiconvergent, the candidate a plain convergent search misses |
| `NumberFormatParser` | `fraction-fixed-sixteenths.fmt` | `spec/fixtures/NUM/fractions/expected-strings.json`, the `formatCode` of a case there | §18 row 22 — step 2's fixed denominator, read off the literal; the same code `date-elapsed-fraction.fmt` carries beside two other sections |
| `NumberFormatParser` | `fraction-forced-placeholders.fmt` | `spec/fixtures/NUM/fractions/expected-strings.json`, the `formatCode` of a case there | §18 row 49 — step 4's forced `0/1`, the branch a `?`-spelled fraction blanks instead |
| `NumberFormatParser` | `fraction-improper.fmt` | `spec/fixtures/NUM/fractions/expected-strings.json`, the `formatCode` of a case there | step 6's improper mode — no integer placeholder, so the numerator may exceed its digit budget |
| `NumberFormatParser` | `fraction-fixed-halves-forced.fmt` | `spec/fixtures/NUM/fractions/expected-strings.json`, the `formatCode` of a case there | step 2's carry — `num = den` becomes `0` and `i += 1`, with a `0` placeholder to show it |
| `NumberFormatParser` | `fraction-fixed-halves.fmt` | `spec/fixtures/NUM/fractions/expected-strings.json`, the `formatCode` of a case there | the same carry with `?` instead, so step 4 blanks it — and OPEN-23's control, where an integer placeholder exists to carry into |
| `NumberFormatParser` | `skip-then-paren-negative.fmt` | `spec/fixtures/NUM/fill-skip/expected-strings.json`, the `formatCode` of a case there | §18 row 50 — §4's `_x` skip at the end of a numeric section, and the two-section accounting pair it lines up with |
| `NumberFormatParser` | `accounting-currency-fill.fmt` | `spec/fixtures/NUM/fill-skip/expected-strings.json`, the `formatCode` of a case there | §4's `*x` fill inside a *numeric* section, between a currency literal and a grouped body, with a skip either side |
| `NumberFormatParser` | `two-fills-with-skips.fmt` | `spec/fixtures/NUM/fill-skip/expected-strings.json`, the `formatCode` of a case there | §4's `*x` row again — W2108, reached from a section that also carries two skips, where `two-fill-tokens.fmt` reaches it from a bare code |
| `NumberFormatParser` | `date-with-fill-and-skips.fmt` | `spec/fixtures/NUM/fill-skip/expected-strings.json`, the `formatCode` of a case there | the only seed here carrying a fill or a skip in a **Date** section, whose token walk is `DateRenderer`'s rather than §7's |
| `NumberFormatParser` | `accounting-currency.fmt` | `spec/fixtures/NUM/builtins/expected-strings.json`, the `formatCode` of a case there | §16 id 5 — the first two-section code here whose section 2 is a live branch, and §4's `_)` skip in one |
| `NumberFormatParser` | `accounting-currency-red.fmt` | `spec/fixtures/NUM/builtins/expected-strings.json`, the `formatCode` of a case there | §16 id 6 — the same code plus §14's modifier, so a flip can walk between the two |
| `NumberFormatParser` | `accounting-currency-cents.fmt` | `spec/fixtures/NUM/builtins/expected-strings.json`, the `formatCode` of a case there | §16 id 7 — the same shape with a fraction zone in both sections |
| `NumberFormatParser` | `accounting-currency-cents-red.fmt` | `spec/fixtures/NUM/builtins/expected-strings.json`, the `formatCode` of a case there | §16 id 8 — and its coloured twin |
| `NumberFormatParser` | `percent-two-fraction-digits.fmt` | `spec/fixtures/NUM/builtins/expected-strings.json`, the `formatCode` of a case there | §16 id 10 — §7 step 3's scale with a fraction zone to land in; the plainest of the sixteen, here because the invariant admits no exceptions |
| `NumberFormatParser` | `date-day-month-year-abbrev.fmt` | `spec/fixtures/NUM/builtins/expected-strings.json`, the `formatCode` of a case there | §16 id 15 — the corpus's first hyphenated date code with a month-**name** run beside the hyphen |
| `NumberFormatParser` | `date-day-month-abbrev.fmt` | `spec/fixtures/NUM/builtins/expected-strings.json`, the `formatCode` of a case there | §16 id 16 — the same, one field shorter, so §10.3 reads a run with nothing after it |
| `NumberFormatParser` | `date-month-year-abbrev.fmt` | `spec/fixtures/NUM/builtins/expected-strings.json`, the `formatCode` of a case there | §16 id 17 — and with nothing before it |
| `NumberFormatParser` | `time-12-hour-seconds.fmt` | `spec/fixtures/NUM/builtins/expected-strings.json`, the `formatCode` of a case there | §16 id 19 — §10.4's designators over an unpadded hour with a seconds field |
| `NumberFormatParser` | `time-hour-minute-second.fmt` | `spec/fixtures/NUM/builtins/expected-strings.json`, the `formatCode` of a case there | §16 id 21 — the same without them, which is the other side of §10.4's switch |
| `NumberFormatParser` | `accounting-plain.fmt` | `spec/fixtures/NUM/builtins/expected-strings.json`, the `formatCode` of a case there | §16 id 37 — the `_)` skip §16 pins where ECMA-376 §18.8.30 prints a literal space, which §17 reads as content |
| `NumberFormatParser` | `accounting-plain-red.fmt` | `spec/fixtures/NUM/builtins/expected-strings.json`, the `formatCode` of a case there | §16 id 38 — the same skip with a colour behind the separator |
| `NumberFormatParser` | `accounting-plain-cents.fmt` | `spec/fixtures/NUM/builtins/expected-strings.json`, the `formatCode` of a case there | §16 id 39 — the cents width, one token from its neighbour |
| `NumberFormatParser` | `accounting-plain-cents-red.fmt` | `spec/fixtures/NUM/builtins/expected-strings.json`, the `formatCode` of a case there | §16 id 40 — and its coloured twin |
| `NumberFormatParser` | `accounting-full-plain.fmt` | `spec/fixtures/NUM/builtins/expected-strings.json`, the `formatCode` of a case there | §16 id 41 — the corpus's first four-section code from a fixture: a `_(` skip, a `*` fill, a quoted literal and an `@` section in one walk |
| `NumberFormatParser` | `accounting-full-currency.fmt` | `spec/fixtures/NUM/builtins/expected-strings.json`, the `formatCode` of a case there | §16 id 42 — the same shape with the currency symbol between the skip and the fill |
| `NumberFormatParser` | `accounting-full-plain-cents.fmt` | `spec/fixtures/NUM/builtins/expected-strings.json`, the `formatCode` of a case there | §16 id 43 — the cents width, whose zero literal is `"-"??` rather than `"-"` |
| `NumberFormatParser` | `accounting-full-currency-cents.fmt` | `spec/fixtures/NUM/builtins/expected-strings.json`, the `formatCode` of a case there | §16 id 44 — both differences at once, and the longest fixture-backed code here |
| `NumberFormatParser` | `minute-second-subsecond.fmt` | `spec/fixtures/NUM/builtins/expected-strings.json`, the `formatCode` of a case there | §16 id 47 — the corpus's first two-field subsecond code; every other spells `hh:mm:ss.0` |
| `NumberFormatParser` | `locale-long-date-de.fmt` | `spec/fixtures/NUM/locale-lcid/expected-strings.json`, the `formatCode` of a case there | §18 **row 27** — §15 rule 4 feeding a date section, the only seed whose month and day names come from a culture other than the engine's |
| `NumberFormatParser` | `locale-engine-default.fmt` | `spec/fixtures/NUM/locale-lcid/expected-strings.json`, the `formatCode` of a case there | §18 **row 44** — the empty currency literal, and the one LCID that resolves to the engine culture itself |
| `NumberFormatParser` | `currency-literal-multichar.fmt` | `spec/fixtures/NUM/locale-lcid/expected-strings.json`, the `formatCode` of a case there | §15's "possibly multi-char, e.g. `USD `" — the literal emitted whole, at the modifier's position |
| `NumberFormatParser` | `dollar-sign-literal.fmt` | `spec/fixtures/NUM/locale-lcid/expected-strings.json`, the `formatCode` of a case there | §15's "a bare `$` outside a modifier is always a literal" — the same character one position from a modifier, meaning something else |
| `NumberFormatParser` | `locale-last-snapshot-row.fmt` | `spec/fixtures/NUM/locale-lcid/expected-strings.json`, the `formatCode` of a case there | an engine culture named by a section, which changes no separator |
| `NumberFormatParser` | `locale-outside-snapshot.fmt` | `spec/fixtures/NUM/locale-lcid/expected-strings.json`, the `formatCode` of a case there | a locale that is no engine culture and changes no separator |
| `NumberFormatParser` | `locale-high-bits.fmt` | `spec/fixtures/NUM/locale-lcid/expected-strings.json`, the `formatCode` of a case there | §15 **rule 1** — the numeral shape 04, Devanagari digits |
| `NumberFormatParser` | `locale-high-bits-unknown.fmt` | `spec/fixtures/NUM/locale-lcid/expected-strings.json`, the `formatCode` of a case there | the same shape beside another locale |
| `NumberFormatParser` | `system-long-date.fmt` | `spec/fixtures/NUM/locale-lcid/expected-strings.json`, the `formatCode` of a case there | §15 **rule 2** — `[$-F800]` prints the long date in the engine culture, W2110 and `approximated` |
| `NumberFormatParser` | `system-time.fmt` | `spec/fixtures/NUM/locale-lcid/expected-strings.json`, the `formatCode` of a case there | rule 2's other half, `[$-F400]` — one byte from the seed above, which is the mutation AFL is best at, and a different pattern behind it |
| `NumberFormatParser` | `system-long-date-high-bits.fmt` | `spec/fixtures/NUM/locale-lcid/expected-strings.json`, the `formatCode` of a case there | rule 2 with high bits, which change nothing — W2110 |
| `NumberFormatParser` | `system-long-date-with-pattern.fmt` | `spec/fixtures/NUM/locale-lcid/expected-strings.json`, the `formatCode` of a case there | the `[$-F800]dddd, mmmm dd, yyyy` spelling desktop Excel writes, which prints the date once |
| `NumberFormatParser` | `locale-calendar.fmt` | `spec/fixtures/NUM/locale-lcid/expected-strings.json`, the `formatCode` of a case there | §15 **rule 1** — a calendar the engine does not print, W2103 and `approximated` |
| `NumberFormatParser` | `locale-unknown-id.fmt` | `spec/fixtures/NUM/locale-lcid/expected-strings.json`, the `formatCode` of a case there | §15 **rule 3** — a locale id Excel does not know, W2104 |
| `NumberFormatParser` | `era-japan-date.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | §10.7's eras in Japan, the one locale that has them |
| `NumberFormatParser` | `era-japan-ee.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | the same in a section of nothing but the era and a literal, its year in two digits |
| `NumberFormatParser` | `era-japan-colour.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | the first sign of the era's name alone, with a colour |
| `NumberFormatParser` | `buddhist-year.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | §4's `b` row — the Buddhist year without a locale |
| `NumberFormatParser` | `cjk-numerals-chinese.fmt` | `spec/fixtures/NUM/cjk-era-detect/expected-strings.json`, the `formatCode` of a case there | §4's `[DBNumN]` in a locale that has the numerals, digit by digit |
| `NumberFormatParser` | `era-first-year-sign.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | §10.7 rule 2: the tag that asks for 元, a language tag with a private part |
| `NumberFormatParser` | `era-letter.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | §10.7 rule 1: the letter of an era before bare literals |
| `NumberFormatParser` | `era-first-sign.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | the first sign of an era beside padded fields and an East Asian weekday |
| `NumberFormatParser` | `calendar-japanese.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | calendar 03 in the third byte of an LCID: `y` is the year of the era |
| `NumberFormatParser` | `calendar-b2-month-name.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | `B2` with a month name, which takes the names of another calendar |
| `NumberFormatParser` | `calendar-muslim.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | calendar 06: the Muslim months in English |
| `NumberFormatParser` | `calendar-saudi.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | calendar 17, a `B2` that says nothing behind a tag, and a text section |
| `NumberFormatParser` | `buddhist-year-thai-locale.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | `b` behind a tag: the year of the section's own calendar |
| `NumberFormatParser` | `calendar-thai-digits.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | calendar 07 and numeral shape 0D in one LCID |
| `NumberFormatParser` | `cjk-numerals-date.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | §4's numerals in a date: a year digit by digit, a month and a day written out |
| `NumberFormatParser` | `cjk-numerals-general.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | §4's numerals under `General`: the number written out |
| `NumberFormatParser` | `cjk-numerals-contract.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | a literal between the modifier and the tag, and one behind `General` |
| `NumberFormatParser` | `cjk-numerals-fullwidth.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | the third set of numerals |
| `NumberFormatParser` | `cjk-numerals-decimals.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | numerals under a placeholder with forced decimals |
| `NumberFormatParser` | `cjk-numerals-taiwan.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | the numerals of Taiwan |
| `NumberFormatParser` | `cjk-numerals-japan.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | the numerals of Japan, without a one before ten |
| `NumberFormatParser` | `cjk-numerals-japan-formal.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | the second set of Japan |
| `NumberFormatParser` | `cjk-numerals-time.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | an hour and a minute written out |
| `NumberFormatParser` | `cjk-numerals-korea.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | the numerals of Korea |
| `NumberFormatParser` | `dbnum4-general-locale.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | the fourth modifier, ASCII digits, under `General` with a locale |
| `NumberFormatParser` | `numeral-shape-counts.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | a numeral shape in the first byte of an LCID that writes a number out |
| `NumberFormatParser` | `locale-first-section.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | §15: the first section's tag is the locale of the second section too |
| `NumberFormatParser` | `locale-later-section.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | a tag in the second section, of which no locale is read |
| `NumberFormatParser` | `locale-later-section-calendar.fmt` | `spec/fixtures/NUM/calendars/expected-strings.json`, the `formatCode` of a case there | the calendar of the first section for a second one with a tag of its own |

| `PngDecode` | `zorder-1x1-truecolour.png` | `spec/fixtures/IR/zorder-standard/expected.ir.json`, the base64 of `images[0].bytes` decoded — byte-for-byte | The whole of FS-07 §6's decode over the only real-encoder PNG in the tree: signature, `IHDR`, one `IDAT`, `IEND` |
| `PngDecode` | `indexed-4bit-trns.png` | Generated (see *The two image corpora* below) | Colour type 3 at 4 bits with a `PLTE` of 16 and a short `tRNS` of 4 — sub-byte unpacking, palette lookup, and §11.3.2.1's "the rest are opaque"; filter 1 (Sub) |
| `PngDecode` | `interlaced-grey16-paeth.png` | Generated (see *The two image corpora* below) | Adam7 over a 9 x 9 image, so five of the seven passes are one pixel wide or less; 16-bit samples reduced to 8; filter 4 (Paeth) |
| `PngDecode` | `rgba8-average.png` | Generated (see *The two image corpora* below) | Colour type 6 — the four-channel filter distance — with filter 3 (Average) and an alpha plane that survives to the output |
| `PngDecode` | `grey1-colourkey.png` | Generated (see *The two image corpora* below) | One bit per pixel over a 13-pixel row, so the last byte of every scanline is part padding, with a `tRNS` colour key on the source sample; filter 0 (None) |
| `PngDecode` | `idat-preset-dictionary.png` | Generated (see *The two image corpora* below) | A zlib header with `FDICT` set, which the runtime reports as an `IOException` and the decoder has to restate — the one refused seed here |
| `JpegDecode` | `baseline-420-colour.jpg` | `spec/jpeg-cases/baseline-420-colour.jpg`, byte-for-byte | `SOF0` with 4:2:0 subsampling over a 2 × 2 MCU grid — the interleave, the block geometry and the chroma replication map |
| `JpegDecode` | `progressive-420-colour.jpg` | `spec/jpeg-cases/progressive-420-colour.jpg`, byte-for-byte | `SOF2` and ten scans: spectral selection, successive approximation, DC and AC refinement, end-of-band runs |
| `JpegDecode` | `restart-420-colour.jpg` | `spec/jpeg-cases/restart-420-colour.jpg`, byte-for-byte | `DRI` with three `RSTn` markers — the DC-predictor reset and the marker-order check, which is where a resynchronising decoder goes wrong |
| `JpegDecode` | `adobe-cmyk.jpg` | `spec/jpeg-cases/adobe-cmyk.jpg`, byte-for-byte | FS-07 §6 row 2 itself: four components, an Adobe `APP14`, the inversion and `c × k / 255` |
| `JpegDecode` | `ycck-adobe.jpg` | `spec/jpeg-cases/ycck-adobe.jpg`, byte-for-byte | The same four planes under `transform = 2` — the YCbCr inverse and the `255 −` behind it |
| `ImageHeader` | `zorder-1x1-truecolour.png` | `spec/fixtures/IR/zorder-standard/expected.ir.json`, as above — byte-for-byte | The PNG branch's whole walk on a file a real encoder wrote |
| `ImageHeader` | `header-only-rgba16-interlaced.png` | Generated (see *The two image corpora* below) | The walk over `gAMA`, `sRGB` and `iCCP` before the first `IDAT` — and the FS-12 §11.2 property itself: 1024 x 768 reported by a file that carries no image data at all |
| `ImageHeader` | `baseline-jfif-ycbcr.jpg` | Generated (see *The two image corpora* below) | ITU-T T.81 §B.2.2's frame header behind a JFIF `APP0`, then `SOS` — the marker walk's ordinary path |
| `ImageHeader` | `progressive-exif-orientation.jpg` | Generated (see *The two image corpora* below) | An `APP1` Exif segment: identifier, TIFF header, IFD0 and tag `0x0112` — every offset in it relative to the TIFF header, which is where a hostile file points past the end |
| `ImageHeader` | `cmyk-adobe-app14.jpg` | Generated (see *The two image corpora* below) | FS-07 §6 row 2's shape — four components and an Adobe `APP14` whose transform is 2 |
| `ImageHeader` | `raster-transcode-image1.bmp` | `xl/media/image1.bmp` extracted from `spec/fixtures/IMG/raster-transcode/input.xlsx` | The BMP branch FS-01 §2.1's transcode added (RE-1253): `BM` and a `BITMAPINFOHEADER`'s extents |
| `ImageHeader` | `raster-transcode-image2.gif` | `xl/media/image2.gif` extracted from the same package | The GIF branch: the signature and the logical screen descriptor |
| `ImageHeader` | `raster-transcode-image3.tif` | `xl/media/image3.tif` extracted from the same package | The TIFF branch: the byte-order mark, the first IFD's offset, and the bounded walk to `ImageWidth` and `ImageLength` |
| `BmpDecode` | `raster-transcode-image1.bmp` | `xl/media/image1.bmp` extracted from `spec/fixtures/IMG/raster-transcode/input.xlsx` | The 2 × 2 24-bit uncompressed bottom-up bitmap FS-01 §2.1's transcode is measured on |
| `BmpDecode` | `palette8-rle8.bmp` | Generated (see *The three raster corpora* below) | `BI_RLE8` with an encoded run, an absolute block, a delta and both end escapes, over a four-entry `RGBQUAD` table |
| `BmpDecode` | `bitfields32-v4-alpha.bmp` | Generated (see *The three raster corpora* below) | A `BITMAPV4HEADER` with `BI_BITFIELDS`, a non-zero alpha mask and a negative `biHeight` — the mask walk, the alpha rule and top-down rows together |
| `GifDecode` | `raster-transcode-image2.gif` | `xl/media/image2.gif` extracted from the same package | The 2 × 2 GIF89a whose LZW stream is `CLEAR 0 1 1 0 EOI` |
| `GifDecode` | `interlaced-transparent.gif` | Generated (see *The three raster corpora* below) | The four interlace passes over five rows, a local colour table, and a Graphic Control Extension marking one index transparent |
| `GifDecode` | `two-frames-offset.gif` | Generated (see *The three raster corpora* below) | A 2 × 2 frame at (1, 1) of a 4 × 3 logical screen, followed by a second image descriptor — the composite and the frame count |
| `TiffDecode` | `raster-transcode-image3.tif` | `xl/media/image3.tif` extracted from the same package | The 2 × 2 8-bit greyscale strip, written without `RowsPerStrip` so the one-strip default is what reads it |
| `TiffDecode` | `lzw-predictor-rgb.tif` | Generated (see *The three raster corpora* below) | LZW with `Predictor` 2 over two strips of RGB — the early code-width change and the horizontal differencing |
| `TiffDecode` | `packbits-palette-mm.tif` | Generated (see *The three raster corpora* below) | `MM` byte order, a palette photometric with a 16-bit `ColorMap`, four bits per pixel and PackBits |
| `TiffDecode` | `next-directory-at-4gib.tif` | Generated (see *The three raster corpora* below) | A whole first directory whose next-directory offset is `0xFFFFFFFF` — the walk's second step, refused where an offset plus two passes 32 bits |
| `TiffDecode` | `deflate-preset-dictionary.tif` | Generated (see *The three raster corpora* below) | Deflate, whose zlib header has `FDICT` set: the runtime's `IOException`, restated by the decoder |

Reproduce any extracted seed with:

```bash
python -c "import zipfile,sys; sys.stdout.buffer.write(zipfile.ZipFile(sys.argv[1]).read(sys.argv[2]))" \
  spec/fixtures/PARSE/report-locations-truncate/input.xlsx xl/workbook.xml \
  > spec/fuzz-seeds/WorkbookXml/minimal-workbook.xml
```

### The twelve hand-authored part seeds

FS-12 §14.2 seeds from `spec/fixtures/**`, and most of the part seeds are taken from there. Three are
minimal, well-formed skeletons written by hand, one each for `xl/styles.xml`, `xl/sharedStrings.xml` and
`xl/calcChain.xml`, from the time when no fixture held such a part at the size of a seed. The two of
`PackageParts` are written by hand because their format is the harness's own: a list of parts, each after a
line `@@ name` (`tests/Rendlio.Fuzz/README.md`). The one of `LegacyDrawingXml` gathers under 4 KB what the
legacy drawing of `IMG/embedded-objects` spreads over 9 KB, one thing a shape. The other two targets,
`DrawingXml` and `SvgTranslate`, account for the remaining six seeds and have their own reasons: the two
paragraphs below.

**`DrawingXml`'s two hand-authored seeds are a different case, and the reason is fitness rather
than supply.** `xl/drawings/drawingN.xml` parts are not scarce in `spec/fixtures/**` and plenty of
them sit under rule 1's ceiling, so size is not what the tree fails to supply — and this paragraph
no longer says how many. It said it three times: each count was measured when it was written and
falsified by the next fixture to land, because a census of the whole tree moves whenever *any*
workbook is added and nothing reads this sentence. A number that has to hold here belongs in a
test, the way `HandAuthored.Length` is pinned in
`tests/Rendlio.Fuzz.Tests/FuzzSeedProvenanceTests.cs`. What the small parts do not carry is the
markup this target's parser reads: they are anchors around `xdr:pic` and `xdr:graphicFrame` — a
chart frame, a picture, a form control, a SmartArt frame — and of the FS-19 §1 constructs
`Rendlio.Ooxml.DrawingMlReader` walks (geometry, `a:xfrm`, fills, `a:ln`, effect blocks,
`xdr:style`, `xdr:txBody`, group nesting) the ones deciding how a shape is *painted* are the ones
an anchor shell has no reason to hold. Two of the `LAY` fixtures RE-1157 wrote show the gap at its
narrowest: `shapes-flagged` holds rectangles, a text box, a connector and a group, and
`form-control-flagged` a single shape — both carrying an `a:xfrm`, a preset geometry and an
`xdr:txBody`, and neither carrying a fill, an `a:ln`, an effect block or an `xdr:style`. The first
also lands over the ceiling, so it could not be a seed even if its markup fitted. So the split is:
one **derived** seed for the anchor shell a real producer writes, and two hand-authored ones for
the inside of a shape, which no committed part carries at seed size.

The three `DrawingXml` seeds divide FS-19 §1's own list between them and are deliberately disjoint
(rule 3): `extent-drawing1.xml` is the anchor shell — all three anchor kinds, an `xdr:pic`, an
`xdr:sp` with an empty `txBody`, a hidden frame, `r:embed` — and is **derived** from
`LAY/drawing-extent`, which rule 1 and FS-12 §14.2 both prefer to a hand-authored equivalent;
`shapes-drawing1.xml` is the geometry/fill/line/effect/style/group half; and
`textbox-drawing1.xml` is §7's text bodies plus the colour forms and out-of-set values that reach
W2002 and W2010. They are also the only seeds carrying more than one namespace — two in the
hand-authored pair (`xdr:` and `a:`) and three in the derived one, which adds `r:` — and that is
guard-side work in `GuardedXml` before it is parser-side work: prefix handling, `xmlns` resolution
and qualified attribute names.

The four `SvgTranslate` seeds are the fifth target and the same debt in a different shape. Their
parser is FS-01 §2.1.1's translator, ADR-020. They were written for *supply*: when they
landed no committed fixture held an SVG at all, because §2.1.1's own fixtures landed with the
pipeline wiring (RE-1254) rather than with the translator. Those fixtures, `IMG/svg-icons` and
`IMG/svg-fallback`, hold SVG parts now, and the four stay for the `DrawingXml` pair's reason,
*fitness*: each of those parts is one icon, and none carries what a seed here gathers — no
smooth-curve shorthand or relative command, no polygon, rotation or `preserveAspectRatio`, no
`use`, `symbol` or `clipPath`, no `filter` or `image`. Between them the four reach each of the
subsection's three construct tables — `icon-paths.svg` is carried whole, `shapes-transforms.svg`
collects three `approximated` rows, `use-symbol-clip.svg` exercises the three constructs that need
random access to an element the reader has already passed, and `not-carried.svg` takes the
whole-picture fallback — so AFL starts from one input per outcome rather than from four spellings
of the same one. That premise is asserted rather than left here:
`No_fixture_svg_part_reaches_what_a_hand_authored_svg_seed_gathers` reads each seed's *Reaches*
cell above as markup and fails, naming the part, the day a committed SVG part carries all of one.
They are **ours**, not extracts from anybody's icon set; ADR-020 makes the same commitment for the
translator itself.

They assert nothing and they are **not spec fixtures** — no Excel behaviour is claimed for them,
and none is inferred from them. When a `spec/fixtures/**` workbook carrying a real styles,
shared-strings or calc-chain part lands, replace the corresponding seed with its
extracted part, move its row into the derived table in
`tests/Rendlio.Fuzz.Tests/FuzzSeedProvenanceTests.cs`, and shrink the count that test pins — which
is the route `extent-drawing1.xml` has already taken. The two remaining drawing seeds move the same
way the day a committed part carries a shape's *inside* at seed size: not a drawing part small
enough — small ones the tree already has — but one whose `xdr:sp` states a geometry, a fill and a
text body. The four SVG seeds move the day a committed SVG part reaches everything one of them
reaches: not an SVG part — the tree has those since RE-1254 — but one that gathers a seed's whole
*Reaches* cell.

### The two generated image corpora, and the one derived from outside `spec/fixtures/`

`PngDecode` and `ImageHeader` take **encoded image bytes**, and FS-12 §14.2's "seeded from
`spec/fixtures/**`" can supply exactly one of them. There is no `.png` and no `.jpg` anywhere under
`spec/fixtures/`: the only encoded image that tree holds is the 69-byte PNG inside
`spec/fixtures/IR/zorder-standard/expected.ir.json`'s image table, base64 in a JSON golden rather
than a file. That one is derived, byte-for-byte, and both corpora carry it — it is the only seed
here a real encoder wrote, which is worth a slot in each. Reproduce it with:

```bash
python -c "import base64,json,sys; sys.stdout.buffer.write(base64.b64decode(json.load(open(sys.argv[1]))['images'][0]['bytes']))"   spec/fixtures/IR/zorder-standard/expected.ir.json   > spec/fuzz-seeds/PngDecode/zorder-1x1-truecolour.png
```

The rest are **generated**, and are a debt of the same kind as the hand-authored part seeds
above: a fixture carrying a 16-bit interlaced PNG, a 4-bit palette or a CMYK JPEG would replace
them, and none exists. They are assembled from the format specifications — PNG 1.2's chunk
framing with **stored** deflate blocks (so the bytes are a function of the pixels and of nothing
else, the same property `tests/Rendlio.Ir.Tests/PngWriter.cs` is built for), and ITU-T T.81's
marker segments with no entropy-coded data behind them. Each row above says which shape its seed
is, and `tests/Rendlio.Fuzz.Tests` replays every one of them plus fixed truncations and byte flips.

They assert nothing and they are **not spec fixtures** — no Excel behaviour is claimed for them,
and none is inferred from them. The `ImageHeader` JPEG seeds in particular carry a frame header and
a scan marker and then stop: that reader never touches entropy-coded data, so bytes behind the
`SOS` would be corpus weight AFL spends its mutation budget on for no coverage.

**`JpegDecode`'s five seeds are neither derived from a fixture nor generated here.** They are
copies, byte for byte, of five files from `spec/jpeg-cases/` — the corpus RE-1249 committed for
`Rendlio.Ir.JpegDecoder`, written once outside the tree by Pillow 12.2.0 over libjpeg 8.0 at the
settings that README records. Two things follow. They are the **only** seeds in this tree whose
provenance is a real encoder other than the `zorder` PNG above, which is what the entropy decoder
wants: a target that never reaches a Huffman table spends its whole budget on the marker walk. And
they are held to their originals by `tests/Rendlio.Fuzz.Tests` the same way the extracted seeds are
held to their fixtures, so the two trees cannot drift apart silently. Reproduce any of them with:

```bash
cp spec/jpeg-cases/adobe-cmyk.jpg spec/fuzz-seeds/JpegDecode/adobe-cmyk.jpg
```

Five and not twelve: the corpus's other seven differ from these in colour model or subsampling and
not in the code they reach, and AFL's budget is divided across the directory.

### The three raster corpora

`BmpDecode`, `GifDecode` and `TiffDecode` take **encoded image bytes** too, and here FS-12 §14.2's
rule does supply a seed each: `spec/fixtures/IMG/raster-transcode`'s package carries one media part
per format, and those three are derived from it byte-for-byte — extracted with the command under
*What is here, and where it came from* above, naming `xl/media/image1.bmp`, `xl/media/image2.gif`
and `xl/media/image3.tif`. They are the only rasters in the fixture tree, they are hand-written
rather than produced by an encoder (that fixture's README says why), and desktop Excel was measured
opening the workbook they sit in.

The other eight are **generated**, and six of them are the same countable debt the hand-authored
part seeds are: each fixture part carries exactly one shape — 24-bit uncompressed, a two-colour LZW frame, an
uncompressed greyscale strip — so the compressions, the run-length escapes, the interlace passes,
the channel masks, the transparency index and the second byte order have no fixture behind them at
all. They are assembled from the format specifications (Win32 `BITMAPINFOHEADER`/`BITMAPV4HEADER`,
GIF89a, TIFF 6.0), from a generator written separately from `tests/Rendlio.Ir.Tests`' own writers so
that a seed is not this repository's encoder handed back to its decoder. Each row above says which
shape its seed is, and `tests/Rendlio.Fuzz.Tests` replays every one of them plus fixed truncations
and byte flips. The last two are broken on purpose: each reaches a refusal that a flipped byte does not
find soon, and that once came out as another type.

They assert nothing and they are **not spec fixtures** — no Excel behaviour is claimed for them, and
none is inferred from them. When a fixture workbook carrying a run-length BMP, an interlaced GIF or
an LZW TIFF lands, replace the corresponding seed with its extracted part, move its row into the
derived table in `tests/Rendlio.Fuzz.Tests/FuzzSeedProvenanceTests.cs`, and shrink the count that
test pins.

### The `NumberFormatParser` corpus

The one target whose input is not part bytes (FS-12 §14.1). A seed here is **an FS-02 format code
encoded as UTF-16LE with no BOM** — not UTF-8, and not a text file in any editor's default sense.
That is the target's decoder, not a convention: it reinterprets each byte pair as a UTF-16 code unit
rather than transcoding, so AFL can put a lone surrogate or any other ill-formed sequence into a
format code. A BOM would be U+FEFF *inside* the code and would change what compiles; an odd trailing
byte is zero-extended into a final code unit rather than dropped.

Re-derive one, or add one, with:

```bash
python -c "import sys; open(sys.argv[1],'wb').write(sys.argv[2].encode('utf-16-le'))" \
  spec/fuzz-seeds/NumberFormatParser/two-fill-tokens.fmt '*x0*y'
```

**One hundred and seventy-eight of the one hundred and eighty-six are quoted from the NUM
fixtures.** FS-12 §14.2 seeds from `spec/fixtures/**`, and for this target the unit that crosses is
a `formatCode` rather than a part, so the seed is checked by decoding it and comparing the code — a
byte comparison would be comparing an encoding against a JSON string literal.
`Every_format_code_in_the_NUM_fixtures_has_a_seed` holds the invariant in the other direction: a NUM
fixture that later carries a code with no seed fails the build, which is the moment someone decides
whether the corpus should follow.

**Eight have no fixture behind them**, and are the same kind of debt as the hand-authored part
seeds above: FS-02 §4 and §15 name shapes the twenty-three committed NUM fixtures do not carry — an
LCID no culture has, a bare `B2`, an unpaired surrogate, `mmss.0`, a colour without its number, a
fraction with 153 percent signs — and two clean multi-section codes, which were the whole of this
corpus's reach into the §4 token grammar until §7's rendering fixtures landed twenty-one clean
numeric codes beside them, §10's landed twenty-one date ones, §6/§14's twenty-six more, §12/§13's
twelve, §10.5–§10.6's eleven, §4's sixteen, §8's and §9's twelve — the first single-section seeds to
carry an exponent marker or a fraction slash at all — §17's four, and §15's thirteen. The count fell
to five when `NUM/locale-lcid` landed the `[$€-407]#,##0.00` code `currency-locale.fmt` had been
carrying alone; `mmss.0`, the fraction and the colour came after.
Those twenty-six are also what first brought a *compiled* condition and a *resolved* `[ColorN]` into
the corpus: until they landed the only seeds carrying either were `condition-on-section-3.fmt` and
`color-out-of-range.fmt`, both of which FS-02 rejects before the branch behind the token runs. Like the part seeds, they assert nothing
and are **not spec fixtures**: no Excel behaviour is claimed for them, and none is inferred from
them.

**Ten of them are the corpus's only text sections.** `@` had been in this corpus since
`four-section-numeric.fmt`, but only as the fourth section of a code fed a number — a section
nothing there selects — so no seed reached FS-02 §12's renderer at all. Those ten, quoted from
`NUM/text-at` and `NUM/bool-error`, are what put a *selected* text section in front of AFL: §3's
first-text-section rule, rule 2's `@`-per-copy emission, rule 4's numeric-through-`@` route into
§11, and — in the three coloured ones — §14's modifier sitting on a section that is not a Number
one. The remaining two of the twelve carry no text section at all, and each closes a different gap:
`two-fraction-digits.fmt` is why `0.00` finally has a seed of its own, the corpus having reached the
plainest Number section §4 spells only through longer codes that dress it up, and
`colored-literal-only.fmt` puts §14's modifier on a LiteralOnly section, which is a colour with no
placeholder of any kind to carry it.

**Four of them are the corpus's only fill or skip in a section that renders a value.** `*` and `_`
had both been here — `*x0*y`, which §4 degrades, and `@*-`/`_(@`, which sit in text sections — but
never in a numeric or date section, which is where §17's arithmetic actually runs and where the
tokens either side of them are digit placeholders rather than an `@`. Those four, quoted from
`NUM/fill-skip`, are the accounting shapes: `_(`…`_)` either side of a grouped body, a fill between a
currency literal and the digits, a second `*` in a section that also carries skips (a W2108 shape
`two-fill-tokens.fmt` cannot reach from a bare code), and the one seed in this corpus with a fill or
a skip in a **Date** section, whose token walk is `DateRenderer`'s own rather than §7's.
`NUM/hash-fill` landed beside them and owes the corpus nothing: FS-02 §17 rule 1 is a rule about the
value *kind*, so that fixture varies the value and reuses four codes already seeded here.

**Why the hostile locale seed uses an LCID no culture has.** A real locale is one Excel may know, and
then the code reports nothing. `unknown-locale.fmt` carries `0FFF`, which is unassigned.

## Adding a seed

1. Drop the file in `spec/fuzz-seeds/<Target>/`.
2. Add a row to the table above, with its provenance and what it reaches. A seed nobody can
   re-derive is a seed nobody will dare to change.
3. Run `dotnet test tests/Rendlio.Fuzz.Tests` — it replays every seed, plus fixed truncations and
   byte flips of each, and fails if anything escapes the target's declared exception set.

Byte-exactness matters: `.gitattributes` marks this tree `-text`, so git performs no end-of-line
translation on it and a seed's bytes are identical on every checkout.
