# NUM/colors

**Exercises:** FS-02 §14 — the eight named colour modifiers' fixed sRGB, `[ColorN]`'s resolution to
index `N + 7` of the workbook's palette, and the case-insensitivity §14 states for both spellings.

**Registered under:** `F-NUM-color` (FS-02).

## Intent

Six cells, one format code and one value per cell from `A1` down, over a workbook that **declares its
own palette**.

| cell | value | format code | expected | colour | why it is here |
|---|---|---|---|---|---|
| `A1` | `255` | `[Blue]0" units"` | `255 units` | `#0000FFFF` | §18 **row 42** |
| `A2` | `7` | `[Color3]0` | `7` | `#0A0A0AFF` | `N + 7`: `[Color3]` is palette **index 10** |
| `A3` | `7` | `[color3]0` | `7` | `#0A0A0AFF` | §14's case-insensitivity, on the `[ColorN]` spelling |
| `A4` | `7` | `[rED]0` | `7` | `#FF0000FF` | §14's case-insensitivity, on a name — and a named colour ignores the palette override |
| `A5` | `7` | `[Color1]0` | `7` | `#0A0808FF` | the bottom of §14's `1…56`: **index 8** |
| `A6` | `7` | `[Color56]0` | `7` | `#333333FF` | the top of it: **index 63**, which the workbook's 56 entries do not reach, so the default stays |

**The palette is a workbook override, and every entry spells its own index.** `xl/styles.xml`
declares `colors/indexedColors` with 56 `rgbColor` entries, index `i` being `FF0A`*ii**ii* for *ii* =
`i` in two hex digits — so index 0 is `FF0A0000`, index 10 is `FF0A0A0A`, index 55 is `FF0A3737`.
`expected-strings.json`'s top-level `palette` is what FS-01 §6.7.1 hands over of it (opaque,
`#RRGGBBAA`): indices 8–55 of that list and the defaults 56–63, and `ExpectedStringsFixtureTests` cross-checks the two through the real
`IndexedPalette.WithOverride`, so the JSON cannot drift from the bytes.

Two reasons for a synthetic palette rather than the §6.7.1 default:

- **It makes the index readable.** `[Color3] → #0A0A0AFF` carries the index in the value, so
  `A2` states `N + 7` rather than asserting a colour a reader has to look up. Against the default
  palette the same assertion reads `[Color3] → #FF0000FF`, which is also `[Red]` and also index 2: the
  default palette repeats its first eight colours, and there `N − 1` looks right up to `[Color8]`.
- **It proves the palette *parameter* is what is consulted.** FS-02 §1 hands `Compile` the resolved
  56 precisely so `[ColorN]` needs no workbook model, and FS-01 §6.7.1 is where the override is
  applied. An engine carrying an internal copy of the default table would pass every assertion here
  against a default palette and fail `A2`, `A3` and `A5` against this one; `A6` is the default's either way.

`A4` is the control for that second reason: `[rED]` is one of §14's eight fixed values, so it must
come out `#FF0000FF` even though palette indices 2 and 10 have been moved. Named colours are a
table in §14, not palette entries.

**Two boundaries §14 draws are deliberately *not* in this workbook.** `[ColorN]` with `N` outside
1–56 is an invalid code (W2101 → General), and a colour name that is not one of the eight English
ones is not a §4 token at all — §4's by-exclusion row drops it and reports **W2102**, which is the
treatment §14's "locale colour names other than English are not recognised" lands on. Both are
pinned, but elsewhere:

| boundary | where it is pinned | why not here |
|---|---|---|
| `[Color99]0` → W2101 | `NUM/invalid-formats` `A12` | desktop Excel refuses a workbook carrying it (measured, the unpublished oracle-probe record FS-02-num-fixture-load §4) |
| `[Color0]`, `[Color57]` → W2101 | `NumberFormatCompilerTests` | the same, and the lower boundary needs no second workbook |
| a non-English colour name → W2102, token dropped | `NumberFormatCompilerTests` | `[ENG]0`, the same shape, is likewise refused by Excel (§4 of the same probe record) |

This workbook has to stay loadable, because its `indexedColors` override is what the later
end-to-end tier reads — a fixture whose subject is a workbook palette cannot be a workbook Excel will
not open.

## Ground truth

**Excel 16.0.20625 printed this workbook on 2026-12-30: the six cells have the six colours above.** Row 42
is FS-02 §18's, which is normative; the rest is §14's own table and prose.
`NumberFormatCompilerTests.The_eight_named_colours_are_the_ones_S14s_table_prints` reads §14's colour
table out of `docs/FS/FS-02-number-formats.md` and checks every row through
`Compile("[Name]0").Sections[0].Color` — the compiler's own answer rather than the `NamedColors`
table behind it — so the FS document is the oracle for all eight values and this README does not
become a second copy that can drift. The `N + 7` rule, the 1–56 range and the case-insensitivity
are §14's sentences verbatim.

The palette values themselves are an **input**, not an expectation: they are whatever this workbook
declares, and FS-01 §6.7.1 is the section that says a declared `indexedColors` replaces the palette
from index 0 upward.

## The page

`tests/Rendlio.Engine.Tests/NumberColourConversionTests.cs` converts the workbook and compares the colours on
the page with Excel's: there the code and the palette come out of `input.xlsx`. The other tests state both
in JSON and check them against the generator.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs` — six OPC parts, one `numFmt` per
distinct code, one `cellXfs` entry and one cell per row, each carrying its own value written
round-trip (`"R"`) in the invariant culture, plus the `colors/indexedColors` element described above
(the one NUM workbook that has it). `ExpectedStringsFixtureTests` cross-checks the code, the value
and the palette against the generator. ZIP entries are written in a fixed order with every entry
timestamped 1980-01-01, so the bytes are reproducible; `NumFixtureRegeneration` compares the
committed bytes against what the generator produces, and `spec/excel-verdicts.json` pins them by
SHA-256.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: opens

The verdict is measured, not assumed: `spec/excel-verdicts.json` records it from a
`tools/fixture-verdicts probe` run against local desktop Excel, and the row names the build that
observed it. Two things that run settles beyond the load itself, both worth recording because a
reader would otherwise have to guess:

- **A 56-entry `indexedColors` list loads**, so the override need not be the 64 Excel itself writes.
  `spec/fixtures/STY/indexed-palette/input-override.xlsx` had already shown that for eight entries;
  this is the same answer for 56, which reach up to `[Color48]` (FS-02 §14).
- **The lowercase spellings load** — `[color3]` and `[rED]` are both in this workbook, and Excel reads every
  token in any letter case (§4).

The probe answers only "does the file load"; the expected colours come from FS-02 §14 and from the
palette this workbook declares.

## Expectation at this milestone

All six cases run **render tier** through `ExpectedStringsFixtureTests`: each asserts the exact
segment list and the colour override, and the row-42 case also asserts the value class and the hash
eligibility every Number rendering carries (§2, §17). All six assert an empty warning multiset — a
recognised colour modifier is a faithful rendering and emits no diagnostic at all (§1).
