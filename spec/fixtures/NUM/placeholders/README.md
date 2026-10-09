# NUM/placeholders

**Exercises:** FS-02 §7 steps 5, 6, 8 and 9 — half-away-from-zero rounding with natural carry,
right-to-left integer assignment with the surplus run at the leftmost placeholder, the three pad
behaviours of `0`, `#` and `?`, and where the minus sign lands.

**Registered under:** `F-NUM-placeholders` (FS-02).

## Intent

Thirteen cells, one format code and one value per cell from `A1` down. The first five are FS-02
§18's own rows; the rest are shapes §7's numbered steps state and no §18 row reaches.

| cell | value | format code | expected | why it is here |
|---|---|---|---|---|
| `A1` | `2.5` | `0` | `3` | §18 **row 7** — step 5 rounds half **away from zero**, not to even |
| `A2` | `-2.5` | `0` | `-3` | §18 **row 8** — the same rounding on the other side of zero |
| `A3` | `1234.567` | `#,##0.00` | `1,234.57` | §18 **row 9** — rounding, grouping and two forced fraction digits together |
| `A4` | `12345` | `00000000` | `00012345` | §18 **row 24** — three `0` placeholders with no digit pad zeros |
| `A5` | `-5` | `"x"0.0` | `x-5.0` | §18 **row 47** — step 8's minus goes *after* the leading literal |
| `A6` | `0.5` | `#.##` | `.5` | step 6's own example: integer part zero and no forced digit emits nothing |
| `A7` | `9.96` | `0.0` | `10.0` | step 5's own example: the carry propagates into the integer digits |
| `A8` | `1.5` | `??.??` | `·1.5·` | step 6 and step 9's `?` pads, one on each side of the value |
| `A9` | `12345` | `0"\|"0` | `1234\|5` | step 6's two halves at once — see below |
| `A10` | `-5` | `000.00` | `-005.00` | a forced `0` pad **is** an integer digit, so the minus precedes the first of them |
| `A11` | `-5` | `??0.0` | `··-5.0` | **OPEN-16** — where the minus goes when `?` pads sit left of the first digit |
| `A12` | `1234.5` | `.00` | `1234.50` | **OPEN-18** — a section with no integer digit placeholder at all |
| `A13` | `-0.04` | `0.0` | `0.0` | **OPEN-17** — a value whose rounding takes its sign with it |

`·` marks a required space, as §18's own notation does.

`A9` is the discriminating case for step 6, and the literal is what makes it one. `12345` under
`0"|"0` must put the rightmost digit at the rightmost placeholder and **all four** remaining
high-order digits at the leftmost, as one run — `1234|5`. A left-to-right assignment renders `1|2`
and a surplus run appended after the last placeholder renders `1|2345`, so the three
implementations are told apart by one cell.

`A1`/`A2` and `A7`/`A13` share a format code with a sibling and differ only in the value, which is
why `xl/styles.xml` carries one `numFmt` per **distinct** code with two `cellXfs` entries pointing
at it — the shape a real workbook has.

## Ground truth

**FS-02 §18 rows 7, 8, 9, 24 and 47, which are normative and Excel-verified, plus §7's own worked
examples for `A6` and `A7`.** No oracle reading is involved: every row above is either one of §18's
(the FS states the exact string) or a sentence §7 states in full — step 6's "`0.5` → `.5`", step 5's
"`9.96` under `0.0` → `10.0`", step 6's three pad characters, step 8's placement after leading
literals.

Three cells record a **documented fallback** rather than a measured behaviour, each because §7's
text has two readings and the FS did not pin which. Each is a new FS-02 Open-decisions row carrying
a probe task, and each ships the reading named below. If a probe finds otherwise, the FS row moves
and this cell moves with it:

- **`A11` — OPEN-16.** Step 8's main clause says the minus goes "immediately before the first
  character of the numeric core"; its own parenthetical says "first integer digit, or the decimal
  point when no integer digit". A `?` pad is neither, and the two readings only diverge there. The
  parenthetical ships, so the pads stay left of the sign: `··-5.0`. Every `0` and `#` spelling —
  row 47 and `A10` included — renders identically under both readings.
- **`A12` — OPEN-18.** Step 6 emits the surplus digits "at the leftmost integer placeholder" and
  `.00` has none. Dropping them would render `1234.5` as `.50`, a fidelity loss with no W21xx code
  to report it, which FS-00 §3's no-silent-approximation rule forbids — so they are emitted where
  the numeric core begins, immediately before the decimal point.
- **`A13` — OPEN-17.** Step 8 asks whether "the value being rendered" is negative. Steps 6, 7 and 9
  all render the value step 5 rounded, so the sign is that value's and `-0.04` under `0.0` is
  `0.0`; the other reading, the cell value's sign, would print `-0.0`.

`A8`'s pads are asserted as spaces at exact positions. Their **width** — plain space versus
digit-width space in Excel's print output — is **OPEN-1** and is not asserted here at all: this
fixture is about the segment text, and the pad's advance is a layout measurement the probe battery
owns.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs` — six OPC parts, one `numFmt` per
distinct code, one `cellXfs` entry and one cell per row. Each cell carries **its own** value, written
round-trip (`"R"`) in the invariant culture, which is the grammar FS-01 §4.3 parses `c/v` with; so
the double a case names and the double the workbook holds are the same bits, and
`ExpectedStringsFixtureTests` cross-checks both the code and the value per cell. ZIP entries are
written in a fixed order with every entry timestamped 1980-01-01, so the bytes are reproducible;
`NumFixtureRegeneration` compares the committed bytes against what the generator produces, and
`spec/excel-verdicts.json` pins them by SHA-256.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: opens

Every code here is one Excel accepts, which is what distinguishes this fixture from
`NUM/invalid-formats`. The verdict is measured, not assumed: `spec/excel-verdicts.json` records it
from a `tools/fixture-verdicts probe` run against local desktop Excel, and the row names the build
that observed it.

What the probe does **not** establish is the rendered strings. It answers one question — does the
file load — and this fixture's expectations come from FS-02's text as set out above. Reading the
displayed strings back out of Excel is the later oracle tier (FS-13), and when it arrives the five
§18 rows here are the ones it can check against a published expectation.

## Expectation at this milestone

All thirteen cases run **render tier** through `ExpectedStringsFixtureTests`, the shared driver for
every `spec/fixtures/NUM/*/expected-strings.json`: each asserts the exact segment list, and `A1`
also asserts the value class, the colour override and the hash eligibility that every Number
rendering carries (§2, §17). All thirteen assert an empty warning multiset — §7 owns no W21xx row,
because a faithful rendering emits no diagnostic at all (§1).
