# CHT/category-levels

**Exercises:** FS-05 §5.3: names in several levels along a chart's axis, and the rules of §5 that they share with a
single level (`c:lblOffset`, and the plot that gives way for the first and the last name beside horizontal bars).

**Registered under:** `F-CHT-axis-category` (FS-05).

One chart to a sheet, 39 sheets.

| sheets | what they hold |
|---|---|
| `Two`, `Three`, `Four`, `OnEnd`, `Aslant` | months, quarters, halves and years; own names too wide to stand level |
| `Regions`, `OneEach`, `NoFirst`, `NoInner`, `NoMiddle`, `NewOuter` | groups of one to three; a first, an own or a middle name that is missing; a new year over an old quarter |
| `Wrapped`, `WideWord`, `WideWordSkip`, `ManyLines`, `TooManyLines`, `HiddenLong` | names with more words than their group has room for, a word wider than it, more lines than the chart holds, a long name that is not drawn |
| `Line`, `Second`, `Low`, `High`, `Reversed`, `Titled`, `NoLine` | points on the marks, a second pair of axes, a chart of 60 pt, names over the plot, the axis turned round, its title, no line |
| `Marks`, `Skip`, `Offset`, `OffsetOne`, `NoLevels` | `c:tickMarkSkip`, `c:tickLblSkip`, `c:lblOffset` and `c:noMultiLvlLbl` |
| `Lying`, `LyingFour`, `LyingWrapped`, `LyingLow`, `LyingTooMany`, `LyingHigh`, `LyingSkip`, `LyingOffset`, `LyingEnds` | the same beside horizontal bars |
| `Pie` | the whole names of its legend |

## Ground truth

`excel.json` is Excel's answer: for each chart its texts, those on end apart, each with where its letters begin and end
and where they stand, and its grey lines, all in points from the corner of the chart. It was read off the PDF that Excel
16.0.20625 exported from this very file on 2027-01-01, through "Microsoft Print to PDF".
`tools/oracle-probe/fs05-category-levels.py` lets Excel make the workbook, takes out who made it and with which printer,
and writes the answers.

## Excel verdict

**Desktop Excel opens it**: it made the workbook, opened it again and exported the answers from it.

## Assertions

`tests/Rendlio.Charts.Tests/CategoryLevelsFixtureTests.cs`: ours are the same texts and the same lines, each at most
1.5 pt away, and there is none that Excel does not draw. Names on end are drawn as outlines here, so only their places
are compared. On `Low` the names alone are: its plot is 6 pt high, and the value axis has a label more than Excel's.

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.
