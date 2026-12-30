# `TXT/shape-kern-liga`

**Exercises** — FS-06 §6.5's OpenType feature set, over text where two of its six flags are
unmistakable: `kern` moves a pair, `liga` replaces two characters with one glyph. Together with
§6.1's filtering, §6.2's itemization and §6.6's glyph emission, that is what a golden over shaped
runs can pin before layout exists.

**Feature ids** — `F-TXT-shaping`.

**Warning codes** — none. The fixture's family is one FS-06 §2 bundles, so §1 resolves it in
silence; a warning in this fixture's suites would be §6's and there are none to raise.

**Open items** — `OPEN-3` (is `kern=1, liga=1, calt=1, dlig=0, hlig=0, smcp=0` what Excel does?).
This fixture does **not** answer that, and it is important to be clear about which way it points:
it pins what *Rendlio* does with the set FS-06 §6.5 records, so that OPEN-3's discovery task —
a diagnostic font rendered in Excel on the oracle rig — has something to compare against. If Excel
turns out to disagree, that is evidence for the OPEN row and the golden moves with the FS text, in
one change, never alone.

## What is in here

| file | what it is |
|---|---|
| `input.xlsx` | one sheet, one cell `A1`, whose style names `Carlito` and whose text is `AV fi` |
| `expected.runs.ir.json` | the golden: FS-06 §6's ops for that text, in canonical IR form |

### Why the golden is not called `expected.ir.json`

Because it is not one. `expected.ir.json` means *the IR of this workbook*, and nothing can produce
that yet: FS-01 §6 turns a workbook style record into the `FontKey` FS-06 §1 resolves, and FS-03
places the resolved glyphs in a cell on a page — both unmerged. `expected.runs.ir.json` is a
document built **around the shaped runs alone**, so that the canonical serializer (FS-08 §6, the
only serializer any golden may use) has something to serialize. Everything outside `pages[0].ops` is
a carrier and none of it is a claim:

- the page is `1 pt × 1 pt`, the smallest FS-08 §7 admits — chosen precisely so it cannot be
  mistaken for a page FS-03 computed;
- `meta.sourceSha256` is the digest of the empty byte string, because the run that produced these
  ops read no workbook;
- `fonts[]` is not a carrier — `ops[].fontId` indexes it and FS-08 §7 rejects a document whose ids
  do not resolve.

The true `expected.ir.json` lands when FS-01 §6 and FS-03 do, over this same `input.xlsx`.

## Ground truth — where every number in the golden comes from

**From the font's own binary tables, never from the shaper.** The values are pinned in
`tests/Rendlio.Text.Tests/CarlitoTables.cs` and were read out of the vendored
`src/Rendlio.Text/Assets/Fonts/Carlito-Regular.ttf` (Carlito 1.104, digest
`f6418f70…` per `src/Rendlio.Text/Assets/manifest.json`) with a throwaway table reader. An oracle
taken from the code under test would prove only that the code agrees with itself.

`head.unitsPerEm` = **2048**.

| what | table | value |
|---|---|---|
| `A` → glyph | `cmap` (platform 3, encoding 1, format 4) | 3 |
| `V` → glyph | same | 40 |
| ` ` → glyph | same | 2 |
| `f` → glyph | same | 61 |
| `i` → glyph | same | 98 |
| `f` + `i` → **one** glyph | `GSUB` `liga`, `latn/dflt`, lookup 37, type 4 LigatureSubst | **67** |
| `A` before `V` | `GPOS` `kern`, `latn/dflt`, lookup 1 (type 9 Extension → type 2 PairPos **format 2**, `valueFormat1 = 0x0004` = XAdvance), `A` in class1 101, `V` in class2 24 | **−89** design units |
| `hmtx` advances | `hmtx` via `hhea.numberOfHMetrics` | `A` 1185, `V` 1162, ` ` 463, `f` 625, `i` 470, glyph 67 **1084**, `.notdef` 1038 |

FS-06 §6.6's conversion, at the workbook's 11 pt — `advPt = hb_advance / upem × sizePt`:

| glyph | design units | pt | golden (4 dp, FS-08 §6) |
|---|---|---|---|
| 3 (`A`) | 1185 − 89 = **1096** | 5.88671875 | `5.8867` |
| 40 (`V`) | 1162 | 6.2412109375 | `6.2412` |
| 2 (` `) | 463 | 2.48681640625 | `2.4868` |
| 67 (`fi`) | 1084 | 5.822265625 | `5.8223` |

**Both effects are falsifiable, which is the point of choosing this text.** With the two features
off the same string measures five glyphs — 3, 40, 2, 61, 98 — and `A` carries its plain `hmtx`
advance of 1185 rather than 1096. `ShapeFixtureTests.The_two_effects_are_falsifiable_against_the_unshaped_metrics`
asserts the difference, so a shaper that quietly stopped applying either feature fails here rather
than producing a golden that still looks plausible.

## Assertions

`tests/Rendlio.Text.Tests/ShapeFixtureTests.cs`:

| case | what it pins |
|---|---|
| shapes to its golden | the canonical bytes of the run, against the committed file |
| every glyph traces to the font's tables | the same four glyphs and advances, recomputed from `CarlitoTables` — so the golden and the font's binary have to agree, not the golden and the shaper |
| the two effects are falsifiable | four glyphs not five, and `A` narrower than its `hmtx` advance |
| resolution reported no deviation | `Source = Bundled`, reason null, no warnings, no `fonts.substitutions[]`, no `fonts.missing[]`, and `features[]` exactly `F-TXT-resolution` + `F-TXT-shaping`, both `rendered` |
| determinism | two independent runs serialize to the same bytes (FS-00 §3 R4) |
| the golden is canonical and valid | re-serializing it reproduces it, and FS-08 §7 validation is clean |
| committed form | LF endings, no BOM, one trailing LF |

`tests/Rendlio.Text.Tests/TextShaperTests.cs` carries the rest of FS-06 §6 — §6.1 filtering, §6.2
attach rules, §6.4's chain with its W5010 or W5003 and `fonts.missing[]` append, and §6.7's W5004.

## Provenance of the workbook

Generated by `tests/Rendlio.Text.Tests/TextFixtures.cs` over the raw ZIP writer in
`tests/Rendlio.Harness/ZipBuilder.cs`, and held to the committed bytes by
`TextFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces`. To rebuild both the
workbook and the golden:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~TextFixtureRegeneration
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~ShapeFixtureTests
```

then review the diff, re-probe `spec/excel-verdicts.json` and commit.

No `fonts/` directory: this fixture is about what the **bundled** Carlito does with text, so
supplying a face beside it would be supplying the thing under test.

## Excel

Desktop Excel opens this workbook. It is the same ordinary hand-authored package shape as its two
`TXT/resolve-*` siblings — content types, package and workbook relationships, one worksheet, a style
table naming the family, and a schema-complete theme part (`a:ea`/`a:cs` beside `a:latin`, and every
`a:fmtScheme` style list at `CT_StyleMatrix`'s minimum of three entries) — differing only in the
family it names and the single cell it carries. Nothing in it is meant to be refused. The row in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) pins that to these exact bytes.
