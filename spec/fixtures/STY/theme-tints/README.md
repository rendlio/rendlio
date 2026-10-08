# STY/theme-tints

**Exercises:** FS-01 §6.7.2 — the `a:clrScheme` slot parse, the SpreadsheetML `@theme` index
mapping with its dk/lt swap, and the `@tint` HSL algorithm.

**Registered under:** `F-STY-colors-theme` (FS-01 — "clrScheme slots, index swap, tint maths").

## Intent

One workbook, `input.xlsx`, whose `xl/theme/theme1.xml` declares all twelve `a:clrScheme` slots as
`a:srgbClr` and whose `xl/styles.xml` names each of the 31 `(@theme, @tint)` pairs below **twice** —
once as a `font/color` and once as a `patternFill/fgColor` — with one `cellXfs` entry and one cell
per pair. Two things follow from that shape:

- Every slot is a literal, so a tint reading never depends on §6.7.2's pinned `a:sysClr` table. The
  `a:sysClr` path is `STY/theme-sysclr-no-lastclr`'s subject and is deliberately absent here.
- Each pair is reachable as text and as a fill, so the styles-core child can assert that the two
  paths resolve identically.

**Two tripwires** make the readings falsifiable rather than merely green:

| tripwire | where | must never be read |
|---|---|---|
| `<a:srgbClr val="123456"/>` | the **first** `a:solidFill` of `a:fmtScheme/a:fillStyleLst` | a reader matching `a:srgbClr` by *name* would take a fill style as a colour-scheme slot |
| a full spare `a:clrScheme`, every slot `FF00FF` | inside `a:extraClrSchemeLst/a:extraClrScheme` | a reader taking the *last* `a:clrScheme` in the part, rather than the one inside `a:themeElements`, would resolve every slot to magenta |

The theme also carries `a:fontScheme` with `majorFont` latin `Cambria` and `minorFont` latin
`Calibri`, which §6.4 consumes when a font declares `scheme/@val`, plus `a:ea`/`a:cs` faces that
must **not** be read (they are the text module's at M5).

The rest of `a:fmtScheme` — two more fills after the tripwire, and three entries each in
`a:lnStyleLst`, `a:effectStyleLst` and `a:bgFillStyleLst`, all `a:schemeClr val="phClr"` — is
there because ECMA-376 `CT_StyleMatrix` requires three children in each of the four lists and
**desktop Excel enforces it**: with any one of them shortened, Excel refuses the workbook outright
(measured per list in
[`docs/internal/oracle-probes/RE-141-fixture-refusals.md`](../../../../docs/internal/oracle-probes/RE-141-fixture-refusals.md)
§2). None of it is read by anything this fixture asserts.

## Ground truth

**The FS-01 §6.7.2 algorithm itself**, which is what this fixture is about — there is no oracle
reading here and none is needed: §6.7.2 states the four steps normatively (RGB→HSL, the luminance
transform, HSL→RGB by sextant, `round(255·x)` half away from zero), so the expected bytes are a
computation and not an observation. They were computed by an implementation written separately from
the engine's, and the engine is compared against them.

The twelve slots:

| slot | sRGB | slot | sRGB | slot | sRGB |
|---|---|---|---|---|---|
| `dk1` | `000000` | `lt2` | `E7E6E6` | `accent4` | `FFC000` |
| `lt1` | `FFFFFF` | `accent1` | `4472C4` | `accent5` | `5B9BD5` |
| `dk2` | `44546A` | `accent2` | `ED7D31` | `accent6` | `70AD47` |
| | | `accent3` | `A5A5A5` | `hlink` | `0563C1` |
| | | | | `folHlink` | `954F72` |

The swap and the two hyperlink slots, untinted:

| `@theme` | slot | resolved |
|---|---|---|
| 0 | `lt1` | `FFFFFF` |
| 1 | `dk1` | `000000` |
| 2 | `lt2` | `E7E6E6` |
| 3 | `dk2` | `44546A` |
| 10 | `hlink` | `0563C1` |
| 11 | `folHlink` | `954F72` |

`@theme="4"` with `tint="0"` resolves to `4472C4` — §6.7.2 step 2's `t = 0 → L' = L` arm, spelled
out rather than omitted.

The six accents at ±0.25 and ±0.5:

| `@theme` | slot | base | `tint="-0.5"` | `tint="-0.25"` | `tint="0.25"` | `tint="0.5"` |
|---|---|---|---|---|---|---|
| 4 | `accent1` | `4472C4` | `203864` | `2F5597` | `7395D3` | `A2B9E2` |
| 5 | `accent2` | `ED7D31` | `843C0B` | `C55A11` | `F29E65` | `F6BE98` |
| 6 | `accent3` | `A5A5A5` | `535353` | `7C7C7C` | `BCBCBC` | `D2D2D2` |
| 7 | `accent4` | `FFC000` | `806000` | `BF9000` | `FFD040` | `FFE080` |
| 8 | `accent5` | `5B9BD5` | `1F4E79` | `2E75B6` | `84B4E0` | `ADCDEA` |
| 9 | `accent6` | `70AD47` | `385724` | `548235` | `93C572` | `B7D8A1` |

**Corroborated from outside the FS.** The negative column is the palette Excel's own colour picker
publishes for the default Office theme: `2F5597` is "Blue, Accent 1, Darker 25 %" and `203864` is
"Darker 50 %", and the same holds down the column for the other five accents. That is an
independent check on §6.7.2's step 2 and step 3 for `t < 0`; the positive column has no such
published counterpart, because Excel's "Lighter" entries are `a:lumMod`/`a:lumOff` pairs rather than
SpreadsheetML tints (`4472C4` at `lumMod 60 %`/`lumOff 40 %` is `8FAADC`, Excel's "Lighter 40 %",
which `DrawingMlColorTransformsTests` pins separately).

## Assertions

`tests/Rendlio.Ooxml.Tests/StyleFixtureTests.cs`, over the committed bytes through the real
container guards, the real part graph and the real `ThemeReader`:

1. The theme parses with no W1005 and no W2002, and each of the twelve slots resolves to the value
   tabulated above.
2. `MajorLatinTypeface` is `Cambria` and `MinorLatinTypeface` is `Calibri`.
3. Both tripwires are still in the committed bytes, and no slot resolved to either decoy.
4. Every `(@theme, @tint)` pair resolves to the exact sRGB bytes tabulated above, with no deviation
   and with alpha `FF`.
5. `styles.xml` still declares exactly those 31 pairs, once as `<color …/>` and once as
   `<fgColor …/>` — so a regeneration that changed the pairs fails here rather than leaving this
   README describing a different file.
6. Two runs over the same bytes agree, slot for slot and warning for warning (FS-00 §3 R4).

## Provenance

Hand-authored OPC package, generated by `StyleFixtures` in `tests/Rendlio.Ooxml.Tests` (not
produced by Excel). Seven parts: the five of a minimal workbook plus `xl/styles.xml` and
`xl/theme/theme1.xml`. ZIP entries are written in a fixed order with every entry timestamped
1980-01-01, so the bytes are reproducible; `StyleFixtureTests` compares the committed parts against
what the generator produces, part by part, and the whole file is ~3.4 KB.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FixtureRegeneration
```

The slot values are the default Office theme's, which is input data rather than a claim about Excel
behaviour: any twelve distinct colours would do, and these make the file plausible to a reader.

**Desktop Excel opens it** — 16.0.20326, `spec/excel-verdicts.json`, obtained by handing the
committed bytes to `tools/fixture-verdicts -- probe`. It did **not** until 2026-10-07: the
`a:fmtScheme` style lists were short, which Excel refuses (see the Intent section above and
[`docs/internal/oracle-probes/RE-141-fixture-refusals.md`](../../../../docs/internal/oracle-probes/RE-141-fixture-refusals.md)
§2 for the per-list bisect). That mattered here more than anywhere else in the tree: the *Ground
truth* section corroborates this palette against Excel's own colour picker, so a workbook Excel
would not load was the one thing this fixture could not afford to be. The pinned values were
unaffected — they are computed from §6.7.2, not read out of the file — and the fix changed no
assertion.

## Expectation at this milestone

Assertions 1–6 run today. What does **not** run yet is the path from a cell to its resolved colour:
nothing reads `xl/styles.xml`, so the `cellXfs`/`fonts`/`fills` chain this workbook carries is
exercised by the styles-core child, which extends this directory rather than adding another.
