# NUM/fill-skip

**Exercises:** FS-02 §17's first two paragraphs — the `*x` fill and the `_x` skip, as segments the
engine emits and layout resolves. §18 row 50 verbatim, then the shapes §17's two paragraphs need a
workbook to show.

**Registered under:** `F-NUM-fill-skip` (FS-02), alongside `NUM/invalid-formats`, which carries the
same feature's rejected and degraded codes.

## Intent

Five cells, one per row from `A1` down. Every value is a number, so the styles part carries one
`numFmt` and one `cellXfs` entry per cell — the shape §7's rendering fixtures take — and what varies
between two cells is the code, except for `A1`/`A2`, which are one code over the two signs.

| cell | value | format code | expected segments | what it reaches |
|---|---|---|---|---|
| `A1` | `1234.567` | `0.00_);(0.00)` | `1234.57` + ⌴(`)`) | **§18 row 50** verbatim — the skip reserving the width of a `)` the cell does not draw |
| `A2` | `-1234.567` | `0.00_);(0.00)` | `(1234.57)` | §6 step 2.2 — the negative arm row 50's skip lines up with, `\|v\|` and no automatic minus |
| `A3` | `1234.567` | `_($* #,##0.00_)` | ⌴(`(`) + `$` + fill(` `) + `1,234.57` + ⌴(`)`) | the accounting shape FS-02's Fixtures table names here: skip, literal, fill and skip in one section |
| `A4` | `1234.567` | `_(* #,##0.00*-_)` | ⌴(`(`) + fill(` `) + `1,234.57` + ⌴(`)`) + **W2108** | §4's `*x` row — "only the first `*` per section is honoured; later ones emit nothing" |
| `A5` | `44927` | `_(m/d/yyyy*-_)` | ⌴(`(`) + `1/1/2023` + fill(`-`) + ⌴(`)`) | §10's own token walk, which emits the same three segment kinds through different code |

Three things the table is arranged to make falsifiable:

- **`A1` and `A2` are a pair.** A skip asserted on its own says only that a segment appeared; the
  point of `_)` in an accounting code is that the positive arm reserves exactly the width the
  negative arm spends on a real `)`. Both cells carry one code, so the difference between them is
  §6's selection and nothing else.
- **`A3` and `A4` are a pair.** They differ by one token — the `*-` `A4` adds — so the W2108 and the
  missing segment are attributable to that token and not to the code around it. `A4`'s surviving fill
  is the **first** one, which is the half of §4's sentence a single-fill case cannot show.
- **`A5` is not a duplicate of `A3`.** §10's renderer walks its own token stream and flushes its own
  runs (`src/Rendlio.NumberFormats/DateRenderer.cs`), so a fill or a skip in a date section reaches
  code that §7's cells never touch. It is also the only cell here whose class is `Date`.

**The column is deliberately wide** — `cols/col/@width="20"`. §17 resolves a fill to
`floor((A − W) / advance(ch))`, so a column only just wide enough for the fixed segments resolves
every fill here to nothing, and a narrower one sends the whole cell to §17 rule 4's hash instead,
which is `NUM/hash-fill`'s subject rather than this one. Nothing asserted at this milestone reads the
width (see *Expectation* below); it is there so the later FS-03/FS-06 tier can observe a fill at all.

## Ground truth

**FS-02 §17 and §4, which are normative, plus §18 row 50, which is Excel-verified** by §18's own
header. `A1` is that row verbatim, including its `⌴())` notation for an `OutSkip` of `)`. The other
four are the clauses §17's Fill and Skip paragraphs and §4's `*x`/`_x` rows state in words, applied
to the smallest code that observes each one; the numeric strings beside them are what §7's numbered
steps compute (`1234.567` at two fraction placeholders is `1234.57`, grouped `1,234.57`) and the date
string is §10.1 rule 4's mapping of serial 44927.

**Nothing here claims what Excel prints.** The engine's answer to §17 is a segment list with the
fill and the skip *unresolved* — that is the whole point of §1's `OutFill`/`OutSkip` — so these five
cases assert the segments and the classes, and no case asserts a resolved character count. Two open
decisions sit next to this fixture and neither is settled by it:

- **OPEN-8** — *"Excel behaviour for 2+ `*` fills in one section"*. `A4` asserts the treatment §4
  **documents** (first fill wins, W2108 for the rest), which is a documented fallback and not a
  measurement. `NUM/invalid-formats`' `*x0*y` cell is the same ruling on a bare code; if the probe
  finds Excel elsewhere, §4 moves and both cells move with it.
- **OPEN-1** — the width of the `?` pad. No cell here carries a `?`, so the fixture is independent of
  it; `NUM/placeholders` owns that.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs` (`FillSkipCells`) — six OPC parts,
one `numFmt` and one `cellXfs` entry per cell, one numeric cell per case, and a `cols` element
declaring column A's width. ZIP entries are written in a fixed order with every entry timestamped
1980-01-01, so the bytes are reproducible; `NumFixtureRegeneration` compares the committed bytes
against what the generator produces, and `spec/excel-verdicts.json` pins them by SHA-256.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

Every one of the four distinct codes here also has a `NumberFormatParser` fuzz seed
(`spec/fuzz-seeds/NumberFormatParser/`), which `Every_format_code_in_the_NUM_fixtures_has_a_seed`
requires: `skip-then-paren-negative.fmt`, `accounting-currency-fill.fmt`,
`two-fills-with-skips.fmt`, `date-with-fill-and-skips.fmt`.

## Excel verdict: opens

**Desktop Excel loads this workbook.** Measured, not assumed —
the unpublished oracle-probe record FS-02-num-fixture-load §10 records the run
(`dotnet run --project tools/fixture-verdicts -- probe --path spec/fixtures/NUM/fill-skip/input.xlsx`,
FS-13 §2.2 settings) against §3's controls. Every code here is one §4 recognises, and the one code
that is *degraded* rather than accepted — `A4`'s second `*` — is a degradation Excel itself tolerates:
§4's table already records `*x0*y` as a code that opens, which is why `NUM/invalid-formats` is a
refusal fixture on eight of its twelve cells and not on that one.

That verdict is a **load** verdict and nothing more. Nothing in the run read a rendered cell, so it
is no evidence about what Excel *prints* for any of these five cells — least of all `A4`, which is
OPEN-8's shape.

## Expectation at this milestone

All five cases are **render tier**: each asserts the exact segment list, the value class, the colour
override and hash eligibility, plus the exact multiset of W21xx codes — empty for four of them and
`[W2108]` for `A4`. They run through `ExpectedStringsFixtureTests`, the shared driver for every
`spec/fixtures/NUM/*/expected-strings.json`, and through
`NumberFormatCultureInvarianceTests.Every_fixture_case_produces_the_same_result_under_a_hostile_ambient_culture`,
which re-runs the same theory data under a comma-decimal host and under tr-TR.

**The resolved tier is deferred, and this is where it will land.** §17 turns these segments into
glyphs with two numbers the engine may not have — the cell's content width `A` and the cell font's
advances — so the resolution itself is asserted over a *stub* advance function in
`tests/Rendlio.NumberFormats.Tests/SegmentFillResolverTests.cs`
(`SegmentFillResolver.Resolve`/`HashFill`, FS-02 §17), and the real-font tier belongs to FS-03/FS-06.
`A3`'s row of that suite is the same five segments this fixture asserts, resolved at a 5 pt-per-glyph
stub. When FS-03 wires the engine and FS-06's metrics exist, the workbook's own `cols` width is what
lets a golden IR or a rendered-page assertion read a fill count off this file. That is a cross-front
note and **not** a dependency edge: nothing here waits on it, and the segments asserted today do not
change when it lands.
