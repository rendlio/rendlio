# CF/color-scale

## Intent

FS-04 §5.8 — the `colorScale` maths, asserted as **exact 8-bit sRGB per cell**: threshold resolution
through §4 over all six `cfvo` types, the monotone clamp in both directions, step 1's normative
ordering on a degenerate domain, and the per-channel interpolation of step 3.

One scale per column, so a rule's §4 statistics are that column's numbers and a threshold read off
the wrong domain is a wrong colour rather than a coincidence. None carries `stopIfTrue` — §3.4
ignores it on a colour scale anyway, and that is `CF/priority-stop`'s subject.

**Registered under:** `F-CF-color-scale` (FS-04 — "2-/3-colour scales").

| col | prio | `cfvo`s | colours (`c0` → `c(m−1)`) | values |
|---|---|---|---|---|
| `A` | 1 | `min`, `max` | red → blue | 0, 25, 50, 75, 100 + four non-numeric |
| `B` | 2 | `num 20`, `num 60` | red → blue | 0, 20, 40, 60, 80 |
| `C` | 3 | `min`, `percentile 50`, `max` | red → green → blue | 0, 10, 20, 30, 100 |
| `D` | 4 | `percent 0`, `percent 25`, `percent 100` | red → green → blue | 20, 30, 40, 50, 60 |
| `E` | 5 | `formula 0`, `num 2` | black → sRGB(253, 249, 255) | 0, 1, 2 |
| `F` | 6 | `num 0`, `num 80`, `num 40` | red → green → blue | 0, 20, 40, 60 |
| `G` | 7 | `num 20`, `num 5`, `num 60` | red → green → blue | 20, 40, 60 |
| `H` | 8 | `min`, `max` | red → blue | 7, 7, 7 |
| `I` | 9 | `min`, `percentile 50`, `max` | red → green → blue | 7, 7, 7 |

Red is `FFFF0000`, green `FF00FF00`, blue `FF0000FF` — pure single-channel primaries, so each of
§5.8's three per-channel interpolations is legible on its own and a channel wired to its neighbour is
a wrong number rather than a plausible one.

A tenth rule, `notContainsBlanks` at priority **20** with `dxfId` 0 (`font.bold` + `fill`), covers
`A1:A9`. It is what makes "only numeric cells receive a fill" visible as a *difference*: on `A1`–`A5`
the scale takes `fill` and the dxf keeps the bold, and on `A6`–`A8` the dxf takes both.

### The six cfvo types, spread one per column

`A`/`H` take `min`/`max`; `B`, `F` and `G` `num`; `C`/`I` `percentile`; `D` `percent`; `E` a
`formula` whose `@val` is a bare numeric literal, which §4 resolves to that number and which is the
only type reachable without either statistics or a plain `@val`.

**`C`'s mid `cfvo` is written out.** §5.8 says "3-colour: min, mid, max; mid default percentile 50",
and Excel's writer emits the mid explicitly — so §4 resolution runs over the `cfvo`s **as parsed**. A
malformed mid is §4's W2505 "rule not applied"; whether the parenthetical is meant to act on an
*absent* mid is unstated behaviour and would be an OPEN row, not an inference. Nothing here relies on
it either way.

**`D`'s column does not start at zero.** Its minimum is 20, so `percent 0` resolving to the minimum
rather than to zero is what `D1` shows.

### The clamp, in both directions

§5.8: `t_i = clamp(t_i, t_{i−1}, t_{m−1})`. The mid is the only threshold it can move — a 2-colour
scale's only clamped index *is* `m−1`, whose clamp is an identity.

| col | stated | clamped | the cell that shows it | unclamped that cell would be |
|---|---|---|---|---|
| `F` | 0, **80**, 40 | 0, **40**, 40 | `F2` = sRGB(128, 128, 0) | sRGB(191, 64, 0) |
| `G` | 20, **5**, 60 | 20, **20**, 60 | `G2` = sRGB(0, 128, 128) | sRGB(0, 93, 162) |

Literal thresholds rather than resolved ones on purpose: a clamp asserted through `min`/`max` would
be asserting §4 as well.

### The degenerate domain — FS-04 Open 8

`H` and `I` hold `7` three times, so every threshold collapses onto one and **both** of step 1's
tests hold. The measured answer is the **maximum** colour, for 2- and 3-colour scales alike
(the unpublished oracle-probe record FS-04-open-1-8 §9), which is why the section calls the order of
those two tests normative and why there are two columns here. Reversing them paints sRGB(255, 0, 0)
on all six cells.

### The rounding mode, and why it is a choice rather than a reading

§5.8 step 3 says `round` and states no midpoint mode. This fixture pins
**round-half-away-from-zero**, invariant: `E2` sits at `f = 0.5` between black and sRGB(253, 249,
255), which puts its three channels on **126.5**, **124.5** and **127.5**.

| channel | half-away-from-zero | half-to-even (.NET's default) |
|---|---|---|
| R | **127** | 126 |
| G | **125** | 124 |
| B | **128** | 128 |

The blue channel is the control: it agrees under both modes, so a failure there is arithmetic and a
failure in the other two is the mode.

**This is a precision of the FS's own formula, not a claim about Excel.** The two candidates differ
by one 8-bit step on a value landing exactly on a half and on nothing else — two orders of magnitude
inside FS-13's colour tolerance — and the measurement that confirmed §5.8's arithmetic to the channel
does not separate them: probe §9.2's one half-value, 127.5, rounds to 128 under both. §5.8 gained a
one-line clarification naming the mode in the same change, flagged for steward review. No probe is
owed for the **mode**.

### The rounding *operator* is a separate question, and `A2` is where it is disputed

Not settled here, and this fixture does not claim it is. The same probe's **§10.1** records the one
Excel reading that separates round-to-nearest from `ceil`: on a 2-colour red → blue scale, `f = 0.25`
predicts a red channel of **191.25** and Excel gave **192**. `A2` of column `A` is that computation,
to the channel — the same endpoints, the same fraction — and this fixture pins it at **191**, which
is what §5.8's `round` gives.

So the value is provisional in a way the rest of the table is not, and it is written down here rather
than left to be rediscovered from a red test. The reading is filed (FS-04 Open 8's residual paragraph,
and tracker **RE-711**, whose first item spells out the probe that would settle it: extend
`spec/fixtures/CF/open-8-color-scale-degenerate` with fractions landing on several `.25`/`.75`
boundaries across all three channels). If `ceil` wins, this row and `F2`'s unclamped counterpart in
the comments are the assertions that move.

## Ground truth

FS-04 §5.8, with §4 for the `cfvo` resolution and Open 8 cited for the degenerate branch. Targeted
assertions in `tests/Rendlio.Layout.Tests/ColorScaleFixtureTests.cs`, with every expected colour
written out as a channel triple and its arithmetic shown beside it; no golden IR, because this front
produces resolved facets rather than display-list ops.

**Still no golden IR after RE-665.** That child assembled §7's pipeline — `CfSheetEvaluation`, the
interval index, W2509, and `CfCellPaint`'s ops in §7's paint order — but §7 iterates
`sheet.RenderedCells`, which FS-03 §4 and §6 decide, and FS-03's pagination has not landed: nothing
in the tree can say which cells of this sheet are on a printed page, so there is no page for the
canonical serializer to write. What RE-665 pins here instead is
`CfSheetEvaluationTests.Two_pipelines_over_one_fixture_emit_and_report_identically`, which walks this
workbook twice and compares the emission and the report — the determinism half of the golden-IR
deliverable, over the facets rather than over the ops. The golden IR is owed by whichever child first
has a page to put it on.

## Provenance

Hand-authored bytes, generated by `tests/Rendlio.Ooxml.Tests/CfFixtures.cs`
(`CfFixtures.ColorScale`). No theme part, for the reason `spec/fixtures/README.md` §3 gives — every
colour is stated as an `@rgb`, so no reading here depends on theme resolution.

## Excel verdict: opens

Observed, not assumed: the unpublished oracle-probe record FS-04-cf-evaluation-fixture-load §9 records
the run at **Excel 16.0.20326** with FS-13 §2.2's settings. Nothing in this workbook is meant to be
refused. Its one construct new to the CF fixtures is a `colorScale` whose mid `cfvo` lies outside the
interval its other two state (`F` and `G`), which is the shape §5.8's clamp exists for, and Excel
loads it without a repair prompt.

That run answers only whether Excel *loads* these bytes. It is **not** a reading of what Excel paints
for them — the colours below are FS-04 §5.8's arithmetic, whose own calibration against Excel is
probe §9.2's, with the single exception §10.1 records and the rounding section above spells out
(`A2`).

## Expectation at this milestone

- Every numeric cell of the nine columns is filled with the exact sRGB the tests state, alpha 255.
- `A6`, `A7` and `A8` — text, boolean and error — take the dxf's `fill`; `A9`, which is blank,
  matches no rule at all.
- The scale claims `fill` at its own priority and leaves `font.bold` to the dxf below it.
- Evaluating the sheet raises no warning, and reports `F-CF-color-scale` as `rendered` once per rule
  — nine occurrences, which is the number of colour scales in the file.

## Rebuilding

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration
```

Then re-probe the ledger row — changing the bytes fails `fixture-verdicts check` with `XLV032` until
a human confirms the verdict still holds.
