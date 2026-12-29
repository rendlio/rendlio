# Real workbooks

Whole workbooks as an office makes them, each with the PDF Excel prints of it. The other folders here hold
one question each, in a handful of cells; these say whether a file somebody works with comes out right.

They were made in desktop Excel, through its own object model, by the scripts in
[`tools/real-workbooks/books`](../../../tools/real-workbooks/books). They are ours. Every name, address,
number and account in them is invented.

| Workbook | What it is | What is in it |
|---|---|---|
| `invoice` | An invoice | a logo, a table, discount and VAT, a footer |
| `loan-plan-fr` | A loan over 15 years, French | 180 lines of formulas, repeated titles, a chart by year |
| `meeting-minutes` | Minutes of a meeting | long wrapped text, bold words inside cells, tasks |
| `price-list` | A price list | a cover and 24 groups that each begin on a new page, repeated titles, page numbers |
| `profit-and-loss-de` | Profit and loss, balance sheet and notes, German | two years side by side, euros, justified text |
| `project-plan` | A project plan | bars, weekends and the reporting day from conditional formatting, A3 |
| `registration-form` | A form | check boxes that are controls, boxes for single letters, a thick frame |
| `sales-report` | A sales report | columns, lines and a pie, two pivot tables, 420 rows of data |
| `school-timetable-de` | The timetable of three classes, German | coloured subjects, merged lessons, German dates |
| `stock-list` | A stock list | a table with filter buttons and stripes, data bars, icons, a bar chart |
| `survey` | A survey | percentages, stacked bars, colour scales, 240 answers |
| `technical-data-sheet` | A data sheet | a photograph, two drawings, merged cells, turned headings |
| `time-sheet` | A time sheet for two months | clock times, a night shift, sums over 24 hours |
| `wall-plan` | A plan of the year for the wall | 365 days on one landscape page of A3 |
| `yearly-budget` | A budget | twelve sheets of formulas, a summary over all of them, a chart |

In each folder:

- `input.xlsx`: the workbook as Excel saved it. Taken out afterwards: the name of the author and the folder,
  which Excel writes into every file; the two dates are fixed.
- `excel.pdf`: Excel's own export of exactly these bytes.
- `excel.json`: their SHA-256, the version of Excel, the day, and the pages of every sheet.

No feature owns one of these, so `gen-features validate` leaves the folder alone. To make one again, or a
new one: `pwsh tools/real-workbooks/make.ps1 -Only invoice` and then `tools/real-workbooks/run.ps1`. It needs
Windows and Excel.

## Both verbs

`yearly-budget`: `rendlio sheets diagnose` answers **exit 2** where a conversion answers **exit 1**, and that is
stated rather than accidental (FS-09 §5). Its summary has a clustered column chart. A conversion draws it; a
diagnose lays nothing out, offers the chart to no renderer and keeps FS-05 §12's sentence, which is "not
supported". `tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` holds the difference and fails when it is gone.
