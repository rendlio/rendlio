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

## The hard ones

Twenty-one more, whose names begin with `edge-`: each brings many of Excel's rarer sides together in one document.
They are not in this folder, because they are large;
[`tools/real-workbooks`](../../../tools/real-workbooks/README.md#the-hard-workbooks) says where they are, and they have a
number of their own. They are ours like the others, and invented like them.

Two of them no Excel would write, so a script writes the file itself and Excel only opens and prints it:
`edge-bare-weighbridge` and `edge-program-laboratory` ([`tools/real-workbooks/raw`](../../../tools/real-workbooks/raw)).
`edge-airport-handbook` is made in Excel and gets its reading aids from a script there.

| Workbook | What it is | What is in it |
|---|---|---|
| `edge-airport-handbook` | The handbook of an airport | seventeen languages, turned and stacked text, a right-to-left page, reading aids, text that does not fit |
| `edge-annual-report` | A yearly report of twenty sheets | a chart sheet, waterfall, doughnut and radar, pivot tables, notes at the end, black and white |
| `edge-bank-ledger` | The ledger of a bank | 67 number formats on one sheet and 33 for days and hours on the next, General in every width, folded groups, printed gridlines |
| `edge-bare-weighbridge` | The list of a weighbridge, written by a program | no theme, few parts, no results of formulas |
| `edge-controlling` | The quarter of a chain of bakeries | waterfall, treemap, sunburst, histogram, Pareto, box and funnel charts, printed gridlines |
| `edge-customs-form` | A customs declaration | every border, pattern, gradient and theme tint, own palette, the widest and highest cells |
| `edge-dashboard` | The control room of a tram company | slicers, a timeline, a pivot chart, sparklines with shared scales, a doughnut as a gauge, 240 trips |
| `edge-ferry-sales` | The year of a ferry line | seven pivot tables on one list of 960 tickets, grouped dates, page breaks by item, rules bound to a pivot |
| `edge-inventory` | The stock of a boat repair shop | seventeen tables in as many styles, filters, form controls, check boxes in cells, notes at the end |
| `edge-lab-protocol-1904` | A laboratory protocol | the calendar that begins in 1904, long times, scientific numbers, a chart over time |
| `edge-last-cell` | A duty list of one page | a word in the very last cell of the sheet |
| `edge-loan-and-cover` | An offer for a loan and a life cover | LET, LAMBDA, spilled lists, a what-if table, every error value |
| `edge-machine-manual` | The manual of a filling machine | a flow chart, connectors, groups, WordArt, text boxes with columns, turned and cut pictures |
| `edge-meter-round` | The rounds of 1,300 water meters | 45,000 cells, breaks by hand with one page across, merged pairs at page ends |
| `edge-port-week` | The week of a harbour | bars across pages, closed groups, columns 255 wide and nearly none, a list from row 40000 |
| `edge-program-laboratory` | A laboratory's export, written by a program | days from 1904, seventeen digits, colours in every notation, control characters |
| `edge-risk-register` | A register of risks | every kind of conditional formatting, all icon sets and bars, a table with a total row |
| `edge-site-report` | The report of a quarry | charts in three dimensions, surfaces, picture and pattern fills, three chart sheets |
| `edge-tender` | The tender for a footbridge | eighteen sheets that each print another way: breaks, title rows and columns, headings, draft, black and white |
| `edge-waterworks-year` | The annual report of a waterworks | fourteen charts under repeated titles, second axes, dates on axes, trend lines, error bars, breaks by hand |
| `edge-weather-and-market` | The weekly bulletin of a harbour | radar, doughnut, pie of pie, four stock charts, bubbles, every marker |

## Both verbs

`yearly-budget` and `survey`: `rendlio sheets diagnose` answers **exit 2** where a conversion answers **exit 1**, and
that is stated rather than accidental (FS-09 §5). The one has a clustered column chart in its summary, the other
stacked bars. A conversion draws them; a
diagnose lays nothing out, offers the chart to no renderer and keeps FS-05 §12's sentence, which is "not
supported". `tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` holds the difference and fails when it is gone.
