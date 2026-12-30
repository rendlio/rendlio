# CF/above-average

## Intent

FS-04 §5.6 — `aboveAverage` — across all four attribute variants, `@stdDev` 1–3 on **both** sides of
the mean, the `@equalAverage` the standard-deviation branch ignores, and the two domains §4 leaves a
mean or a sample standard deviation undefined for.

Three blocks, fourteen rules, none carrying `stopIfTrue`, so every cell runs the whole list and the
set of priorities that matched it is the answer to all fourteen questions at once:

| block | `@sqref` | rules |
|---|---|---|
| 1 | `A1:A21` | priorities 1–11 |
| 2 | `C1:C3` | priorities 12–13 |
| 3 | `D1:D2` | priority 14 |

Column A holds seventeen numbers, written as **the mean first, then symmetric pairs**:

| cell | value | | cell | value | | cell | value |
|---|---|---|---|---|---|---|---|
| `A1` | `10` | | `A7` | `11` | | `A13` | `13` |
| `A2` | `9` | | `A8` | `9` | | `A14` | `5` |
| `A3` | `11` | | `A9` | `11` | | `A15` | `15` |
| `A4` | `9` | | `A10` | `7` | | `A16` | `1` |
| `A5` | `11` | | `A11` | `13` | | `A17` | `19` |
| `A6` | `9` | | `A12` | `7` | | | |

They sum to 170 over `n = 17`, so §4's `m` is **10**; `Σ(v−m)² = 256` over `n−1 = 16`, so the sample
`stddev(V)` is **4**. Both are exact, and the exactness is the fixture's own design — see below.

| priority | attributes | comparison | matches |
|---|---|---|---|
| 1 | *(none)* | `v > 10` | `A3 A5 A7 A9 A11 A13 A15 A17` |
| 2 | `equalAverage="1"` | `v ≥ 10` | the same **plus `A1`** |
| 3 | `aboveAverage="0"` | `v < 10` | `A2 A4 A6 A8 A10 A12 A14 A16` |
| 4 | `aboveAverage="0" equalAverage="1"` | `v ≤ 10` | the same **plus `A1`** |
| 5 | `stdDev="1"` | `v > 14` | `A15 A17` |
| 6 | `stdDev="2"` | `v > 18` | `A17` |
| 7 | `stdDev="3"` | `v > 22` | none |
| 8 | `aboveAverage="0" stdDev="1"` | `v < 6` | `A14 A16` |
| 9 | `aboveAverage="0" stdDev="2"` | `v < 2` | `A16` |
| 10 | `aboveAverage="0" stdDev="3"` | `v < −2` | none |
| 11 | `stdDev="1" equalAverage="1"` | `v > 14` | `A15 A17` — identical to priority 5 |
| 12 | `stdDev="1"` over `C1:C3` | — | none: `n = 1`, so the deviation is undefined |
| 13 | `equalAverage="1"` over `C1:C3` | `v ≥ 42` | `C1` |
| 14 | `equalAverage="1"` over `D1:D2` | — | none: `n = 0`, so the mean is undefined |

**The pairing is load-bearing, not presentation.** §4 computes the mean with a Welford pass in model
order, and a pass that returns to the mean after every symmetric pair lands on `10.0` *exactly*. The
ascending spelling of the same seventeen values gives `10.000000000000002`. That matters because `A1`
holds the mean itself and `@equalAverage` is the difference between `v > m` and `v ≥ m` **at that
cell and nowhere else**: a mean a fraction above 10 would make both readings exclude `A1`, the four
variants would collapse to two answers, and the attribute would be untestable in this file.

**Priority 1 states neither attribute.** FS-04 §1 gives `@aboveAverage` a default of 1 and
`@equalAverage` a default of 0, so the strict above-the-mean reading is those defaults arriving
rather than the file stating them.

**The `@stdDev` rules nest, on both sides.** With `m = 10` and `stddev = 4` the thresholds are 14, 18
and 22 above and 6, 2 and −2 below: two cells, then one of those two, then none. Three rules
differing in one digit that answer three different ways is what pins the multiplication rather than
the mere presence of the attribute — and the third threshold lying past every value in the column is
the sign the subtraction is real, because a rule that added where it should subtract would match the
whole lower half.

**Priority 11 is §5.6's "`@equalAverage` is ignored".** It states both attributes and must answer
exactly as priority 5 does. Its unit-level twin sweeps the comparison *at* each threshold — `14`,
`18`, `6`, `2` — which is where a widened comparison would show and where no cell of this column
sits.

**Columns C and D are the two undefined domains.** `C1:C3` holds one number, so the sample standard
deviation is undefined and §4's "rule matches nothing" is what priority 12 answers — beside priority
13 over the *same* range, which matches `C1`. That control is what separates "the deviation is
undefined" from "the range was never evaluated"; without it the first reading is also what a wiring
mistake looks like. `D1:D2` holds a text and an error and no number at all, so the mean is undefined
too and priority 14 is vacuous.

**Rows 18–21 and `B1` are the controls, and both would move every answer.** `A18` is the text `100`,
which would take the mean from 10 to 15 if a matcher coerced it; `B1` holds `1000` and is outside
every rule, and a domain read as "the sheet" makes the mean 65, which puts every cell of column A
below it. `A19` is `TRUE`, `A20` is `#DIV/0!`, and `A21` carries no cell — FS-01 §4.1 makes that
Blank, and the `@sqref` reaches it.

## Ground truth

FS-04 §5.6 and §4's definitions of `mean(V)` and the sample `stddev(V)`, including its "undefined for
n<2 → rule matches nothing". OPEN-27 is cited for the one reading in §5.6 that is not measured —
that its `(1–3)` describes the attribute rather than guarding the branch — and this fixture does not
exercise it, because Excel's dialog cannot author such a rule and the row's discovery task owns the
probe. Targeted assertions in `tests/Rendlio.Layout.Tests/AboveAverageFixtureTests.cs`; what a matched rule
puts on a page is `CfPageTests`' subject, over other fixtures. The boundary sweeps are in
`tests/Rendlio.Layout.Tests/CfAboveAverageTests.cs`.

## Provenance

Hand-authored bytes, generated by `tests/Rendlio.Ooxml.Tests/CfFixtures.cs`
(`CfFixtures.AboveAverage`). No theme part, for the reason `spec/fixtures/README.md` §3 gives.

## Excel verdict: opens

Observed, not assumed: the unpublished oracle-probe record FS-04-cf-evaluation-fixture-load §8 records
the run at **Excel 16.0.20326** with FS-13 §2.2's settings, driven by
`fixture-verdicts -- probe --path` over these committed bytes. Nothing in this workbook is meant to
be refused: the `aboveAverage` attribute family is new to the CF fixture tree and loads, and the one
`#DIV/0!` is from the seven cached `t="e"` literals §4 of that record measured as loadable.

That run answers only whether Excel *loads* these bytes. FS-04 has had **no** oracle run on §5.6 at
all, and this file is not one — fourteen overlapping rules share one `dxf`, so a highlight would name
no single rule.

## Expectation at this milestone

- The matched sets are the rule table above, cell for cell.
- `A1` is matched by priorities 2 and 4 and by no other rule.
- `A18`, `A19`, `A20`, `A21`, `B1`, `C2`, `C3`, `D1` and `D2` match nothing.
- All fourteen rules are reported `F-CF-above-avg` `rendered`, once per rule — a domain §4 leaves
  undefined is a rule that ran and matched nothing, not a rule that was declined.
- Evaluating the sheet raises no warning — §5.6 owns no warning code — and the run lands at FS-09
  §4's success verdict, exit 0. That is the control for `CF/top10-variants`, which declines its one
  rank-less rule and reaches exit 2.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.995**. The box round everything on it that is not text —
fills, borders, bars, icons, sparklines: **0.989**. With the text the box is 0.955: the letters are
Carlito's and not Calibri's.

## Rebuilding

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration
```

Then re-probe the ledger row — changing the bytes fails `fixture-verdicts check` with `XLV032` until
a human confirms the verdict still holds.
