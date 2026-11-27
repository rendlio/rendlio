# TXT/metrics-default-row-height

**Exercises:** FS-06 §5 — `FontMetrics`, `lineHeightPt`, and the default-row-height derivation
FS-03 §3.1 consumes when `sheetFormatPr/@defaultRowHeight` is absent and `@customHeight` is not
set:

```
lineHeightPx       = ceil(lineHeightPt(normalFontSizePt) * 96 / 72)
defaultRowHeightPx = lineHeightPx + ROW_PADDING_PX      // ROW_PADDING_PX = 2 (provisional, OPEN-2)
defaultRowHeightPt = defaultRowHeightPx * 0.75
```

**Registered under:** `F-TXT-bundled` (FS-06, **M1** — "bundled Carlito/Caladea OFL faces"). The
acceptance anchor of this fixture is literally the bundled Carlito face's own metrics behaviour, so
that is the entry it hangs from; FS-03's front may co-list it under a layout id once §3.1 consumes
the derivation.

## Intent

One workbook that removes every input to the derivation except the font, so that what FS-03 §3.1
has to derive is not contingent on anything the file states:

| what the package says | why |
|---|---|
| Normal cell style → font 0 → `<name val="Carlito"/>`, `<sz val="11"/>` | the face and size FS-06 §5's anchor is stated at, named directly so no substitution stands between the workbook and the tables the assertions are computed from |
| **no `sheetFormatPr` element at all** | the schema makes `@defaultRowHeight` required once the element exists, so an *empty* `sheetFormatPr` cannot express "this workbook states no default" — only omitting the element can (FS-03 §3.1) |
| no `@ht` and no `@customHeight` on any row | `@customHeight` fixes a row's height and switches auto-height off outright; `@ht` alone would be preferred over the derived default. Either would make the fixture inert |
| no `cols` | a stated column width would put a second derived quantity in a fixture about one. FS-03 §2's default column width has fixtures of its own |
| three rows of inline-string text | so a human opening the file sees the derived row height rather than an empty grid |

The cell text deliberately does **not** spell `sheetFormatPr` or `customHeight`. A package whose
whole claim is that a name does not occur should not carry that name in its prose — the first
version did, and the assertion that was phrased as a substring search passed against it for the
wrong reason. The assertions now walk the XML.

Carlito is named directly rather than reached through FS-06 §3's Calibri → Carlito metric
substitution. That mapping is `TXT/resolve-metric-subst`'s subject; naming Carlito keeps one
variable in this file.

## Ground truth

**The font's own tables, read out of the committed binary — not an observation of any other
renderer.** `src/Rendlio.Text/Assets/Fonts/Carlito-Regular.ttf`, Carlito 1.104, sha256
`f6418f708baede9789daef5d458c0f53d2a888af9820e8062934e504fedc6595` (`Assets/manifest.json`):

| field | value |
|---|---|
| `head.unitsPerEm` | 2048 |
| `hhea.ascender` | 1950 |
| `hhea.descender` | −550 |
| `hhea.lineGap` | 0 |

FS-06 §5's precedence rule 1 applies — `ascender > 0` and `descender < 0` — so `hhea` wins and the
derivation runs:

```
Ascent + Descent + LineGap = (1950 + 550 + 0) / 2048 = 2500/2048 = 1.220703125 em
lineHeightPt(11)   = 13.427734375 pt
lineHeightPx       = ceil(13.427734375 × 96 / 72) = ceil(17.903645833…) = 18
defaultRowHeightPx = 18 + 2 = 20
defaultRowHeightPt = 20 × 0.75 = 15.00 pt
```

Every number in the assertions is that arithmetic, over those four design units. Two numbers per
row is all it takes, so any of them can be checked by hand.

### FS-06 §5's acceptance anchor is met, and FS-06 OPEN-13 is how

§5 states: *"Acceptance anchor for OPEN-2: Calibri/Carlito 11pt must yield 20 px = 15 pt."* The
derivation above yields exactly that — `18 + 2 = 20 px`, `20 × 0.75 = 15.0 pt`, with nothing rounded
on the way except the single `ceil`.

It reaches it because the padding is **2**. FS-06 §5 carried **5** until RE-392, which yielded
23 px = 17.25 pt for this same input: a contradiction with §5's own anchor, and with **FS-03 §3.2
step 4, which independently states 2** — `need = RoundUpToMultipleOf((contentH + 1.5), 0.75)`,
described there as "1 px padding top + bottom", whose own sanity anchor reads *"Calibri 11 … with
lineHeight ≈ 13.4 pt → need ≈ 14.9 → 15 pt = Excel's default"*. That 13.4 is the 13.427734375 above.
The two FS modules already agreed on the line height, on the 15 pt answer and on Excel's behaviour,
and disagreed only on one provisional constant; 2 reconciles them everywhere, on arithmetic alone
and with no Excel probe. FS-06 OPEN-13 records the contradiction and the ruling that closed it.

`ROW_PADDING_PX` was **not** tuned, and must not be. A constant fitted to one size is wrong at every
other one, and this one seeds every row of every sheet that states no height of its own — which is
also why **2 is still provisional**: it is fitted at this one anchor, and whether the padding is a
constant across sizes at all is what OPEN-2's oracle rig settles by sweeping
8/9/10/11/12/14/18/24 pt. The full working is in
[`docs/internal/oracle-probes/FS-06-open-2-row-padding.md`](../../../../docs/internal/oracle-probes/FS-06-open-2-row-padding.md).

### Carlito cannot tell FS-06 §5's two rules apart, and Caladea can

Worth knowing before extending this fixture. All four Carlito faces state `hhea` 1950/−550 against
`OS/2.usWinAscent`/`usWinDescent` 1950/550 — rule 1 and rule 2 produce the identical ratio, so an
implementation that took the `OS/2` fallback unconditionally would measure every Carlito face
correctly. All four Caladea faces state `hhea` 900/−250 against `usWin` 1050/250, and there the two
readings differ by 0.15 em of ascent. `FontMetricsTests` makes the "hhea wins" assertion on
Caladea for that reason, and covers rule 2 itself on synthetic faces, because no bundled face
states an unusable `hhea`.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by
`TextFixtures.Build("TXT/metrics-default-row-height")` in
`tests/Rendlio.Ooxml.Tests/TextFixtures.cs` and rewritten only under `RENDLIO_WRITE_FIXTURES=1`
(`FixtureRegeneration.Rewrites_the_TXT_fixtures_only_when_asked`). Six parts:
`[Content_Types].xml`, `_rels/.rels`, `xl/workbook.xml`, `xl/_rels/workbook.xml.rels`,
`xl/worksheets/sheet1.xml`, `xl/styles.xml`. 2 125 bytes, well under the 200 KB fixture ceiling.

**No `xl/theme/theme1.xml`.** The package references no theme colour and no scheme font, so a theme
would be a part nothing reads — and four of the tree's five hand-written themes turned out to be
packages desktop Excel refuses ([`spec/fixtures/README.md`](../../README.md) §3). The parts that are
not the subject are the ones to leave out. `CF/data-bar-classic-defaults` is the precedent: no theme
part, opens cleanly.

The generator is where the workbook's shape is stated field by field. `CT_Worksheet`'s sequence is
fixed and this file has to satisfy desktop Excel's schema check rather than only Rendlio's forward
read, so the parts are written in order: `dimension`, `sheetViews`, then `sheetData` — with
`sheetFormatPr`'s slot, between `sheetViews` and `cols`, left empty.

### Desktop Excel's verdict

Recorded in [`spec/excel-verdicts.json`](../../../excel-verdicts.json) against the committed bytes.
Nothing in the package is out of contract: the sheet carries one `sheetView` and a `sheetData`
(an empty `sheetViews` and a missing `sheetData` are each on their own enough for Excel to refuse a
package — RE-141), the style part is the minimal shape `CF/data-bar-classic-defaults` already opens
with, and the workbook references no part it does not supply.

## Assertions

`tests/Rendlio.Text.Tests/DefaultRowHeightTests.cs` — the derivation, and the fixture's own bytes:

1. **The committed workbook states the inputs the arithmetic assumes**, walked as markup rather than
   searched as text: the Normal cell style is resolved the way FS-01 §6.1 resolves it —
   `cellStyles/cellStyle[@name='Normal']/@xfId` → `cellStyleXfs` → `@fontId` → `fonts` — and that
   font states Carlito at 11; the `worksheet` element has no `sheetFormatPr` child; no `row` carries
   `@ht` or `@customHeight`; and there are rows, so their silence means something.
2. The three lines of the derivation at 11 pt, one at a time, so a failure names which moved:
   `13.427734375` pt → `18` px → `20` px → `15.0` pt.
3. **The anchor is reached**, computed rather than restated: the padding is derived as the distance
   from the line height to the anchor (`20 − 18`) and compared against the constant, so a padding
   that stopped reaching the anchor reds with both numbers named. The test that has to change when
   OPEN-2's sweep lands is the one that names the anchor.
4. The derivation at all eight sizes OPEN-2's discovery task names — the left-hand column of the
   comparison that rig will make. Only the 11 pt row is corroborated by an FS module; the other
   seven are predictions.
5. `ROW_PADDING_PX` is the only thing separating the two pixel counts, across both families and all
   eight sizes.
6. `defaultRowHeightPt` is always a whole number of 96-dpi pixels, across every face and size — a
   property of the formula, not a rounding applied to it. FS-03 §3.1 stores row heights in points,
   and a default off the pixel grid would put every un-sized row half a pixel off it.
7. The derivation reads the **resolved** face, so Carlito and Caladea differ: 20 px against 19 at
   11 pt.
8. `null` metrics and a size that is not a positive finite number are refused, with the
   `ArgumentOutOfRangeException` carrying `normalFontSizePt` — the name the derivation's own
   signature declares, not the delegated-to parameter a consumer never sees. `ROW_PADDING_PX` is
   pinned at 2, so moving it is a deliberate act with a failing test attached.
9. **A line height the derivation cannot carry is refused rather than narrowed**, from four
   directions — a NaN, an infinite, a negative and an over-large vertical extent — plus the boundary
   pair one pixel apart. `FontMetrics` validates nothing by design, and a workbook stating
   `sz="1e30"` is admitted by FS-01 §6.4 (OPEN-32 (b)) with nothing on the path clamping it, so
   neither argument has to be out of range on its own for the product to be. Each case is asserted
   *beside the number the unguarded cast would return* — `−1610612735.25` pt for the over-large one,
   a 2 px row for the NaN — because the defect being foreclosed is a silent wrong answer, not a
   large one, and FS-03 §3.1's [0, 409.5] clamp would have absorbed it into a zero-height row.

`tests/Rendlio.Text.Tests/FontMetricsTests.cs` — the metrics the derivation reads, against the same
committed faces: all nine ratios of all **twenty-six** vendored faces from their pinned design
units; "hhea wins" on the faces that can discriminate; the `OS/2` fallback on each of the four
`hhea` shapes rule 1 rejects, with `LineGap = 0`; the `max(0, lineGap)` clamp in both directions; the
0.7/0.5 em cap- and x-height fallbacks, including on an `OS/2` table older than the two fields; the
refusal of a table that claims a version it is too short for; the four underline and strike fields
read from their own tables whichever ascent rule applied; the refusals; determinism; and culture
invariance.

**The census grew from eight faces to twenty-six with ADR-018, and two of §5's claims got sharper
for it.** "hhea wins" was a claim only Caladea could discriminate — all four Carlito faces state
`hhea` 1950/−550 against `usWin` 1950/550, so the two branches produce the identical ratio and an
implementation that took the fallback unconditionally would measure every Carlito face correctly.
Gelasio (1900/−700 against 2600/800, a 0.34 em difference in ascent) and Selawik now discriminate it
too, so the claim no longer rests on one family. And **Liberation Sans and Serif are the first
bundled faces with a non-zero `hhea.lineGap`** — 67 and 87 design units: until they arrived
`lineHeightPt`'s third term was zero for every vendored face and only a synthetic one could show it
contributing anything.

**The workbook's own bytes did not move.** Its Normal style is Carlito 11 pt, which none of the new
faces touches, so the 13.427734375 → 18 → 20 → 15.0 pt derivation above and the `sha256` that
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) pins it by are unchanged.

## Expectation at this milestone

**There is no `expected.ir.json`, and that is on purpose.** FS-06 §5 supplies `FontMetrics` and the
derived default; *applying* it to rows is FS-03 §3.1's, and reaching this workbook at all needs
FS-01's style and worksheet readers. Neither front consumes the derivation yet, so an end-to-end
golden would be a display list nobody produces. The targeted assertions above are this fixture's
expectations until then (`FEATURE-REGISTRY-TOOLING.md` §6.5, REG005), and the golden lands with
FS-03 §3.1.

What FS-06 §5 owes and this package does **not** yet get:

- FS-03 §3.1 calling `FontMeasurement.DefaultRowHeightPt` for a sheet with no stored default, and the
  three rows above coming out at the derived height.
- FS-03 §3.2's auto-height growth over the same metrics, whose own padding (§3.2 step 4) is the
  same 2 px this fixture's OPEN-13 note is about — the two modules now state one padding, and a row
  height derived two ways would be two row heights.

No W-code. FS-06 §5 registers none: a derived default is not an approximation of something the file
stated, so there is nothing to report at the moment of decision (FS-09 §6). If OPEN-2's rig shows
the rule is wrong rather than merely provisional, that is a change to the rule, not a warning.
