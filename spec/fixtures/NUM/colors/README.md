# NUM/colors

**Exercises:** FS-02 §14 — the eight named colour modifiers' fixed sRGB, `[ColorN]`'s resolution to
entry `N − 1` of the 56-entry legacy palette `Compile` is handed, and the case-insensitivity §14
states for both spellings.

**Registered under:** `F-NUM-color` (FS-02).

## Intent

Six cells, one format code and one value per cell from `A1` down, over a workbook that **declares its
own palette**.

| cell | value | format code | expected | colour | why it is here |
|---|---|---|---|---|---|
| `A1` | `255` | `[Blue]0" units"` | `255 units` | `#0000FFFF` | §18 **row 42** |
| `A2` | `7` | `[Color3]0` | `7` | `#0A0202FF` | `N − 1`: `[Color3]` is palette **index 2** |
| `A3` | `7` | `[color3]0` | `7` | `#0A0202FF` | §14's case-insensitivity, on the `[ColorN]` spelling |
| `A4` | `7` | `[rED]0` | `7` | `#FF0000FF` | §14's case-insensitivity, on a name — and a named colour ignores the palette override |
| `A5` | `7` | `[Color1]0` | `7` | `#0A0000FF` | the bottom of §14's `1…56` |
| `A6` | `7` | `[Color56]0` | `7` | `#0A3737FF` | the top of it — the index that makes `Compile`'s 56-entry contract load-bearing |

**The palette is a workbook override, and every entry spells its own index.** `xl/styles.xml`
declares `colors/indexedColors` with 56 `rgbColor` entries, index `i` being `FF0A`*ii**ii* for *ii* =
`i` in two hex digits — so index 0 is `FF0A0000`, index 2 is `FF0A0202`, index 55 is `FF0A3737`.
`expected-strings.json`'s top-level `palette` is the same list as FS-01 §6.7.1 resolves it (opaque,
`#RRGGBBAA`), and `ExpectedStringsFixtureTests` cross-checks the two through the real
`IndexedPalette.WithOverride`, so the JSON cannot drift from the bytes.

Two reasons for a synthetic palette rather than the §6.7.1 default:

- **It makes the off-by-one readable.** `[Color3] → #0A0202FF` carries the index in the value, so
  `A2` states `N − 1` rather than asserting a colour a reader has to look up. Against the default
  palette the same assertion reads `[Color3] → #FF0000FF`, which is also `[Red]` — true, but it says
  nothing to anyone who has not memorised the table.
- **It proves the palette *parameter* is what is consulted.** FS-02 §1 hands `Compile` the resolved
  56 precisely so `[ColorN]` needs no workbook model, and FS-01 §6.7.1 is where the override is
  applied. An engine carrying an internal copy of the default table would pass every assertion here
  against a default palette and fail all four `[ColorN]` cells against this one.

`A4` is the control for that second reason: `[rED]` is one of §14's eight fixed values, so it must
come out `#FF0000FF` even though palette index 2 has been moved to `#0A0202FF`. Named colours are a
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

**FS-02 §18 row 42, which is normative and Excel-verified, plus §14's own table and prose.**
`NumberFormatCompilerTests.The_eight_named_colours_are_the_ones_S14s_table_prints` reads §14's colour
table out of `docs/FS/FS-02-number-formats.md` and checks every row through
`Compile("[Name]0").Sections[0].Color` — the compiler's own answer rather than the `NamedColors`
table behind it — so the FS document is the oracle for all eight values and this README does not
become a second copy that can drift. The `N − 1` rule, the 1–56 range and the case-insensitivity
are §14's sentences verbatim.

The palette values themselves are an **input**, not an expectation: they are whatever this workbook
declares, and FS-01 §6.7.1 is the section that says a declared `indexedColors` replaces the palette
from index 0 upward.

## Deferrals recorded

Two tiers of this fixture are not run yet, and both are named here so their absence is a record
rather than a gap:

- **The end-to-end tier — reading the code *and the palette* out of `input.xlsx`.** The cases carry a
  `cell` binding and the workbook carries the override for exactly this, but the chain that resolves
  `cellXfs/@numFmtId` → `numFmt/@formatCode` and `colors/indexedColors` → `Compile`'s palette
  argument is FS-01 §6.3/§6.7.1's, and no call site joins it to this engine until FS-03 wires layout.
  Until then `ExpectedStringsFixtureTests` states the code and the palette in JSON and cross-checks
  both against the generator, which is double entry rather than an oracle.
- **The IR-level assertion — `TextRun.rgba = ColorOverride ?? fontColor`.** §14 gives the override to
  `FormatResult.ColorOverride` and FS-08 gives the write to layout, so the assertion that a coloured
  cell reaches the IR coloured belongs to FS-03's call site. What this fixture pins is the value
  handed over, which is the half FS-02 owns. FS-02's own fixture table calls this "TextRun.rgba
  override in IR" for that reason.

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
  this is the same answer at the size FS-02 §14 needs.
- **The lowercase spellings load** — `[color3]` and `[rED]` are both in this workbook, so §14's
  case-insensitivity is not a code Excel refuses to open. What Excel *prints* for them is a
  different question; §14 annotates these two spellings as case-insensitive, which is why the engine
  reads them and FS-02 **OPEN-13**, the row for the tokens §4 does *not* annotate, does not reach
  them.

The probe answers only "does the file load"; the expected colours come from FS-02 §14 and from the
palette this workbook declares.

## Expectation at this milestone

All six cases run **render tier** through `ExpectedStringsFixtureTests`: each asserts the exact
segment list and the colour override, and the row-42 case also asserts the value class and the hash
eligibility every Number rendering carries (§2, §17). All six assert an empty warning multiset — a
recognised colour modifier is a faithful rendering and emits no diagnostic at all (§1).
