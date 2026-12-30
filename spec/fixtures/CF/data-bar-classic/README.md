# CF/data-bar-classic

**Exercises:** FS-04 §5.9's data-bar geometry on the classic path — the `none` branch, which is what
§1's classic default column makes every twinless bar render through. Classic 10/90 bars, a negative
bar, and the minimum value's own bar, asserted on the page.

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
the unpublished oracle-probe record FS-04-open-9
opened in desktop Excel and exported to PDF, so every bar rectangle Excel drew for this data is
recorded, in points. `DataBarExportTests` compares this module's bars with them — which no freshly
authored workbook could offer, because only a run of a licensed Excel can observe one
(`spec/fixtures/README.md` §4, `tools/fixture-verdicts/README.md` §2).

The two directories are still two fixtures. This one's assertions are §5.9's geometry and live in
`tests/Rendlio.Layout.Tests/DataBarExportTests.cs` and `CfPageTests.cs`; the other's are §1's classic default
column at the parse, and it is the probe's input of record. `CfFixtures.Build` routes both ids to one
builder and `DataBarClassicDefaultsFixtureTests.The_geometry_fixtures_workbook_is_this_probe_inputs_own_bytes`
pins the two committed files equal, so neither can drift.

**Do not edit these bytes.** They are a pinned oracle-probe input; the probe's readings describe them
by hash. See that fixture's README §"Rebuilding".

## What each block pins here

| block | data | what §5.9 it turns on |
|---|---|---|
| `A2:A6` | 0, 25, 50, 75, 100 | `u = 0, ¼, ½, ¾, 1` — the whole 10/90 ramp, and the **minimum value's own bar**: a tenth of the room, not zero-width |
| `B2:B6` | −100, −50, 0, 50, 100 | data **spanning zero**: negative bars in the *positive* `Fill` (`NegativeSameAsPositive` true), and **no axis line** — the `none` branch's answer, where `automatic`'s would have an axis |
| `C9:C10`, 60 pt rows | 20, 100 | the bar's height against a tall row: the row's, less 1.44 pt above and 2.4 below |
| `D13:D14`, 9 pt rows | 20, 100 | the same against a short one |

All four rules state `<cfvo type="min"/>`/`<cfvo type="max"/>` and omit `@minLength`, `@maxLength`
and `@showValue`, so §1's classic 10/90/1 answer for them; and with no `extLst` anywhere, §1's
classic default column answers for the five x14-only attributes — `Gradient` **true**, `Border`
false, `Direction` context, `AxisPosition` **none**, `NegativeSameAsPositive` **true**. Every bar in
Every bar in
this workbook has therefore a gradient (W2506, status `approximated`), which is the classic default and
not a property of the fixture.

## Expectation at this milestone

**`expected.ir.json`** is the canonical IR of this workbook's pages, written by `CfPageTests` and compared
with them in three cultures.

Exit **1**. Every rule is applied and every bar is drawn, and each of the four rules records one
`approximated` occurrence against `F-CF-data-bar` with **W2506** (info): a gradient is up to 64 strips of
one colour each where Excel's page has a continuous one. Nothing here is `unsupported`.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.996**. The box round everything on it that is not text —
fills, borders, bars, icons, sparklines: **0.992**.

## Rebuilding

Same builder, same deterministic packer, and both directories are written by one call:

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 \
  --filter FullyQualifiedName~FixtureRegeneration
```

**Excel verdict: opens** — the same observation as the probe input's, on the same bytes, from the run
recorded in the unpublished oracle-probe record FS-04-open-9 (Excel 16.0.20326). A file Excel refuses to
open could not have produced §3.1's rectangles.
