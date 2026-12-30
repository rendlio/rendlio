# CF/sparkline-column

**Exercises:** FS-04 §9.4's **column** branch, which is where the two measured sign cases live —
all of one sign, where the axis reaches a little past the lowest value, and data spanning zero. Plus the horizontal rule at three point counts, and §9.4's "a value of exactly zero
draws no column", which is measured and is an override of the arithmetic rather than a consequence
of it.

**Registered under:** `F-CF-sparkline-column` (FS-04 — "column sparklines (x14 sparklineGroup
type=column)").

**Assertions:** `tests/Rendlio.Layout.Tests/SparklineFixtureTests.cs`.

## The four groups

One sheet, `Column`; hosts in column **H**, 24 characters wide, rows 48 pt tall — all stated.

| host | source | n | states | what it turns on |
|---|---|---|---|---|
| H1 | `A1:D1` = 25, 50, 75, 100 | 4 | `type="column"`, all eight colours | **`min > 0`**: the axis begins 1 % of the height below the lowest value, so A1 has a mark |
| H2 | `A2:C2` = 10, 20, 30 | 3 | `type="column"` | the same branch at another **n**, so `slot = W/n` and `bar = slot/1.4` would be pinned as a rule rather than as one sample if a colour were stated; and no colour child at all, so nothing is drawn (§9.5) |
| H3 | `A3:F3` = −100, −50, **0**, 50, 100, **0** | 6 | `type="column"`, `negative`, `displayXAxis`, all eight colours | **spanning zero**: baseline at the zero position, no floor, `@negative` recolouring the two sub-zero marks, the axis at a y that is neither edge, over the marks — and **two exact zeros that draw nothing** |
| H4 | `A4:F4` = −100, −50, −30, −20, −15, −10 | 6 | `type="column"`, all eight colours | `hi ≤ 0`: the baseline is the plot area's **top** edge and the marks hang from it, the mirror of H1 |

## The three point counts are the horizontal fit

§9.4's `slot = W / n` and `barWidth = slot / 1.4` were fitted at n = 3, 4, 6 and 10 on the oracle rig
(the unpublished oracle-probe record FS-04-sparklines §4.3). Three of those counts are here, so a change
that happened to fit one n cannot pass: a mark's left edge is `(i + (1 − 1/1.4)/2) × slot` from the
plot area's left edge, and that expression has to hold at 3, 4 and 6 at once.

## Expectation at this milestone

**`expected.ir.json`** is the canonical IR of this workbook's pages, written by `CfPageTests` and compared
with them in three cultures.

## Excel verdict

**opens.** Probed with `tools/fixture-verdicts -- probe` on the committed bytes against desktop Excel
16.0.20326; Excel opened it without a repair prompt. Nothing in it is meant to be refused: every
attribute is one Excel's own writer emits (the unpublished oracle-probe record FS-04-sparklines §3), and
`type="column"` is its own spelling.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.994**. The box round everything on it that is not text —
fills, borders, bars, icons, sparklines: **0.972**. With the text the box is 0.962: the letters are
Carlito's and not Calibri's.
