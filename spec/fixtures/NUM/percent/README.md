# NUM/percent

**Exercises:** FS-02 §7 step 3 and §4's `%` row — each `%` multiplies the value by 100 **and** emits
its literal at its own position, and a quoted `"%"` does neither.

**Registered under:** `F-NUM-percent` (FS-02).

## Intent

Five cells, one format code and one value per cell from `A1` down.

| cell | value | format code | expected | why it is here |
|---|---|---|---|---|
| `A1` | `0.5` | `0%` | `50%` | §18 **row 13** — ×100 and the literal |
| `A2` | `0.123` | `0.0%` | `12.3%` | §18 **row 14** — ×100 then step 5's rounding, in that order |
| `A3` | `0.005` | `0%%` | `50%%` | §4's "each occurrence": two `%` are ×10⁴ and two literals |
| `A4` | `0.123` | `0.0"%"` | `0.1%` | a quoted `%` is a literal only — the contrast with `A2` |
| `A5` | `0.123` | `%0.0` | `%12.3` | the literal's position and the scaling are independent |

`A4` deliberately carries **row 14's own value**, so the no-scaling half of §4's `%` row is a
contrast rather than a claim: `0.123` renders `12.3%` through `0.0%` and `0.1%` through `0.0"%"`,
and the only difference between the two codes is the pair of quotes. An engine that scaled on a
quoted `%` would print `12.3%` twice; one that scaled on neither would print `0.1%` twice.

`A5` puts the `%` left of the digits. Step 3 scales by 100 wherever the token sits and step 10 emits
the literal where it sits, so the two rules cannot be collapsed into "append a percent sign".

## Ground truth

**FS-02 §18 rows 13 and 14, which are normative and Excel-verified, plus §4's `%` row, which states
the rest in full** — "Each occurrence multiplies the value by 100 and emits the literal `%` at its
position (quoted `"%"` does not scale)". `A3`, `A4` and `A5` are that one sentence split into its
three claims. No oracle reading is involved and none would help: each is a statement FS-02 makes
about the engine, checkable against the FS text alone.

`A3`'s `0%%` is a legal code, not one of FS-02 **OPEN-15**'s degenerate repetitions. OPEN-15 covers
constructs the §5 compiled model has exactly one slot for — a second colour modifier, a second
exponent marker, a second fraction separator. `PercentCount` is a count, and §4 says "each
occurrence", so a second `%` is a spelling the grammar and the model both read.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs` — six OPC parts, one `numFmt` per
distinct code, one `cellXfs` entry and one cell per row, each carrying its own value written
round-trip (`"R"`) in the invariant culture. `ExpectedStringsFixtureTests` cross-checks both the code
and the value per cell against the generator. ZIP entries are written in a fixed order with every
entry timestamped 1980-01-01, so the bytes are reproducible; `NumFixtureRegeneration` compares the
committed bytes against what the generator produces, and `spec/excel-verdicts.json` pins them by
SHA-256.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: opens

Every code here is one Excel accepts. The verdict is measured, not assumed:
`spec/excel-verdicts.json` records it from a `tools/fixture-verdicts probe` run against local
desktop Excel, and the row names the build that observed it. The probe answers only "does the file
load"; the expected strings come from FS-02's text as set out above.

## Expectation at this milestone

All five cases run **render tier** through `ExpectedStringsFixtureTests`: each asserts the exact
segment list, and the row-13 case also asserts the value class, the colour override and the hash
eligibility every Number rendering carries (§2, §17). All five assert an empty warning multiset —
§7 owns no W21xx row, because a faithful rendering emits no diagnostic at all (§1).
