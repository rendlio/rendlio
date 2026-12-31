# CHT/stock — series roles are positional, and the volume column is a second plot

**Exercises:** FS-05 **§3.9**, and §5.1 by way of the two layouts that carry a volume column.
Registered on `F-CHT-other` (M6) — the id FS-05's "M6 registry split" section decides to replace with
per-family ids when the implementation children land.

**Provenance: authored by desktop Excel** through its own object model and saved by Excel
(`docProps/app.xml` names Microsoft Excel). Built by `tools/oracle-probe/fs05-charts.ps1 -Verb m6`,
Excel 16.0.20326.20144, 2026-12-04 (RE-1246). Measurements:
the unpublished oracle-probe record FS-05-m6-families §8.

## Intent

Four sheets — the four stock layouts Excel offers — one chart each, in a stated 360 × 240 pt frame,
over five days:

| | D1 | D2 | D3 | D4 | D5 |
|---|---|---|---|---|---|
| volume | 1000 | 1500 | 1200 | 1800 | 1400 |
| open | 24 | 31 | 25 | 34 | 27 |
| high | 30 | 34 | 31 | 36 | 33 |
| low | 22 | 25 | 24 | 28 | 26 |
| close | 27 | 26 | 30 | 29 | 32 |

| sheet | columns |
|---|---|
| `hlc` | day, high, low, close |
| `ohlc` | day, open, high, low, close |
| `vhlc` | day, volume, high, low, close |
| `vohlc` | day, volume, open, high, low, close |

**The closes cross their opens in both directions** — up, down, up, down, up — so `c:upDownBars` has
both states to draw and the rule that decides them is readable from one chart. Data where every day
rose would leave the down-bar fill unmeasured.

**Each layout states the columns its family requires and nothing else.** A stock chart's series roles
are positional, so the column order *is* the layout; a workbook that fed all six columns to every
sheet would not be measuring the roles, it would be measuring Excel's guess.

## What was measured, and what phase 2 will pin

**Roles by `c:idx`.** Three series in a `c:stockChart` are high, low, close; four are open, high, low,
close. A volume column is **not in the `c:stockChart` at all** — Excel writes it as a separate
`c:barChart` on its own `c:axId` pair, so `vhlc` and `vohlc` are combos with **four axis elements**
and render per §5.1.

**`c:hiLowLines`** reach the page as one 1.00 pt black segment per category at the slot centre, from
`y(high)` to `y(low)`: D1 measured 156.5 → 199.5 against 156.55 → 199.50 predicted at 5.374 pt/unit
with zero at y = 317.75.

**`c:upDownBars`** (`ohlc`) are one rectangle per category spanning `y(open)` … `y(close)`, centred on
the slot, **sRGB(249,249,249) when close > open and sRGB(63,63,63) when close < open**, both outlined
1.00 pt black. Width **22.5 pt** against `S/(1 + gapWidth/100) = 56.32/2.5 = 22.53` — §3.1's
bar-width formula at m = 1, o = 0, g = 1.5. The three near-white rectangles are D1, D3, D5, which is
close-against-**open in the same category** and not against the previous one.

**The close marker** is the §8 `dot` at `c:size` 3 — a 1.4 × 0.6 pt filled bar at `y(close)` in the
close series' colour — and Excel writes it only on the two layouts with no up/down bars. Its left edge
is at the point's x rather than its centre; that is one reading about §8 and §8 is not amended for it.

**The value axis is §5's, unchanged:** dMin 22, dMax 36, step 3 forces 0, step 4 pads to 37.8,
`rough = 3.78 → u = 5`, snap 0 … 40. Excel: 0 … 40 at unit 5.

## Excel verdict: opens

An ordinary workbook — four charts over four small tables. Probed with
`tools/fixture-verdicts -- probe` on the committed bytes; Excel opened it without a repair prompt.

## Expectation at this milestone

**Not met.** This family is not drawn yet. `hlc` and `ohlc` report FS-05 §12's W4021 with every construct
`unsupported`; `vhlc` and `vohlc` draw their volume columns and leave the stock plot out with **W4002**, and its pair of
axes with **W4019**. Note that `vhlc` and `vohlc` also carry §12's
`F-CHT-secondary-axis` evidence, which is a true positive — they really are two chart-type children on
two axis pairs. `tests/Rendlio.Charts.Tests/ChartM6FixtureTests.cs` pins the markup §3.9 is read from.

## Do not re-pack this file

Re-saving through anything but desktop Excel destroys the provenance and moves the SHA-256
`spec/excel-verdicts.json` pins. The exported PDF is not committed; a re-run should hash to

```
df18e32fe8f073098a05b3c151b2a7fd25928488552b27dd1036bca474f65477
```
