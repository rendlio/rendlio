# `TXT/vertical-255`

**Exercises** — FS-06 §9's vertical stacking: one cell at `alignment/@textRotation="255"`, split into
grapheme clusters, each cluster shaped in isolation, stacked at one `lineHeightPt(sizePt)` of pitch
and centred across the stack axis by its own shaped advance.

**Feature ids** — `F-TXT-vertical`.

**Warning codes** — none. The family the workbook names is one FS-06 §2 bundles, so §1 resolves it in
silence; every character is covered, so §6.7 counts nothing; and §9 is a placement rule with no
deviation to report. The compat report carries `F-TXT-vertical` as `rendered` and nothing else.

**Open items** — none. Unlike its `TXT/vertalign-super-sub` neighbour, §9 carries no provisional
constant: its pitch is FS-06 §5's own function, its centring is the shaped advance, and its baseline
is stated outright. There is nothing here for an oracle rig to measure and no OPEN row to point at.

## What is in here

| file | what it is |
|---|---|
| `input.xlsx` | one sheet, one inline-string cell `A1`, whose `cellXfs` entry carries `applyAlignment="1"` and `<alignment textRotation="255"/>` |
| `expected.runs.ir.json` | the golden: FS-06 §9's three stacked ops for that cell, in canonical IR form |

The cell's text is **four code units and three grapheme clusters**, which is the whole point of it:

| cluster | code points | why it is here |
|---|---|---|
| 0 | U+0065 `e` + U+0301 COMBINING ACUTE ACCENT | **Two code points, one cluster.** UAX #29 rule GB9 keeps an Extend with its base, and Carlito composes the pair into one glyph. A segmentation that walked code points would stack a bare `e` above a floating accent — two baselines where §9 states one. |
| 1 | U+0066 `f` | **Two clusters that would otherwise be one glyph.** On a horizontal line FS-06 §6.5's `liga` replaces `f` + `i` with the single `fi` glyph, which `TXT/shape-kern-liga` pins in this same font. §9 says each cluster is shaped in isolation, so here they must not. |
| 2 | U+0069 `i` | |

The text is declared in `tests/Rendlio.Text.Tests/TextFixtures.cs` as escapes rather than as literal
composed characters: FS-06 §6.1 normalises nothing, so whether the fixture means `e` + U+0301 or the
single U+00E9 has to be a property of the declaration and not of a file's normalisation form.

### The two caller inputs

FS-06 §9's `stackTop` and its stack axis are **inputs**, not things this front derives. §9 names them
and stops there, because both come out of the cell rect, its text insets and its alignment — all
FS-03's, and FS-03 is not merged. So the fixture supplies them, the way it supplies nothing else:

| input | value | what it is |
|---|---|---|
| `stackTop` | **7.5 pt** | the stack's top edge, in the caller's own coordinates |
| stack axis | **21.25 pt** | the vertical line each cluster is centred on |

Both are arbitrary and deliberately not round. A golden whose first baseline had lost the `stackTop`
term entirely would still look plausible against a `0`, and a golden that had swapped the two
coordinates would still be a stack — so the two are different, non-zero, and exact in binary64 so
that nothing in the arithmetic below rounds.

**The cross-front ordering.** This is the same settled input rule FS-06 §8's accounting span takes:
FS-06 owns what a stack looks like, FS-03 owns where it starts. When FS-03 reaches rotation it will
compute these two numbers from the cell, hand them in, and this fixture's golden becomes a fragment
of the end-to-end one — the ops will not change, only what supplies the origin. Until then a reader
who wants to reproduce the golden needs these two numbers, which is why they are here as well as in
the declaration, and why an executable assertion holds the two to each other.

### Why the golden is not called `expected.ir.json`

Because it is not one, for the same reason as
[`TXT/vertalign-super-sub`](../vertalign-super-sub/README.md#why-the-golden-is-not-called-expectedirjson).
`expected.ir.json` means *the IR of this workbook*, and nothing can produce that yet: FS-01 §5 is what
will read `textRotation` off the cell's format and FS-01 §6 what turns the style record into a
shaping request, and FS-03 owns the cell — all unmerged. `expected.runs.ir.json` is a document built
**around the stacked ops alone**, so that the canonical serializer (FS-08 §6, the only serializer any
golden may use) has something to serialize. Everything outside `pages[0].ops` is a carrier and none
of it is a claim:

- the page is `1 pt × 1 pt`, the smallest FS-08 §7 admits — chosen precisely so it cannot be mistaken
  for a page FS-03 computed;
- `meta.sourceSha256` is the digest of the empty byte string, because the run that produced these ops
  read no workbook;
- `fonts[]` is not a carrier — `ops[].fontId` indexes it and FS-08 §7 rejects a document whose ids do
  not resolve.

Unlike its neighbours' goldens, the ops' coordinates here are **not** segment-relative: §9's origin
is an input, so the ops come back already in the caller's coordinates and there is nothing left for
FS-03 to translate.

## Ground truth — where every number in the golden comes from

Two independent sources, and neither is this pipeline.

**The glyphs and their design units: the font's own binary tables.** Pinned in
`tests/Rendlio.Text.Tests/CarlitoTables.cs`, read out of the vendored `Carlito-Regular.ttf` with a
throwaway table reader rather than captured from a shaped result — an oracle taken from the code
under test proves only that the code agrees with itself.

| cluster | `cmap` gid | `hmtx` advance | at 11 pt (`adv / 2048 × 11`) |
|---|---|---|---|
| `e` + U+0301 | 2007 (`é`) | 1019 | 5.47314453125 |
| `f` | 61 | 625 | 3.35693359375 |
| `i` | 98 | 470 | 2.5244140625 |

Glyph 2007 is the whole cluster-integrity claim: the face's `cmap` maps no U+0301 at all, and it
still draws `e` + U+0301 as one composed glyph. It is the same case FS-06 §6.4's own text uses to
explain why coverage is asked of shaped clusters rather than of characters.

**The metrics: `Carlito-Regular.ttf`'s `hhea`,** `unitsPerEm` 2048, `ascender` 1950, `descender`
−550, `lineGap` 0 — pinned independently in `FontMetricsTests` against all twenty-six vendored faces.

| §9 term | formula | value |
|---|---|---|
| `Ascent × sizePt` | `1950 / 2048 × 11` | 10.4736328125 |
| pitch = `lineHeightPt(11)` | `(1950 + 550 + 0) / 2048 × 11` | 13.427734375 |

**The stack the golden records**, with `stackTop = 7.5` and the axis at `21.25`:

| k | `yBaselinePt` = `stackTop + Ascent × sizePt + k × pitch` | `xPt` = `axis − advance / 2` |
|---|---|---|
| 0 | `7.5 + 10.4736328125 + 0` = **17.9736328125** | `21.25 − 2.736572265625` = **18.513427734375** |
| 1 | `… + 13.427734375` = **31.4013671875** | `21.25 − 1.678466796875` = **19.571533203125** |
| 2 | `… + 26.85546875` = **44.8291015625** | `21.25 − 1.26220703125` = **19.98779296875** |

The golden writes these at the canonical serializer's four decimals — `17.9736`, `31.4014`,
`44.8291` and `18.5134`, `19.5715`, `19.9878`.

**`k × pitch`, not the pitch added `k` times.** §9 writes the multiplication and the code does the
multiplication. Binary64 addition is not associative, so a loop carrying `previous + pitch` forward
drifts the further down the stack it goes — and it agrees for `k = 0` and `k = 1` always, which is
exactly why a two-cluster fixture would never see it. `VerticalStackTests` holds the two apart at ten
steps.

**The three x values are three different numbers,** because the three clusters have three different
advances. That is what makes "centred on the axis" a claim: a stack that had left-aligned every
cluster on the axis would write `21.25` three times.

## Grapheme segmentation, and why it is deterministic

FS-06 §9 says "split the text into grapheme clusters" — Unicode's term, defined by UAX #29, and the
annex's own recommendation is the **extended** grapheme cluster, which is the form that keeps `e` +
U+0301 whole. The engine takes those boundaries from `System.Globalization.StringInfo`, and the two
things that would otherwise be assumptions about it were measured instead:

- **It is not ICU.** Under `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` — globalization-invariant mode,
  where the ICU break iterators are not loaded at all — the segmentation is unchanged, including an
  emoji ZWJ sequence and a regional-indicator pair that only a real UAX #29 implementation gets
  right. Since .NET 5 these boundaries come from tables compiled into the runtime.
- **Windows and Linux agree.** Ten sequences segment identically here and inside
  `mcr.microsoft.com/dotnet/sdk:10.0`, taken with `tools/linux-gate/linux-gate.ps1 -Probe`.

`GraphemeSegmenterTests` is the standing form of both: one row per UAX #29 rule, stated from the
annex rather than captured, so a runtime whose table moved fails there rather than moving this
golden quietly. The engine linux-gate leg runs those rows on Ubuntu against the same expectations.

## Assertions

`tests/Rendlio.Text.Tests/VerticalFixtureTests.cs`:

- the cell stacks to the committed golden, byte for byte;
- every glyph traces to `CarlitoTables` — gid **and** advance, so an advance that matched by
  coincidence could not stand in for the glyph;
- every placement is §9's rule recomputed from `FontMeasurement.ReadMetrics` and the two caller
  inputs, so the golden and the formula are checked against each other rather than only against the
  file;
- the same text **on a line** is two glyphs with one baseline, which is what makes three glyphs on
  three baselines a claim about §9's isolation rather than an observation about a font;
- the committed workbook really states `textRotation="255"` on the format the cell selects, and the
  `xf` above it states no rotation at all;
- the report carries `F-TXT-vertical` `rendered` once and no warning;
- stacking twice is byte-identical;
- the golden is its own canonical form, passes `IrValidator`, and is committed LF-only with no BOM;
- this README states the two caller inputs the golden was built at.

`tests/Rendlio.Text.Tests/VerticalStackTests.cs` carries the rest of §9 — the pitch against §5's
function and against the em and the ascent, cluster isolation against both a ligature pair and a
kerning pair, the per-cell cadence of W5004/W5005, argument refusals, and culture invariance.

## Provenance of the workbook

Hand-authored, generated byte for byte by `TextFixtures` in `tests/Rendlio.Text.Tests/` — the same
generator, and the same six-part package shape, as its eight `TXT/` siblings: content types, package
and workbook relationships, one worksheet, a style table naming the family, and a schema-complete
theme part (`a:ea`/`a:cs` beside `a:latin`, every `a:fmtScheme` style list at `CT_StyleMatrix`'s
minimum of three). It differs from them in one element: the `cellXfs` entry the cell selects carries
`applyAlignment="1"` and an `<alignment textRotation="255"/>` child. `TextFixtureRegeneration` holds
the committed bytes to the generator, so the two cannot describe different workbooks.

`textRotation` is `ST_TextRotation`, whose range is 0–255; 255 is the one value in it that is not an
angle. Adding the attribute moved no other fixture's bytes — a run that states no rotation still
writes the `xf` element its siblings already carry, which matters because each of their `sha256`s is
pinned in `spec/excel-verdicts.json`.

## Excel

**Desktop Excel opens this workbook.** The package shape is its siblings' and nothing in it is meant
to be refused; the one construct that is new — a cell alignment with `textRotation="255"` — is
ordinary spreadsheet content that Excel itself writes for a vertically-stacked cell, and it is inside
the schema's own range. The fixture's subject is what FS-06 §9 does with that cell, which happens in
the engine and not in the file. The row in `spec/excel-verdicts.json` records what the probe
observed.
