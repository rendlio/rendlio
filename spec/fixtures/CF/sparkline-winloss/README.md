# CF/sparkline-winloss

**Exercises:** FS-04 §9.4's **`stacked`** branch — the one that reads only each value's *sign*. Every
mark is exactly half the plot area tall whatever its magnitude, a positive value fills the upper half
and a negative one the lower half, and a zero draws nothing.

**Registered under:** `F-CF-sparkline-winloss` (FS-04 — "win/loss sparklines (x14 sparklineGroup
type=stacked)").

**Assertions:** `tests/Rendlio.Layout.Tests/SparklineFixtureTests.cs`.

## One group, and the row is the whole argument

Sheet `WinLoss`, host **H1**, source `A1:F1`, `type="stacked" negative="1"` with all eight colour
children.

| cell | value | mark |
|---|---|---|
| A1 | **5** | upper half, full `H/2` |
| B1 | **−3** | lower half, full `H/2`, in `colorNegative` |
| C1 | **100** | upper half, full `H/2` — *identical to A1's* |
| D1 | **0** | **nothing** |
| E1 | **−0.5** | lower half, full `H/2`, in `colorNegative` — *identical to B1's* |
| F1 | **1** | upper half, full `H/2` |

The magnitudes are the point. 5 and 100 are twenty times apart and draw the same rectangle; −3 and
−0.5 are six times apart and draw the same rectangle. A renderer that scaled a win/loss mark by its
value — the obvious mistake, and what `column` does — would fail on both pairs at once, and would
also put D1's zero somewhere rather than nowhere. That is measured: the oracle probe's win/loss row
drew six blocks all exactly `166/2` px tall
(the unpublished oracle-probe record FS-04-sparklines §4.3).

`lo` and `hi` never enter this branch, which is why the row's spread is irrelevant and why the
fixture does not vary it.

## Expectation at this milestone

**`expected.ir.json`** is the canonical IR of this workbook's pages, written by `CfPageTests` and compared
with them in three cultures.

## Excel verdict

**opens.** Probed with `tools/fixture-verdicts -- probe` on the committed bytes against desktop Excel
16.0.20326; Excel opened it without a repair prompt. `type="stacked"` is Excel's own spelling for a
win/loss group, read off its writer (the unpublished oracle-probe record FS-04-sparklines §3), and
nothing else in the package is unusual.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.998**. The box round everything on it that is not text —
fills, borders, bars, icons, sparklines: **0.975**. With the text the box is 0.962: the letters are
Carlito's and not Calibri's.
