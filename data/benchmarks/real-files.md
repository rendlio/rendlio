# Real workbooks: every page against Excel's page

<!-- Written by tools/real-workbooks/run.ps1 -Publish. Never edited by hand. -->

**44.2 of 100.** That is how alike the pages of 56 real workbooks are to the pages Excel prints of them: the mean over the workbooks of the mean over all pages of each. Excel's own page against itself is 100, an empty sheet is 0, and a page that only one side prints is 0.

Measured on 2026-12-30 with Rendlio Sheets 1.0.2 and Excel 16.0.20625, with the fonts the program brings along. How it is measured, and how to repeat it: [`tools/real-workbooks`](../../tools/real-workbooks/README.md).

| Workbooks | How many | Likeness | Every page alike | As many pages as Excel, on every sheet | Every number and word there |
|---|--:|--:|--:|--:|--:|
| Our own, made in Excel | 15 | 52.1 | 0 | 14 | 11 |
| Public test workbooks with something on them | 41 | 41.4 | 0 | 13 | 12 |
| **Together** | 56 | 44.2 | 0 | 27 | 23 |

| Their pages | How many | Alike | Close | Different | Missing | Too many |
|---|--:|--:|--:|--:|--:|--:|
| Our own, made in Excel | 87 | 0 | 1 | 78 | 8 | 0 |
| Public test workbooks with something on them | 11767 | 272 | 27 | 8816 | 2149 | 503 |
| **Together** | 11854 | 272 | 28 | 8894 | 2157 | 503 |

Alike: 90.0 or more and every word and number on the page. Close: 70.0 or more. Missing: Excel prints the page and we do not. Too many: the other way round. A word is there when the text of the PDF holds it, also when it is cut off on the page. Text that is turned is in no count of words, on either side. Of both, only the likeness knows.

## Beside them, only counted

Excel's templates belong to Microsoft, and private workbooks to their owners. They are measured in the same way, each group by itself, and are in no other number on this page.

| Workbooks | How many | Likeness | Every page alike | As many pages as Excel, on every sheet | Every number and word there |
|---|--:|--:|--:|--:|--:|
| Templates that come with Excel | 7 | 34.2 | 0 | 4 | 5 |
| Templates from Excel's own gallery | 35 | 41.9 | 0 | 27 | 11 |

| Their pages | How many | Alike | Close | Different | Missing | Too many |
|---|--:|--:|--:|--:|--:|--:|
| Templates that come with Excel | 27 | 0 | 0 | 15 | 1 | 11 |
| Templates from Excel's own gallery | 268 | 6 | 39 | 181 | 34 | 8 |

## Where the first difference belongs

What a person names first who looks at both pages, counted over the workbooks that may be named.

| Part | Workbooks |
|---|--:|
| column widths and row heights | 29 |
| conditional formatting | 8 |
| table and pivot styles | 6 |
| page breaks and page setup | 4 |
| charts | 3 |
| cell formats | 2 |
| shapes and controls | 2 |
| text in cells | 2 |

## Our own workbooks, worst first

| Workbook | Likeness | Pages: Excel, ours | Words: missing, extra | What is different first |
|---|--:|--:|--:|---|
| `price-list` | 32.7 | 33, 25 | 264, 24 | Page breaks set by hand are left out on a sheet fitted to one page wide: the groups run into each other, 25 pages instead of 33 |
| `invoice` | 42.8 | 1, 1 | 0, 0 | The table of positions has no header band, no stripes and no borders |
| `project-plan` | 43.6 | 2, 2 | 0, 0 | The bars, the weekends and the red line for the day are missing |
| `survey` | 47.9 | 5, 5 | 64, 0 | The chart is empty: stacked bars are not drawn (seen at 43.7, look again) |
| `stock-list` | 50.5 | 3, 3 | 0, 0 | The table has no header band, no stripes and no borders |
| `school-timetable-de` | 52.5 | 4, 4 | 0, 0 | The timetable is smaller: the columns are narrower, and the page is fitted to them |
| `loan-plan-fr` | 52.8 | 5, 5 | 0, 0 | Every twelfth line has no blue band and is not bold |
| `sales-report` | 53.6 | 11, 11 | 18, 2 | The pie chart is missing |
| `meeting-minutes` | 54.3 | 2, 2 | 0, 0 | The font is a wider one than Garamond, so the lines of the items break elsewhere and the rows are taller |
| `wall-plan` | 54.3 | 1, 1 | 0, 0 | Weekends, holidays and duties have no colour |
| `registration-form` | 56.6 | 1, 1 | 57, 0 | The check boxes are missing |
| `profit-and-loss-de` | 57.3 | 3, 3 | 0, 0 | The lines between the rows are grey dots; Excel prints them solid and black |
| `yearly-budget` | 58.5 | 13, 13 | 0, 0 | The colour scale in the last line of the summary is missing |
| `time-sheet` | 59.2 | 2, 2 | 0, 0 | Weekends and holidays are not shaded |
| `technical-data-sheet` | 64.7 | 1, 1 | 0, 0 | The borders of the headings turned by 60 degrees are upright; Excel slants them with the text |

## The public test workbooks with something on them, worst first

| Workbook | Likeness | Pages: Excel, ours | Words: missing, extra | What is different first |
|---|--:|--:|--:|---|
| `PUB-0207` LIBRE_OFFICE-116306-0 | 10.2 | 4156, 3826 | 43358, 38511 | The columns are too narrow: 3,826 pages instead of 4,156 |
| `PUB-0059` 53105 | 13.1 | 1821, 1639 | 0, 0 | The columns are too narrow: 1,639 pages instead of 1,821 |
| `PUB-0008` 45540_form_Footer | 16.6 | 2, 4 | 0, 122 | The columns are too wide here, and the title is cut off at the right edge |
| `PUB-0289` no_drawing_patriarch | 16.6 | 3321, 1714 | 47107, 39923 | The columns are too narrow: another column fits on each page, 1,714 pages instead of 3,321 |
| `PUB-0009` 45540_form_Header | 16.8 | 2, 4 | 0, 122 | The columns are too wide here, and the title is cut off at the right edge |
| `PUB-0255` bug62181 | 20.8 | 550, 974 | 0, 0 | The rows are almost twice as high: 974 pages instead of 550 |
| `PUB-0024` 48539 | 22.3 | 1, 2 | 1, 1 | The red boxes in the column Pass/Fail are missing (seen at 18.9, look again) |
| `PUB-0050` 51710 | 30.6 | 48, 50 | 0, 0 | The rows are too high and the columns too narrow: two rows fewer on page 1 |
| `PUB-0213` NumberFormatTests | 30.9 | 14, 8 | 699, 0 | The row numbers and column letters are not printed |
| `PUB-0105` 56702 | 33.1 | 11, 11 | 0, 0 | The columns are too narrow |
| `PUB-0111` 57181 | 33.9 | 84, 85 | 279, 174 | The columns are too narrow, and one more is on page 1 |
| `PUB-0225` StructuredRefs-lots-with-lookups | 33.9 | 281, 311 | 3, 118 | The columns are too narrow, and the page fitted to them is larger (seen at 33.9, look again) |
| `PUB-0191` Excel_file_with_trash_item | 34.1 | 30, 32 | 0, 0 | The columns are too narrow |
| `PUB-0006` 45540_classic_Footer | 36.4 | 11, 12 | 75, 11 | The columns are too narrow, so the centred page begins further right |
| `PUB-0007` 45540_classic_Header | 37.1 | 11, 12 | 75, 11 | The columns are too narrow, so the centred page begins further right |
| `PUB-0208` LIBRE_OFFICE-128382-0 | 37.7 | 5, 4 | 94, 33 | The table has no stripes |
| `PUB-0010` 45544 | 38.8 | 10, 10 | 77, 10 | The columns are too narrow, so the centred page begins further right |
| `PUB-0100` 56644 | 40.8 | 5, 6 | 4, 4 | The columns are too narrow, and one more is on page 1 |
| `PUB-0212` NumberFormatApproxTests | 40.8 | 8, 7 | 617, 306 | The row numbers and column letters are not printed |
| `PUB-0210` NewStyleConditionalFormattings | 41.5 | 3, 3 | 0, 0 | None of the colours, bars and icons is there (seen at 31.9, look again) |
| `PUB-0198` FormulaEvalTestData_Copy | 42.3 | 116, 122 | 248, 247 | The columns are too narrow, and one more is on page 1 |
| `PUB-0133` 58896 | 42.5 | 108, 108 | 7, 0 | The columns are too narrow: page 1 shows words that Excel prints on the next page |
| `PUB-0148` 60512 | 42.6 | 4, 4 | 2, 16 | The columns are too narrow, and one more is on page 1 |
| `PUB-0181` DataTableCities | 43.6 | 4, 4 | 15, 0 | The scatter chart is missing |
| `PUB-0175` CVLKRA-KYC_Download_File_Structure_V3.1 | 44.0 | 67, 63 | 334, 295 | The columns are too narrow |
| `PUB-0176` ConditionalFormattingSamples | 44.6 | 36, 38 | 49, 42 | The blue box with soft edges behind the title is missing (seen at 44.1, look again) |
| `PUB-0287` mv-calculator-final-2-20-2013 | 44.8 | 84, 82 | 322, 33 | The columns are too narrow, and the last sheet has two pages fewer |
| `PUB-0011` 46535 | 47.6 | 45, 47 | 0, 0 | The first sheet is printed in full size; Excel shrinks it until it fits the page |
| `PUB-0238` WithChartSheet | 48.8 | 9, 8 | 31, 0 | The pivot tables have no bands and no bold totals |
| `PUB-0029` 49156 | 53.0 | 2, 2 | 30, 0 | The right edge of the frames round merged cells is missing |
| `PUB-0172` AverageTaxRates | 53.1 | 3, 3 | 0, 0 | The rows are too high and the columns too narrow, so the centred page begins elsewhere |
| `PUB-0020` 47813 | 53.2 | 17, 16 | 985, 976 | The rows are too low, and one more line is on page 1 |
| `PUB-0226` Tables | 54.0 | 12, 12 | 0, 0 | The rows are too high and the columns too narrow, so the centred page begins elsewhere |
| `PUB-0271` clusterfuzz-testcase-minimized-POIXSSFFuzzer-5937385319563264 | 54.0 | 12, 12 | 0, 0 | The rows are too high and the columns too narrow, so the centred page begins elsewhere |
| `PUB-0188` ExcelPivotTableSample | 54.5 | 3, 3 | 0, 0 | The table has no header band and no stripes |
| `PUB-0117` 57523 | 57.1 | 27, 24 | 89, 542 | The columns are too narrow, and one more is on page 2 |
| `PUB-0261` bug66675 | 58.0 | 40, 44 | 0, 75 | The rows are too high, and the columns too narrow |
| `PUB-0069` 54288-ref | 61.7 | 14, 14 | 10, 10 | The columns are too narrow |
| `PUB-0070` 54288 | 61.7 | 14, 14 | 10, 10 | The columns are too narrow |
| `PUB-0331` cf-gap-rules-multisheet | 70.0 | 3, 3 | 0, 0 | The green and red cells are missing (seen at 61.1, look again) |
| `PUB-0279` dataValidationTableRange | 79.4 | 270, 281 | 73, 40 | The table has no header band, no stripes and no borders |

## Left out

They belong here by their size, and Excel does not print them.

- `PUB-0002` 123233_charts: Excel does not open it
- `PUB-0168` 65016: Excel does not open it
- `PUB-0270` clone_sheet: Excel does not open it

## Every page

Sheet by sheet, with the likeness of its pages; following pages of one kind are one entry.

**`invoice`**

- Invoice: page 1 different (42.8)

**`loan-plan-fr`**

- Prêt: pages 1-4 different (44.6 to 63.1)
- Par année: page 1 different (36.0)

**`meeting-minutes`**

- Minutes: pages 1-2 different (49.5 to 59.1)

**`price-list`**

- Cover: page 1 different (36.3)
- Price list: pages 1-24 different (7.1 to 57.3); pages 25-32 missing

**`profit-and-loss-de`**

- GuV: page 1 different (63.5)
- Bilanz: page 1 different (60.5)
- Erläuterungen: page 1 different (47.8)

**`project-plan`**

- Plan: page 1 different (31.1)
- Risks: page 1 different (56.0)

**`registration-form`**

- Registration: page 1 different (56.6)

**`sales-report`**

- Report: page 1 different (62.9)
- Data: pages 1-8 different (33.0 to 59.1)
- Pivot: pages 1-2 different (36.6 to 45.6)

**`school-timetable-de`**

- Klasse 7a: page 1 different (52.6)
- Klasse 8b: page 1 different (52.2)
- Klasse 9c: page 1 different (52.2)
- Termine: page 1 different (53.0)

**`stock-list`**

- Stock: pages 1-2 different (55.2 to 58.1)
- By place: page 1 different (38.2)

**`survey`**

- Results: page 1 different (48.3)
- Answers: pages 1-4 different (44.0 to 51.7)

**`technical-data-sheet`**

- GP 40: page 1 different (64.7)

**`time-sheet`**

- October: page 1 different (57.8)
- November: page 1 different (60.6)

**`wall-plan`**

- Year 2027: page 1 different (54.3)

**`yearly-budget`**

- Summary: page 1 close (73.7)
- January: page 1 different (57.3)
- February: page 1 different (57.4)
- March: page 1 different (57.0)
- April: page 1 different (57.2)
- May: page 1 different (57.2)
- June: page 1 different (57.1)
- July: page 1 different (57.0)
- August: page 1 different (57.5)
- September: page 1 different (57.5)
- October: page 1 different (57.5)
- November: page 1 different (57.5)
- December: page 1 different (56.4)

**`PUB-0006`**

- Profile of Class: pages 1-2 different (34.4 to 52.4); page 3 close (81.3); page 4 too many
- Hires by Function: page 1 different (55.2)
- Top Six Functions: pages 1-2 different (15.5 to 40.2)
- Hires by Industry: page 1 different (61.1)
- Top Five Industries: page 1 different (33.6); page 2 too many
- Hires by Location: page 1 different (47.5); page 2 missing
- Job Source: page 1 different (52.5)

**`PUB-0007`**

- Profile of Class: pages 1-2 different (36.4 to 52.5); page 3 close (87.9); page 4 too many
- Hires by Function: page 1 different (55.2)
- Top Six Functions: pages 1-2 different (15.5 to 40.2)
- Hires by Industry: page 1 different (61.1)
- Top Five Industries: page 1 different (33.6); page 2 too many
- Hires by Location: page 1 different (47.5); page 2 missing
- Job Source: page 1 different (52.5)

**`PUB-0008`**

- Application Form (CEP): pages 1-2 different (25.4 to 41.0); pages 3-4 too many

**`PUB-0009`**

- Application Form (CEP): pages 1-2 different (25.8 to 41.4); pages 3-4 too many

**`PUB-0010`**

- Profile of Class: pages 1-2 different (52.0 to 68.7)
- Hires by Function: page 1 different (55.2)
- Top Six Functions: pages 1-2 different (15.5 to 40.2)
- Hires by Industry: page 1 different (61.1)
- Top Five Industries: page 1 different (33.6); page 2 too many
- Hires by Location: page 1 different (47.5); page 2 missing
- Job Source: page 1 different (52.5)

**`PUB-0011`**

- Test: page 1 different (19.4)
- CodeLists: pages 1-44 different (37.1 to 55.6); pages 45-46 too many

**`PUB-0020`**

- Numbers: pages 1-15 different (44.0 to 58.9)
- Chart: page 1 missing
- SomeJunk: page 1 different (69.2)

**`PUB-0024`**

- Instance1: page 1 different (44.6); page 2 too many

**`PUB-0029`**

- 1: pages 1-2 different (48.1 to 57.9)

**`PUB-0050`**

- Sheet1: pages 1-48 different (15.6 to 44.3); pages 49-50 too many

**`PUB-0059`**

- Sheet1: pages 1-1639 different (14.5 to 34.4); pages 1640-1821 missing

**`PUB-0069`**

- MIDCON-PJM: pages 1-6 different (49.7 to 65.4)
- SOCO-ENT: page 1 different (68.5); page 2 close (74.4); page 3 different (68.2); page 4 close (70.5); pages 5-6 different (49.0 to 50.4)
- Midmarks: pages 1-2 different (65.9 to 66.0)

**`PUB-0070`**

- MIDCON-PJM: pages 1-6 different (49.7 to 65.4)
- SOCO-ENT: page 1 different (68.5); page 2 close (74.4); page 3 different (68.2); page 4 close (70.5); pages 5-6 different (49.0 to 50.4)
- Midmarks: pages 1-2 different (65.9 to 66.0)

**`PUB-0100`**

- samplelist: pages 1-2 different (44.6 to 52.6)
- lists: pages 1-3 different (45.8 to 54.8); page 4 too many

**`PUB-0105`**

- Sheet1: pages 1-11 different (14.6 to 35.7)

**`PUB-0111`**

- General: pages 1-74 different (0.0 to 48.9); pages 75-78 too many
- Detailed_report: pages 1-6 different (50.0 to 69.4)
- Summary_report: page 1 different (66.0); page 2 missing
- Detailed_graph: page 1 missing
- Summary_graph: page 1 missing

**`PUB-0117`**

- Node Master: pages 1-3 close (75.3 to 80.3); page 4 different (65.8); page 5 close (76.8); page 6 different (62.5); page 7 missing
- Attribute Master: page 1 different (69.4); page 2 close (73.2); pages 3-4 different (58.9 to 59.5); pages 5-6 close (71.7 to 76.4); pages 7-18 different (47.4 to 66.7); pages 19-20 missing

**`PUB-0133`**

- Sheet0: pages 1-75 different (17.9 to 63.6); page 76 alike (100.0); pages 77-78 different (33.5 to 36.5); page 79 alike (100.0); pages 80-81 different (33.2 to 39.0); page 82 alike (100.0); pages 83-84 different (33.3 to 39.7); page 85 alike (100.0); pages 86-87 different (34.0 to 37.7); page 88 alike (100.0); pages 89-90 different (31.7 to 37.2); page 91 alike (100.0); pages 92-93 different (33.0 to 40.1); page 94 alike (100.0); pages 95-96 different (32.1 to 37.9); page 97 alike (100.0); pages 98-99 different (31.6 to 36.7); page 100 alike (100.0); pages 101-102 different (30.7 to 36.9); page 103 alike (100.0); pages 104-105 different (21.5 to 37.9); pages 106-107 alike (100.0); page 108 different (24.1)

**`PUB-0148`**

- Distribution Rome: pages 1-4 different (38.8 to 47.9)

**`PUB-0172`**

- Avgtxfull: page 1 different (52.8)
- Avgtxmod: page 1 different (53.5)
- Avgselemp: page 1 different (53.0)

**`PUB-0175`**

- KYC HEADER: page 1 different (67.1)
- KYC: pages 1-19 different (24.8 to 43.0); pages 20-21 too many
- ADDL INFO: page 1 different (63.4)
- KYC TRAILER: page 1 close (75.0)
- KYC Update Type: page 1 different (66.9)
- Addtl KYC Update Type: page 1 different (68.9)
- Entity Type: page 1 close (77.4)
- Document & EXEMPTED &  PAN COPY: page 1 different (69.9)
- IPV Status: page 1 different (60.0); page 2 missing
- Identity Proof: page 1 different (62.5); page 2 missing
- Address Proof: page 1 different (56.2)
- Gender: page 1 close (79.9)
- Marital Status: page 1 close (80.3)
- Exempt Category: pages 1-2 different (60.2 to 60.8)
- Company Type: pages 1-2 different (35.2 to 58.0)
- Nationality: page 1 close (80.0)
- Residential Status: pages 1-2 close (70.9 to 75.1)
- NRI Residential Status Proof: page 1 close (74.6)
- Occupation: pages 1-2 different (59.6 to 62.9)
- Income Slab: page 1 different (54.6)
- PEP Status: page 1 different (55.3); page 2 missing
- KYC Status: page 1 different (57.2); page 2 missing
- Rejection Reasons: pages 1-6 different (41.9 to 58.9); pages 7-9 missing
- Relationship Status: page 1 different (61.8)
- Document submission Details: page 1 close (71.8)
- State Master: page 1 different (53.7)
- Country Master: pages 1-5 different (47.2 to 49.8); page 6 too many
- Dump Type: page 1 close (73.6)
- KYC_MODE: page 1 different (47.9)

**`PUB-0176`**

- Home: pages 1-2 different (53.7 to 56.3)
- Products1: page 1 different (59.8)
- Products2: page 1 different (60.2)
- Book tour: page 1 different (58.6)
- Grades: pages 1-2 different (42.6 to 50.7)
- Customers1: pages 1-2 different (45.7 to 46.7)
- Quarters: pages 1-6 different (50.7 to 61.0)
- Bike rating: pages 1-2 different (45.9 to 47.5)
- FY months: pages 1-2 different (11.7 to 55.6)
- Regional sales: pages 1-2 different (44.6 to 51.6)
- Regional sales2: pages 1-2 different (44.6 to 51.9)
- Regional sales3: pages 1-2 different (44.6 to 51.8)
- Mountains: page 1 different (59.8); page 2 missing
- Category sales: page 1 different (59.8)
- Banded rows: pages 1-2 different (47.9 to 59.6)
- Compare to totals: pages 1-3 different (7.5 to 54.4); pages 4-6 too many
- Products3: page 1 different (59.1)
- Customers2: pages 1-2 different (45.4 to 53.1)

**`PUB-0181`**

- Formula: page 1 different (47.1)
- Table: pages 1-2 different (40.3 to 46.2)
- PivotTable: page 1 different (40.6)

**`PUB-0188`**

- Tabelle1: page 1 different (47.4)
- Tabelle2: page 1 different (55.7)
- Tabelle3: page 1 different (60.5)

**`PUB-0191`**

- Teams: pages 1-30 different (12.0 to 50.6); pages 31-32 too many

**`PUB-0198`**

- EverythingTests: pages 1-40 different (0.0 to 41.7); page 41 alike (100.0); pages 42-60 different (0.0 to 21.3); pages 61-65 alike (100.0); page 66 different (0.0); page 67 alike (100.0); page 68 different (0.0); pages 69-70 alike (100.0); pages 71-73 different (0.0); pages 74-77 alike (100.0); page 78 different (0.0); page 79 alike (100.0); pages 80-81 different (0.0); page 82 alike (100.0); page 83 different (0.0); page 84 alike (100.0); page 85 different (0.0); pages 86-87 alike (100.0); page 88 different (0.0); pages 89-109 alike (100.0); pages 110-116 too many
- FinanceLibTests: pages 1-3 different (37.1 to 45.4); page 4 missing
- StatsLibTests: pages 1-2 different (31.6 to 50.7)
- misc: page 1 different (58.2)

**`PUB-0207`**

- Documents Per Project: pages 1-3822 different (0.0 to 50.3); pages 3823-4152 missing
- Documents Analysis: pages 1-4 different (21.4 to 35.6)

**`PUB-0208`**

- Basic features: pages 1-2 different (33.6 to 47.9)
- Advanced features: pages 1-2 different (52.3 to 54.6); page 3 missing

**`PUB-0210`**

- CF: pages 1-3 different (35.8 to 49.4)

**`PUB-0212`**

- Flags: page 1 different (31.5)
- Tests: pages 1-6 different (39.3 to 51.6); page 7 missing

**`PUB-0213`**

- Flags: page 1 different (44.4)
- Tests: pages 1-7 different (52.6 to 56.8); pages 8-13 missing

**`PUB-0225`**

- Profile: page 1 different (54.7)
- List: pages 1-2 different (53.1 to 60.7)
- Query: pages 1-243 different (8.0 to 47.9); pages 244-255 too many
- dropdowns: pages 1-2 different (49.6 to 50.0)
- query2: pages 1-33 different (16.8 to 42.5); pages 34-51 too many

**`PUB-0226`**

- Exp1: page 1 different (53.8)
- Exp2 (2): page 1 different (53.9)
- Exp3 (2): page 1 different (54.8)
- Exp4: page 1 different (49.7)
- Exp5: page 1 different (55.0)
- Exp6 (2): page 1 different (57.0)
- Exp7 (2): page 1 different (57.2)
- Exp8: page 1 different (50.6)
- Exp9: page 1 different (52.9)
- Exp10 (2): page 1 different (51.5)
- Exp11 (2): page 1 different (50.9)
- Exp12: page 1 different (60.9)

**`PUB-0238`**

- Sheet1: page 1 different (56.5)
- Sheet6: pages 1-2 different (47.5 to 58.4)
- Sheet5: pages 1-2 different (48.7 to 63.1)
- Sheet4: page 1 different (45.4)
- Sheet3: page 1 different (58.6)
- Sheet2: page 1 different (61.3)
- Chart2: page 1 missing

**`PUB-0255`**

- List 2: pages 1-550 different (4.8 to 68.8); pages 551-974 too many

**`PUB-0261`**

- WGT-D01 By Production Day: pages 1-13 different (2.1 to 47.4); pages 14-24 alike (92.8); pages 25-26 too many
- WGT-D01 by Nomination Point: pages 1-9 different (2.4 to 47.2); pages 10-16 alike (92.8); pages 17-18 too many

**`PUB-0271`**

- Exp1: page 1 different (53.8)
- Exp2 (2): page 1 different (53.9)
- Exp3 (2): page 1 different (54.8)
- Exp4: page 1 different (49.7)
- Exp5: page 1 different (55.0)
- Exp6 (2): page 1 different (57.0)
- Exp7 (2): page 1 different (57.2)
- Exp8: page 1 different (50.6)
- Exp9: page 1 different (52.9)
- Exp10 (2): page 1 different (51.5)
- Exp11 (2): page 1 different (50.9)
- Exp12: page 1 different (60.9)

**`PUB-0279`**

- County Ranking: page 1 different (46.5)
- xdropdown: pages 1-71 different (0.0 to 47.5); pages 72-134 alike (100.0); page 135 different (0.0); pages 136-140 alike (100.0); page 141 different (0.0); pages 142-201 alike (100.0); page 202 different (0.0); pages 203-210 alike (100.0); page 211 different (0.0); pages 212-268 alike (100.0); page 269 different (0.0); pages 270-280 too many

**`PUB-0287`**

- User Guide: page 1 different (0.0); page 2 close (100.0); pages 3-4 different (0.0); page 5 close (75.2); pages 6-8 different (39.5 to 63.5)
- MV Calculator: pages 1-3 different (53.5 to 64.6); page 4 alike (100.0); page 5 different (33.3); page 6 alike (100.0)
- MV Cont. Table - Medical: pages 1-26 different (21.2 to 44.8)
- MV Cont. Table - Rx Only: pages 1-4 different (40.2 to 45.0); pages 5-12 alike (100.0)
- MV Cont. Table - Combined: pages 1-30 different (3.1 to 52.6); pages 31-32 missing

**`PUB-0289`**

- Лист 1: pages 1-1714 different (17.4 to 52.6); pages 1715-3321 missing

**`PUB-0331`**

- Text: page 1 close (71.6)
- Numbers: page 1 close (71.3)
- Dates: page 1 different (67.1)
