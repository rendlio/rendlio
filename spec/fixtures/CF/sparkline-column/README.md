# CF/sparkline-column

**Exercises:** FS-04 §9.4's **column** branch, which is where the two measured sign cases live —
all-one-sign with a floor the plot is *compressed* to make room for, and data spanning zero with no
floor at all. Plus the horizontal rule at three point counts, and §9.4's "a value of exactly zero
draws no column", which is measured and is an override of the arithmetic rather than a consequence
of it.

**Registered under:** `F-CF-sparkline-column` (FS-04 — "column sparklines (x14 sparklineGroup
type=column)").

**Assertions:** `tests/Rendlio.Layout.Tests/SparklineFixtureTests.cs`.

## The four groups

One sheet, `Column`; hosts in column **H**, 24 characters wide, rows 48 pt tall — all stated.

| host | source | n | states | what it turns on |
|---|---|---|---|---|
| H1 | `A1:D1` = 25, 50, 75, 100 | 4 | `type="column"`, all eight colours | **`min > 0`**: the 1.08 pt floor at A1, and the compression — `h(v) = 1.08 + m × (H − 1.08)`, which is *not* `max(1.08, m × H)` |
| H2 | `A2:C2` = 10, 20, 30 | 3 | `type="column"` | the same branch at another **n**, so `slot = W/n` and `bar = slot/1.4` are pinned as a rule rather than as one sample; and no colour child at all, so §9.5's fallbacks are exercised |
| H3 | `A3:F3` = −100, −50, **0**, 50, 100, **0** | 6 | `type="column"`, `negative`, `displayXAxis`, all eight colours | **spanning zero**: baseline at the zero position, no floor, `@negative` recolouring the two sub-zero marks, the axis at a y that is neither edge — and **two exact zeros that draw nothing** |
| H4 | `A4:F4` = −100, −50, −30, −20, −15, −10 | 6 | `type="column"`, all eight colours | `hi ≤ 0`: the baseline is the plot area's **top** edge and the marks hang from it, the mirror of H1 |

## The three point counts are the horizontal fit

§9.4's `slot = W / n` and `barWidth = slot / 1.4` were fitted at n = 3, 4, 6 and 10 on the oracle rig
(the unpublished oracle-probe record FS-04-sparklines §4.3). Three of those counts are here, so a change
that happened to fit one n cannot pass: a mark's left edge is `(i + (1 − 1/1.4)/2) × slot` from the
plot area's left edge, and that expression has to hold at 3, 4 and 6 at once.

## Why H1's floor is the interesting one

A1 is the row's minimum, so `m = 0` and its mark is **exactly** the 1.08 pt floor while D1's fills the
plot. If the floor were a clamp — `max(1.08, m × H)` — B1 and C1 would be shorter than they are. The
probe measured the difference at 18.4 px against 21 px; H1 is that same discrimination at a stated
cell size.

## Excel verdict

**opens.** Probed with `tools/fixture-verdicts -- probe` on the committed bytes against desktop Excel
16.0.20326; Excel opened it without a repair prompt. Nothing in it is meant to be refused: every
attribute is one Excel's own writer emits (the unpublished oracle-probe record FS-04-sparklines §3), and
`type="column"` is its own spelling.
