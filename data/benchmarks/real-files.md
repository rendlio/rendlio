# Real workbooks: every page against Excel's page

<!-- Written by tools/real-workbooks/run.ps1 -Publish. Never edited by hand. -->

**88.2 of 100.** That is how alike the pages of 56 real workbooks are to the pages Excel prints of them: the mean over the workbooks of the mean over all pages of each. Excel's own page against itself is 100, an empty sheet is 0, and a page that only one side prints is 0.

**The hard ones: 73.4 of 100**, over 21 more workbooks of our own, each made to bring many of Excel's rarer sides together. They are measured in the same way, have this number to themselves and are in no other, so that the first one can be compared with every earlier one.

Measured on 2026-12-31 with Rendlio Sheets 1.0.2 and Excel 16.0.20625, with the fonts the program brings along and without its formula library, so what a rule with a formula paints is missing here. State of the source: `0934a67f96531ca7b50e2e7b83786a19e20a4b1a` ([what that is](schema.md#the-state)). How it is measured, and how to repeat it: [`tools/real-workbooks`](../../tools/real-workbooks/README.md).

| Workbooks | How many | Likeness | Every page alike | As many pages as Excel, on every sheet | Every number and word there |
|---|--:|--:|--:|--:|--:|
| Our own, made in Excel | 15 | 89.9 | 7 | 15 | 11 |
| Public test workbooks with something on them | 41 | 87.5 | 15 | 30 | 21 |
| **Together** | 56 | 88.2 | 22 | 45 | 32 |
| **The hard ones, by themselves** | 21 | 73.4 | 1 | 14 | 2 |

| Their pages | How many | Alike | Close | Different | Missing | Too many |
|---|--:|--:|--:|--:|--:|--:|
| Our own, made in Excel | 87 | 68 | 17 | 2 | 0 | 0 |
| Public test workbooks with something on them | 11362 | 10240 | 732 | 282 | 10 | 98 |
| **Together** | 11449 | 10308 | 749 | 284 | 10 | 98 |
| **The hard ones, by themselves** | 370 | 79 | 165 | 111 | 4 | 11 |

Alike: 90.0 or more and every word and number on the page. Close: 70.0 or more. Missing: Excel prints the page and we do not. Too many: the other way round. A word is there when the text of the PDF holds it, also when it is cut off on the page. Text that is turned is in no count of words, on either side. Of both, only the likeness knows.

## Beside them, only counted

Excel's templates belong to Microsoft, and private workbooks to their owners. They are measured in the same way, each group by itself, and are in no other number on this page.

| Workbooks | How many | Likeness | Every page alike | As many pages as Excel, on every sheet | Every number and word there |
|---|--:|--:|--:|--:|--:|
| Templates that come with Excel | 7 | 59.6 | 1 | 6 | 5 |
| Templates from Excel's own gallery | 35 | 69.4 | 3 | 29 | 17 |

| Their pages | How many | Alike | Close | Different | Missing | Too many |
|---|--:|--:|--:|--:|--:|--:|
| Templates that come with Excel | 26 | 7 | 5 | 4 | 0 | 10 |
| Templates from Excel's own gallery | 273 | 94 | 111 | 47 | 8 | 13 |

## Where the first difference belongs

What a person names first who looks at both pages, counted over the workbooks of the first number.

| Part | Workbooks |
|---|--:|
| column widths and row heights | 18 |
| table and pivot styles | 6 |
| charts | 3 |
| page breaks and page setup | 3 |
| conditional formatting | 2 |
| shapes and controls | 2 |

## Our own workbooks, worst first

| Workbook | Likeness | Pages: Excel, ours | Words: missing, extra | What is different first |
|---|--:|--:|--:|---|
| `project-plan` | 67.8 | 2, 2 | 0, 0 | The bars of the plan, the weekends and the red line for the day are missing (seen at 46.4, look again) |
| `sales-report` | 75.6 | 11, 11 | 4, 24 | The pie chart is missing (seen at 53.6, look again) |
| `stock-list` | 79.8 | 3, 3 | 0, 0 | The table has no header band, no stripes and no borders (seen at 48.5, look again) |
| `invoice` | 85.5 | 1, 1 | 0, 0 | The table of positions has no header band, no stripes and no borders (seen at 42.8, look again) |
| `wall-plan` | 91.3 | 1, 1 | 0, 0 | nothing |
| `loan-plan-fr` | 91.4 | 5, 5 | 9, 10 | Every twelfth line has no blue band and is not bold (seen at 52.8, look again) |
| `profit-and-loss-de` | 92.6 | 3, 3 | 0, 0 | The columns are too narrow: the last letter of the longest line is cut off (seen at 57.8, look again) |
| `survey` | 92.8 | 5, 5 | 30, 0 | The chart is empty: stacked bars are not drawn (seen at 47.9, look again) |
| `time-sheet` | 93.3 | 2, 2 | 0, 0 | nothing |
| `meeting-minutes` | 94.0 | 2, 2 | 0, 0 | nothing |
| `registration-form` | 95.1 | 1, 1 | 57, 0 | The check boxes are missing (seen at 56.6, look again) |
| `school-timetable-de` | 96.1 | 4, 4 | 0, 0 | nothing |
| `technical-data-sheet` | 96.3 | 1, 1 | 0, 0 | nothing |
| `price-list` | 98.1 | 33, 33 | 0, 0 | nothing |
| `yearly-budget` | 98.2 | 13, 13 | 0, 0 | nothing |

## The public test workbooks with something on them, worst first

| Workbook | Likeness | Pages: Excel, ours | Words: missing, extra | What is different first |
|---|--:|--:|--:|---|
| `PUB-0213` NumberFormatTests | 35.2 | 14, 8 | 699, 0 | The row numbers and column letters are not printed (seen at 30.9, look again) |
| `PUB-0212` NumberFormatApproxTests | 48.2 | 8, 7 | 586, 285 | The row numbers and column letters are not printed (seen at 40.8, look again) |
| `PUB-0111` 57181 | 62.3 | 84, 94 | 273, 198 | The columns are too narrow, and one more is on page 1 (seen at 33.9, look again) |
| `PUB-0225` StructuredRefs-lots-with-lookups | 63.1 | 281, 296 | 0, 0 | The columns are too narrow, and the page fitted to them is larger (seen at 33.9, look again) |
| `PUB-0006` 45540_classic_Footer | 71.9 | 11, 12 | 65, 27 | The columns are too narrow, so the centred page begins further right (seen at 36.6, look again) |
| `PUB-0007` 45540_classic_Header | 72.3 | 11, 12 | 65, 27 | The columns are too narrow, so the centred page begins further right (seen at 37.2, look again) |
| `PUB-0010` 45544 | 74.5 | 10, 10 | 67, 26 | The columns are too narrow, so the centred page begins further right (seen at 38.9, look again) |
| `PUB-0188` ExcelPivotTableSample | 75.1 | 3, 3 | 0, 0 | The table has no header band and no stripes (seen at 54.5, look again) |
| `PUB-0279` dataValidationTableRange | 75.5 | 270, 336 | 40, 40 | The table has no header band, no stripes and no borders (seen at 79.4, look again) |
| `PUB-0020` 47813 | 79.4 | 17, 17 | 0, 0 | The rows are too low, and one more line is on page 1 (seen at 53.2, look again) |
| `PUB-0208` LIBRE_OFFICE-128382-0 | 80.1 | 5, 5 | 52, 41 | The table has no stripes (seen at 37.6, look again) |
| `PUB-0100` 56644 | 81.9 | 5, 6 | 4, 4 | The columns are too narrow, and one more is on page 1 (seen at 40.8, look again) |
| `PUB-0176` ConditionalFormattingSamples | 85.3 | 36, 37 | 23, 23 | The blue box with soft edges behind the title is missing (seen at 44.6, look again) |
| `PUB-0238` WithChartSheet | 85.6 | 9, 9 | 10, 10 | The pivot tables have no bands and no bold totals (seen at 48.8, look again) |
| `PUB-0261` bug66675 | 88.4 | 40, 40 | 0, 1 | The rows are too high, and the columns too narrow (seen at 58.0, look again) |
| `PUB-0181` DataTableCities | 89.1 | 4, 4 | 0, 0 | The scatter chart is missing (seen at 43.6, look again) |
| `PUB-0210` NewStyleConditionalFormattings | 90.5 | 3, 3 | 0, 0 | The columns are too narrow, so one more of them stands on the first page (seen at 41.5, look again) |
| `PUB-0175` CVLKRA-KYC_Download_File_Structure_V3.1 | 92.1 | 67, 64 | 33, 10 | The columns are too narrow (seen at 44.0, look again) |
| `PUB-0008` 45540_form_Footer | 94.9 | 2, 2 | 0, 0 | nothing |
| `PUB-0009` 45540_form_Header | 94.9 | 2, 2 | 0, 0 | nothing |
| `PUB-0148` 60512 | 95.0 | 4, 4 | 0, 0 | nothing |
| `PUB-0198` FormulaEvalTestData_Copy | 95.4 | 116, 119 | 10, 11 | The columns are too narrow, and one more is on page 1 (seen at 42.3, look again) |
| `PUB-0029` 49156 | 96.3 | 2, 2 | 30, 0 | The columns are too narrow (seen at 53.7, look again) |
| `PUB-0191` Excel_file_with_trash_item | 96.3 | 30, 30 | 0, 0 | nothing |
| `PUB-0226` Tables | 96.3 | 12, 12 | 0, 0 | nothing |
| `PUB-0271` clusterfuzz-testcase-minimized-POIXSSFFuzzer-5937385319563264 | 96.3 | 12, 12 | 0, 0 | nothing |
| `PUB-0172` AverageTaxRates | 96.7 | 3, 3 | 0, 0 | nothing |
| `PUB-0289` no_drawing_patriarch | 97.1 | 3321, 3321 | 894, 884 | The columns are too narrow: another column fits on each page, 1,714 pages instead of 3,321 (seen at 16.5, look again) |
| `PUB-0117` 57523 | 97.3 | 27, 27 | 0, 0 | nothing |
| `PUB-0287` mv-calculator-final-2-20-2013 | 97.5 | 84, 84 | 323, 26 | The columns are too narrow, and the last sheet has two pages fewer (seen at 48.5, look again) |
| `PUB-0331` cf-gap-rules-multisheet | 97.9 | 3, 3 | 0, 0 | nothing |
| `PUB-0069` 54288-ref | 98.0 | 14, 14 | 3, 1 | The columns are too narrow (seen at 61.7, look again) |
| `PUB-0070` 54288 | 98.0 | 14, 14 | 3, 1 | The columns are too narrow (seen at 61.7, look again) |
| `PUB-0011` 46535 | 98.4 | 45, 45 | 0, 0 | The first sheet is printed in full size; Excel shrinks it until it fits the page (seen at 47.6, look again) |
| `PUB-0133` 58896 | 98.5 | 108, 108 | 0, 0 | nothing |
| `PUB-0255` bug62181 | 98.6 | 550, 550 | 0, 0 | nothing |
| `PUB-0105` 56702 | 98.8 | 11, 11 | 0, 0 | nothing |
| `PUB-0059` 53105 | 99.0 | 1821, 1821 | 0, 0 | nothing |
| `PUB-0024` 48539 | 99.1 | 1, 1 | 0, 0 | nothing |
| `PUB-0207` LIBRE_OFFICE-116306-0 | 99.1 | 4156, 4156 | 5284, 5276 | The columns are too narrow: 3,826 pages instead of 4,156 (seen at 10.2, look again) |
| `PUB-0050` 51710 | 99.2 | 48, 48 | 0, 0 | nothing |

## The hard workbooks, worst first

| Workbook | Likeness | Pages: Excel, ours | Words: missing, extra | What is different first |
|---|--:|--:|--:|---|
| `edge-site-report` | 45.1 | 7, 7 | 337, 8 | sheet 'Site', page 1: '2026' is on another page |
| `edge-bare-weighbridge` | 49.5 | 20, 21 | 1530, 18 | sheet 'Tickets, March', page 1: from 'tickets' on, words stand 4 pt too far right |
| `edge-port-week` | 52.8 | 38, 47 | 250, 14603 | sheet 'Berths', page 1: '38' is on another page |
| `edge-controlling` | 58.6 | 3, 3 | 182, 0 | sheet 'Quarter', page 1: 'From' is missing |
| `edge-inventory` | 59.9 | 7, 6 | 99, 25 | sheet 'Stock', page 1: from 'spars' on, words stand 4 pt too far left |
| `edge-ferry-sales` | 61.5 | 30, 30 | 102, 66 | sheet 'Summary', page 1: 'Revenue' is on another page |
| `edge-dashboard` | 65.0 | 14, 14 | 56, 13 | sheet 'Control room', page 1: 'Renewed:' is missing |
| `edge-weather-and-market` | 67.0 | 4, 4 | 445, 62 | sheet 'Weather', page 1: 'Wind' is on another page |
| `edge-annual-report` | 72.9 | 29, 28 | 198, 45 | sheet 'Cover', page 1: from 'Annual' on, words stand 40 pt too low |
| `edge-waterworks-year` | 74.1 | 8, 8 | 178, 53 | sheet 'Report', page 1: from 'takes.' on, words stand 4 pt too far left |
| `edge-machine-manual` | 76.9 | 14, 15 | 22, 170 | sheet 'Title', page 1: 'fills' is printed, and Excel does not print it |
| `edge-tender` | 77.1 | 70, 69 | 721, 188 | sheet 'Contents', page 1: '.................................' reads '...................................' |
| `edge-program-laboratory` | 78.4 | 11, 10 | 675, 74 | sheet 'Protocol', page 1: '200' is missing |
| `edge-risk-register` | 80.2 | 5, 5 | 6, 16 | sheet 'Register', page 1: from '24' on, words stand 4 pt too far left |
| `edge-airport-handbook` | 80.5 | 10, 10 | 694, 547 | sheet 'Welcome', page 1: from 'go,' on, words stand 4 pt too far left |
| `edge-lab-protocol-1904` | 81.3 | 3, 3 | 9, 24 | sheet 'Protocol', page 1: from 'protocol' on, words stand 14 pt too far left |
| `edge-customs-form` | 87.6 | 14, 14 | 8, 88 | sheet 'Declaration', page 1: from 'is' on, words stand 4 pt too far left |
| `edge-loan-and-cover` | 88.9 | 15, 15 | 17, 0 | sheet 'Offer', page 1: from 'early' on, words stand 6 pt too far left |
| `edge-last-cell` | 91.7 | 1, 1 | 0, 0 | nothing |
| `edge-meter-round` | 95.6 | 48, 48 | 0, 0 | sheet 'Remarks', page 1: from 'frozen' on, words stand 5 pt too far left |
| `edge-bank-ledger` | 96.4 | 8, 8 | 159, 155 | sheet 'Balance', page 1: from '45,120.75' on, words stand 18 pt too far right |

## Left out

They belong here by their size, and Excel does not print them.

- `PUB-0002` 123233_charts: Excel does not open it
- `PUB-0168` 65016: Excel does not open it
- `PUB-0270` clone_sheet: Excel does not open it

## Every page

Sheet by sheet, with the likeness of its pages; following pages of one kind are one entry.

**`invoice`**

- Invoice: page 1 close (85.5)

**`loan-plan-fr`**

- Prêt: pages 1-4 alike (95.6 to 96.6)
- Par année: page 1 close (71.7)

**`meeting-minutes`**

- Minutes: pages 1-2 alike (92.7 to 95.3)

**`price-list`**

- Cover: page 1 alike (90.6)
- Price list: pages 1-32 alike (97.8 to 98.5)

**`profit-and-loss-de`**

- GuV: page 1 alike (97.1)
- Bilanz: page 1 alike (96.7)
- Erläuterungen: page 1 close (84.0)

**`project-plan`**

- Plan: page 1 different (37.4)
- Risks: page 1 alike (98.1)

**`registration-form`**

- Registration: page 1 close (95.1)

**`sales-report`**

- Report: page 1 close (92.1)
- Data: pages 1-7 close (74.3 to 75.0); page 8 different (65.9)
- Pivot: pages 1-2 close (73.7 to 77.5)

**`school-timetable-de`**

- Klasse 7a: page 1 alike (96.4)
- Klasse 8b: page 1 alike (96.4)
- Klasse 9c: page 1 alike (96.4)
- Termine: page 1 alike (95.1)

**`stock-list`**

- Stock: pages 1-2 close (70.2 to 71.2)
- By place: page 1 alike (97.9)

**`survey`**

- Results: page 1 close (76.5)
- Answers: pages 1-4 alike (96.8 to 96.9)

**`technical-data-sheet`**

- GP 40: page 1 alike (96.3)

**`time-sheet`**

- October: page 1 alike (93.1)
- November: page 1 alike (93.4)

**`wall-plan`**

- Year 2027: page 1 alike (91.3)

**`yearly-budget`**

- Summary: page 1 alike (98.9)
- January: page 1 alike (98.1)
- February: page 1 alike (98.1)
- March: page 1 alike (98.1)
- April: page 1 alike (98.1)
- May: page 1 alike (98.1)
- June: page 1 alike (98.1)
- July: page 1 alike (98.1)
- August: page 1 alike (98.1)
- September: page 1 alike (98.1)
- October: page 1 alike (98.1)
- November: page 1 alike (98.2)
- December: page 1 alike (98.1)

**`PUB-0006`**

- Profile of Class: pages 1-3 alike (92.9 to 95.3); page 4 too many
- Hires by Function: page 1 close (91.2)
- Top Six Functions: page 1 close (74.5); page 2 different (19.0)
- Hires by Industry: page 1 close (95.5)
- Top Five Industries: page 1 close (72.2)
- Hires by Location: page 1 close (90.3); page 2 different (44.7)
- Job Source: page 1 close (92.9)

**`PUB-0007`**

- Profile of Class: pages 1-3 alike (92.9 to 99.0); page 4 too many
- Hires by Function: page 1 close (91.2)
- Top Six Functions: page 1 close (74.5); page 2 different (19.0)
- Hires by Industry: page 1 close (95.5)
- Top Five Industries: page 1 close (72.2)
- Hires by Location: page 1 close (90.3); page 2 different (44.7)
- Job Source: page 1 close (92.9)

**`PUB-0008`**

- Application Form (CEP): pages 1-2 alike (94.4 to 95.3)

**`PUB-0009`**

- Application Form (CEP): pages 1-2 alike (94.5 to 95.3)

**`PUB-0010`**

- Profile of Class: pages 1-2 close (71.9 to 92.6)
- Hires by Function: page 1 close (91.2)
- Top Six Functions: page 1 close (74.5); page 2 different (19.0)
- Hires by Industry: page 1 close (95.5)
- Top Five Industries: page 1 close (72.2)
- Hires by Location: page 1 close (90.3); page 2 different (44.7)
- Job Source: page 1 close (92.9)

**`PUB-0011`**

- Test: page 1 close (83.5)
- CodeLists: pages 1-44 alike (96.9 to 99.1)

**`PUB-0020`**

- Numbers: pages 1-15 close (74.7 to 87.7)
- Chart: page 1 close (84.3)
- SomeJunk: page 1 close (86.1)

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
- SOCO-ENT: pages 1-3 alike (97.7 to 97.8); page 4 close (97.8); page 5 alike (99.1); page 6 close (98.9)
- Midmarks: pages 1-2 alike (97.5 to 98.1)

**`PUB-0070`**

- MIDCON-PJM: pages 1-6 alike (97.3 to 98.4)
- SOCO-ENT: pages 1-3 alike (97.7 to 97.8); page 4 close (97.8); page 5 alike (99.1); page 6 close (98.9)
- Midmarks: pages 1-2 alike (97.5 to 98.1)

**`PUB-0100`**

- samplelist: pages 1-2 close (97.0 to 97.1)
- lists: pages 1-3 alike (98.8 to 99.2); page 4 too many

**`PUB-0105`**

- Sheet1: pages 1-11 alike (98.7 to 98.9)

**`PUB-0111`**

- General: pages 1-42 close (90.5 to 93.4); pages 43-74 different (38.6); pages 75-84 too many
- Detailed_report: pages 1-6 close (88.9 to 96.6)
- Summary_report: pages 1-2 close (90.8 to 95.1)
- Detailed_graph: page 1 different (6.9)
- Summary_graph: page 1 different (6.7)

**`PUB-0117`**

- Node Master: pages 1-7 alike (97.9 to 98.3)
- Attribute Master: pages 1-20 alike (95.2 to 97.7)

**`PUB-0133`**

- Sheet0: pages 1-108 alike (98.2 to 100.0)

**`PUB-0148`**

- Distribution Rome: pages 1-4 alike (94.8 to 95.3)

**`PUB-0172`**

- Avgtxfull: page 1 alike (96.8)
- Avgtxmod: page 1 alike (96.7)
- Avgselemp: page 1 alike (96.7)

**`PUB-0175`**

- KYC HEADER: page 1 alike (98.1)
- KYC: pages 1-2 alike (96.8 to 96.9); page 3 close (83.4); page 4 alike (96.0); page 5 close (96.2); pages 6-14 alike (96.5 to 97.0); pages 15-17 close (96.7 to 97.1); pages 18-19 alike (96.4 to 97.1)
- ADDL INFO: page 1 different (69.8)
- KYC TRAILER: page 1 alike (98.5)
- KYC Update Type: page 1 alike (97.0)
- Addtl KYC Update Type: page 1 alike (98.0)
- Entity Type: page 1 alike (96.8)
- Document & EXEMPTED &  PAN COPY: page 1 alike (96.7)
- IPV Status: pages 1-2 alike (97.6 to 97.8)
- Identity Proof: pages 1-2 alike (97.0 to 99.3)
- Address Proof: page 1 alike (93.8)
- Gender: page 1 alike (97.0)
- Marital Status: page 1 alike (97.1)
- Exempt Category: pages 1-2 alike (96.5 to 99.1)
- Company Type: pages 1-2 alike (96.8 to 99.0)
- Nationality: page 1 alike (97.1)
- Residential Status: pages 1-2 alike (96.9 to 98.9)
- NRI Residential Status Proof: page 1 alike (97.0)
- Occupation: pages 1-2 alike (95.9 to 96.5)
- Income Slab: page 1 close (97.9)
- PEP Status: pages 1-2 alike (97.3 to 98.7)
- KYC Status: pages 1-2 alike (96.3 to 97.4)
- Rejection Reasons: pages 1-6 alike (95.3 to 96.8); pages 7-9 missing
- Relationship Status: page 1 alike (96.6)
- Document submission Details: page 1 alike (97.3)
- State Master: page 1 alike (96.9)
- Country Master: pages 1-5 alike (96.9 to 97.0)
- Dump Type: page 1 alike (98.6)
- KYC_MODE: page 1 alike (99.1)

**`PUB-0176`**

- Home: pages 1-2 alike (93.3 to 95.4)
- Products1: page 1 close (88.2)
- Products2: page 1 alike (96.8)
- Book tour: page 1 close (93.0)
- Grades: pages 1-2 close (86.5 to 87.8)
- Customers1: pages 1-2 alike (90.3 to 98.8)
- Quarters: pages 1-6 close (87.3 to 96.5)
- Bike rating: page 1 different (68.5); page 2 alike (92.2)
- FY months: pages 1-2 close (77.0 to 88.8)
- Regional sales: page 1 close (89.4); page 2 different (63.1)
- Regional sales2: page 1 alike (90.1); page 2 different (63.1)
- Regional sales3: page 1 close (89.6); page 2 different (63.1)
- Mountains: pages 1-2 close (87.5 to 93.5)
- Category sales: page 1 alike (95.5)
- Banded rows: page 1 close (75.1); page 2 alike (90.1)
- Compare to totals: page 1 close (92.3); page 2 alike (97.4); page 3 close (78.8); page 4 too many
- Products3: page 1 close (94.5)
- Customers2: page 1 close (83.9); page 2 alike (91.2)

**`PUB-0181`**

- Formula: page 1 alike (98.6)
- Table: pages 1-2 close (82.4 to 82.7)
- PivotTable: page 1 alike (92.6)

**`PUB-0188`**

- Tabelle1: page 1 close (75.7)
- Tabelle2: page 1 close (73.6)
- Tabelle3: page 1 close (76.1)

**`PUB-0191`**

- Teams: pages 1-30 alike (91.6 to 98.9)

**`PUB-0198`**

- EverythingTests: pages 1-28 alike (96.5 to 98.4); page 29 close (98.9); page 30 alike (98.2); page 31 close (98.0); pages 32-44 alike (97.8 to 100.0); pages 45-46 close (94.5 to 98.9); pages 47-52 alike (97.0 to 98.7); page 53 close (97.7); page 54 alike (98.6); page 55 close (98.6); pages 56-108 alike (95.5 to 100.0); page 109 different (0.0); pages 110-112 too many
- FinanceLibTests: pages 1-4 alike (97.0 to 99.5)
- StatsLibTests: pages 1-2 alike (98.7 to 99.1)
- misc: page 1 alike (97.7)

**`PUB-0207`**

- Documents Per Project: pages 1-30 close (98.1 to 99.0); pages 31-32 alike (98.9 to 99.0); page 33 close (98.8); page 34 alike (99.0); pages 35-36 close (98.9); pages 37-38 alike (98.9 to 99.0); pages 39-48 close (98.7 to 98.9); pages 49-50 alike (98.8); pages 51-61 close (98.0 to 98.7); pages 62-63 alike (98.8); pages 64-80 close (98.3 to 98.9); pages 81-86 alike (98.7 to 98.9); page 87 different (37.8); page 88 alike (98.9); pages 89-101 close (98.1 to 98.9); page 102 alike (98.5); pages 103-141 close (97.0 to 98.9); page 142 alike (98.8); pages 143-148 close (97.9 to 98.8); page 149 alike (98.6); pages 150-151 close (98.7 to 98.9); page 152 alike (99.0); page 153 close (99.0); pages 154-158 alike (98.7 to 99.1); page 159 close (98.4); pages 160-161 alike (98.3 to 98.4); pages 162-163 close (87.3 to 87.5); pages 164-167 alike (97.8 to 99.0); pages 168-209 close (98.3 to 99.1); page 210 alike (99.1); pages 211-234 close (98.8 to 99.1); page 235 alike (99.1); pages 236-259 close (98.7 to 99.1); page 260 different (31.0); pages 261-276 close (98.5 to 99.0); pages 277-278 alike (98.8 to 98.9); pages 279-294 close (98.6 to 99.1); page 295 alike (99.0); page 296 close (98.9); pages 297-298 alike (98.9 to 99.0); pages 299-316 close (98.1 to 99.0); page 317 alike (99.0); pages 318-321 close (98.9 to 99.0); pages 322-324 alike (99.1); page 325 close (99.2); pages 326-344 alike (99.0 to 99.2); page 345 close (99.1); page 346 alike (99.1); page 347 close (97.5); pages 348-432 alike (98.5 to 99.2); page 433 different (28.9); pages 434-605 alike (97.7 to 99.8); page 606 different (26.9); pages 607-778 alike (97.7 to 99.8); page 779 different (28.2); pages 780-951 alike (97.6 to 99.8); page 952 different (28.4); pages 953-1124 alike (97.6 to 99.8); page 1125 different (29.1); pages 1126-1297 alike (97.5 to 99.8); page 1298 different (27.7); pages 1299-1470 alike (97.7 to 99.8); page 1471 different (28.8); pages 1472-1643 alike (97.4 to 99.6); page 1644 different (29.2); pages 1645-1816 alike (97.3 to 99.7); page 1817 different (28.1); pages 1818-1989 alike (97.8 to 99.8); page 1990 different (28.4); pages 1991-2162 alike (97.7 to 99.8); page 2163 different (28.4); pages 2164-2335 alike (97.9 to 99.8); page 2336 different (27.9); pages 2337-2508 alike (97.8 to 99.8); page 2509 different (28.4); pages 2510-2681 alike (97.6 to 99.8); page 2682 different (28.4); pages 2683-2854 alike (97.5 to 99.8); page 2855 different (28.4); pages 2856-3027 alike (97.6 to 99.8); page 3028 different (28.4); pages 3029-3200 alike (97.5 to 99.8); page 3201 different (28.4); pages 3202-3373 alike (97.6 to 99.8); page 3374 different (29.5); pages 3375-3546 alike (97.2 to 99.8); page 3547 different (28.4); pages 3548-3719 alike (97.4 to 99.8); page 3720 different (28.4); pages 3721-3892 alike (97.7 to 99.8); page 3893 different (28.4); pages 3894-4065 alike (96.3 to 99.8); page 4066 different (28.4); pages 4067-4152 alike (99.6 to 99.8)
- Documents Analysis: page 1 close (80.0); page 2 different (60.5); page 3 close (85.1); page 4 different (65.0)

**`PUB-0208`**

- Basic features: pages 1-2 different (66.9 to 68.4)
- Advanced features: pages 1-2 alike (90.2 to 91.8); page 3 close (83.3)

**`PUB-0210`**

- CF: pages 1-2 alike (98.4 to 98.7); page 3 close (74.4)

**`PUB-0212`**

- Flags: page 1 different (47.3)
- Tests: pages 1-6 different (44.5 to 59.6); page 7 missing

**`PUB-0213`**

- Flags: page 1 different (47.9)
- Tests: pages 1-7 different (59.6 to 65.2); pages 8-13 missing

**`PUB-0225`**

- Profile: page 1 alike (93.6)
- List: pages 1-2 alike (94.6 to 95.0)
- Query: pages 1-3 close (70.7 to 72.7); pages 4-5 different (68.5 to 69.9); pages 6-16 close (70.9 to 72.8); pages 17-29 different (64.6 to 69.8); pages 30-32 close (70.8 to 71.1); page 33 different (69.8); pages 34-41 close (70.9 to 76.9); page 42 different (69.7); pages 43-51 close (70.0 to 77.5); pages 52-53 different (64.4 to 64.7); pages 54-65 close (70.6 to 77.6); pages 66-78 different (64.5 to 69.6); pages 79-81 close (71.5 to 75.2); pages 82-177 different (53.7 to 67.4); pages 178-179 close (71.7 to 72.8); pages 180-243 different (53.2 to 69.9)
- dropdowns: pages 1-2 alike (98.9 to 99.1)
- query2: pages 1-33 close (79.0 to 83.4); pages 34-48 too many

**`PUB-0226`**

- Exp1: page 1 alike (97.5)
- Exp2 (2): page 1 alike (93.7)
- Exp3 (2): page 1 alike (94.1)
- Exp4: page 1 alike (98.1)
- Exp5: page 1 alike (97.0)
- Exp6 (2): page 1 alike (94.4)
- Exp7 (2): page 1 alike (94.0)
- Exp8: page 1 alike (98.3)
- Exp9: page 1 alike (97.3)
- Exp10 (2): page 1 alike (97.0)
- Exp11 (2): page 1 alike (96.2)
- Exp12: page 1 alike (98.2)

**`PUB-0238`**

- Sheet1: page 1 alike (98.1)
- Sheet6: pages 1-2 close (83.6 to 89.9)
- Sheet5: pages 1-2 close (88.7 to 89.6)
- Sheet4: page 1 close (81.9)
- Sheet3: page 1 alike (97.9)
- Sheet2: page 1 alike (97.9)
- Chart2: page 1 different (42.6)

**`PUB-0255`**

- List 2: pages 1-550 alike (97.0 to 98.9)

**`PUB-0261`**

- WGT-D01 By Production Day: pages 1-11 close (73.0 to 86.2); pages 12-24 alike (90.8 to 98.5)
- WGT-D01 by Nomination Point: pages 1-7 close (70.6 to 74.1); pages 8-16 alike (96.7 to 98.9)

**`PUB-0271`**

- Exp1: page 1 alike (97.5)
- Exp2 (2): page 1 alike (93.7)
- Exp3 (2): page 1 alike (94.1)
- Exp4: page 1 alike (98.1)
- Exp5: page 1 alike (97.0)
- Exp6 (2): page 1 alike (94.4)
- Exp7 (2): page 1 alike (94.0)
- Exp8: page 1 alike (98.3)
- Exp9: page 1 alike (97.3)
- Exp10 (2): page 1 alike (97.0)
- Exp11 (2): page 1 alike (96.2)
- Exp12: page 1 alike (98.2)

**`PUB-0279`**

- County Ranking: page 1 close (76.7)
- xdropdown: pages 1-68 close (72.9 to 81.0); pages 69-134 alike (100.0); page 135 close (88.0); pages 136-201 alike (100.0); page 202 close (78.3); pages 203-269 alike (99.1 to 100.0); pages 270-335 too many

**`PUB-0287`**

- User Guide: pages 1-8 close (72.9 to 100.0)
- MV Calculator: page 1 close (96.8); page 2 alike (98.1); page 3 close (97.2); pages 4-6 alike (96.7 to 100.0)
- MV Cont. Table - Medical: pages 1-26 alike (97.5 to 99.0)
- MV Cont. Table - Rx Only: pages 1-12 alike (97.3 to 100.0)
- MV Cont. Table - Combined: pages 1-32 alike (97.5 to 99.3)

**`PUB-0289`**

- Лист 1: pages 1-251 alike (96.1 to 98.1); page 252 close (97.0); pages 253-935 alike (93.8 to 98.2); page 936 close (95.6); pages 937-1123 alike (95.9 to 98.3); page 1124 close (96.3); pages 1125-1127 alike (96.1 to 96.3); page 1128 close (96.0); pages 1129-1132 alike (96.0 to 96.5); page 1133 close (96.3); pages 1134-1146 alike (95.8 to 96.7); page 1147 close (96.0); pages 1148-1160 alike (95.8 to 96.6); page 1161 close (96.3); page 1162 alike (96.4); pages 1163-1166 close (96.0 to 96.6); pages 1167-1169 alike (96.0 to 96.8); page 1170 close (96.3); pages 1171-1188 alike (95.9 to 96.8); page 1189 close (95.8); pages 1190-1198 alike (96.2 to 96.9); page 1199 close (96.1); pages 1200-1203 alike (96.4 to 96.7); page 1204 close (96.2); pages 1205-1214 alike (96.2 to 96.7); page 1215 close (96.6); page 1216 alike (96.8); pages 1217-1218 close (95.9 to 96.0); pages 1219-1261 alike (96.1 to 96.7); pages 1262-1263 close (95.5 to 95.9); pages 1264-1279 alike (96.1 to 96.5); pages 1280-1282 close (96.1 to 96.4); pages 1283-1304 alike (96.2 to 96.7); pages 1305-1306 close (96.2 to 96.3); pages 1307-1308 alike (96.3); page 1309 close (96.0); pages 1310-1314 alike (96.1 to 96.4); page 1315 close (95.9); pages 1316-1330 alike (96.2 to 96.7); page 1331 close (96.3); pages 1332-1334 alike (96.3 to 96.6); page 1335 close (96.5); pages 1336-1359 alike (95.8 to 96.7); page 1360 close (96.5); pages 1361-1364 alike (96.6); pages 1365-1367 close (94.2 to 96.1); page 1368 alike (96.4); pages 1369-1370 close (94.3 to 94.9); pages 1371-1374 alike (95.9 to 96.5); page 1375 close (96.2); pages 1376-1381 alike (96.1 to 96.4); page 1382 close (96.1); pages 1383-1391 alike (96.1 to 96.9); page 1392 close (95.8); pages 1393-1394 alike (96.4 to 96.7); page 1395 close (95.5); pages 1396-1402 alike (96.6 to 96.8); page 1403 close (96.2); pages 1404-1416 alike (91.3 to 96.5); page 1417 close (96.2); pages 1418-1487 alike (96.0 to 96.6); pages 1488-1489 close (96.2); pages 1490-1504 alike (96.2 to 96.4); page 1505 close (95.9); pages 1506-1518 alike (96.2 to 96.7); page 1519 close (96.4); pages 1520-1535 alike (96.0 to 96.7); page 1536 close (96.5); pages 1537-1560 alike (96.1 to 96.7); page 1561 close (96.1); pages 1562-1645 alike (96.1 to 96.8); page 1646 close (96.4); pages 1647-1668 alike (95.7 to 96.9); pages 1669-1671 close (93.0 to 95.6); pages 1672-1675 alike (96.0 to 96.5); page 1676 close (96.3); pages 1677-1687 alike (96.2 to 96.9); page 1688 close (96.5); pages 1689-1701 alike (96.0 to 96.8); pages 1702-1703 close (95.7 to 95.8); pages 1704-1709 alike (95.9 to 96.7); page 1710 close (96.1); pages 1711-1725 alike (96.0 to 96.7); pages 1726-1727 close (95.9 to 96.4); pages 1728-1735 alike (96.0 to 96.2); pages 1736-1737 close (96.0); pages 1738-1757 alike (92.5 to 96.6); page 1758 close (96.1); pages 1759-1760 alike (96.3 to 96.4); pages 1761-1781 close (88.8 to 93.5); pages 1782-1793 alike (96.0 to 96.7); pages 1794-1795 close (96.0 to 96.1); pages 1796-1798 alike (96.2 to 96.3); page 1799 close (96.0); pages 1800-1816 alike (96.0 to 96.6); page 1817 close (95.7); pages 1818-1829 alike (95.9 to 96.6); page 1830 close (95.6); pages 1831-1836 alike (96.4 to 96.7); page 1837 close (96.1); page 1838 alike (96.3); page 1839 close (96.0); pages 1840-1853 alike (96.0 to 96.8); page 1854 close (89.2); pages 1855-1857 alike (96.2 to 96.5); pages 1858-1859 close (95.7 to 96.6); pages 1860-1862 alike (96.5 to 96.6); pages 1863-1864 close (96.3 to 96.4); pages 1865-1909 alike (95.9 to 96.7); page 1910 close (96.2); pages 1911-1925 alike (95.9 to 96.4); page 1926 close (95.9); pages 1927-1931 alike (96.1 to 96.5); page 1932 close (96.1); pages 1933-1934 alike (96.2 to 96.5); page 1935 close (95.9); pages 1936-1943 alike (96.0 to 96.4); page 1944 close (95.9); pages 1945-1953 alike (95.8 to 96.4); page 1954 close (95.7); pages 1955-1980 alike (95.5 to 96.7); page 1981 close (96.1); pages 1982-1987 alike (96.3 to 96.6); pages 1988-1989 close (96.2 to 96.3); pages 1990-1991 alike (96.5 to 96.7); page 1992 close (96.4); pages 1993-1997 alike (96.5 to 96.7); pages 1998-1999 close (96.4 to 96.5); page 2000 alike (96.5); pages 2001-2003 close (96.2 to 96.5); pages 2004-2014 alike (92.7 to 96.6); page 2015 close (96.0); pages 2016-2021 alike (96.1 to 96.6); page 2022 close (96.4); pages 2023-2027 alike (96.5 to 96.6); page 2028 close (96.1); pages 2029-2036 alike (96.3 to 96.6); page 2037 close (96.2); pages 2038-2105 alike (95.8 to 96.8); page 2106 close (96.0); pages 2107-2118 alike (96.1 to 96.4); pages 2119-2121 close (96.0 to 96.6); pages 2122-2127 alike (96.1 to 96.8); page 2128 close (93.5); pages 2129-2135 alike (96.3 to 97.0); page 2136 close (95.4); pages 2137-2154 alike (96.0 to 96.8); pages 2155-2156 close (95.8 to 96.5); pages 2157-2166 alike (96.2 to 96.8); page 2167 close (96.3); pages 2168-2179 alike (96.1 to 96.6); page 2180 close (96.3); pages 2181-2207 alike (96.1 to 96.8); page 2208 close (96.3); pages 2209-3321 alike (96.1 to 98.5)

**`PUB-0331`**

- Text: page 1 alike (98.2)
- Numbers: page 1 alike (97.3)
- Dates: page 1 alike (98.2)

**`edge-airport-handbook`**

- Welcome: page 1 close (75.0)
- Phrases: pages 1-6 close (80.8 to 95.8)
- Signs: page 1 close (74.6)
- العربية: page 1 different (45.4)
- 読み方: page 1 close (82.9)

**`edge-annual-report`**

- Cover: page 1 different (68.7)
- Contents: page 1 close (97.9)
- Key figures: page 1 different (44.2)
- Curve: page 1 alike (98.6)
- Income: page 1 different (68.7)
- Balance: page 1 different (35.2)
- Cash flow: pages 1-2 close (76.1 to 81.5)
- Equity: page 1 alike (91.7)
- Segments: page 1 different (33.5)
- Regions: page 1 different (61.7)
- Months: page 1 different (48.7)
- Budget: page 1 alike (97.3)
- People: page 1 different (60.4); page 2 missing
- Assets: pages 1-4 close (97.2 to 97.3)
- Leases: page 1 close (93.6)
- Tax: pages 1-2 close (94.3)
- Notes: pages 1-2 close (80.2 to 86.8)
- Risks: page 1 close (95.5)
- Five years: page 1 different (27.1)
- Ledger: pages 1-2 different (56.3 to 60.5)
- Signatures: page 1 close (73.0)

**`edge-bank-ledger`**

- Balance: pages 1-2 close (94.8 to 96.0)
- Annex A: page 1 close (97.4)
- Annex B: page 1 close (92.2); page 2 alike (98.2)
- Annex C: page 1 close (97.8)
- Postings: pages 1-2 alike (97.4 to 97.6)

**`edge-bare-weighbridge`**

- Tickets, March: pages 1-6 different (40.6 to 51.8)
- Office: pages 1-3 different (7.9 to 26.9); page 4 too many
- Goods: page 1 close (74.0)
- Carriers: pages 1-2 different (65.1 to 66.9)
- Log: pages 1-4 different (45.7 to 59.0); pages 5-7 close (70.9 to 73.1); page 8 different (61.1)

**`edge-controlling`**

- Quarter: page 1 different (29.6)
- Shops: page 1 different (49.4)
- Base: page 1 alike (96.9)

**`edge-customs-form`**

- Declaration: page 1 close (88.2)
- Warehouse: page 1 alike (91.4)
- Rack: pages 1-2 close (94.7 to 94.9); page 3 different (67.3); pages 4-5 close (94.9); pages 6-7 different (61.6 to 65.7); pages 8-12 close (93.6 to 95.3)

**`edge-dashboard`**

- Control room: page 1 close (80.6)
- Pivot: page 1 different (44.3)
- Trips: pages 1-5 close (71.4 to 72.7); pages 6-12 different (55.9 to 63.1)

**`edge-ferry-sales`**

- Summary: pages 1-2 different (43.2 to 58.2)
- By route: pages 1-4 different (40.1 to 52.0)
- Margin: pages 1-4 different (25.7 to 60.2); page 5 close (76.9); pages 6-8 different (41.4 to 49.5)
- Price bands: page 1 different (53.5); page 2 close (72.0)
- Months: page 1 different (65.3)
- Own style: page 1 different (56.9)
- Chart data: page 1 close (80.6)
- Tickets: pages 1-11 close (77.3 to 78.8)

**`edge-inventory`**

- Stock: page 1 close (74.2)
- Shelves: page 1 different (57.0)
- Work: page 1 different (54.7); page 2 missing
- Form: page 1 close (79.0)
- Lists: pages 1-2 close (77.2 to 77.5)

**`edge-lab-protocol-1904`**

- Protocol: page 1 different (64.4)
- Readings: pages 1-2 close (86.0 to 93.6)

**`edge-last-cell`**

- Duty: page 1 alike (91.7)

**`edge-loan-and-cover`**

- Offer: page 1 different (57.2)
- Schedule: pages 1-5 alike (94.4 to 95.3)
- Claims: page 1 alike (97.9)
- Claims by view: page 1 close (96.6)
- Life cover: page 1 different (57.7)
- North: page 1 alike (96.1)
- South: page 1 alike (96.6)
- West: page 1 alike (96.1)
- Circle: page 1 alike (98.3)
- Checks: page 1 alike (98.0)
- Checks, dashed: page 1 different (63.6)

**`edge-machine-manual`**

- Title: pages 1-2 close (78.3 to 95.4)
- Overview: page 1 close (78.8)
- Plan: page 1 alike (97.1); page 2 close (95.4)
- Signs (sampler): page 1 close (79.5); page 2 too many
- Safety: pages 1-2 close (83.1 to 93.6)
- Pictures: pages 1-2 close (82.8 to 82.9)
- Wiring: pages 1-2 close (83.1 to 85.2)
- Service: page 1 close (75.6); page 2 different (42.3)

**`edge-meter-round`**

- Readings: pages 1-28 alike (97.3 to 98.8)
- Rounds: pages 1-2 alike (98.0 to 98.4)
- Remarks: page 1 close (83.6); page 2 alike (91.8); pages 3-4 close (88.8 to 89.4); pages 5-6 alike (91.0 to 91.4); page 7 close (89.9); page 8 alike (93.1); page 9 close (85.9); pages 10-16 alike (95.6 to 96.6)
- Key: pages 1-2 alike (92.8)

**`edge-port-week`**

- Berths: pages 1-4 different (45.4 to 62.3)
- Tide: page 1 alike (97.5); page 2 close (98.3); page 3 different (66.4)
- Pilots: page 1 different (53.6)
- By-laws: page 1 alike (96.8); pages 2-3 different (40.6 to 46.3); page 4 alike (97.9); pages 5-10 different (0.6 to 41.0); pages 11-18 too many
- Cranes: pages 1-5 close (87.3 to 98.1); page 6 different (27.0); pages 7-8 close (77.0 to 94.8); page 9 too many
- Archive: pages 1-4 different (48.9 to 58.2)
- Late: pages 1-6 close (85.5 to 97.5)
- Slip: page 1 alike (98.9)
- Notes: page 1 alike (93.1)

**`edge-program-laboratory`**

- Protocol: page 1 close (74.1)
- Readings: pages 1-4 close (87.0 to 89.0)
- Colours: page 1 different (46.8); page 2 missing
- Signs: pages 1-2 close (96.2 to 98.6)
- Numbers: pages 1-2 close (96.9 to 97.1)

**`edge-risk-register`**

- Register: page 1 close (70.4); pages 2-3 different (68.1 to 68.8)
- Load: page 1 close (97.4)
- Signs: page 1 close (96.5)

**`edge-site-report`**

- Site: pages 1-2 different (23.6 to 31.5); page 3 close (82.0)
- Lake level: page 1 different (34.7)
- Upright: page 1 different (50.8)
- The pit in the round: page 1 different (2.4)
- Survey: page 1 alike (90.5)

**`edge-tender`**

- Cover: pages 1-2 alike (93.6 to 95.5)
- Contents: page 1 close (96.4)
- Conditions: page 1 close (82.0); page 2 different (67.8); pages 3-9 close (71.2 to 86.4); page 10 different (69.5)
- Bill: page 1 alike (97.6); pages 2-21 close (81.5 to 98.0)
- Levels: pages 1-2 alike (95.5 to 97.0)
- Door sign: pages 1-2 close (85.2 to 88.3)
- Areas: pages 1-5 close (93.2 to 95.4)
- Checks: pages 1-2 different (55.6 to 57.7); page 3 missing
- Remarks: page 1 different (36.7)
- Schedule: pages 1-2 different (26.7 to 29.5)
- Long title: pages 1-6 close (95.4 to 96.3)
- Annex: pages 1-6 different (1.5 to 44.8)
- Envelope: page 1 alike (96.8)
- Wide: pages 1-2 close (80.0 to 83.6)
- Narrow: pages 1-4 close (86.3 to 96.1)
- Drawings: page 1 different (41.9)
- Dashes: page 1 close (80.5)

**`edge-waterworks-year`**

- Report: pages 1-2 different (62.3 to 66.3); pages 3-4 close (74.8 to 76.0)
- Year's figures: pages 1-2 alike (95.0 to 97.1)
- Levels: pages 1-2 different (55.1 to 66.0)

**`edge-weather-and-market`**

- Weather: page 1 different (42.2)
- Market: page 1 different (56.4)
- Quay: page 1 close (73.1)
- Numbers: page 1 alike (96.4)
