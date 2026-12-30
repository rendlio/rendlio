# Real workbooks: every page against Excel's page

<!-- Written by tools/real-workbooks/run.ps1 -Publish. Never edited by hand. -->

**84.1 of 100.** That is how alike the pages of 56 real workbooks are to the pages Excel prints of them: the mean over the workbooks of the mean over all pages of each. Excel's own page against itself is 100, an empty sheet is 0, and a page that only one side prints is 0.

Measured on 2026-12-31 with Rendlio Sheets 1.0.2 and Excel 16.0.20625, with the fonts the program brings along and without its formula library, so what a rule with a formula paints is missing here. State of the source: `226d6adea039e5f90a215baae1c58a96299b13c4` ([what that is](schema.md#the-state)). How it is measured, and how to repeat it: [`tools/real-workbooks`](../../tools/real-workbooks/README.md).

| Workbooks | How many | Likeness | Every page alike | As many pages as Excel, on every sheet | Every number and word there |
|---|--:|--:|--:|--:|--:|
| Our own, made in Excel | 15 | 84.8 | 2 | 15 | 11 |
| Public test workbooks with something on them | 41 | 83.8 | 12 | 27 | 17 |
| **Together** | 56 | 84.1 | 14 | 42 | 28 |

| Their pages | How many | Alike | Close | Different | Missing | Too many |
|---|--:|--:|--:|--:|--:|--:|
| Our own, made in Excel | 87 | 52 | 24 | 11 | 0 | 0 |
| Public test workbooks with something on them | 11363 | 9108 | 1778 | 361 | 17 | 99 |
| **Together** | 11450 | 9160 | 1802 | 372 | 17 | 99 |

Alike: 90.0 or more and every word and number on the page. Close: 70.0 or more. Missing: Excel prints the page and we do not. Too many: the other way round. A word is there when the text of the PDF holds it, also when it is cut off on the page. Text that is turned is in no count of words, on either side. Of both, only the likeness knows.

## Beside them, only counted

Excel's templates belong to Microsoft, and private workbooks to their owners. They are measured in the same way, each group by itself, and are in no other number on this page.

| Workbooks | How many | Likeness | Every page alike | As many pages as Excel, on every sheet | Every number and word there |
|---|--:|--:|--:|--:|--:|
| Templates that come with Excel | 7 | 53.8 | 1 | 5 | 5 |
| Templates from Excel's own gallery | 35 | 65.2 | 2 | 29 | 16 |

| Their pages | How many | Alike | Close | Different | Missing | Too many |
|---|--:|--:|--:|--:|--:|--:|
| Templates that come with Excel | 26 | 7 | 4 | 4 | 1 | 10 |
| Templates from Excel's own gallery | 272 | 63 | 125 | 63 | 9 | 12 |

## Where the first difference belongs

What a person names first who looks at both pages, counted over the workbooks that may be named.

| Part | Workbooks |
|---|--:|
| column widths and row heights | 22 |
| table and pivot styles | 6 |
| conditional formatting | 4 |
| page breaks and page setup | 4 |
| charts | 3 |
| shapes and controls | 2 |
| text in cells | 1 |

## Our own workbooks, worst first

| Workbook | Likeness | Pages: Excel, ours | Words: missing, extra | What is different first |
|---|--:|--:|--:|---|
| `project-plan` | 65.7 | 2, 2 | 0, 0 | The bars of the plan, the weekends and the red line for the day are missing (seen at 46.4, look again) |
| `stock-list` | 70.8 | 3, 3 | 0, 0 | The table has no header band, no stripes and no borders (seen at 48.5, look again) |
| `sales-report` | 72.6 | 11, 11 | 4, 24 | The pie chart is missing (seen at 53.6, look again) |
| `loan-plan-fr` | 78.4 | 5, 5 | 9, 10 | Every twelfth line has no blue band and is not bold (seen at 52.8, look again) |
| `invoice` | 79.2 | 1, 1 | 0, 0 | The table of positions has no header band, no stripes and no borders (seen at 42.8, look again) |
| `price-list` | 86.0 | 33, 33 | 0, 0 | Page breaks set by hand are left out on a sheet fitted to one page wide: the groups run into each other, 25 pages instead of 33 (seen at 32.7, look again) |
| `profit-and-loss-de` | 86.3 | 3, 3 | 0, 0 | The columns are too narrow: the last letter of the longest line is cut off (seen at 57.8, look again) |
| `meeting-minutes` | 88.7 | 2, 2 | 0, 0 | The font is a wider one than Garamond, so the lines of the items break elsewhere and the rows are taller (seen at 54.3, look again) |
| `survey` | 89.7 | 5, 5 | 30, 0 | The chart is empty: stacked bars are not drawn (seen at 47.9, look again) |
| `wall-plan` | 89.7 | 1, 1 | 0, 0 | Weekends, holidays and duties have no colour (seen at 57.9, look again) |
| `time-sheet` | 89.9 | 2, 2 | 0, 0 | Weekends and holidays are not shaded (seen at 59.2, look again) |
| `school-timetable-de` | 90.2 | 4, 4 | 0, 0 | The timetable is smaller: the columns are narrower, and the page is fitted to them (seen at 52.5, look again) |
| `registration-form` | 94.2 | 1, 1 | 57, 0 | The check boxes are missing (seen at 56.6, look again) |
| `technical-data-sheet` | 94.2 | 1, 1 | 0, 0 | nothing |
| `yearly-budget` | 95.8 | 13, 13 | 0, 0 | nothing |

## The public test workbooks with something on them, worst first

| Workbook | Likeness | Pages: Excel, ours | Words: missing, extra | What is different first |
|---|--:|--:|--:|---|
| `PUB-0213` NumberFormatTests | 34.9 | 14, 8 | 699, 0 | The row numbers and column letters are not printed (seen at 30.9, look again) |
| `PUB-0212` NumberFormatApproxTests | 48.5 | 8, 7 | 586, 285 | The row numbers and column letters are not printed (seen at 40.8, look again) |
| `PUB-0111` 57181 | 56.4 | 84, 92 | 277, 194 | The columns are too narrow, and one more is on page 1 (seen at 33.9, look again) |
| `PUB-0225` StructuredRefs-lots-with-lookups | 60.1 | 281, 296 | 0, 114 | The columns are too narrow, and the page fitted to them is larger (seen at 33.9, look again) |
| `PUB-0006` 45540_classic_Footer | 64.6 | 11, 11 | 65, 26 | The columns are too narrow, so the centred page begins further right (seen at 36.6, look again) |
| `PUB-0007` 45540_classic_Header | 65.3 | 11, 11 | 65, 26 | The columns are too narrow, so the centred page begins further right (seen at 37.2, look again) |
| `PUB-0020` 47813 | 66.6 | 17, 16 | 9, 0 | The rows are too low, and one more line is on page 1 (seen at 53.2, look again) |
| `PUB-0010` 45544 | 67.3 | 10, 9 | 67, 25 | The columns are too narrow, so the centred page begins further right (seen at 38.9, look again) |
| `PUB-0188` ExcelPivotTableSample | 72.2 | 3, 3 | 0, 0 | The table has no header band and no stripes (seen at 54.5, look again) |
| `PUB-0279` dataValidationTableRange | 74.3 | 270, 336 | 40, 40 | The table has no header band, no stripes and no borders (seen at 79.4, look again) |
| `PUB-0238` WithChartSheet | 76.3 | 9, 8 | 31, 0 | The pivot tables have no bands and no bold totals (seen at 48.8, look again) |
| `PUB-0100` 56644 | 78.1 | 5, 6 | 4, 4 | The columns are too narrow, and one more is on page 1 (seen at 40.8, look again) |
| `PUB-0208` LIBRE_OFFICE-128382-0 | 80.0 | 5, 5 | 55, 36 | The table has no stripes (seen at 37.6, look again) |
| `PUB-0175` CVLKRA-KYC_Download_File_Structure_V3.1 | 80.9 | 67, 65 | 76, 124 | The columns are too narrow (seen at 44.0, look again) |
| `PUB-0181` DataTableCities | 83.5 | 4, 4 | 0, 0 | The scatter chart is missing (seen at 43.6, look again) |
| `PUB-0176` ConditionalFormattingSamples | 84.3 | 36, 37 | 28, 28 | The blue box with soft edges behind the title is missing (seen at 44.6, look again) |
| `PUB-0261` bug66675 | 87.0 | 40, 40 | 0, 1 | The rows are too high, and the columns too narrow (seen at 58.0, look again) |
| `PUB-0210` NewStyleConditionalFormattings | 87.8 | 3, 3 | 0, 0 | The columns are too narrow, so one more of them stands on the first page (seen at 41.5, look again) |
| `PUB-0191` Excel_file_with_trash_item | 88.6 | 30, 30 | 0, 0 | The columns are too narrow (seen at 34.1, look again) |
| `PUB-0148` 60512 | 90.9 | 4, 4 | 0, 18 | The columns are too narrow, and one more is on page 1 (seen at 42.6, look again) |
| `PUB-0133` 58896 | 93.0 | 108, 108 | 0, 0 | nothing |
| `PUB-0059` 53105 | 93.1 | 1821, 1821 | 0, 0 | nothing |
| `PUB-0331` cf-gap-rules-multisheet | 93.1 | 3, 3 | 0, 0 | nothing |
| `PUB-0289` no_drawing_patriarch | 93.2 | 3321, 3321 | 45548, 44798 | The columns are too narrow: another column fits on each page, 1,714 pages instead of 3,321 (seen at 16.5, look again) |
| `PUB-0105` 56702 | 93.3 | 11, 11 | 0, 0 | nothing |
| `PUB-0008` 45540_form_Footer | 93.8 | 2, 2 | 0, 0 | nothing |
| `PUB-0198` FormulaEvalTestData_Copy | 94.0 | 116, 119 | 12, 13 | The columns are too narrow, and one more is on page 1 (seen at 42.3, look again) |
| `PUB-0009` 45540_form_Header | 94.2 | 2, 2 | 0, 0 | nothing |
| `PUB-0207` LIBRE_OFFICE-116306-0 | 94.2 | 4156, 4156 | 21009, 20036 | The columns are too narrow: 3,826 pages instead of 4,156 (seen at 10.2, look again) |
| `PUB-0024` 48539 | 94.4 | 1, 1 | 0, 0 | nothing |
| `PUB-0226` Tables | 94.4 | 12, 12 | 0, 0 | nothing |
| `PUB-0271` clusterfuzz-testcase-minimized-POIXSSFFuzzer-5937385319563264 | 94.4 | 12, 12 | 0, 0 | nothing |
| `PUB-0287` mv-calculator-final-2-20-2013 | 94.9 | 84, 84 | 323, 29 | The columns are too narrow, and the last sheet has two pages fewer (seen at 48.5, look again) |
| `PUB-0050` 51710 | 95.0 | 48, 48 | 0, 0 | nothing |
| `PUB-0172` AverageTaxRates | 95.4 | 3, 3 | 0, 0 | nothing |
| `PUB-0011` 46535 | 95.8 | 45, 45 | 0, 0 | The first sheet is printed in full size; Excel shrinks it until it fits the page (seen at 47.6, look again) |
| `PUB-0029` 49156 | 95.9 | 2, 2 | 30, 0 | The columns are too narrow (seen at 53.7, look again) |
| `PUB-0069` 54288-ref | 96.2 | 14, 14 | 5, 2 | The columns are too narrow (seen at 61.7, look again) |
| `PUB-0070` 54288 | 96.2 | 14, 14 | 5, 2 | The columns are too narrow (seen at 61.7, look again) |
| `PUB-0117` 57523 | 96.6 | 27, 27 | 1, 543 | The columns are too narrow, and one more is on page 2 (seen at 57.1, look again) |
| `PUB-0255` bug62181 | 97.5 | 550, 550 | 0, 0 | nothing |

## Left out

They belong here by their size, and Excel does not print them.

- `PUB-0002` 123233_charts: Excel does not open it
- `PUB-0168` 65016: Excel does not open it
- `PUB-0270` clone_sheet: Excel does not open it

## Every page

Sheet by sheet, with the likeness of its pages; following pages of one kind are one entry.

**`invoice`**

- Invoice: page 1 close (79.2)

**`loan-plan-fr`**

- Prêt: pages 1-3 alike (91.6 to 95.6); page 4 close (79.7)
- Par année: page 1 different (33.6)

**`meeting-minutes`**

- Minutes: page 1 close (85.3); page 2 alike (92.0)

**`price-list`**

- Cover: page 1 close (83.6)
- Price list: pages 1-4 alike (92.4 to 96.1); page 5 different (65.7); page 6 alike (92.7); page 7 different (69.7); pages 8-11 alike (92.2 to 92.6); page 12 different (69.2); pages 13-14 alike (92.3 to 92.5); page 15 close (74.1); pages 16-17 alike (92.9); page 18 close (75.9); pages 19-22 alike (92.1 to 92.7); page 23 different (51.0); page 24 alike (92.8); page 25 different (50.7); page 26 alike (92.6); page 27 close (72.6); pages 28-32 alike (92.2 to 93.2)

**`profit-and-loss-de`**

- GuV: page 1 alike (91.6)
- Bilanz: page 1 alike (91.7)
- Erläuterungen: page 1 close (75.7)

**`project-plan`**

- Plan: page 1 different (37.4)
- Risks: page 1 alike (93.9)

**`registration-form`**

- Registration: page 1 close (94.2)

**`sales-report`**

- Report: page 1 close (87.4)
- Data: pages 1-7 close (72.1 to 72.9); page 8 different (63.6)
- Pivot: page 1 different (69.3); page 2 close (71.3)

**`school-timetable-de`**

- Klasse 7a: page 1 alike (91.1)
- Klasse 8b: page 1 alike (91.1)
- Klasse 9c: page 1 alike (91.2)
- Termine: page 1 close (87.4)

**`stock-list`**

- Stock: pages 1-2 different (68.8 to 69.8)
- By place: page 1 close (73.8)

**`survey`**

- Results: page 1 close (72.8)
- Answers: pages 1-4 alike (93.2 to 95.6)

**`technical-data-sheet`**

- GP 40: page 1 alike (94.2)

**`time-sheet`**

- October: page 1 close (89.8)
- November: page 1 close (89.9)

**`wall-plan`**

- Year 2027: page 1 close (89.7)

**`yearly-budget`**

- Summary: page 1 alike (97.6)
- January: page 1 alike (95.5)
- February: page 1 alike (95.6)
- March: page 1 alike (95.7)
- April: page 1 alike (95.7)
- May: page 1 alike (95.6)
- June: page 1 alike (95.7)
- July: page 1 alike (95.7)
- August: page 1 alike (95.6)
- September: page 1 alike (95.6)
- October: page 1 alike (95.6)
- November: page 1 alike (95.6)
- December: page 1 alike (95.7)

**`PUB-0006`**

- Profile of Class: page 1 alike (90.9); pages 2-3 close (81.3 to 88.7); page 4 too many
- Hires by Function: page 1 close (88.3)
- Top Six Functions: page 1 close (72.6); page 2 missing
- Hires by Industry: page 1 close (92.6)
- Top Five Industries: page 1 different (53.7)
- Hires by Location: page 1 close (85.6); page 2 different (31.4)
- Job Source: page 1 close (89.6)

**`PUB-0007`**

- Profile of Class: pages 1-2 alike (90.5 to 91.1); page 3 close (87.9); page 4 too many
- Hires by Function: page 1 close (88.3)
- Top Six Functions: page 1 close (72.6); page 2 missing
- Hires by Industry: page 1 close (92.6)
- Top Five Industries: page 1 different (53.7)
- Hires by Location: page 1 close (85.6); page 2 different (31.4)
- Job Source: page 1 close (89.6)

**`PUB-0008`**

- Application Form (CEP): pages 1-2 alike (92.6 to 95.0)

**`PUB-0009`**

- Application Form (CEP): pages 1-2 alike (93.0 to 95.3)

**`PUB-0010`**

- Profile of Class: page 1 close (90.8); page 2 different (68.7)
- Hires by Function: page 1 close (88.3)
- Top Six Functions: page 1 close (72.5); page 2 missing
- Hires by Industry: page 1 close (92.6)
- Top Five Industries: page 1 different (53.7)
- Hires by Location: page 1 close (85.6); page 2 different (31.4)
- Job Source: page 1 close (89.6)

**`PUB-0011`**

- Test: page 1 close (82.5)
- CodeLists: pages 1-44 alike (91.0 to 97.1)

**`PUB-0020`**

- Numbers: pages 1-4 close (71.3 to 73.7); pages 5-7 different (68.6 to 69.2); pages 8-11 close (70.9 to 71.7); pages 12-15 different (68.7 to 69.7)
- Chart: page 1 missing
- SomeJunk: page 1 close (73.6)

**`PUB-0024`**

- Instance1: page 1 alike (94.4)

**`PUB-0029`**

- 1: page 1 close (94.9); page 2 alike (96.9)

**`PUB-0050`**

- Sheet1: pages 1-48 alike (92.4 to 96.4)

**`PUB-0059`**

- Sheet1: pages 1-1821 alike (93.1 to 95.0)

**`PUB-0069`**

- MIDCON-PJM: pages 1-6 alike (93.7 to 96.3)
- SOCO-ENT: pages 1-3 alike (96.0 to 96.5); page 4 close (96.7); page 5 alike (98.6); page 6 close (98.3)
- Midmarks: pages 1-2 alike (95.4 to 97.0)

**`PUB-0070`**

- MIDCON-PJM: pages 1-6 alike (93.7 to 96.3)
- SOCO-ENT: pages 1-3 alike (96.0 to 96.5); page 4 close (96.7); page 5 alike (98.6); page 6 close (98.3)
- Midmarks: pages 1-2 alike (95.4 to 97.0)

**`PUB-0100`**

- samplelist: pages 1-2 close (95.6 to 96.5)
- lists: pages 1-3 alike (91.1 to 93.1); page 4 too many

**`PUB-0105`**

- Sheet1: pages 1-11 alike (93.2 to 93.4)

**`PUB-0111`**

- General: pages 1-42 close (90.3 to 93.1); pages 43-74 different (26.2); pages 75-84 too many
- Detailed_report: pages 1-3 close (96.0); pages 4-6 different (49.8 to 50.3)
- Summary_report: pages 1-2 close (72.5 to 94.6)
- Detailed_graph: page 1 missing
- Summary_graph: page 1 missing

**`PUB-0117`**

- Node Master: pages 1-7 alike (97.2 to 98.0)
- Attribute Master: pages 1-4 alike (95.3 to 96.8); page 5 close (96.8); page 6 alike (96.7); page 7 close (96.3); pages 8-20 alike (95.1 to 97.2)

**`PUB-0133`**

- Sheet0: pages 1-108 alike (91.0 to 100.0)

**`PUB-0148`**

- Distribution Rome: pages 1-4 close (89.9 to 91.7)

**`PUB-0172`**

- Avgtxfull: page 1 alike (95.0)
- Avgtxmod: page 1 alike (95.6)
- Avgselemp: page 1 alike (95.6)

**`PUB-0175`**

- KYC HEADER: page 1 alike (95.3)
- KYC: pages 1-2 alike (91.7 to 95.8); pages 3-5 close (78.4 to 91.3); pages 6-9 different (52.7 to 68.7); pages 10-11 close (70.7 to 76.7); pages 12-14 different (53.6 to 69.3); page 15 close (71.1); pages 16-19 different (62.4 to 68.6); page 20 too many
- ADDL INFO: page 1 different (69.0)
- KYC TRAILER: page 1 close (96.5)
- KYC Update Type: page 1 alike (94.6)
- Addtl KYC Update Type: page 1 alike (94.6)
- Entity Type: page 1 alike (94.5)
- Document & EXEMPTED &  PAN COPY: page 1 alike (93.2)
- IPV Status: page 1 alike (91.5); page 2 close (77.6)
- Identity Proof: page 1 alike (93.6); page 2 close (89.5)
- Address Proof: page 1 alike (94.3)
- Gender: page 1 alike (95.5)
- Marital Status: page 1 alike (95.1)
- Exempt Category: page 1 alike (92.5); page 2 close (86.0)
- Company Type: page 1 alike (94.3); page 2 close (87.8)
- Nationality: page 1 alike (95.2)
- Residential Status: page 1 alike (94.3); page 2 close (86.6)
- NRI Residential Status Proof: page 1 alike (94.6)
- Occupation: pages 1-2 alike (94.1 to 95.1)
- Income Slab: page 1 close (88.5)
- PEP Status: page 1 alike (90.8); page 2 close (82.1)
- KYC Status: page 1 alike (92.4); page 2 close (88.4)
- Rejection Reasons: pages 1-4 alike (90.0 to 94.8); pages 5-6 close (88.8 to 89.0); pages 7-9 missing
- Relationship Status: page 1 alike (93.7)
- Document submission Details: page 1 alike (92.5)
- State Master: page 1 alike (95.2)
- Country Master: pages 1-5 alike (95.1 to 95.8)
- Dump Type: page 1 alike (96.4)
- KYC_MODE: page 1 alike (92.9)

**`PUB-0176`**

- Home: pages 1-2 alike (90.0 to 92.3)
- Products1: page 1 close (86.9)
- Products2: page 1 alike (96.2)
- Book tour: page 1 close (92.5)
- Grades: pages 1-2 close (85.6 to 87.8)
- Customers1: page 1 close (92.4); page 2 alike (90.3)
- Quarters: pages 1-6 close (86.3 to 96.1)
- Bike rating: page 1 different (67.9); page 2 alike (92.2)
- FY months: pages 1-2 close (77.0 to 87.2)
- Regional sales: page 1 close (88.9); page 2 different (63.1)
- Regional sales2: page 1 alike (90.0); page 2 different (63.1)
- Regional sales3: page 1 close (89.1); page 2 different (63.1)
- Mountains: pages 1-2 close (86.6 to 92.6)
- Category sales: page 1 alike (94.3)
- Banded rows: page 1 close (74.3); page 2 alike (90.1)
- Compare to totals: page 1 close (91.4); page 2 alike (94.4); page 3 close (78.8); page 4 too many
- Products3: page 1 close (93.5)
- Customers2: page 1 close (79.6); page 2 alike (91.2)

**`PUB-0181`**

- Formula: page 1 alike (93.2)
- Table: pages 1-2 close (77.0 to 77.3)
- PivotTable: page 1 close (86.6)

**`PUB-0188`**

- Tabelle1: page 1 close (72.8)
- Tabelle2: page 1 close (71.3)
- Tabelle3: page 1 close (72.5)

**`PUB-0191`**

- Teams: pages 1-15 close (83.6 to 89.2); page 16 alike (92.9); pages 17-18 close (89.3 to 89.7); pages 19-20 alike (90.5 to 91.1); pages 21-22 close (88.0 to 88.6); page 23 alike (91.2); pages 24-27 close (89.1 to 89.4); pages 28-29 alike (90.1 to 92.8); page 30 close (89.1)

**`PUB-0198`**

- EverythingTests: pages 1-28 alike (95.0 to 96.9); page 29 close (97.3); page 30 alike (95.3); page 31 close (94.9); pages 32-44 alike (94.7 to 100.0); pages 45-46 close (92.5 to 95.9); pages 47-52 alike (94.1 to 96.0); page 53 close (95.1); page 54 alike (96.4); page 55 close (96.1); pages 56-108 alike (92.3 to 100.0); page 109 different (0.0); pages 110-112 too many
- FinanceLibTests: pages 1-4 alike (95.7 to 97.2)
- StatsLibTests: pages 1-2 alike (97.4)
- misc: page 1 alike (94.9)

**`PUB-0207`**

- Documents Per Project: pages 1-31 close (91.1 to 92.8); page 32 alike (91.8); page 33 close (91.5); page 34 alike (91.8); pages 35-37 close (91.2 to 91.7); page 38 alike (91.6); pages 39-80 close (90.8 to 93.0); pages 81-82 alike (91.5 to 91.6); pages 83-84 close (88.3 to 91.2); page 85 alike (91.3); page 86 close (90.9); page 87 different (36.2); page 88 alike (91.8); pages 89-101 close (90.0 to 91.4); page 102 alike (90.2); pages 103-141 close (88.8 to 92.9); page 142 alike (91.1); pages 143-149 close (89.2 to 91.8); page 150 alike (91.5); pages 151-259 close (71.0 to 93.3); page 260 different (30.4); pages 261-321 close (88.0 to 92.3); pages 322-323 alike (90.0 to 90.4); pages 324-328 close (89.1 to 90.6); page 329 alike (90.6); page 330 close (88.5); pages 331-332 alike (90.6); page 333 close (88.2); pages 334-343 alike (90.6 to 93.1); pages 344-345 close (89.2 to 89.5); page 346 alike (90.1); page 347 close (94.7); pages 348-372 alike (91.5 to 94.6); page 373 close (93.7); pages 374-388 alike (93.5 to 94.8); pages 389-390 close (93.3 to 93.4); pages 391-397 alike (92.5 to 94.0); pages 398-400 close (93.0 to 93.8); pages 401-408 alike (93.4 to 94.1); page 409 close (92.0); pages 410-413 alike (91.5 to 94.1); pages 414-416 close (89.0 to 90.7); pages 417-419 alike (92.3 to 92.6); pages 420-423 close (93.1 to 94.0); page 424 alike (93.9); page 425 close (92.3); pages 426-431 alike (91.7 to 93.2); page 432 close (90.2); page 433 different (28.1); page 434 alike (91.7); page 435 close (92.0); pages 436-439 alike (92.2 to 92.8); pages 440-441 close (92.4 to 92.7); pages 442-446 alike (93.4 to 94.6); page 447 close (91.6); pages 448-452 alike (92.3 to 94.6); pages 453-454 close (93.2 to 94.4); pages 455-461 alike (94.1 to 95.1); page 462 close (94.6); pages 463-468 alike (93.3 to 95.1); page 469 close (91.3); pages 470-471 alike (91.8 to 92.3); pages 472-473 close (92.9 to 93.4); pages 474-476 alike (92.9 to 93.8); page 477 close (94.0); page 478 alike (95.1); pages 479-480 close (94.5 to 94.7); page 481 alike (94.4); pages 482-483 close (92.0 to 92.9); pages 484-485 alike (93.6 to 95.1); page 486 close (93.8); pages 487-488 alike (92.2 to 94.3); page 489 close (92.4); page 490 alike (93.8); page 491 close (92.2); pages 492-516 alike (92.5 to 96.0); pages 517-519 close (91.4 to 92.7); pages 520-605 alike (91.2 to 95.5); page 606 different (26.4); pages 607-778 alike (90.8 to 96.1); page 779 different (27.8); pages 780-951 alike (93.1 to 95.8); page 952 different (28.1); pages 953-1124 alike (91.3 to 96.1); page 1125 different (28.8); pages 1126-1211 alike (93.1 to 96.6); page 1212 close (93.5); pages 1213-1297 alike (93.6 to 95.8); page 1298 different (27.4); pages 1299-1470 alike (92.7 to 96.1); page 1471 different (28.6); pages 1472-1643 alike (92.6 to 95.9); page 1644 different (29.0); pages 1645-1816 alike (92.1 to 95.9); page 1817 different (27.8); pages 1818-1989 alike (93.2 to 96.1); page 1990 different (28.2); pages 1991-2162 alike (93.9 to 96.1); page 2163 different (28.2); pages 2164-2335 alike (93.1 to 96.1); page 2336 different (27.7); pages 2337-2508 alike (93.9 to 96.1); page 2509 different (28.2); pages 2510-2595 alike (94.4 to 96.1); page 2596 close (93.5); pages 2597-2681 alike (93.6 to 95.8); page 2682 different (28.2); pages 2683-2854 alike (94.4 to 96.1); page 2855 different (28.1); pages 2856-3027 alike (94.4 to 96.1); page 3028 different (28.1); pages 3029-3200 alike (94.4 to 96.1); page 3201 different (28.1); pages 3202-3287 alike (94.4 to 96.1); page 3288 close (93.3); pages 3289-3373 alike (94.1 to 96.0); page 3374 different (29.4); pages 3375-3546 alike (94.0 to 96.3); page 3547 different (28.1); pages 3548-3719 alike (92.6 to 96.1); page 3720 different (28.1); pages 3721-3892 alike (93.9 to 96.1); page 3893 different (28.1); pages 3894-4065 alike (94.2 to 96.1); page 4066 different (28.1); pages 4067-4152 alike (94.4 to 96.1)
- Documents Analysis: page 1 close (77.6); page 2 different (58.6); page 3 close (82.5); page 4 different (63.2)

**`PUB-0208`**

- Basic features: pages 1-2 different (67.6 to 68.4)
- Advanced features: page 1 close (89.5); page 2 alike (91.4); page 3 close (82.9)

**`PUB-0210`**

- CF: pages 1-2 alike (95.7 to 96.0); page 3 close (71.6)

**`PUB-0212`**

- Flags: page 1 different (47.7)
- Tests: pages 1-6 different (44.7 to 60.1); page 7 missing

**`PUB-0213`**

- Flags: page 1 different (49.1)
- Tests: pages 1-7 different (58.3 to 64.1); pages 8-13 missing

**`PUB-0225`**

- Profile: page 1 alike (93.6)
- List: pages 1-2 close (93.8 to 94.2)
- Query: pages 1-33 different (61.5 to 69.5); pages 34-35 close (71.2 to 72.8); pages 36-45 different (65.9 to 69.5); page 46 close (72.1); pages 47-49 different (67.8 to 69.9); page 50 close (72.2); pages 51-62 different (61.4 to 69.9); pages 63-64 close (71.7 to 72.2); pages 65-243 different (51.9 to 69.5)
- dropdowns: pages 1-2 alike (90.3 to 92.4)
- query2: pages 1-33 close (75.1 to 78.5); pages 34-48 too many

**`PUB-0226`**

- Exp1: page 1 alike (95.1)
- Exp2 (2): page 1 alike (92.8)
- Exp3 (2): page 1 alike (92.2)
- Exp4: page 1 alike (95.8)
- Exp5: page 1 alike (94.8)
- Exp6 (2): page 1 alike (93.0)
- Exp7 (2): page 1 alike (93.1)
- Exp8: page 1 alike (95.1)
- Exp9: page 1 alike (95.1)
- Exp10 (2): page 1 alike (95.4)
- Exp11 (2): page 1 alike (95.0)
- Exp12: page 1 alike (95.7)

**`PUB-0238`**

- Sheet1: page 1 alike (91.5)
- Sheet6: pages 1-2 close (77.8 to 84.3)
- Sheet5: pages 1-2 close (83.2 to 84.8)
- Sheet4: page 1 close (76.8)
- Sheet3: page 1 alike (94.1)
- Sheet2: page 1 alike (94.0)
- Chart2: page 1 missing

**`PUB-0255`**

- List 2: pages 1-550 alike (96.4 to 98.1)

**`PUB-0261`**

- WGT-D01 By Production Day: pages 1-11 close (71.6 to 85.3); pages 12-24 alike (90.6 to 96.4)
- WGT-D01 by Nomination Point: pages 1-7 close (70.7 to 74.1); pages 8-16 alike (96.3 to 96.5)

**`PUB-0271`**

- Exp1: page 1 alike (95.1)
- Exp2 (2): page 1 alike (92.8)
- Exp3 (2): page 1 alike (92.2)
- Exp4: page 1 alike (95.8)
- Exp5: page 1 alike (94.8)
- Exp6 (2): page 1 alike (93.0)
- Exp7 (2): page 1 alike (93.1)
- Exp8: page 1 alike (95.1)
- Exp9: page 1 alike (95.1)
- Exp10 (2): page 1 alike (95.4)
- Exp11 (2): page 1 alike (95.0)
- Exp12: page 1 alike (95.7)

**`PUB-0279`**

- County Ranking: page 1 close (71.7)
- xdropdown: pages 1-16 close (70.1 to 73.6); pages 17-20 different (68.2 to 69.9); pages 21-42 close (70.0 to 75.3); page 43 different (69.6); pages 44-53 close (70.4 to 74.7); pages 54-59 different (66.3 to 68.1); pages 60-66 close (71.7 to 74.2); pages 67-68 different (68.6 to 69.6); pages 69-134 alike (100.0); page 135 close (81.2); pages 136-201 alike (100.0); page 202 close (73.2); pages 203-269 alike (90.7 to 100.0); pages 270-335 too many

**`PUB-0287`**

- User Guide: pages 1-6 close (77.2 to 100.0); pages 7-8 different (68.3 to 69.5)
- MV Calculator: page 1 close (92.1); page 2 alike (92.3); page 3 close (96.7); pages 4-6 alike (96.6 to 100.0)
- MV Cont. Table - Medical: pages 1-26 alike (93.7 to 95.9)
- MV Cont. Table - Rx Only: pages 1-12 alike (94.3 to 100.0)
- MV Cont. Table - Combined: pages 1-32 alike (93.7 to 98.9)

**`PUB-0289`**

- Лист 1: pages 1-14 alike (93.0 to 96.6); page 15 close (79.9); pages 16-31 alike (93.2 to 96.8); page 32 close (83.4); pages 33-273 alike (91.2 to 97.3); pages 274-276 close (89.7); pages 277-368 alike (90.3 to 97.0); page 369 close (88.7); pages 370-725 alike (90.2 to 97.2); page 726 close (89.8); pages 727-735 alike (92.9 to 96.7); page 736 close (96.0); pages 737-829 alike (92.5 to 97.2); pages 830-832 close (94.6 to 95.8); page 833 alike (96.4); page 834 close (95.7); page 835 alike (96.3); page 836 close (95.7); pages 837-1107 alike (90.3 to 97.2); pages 1108-2214 close (73.4 to 90.6); pages 2215-3321 alike (96.6 to 98.2)

**`PUB-0331`**

- Text: page 1 alike (93.9)
- Numbers: page 1 alike (93.2)
- Dates: page 1 alike (92.2)
