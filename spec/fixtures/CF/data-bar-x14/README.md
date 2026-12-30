# CF/data-bar-x14

**Exercises:** FS-04 §5.9's **x14 half** — the `automatic`, `middle` and `none` axis positions over
positive-only, negative-only and zero-spanning data; the negative-fill and border colour ladders;
the `rightToLeft` mirror; and both gradient arms. Plus FS-04 §1's **twin**: an `xm:sqref` spelt in two
pieces, and one that names other cells than its rule.

**Registered under:** `F-CF-data-bar` (FS-04 — "data bars incl. x14 attributes").

**Assertions:** `CfPageTests` holds every op of the page against `expected.ir.json`, in three cultures;
`CfDataBarTests`, `CfCellPaintTests` and `CfTwinMergeTests` hold the rules one at a time.

## The fourteen blocks

Every block is one column, one `conditionalFormatting` block, one classic `cfRule` carrying FS-04
§1's `{B025F937-…}` twin-key ext, and one `x14:cfRule` in the sheet's `{78C0D931-…}` ext. A block's
column number is also its `@priority` and the last two digits of its twin's GUID, so a report entry
reads back to a block without a lookup. All fourteen columns are 24 characters wide and every row is
the 15 pt sheet default, so the only thing that differs between two blocks is their data and their
twin.

| col | data | `@axisPosition` | what it turns on |
|---|---|---|---|
| A | −100 … 100 | `automatic` | data **spanning zero**: the axis at zero's place, the bars from it to either side, gradient, `x14:axisColor` stated (teal) |
| B | 0 … 100 | `automatic` | `barMin ≥ 0`: bars from the leading edge, no axis; lengths as the twin leaves them (see below) |
| C | −100 … 0 | `automatic` | `barMax ≤ 0`: bars from the right edge to the left; and a negative fill that is asked for and not stated — `negativeBarColorSameAsPositive="0"` with no `x14:negativeFillColor` |
| D | −100 … 20 | `middle` | the axis at half the room whatever the data — deliberately **not** symmetric, because `automatic` and `middle` coincide when it is. No `x14:axisColor`, so the axis has the next colour the twin states, or white (§1) |
| E | −100 … −10 | `middle` | negative-only, where `M = max(barMax, −barMin)` is 100 from the *lower* bound against a `barMax` of −10 |
| F | 0 … 100 | `none` | `direction="rightToLeft"`: every x mirrored. Twin states `minLength="0" maxLength="100"` over a classic element that states neither |
| G | −100 … 20 | `automatic` | the mirror applied to an **axis**. Symmetric data would have hidden the mirror entirely |
| H | −100 … 100 | `none` | `border="1"` + `x14:borderColor`, `negativeBarBorderColorSameAsPositive` **omitted** (§1's default 1) → both outlines the stated colour |
| I | −100 … 100 | `none` | the same, with the flag cleared and an `x14:negativeBorderColor` stated → the negative outline is that colour |
| J | −100 … 100 | `none` | the same with **no** `x14:negativeBorderColor` (FS-04 Open 11, resolved: white) |
| K | 10 … 40 | `middle` | positive-only `middle`, and §1's **split `xm:sqref`**: `K2:K3 K4:K5` against a classic `@sqref` of `K2:K5` |
| L | 0 … 100 | as the twin states | a twin whose `xm:sqref` (`L2:L5`) is shorter than its rule's range: the id decides, so the twin is the rule's, over the whole range |
| M | −100 … −10 | `none` | negative-only under `none`: bars from the leading edge in the negative fill, gradient |
| N | −100 … 100 | `none` | `border="1"` with **no** `x14:borderColor`, so the outline is white |

## The lengths

FS-04 §1: the lengths are the classic element's, except where the twin states `0` over a classic `10` or
`100` over a classic `90`.

- **B**'s twin states neither, so its bars run from a tenth to nine tenths.
- **F**'s twin states **0/100** over a classic element that states nothing, which is 10/90, so they are
  taken: `F2`'s bar has no length.

Every other block states `minLength="0" maxLength="100"` on its classic element.

## The twin's `x14:cfvo` children are `min`/`max`, not `autoMin`/`autoMax`

Excel's own writer emits `autoMin`/`autoMax` on an `x14:dataBar`, and those are the one pair of a twin's
thresholds that counts (FS-04 §1). `CF/open-13-x14-cfvo-twin` is about them; this workbook states the
classic pair on both halves.

## Expectation at this milestone

**`expected.ir.json`** is the canonical IR of this workbook's pages, written by `CfPageTests` and compared
with them in three cultures.

Exit **1**. Every rule is applied and every bar is drawn, so nothing is `unsupported`. The rules whose bar
has a gradient record `approximated` against `F-CF-data-bar` with **W2506** (info); the others are
`rendered` with no detail.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.997**. The box round everything on it that is not text —
fills, borders, bars, icons, sparklines: **0.989**. With the text the box is 0.944: the letters are
Carlito's and not Calibri's.

## Rebuilding

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 \
  --filter FullyQualifiedName~FixtureRegeneration
```

The container is **stored, not deflated** — as every generated fixture in this tree now is, through
`ZipBuilder.BuildStored`; `spec/fixtures/README.md` §"A generated fixture is packed **stored**,
never deflated" carries the invariant and the reason. Its sheet part is ~14 KB, well past
the size where .NET 8's and .NET 10's deflate implementations disagree, and this project's test
projects multi-target — so a deflated container could not satisfy
`FixtureRegeneration.The_committed_CF_bytes_are_what_the_generator_produces` under both runtimes at
once, and the SHA-256 `spec/excel-verdicts.json` pins would depend on the packing host.

**Excel verdict: opens** — probed on the committed bytes with
`dotnet run --project tools/fixture-verdicts -- probe --path spec/fixtures/CF/data-bar-x14/input.xlsx`
against desktop Excel 16.0.20326; it opened the workbook without a repair prompt. Nothing here is
meant to be refused: every `cfRule` states a `@type` and a `@priority`, no `@dxfId` is used at all,
every colour is an explicit `@rgb` so the package needs no theme part, and CT_DataBar's own child
sequence (the two cfvos, then `borderColor`, `negativeFillColor`, `negativeBorderColor`, `axisColor`)
is written in order. The one construct a producer would not normally write is
column L's twin, whose `xm:sqref` names a part of its rule's range — Excel loads it and draws the twin's
bar over the whole of it.
