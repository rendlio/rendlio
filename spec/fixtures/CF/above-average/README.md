# CF/above-average

## Intent

FS-04 §5.6 — `aboveAverage` — across all four attribute variants, `@stdDev` 1–3 on **both** sides of
the mean, the `@equalAverage` the standard-deviation branch ignores, a domain of one number and one of
none, and the values Excel was asked about.

Six blocks, seventeen rules, none carrying `stopIfTrue`, so every cell runs the whole list and the
set of priorities that matched it is the answer to all the questions at once:

| block | `@sqref` | rules |
|---|---|---|
| 1 | `A1:A21` | priorities 1–4 |
| 2 | `A1:A19` | priorities 5–11 |
| 3 | `C1:C3` | priorities 12–13 |
| 4 | `D1:D2` | priority 14 |
| 5 | `E1:E7` | priorities 15–16 |
| 6 | `F1:F8` | priority 17 |

Column A holds seventeen numbers, written as **the mean first, then symmetric pairs**:

| cell | value | | cell | value | | cell | value |
|---|---|---|---|---|---|---|---|
| `A1` | `10` | | `A7` | `11` | | `A13` | `13` |
| `A2` | `9` | | `A8` | `9` | | `A14` | `5` |
| `A3` | `11` | | `A9` | `11` | | `A15` | `15` |
| `A4` | `9` | | `A10` | `7` | | `A16` | `1` |
| `A5` | `11` | | `A11` | `13` | | `A17` | `19` |
| `A6` | `9` | | `A12` | `7` | | | |

They sum to 170 over `n = 17`, so §4's `m` is **10**, exactly, and the exactness is the fixture's own
design — see below. `Σ(v−m)² = 256`, so `stddev(V)` is `sqrt(256/17)`, 3.88.

`E1:E7` holds 10, 19, 30, 40, 50, 61, 70, whose mean is 40 and whose deviation is 20.4. `F1:F7` holds the
same and `F8` is `#N/A`.

| priority | attributes | comparison | matches |
|---|---|---|---|
| 1 | *(none)* | `v > 10` | `A3 A5 A7 A9 A11 A13 A15 A17` |
| 2 | `equalAverage="1"` | `v ≥ 10` | the same **plus `A1`** |
| 3 | `aboveAverage="0"` | `v < 10` | `A2 A4 A6 A8 A10 A12 A14 A16` |
| 4 | `aboveAverage="0" equalAverage="1"` | `v ≤ 10` | the same **plus `A1`** |
| 5 | `stdDev="1"` | `v ≥ 13.9` | `A15 A17` |
| 6 | `stdDev="2"` | `v ≥ 17.8` | `A17` |
| 7 | `stdDev="3"` | `v ≥ 21.6` | none |
| 8 | `aboveAverage="0" stdDev="1"` | `v ≤ 6.1` | `A14 A16` |
| 9 | `aboveAverage="0" stdDev="2"` | `v ≤ 2.2` | `A16` |
| 10 | `aboveAverage="0" stdDev="3"` | `v ≤ −1.6` | none |
| 11 | `stdDev="1" equalAverage="1"` | `v ≥ 13.9` | `A15 A17` — identical to priority 5 |
| 12 | `stdDev="1"` over `C1:C3` | `v ≥ 42` | `C1`: the deviation of one number is 0 |
| 13 | `equalAverage="1"` over `C1:C3` | `v ≥ 42` | `C1` |
| 14 | `equalAverage="1"` over `D1:D2` | — | none: `n = 0`, so the mean is undefined |
| 15 | `stdDev="1"` over `E1:E7` | `v ≥ 60.4` | `E6 E7` |
| 16 | `aboveAverage="0" stdDev="1"` over `E1:E7` | `v ≤ 19.6` | `E1 E2` |
| 17 | `stdDev="1"` over `F1:F8` | — | none: the range holds an error |

**The pairing is load-bearing, not presentation.** §4 computes the mean with a Welford pass in model
order, and a pass that returns to the mean after every symmetric pair lands on `10.0` *exactly*. The
ascending spelling of the same seventeen values gives `10.000000000000002`. That matters because `A1`
holds the mean itself and `@equalAverage` is the difference between `v > m` and `v ≥ m` **at that
cell and nowhere else**: a mean a fraction above 10 would make both readings exclude `A1`, the four
variants would collapse to two answers, and the attribute would be untestable in this file.

**Priority 1 states neither attribute.** FS-04 §1 gives `@aboveAverage` a default of 1 and
`@equalAverage` a default of 0, so the strict above-the-mean reading is those defaults arriving
rather than the file stating them.

**The `@stdDev` rules nest, on both sides**, over the column without the error in `A20`, which would take
them out: two cells, then one of those two, then none. Three rules
differing in one digit that answer three different ways is what pins the multiplication rather than
the mere presence of the attribute — and the third threshold lying past every value in the column is
the sign the subtraction is real, because a rule that added where it should subtract would match the
whole lower half.

**Priority 11 is §5.6's "`@equalAverage` is ignored".** It states both attributes and must answer
exactly as priority 5 does. What happens *at* a threshold, where no cell of this column sits, is
`CfAboveAverageTests`' subject.

**Columns E and F tell the two divisors apart.** Over `n − 1` the deviation of column E is 22.0, and 19 and
61 would be inside it. Excel marks both, and marks nothing in column F.

**Columns C and D are the two smallest domains.** `C1:C3` holds one number, which is the mean and stands
on both bounds. `D1:D2` holds a text and an error and no number at all, so the mean is undefined
too and priority 14 is vacuous.

**Rows 18–21 and `B1` are the controls, and both would move every answer.** `A18` is the text `100`,
which would take the mean from 10 to 15 if a matcher coerced it; `B1` holds `1000` and is outside
every rule, and a domain read as "the sheet" makes the mean 65, which puts every cell of column A
below it. `A19` is `TRUE`, `A20` is `#DIV/0!`, and `A21` carries no cell — FS-01 §4.1 makes that
Blank, and the `@sqref` reaches it.

## Ground truth

FS-04 §5.6 and §4's definitions of `mean(V)` and `stddev(V)`, measured on Excel's own export (build
16.0.20625, `tools/oracle-probe/fs04-cf-paint-author.py`, sheets `Average`, `AverageFew` and
`AverageEdge`). OPEN-27 is cited for the one reading in §5.6 that is not measured —
that its `(1–3)` describes the attribute rather than guarding the branch — and this fixture does not
exercise it, because Excel's dialog cannot author such a rule and the row's discovery task owns the
probe. Targeted assertions in `tests/Rendlio.Layout.Tests/AboveAverageFixtureTests.cs`; what a matched rule
puts on a page is `CfPageTests`' subject, over other fixtures. The boundary sweeps are in
`tests/Rendlio.Layout.Tests/CfAboveAverageTests.cs`.

## Provenance

Hand-authored bytes, generated by `tests/Rendlio.Ooxml.Tests/CfFixtures.cs`
(`CfFixtures.AboveAverage`). No theme part, for the reason `spec/fixtures/README.md` §3 gives.

## Excel verdict: opens

Observed, not assumed: `fixture-verdicts -- probe --path` over these committed bytes, 2026-12-29, build
16.0.20625. Nothing in this workbook is meant to be refused.

What Excel *marks* is seen on its page in columns C to F. In column A eleven rules overlap and share one
`dxf`, so a highlight there names no single rule.

## Expectation at this milestone

- The matched sets are the rule table above, cell for cell.
- `A1` is matched by priorities 2 and 4 and by no other rule.
- `A18`, `A19`, `A20`, `A21`, `B1`, `C2`, `C3`, `D1`, `D2`, `E3` to `E5` and column F match nothing.
- All seventeen rules are reported `F-CF-above-avg` `rendered`, once per rule — a domain without a number
  is a rule that ran and matched nothing, not a rule that was declined.
- Evaluating the sheet raises no warning — §5.6 owns no warning code — and the run lands at FS-09
  §4's success verdict, exit 0. That is the control for `CF/top10-variants`, which declines its one
  rank-less rule and reaches exit 2.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.991**. The box round everything on it that is not text —
fills, borders, bars, icons, sparklines: **0.997**. With the text the box is 0.955: the letters are
Carlito's and not Calibri's.

## Rebuilding

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration
```

Then re-probe the ledger row — changing the bytes fails `fixture-verdicts check` with `XLV032` until
a human confirms the verdict still holds.
