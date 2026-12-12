# CHT/secondary-axis — how Excel binds a series to a second value axis

**Exercises:** FS-05 **§1** and **§5.1**. Registered on `F-CHT-secondary-axis` (M4).

**Provenance: authored by desktop Excel** through its own object model and saved by Excel
(`docProps/app.xml` names Microsoft Excel). Built by `tools/oracle-probe/fs05-charts.ps1 -Verb m4`,
Excel 16.0.20326.20144, 2026-11-29 (RE-1163). Measurements:
the unpublished oracle-probe record FS-05-m4-features §4.

## Intent

Three sheets, one chart each, in a stated 360 × 240 pt frame.

| sheet | what it is for |
|---|---|
| `two-axes` | a clustered column chart whose second series is moved to `xlSecondary` |
| `two-axes-line` | the same binding on a line chart, so the shape is read as the axis graph's and not one family's |
| `all-secondary` | **every** series moved to the secondary group — the arm that would leave the primary axis with no data of its own |

The two series are a decade apart on purpose — `Units` 12/19/7/15 against `Revenue`
1400/2100/800/1750. If the secondary axis scaled with the primary the two would be indistinguishable;
the ranges are chosen to make independence visible in the rendered tick labels.

## What was measured, and what phase 2 will pin

**Excel writes a second chart-type element, not a second series in the first.** `c:plotArea` holds
two `c:barChart` children (two `c:lineChart` on the line sheet), one per axis group, each with its
own `c:axId` pair. So a series is bound to an axis group by **which chart-type element it sits in** —
there is nothing on the `c:ser` to read.

Four axes, in this shape:

| axis | `axPos` | `delete` | `crosses` | `majorGridlines` |
|---|---|---|---|---|
| primary `c:catAx` | `b` | `0` | `autoZero` | no |
| primary `c:valAx` | `l` | `0` | `autoZero` | **yes** |
| secondary `c:valAx` | `r` | `0` | **`max`** | no |
| secondary `c:catAx` | `b` | **`1`** | — | no |

So the right-hand placement is carried by **`c:crosses val="max"`**, gridlines belong to the primary
alone, and the secondary group's category axis is present but deleted — FS-05 §4.4's "reserve
dropped, scale still computed" case.

**The two scales are computed independently**, which is what the decade-apart data exists to show:
the primary rendered ticks 0, 2 … 20 for data 7–19, the secondary 0, 500 … 2500 for data 800–2100.

**`all-secondary` collapses back to one pair.** With both series on the secondary group Excel wrote a
single `c:barChart` and two axes at `axPos=l` with gridlines on, scaled 0–2500. So "the primary axis
has no data of its own" is a state Excel's own writer does not produce, and this fixture records the
collapse rather than a four-axis chart with an empty primary.

One reading here is **not** about secondary axes and is deliberately not acted on: the primary axis
divides into 10 where FS-05 §5 step 7 caps at 9. That belongs to FS-05 **Open 6** (the auto-scale
ladder), and one sample is not the fixture matrix Open 6 asks for.

## Excel verdict: opens

Excel wrote the four-axis shape itself, so the package is by construction one it loads.

## Expectation at this milestone

**The first axis pair drawn, the second left out.** All three charts are clustered column or line
charts, which `ChartRenderer` draws, so no part keeps FS-05 §12's W4021. On `two-axes` and
`two-axes-line` the plot bound to the second `c:axId` pair is a secondary axis group, which a
conversion does not draw: `F-CHT-secondary-axis` at `unsupported` with **W4019** per chart, and the
omitted plot's own `F-CHT-column-clustered` or `F-CHT-line`, and its `F-CHT-data-labels`, at
`unsupported` beside it; the plot on the first pair is drawn. `all-secondary` is drawn, its labels
`approximated`. W4013 is raised on all three sheets, the labels not being drawn, and `two-axes-line`
also reports `F-CHT-markers` `approximated` (its plot sets the show-markers flag and its series
states no `c:marker`, FS-05 `OPEN-35`(a)). This package carries no golden IR. When §5.1 lands, W4019
is retired and this fixture's axis table is what the assertions pin.

## Do not re-pack this file

Re-saving through anything but desktop Excel destroys the provenance and moves the SHA-256
`spec/excel-verdicts.json` pins. The exported PDF is not committed; a re-run should hash to

```
a631a6086e0d2ee70d1c75cf768eb05696ae766b56a5cee3bcd82b87b61e5a17
```
