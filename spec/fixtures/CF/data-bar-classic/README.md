# CF/data-bar-classic

**Exercises:** FS-04 §5.9's data-bar geometry on the classic path — the `none` branch, which is what
§1's classic default column makes every twinless bar render through. Classic 10/90 bars, a negative
bar, and the minimum value's own bar, asserted as **bar start and end x within ±0.05 pt** for stated
cell-interior dimensions.

**Registered under:** `F-CF-data-bar` (FS-04 — "data bars incl. x14 attributes").

## The workbook is `CF/data-bar-classic-defaults`' workbook

`input.xlsx` here is **byte-for-byte identical** to
[`../data-bar-classic-defaults/input.xlsx`](../data-bar-classic-defaults/input.xlsx) — same SHA-256
`212f50ddb6c780673b5b3f2f153de96aced73e4a8d89cc29e02b3f47fb33b101`, same 2,330 bytes, produced by the
same `CfFixtures` builder. That is deliberate, and there are two reasons.

**It is the right data.** FS-04's Fixtures table asks this row for "classic 10/90 bars, negatives,
the minimum value's own bar". The probe input already states exactly that: four `conditionalFormatting`
blocks, one classic `dataBar` each, **no `extLst` anywhere in the package** — positive-only over
0…100, spanning zero over −100…100, and the same rule again at 60 pt and 9 pt row heights. A second
workbook would have been a near-copy of it.

**It is the only workbook whose geometry can be checked against Excel's.** These bytes are the ones
[`docs/internal/oracle-probes/FS-04-open-9.md`](../../../../docs/internal/oracle-probes/FS-04-open-9.md)
opened in desktop Excel and exported to PDF, so every bar rectangle Excel drew for this data is
recorded, in points, in that write-up's §3.1. `DataBarClassicFixtureTests` compares this module's
computed start and end against those measurements — which no freshly authored workbook could offer,
because only an operator-run probe against a licensed Excel can observe one
(`spec/fixtures/README.md` §4, `tools/fixture-verdicts/README.md` §2).

The two directories are still two fixtures. This one's assertions are §5.9's geometry and live in
`tests/Rendlio.Layout.Tests/DataBarClassicFixtureTests.cs`; the other's are §1's classic default
column at the parse, and it is the probe's input of record. `CfFixtures.Build` routes both ids to one
builder and `DataBarClassicDefaultsFixtureTests.The_geometry_fixtures_workbook_is_this_probe_inputs_own_bytes`
pins the two committed files equal, so neither can drift.

**Do not edit these bytes.** They are a pinned oracle-probe input; the probe's readings describe them
by hash. See that fixture's README §"Rebuilding".

## What each block pins here

| block | data | what §5.9 it turns on |
|---|---|---|
| `A2:A6` | 0, 25, 50, 75, 100 | `u = 0, ¼, ½, ¾, 1` — the whole 10/90 ramp, and the **minimum value's own bar**: a tenth of `usable`, not zero-width and not inset |
| `B2:B6` | −100, −50, 0, 50, 100 | data **spanning zero**: negative bars in the *positive* `Fill` (`NegativeSameAsPositive` true), and **no axis line** — the `none` branch's answer, where `automatic`'s would be an axis at `p(0)` |
| `C9:C10`, 60 pt rows | 20, 100 | the 0.75 pt band inset against a tall row: the bar's height is the row's, less 1.5 pt |
| `D13:D14`, 9 pt rows | 20, 100 | the same inset against a short one |

All four rules state `<cfvo type="min"/>`/`<cfvo type="max"/>` and omit `@minLength`, `@maxLength`
and `@showValue`, so §1's classic 10/90/1 answer for them; and with no `extLst` anywhere, §1's
classic default column answers for the five x14-only attributes — `Gradient` **true**, `Border`
false, `Direction` context, `AxisPosition` **none**, `NegativeSameAsPositive` **true**. Every bar in
this workbook is therefore **banded** (sixteen strips, W2506, status `approximated`), which is the
classic default and not a property of the fixture.

## Interior dimensions are inputs, not readings

§5.9's geometry is a fraction of the **cell interior's** width and an inset from its height, and
FS-03 owns both. That front's pagination has not landed, so the tests state the interior they assert
against rather than deriving it: **132.6 pt** wide — what the probe's own five widths fit
(`p(u) = 13.224 + 106.08u`, §3.2) — and, for the height, the row heights in the table above taken as
stated. There is no derivation to apply to them yet, and inventing one would be this fixture
guessing at FS-03. The fixture pins geometry *for those stated dimensions*; when FS-03 supplies real
ones, the same expectations follow from the same formula.

## Expectation at this milestone

Exit **1**. Every rule is applied and every bar is drawn, but a gradient bar is a documented
approximation — sixteen equal bands where Excel emits a continuous axial shading (probe §3.3) — so
each of the four rules records one `approximated` occurrence against `F-CF-data-bar` with **W2506**
(info). FS-09 §4 puts a run holding an approximation or a warning at the `warnings` verdict, which
is exit 1. Nothing here is `unsupported`, and no other code is raised.

## No golden IR, and what RE-665 pinned instead

RE-665 assembled FS-04 §7's pipeline — `CfSheetEvaluation`, the interval index, W2509, and
`CfCellPaint`, which turns §5.9's cell-local `CfDataBarGeometry` into IR ops in §7's paint order
(strips, then the outline, then the axis) at a cell rectangle it is handed. It brought no
`expected.ir.json`, because §7 iterates `sheet.RenderedCells` and FS-03's pagination — which decides
that set and therefore every cell rectangle — has not landed.

What is pinned here meanwhile:
`CfSheetEvaluationTests.Two_pipelines_over_one_fixture_emit_and_report_identically` walks this
workbook twice and compares the emission and the report, which is the determinism half of the
golden-IR deliverable taken over the facets; and `CfCellPaintTests` builds this fixture's own bar
plan into ops, asserting §7's three-layer order and that every x is the geometry moved by the
interior's origin exactly once — the `rightToLeft` mirror included, since `CfDataBar.Build` has
already applied it.

## Rebuilding

Same builder, same deterministic packer, and both directories are written by one call:

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 \
  --filter FullyQualifiedName~FixtureRegeneration
```

**Excel verdict: opens** — the same observation as the probe input's, on the same bytes, from the run
recorded in `docs/internal/oracle-probes/FS-04-open-9.md` (Excel 16.0.20326). A file Excel refuses to
open could not have produced §3.1's rectangles.
