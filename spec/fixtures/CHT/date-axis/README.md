# CHT/date-axis — a date axis is a time scale, not a row of slots

**Exercises:** FS-05 **§5.2**. Registered on `F-CHT-date-axis` (M1).

**Provenance: authored by desktop Excel** through its own object model and saved by Excel
(`docProps/app.xml` names Microsoft Excel). Built by `tools/oracle-probe/fs05-charts.ps1 -Verb m4`,
Excel 16.0.20326.20144, 2026-11-29 (RE-1163). Measurements:
the unpublished oracle-probe record FS-05-m4-features §5.

## Intent

Three sheets, one chart each, in a stated 360 × 240 pt frame.

| sheet | data | what it is for |
|---|---|---|
| `gap-days` | 1, 2, 3, **10**, 11, 12 January 2024, `CategoryType = xlTimeScale` | **the gap is the measurement.** One slot per point puts the fourth point at 3/5 of the width; a positional time scale puts it at 9/11 |
| `gap-days-auto` | the same cells, `CategoryType` never set | whether Excel picks a date axis on its own, and whether that changes anything |
| `months` | six month ends across 2024 | the base unit Excel chooses unprompted, and whether the step is equal **days** or equal **calendar months** |

The dates are written as serials with a `yyyy-mm-dd` cell format, so no locale-dependent date
parsing sits between the plan and the cell. The month-end serials are deliberately 29, 31, 30, 31 and
30 days apart — an equal-days scale and an equal-months one place those points differently.

## What was measured

**The scale is positional.** Marker x positions on `gap-days`:

| date | 01-01 | 01-02 | 01-03 | 01-10 | 01-11 | 01-12 |
|---|---|---|---|---|---|---|
| Δ pt | — | 21.91 | 21.96 | **153.60** | 21.96 | 21.94 |

`153.60 / 7 = 21.94` against 21.91–21.96 for the one-day steps. The seven-day gap is drawn to scale.

**Ticks and labels are per base time unit, not per data point.** The gapped chart carries **twelve**
date labels for **six** points — one for every day from the 1st to the 12th, including the six days
no point sits on.

**`baseTimeUnit="months"` steps an equal calendar month.** The month chart's measured pitches are
44.82, 44.88, 44.88, 44.88, 44.80 pt — a 0.2% spread, where an equal-days scale over those serials
would spread by 7%.

**Excel chooses a date axis by itself.** `gap-days-auto` never set `CategoryType` and still got a
`c:dateAx` with `baseTimeUnit="days"`; the only difference in the markup is `c:auto val="1"` instead
of `0`, and the two sheets' geometry is identical.

What Excel writes, in full:

```xml
<c:dateAx><c:axId …/><c:delete val="0"/><c:axPos val="b"/>
  <c:numFmt formatCode="yyyy\-mm\-dd" sourceLinked="1"/>
  <c:majorTickMark val="out"/><c:minorTickMark val="none"/><c:tickLblPos val="nextTo"/>
  <c:crossAx …/><c:crosses val="autoZero"/>
  <c:auto val="0"/><c:lblOffset val="100"/><c:baseTimeUnit val="days"/></c:dateAx>
```

No `c:majorUnit` and no `c:majorTimeUnit` — the major step is automatic.

**One limit of this fixture.** Excel sets the date labels slantwise to make them fit, and its PDF export draws turned text as
**filled glyph outlines** rather than as text runs, so the label *boxes* are measurable and their *strings* are not. The steps
between labels, and when they are turned, were measured on other charts (§5.2).

## Excel verdict: opens

Ordinary date-formatted cells throughout; nothing here is meant to be refused.

## Expectation at this milestone

**Drawn to scale.** All three charts are line charts on a time scale (§5.2): twelve slots on the first two, with the seven-day
gap where it is, and six months on the third. The labels are slanted, which **W4022** (`info`) says of all turned text.
Nothing about the date axis is reported. Each plot sets the show-markers flag, so each point has a marker (§3.2). No label is
owed: every `c:show…` flag here is 0. No golden IR; `ChartProbeRenderTests` holds the pitch table above.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where a conversion answers **exit 1**,
and the difference is stated rather than accidental (FS-09 §5). A diagnose runs no LAYOUT, so it
offers no chart part to a renderer and each of the three keeps FS-05 §12's sentence: **W4021**, and
every construct §12's table keys on reported `unsupported`, three times — `F-CHT-axis-numfmt`,
`F-CHT-axis-value`, `F-CHT-data-labels`, `F-CHT-date-axis`, `F-CHT-gridlines`, `F-CHT-legend`,
`F-CHT-line`, `F-CHT-series-colors` and `F-CHT-title` — with a detail that names the verb rather
than implying a render.
That is FS-05 Open 32 (l)'s documented fallback for a verb that runs no LAYOUT, and it is why FS-09
§4 makes a diagnose's exit 2 a statement about the file and not a forecast of a conversion's exit.

`spec/fixtures/LAY/hash-hinting-budget` holds these same bytes and states the same verdicts.
`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries both as stated rows and **asserts
that the two verbs differ**, so the day a diagnose grades a chart without a page the rows redden
rather than rotting.

## Do not re-pack this file

Re-saving through anything but desktop Excel destroys the provenance and moves the SHA-256
`spec/excel-verdicts.json` pins. The exported PDF is not committed; a re-run should hash to

```
9ddaa28e133fe4445bfc17a197b795226cc782778c8a24b8aa0ad73b5f33819d
```
