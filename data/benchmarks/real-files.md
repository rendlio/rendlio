# Real workbooks: every page against Excel's page

<!-- Written by tools/real-workbooks/run.ps1 -Publish. Never edited by hand. -->

**94.6 of 100.** That is how alike the pages of 56 real workbooks are to the pages Excel prints of them: the mean over the workbooks of the mean over all pages of each. Excel's own page against itself is 100, an empty sheet is 0, and a page that only one side prints is 0.

**The hard ones: 86.9 of 100**, over 21 more workbooks of our own, each made to bring many of Excel's rarer sides together. They are measured in the same way, have this number to themselves and are in no other, so that the first one can be compared with every earlier one.

Measured on 2027-01-01 with Rendlio Sheets 1.0.2 and Excel 16.0.20625, with the fonts the program brings along and without its formula library, so what a rule with a formula paints is missing here. State of the source: `515b858c5858f0eae84b3ec30cd6b23d40cbfc38` ([what that is](schema.md#the-state)). How it is measured, and how to repeat it: [`tools/real-workbooks`](../../tools/real-workbooks/README.md).

| Workbooks | How many | Likeness | Every page alike | As many pages as Excel, on every sheet | Every number and word there |
|---|--:|--:|--:|--:|--:|
| Our own, made in Excel | 15 | 95.5 | 13 | 15 | 15 |
| Public test workbooks with something on them | 41 | 94.3 | 21 | 41 | 23 |
| **Together** | 56 | 94.6 | 34 | 56 | 38 |
| **The hard ones, by themselves** | 21 | 86.9 | 1 | 20 | 2 |

| Their pages | How many | Alike | Close | Different | Missing | Too many |
|---|--:|--:|--:|--:|--:|--:|
| Our own, made in Excel | 87 | 85 | 2 | 0 | 0 | 0 |
| Public test workbooks with something on them | 11264 | 10774 | 424 | 66 | 0 | 0 |
| **Together** | 11351 | 10859 | 426 | 66 | 0 | 0 |
| **The hard ones, by themselves** | 360 | 202 | 130 | 27 | 0 | 1 |

Alike: 90.0 or more and every word and number on the page. Close: 70.0 or more. Missing: Excel prints the page and we do not. Too many: the other way round. A word is there when the text of the PDF holds it, also when it is cut off on the page. Text that is turned is in no count of words, on either side. Of both, only the likeness knows.

## Beside them, only counted

Excel's templates belong to Microsoft, and private workbooks to their owners. They are measured in the same way, each group by itself, and are in no other number on this page.

| Workbooks | How many | Likeness | Every page alike | As many pages as Excel, on every sheet | Every number and word there |
|---|--:|--:|--:|--:|--:|
| Templates that come with Excel | 7 | 80.4 | 5 | 7 | 6 |
| Templates from Excel's own gallery | 35 | 82.2 | 16 | 30 | 25 |

| Their pages | How many | Alike | Close | Different | Missing | Too many |
|---|--:|--:|--:|--:|--:|--:|
| Templates that come with Excel | 16 | 13 | 0 | 3 | 0 | 0 |
| Templates from Excel's own gallery | 263 | 137 | 85 | 30 | 8 | 3 |

## Where the first difference belongs

What a person names first who looks at both pages, counted over the workbooks of the first number.

| Part | Workbooks |
|---|--:|
| column widths and row heights | 16 |
| charts | 2 |
| page breaks and page setup | 2 |
| conditional formatting | 1 |
| shapes and controls | 1 |

## Our own workbooks, worst first

| Workbook | Likeness | Pages: Excel, ours | Words: missing, extra | What is different first |
|---|--:|--:|--:|---|
| `project-plan` | 88.0 | 2, 2 | 0, 0 | The bars of the plan, the weekends and the red line for the day are missing (seen at 46.4, look again) |
| `wall-plan` | 91.3 | 1, 1 | 0, 0 | nothing |
| `profit-and-loss-de` | 92.7 | 3, 3 | 0, 0 | The columns are too narrow: the last letter of the longest line is cut off (seen at 57.8, look again) |
| `time-sheet` | 93.3 | 2, 2 | 0, 0 | nothing |
| `meeting-minutes` | 94.0 | 2, 2 | 0, 0 | nothing |
| `school-timetable-de` | 96.2 | 4, 4 | 0, 0 | nothing |
| `technical-data-sheet` | 96.3 | 1, 1 | 0, 0 | nothing |
| `survey` | 96.5 | 5, 5 | 0, 0 | nothing |
| `loan-plan-fr` | 96.7 | 5, 5 | 0, 0 | nothing |
| `stock-list` | 97.5 | 3, 3 | 0, 0 | nothing |
| `registration-form` | 97.9 | 1, 1 | 0, 0 | nothing |
| `sales-report` | 97.9 | 11, 11 | 0, 0 | nothing |
| `invoice` | 98.1 | 1, 1 | 0, 0 | nothing |
| `price-list` | 98.1 | 33, 33 | 0, 0 | nothing |
| `yearly-budget` | 98.3 | 13, 13 | 0, 0 | nothing |

## The public test workbooks with something on them, worst first

| Workbook | Likeness | Pages: Excel, ours | Words: missing, extra | What is different first |
|---|--:|--:|--:|---|
| `PUB-0111` 57181 | 69.2 | 84, 84 | 189, 84 | The columns are too narrow, and one more is on page 1 (seen at 33.9, look again) |
| `PUB-0010` 45544 | 75.5 | 10, 10 | 10, 26 | The columns are too narrow, so the centred page begins further right (seen at 38.9, look again) |
| `PUB-0020` 47813 | 79.5 | 17, 17 | 0, 0 | The rows are too low, and one more line is on page 1 (seen at 53.2, look again) |
| `PUB-0006` 45540_classic_Footer | 81.1 | 11, 11 | 8, 24 | The columns are too narrow, so the centred page begins further right (seen at 36.6, look again) |
| `PUB-0007` 45540_classic_Header | 81.5 | 11, 11 | 8, 24 | The columns are too narrow, so the centred page begins further right (seen at 37.2, look again) |
| `PUB-0212` NumberFormatApproxTests | 85.7 | 8, 8 | 254, 285 | The row numbers and column letters are not printed (seen at 40.8, look again) |
| `PUB-0208` LIBRE_OFFICE-128382-0 | 87.6 | 5, 5 | 51, 5 | The second chart and the equation are missing, and the text of the turned cell is cut off (seen at 80.0, look again) |
| `PUB-0261` bug66675 | 88.5 | 40, 40 | 0, 1 | The rows are too high, and the columns too narrow (seen at 58.0, look again) |
| `PUB-0210` NewStyleConditionalFormattings | 92.6 | 3, 3 | 0, 0 | The columns are too narrow, so one more of them stands on the first page (seen at 41.5, look again) |
| `PUB-0213` NumberFormatTests | 94.3 | 14, 14 | 0, 0 | nothing |
| `PUB-0148` 60512 | 95.0 | 4, 4 | 0, 0 | nothing |
| `PUB-0238` WithChartSheet | 95.6 | 9, 9 | 3, 0 | The second row of the chart's labels, the years, is missing |
| `PUB-0008` 45540_form_Footer | 95.8 | 2, 2 | 0, 0 | nothing |
| `PUB-0009` 45540_form_Header | 95.8 | 2, 2 | 0, 0 | nothing |
| `PUB-0029` 49156 | 96.3 | 2, 2 | 30, 0 | The columns are too narrow (seen at 53.7, look again) |
| `PUB-0176` ConditionalFormattingSamples | 96.4 | 36, 36 | 21, 21 | The buttons have no bevelled edge, and the table of bikes has no blue header and no lines (seen at 91.5, look again) |
| `PUB-0191` Excel_file_with_trash_item | 96.4 | 30, 30 | 0, 0 | nothing |
| `PUB-0172` AverageTaxRates | 96.9 | 3, 3 | 0, 0 | nothing |
| `PUB-0175` CVLKRA-KYC_Download_File_Structure_V3.1 | 96.9 | 67, 67 | 8, 25 | The columns are too narrow (seen at 44.0, look again) |
| `PUB-0289` no_drawing_patriarch | 97.3 | 3321, 3321 | 0, 0 | nothing |
| `PUB-0117` 57523 | 97.4 | 27, 27 | 0, 0 | nothing |
| `PUB-0226` Tables | 97.4 | 12, 12 | 0, 0 | nothing |
| `PUB-0271` clusterfuzz-testcase-minimized-POIXSSFFuzzer-5937385319563264 | 97.4 | 12, 12 | 0, 0 | nothing |
| `PUB-0331` cf-gap-rules-multisheet | 97.9 | 3, 3 | 0, 0 | nothing |
| `PUB-0069` 54288-ref | 98.0 | 14, 14 | 3, 1 | The columns are too narrow (seen at 61.7, look again) |
| `PUB-0070` 54288 | 98.0 | 14, 14 | 3, 1 | The columns are too narrow (seen at 61.7, look again) |
| `PUB-0198` FormulaEvalTestData_Copy | 98.2 | 116, 116 | 10, 11 | The columns are too narrow, and one more is on page 1 (seen at 42.3, look again) |
| `PUB-0100` 56644 | 98.4 | 5, 5 | 2, 2 | The columns are too narrow, and one more is on page 1 (seen at 40.8, look again) |
| `PUB-0287` mv-calculator-final-2-20-2013 | 98.4 | 84, 84 | 332, 4 | The columns are too narrow, and the last sheet has two pages fewer (seen at 48.5, look again) |
| `PUB-0133` 58896 | 98.6 | 108, 108 | 0, 0 | nothing |
| `PUB-0225` StructuredRefs-lots-with-lookups | 98.6 | 281, 281 | 0, 0 | nothing |
| `PUB-0255` bug62181 | 98.6 | 550, 550 | 0, 0 | nothing |
| `PUB-0181` DataTableCities | 98.8 | 4, 4 | 0, 0 | nothing |
| `PUB-0105` 56702 | 98.9 | 11, 11 | 0, 0 | nothing |
| `PUB-0059` 53105 | 99.0 | 1821, 1821 | 0, 0 | nothing |
| `PUB-0011` 46535 | 99.1 | 45, 45 | 0, 0 | nothing |
| `PUB-0024` 48539 | 99.1 | 1, 1 | 0, 0 | nothing |
| `PUB-0188` ExcelPivotTableSample | 99.1 | 3, 3 | 0, 0 | nothing |
| `PUB-0207` LIBRE_OFFICE-116306-0 | 99.1 | 4156, 4156 | 3473, 3486 | The columns are too narrow: 3,826 pages instead of 4,156 (seen at 10.2, look again) |
| `PUB-0050` 51710 | 99.2 | 48, 48 | 0, 0 | nothing |
| `PUB-0279` dataValidationTableRange | 99.7 | 270, 270 | 40, 40 | The print goes on for 66 empty pages behind the last one that Excel prints (seen at 79.1, look again) |

## The hard workbooks, worst first

| Workbook | Likeness | Pages: Excel, ours | Words: missing, extra | What is different first |
|---|--:|--:|--:|---|
| `edge-site-report` | 53.8 | 7, 7 | 333, 12 | sheet 'Site', page 1: '2026' is on another page |
| `edge-controlling` | 58.6 | 3, 3 | 182, 0 | sheet 'Quarter', page 1: 'From' is missing |
| `edge-weather-and-market` | 74.5 | 4, 4 | 381, 8 | sheet 'Weather', page 1: 'Wind' is on another page |
| `edge-airport-handbook` | 82.2 | 10, 10 | 674, 553 | sheet 'Welcome', page 1: from 'go,' on, words stand 4 pt too far left |
| `edge-lab-protocol-1904` | 82.8 | 3, 3 | 8, 7 | sheet 'Protocol', page 1: from 'protocol' on, words stand 13 pt too far left |
| `edge-bare-weighbridge` | 82.9 | 20, 20 | 1518, 0 | sheet 'Tickets, March', page 1: '9960' is missing |
| `edge-tender` | 85.1 | 70, 70 | 242, 183 | sheet 'Contents', page 1: '.................................' reads '...................................' |
| `edge-machine-manual` | 87.4 | 14, 15 | 14, 167 | sheet 'Title', page 1: 'fills' is printed, and Excel does not print it |
| `edge-waterworks-year` | 88.6 | 8, 8 | 79, 22 | sheet 'Report', page 1: from 'takes.' on, words stand 4 pt too far left |
| `edge-customs-form` | 89.0 | 14, 14 | 8, 88 | sheet 'Declaration', page 1: from 'is' on, words stand 4 pt too far left |
| `edge-risk-register` | 91.4 | 5, 5 | 5, 7 | sheet 'Register', page 1: from '24' on, words stand 4 pt too far left |
| `edge-annual-report` | 91.5 | 29, 29 | 88, 1 | sheet 'Income', page 1: from '1' on, words stand 5 pt too high |
| `edge-last-cell` | 91.7 | 1, 1 | 0, 0 | nothing |
| `edge-program-laboratory` | 92.7 | 11, 11 | 603, 71 | sheet 'Protocol', page 1: '200' is missing |
| `edge-port-week` | 93.3 | 38, 38 | 41, 31 | sheet 'Berths', page 1: 'Nordlys' is on another page |
| `edge-meter-round` | 95.7 | 48, 48 | 0, 0 | sheet 'Remarks', page 1: from 'frozen' on, words stand 5 pt too far left |
| `edge-ferry-sales` | 95.9 | 30, 30 | 33, 26 | sheet 'Summary', page 1: from '100,000' on, words stand 6 pt too low |
| `edge-bank-ledger` | 96.5 | 8, 8 | 156, 152 | sheet 'Balance', page 1: from '45,120.75' on, words stand 18 pt too far right |
| `edge-loan-and-cover` | 96.5 | 15, 15 | 3, 0 | sheet 'Claims by view', page 1: from 'North' on, words stand 33 pt too far right |
| `edge-inventory` | 97.2 | 7, 7 | 23, 13 | sheet 'Shelves', page 1: '(f2r1o2m' reads '(2fr1o2m' |
| `edge-dashboard` | 97.4 | 14, 14 | 3, 0 | sheet 'Control room', page 1: 'Renewed:' is missing |

## Left out

They belong here by their size, and Excel does not print them.

- `PUB-0002` 123233_charts: Excel does not open it
- `PUB-0168` 65016: Excel does not open it
- `PUB-0270` clone_sheet: Excel does not open it

## Every page

Sheet by sheet, with the likeness of its pages; following pages of one kind are one entry.

**`invoice`**

- Invoice: page 1 alike (98.1)

**`loan-plan-fr`**

- Prêt: pages 1-4 alike (95.6 to 96.6)
- Par année: page 1 alike (98.6)

**`meeting-minutes`**

- Minutes: pages 1-2 alike (92.7 to 95.3)

**`price-list`**

- Cover: page 1 alike (90.6)
- Price list: pages 1-32 alike (97.7 to 98.5)

**`profit-and-loss-de`**

- GuV: page 1 alike (97.2)
- Bilanz: page 1 alike (96.8)
- Erläuterungen: page 1 close (84.2)

**`project-plan`**

- Plan: page 1 close (77.8)
- Risks: page 1 alike (98.2)

**`registration-form`**

- Registration: page 1 alike (97.9)

**`sales-report`**

- Report: page 1 alike (97.9)
- Data: pages 1-8 alike (98.6 to 98.8)
- Pivot: pages 1-2 alike (94.5 to 95.4)

**`school-timetable-de`**

- Klasse 7a: page 1 alike (96.4)
- Klasse 8b: page 1 alike (96.4)
- Klasse 9c: page 1 alike (96.5)
- Termine: page 1 alike (95.3)

**`stock-list`**

- Stock: pages 1-2 alike (97.4)
- By place: page 1 alike (97.8)

**`survey`**

- Results: page 1 alike (95.0)
- Answers: pages 1-4 alike (96.8 to 96.9)

**`technical-data-sheet`**

- GP 40: page 1 alike (96.3)

**`time-sheet`**

- October: page 1 alike (93.1)
- November: page 1 alike (93.4)

**`wall-plan`**

- Year 2027: page 1 alike (91.3)

**`yearly-budget`**

- Summary: page 1 alike (99.0)
- January: page 1 alike (98.2)
- February: page 1 alike (98.2)
- March: page 1 alike (98.2)
- April: page 1 alike (98.2)
- May: page 1 alike (98.2)
- June: page 1 alike (98.2)
- July: page 1 alike (98.2)
- August: page 1 alike (98.2)
- September: page 1 alike (98.2)
- October: page 1 alike (98.2)
- November: page 1 alike (98.2)
- December: page 1 alike (98.1)

**`PUB-0006`**

- Profile of Class: pages 1-3 alike (92.9 to 97.7)
- Hires by Function: page 1 close (91.4)
- Top Six Functions: page 1 close (88.1); page 2 different (19.0)
- Hires by Industry: page 1 close (95.5)
- Top Five Industries: page 1 close (84.4)
- Hires by Location: page 1 close (90.3); page 2 different (44.1)
- Job Source: page 1 close (93.2)

**`PUB-0007`**

- Profile of Class: pages 1-3 alike (93.0 to 99.0)
- Hires by Function: page 1 close (91.4)
- Top Six Functions: page 1 close (88.1); page 2 different (19.0)
- Hires by Industry: page 1 close (95.5)
- Top Five Industries: page 1 close (84.4)
- Hires by Location: page 1 close (90.3); page 2 different (44.1)
- Job Source: page 1 close (93.2)

**`PUB-0008`**

- Application Form (CEP): pages 1-2 alike (95.2 to 96.3)

**`PUB-0009`**

- Application Form (CEP): pages 1-2 alike (95.2 to 96.3)

**`PUB-0010`**

- Profile of Class: pages 1-2 close (71.9 to 92.6)
- Hires by Function: page 1 close (91.4)
- Top Six Functions: page 1 close (72.9); page 2 different (19.0)
- Hires by Industry: page 1 close (95.5)
- Top Five Industries: page 1 close (84.4)
- Hires by Location: page 1 close (90.3); page 2 different (44.1)
- Job Source: page 1 close (93.2)

**`PUB-0011`**

- Test: page 1 alike (93.7)
- CodeLists: pages 1-44 alike (98.9 to 99.3)

**`PUB-0020`**

- Numbers: pages 1-15 close (74.7 to 87.7)
- Chart: page 1 close (84.8)
- SomeJunk: page 1 close (86.8)

**`PUB-0024`**

- Instance1: page 1 alike (99.1)

**`PUB-0029`**

- 1: page 1 close (95.0); page 2 alike (97.5)

**`PUB-0050`**

- Sheet1: pages 1-48 alike (98.1 to 99.6)

**`PUB-0059`**

- Sheet1: pages 1-1821 alike (98.8 to 99.1)

**`PUB-0069`**

- MIDCON-PJM: pages 1-6 alike (97.3 to 98.4)
- SOCO-ENT: pages 1-3 alike (97.7 to 97.8); page 4 close (97.8); page 5 alike (99.0); page 6 close (98.9)
- Midmarks: pages 1-2 alike (97.5 to 98.1)

**`PUB-0070`**

- MIDCON-PJM: pages 1-6 alike (97.3 to 98.4)
- SOCO-ENT: pages 1-3 alike (97.7 to 97.8); page 4 close (97.8); page 5 alike (99.0); page 6 close (98.9)
- Midmarks: pages 1-2 alike (97.5 to 98.1)

**`PUB-0100`**

- samplelist: pages 1-2 close (97.1)
- lists: pages 1-3 alike (99.0 to 99.4)

**`PUB-0105`**

- Sheet1: pages 1-11 alike (98.8 to 98.9)

**`PUB-0111`**

- General: pages 1-42 close (90.5 to 93.5); pages 43-74 different (37.2)
- Detailed_report: pages 1-6 close (90.1 to 96.6)
- Summary_report: pages 1-2 close (91.7 to 95.1)
- Detailed_graph: page 1 different (7.1)
- Summary_graph: page 1 different (6.8)

**`PUB-0117`**

- Node Master: pages 1-7 alike (98.1 to 98.3)
- Attribute Master: pages 1-20 alike (96.2 to 97.8)

**`PUB-0133`**

- Sheet0: pages 1-108 alike (98.2 to 100.0)

**`PUB-0148`**

- Distribution Rome: pages 1-4 alike (94.9 to 95.3)

**`PUB-0172`**

- Avgtxfull: page 1 alike (97.0)
- Avgtxmod: page 1 alike (96.9)
- Avgselemp: page 1 alike (96.9)

**`PUB-0175`**

- KYC HEADER: page 1 alike (98.4)
- KYC: pages 1-4 alike (96.8 to 97.2); page 5 close (96.3); pages 6-19 alike (96.5 to 97.2)
- ADDL INFO: page 1 different (69.9)
- KYC TRAILER: page 1 alike (98.8)
- KYC Update Type: page 1 alike (97.0)
- Addtl KYC Update Type: page 1 alike (98.0)
- Entity Type: page 1 alike (96.9)
- Document & EXEMPTED &  PAN COPY: page 1 alike (96.8)
- IPV Status: pages 1-2 alike (98.1 to 98.9)
- Identity Proof: pages 1-2 alike (97.1 to 99.3)
- Address Proof: page 1 alike (93.8)
- Gender: page 1 alike (97.0)
- Marital Status: page 1 alike (97.2)
- Exempt Category: pages 1-2 alike (96.7 to 99.1)
- Company Type: pages 1-2 alike (97.0 to 99.1)
- Nationality: page 1 alike (97.1)
- Residential Status: pages 1-2 alike (97.0 to 99.0)
- NRI Residential Status Proof: page 1 alike (97.0)
- Occupation: pages 1-2 alike (95.9 to 96.6)
- Income Slab: page 1 close (98.0)
- PEP Status: pages 1-2 alike (97.4 to 98.8)
- KYC Status: pages 1-2 alike (96.3 to 97.5)
- Rejection Reasons: pages 1-8 alike (96.4 to 100.0); page 9 close (98.2)
- Relationship Status: page 1 alike (96.7)
- Document submission Details: page 1 alike (97.4)
- State Master: page 1 alike (97.0)
- Country Master: pages 1-5 alike (96.9 to 97.1)
- Dump Type: page 1 alike (98.7)
- KYC_MODE: page 1 alike (99.1)

**`PUB-0176`**

- Home: pages 1-2 alike (95.3 to 97.4)
- Products1: page 1 close (89.3)
- Products2: page 1 alike (98.2)
- Book tour: page 1 close (94.1)
- Grades: pages 1-2 alike (98.7 to 99.0)
- Customers1: pages 1-2 alike (98.9 to 99.0)
- Quarters: pages 1-6 close (92.4 to 97.6)
- Bike rating: pages 1-2 alike (97.7 to 99.2)
- FY months: pages 1-2 alike (98.3 to 99.9)
- Regional sales: pages 1-2 alike (99.4 to 99.9)
- Regional sales2: pages 1-2 alike (99.5 to 99.9)
- Regional sales3: pages 1-2 alike (99.5 to 99.9)
- Mountains: pages 1-2 close (90.4 to 94.6)
- Category sales: page 1 alike (98.8)
- Banded rows: page 1 close (75.1); page 2 alike (99.2)
- Compare to totals: page 1 close (96.1); pages 2-3 alike (97.5 to 99.9)
- Products3: page 1 alike (97.1)
- Customers2: page 1 close (85.8); page 2 alike (99.0)

**`PUB-0181`**

- Formula: page 1 alike (99.3)
- Table: pages 1-2 alike (98.4 to 98.5)
- PivotTable: page 1 alike (99.0)

**`PUB-0188`**

- Tabelle1: page 1 alike (99.0)
- Tabelle2: page 1 alike (99.2)
- Tabelle3: page 1 alike (99.2)

**`PUB-0191`**

- Teams: pages 1-30 alike (92.2 to 99.0)

**`PUB-0198`**

- EverythingTests: pages 1-28 alike (98.6 to 99.0); page 29 close (99.1); page 30 alike (98.5); page 31 close (98.2); pages 32-44 alike (97.8 to 100.0); pages 45-46 close (94.7 to 98.9); pages 47-52 alike (97.1 to 98.8); page 53 close (98.0); page 54 alike (98.8); page 55 close (98.7); pages 56-108 alike (96.2 to 100.0); page 109 different (0.0)
- FinanceLibTests: pages 1-4 alike (97.2 to 99.5)
- StatsLibTests: pages 1-2 alike (98.7 to 99.2)
- misc: page 1 alike (97.9)

**`PUB-0207`**

- Documents Per Project: pages 1-30 close (98.2 to 99.1); pages 31-34 alike (99.1 to 99.2); page 35 close (99.1); pages 36-38 alike (99.0 to 99.1); pages 39-48 close (98.8 to 98.9); pages 49-50 alike (98.9 to 99.0); pages 51-62 close (98.7 to 98.9); pages 63-64 alike (98.9); pages 65-80 close (98.5 to 98.9); pages 81-86 alike (98.8 to 99.1); page 87 different (37.8); page 88 alike (98.9); pages 89-100 close (98.6 to 99.0); pages 101-102 alike (98.8 to 98.9); pages 103-141 close (98.5 to 99.0); page 142 alike (98.8); pages 143-148 close (98.7 to 99.0); page 149 alike (98.8); page 150 close (98.8); pages 151-152 alike (99.0 to 99.1); page 153 close (99.1); pages 154-158 alike (98.9 to 99.2); page 159 close (98.5); pages 160-161 alike (98.5 to 99.1); pages 162-163 close (87.5 to 87.6); pages 164-169 alike (98.5 to 99.2); pages 170-193 close (98.4 to 99.1); page 194 alike (99.0); pages 195-209 close (98.9 to 99.2); page 210 alike (99.2); pages 211-234 close (98.9 to 99.2); page 235 alike (99.2); pages 236-259 close (98.9 to 99.2); page 260 different (31.0); pages 261-264 close (98.9 to 99.0); page 265 alike (98.9); pages 266-274 close (98.9 to 99.1); page 275 alike (99.1); page 276 close (99.0); pages 277-278 alike (98.9 to 99.0); pages 279-281 close (98.9 to 99.0); page 282 alike (98.9); pages 283-296 close (99.0 to 99.2); pages 297-298 alike (99.1); pages 299-307 close (98.8 to 99.2); page 308 alike (98.9); pages 309-316 close (98.9 to 99.1); page 317 alike (99.2); pages 318-321 close (99.0 to 99.2); pages 322-324 alike (99.2 to 99.3); page 325 close (99.3); pages 326-344 alike (99.0 to 99.3); page 345 close (99.2); page 346 alike (99.2); page 347 close (97.5); pages 348-432 alike (98.8 to 99.4); page 433 different (28.9); pages 434-605 alike (97.7 to 99.8); page 606 different (26.9); pages 607-778 alike (97.7 to 99.8); page 779 different (28.2); pages 780-951 alike (97.5 to 99.8); page 952 different (28.4); pages 953-1124 alike (97.6 to 99.8); page 1125 different (29.1); pages 1126-1297 alike (97.5 to 99.8); page 1298 different (27.7); pages 1299-1470 alike (97.7 to 99.8); page 1471 different (28.8); pages 1472-1643 alike (97.8 to 99.6); page 1644 different (29.2); pages 1645-1816 alike (97.6 to 99.7); page 1817 different (28.1); pages 1818-1989 alike (97.8 to 99.8); page 1990 different (28.4); pages 1991-2162 alike (97.8 to 99.8); page 2163 different (28.4); pages 2164-2335 alike (97.9 to 99.8); page 2336 different (27.9); pages 2337-2508 alike (98.0 to 99.8); page 2509 different (28.4); pages 2510-2681 alike (97.9 to 99.8); page 2682 different (28.4); pages 2683-2854 alike (97.5 to 99.8); page 2855 different (28.4); pages 2856-3027 alike (97.5 to 99.8); page 3028 different (28.4); pages 3029-3200 alike (97.5 to 99.8); page 3201 different (28.4); pages 3202-3373 alike (97.6 to 99.8); page 3374 different (29.5); pages 3375-3546 alike (97.7 to 99.8); page 3547 different (28.4); pages 3548-3719 alike (97.7 to 99.8); page 3720 different (28.4); pages 3721-3892 alike (98.0 to 99.8); page 3893 different (28.4); pages 3894-4065 alike (97.6 to 99.8); page 4066 different (28.4); pages 4067-4152 alike (99.6 to 99.8)
- Documents Analysis: pages 1-4 alike (97.9 to 98.6)

**`PUB-0208`**

- Basic features: pages 1-2 close (77.8 to 85.9)
- Advanced features: pages 1-2 alike (93.1 to 95.0); page 3 close (86.0)

**`PUB-0210`**

- CF: pages 1-2 alike (98.4 to 98.7); page 3 close (80.6)

**`PUB-0212`**

- Flags: page 1 alike (95.0)
- Tests: pages 1-6 close (80.8 to 85.5); page 7 alike (96.0)

**`PUB-0213`**

- Flags: page 1 alike (95.0)
- Tests: pages 1-13 alike (92.8 to 96.0)

**`PUB-0225`**

- Profile: page 1 alike (95.6)
- List: pages 1-2 alike (94.6 to 95.0)
- Query: pages 1-243 alike (98.2 to 98.9)
- dropdowns: pages 1-2 alike (99.3 to 99.4)
- query2: pages 1-33 alike (98.4 to 98.9)

**`PUB-0226`**

- Exp1: page 1 alike (97.7)
- Exp2 (2): page 1 alike (96.3)
- Exp3 (2): page 1 alike (96.4)
- Exp4: page 1 alike (98.2)
- Exp5: page 1 alike (97.0)
- Exp6 (2): page 1 alike (96.6)
- Exp7 (2): page 1 alike (96.2)
- Exp8: page 1 alike (98.4)
- Exp9: page 1 alike (97.3)
- Exp10 (2): page 1 alike (98.4)
- Exp11 (2): page 1 alike (97.7)
- Exp12: page 1 alike (98.3)

**`PUB-0238`**

- Sheet1: page 1 alike (98.2)
- Sheet6: pages 1-2 alike (98.8)
- Sheet5: pages 1-2 alike (97.7 to 97.9)
- Sheet4: page 1 alike (98.6)
- Sheet3: page 1 alike (98.0)
- Sheet2: page 1 alike (98.1)
- Chart2: page 1 close (74.7)

**`PUB-0255`**

- List 2: pages 1-550 alike (97.0 to 98.9)

**`PUB-0261`**

- WGT-D01 By Production Day: pages 1-11 close (73.0 to 86.2); pages 12-24 alike (90.8 to 98.8)
- WGT-D01 by Nomination Point: pages 1-7 close (70.6 to 74.1); pages 8-16 alike (96.7 to 99.2)

**`PUB-0271`**

- Exp1: page 1 alike (97.7)
- Exp2 (2): page 1 alike (96.3)
- Exp3 (2): page 1 alike (96.4)
- Exp4: page 1 alike (98.2)
- Exp5: page 1 alike (97.0)
- Exp6 (2): page 1 alike (96.6)
- Exp7 (2): page 1 alike (96.2)
- Exp8: page 1 alike (98.4)
- Exp9: page 1 alike (97.3)
- Exp10 (2): page 1 alike (98.4)
- Exp11 (2): page 1 alike (97.7)
- Exp12: page 1 alike (98.3)

**`PUB-0279`**

- County Ranking: page 1 close (96.9)
- xdropdown: pages 1-269 alike (98.6 to 100.0)

**`PUB-0287`**

- User Guide: pages 1-4 close (100.0); pages 5-6 alike (97.7 to 98.2); page 7 close (96.1); page 8 alike (97.9)
- MV Calculator: pages 1-6 alike (97.7 to 100.0)
- MV Cont. Table - Medical: pages 1-26 alike (97.5 to 99.0)
- MV Cont. Table - Rx Only: pages 1-12 alike (97.5 to 100.0)
- MV Cont. Table - Combined: pages 1-32 alike (97.5 to 99.3)

**`PUB-0289`**

- Лист 1: pages 1-3321 alike (96.1 to 98.5)

**`PUB-0331`**

- Text: page 1 alike (98.2)
- Numbers: page 1 alike (97.3)
- Dates: page 1 alike (98.2)

**`edge-airport-handbook`**

- Welcome: page 1 close (74.8)
- Phrases: pages 1-6 close (80.8 to 95.8)
- Signs: page 1 close (75.0)
- العربية: page 1 different (61.3)
- 読み方: page 1 close (82.9)

**`edge-annual-report`**

- Cover: page 1 alike (97.9)
- Contents: page 1 alike (98.0)
- Key figures: page 1 alike (98.7)
- Curve: page 1 alike (98.4)
- Income: page 1 different (68.8)
- Balance: page 1 alike (96.9)
- Cash flow: pages 1-2 close (76.8 to 81.5)
- Equity: page 1 alike (91.7)
- Segments: page 1 close (77.2)
- Regions: page 1 alike (97.5)
- Months: page 1 close (83.0)
- Budget: page 1 alike (97.3)
- People: page 1 close (90.2); page 2 alike (97.3)
- Assets: pages 1-4 alike (97.3 to 97.4)
- Leases: page 1 alike (93.5)
- Tax: pages 1-2 alike (94.3)
- Notes: pages 1-2 close (80.2 to 86.8)
- Risks: page 1 alike (96.8)
- Five years: page 1 alike (95.4)
- Ledger: pages 1-2 alike (97.5 to 97.6)
- Signatures: page 1 close (75.8)

**`edge-bank-ledger`**

- Balance: pages 1-2 close (94.9 to 96.1)
- Annex A: page 1 close (97.5)
- Annex B: page 1 close (92.2); page 2 alike (98.2)
- Annex C: page 1 close (97.8)
- Postings: pages 1-2 alike (97.4 to 97.6)

**`edge-bare-weighbridge`**

- Tickets, March: pages 1-6 close (87.4 to 90.0)
- Office: pages 1-3 different (11.6 to 34.1)
- Goods: page 1 alike (97.2)
- Carriers: pages 1-2 alike (93.4 to 95.1)
- Log: pages 1-8 alike (95.6 to 98.5)

**`edge-controlling`**

- Quarter: page 1 different (29.6)
- Shops: page 1 different (49.3)
- Base: page 1 alike (96.9)

**`edge-customs-form`**

- Declaration: page 1 close (88.2)
- Warehouse: page 1 alike (96.9)
- Rack: pages 1-5 close (86.5 to 95.7); pages 6-7 different (58.1 to 62.6); pages 8-12 close (93.5 to 95.7)

**`edge-dashboard`**

- Control room: page 1 close (95.5)
- Pivot: page 1 close (85.7)
- Trips: pages 1-12 alike (97.3 to 98.8)

**`edge-ferry-sales`**

- Summary: pages 1-2 close (83.2 to 84.0)
- By route: pages 1-4 alike (97.1 to 97.2)
- Margin: pages 1-8 alike (97.6 to 98.4)
- Price bands: page 1 different (65.7); page 2 close (96.6)
- Months: page 1 alike (98.0)
- Own style: page 1 alike (97.0)
- Chart data: page 1 alike (97.0)
- Tickets: pages 1-11 alike (98.1 to 98.8)

**`edge-inventory`**

- Stock: page 1 alike (94.8)
- Shelves: page 1 close (99.2)
- Work: page 1 close (97.3); page 2 alike (97.3)
- Form: page 1 close (94.4)
- Lists: pages 1-2 alike (98.5 to 98.6)

**`edge-lab-protocol-1904`**

- Protocol: page 1 different (64.4)
- Readings: pages 1-2 alike (90.9 to 93.1)

**`edge-last-cell`**

- Duty: page 1 alike (91.7)

**`edge-loan-and-cover`**

- Offer: page 1 alike (97.7)
- Schedule: pages 1-5 alike (94.4 to 95.3)
- Claims: page 1 alike (97.9)
- Claims by view: page 1 close (96.6)
- Life cover: page 1 alike (98.2)
- North: page 1 alike (96.1)
- South: page 1 alike (96.6)
- West: page 1 alike (96.1)
- Circle: page 1 alike (98.3)
- Checks: page 1 alike (98.2)
- Checks, dashed: page 1 alike (96.9)

**`edge-machine-manual`**

- Title: pages 1-2 close (84.4 to 95.7)
- Overview: page 1 alike (95.7)
- Plan: pages 1-2 alike (95.4 to 97.1)
- Signs (sampler): page 1 alike (96.7); page 2 too many
- Safety: pages 1-2 close (83.1 to 93.8)
- Pictures: pages 1-2 close (95.6 to 95.9)
- Wiring: pages 1-2 close (93.7 to 94.5)
- Service: pages 1-2 close (93.3 to 96.6)

**`edge-meter-round`**

- Readings: pages 1-28 alike (97.3 to 98.8)
- Rounds: pages 1-2 alike (98.0 to 98.4)
- Remarks: page 1 close (83.6); page 2 alike (91.8); pages 3-4 close (88.8 to 89.4); pages 5-6 alike (91.0 to 91.5); page 7 close (89.9); page 8 alike (93.1); page 9 close (86.3); pages 10-16 alike (96.6 to 96.7)
- Key: pages 1-2 alike (92.7 to 92.9)

**`edge-port-week`**

- Berths: pages 1-4 close (94.4 to 95.2)
- Tide: pages 1-2 alike (97.6 to 98.5); page 3 close (89.8)
- Pilots: page 1 alike (95.6)
- By-laws: pages 1-10 alike (93.4 to 99.6)
- Cranes: pages 1-2 close (95.9 to 96.8); pages 3-4 alike (95.9 to 98.4); page 5 close (94.4); page 6 different (27.4); page 7 alike (98.0); page 8 close (88.4)
- Archive: pages 1-4 alike (94.9 to 95.8)
- Late: pages 1-5 close (88.2 to 88.6); page 6 alike (97.7)
- Slip: page 1 alike (98.9)
- Notes: page 1 alike (93.1)

**`edge-program-laboratory`**

- Protocol: page 1 close (77.5)
- Readings: pages 1-4 close (88.2 to 89.9)
- Colours: pages 1-2 alike (97.4 to 97.5)
- Signs: pages 1-2 close (96.5 to 99.0)
- Numbers: pages 1-2 close (97.5 to 97.6)

**`edge-risk-register`**

- Register: pages 1-2 close (83.9 to 86.0); page 3 alike (91.5)
- Load: page 1 close (97.4)
- Signs: page 1 alike (98.0)

**`edge-site-report`**

- Site: pages 1-2 different (23.6 to 32.2); page 3 close (90.3)
- Lake level: page 1 different (57.1)
- Upright: page 1 close (72.9)
- The pit in the round: page 1 different (2.4)
- Survey: page 1 alike (97.8)

**`edge-tender`**

- Cover: pages 1-2 alike (93.5 to 95.9)
- Contents: page 1 close (96.4)
- Conditions: page 1 close (82.4); page 2 different (68.3); pages 3-9 close (72.5 to 87.1); page 10 different (69.7)
- Bill: pages 1-2 alike (97.7 to 97.8); pages 3-21 close (81.5 to 98.1)
- Levels: pages 1-2 alike (95.5 to 97.0)
- Door sign: pages 1-2 close (84.9 to 88.3)
- Areas: pages 1-5 alike (92.4 to 95.2)
- Checks: pages 1-3 alike (96.7 to 97.6)
- Remarks: page 1 alike (96.4)
- Schedule: pages 1-2 close (99.3 to 99.6)
- Long title: pages 1-6 alike (95.4 to 96.3)
- Annex: pages 1-6 different (29.2 to 60.0)
- Envelope: page 1 alike (96.9)
- Wide: pages 1-2 close (80.4 to 84.9)
- Narrow: pages 1-4 alike (93.3 to 96.2)
- Drawings: page 1 alike (96.6)
- Dashes: page 1 close (81.9)

**`edge-waterworks-year`**

- Report: page 1 close (82.0); page 2 different (69.4); pages 3-4 close (84.4 to 85.5)
- Year's figures: pages 1-2 alike (95.1 to 97.1)
- Levels: pages 1-2 alike (96.9 to 98.3)

**`edge-weather-and-market`**

- Weather: page 1 different (64.9)
- Market: page 1 different (63.5)
- Quay: page 1 close (73.1)
- Numbers: page 1 alike (96.4)
