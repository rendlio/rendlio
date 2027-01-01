# CHT/pivot-field-buttons

**Exercises:** FS-05 §4.10: the field buttons of a pivot chart.

**Registered under:** `F-CHT-legend` (FS-05).

One pivot table and one chart of it to a sheet, 34 sheets.

| sheets | what they hold |
|---|---|
| `Column`, `All`, `Line`, `Values`, `ValuesBelow`, `Filtered` | the buttons of filters, values, rows and columns; two value fields; a field with a filter |
| `Bottom`, `Top`, `Left`, `NoLegend`, `Corner`, `CornerFull`, `Placed` | the buttons over the legend, wherever that stands |
| `Bar`, `BarBottom`, `BarThree`, `Pie`, `PieTwo`, `PieColumns` | where a bar chart and a pie have them |
| `Long`, `LongBottom`, `Three110`, `Three140`, `Three170` | names wider than the legend, and three buttons over it in a low chart |
| `LegendRows`, `LegendTwo`, `LegendTop` | eight names in the legend of a low chart: three rows of them, all eight; two rows at the bottom, four names; three rows at the top, six |
| `Some`, `Others`, `None` | some kinds of buttons switched off, the others, and all |
| `Size8`, `Size12`, `Size18`, `Coloured` | the chart's own size, colour and bold |

## Ground truth

`excel.json` is Excel's answer: for each chart the box of every button, in points from the corner of the chart, with
its name and the colour, weight and size of that, and on the sheets `Legend…` the names in the legend. It was read off
the PDF that Excel 16.0.20625 exported from this very file on 2027-01-01, through "Microsoft Print to PDF".
`tools/oracle-probe/fs01-pivot-paint.py` lets Excel make the workbook, takes out who made it and with which printer,
and writes the answers.

## Excel verdict

**Desktop Excel opens it**: it made the workbook, opened it again and exported the answers from it.

## Both verbs

`rendlio sheets diagnose` answers **exit 2** over these bytes and a conversion **exit 1**, and that is stated rather than
accidental (FS-09 §5): a diagnose lays nothing out, offers a chart to no renderer and keeps FS-05 §12's sentence, which is
"not supported". `tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` holds the difference and fails when it is gone.

## Assertions

`tests/Rendlio.Charts.Tests/PivotButtonsFixtureTests.cs`: ours are the same buttons in the same order, with the same
colour and weight, at most 2.25 pt away and half a point in the size of the letters. In `PieTwo` only their right ends
are compared: Excel writes both levels of the names into that legend, and this engine the inner one. A legend of
several rows has the names of Excel's. On `LegendTwo` its buttons stand one row of names higher in Excel, which leaves
that much free under a legend that has not room for all of its names; the test knows that.

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.
