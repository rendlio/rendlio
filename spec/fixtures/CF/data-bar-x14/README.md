# CF/data-bar-x14

**Exercises:** FS-04 §5.9's **x14 half** — the `automatic`, `middle` and `none` axis positions over
positive-only, negative-only and zero-spanning data; the negative-fill and border colour ladders;
the `rightToLeft` mirror; and both gradient arms. Plus FS-04 §1's **twin key** at golden level: an
`xm:sqref` spelt in two pieces merging against a block's single range, and a twin that matches no
rule.

**Registered under:** `F-CF-data-bar` (FS-04 — "data bars incl. x14 attributes").

**Assertions:** `tests/Rendlio.Layout.Tests/DataBarX14FixtureTests.cs`. Bar start and end within
**±0.05 pt** of §5.9's formula for a stated cell interior, the axis x and colour, the outline colour,
the sixteen strip colours, and the two twin-merge outcomes.

## The fourteen blocks

Every block is one column, one `conditionalFormatting` block, one classic `cfRule` carrying FS-04
§1's `{B025F937-…}` twin-key ext, and one `x14:cfRule` in the sheet's `{78C0D931-…}` ext. A block's
column number is also its `@priority` and the last two digits of its twin's GUID, so a report entry
reads back to a block without a lookup. All fourteen columns are 24 characters wide and every row is
the 15 pt sheet default, so the only thing that differs between two blocks is their data and their
twin.

| col | data | `@axisPosition` | what it turns on |
|---|---|---|---|
| A | −100 … 100 | `automatic` | data **spanning zero**: axis Line at `p(0)`, bar `[min(p(0),p(v)), max(p(0),p(v))]`, gradient, `x14:axisColor` stated (teal) |
| B | 0 … 100 | `automatic` | `barMin ≥ 0`: bar `[p(barMin), p(v)]`, the **minimum's bar zero-width** and inset — and the **length tripwire** (see below) |
| C | −100 … 0 | `automatic` | `barMax ≤ 0`: bar `[p(v), p(barMax)]`, the *maximum's* bar zero-width; and §5.9's **third** negative-fill rung — `negativeBarColorSameAsPositive="0"` with no `x14:negativeFillColor`, so the bars are sRGB(255,0,0) |
| D | −100 … 20 | `middle` | `axisX = 0.5 × usable` whatever the data — deliberately **not** symmetric, because `automatic` and `middle` coincide when it is. No `x14:axisColor`, so the axis is §5.9's black |
| E | −100 … −10 | `middle` | negative-only, where `M = max(barMax, −barMin)` is 100 from the *lower* bound against a `barMax` of −10 |
| F | 0 … 100 | `none` | `direction="rightToLeft"`: every x mirrored. Twin states `minLength="0" maxLength="100"` over a classic element that states neither — the **override** half of the tripwire |
| G | −100 … 20 | `automatic` | the mirror applied to an **axis**: `p(0)` is 110.5 of 132.6, so the mirrored axis is 22.1. Symmetric data would have hidden the mirror entirely |
| H | −100 … 100 | `none` | `border="1"` + `x14:borderColor`, `negativeBarBorderColorSameAsPositive` **omitted** (§1's default 1) → both outlines the stated colour |
| I | −100 … 100 | `none` | the same, with the flag cleared and an `x14:negativeBorderColor` stated → the negative outline is that colour |
| J | −100 … 100 | `none` | the same with **no** `x14:negativeBorderColor` — FS-04 **Open 11**'s shape, taking that row's documented fallback: the negative bar's own fill |
| K | 10 … 40 | `middle` | positive-only `middle`, and §1's **split `xm:sqref`**: `K2:K3 K4:K5` against a classic `@sqref` of `K2:K5` |
| L | 0 … 100 | *(none — unmerged)* | the **unmatchable twin**: its `@id` matches, its `xm:sqref` (`L2:L5`) does not → W2514, and the classic attributes render |
| M | −100 … −10 | `none` | negative-only under `none`: bars from the leading edge in the negative fill, gradient |
| N | −100 … 100 | `none` | `border="1"` with **no** `x14:borderColor` — the Border bullet's other null, so each bar is outlined in whichever fill it uses |

## The two length tripwires

FS-04 §1: "the x14 attributes it **states** override the classic ones (including
minLength/maxLength); an attribute the x14 element omits overrides nothing" — so x14's own defaults
of 0 and 100 are **never materialised into a merged spec**. Columns B and F are the two halves of
that sentence, and neither classic element states a length:

- **B**'s twin states neither, so the merged spec must stay on §1's classic **10/90**. If x14's
  defaults leaked in, B2's bar would be `[0, 0]` instead of `[13.26, 13.26]`.
- **F**'s twin states **0/100**, so the merged spec must take them. If the override were dropped,
  F2's bar would be `[119.34, 132.6]` instead of the zero-width `[132.6, 132.6]`.

Every other block states `minLength="0" maxLength="100"` on its classic element, which makes a
measured x directly a proportion of `usable` and puts the two readings out of play.

## The twin's `x14:cfvo` children are `min`/`max`, not `autoMin`/`autoMax`

Excel's own writer emits `autoMin`/`autoMax` on an `x14:dataBar`. FS-04 **Open 13** leaves it
unstated whether a twin's cfvos override the classic pair, and the documented fallback — implemented
in `CfTwinMerge.Override` — is that they do not. A twin stating `autoMin`/`autoMax` over data whose
minimum is above zero (column K) would therefore make Rendlio Sheets and Excel resolve different
bounds, for a reason this fixture is not about. Stating the same pair on both halves keeps the open
decision invisible here; when Open 13 is settled, a fixture that turns on it can state the
divergence deliberately.

## Interior dimensions are inputs, not readings

§5.9's geometry is a fraction of the **cell interior's** width and an inset from its height, and
FS-03 owns both. That front's pagination has not landed, so the tests state the interior they assert
against rather than deriving it: **132.6 pt** wide — the same `usable` `CF/data-bar-classic`'s
assertions use, and the width the FS-04 Open 9 probe's own five bar widths fit — and 15 pt tall, the
sheet default this workbook leaves in place. The fixture pins geometry *for those stated
dimensions*; when FS-03 supplies real ones the same expectations follow from the same formula.

## Expectation at this milestone

Exit **1**. Every rule is applied and every bar is drawn, so nothing is `unsupported`. Five of the
fourteen rules are banded — A, D, F and M state `gradient="1"`, and L renders on §1's classic
`Gradient` default because its twin was refused — so each records one `approximated` occurrence
against `F-CF-data-bar` with **W2506** (info). The other nine state `gradient="0"` and are
`rendered` with no detail, which is a status no other committed workbook reaches. Column L's twin
adds one **W2514** (warn). FS-09 §4 puts a run holding an approximation or a warning at the
`warnings` verdict, which is exit 1.

## No golden IR, and what RE-665 pinned instead

RE-665 assembled FS-04 §7's pipeline — `CfSheetEvaluation`, the interval index, W2509, and
`CfCellPaint`, which turns §5.9's cell-local `CfDataBarGeometry` into IR ops in §7's paint order
(strips, then the outline, then the axis) at a cell rectangle it is handed. It brought no
`expected.ir.json`, because §7 iterates `sheet.RenderedCells` and FS-03's pagination — which decides
that set and therefore every cell rectangle — has not landed.

What is pinned here meanwhile:
`CfSheetEvaluationTests.Two_pipelines_over_one_fixture_emit_and_report_identically` walks this
workbook twice and compares the emission and the report, which is the determinism half of the
golden-IR deliverable taken over the facets. The three-op shape this file's blocks are the only source
of — a bar that draws an outline *and* an axis, which only `middle` and `automatic`'s zero-spanning
arm do — is what `CfCellPaintTests` asserts §7's sub-order against, beside a `none`-branch control
whose op count is the strip count exactly, so "the last two ops were the outline and the axis" is
about those two members and not about a fixed tail.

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
is written in order. The one construct a producer would not normally write is column L's twin, whose
`xm:sqref` names a subrange of its classic block's — Excel loads it and simply does not apply it,
which is what makes it a usable statement of §1's unmatchable-twin case.
