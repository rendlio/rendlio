# CF/top10-variants

## Intent

FS-04 §5.5 — `top10` — across **both branches of `k`**, both sort directions, the ties beyond the
threshold, the two degenerate `k`s, and the domain the threshold is taken over.

Three blocks, eleven rules, none carrying `stopIfTrue`, so every cell runs the whole list and the set
of priorities that matched it is the answer to all eleven questions at once:

| block | `@sqref` | rules |
|---|---|---|
| 1 | `A1:A11` | priorities 1–8 and 11 |
| 2 | `A1:A11 C1:C4` | priority 9 |
| 3 | `C1:C4` | priority 10 |

| cell | value | matches |
|---|---|---|
| `A1` | `10` | 1, 3, 4, 5, 6, 7, 9 |
| `A2` | `9` | 1, 3, 5, 6, 9 |
| `A3` | `8` | 1, 3, 5, 6, 8 |
| `A4` | `8` | 1, 3, 5, 6, 8 |
| `A5` | `7` | 3, 5, 6, 8 |
| `A6` | `1` | 2, 5, 6, 8 |
| `A7` | `1` | 2, 5, 6, 8 |
| `A8` | `12` (text) | none |
| `A9` | `TRUE` | none |
| `A10` | `#N/A` | none |
| `A11` | absent | none |
| `B1` | `1000` | outside every rule |
| `C1` | `9.5` | 9, 10 |
| `C2` | `8.5` | 10 |
| `C3` | `0.5` | none |
| `C4` | `0.5` | none |

The rules, and the quantity each one is there to separate:

| priority | attributes | `k` | threshold | what it settles |
|---|---|---|---|---|
| 1 | `rank="3"` | 3 | 8 (desc) | ties beyond `k` are included — four cells, not three |
| 2 | `rank="1" bottom="1"` | 1 | 1 (asc) | the same, in the other direction, at `k = 1` |
| 3 | `rank="80" percent="1"` | 5 | 7 (desc) | `floor`, against ceiling and round-to-nearest |
| 4 | `rank="10" percent="1"` | 1 | 10 (desc) | `max(1, ·)` — a plain floor gives 0 here |
| 5 | `rank="100"` | 100 | — | `k ≥ n` → every numeric cell |
| 6 | `rank="0"` | 0 | — | a stated zero on the plain branch → every numeric cell |
| 7 | `rank="0" percent="1"` | 1 | 10 (desc) | the same stated zero on the percent branch → one cell |
| 8 | `rank="80" percent="1" bottom="1"` | 5 | 8 (asc) | `@percent` and `@bottom` compose |
| 9 | `rank="3"` over the union | 3 | 9 (desc) | `n` is 11, so the threshold is one neither column produces |
| 10 | `rank="2"` over `C1:C4` | 2 | 8.5 (desc) | the same cell answered differently by two scopes |
| 11 | no `@rank` | — | — | FS-04 OPEN-26: the rule is not applied |

**Seven values, and each one earns its place.** `10 9 8 8 7 1 1` — the pair of `8`s sits exactly at
the threshold `@rank="3"` selects, so §5.5's "ties beyond `k` are INCLUDED" is four matching cells
rather than three, and the pair of `1`s does the same for `@bottom` at `@rank="1"`. Seven is also the
`n` FS-04 Open 5's probe used, which is what lets the percent branch's `max(1, ·)` be read off this
fixture in the shape that probe measured it.

**Priorities 6 and 7 are Open 5's decisive pair.** The *same* stated `@rank="0"` matches every
numeric cell on the plain branch — "a plain `k = 0` behaves as `k ≥ n` does" — and exactly one on the
percent branch, where `max(1, ·)` lifts it. A reader that substituted a default for a stated zero
would make those two rules identical, whichever default it picked. Priority 4 is the same correction
at a rank Excel's dialog actually writes: `floor(7 × 10 / 100) = 0`, lifted to 1, so the rule matches
the maximum where a plain floor would match nothing.

**Priority 3 separates `floor` from both alternatives.** `floor(7 × 80 / 100) = 5` and the fifth
descending value is `7` — five cells. Ceiling and round-to-nearest both give `k = 6`, whose threshold
is `1` and whose answer is all seven. One rank can only refute one candidate rounding; this one
refutes two.

**`B1` is the control, and it is outside every rule.** It holds `1000`. A domain read as "the sheet"
rather than as the rule's own range union puts it at the top of every descending sort, and priority 4
— whose `k` is 1 — stops matching `A1`. So the control fails the fixture in the direction a
used-range optimisation would drift.

**Column C asks the scope question the other way.** Its `9.5` and `8.5` interleave with column A's
values, so the union rule's threshold (`9`) is one neither column produces alone: `A3` and `A4` match
the column rule and not the union's, and `C2` matches the C-only rule and not the union's. Two rules
covering `C1` therefore disagree about `C2`, which is "the rule's own range union" stated as a
disagreement rather than as an agreement.

**Rows 8–11 are the classes §5.5 excludes**, and both coercible ones are chosen to be reachable: the
text is `12`, larger than every number in the column, so a matcher that coerced it would put it above
every threshold; the boolean is `TRUE`, which coerces to the `1` that ties at the bottom. Row 11
carries no cell — FS-01 §4.1 makes that Blank — and the `@sqref` reaches it. Priority 6 matches every
numeric cell in scope, so those four are the only cells it can leave out.

**Priority 11 states no `@rank` at all.** §5.5 defines `k` as that attribute and states no rule for
its absence — FS-04 **OPEN-26**. The two candidate readings differ on nearly every cell of the range
rather than at an edge: absent as `0` matches every numeric cell under Open 5's resolution, and
absent as Excel's dialog default of `10` matches one. The documented fallback is that the rule is not
applied, and the ten rules above it are what make its silence read as "not applied" rather than as CF
having stopped working on the sheet.

## Ground truth

FS-04 §5.5 as Open 5 left it — `k = @rank` on the plain branch, `k = max(1, floor(n × rank / 100))`
on the percent one, a stated zero taken literally on both — with OPEN-26 cited for the rank-less
rule. Targeted assertions in `tests/Rendlio.Layout.Tests/Top10VariantsFixtureTests.cs`; what a matched rule
puts on a page is `CfPageTests`' subject, over other fixtures. The arithmetic at
magnitudes no workbook can carry is in `tests/Rendlio.Layout.Tests/CfTop10Tests.cs`.

## Provenance

Hand-authored bytes, generated by `tests/Rendlio.Ooxml.Tests/CfFixtures.cs`
(`CfFixtures.Top10Variants`). No theme part, for the reason `spec/fixtures/README.md` §3 gives.

## Excel verdict: opens

Observed, not assumed: the unpublished oracle-probe record FS-04-cf-evaluation-fixture-load §8 records
the run at **Excel 16.0.20326** with FS-13 §2.2's settings, driven by
`fixture-verdicts -- probe --path` over these committed bytes. Nothing in this workbook is meant to
be refused. The `top10` attribute family and the rank-less rule of priority 11 are the constructs new
to the CF fixture tree, and all of them load.

That run answers only whether Excel *loads* these bytes. What Excel *highlights* in them is not
readable off this file — eleven overlapping rules share one `dxf`, so a highlight names no single
rule — and §5.5's own measured questions are on `spec/fixtures/CF/open-5-top10-percent-rounding`,
where one rule owns one column.

## Expectation at this milestone

- The matched sets are the second table above, cell for cell.
- `A8`, `A9`, `A10`, `A11` and `B1` match nothing, priority 6 included.
- Priority 11 matches nothing and is reported `F-CF-top10` `unsupported`, once, with a detail naming
  OPEN-26.
- The other ten rules are reported `F-CF-top10` `rendered`, once per rule.
- Evaluating the sheet raises no warning — §5.5 owns no warning code — and the run lands at FS-09
  §4's `unsupported-content` verdict, exit 2, on the strength of that one refused rule.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.996**. The box round everything on it that is not text —
fills, borders, bars, icons, sparklines: **0.989**. With the text the box is 0.925: the letters are
Carlito's and not Calibri's.

## Rebuilding

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration
```

Then re-probe the ledger row — changing the bytes fails `fixture-verdicts check` with `XLV032` until
a human confirms the verdict still holds.
