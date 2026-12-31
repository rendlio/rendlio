# CF/sparkline-axes

**Exercises:** FS-04 §9.4's axes: an end that a group shares and one that it states, points at dates,
and charts from right to left; FS-04 §9.3's table of what a cell counts for, with hidden rows and
columns; and FS-04 §9.5's marks at the negative points of a line.

**Registered under:** `F-CF-sparkline-line`, `F-CF-sparkline-column` and `F-CF-sparkline-winloss`.

**Assertions:** `tests/Rendlio.Layout.Tests/SparklineAxisTests.cs` and
`tests/Rendlio.Ooxml.Tests/SparklineReaderTests.cs`.

## The sheet

The sheet `Axes`, one page. The data stands in `A:G`, the charts in `I:L`. A second sheet, `Elsewhere`, holds
values for some of them: 20 to 80, −20 to −80, and `#N/A` six times. Row 12 and column G are hidden. Row 3 holds dates of January 2026 that are not in order, row 5 the last days of five months and
a blank, row 6 the last days of six years.

| hosts | the group states | what is on the page |
|---|---|---|
| I1, I2 | `minAxisType="group" maxAxisType="group"` | two lines on one axis from −10 to 80 |
| J1, J2 | `maxAxisType="group"` alone | the upper end is shared; the lower one is each chart's own |
| K1 | both ends `custom`, 0 and 100 | a line that touches neither edge |
| K2 | both ends `custom`, 0 and 20 | columns from 0 up: the one of 25 is cut at the top, those below zero are not there |
| L1, L2 | `rightToLeft="1"` | the first value at the right end, and its mark with it |
| I3 | `custom` 50 to 10 | nothing |
| J3 | `dateAxis="1"` without a range of dates | nothing |
| K3 | `maxAxisType="custom"` without a number | nothing |
| L3 | win/loss, `rightToLeft="1"` | the marks from right to left |
| I4, J4 | the dates of row 3 | twelve days; the last value stands third, and the mark of the last point on the latest date |
| K4 | the dates of row 5 | seven months, April and May empty; the value beside the blank date is not there |
| L4 | the dates of row 6, right to left | seven years, 2028 empty |
| I7, J7, K7 | nothing | a text as 0, `TRUE` as 1, `#DIV/0!` as 0; no point for `#N/A`, and the line runs on over it |
| I8 | `first` and `last`, with a blank at both ends | no mark at all |
| J8 | `markers` on columns | the columns keep their colour |
| I9, J9 | zeros, with the lower end stated as 0, and with the upper one | a line along the bottom, and one along the top |
| I10, I16 | nothing | five points down column A without the hidden row, six along row 16 without the hidden column |
| J10, J16 | `displayHidden="1"` | six and seven |
| I17 | `minAxisType="group"`, blank cells as zero, 20 to 80 on `Elsewhere`, more groups after it | columns on an axis from 0, and the x axis |
| J17 | the same, 20 to 80 in row 17 | columns on an axis from 20, and no x axis |
| K17, L17 | the same over two rows of `Elsewhere`, the second with nothing but `#N/A`, and no x axis asked for | an axis from 0; and an empty cell |
| I18, J18 | `maxAxisType="group"` over −20 to −80, on `Elsewhere` and in row 18 | columns that hang from 0, with the x axis; and from −20, without it |
| K18 | a line with `negative="1"` and no other mark | marks at its two points below zero |
| L18 | `negative="1" high="1"` | those two, and the highest |

**`expected.ir.json`** is the canonical IR of this workbook's page, written by `CfPageTests` and compared
with it in three cultures.

## Excel verdict

**opens.** Excel 16.0.20625 opened these bytes and printed them on 31 December 2026.

## Against Excel's page

Compared on 31 December 2026 with Excel's own export of these bytes: every chart stands where Excel has
it and has the same marks, and the three hosts of row 3 that are empty here are empty there. Drawn at 200
dots per inch, no dot of a chart lies more than two dots away from one of Excel's. Excel prints a picture of so many
dots, and here the marks are lines and rectangles with sharper edges.
