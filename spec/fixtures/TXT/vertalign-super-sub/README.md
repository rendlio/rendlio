# `TXT/vertalign-super-sub`

**Exercises** — FS-06 §7's three factors over rich-text runs: the effective size a `vertAlign` run's
glyphs are emitted at, and the two baseline shifts, in the IR's y-down convention. Three cells, in
the x² / H₂O pattern, and a third that carries both directions at a **second** size beside baseline
runs at the first.

**Feature ids** — `F-TXT-vertalign`.

**Warning codes** — none. The fixture's family is one FS-06 §2 bundles, so §1 resolves it in
silence, every glyph is covered, and §7 is a placement rule with no deviation to report: the compat
report carries `F-TXT-vertalign` as `rendered` and nothing else.

**Open items** — `OPEN-4` (are `2/3`, `0.33` and `0.25` what Excel does?). This fixture does **not**
answer that, and which way it points matters: it pins what *Rendlio* does with the factors FS-06 §7
records, so that OPEN-4's discovery task — the same workbook rendered in Excel at 400% zoom on the
oracle rig — has something to compare against. If Excel turns out to disagree, that is evidence for
the OPEN row and the golden moves with the FS text and the constants, in one change, never alone.
The rig's instructions are
[`docs/internal/oracle-probes/FS-06-open-4-vertalign-factors.md`](../../../../docs/internal/oracle-probes/FS-06-open-4-vertalign-factors.md).

## What is in here

| file | what it is |
|---|---|
| `input.xlsx` | one sheet, three inline-string cells `A1`–`A3`, each a sequence of `<r>` runs whose `rPr` states its own `sz`, `rFont val="Carlito"` and — for six of the nine — a `vertAlign` |
| `expected.runs.ir.json` | the golden: FS-06 §6's ops for those three cells, in canonical IR form |

The three cells:

| cell | reads as | runs (text, `sz`, `vertAlign`) |
|---|---|---|
| `A1` | x² | `x` 11 — · `2` 11 superscript |
| `A2` | H₂O | `H` 11 — · `2` 11 subscript · `O` 11 — |
| `A3` | x² H₂ at two sizes | `x` 11 — · `2` **24** superscript · `H` 11 — · `2` **24** subscript |

**`A3` is the one that makes "from the original run size" falsifiable.** FS-06 §7 says the shifts are
`0.33 × sizePt` and `0.25 × sizePt` "computed from the **original** run size", and there are three
sizes a shaper could plausibly reach for: the run's own, the reduced one it is about to draw at, and
whatever the run before it asked for. A cell where every run agreed about size cannot tell the first
from the third. Here the shifted runs ask for 24 pt while the baseline runs beside them ask for 11,
so `7.92` and `3.63` are different numbers and only one of them is §7's.

### Why the golden is not called `expected.ir.json`

Because it is not one, for the same reason as
[`TXT/shape-kern-liga`](../shape-kern-liga/README.md#why-the-golden-is-not-called-expectedirjson).
`expected.ir.json` means *the IR of this workbook*, and nothing can produce that yet: FS-01 §6 turns
a workbook's style records and rich text into the styled runs FS-06 §6 shapes, and FS-03 places the
resolved glyphs in a cell on a page — both unmerged. `expected.runs.ir.json` is a document built
**around the shaped runs alone**, so that the canonical serializer (FS-08 §6, the only serializer any
golden may use) has something to serialize. Everything outside `pages[0].ops` is a carrier and none
of it is a claim:

- the page is `1 pt × 1 pt`, the smallest FS-08 §7 admits — chosen precisely so it cannot be mistaken
  for a page FS-03 computed;
- `meta.sourceSha256` is the digest of the empty byte string, because the run that produced these ops
  read no workbook;
- the three cells' ops sit on one page one after another, each starting at `xPt = 0` — they are three
  segments in their own coordinates, not a layout;
- `fonts[]` is not a carrier — `ops[].fontId` indexes it and FS-08 §7 rejects a document whose ids do
  not resolve.

The true `expected.ir.json` lands when FS-01 §6 and FS-03 do, over this same `input.xlsx`.

## Ground truth — where every number in the golden comes from

Two independent sources, and neither is this pipeline.

**The glyphs and their design units: the font's own binary tables.** Pinned in
`tests/Rendlio.Text.Tests/CarlitoTables.cs` and read out of the vendored
`src/Rendlio.Text/Assets/Fonts/Carlito-Regular.ttf` (Carlito 1.104, digest `f6418f70…` per
`src/Rendlio.Text/Assets/manifest.json`) with a throwaway table reader — `cmap` (platform 3,
encoding 1, format 4) for the ids and `hmtx` via `hhea.numberOfHMetrics` for the advances. An oracle
taken from the code under test would prove only that the code agrees with itself.

`head.unitsPerEm` = **2048**.

| character | gid | `hmtx` advance |
|---|---|---|
| `x` U+0078 | 138 | 887 |
| `2` U+0032 | 401 | 1038 |
| `H` U+0048 | 15 | 1276 |
| `O` U+004F | 27 | 1356 |

Two notes on that table, both load-bearing:

- **The raised and lowered `2` is gid 401 — the ordinary DIGIT TWO.** FS-06 §6.5's feature set is
  closed and carries no `sups` or `subs`, and §7 states a scale and a shift and no substitution, so a
  superscript run draws the same glyph the baseline would. Neither U+00B2 nor a `sups` variant appears
  anywhere in the golden, and an implementation that reached for one would be inventing a rule the FS
  does not have.
- **1038 is also `.notdef`'s advance.** Coincidence, not an alias. Every assertion on the `2` checks
  the gid as well, because the advance alone could not tell a raised digit from a raised placeholder.

**The geometry: FS-06 §7 restated, at the sizes the workbook asks for.** Effective size is
`2/3 × sizePt`; the superscript baseline is `0.33 × sizePt` above the segment baseline and the
subscript's is `0.25 × sizePt` below it, both fractions of the **original** size, and in the IR's
y-down convention (FS-00 §6) "above" is negative.

| original `sizePt` | effective size | superscript `yBaselinePt` | subscript `yBaselinePt` |
|---|---|---|---|
| 11 | `2/3 × 11` = 7.3333… | `−0.33 × 11` = −3.63 | `+0.25 × 11` = 2.75 |
| 24 | `2/3 × 24` = **16 exactly** | `−0.33 × 24` = −7.92 | `+0.25 × 24` = 6 |

24 pt was chosen for the second size because its reduced size is exact in binary64, so that half of
the golden can be read without arithmetic.

FS-06 §6.6's conversion, `advPt = hb_advance / upem × sizePt`, with §7's effective size as the
`sizePt` in it — which is what "glyphs shaped at the reduced size" comes to when HarfBuzz's own scale
is the em square (`ShapingFont` sets it there, so shaping returns design units and the point size
enters only here):

| glyph | at | design units | pt | golden (4 dp, FS-08 §6) |
|---|---|---|---|---|
| 138 (`x`) | 11 | 887 | 4.76416015625 | `4.7642` |
| 401 (`2`) | 7.3333… | 1038 | 3.716796875 | `3.7168` |
| 15 (`H`) | 11 | 1276 | 6.853515625 | `6.8535` |
| 27 (`O`) | 11 | 1356 | 7.283203125 | `7.2832` |
| 401 (`2`) | 16 | 1038 | 8.109375 | `8.1094` |

**The pen is not moved by a shift.** §7 changes the baseline and the size; the horizontal advance is
the run's own, at the reduced width. So `A2`'s `O` starts at `6.8535 + 3.7168` and sits back on
`yBaselinePt = 0`, and `A3`'s ops step `0 → 4.7642 → 12.8735 → 19.7271` — each the previous plus the
previous run's advance, rounded once at serialization and not accumulated from rounded values.

**Every factor is falsifiable, which is the point of choosing these three cells.** Three plausible
implementations produce three different goldens:

| what it would do | what would show |
|---|---|
| skip §7 entirely | `sizePt` 11 and `yBaselinePt` 0 on the shifted runs |
| take the shift off the **reduced** size | −2.42 instead of −3.63 at 11 pt, and −5.28 instead of −7.92 at 24 |
| shift the baseline and leave the glyphs at full size | `advPt` 5.5752 instead of 3.7168 |
| take every shift off the segment's or the first run's size | −3.63 on `A3`'s 24 pt runs instead of −7.92 |

`VertAlignFixtureTests.The_three_factors_are_falsifiable_against_the_unscaled_unshifted_geometry`
asserts against each of those, so a shaper that quietly took one of them fails here rather than
producing a golden that still looks plausible.

## Assertions

`tests/Rendlio.Text.Tests/VertAlignFixtureTests.cs`:

| case | what it pins |
|---|---|
| the cells shape to their golden | the canonical bytes of the three segments, against the committed file |
| every glyph traces to the font's own tables | the four gids and their advances, recomputed from `CarlitoTables` at each of the two effective sizes — so the golden and the font's binary have to agree, not the golden and the shaper |
| every placement is §7's rule over the workbook's own sizes | per run: effective size and shifted baseline, as products of the three constants and the size *that run* declares |
| the three factors are falsifiable | the four wrong implementations above, each excluded by name |
| the committed workbook states the runs the assertions shape | `sheet1.xml` walked as markup: nine `<r>`, each `rPr`'s `sz`, `rFont` and `vertAlign` (absent on the three baseline runs), and both sizes present |
| resolution reported no deviation | `Source = Bundled`, reason null, no warnings, no `fonts.substitutions[]`, no `fonts.missing[]`, and `features[]` exactly `F-TXT-resolution` + `F-TXT-shaping` + `F-TXT-vertalign`, all three `rendered`, the last with a count of three cells |
| determinism | two independent runs serialize to the same bytes (FS-00 §3 R4) |
| the golden is canonical and valid | re-serializing it reproduces it, and FS-08 §7 validation is clean |
| committed form | LF endings, no BOM, one trailing LF |
| the rig's three documents state the code's factors | FS-06 §7, the OPEN-4 probe sheet and this README each quote `2/3 × sizePt`, `0.33 × sizePt` and `0.25 × sizePt` |

`tests/Rendlio.Text.Tests/VertAlignTests.cs` carries the rest of FS-06 §7 against the shaper
directly — both directions, the original-size derivation isolated from the reduced-size one, the
per-run placement handoff §7's last bullet owes §8, the `F-TXT-vertalign` cadence, the boundary's
refusal of an undefined `vertAlign`, and the culture case.

## The seam FS-06 §8 consumes

§7's last bullet — "underline/strike geometry for such runs uses the reduced size's metrics at the
shifted baseline" — needs two numbers per run that §8 cannot derive from the styled run it was
handed. They are on the shaper's own output as `ShapedLine.RunPlacements`, index-aligned with the
styled runs beside `RunAdvancesPt`: `(EffectiveSizePt, YBaselinePt)`, filled for every run including
one that shaped to nothing. **FS-06 §8 is not merged**, so nothing reads them yet and this fixture
asserts no decoration geometry; the struck-superscript case belongs to §8's own change, over this
same workbook.

## Provenance of the workbook

Generated by `tests/Rendlio.Text.Tests/TextFixtures.cs` over the raw ZIP writer in
`tests/Rendlio.Harness/ZipBuilder.cs`, and held to the committed bytes by
`TextFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces`. The three cells are
declared once, in `TextFixtures.VertAlignCells`, and both the workbook and the runs the assertions
shape are built from that one declaration — so the bytes and the golden cannot come to describe
different text. To rebuild both:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~TextFixtureRegeneration
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~VertAlignFixtureTests
```

then review the diff, re-probe `spec/excel-verdicts.json` and commit.

No `fonts/` directory: this fixture is about what the **bundled** Carlito does with text, so
supplying a face beside it would be supplying the thing under test.

## Excel

Desktop Excel opens this workbook — observed, on build 16.0.20326, and pinned to these exact bytes by
the row in [`spec/excel-verdicts.json`](../../../excel-verdicts.json). It is the same ordinary
hand-authored package shape as its `TXT/` siblings — content types, package and workbook
relationships, one worksheet, a style table, and a schema-complete theme part (`a:ea`/`a:cs` beside
`a:latin`, and every `a:fmtScheme` style list at `CT_StyleMatrix`'s minimum of three entries) —
differing in carrying inline rich text rather than plain cells. `CT_RPrElt` is an unbounded choice, so
the `rPr` child order is Excel's own habit (the toggle first, then `sz`, `color`, `rFont`, `family`)
rather than a schema requirement. Nothing in it is meant to be refused.

Opening it is also how a human checks the fixture is about what it says: `A1` should read x², `A2`
H₂O, and `A3` a small raised 2 and a small lowered 2 that are visibly larger than `A1`'s.
