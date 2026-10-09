# NUM/grouping-scaling

**Exercises:** FS-02 §7 step 2 (trailing-comma ÷1000 scaling) and step 7 (thousands grouping at the
culture's `GroupSizes`), including the one code that does both and the culture whose group sizes are
not `[3]`.

**Registered under:** `F-NUM-grouping`, `F-NUM-scaling` (FS-02).

## Intent

Six cells, one format code and one value per cell from `A1` down, and seven cases — `A4` is asserted
twice, under two cultures.

| cell | value | format code | culture | expected | why it is here |
|---|---|---|---|---|---|
| `A1` | `1234567` | `#,##0,` | en-US | `1,235` | §18 **row 15** — one trailing comma scales, the leading one groups |
| `A2` | `12345678` | `0.0,,` | en-US | `12.3` | §18 **row 16** — two commas after a *fraction* placeholder, ÷10⁶ |
| `A3` | `1234567890123` | `#,##0,,` | en-US | `1,234,568` | §4's own example: grouping **and** ÷10⁶ in one code |
| `A4` | `12345678` | `#,##0` | en-US | `12,345,678` | step 7 counts over the **full** digit run, surplus included |
| `A4` | `12345678` | `#,##0` | **hi-IN** | `1,23,45,678` | the same cell under `[3,2]` — see below |
| `A5` | `5` | `#,##0` | en-US | `5` | grouping on, digit run shorter than one group: no separator |
| `A6` | `5` | `0,000` | en-US | `0,005` | a forced `0` pad **is** an emitted integer digit |

`A1` and `A3` are the pair that makes §4's `,` row checkable: the same `#,##0` prefix scales by 10³
with one trailing comma and by 10⁶ with two, and the grouping separator survives both. `A2` is the
row that decided how the scaling run is measured at all — see Ground truth.

`A4` is asserted **twice from one cell**, so the only thing that differs between the two
expectations is the culture's `GroupSizes`: en-US's `[3]` against hi-IN's `[3,2]`, both read out of
FS-02 §15.4's committed snapshot (`src/Rendlio.NumberFormats/CultureData.g.cs`). Same code, same
value, same bytes — a difference in the output can only be the culture row. The engine culture is a
conversion-level input (`--culture`, FS-10), not a cell property, which is why one workbook cell
carries both cases.

`A4` also carries the group-over-surplus assertion: `#,##0` has four integer placeholders and the
value has eight digits, so five of them are emitted as one surplus run at the leftmost `#`. The
separators must still fall at 3 and 6 digits from the right *through* that run — an implementation
that grouped only the digits it assigned one-per-placeholder would render `12345,678`.

## Ground truth

**FS-02 §18 rows 15 and 16, which are normative and Excel-verified, plus §4's `,` row and §7 step 7,
which state the rest in full.** No oracle reading is involved for any cell.

Two notes on what these cells do and do not settle:

- **`A2` is why the scaling run is measured from the last digit placeholder of *either* zone.** §4's
  `,` row says "immediately after the last **integer** digit placeholder", but row 16 is normative
  and Excel-verified, and `12345678` under `0.0,,` is `12.3` only if commas after a *fraction*
  placeholder scale too. FS-02 **OPEN-14** carries that disagreement and the two spellings the two
  readings differ over (`#,##0, "K"` and `0,.0`); neither is in this fixture, because neither has a
  documented answer to assert. `A1`, `A2` and `A3` are the three spellings both readings agree on.
- **`A4`'s hi-IN row is the FS's rule, not a measurement of Excel's lakh grouping.** §7 step 7 says
  the separators go at the positions `GroupSizes` marks counted from the right, §1 says the last
  entry repeats, and the snapshot says hi-IN is `[3,2]`; `1,23,45,678` is what those three sentences
  produce. Whether Excel's *print* output groups a `#,##0` code that way under an Indian locale is
  **OPEN-10**, whose probe is a fixture of its own. If OPEN-10 measures something else, the change
  is to §7 or to §15 and this row moves with it.
- **`A6` is a reading of step 7's own words, not an inference about Excel.** The separators go
  "between emitted integer digits … over the full digit run": the three zeros `0,000` forces onto
  `5` are emitted and they are integer digits, so they are in the run. A `?` pad is a space and is
  not, which is what keeps a separator out of the blank run of `??,??0`; that shape is asserted as a
  unit test rather than a cell, because it adds no code Excel has to load.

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

All seven cases run **render tier** through `ExpectedStringsFixtureTests`: each asserts the exact
segment list, and the row-15 case also asserts the value class, the colour override and the hash
eligibility every Number rendering carries (§2, §17). All seven assert an empty warning multiset —
§7 owns no W21xx row, because a faithful rendering emits no diagnostic at all (§1).
