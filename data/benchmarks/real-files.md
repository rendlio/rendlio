# Real workbooks: every page against Excel's page

<!-- Written by tools/real-workbooks/run.ps1 -Publish. Never edited by hand. -->

**80.3 of 100.** That is how alike the pages of 56 real workbooks are to the pages Excel prints of them: the mean over the workbooks of the mean over all pages of each. Excel's own page against itself is 100, an empty sheet is 0, and a page that only one side prints is 0.

Measured on 2026-12-29 with Rendlio Sheets 1.0.2 and Excel 16.0.20625, with the fonts the program brings along. How it is measured, and how to repeat it: [`tools/real-workbooks`](../../tools/real-workbooks/README.md).

| Workbooks | How many | Likeness | Every page alike | As many pages as Excel, on every sheet | Every number and word there |
|---|--:|--:|--:|--:|--:|
| Our own, made in Excel | 15 | 77.4 | 1 | 15 | 12 |
| Public test workbooks with something on them | 41 | 81.3 | 10 | 27 | 16 |
| **Together** | 56 | 80.3 | 11 | 42 | 28 |

| Their pages | How many | Alike | Close | Different | Missing | Too many |
|---|--:|--:|--:|--:|--:|--:|
| Our own, made in Excel | 87 | 13 | 53 | 21 | 0 | 0 |
| Public test workbooks with something on them | 11363 | 8933 | 1933 | 381 | 17 | 99 |
| **Together** | 11450 | 8946 | 1986 | 402 | 17 | 99 |

Alike: 90.0 or more and every word and number on the page. Close: 70.0 or more. Missing: Excel prints the page and we do not. Too many: the other way round. A word is there when the text of the PDF holds it, also when it is cut off on the page. Text that is turned is in no count of words, on either side. Of both, only the likeness knows.

## Beside them, only counted

Excel's templates belong to Microsoft, and private workbooks to their owners. They are measured in the same way, each group by itself, and are in no other number on this page.

| Workbooks | How many | Likeness | Every page alike | As many pages as Excel, on every sheet | Every number and word there |
|---|--:|--:|--:|--:|--:|
| Templates that come with Excel | 7 | 53.4 | 1 | 5 | 5 |
| Templates from Excel's own gallery | 35 | 60.1 | 0 | 29 | 13 |

| Their pages | How many | Alike | Close | Different | Missing | Too many |
|---|--:|--:|--:|--:|--:|--:|
| Templates that come with Excel | 26 | 7 | 2 | 6 | 1 | 10 |
| Templates from Excel's own gallery | 263 | 27 | 67 | 66 | 100 | 3 |

## Where the first difference belongs

What a person names first who looks at both pages, counted over the workbooks that may be named.

| Part | Workbooks |
|---|--:|
| column widths and row heights | 19 |
| conditional formatting | 8 |
| table and pivot styles | 6 |
| page breaks and page setup | 4 |
| charts | 3 |
| cell formats | 2 |
| shapes and controls | 2 |
| text in cells | 1 |

## Our own workbooks, worst first

| Workbook | Likeness | Pages: Excel, ours | Words: missing, extra | What is different first |
|---|--:|--:|--:|---|
| `project-plan` | 60.0 | 2, 2 | 0, 0 | The bars, the weekends and the red line for the day are missing (seen at 42.3, look again) |
| `stock-list` | 64.4 | 3, 3 | 0, 0 | The table has no header band, no stripes and no borders (seen at 48.5, look again) |
| `loan-plan-fr` | 67.8 | 5, 5 | 0, 0 | Every twelfth line has no blue band and is not bold (seen at 52.8, look again) |
| `survey` | 67.9 | 5, 5 | 65, 0 | The chart is empty: stacked bars are not drawn (seen at 43.7, look again) |
| `price-list` | 68.6 | 33, 33 | 0, 0 | Page breaks set by hand are left out on a sheet fitted to one page wide: the groups run into each other, 25 pages instead of 33 (seen at 32.7, look again) |
| `sales-report` | 71.1 | 11, 11 | 18, 6 | The pie chart is missing (seen at 53.6, look again) |
| `meeting-minutes` | 72.3 | 2, 2 | 0, 0 | The text after a bold beginning is bold too: every item is bold from the first word to the last (seen at 53.2, look again) |
| `wall-plan` | 75.1 | 1, 1 | 0, 0 | Weekends, holidays and duties have no colour (seen at 54.3, look again) |
| `invoice` | 77.8 | 1, 1 | 0, 0 | The table of positions has no header band, no stripes and no borders (seen at 42.8, look again) |
| `profit-and-loss-de` | 78.4 | 3, 3 | 0, 0 | The lines between the rows are grey dots; Excel prints them solid and black (seen at 57.3, look again) |
| `school-timetable-de` | 88.5 | 4, 4 | 0, 0 | The timetable is smaller: the columns are narrower, and the page is fitted to them (seen at 52.5, look again) |
| `time-sheet` | 89.5 | 2, 2 | 0, 0 | Weekends and holidays are not shaded (seen at 59.2, look again) |
| `registration-form` | 92.6 | 1, 1 | 57, 0 | The check boxes are missing (seen at 56.6, look again) |
| `yearly-budget` | 93.8 | 13, 13 | 0, 0 | The colour scale in the last line of the summary is missing (seen at 58.4, look again) |
| `technical-data-sheet` | 93.9 | 1, 1 | 0, 0 | nothing |

## The public test workbooks with something on them, worst first

| Workbook | Likeness | Pages: Excel, ours | Words: missing, extra | What is different first |
|---|--:|--:|--:|---|
| `PUB-0213` NumberFormatTests | 34.8 | 14, 8 | 699, 0 | The row numbers and column letters are not printed (seen at 30.9, look again) |
| `PUB-0212` NumberFormatApproxTests | 48.4 | 8, 7 | 586, 285 | The row numbers and column letters are not printed (seen at 40.8, look again) |
| `PUB-0111` 57181 | 53.9 | 84, 92 | 277, 194 | The columns are too narrow, and one more is on page 1 (seen at 33.9, look again) |
| `PUB-0225` StructuredRefs-lots-with-lookups | 60.1 | 281, 296 | 14, 142 | The columns are too narrow, and the page fitted to them is larger (seen at 33.9, look again) |
| `PUB-0210` NewStyleConditionalFormattings | 63.6 | 3, 3 | 0, 0 | None of the colours, bars and icons is there (seen at 31.9, look again) |
| `PUB-0006` 45540_classic_Footer | 64.1 | 11, 11 | 75, 10 | The columns are too narrow, so the centred page begins further right (seen at 36.6, look again) |
| `PUB-0007` 45540_classic_Header | 64.8 | 11, 11 | 75, 10 | The columns are too narrow, so the centred page begins further right (seen at 37.2, look again) |
| `PUB-0020` 47813 | 66.6 | 17, 16 | 9, 0 | The rows are too low, and one more line is on page 1 (seen at 53.2, look again) |
| `PUB-0010` 45544 | 66.7 | 10, 9 | 77, 9 | The columns are too narrow, so the centred page begins further right (seen at 38.9, look again) |
| `PUB-0188` ExcelPivotTableSample | 72.2 | 3, 3 | 0, 0 | The table has no header band and no stripes (seen at 54.5, look again) |
| `PUB-0175` CVLKRA-KYC_Download_File_Structure_V3.1 | 74.1 | 67, 65 | 175, 120 | The columns are too narrow (seen at 44.0, look again) |
| `PUB-0279` dataValidationTableRange | 74.3 | 270, 336 | 73, 40 | The table has no header band, no stripes and no borders (seen at 79.4, look again) |
| `PUB-0024` 48539 | 75.6 | 1, 1 | 0, 0 | The red boxes in the column Pass/Fail are missing (seen at 18.9, look again) |
| `PUB-0238` WithChartSheet | 75.8 | 9, 8 | 31, 0 | The pivot tables have no bands and no bold totals (seen at 48.8, look again) |
| `PUB-0181` DataTableCities | 75.9 | 4, 4 | 15, 0 | The scatter chart is missing (seen at 43.6, look again) |
| `PUB-0100` 56644 | 77.5 | 5, 6 | 4, 4 | The columns are too narrow, and one more is on page 1 (seen at 40.8, look again) |
| `PUB-0208` LIBRE_OFFICE-128382-0 | 78.3 | 5, 5 | 64, 36 | The table has no stripes (seen at 37.6, look again) |
| `PUB-0331` cf-gap-rules-multisheet | 82.0 | 3, 3 | 0, 0 | The green and red cells are missing (seen at 61.1, look again) |
| `PUB-0176` ConditionalFormattingSamples | 83.0 | 36, 37 | 41, 157 | The blue box with soft edges behind the title is missing (seen at 44.1, look again) |
| `PUB-0261` bug66675 | 86.2 | 40, 40 | 0, 1 | The rows are too high, and the columns too narrow (seen at 58.0, look again) |
| `PUB-0148` 60512 | 87.6 | 4, 4 | 0, 18 | The columns are too narrow, and one more is on page 1 (seen at 42.6, look again) |
| `PUB-0191` Excel_file_with_trash_item | 88.6 | 30, 30 | 0, 0 | The columns are too narrow (seen at 34.1, look again) |
| `PUB-0287` mv-calculator-final-2-20-2013 | 89.5 | 84, 84 | 323, 29 | The columns are too narrow, and the last sheet has two pages fewer (seen at 44.8, look again) |
| `PUB-0289` no_drawing_patriarch | 89.8 | 3321, 3321 | 45548, 44798 | The columns are too narrow: another column fits on each page, 1,714 pages instead of 3,321 (seen at 16.5, look again) |
| `PUB-0008` 45540_form_Footer | 91.9 | 2, 2 | 0, 0 | nothing |
| `PUB-0009` 45540_form_Header | 92.3 | 2, 2 | 0, 0 | nothing |
| `PUB-0133` 58896 | 93.0 | 108, 108 | 0, 0 | nothing |
| `PUB-0029` 49156 | 93.1 | 2, 2 | 30, 0 | The right edge of the frames round merged cells is missing (seen at 53.0, look again) |
| `PUB-0059` 53105 | 93.1 | 1821, 1821 | 0, 0 | nothing |
| `PUB-0105` 56702 | 93.3 | 11, 11 | 0, 0 | nothing |
| `PUB-0117` 57523 | 93.4 | 27, 27 | 80, 544 | The columns are too narrow, and one more is on page 2 (seen at 57.1, look again) |
| `PUB-0207` LIBRE_OFFICE-116306-0 | 94.2 | 4156, 4156 | 22669, 19743 | The columns are too narrow: 3,826 pages instead of 4,156 (seen at 10.2, look again) |
| `PUB-0226` Tables | 94.4 | 12, 12 | 0, 0 | nothing |
| `PUB-0271` clusterfuzz-testcase-minimized-POIXSSFFuzzer-5937385319563264 | 94.4 | 12, 12 | 0, 0 | nothing |
| `PUB-0198` FormulaEvalTestData_Copy | 94.8 | 116, 119 | 14, 11 | The columns are too narrow, and one more is on page 1 (seen at 42.3, look again) |
| `PUB-0050` 51710 | 95.0 | 48, 48 | 0, 0 | nothing |
| `PUB-0069` 54288-ref | 95.1 | 14, 14 | 5, 2 | The columns are too narrow (seen at 61.7, look again) |
| `PUB-0070` 54288 | 95.1 | 14, 14 | 5, 2 | The columns are too narrow (seen at 61.7, look again) |
| `PUB-0172` AverageTaxRates | 95.6 | 3, 3 | 0, 0 | nothing |
| `PUB-0011` 46535 | 95.8 | 45, 45 | 0, 0 | The first sheet is printed in full size; Excel shrinks it until it fits the page (seen at 47.6, look again) |
| `PUB-0255` bug62181 | 96.5 | 550, 550 | 0, 0 | nothing |

## Left out

They belong here by their size, and Excel does not print them.

- `PUB-0002` 123233_charts: Excel does not open it
- `PUB-0168` 65016: Excel does not open it
- `PUB-0270` clone_sheet: Excel does not open it

## Every page

Sheet by sheet, with the likeness of its pages; following pages of one kind are one entry.

**`invoice`**

- Invoice: page 1 close (77.8)

**`loan-plan-fr`**

- Prêt: pages 1-3 close (77.5 to 82.7); page 4 different (67.6)
- Par année: page 1 different (33.3)

**`meeting-minutes`**

- Minutes: page 1 different (61.0); page 2 close (83.5)

**`price-list`**

- Cover: page 1 close (72.7)
- Price list: pages 1-4 close (73.8 to 78.8); page 5 different (50.2); page 6 close (73.9); page 7 different (56.0); pages 8-11 close (73.3 to 74.2); page 12 different (54.6); pages 13-14 close (73.0 to 74.2); page 15 different (59.0); pages 16-17 close (73.5 to 73.9); page 18 different (59.6); pages 19-22 close (73.1 to 74.7); page 23 different (38.5); page 24 close (74.2); page 25 different (37.9); page 26 close (74.0); page 27 different (57.4); pages 28-32 close (73.7 to 74.4)

**`profit-and-loss-de`**

- GuV: page 1 close (80.4)
- Bilanz: page 1 close (79.0)
- Erläuterungen: page 1 close (75.7)

**`project-plan`**

- Plan: page 1 different (31.3)
- Risks: page 1 close (88.7)

**`registration-form`**

- Registration: page 1 close (92.6)

**`sales-report`**

- Report: page 1 close (70.5)
- Data: pages 1-7 close (72.1 to 72.9); page 8 different (63.6)
- Pivot: page 1 different (69.3); page 2 close (71.3)

**`school-timetable-de`**

- Klasse 7a: page 1 close (89.3)
- Klasse 8b: page 1 close (89.4)
- Klasse 9c: page 1 close (89.5)
- Termine: page 1 close (85.9)

**`stock-list`**

- Stock: pages 1-2 different (64.8 to 65.7)
- By place: page 1 different (62.7)

**`survey`**

- Results: page 1 different (61.4)
- Answers: page 1 close (70.7); pages 2-4 different (68.9 to 69.5)

**`technical-data-sheet`**

- GP 40: page 1 alike (93.9)

**`time-sheet`**

- October: page 1 close (89.4)
- November: page 1 close (89.5)

**`wall-plan`**

- Year 2027: page 1 close (75.1)

**`yearly-budget`**

- Summary: page 1 close (82.9)
- January: page 1 alike (94.6)
- February: page 1 alike (94.7)
- March: page 1 alike (94.7)
- April: page 1 alike (94.8)
- May: page 1 alike (94.7)
- June: page 1 alike (94.7)
- July: page 1 alike (94.7)
- August: page 1 alike (94.7)
- September: page 1 alike (94.7)
- October: page 1 alike (94.7)
- November: page 1 alike (94.6)
- December: page 1 alike (94.6)

**`PUB-0006`**

- Profile of Class: pages 1-3 close (81.3 to 89.2); page 4 too many
- Hires by Function: page 1 close (85.9)
- Top Six Functions: page 1 different (54.5); page 2 missing
- Hires by Industry: page 1 close (90.3)
- Top Five Industries: page 1 different (41.2)
- Hires by Location: page 1 close (83.5); page 2 different (66.8)
- Job Source: page 1 close (87.4)

**`PUB-0007`**

- Profile of Class: page 1 close (89.3); page 2 alike (90.5); page 3 close (87.9); page 4 too many
- Hires by Function: page 1 close (85.9)
- Top Six Functions: page 1 different (54.5); page 2 missing
- Hires by Industry: page 1 close (90.3)
- Top Five Industries: page 1 different (41.2)
- Hires by Location: page 1 close (83.5); page 2 different (66.8)
- Job Source: page 1 close (87.4)

**`PUB-0008`**

- Application Form (CEP): pages 1-2 alike (90.8 to 93.1)

**`PUB-0009`**

- Application Form (CEP): pages 1-2 alike (91.2 to 93.4)

**`PUB-0010`**

- Profile of Class: page 1 close (89.1); page 2 different (68.7)
- Hires by Function: page 1 close (85.9)
- Top Six Functions: page 1 different (54.4); page 2 missing
- Hires by Industry: page 1 close (90.3)
- Top Five Industries: page 1 different (41.2)
- Hires by Location: page 1 close (83.5); page 2 different (66.8)
- Job Source: page 1 close (87.4)

**`PUB-0011`**

- Test: page 1 close (80.4)
- CodeLists: pages 1-44 alike (91.0 to 97.1)

**`PUB-0020`**

- Numbers: pages 1-4 close (71.3 to 73.7); pages 5-7 different (68.6 to 69.2); pages 8-11 close (70.9 to 71.7); pages 12-15 different (68.7 to 69.7)
- Chart: page 1 missing
- SomeJunk: page 1 close (73.6)

**`PUB-0024`**

- Instance1: page 1 close (75.6)

**`PUB-0029`**

- 1: page 1 close (93.9); page 2 alike (92.3)

**`PUB-0050`**

- Sheet1: pages 1-48 alike (92.4 to 96.4)

**`PUB-0059`**

- Sheet1: pages 1-1821 alike (93.1 to 95.0)

**`PUB-0069`**

- MIDCON-PJM: pages 1-6 alike (92.4 to 95.5)
- SOCO-ENT: pages 1-3 alike (95.0 to 95.8); page 4 close (95.3); page 5 alike (97.9); page 6 close (97.6)
- Midmarks: pages 1-2 alike (94.0 to 95.1)

**`PUB-0070`**

- MIDCON-PJM: pages 1-6 alike (92.4 to 95.5)
- SOCO-ENT: pages 1-3 alike (95.0 to 95.8); page 4 close (95.3); page 5 alike (97.9); page 6 close (97.6)
- Midmarks: pages 1-2 alike (94.0 to 95.1)

**`PUB-0100`**

- samplelist: pages 1-2 close (93.9 to 94.8)
- lists: pages 1-3 alike (91.1 to 93.1); page 4 too many

**`PUB-0105`**

- Sheet1: pages 1-11 alike (93.2 to 93.4)

**`PUB-0111`**

- General: pages 1-42 close (85.6 to 88.4); pages 43-74 different (26.2); pages 75-84 too many
- Detailed_report: pages 1-3 close (96.5 to 96.6); pages 4-6 different (49.8 to 50.3)
- Summary_report: page 1 close (92.5); page 2 different (39.6)
- Detailed_graph: page 1 missing
- Summary_graph: page 1 missing

**`PUB-0117`**

- Node Master: pages 1-7 alike (95.3 to 95.9)
- Attribute Master: pages 1-4 alike (91.8 to 93.8); page 5 close (93.8); page 6 alike (92.9); page 7 close (90.0); pages 8-20 alike (90.6 to 94.3)

**`PUB-0133`**

- Sheet0: pages 1-108 alike (91.0 to 100.0)

**`PUB-0148`**

- Distribution Rome: pages 1-4 close (87.1 to 88.0)

**`PUB-0172`**

- Avgtxfull: page 1 alike (95.0)
- Avgtxmod: page 1 alike (95.9)
- Avgselemp: page 1 alike (95.9)

**`PUB-0175`**

- KYC HEADER: page 1 alike (95.3)
- KYC: pages 1-2 alike (90.9 to 97.1); pages 3-5 close (76.9 to 89.9); pages 6-10 different (49.3 to 68.4); page 11 close (75.1); pages 12-19 different (50.3 to 67.7); page 20 too many
- ADDL INFO: page 1 close (71.1)
- KYC TRAILER: page 1 close (95.3)
- KYC Update Type: page 1 alike (91.4)
- Addtl KYC Update Type: page 1 alike (92.0)
- Entity Type: page 1 alike (91.5)
- Document & EXEMPTED &  PAN COPY: page 1 alike (90.6)
- IPV Status: page 1 alike (90.0); page 2 different (0.0)
- Identity Proof: page 1 alike (93.9); page 2 different (0.0)
- Address Proof: page 1 alike (93.5)
- Gender: page 1 alike (92.7)
- Marital Status: page 1 alike (92.7)
- Exempt Category: pages 1-2 close (81.7 to 89.0)
- Company Type: page 1 alike (91.0); page 2 close (73.1)
- Nationality: page 1 alike (92.5)
- Residential Status: page 1 alike (91.3); page 2 close (82.0)
- NRI Residential Status Proof: page 1 alike (91.8)
- Occupation: pages 1-2 alike (90.4 to 90.7)
- Income Slab: page 1 close (87.1)
- PEP Status: page 1 close (88.5); page 2 different (0.0)
- KYC Status: page 1 close (88.8); page 2 different (32.6)
- Rejection Reasons: pages 1-3 alike (91.2 to 91.5); pages 4-6 close (85.9 to 87.2); pages 7-9 missing
- Relationship Status: page 1 alike (90.3)
- Document submission Details: page 1 alike (90.0)
- State Master: page 1 alike (91.9)
- Country Master: pages 1-5 alike (91.8 to 92.5)
- Dump Type: page 1 alike (94.4)
- KYC_MODE: page 1 alike (91.8)

**`PUB-0176`**

- Home: page 1 alike (90.3); page 2 close (88.0)
- Products1: page 1 close (84.9)
- Products2: page 1 close (94.9)
- Book tour: page 1 close (88.0)
- Grades: pages 1-2 close (84.4 to 87.8)
- Customers1: page 1 close (88.1); page 2 alike (90.3)
- Quarters: pages 1-6 close (86.3 to 96.1)
- Bike rating: page 1 different (59.8); page 2 alike (92.2)
- FY months: pages 1-2 close (77.0 to 86.1)
- Regional sales: page 1 close (88.6); page 2 different (63.1)
- Regional sales2: page 1 close (89.7); page 2 different (63.1)
- Regional sales3: page 1 close (88.8); page 2 different (63.1)
- Mountains: pages 1-2 close (85.1 to 86.6)
- Category sales: page 1 close (83.6)
- Banded rows: page 1 close (74.3); page 2 alike (90.1)
- Compare to totals: page 1 close (91.4); page 2 alike (94.4); page 3 close (78.8); page 4 too many
- Products3: page 1 close (93.5)
- Customers2: page 1 close (79.6); page 2 alike (91.2)

**`PUB-0181`**

- Formula: page 1 different (62.7)
- Table: pages 1-2 close (77.0 to 77.3)
- PivotTable: page 1 close (86.6)

**`PUB-0188`**

- Tabelle1: page 1 close (72.8)
- Tabelle2: page 1 close (71.3)
- Tabelle3: page 1 close (72.5)

**`PUB-0191`**

- Teams: pages 1-15 close (83.6 to 89.2); page 16 alike (92.9); pages 17-18 close (88.8 to 89.4); pages 19-20 alike (90.2 to 91.0); pages 21-22 close (87.3 to 88.4); page 23 alike (91.0); pages 24-27 close (89.1 to 89.4); pages 28-29 alike (90.0 to 92.8); page 30 close (89.1)

**`PUB-0198`**

- EverythingTests: pages 1-28 alike (95.0 to 96.6); page 29 close (97.2); page 30 alike (95.3); page 31 close (93.5); pages 32-44 alike (94.7 to 100.0); pages 45-46 close (92.5 to 95.9); pages 47-52 alike (94.1 to 96.0); page 53 close (95.1); page 54 alike (96.4); page 55 close (96.1); pages 56-109 alike (92.3 to 100.0); pages 110-112 too many
- FinanceLibTests: pages 1-4 alike (95.7 to 97.2)
- StatsLibTests: pages 1-2 alike (97.4)
- misc: page 1 alike (94.9)

**`PUB-0207`**

- Documents Per Project: pages 1-31 close (91.1 to 92.8); page 32 alike (91.8); page 33 close (91.5); page 34 alike (91.8); pages 35-37 close (91.2 to 91.7); page 38 alike (91.6); pages 39-80 close (90.8 to 93.0); pages 81-82 alike (91.5 to 91.6); pages 83-84 close (88.3 to 91.2); page 85 alike (91.3); page 86 close (90.9); page 87 different (36.2); page 88 alike (91.8); pages 89-101 close (90.0 to 91.4); page 102 alike (90.2); pages 103-141 close (88.8 to 92.9); page 142 alike (91.1); pages 143-149 close (89.1 to 91.8); page 150 alike (91.5); pages 151-259 close (71.0 to 93.3); page 260 different (30.4); pages 261-321 close (82.4 to 92.3); pages 322-323 alike (90.0 to 90.4); pages 324-328 close (89.1 to 90.6); page 329 alike (90.6); page 330 close (88.5); pages 331-332 alike (90.6); page 333 close (88.2); pages 334-343 alike (90.6 to 93.1); pages 344-345 close (88.5 to 89.2); page 346 alike (90.1); page 347 close (93.2); pages 348-365 alike (91.5 to 94.6); page 366 close (90.3); pages 367-372 alike (91.5 to 94.3); page 373 close (92.1); pages 374-388 alike (93.5 to 94.8); pages 389-390 close (91.6 to 91.8); pages 391-397 alike (92.5 to 94.0); pages 398-400 close (90.2 to 92.8); pages 401-406 alike (93.4 to 94.1); page 407 close (90.5); page 408 alike (94.0); page 409 close (82.7); page 410 alike (94.1); pages 411-412 close (82.9 to 83.2); page 413 alike (91.9); page 414 close (83.3); page 415 different (69.9); page 416 close (72.0); page 417 alike (92.6); page 418 close (89.5); page 419 alike (92.5); pages 420-423 close (91.6 to 92.3); page 424 alike (93.9); pages 425-426 close (86.6 to 88.8); pages 427-431 alike (91.7 to 93.2); page 432 close (83.8); page 433 different (28.1); page 434 alike (91.7); page 435 close (89.0); pages 436-438 alike (92.2 to 92.8); pages 439-442 close (87.2 to 92.3); pages 443-446 alike (93.5 to 94.6); page 447 close (83.4); pages 448-451 alike (92.3 to 94.6); pages 452-454 close (88.1 to 93.3); pages 455-461 alike (94.1 to 95.1); page 462 close (93.0); pages 463-468 alike (93.3 to 95.1); page 469 close (86.0); pages 470-471 alike (91.8 to 92.3); pages 472-473 close (90.5 to 91.4); pages 474-475 alike (93.0 to 93.8); pages 476-477 close (91.4 to 91.9); page 478 alike (95.1); pages 479-480 close (93.1); page 481 alike (94.4); pages 482-483 close (84.2 to 86.8); pages 484-485 alike (93.6 to 95.1); pages 486-487 close (90.6 to 91.6); page 488 alike (94.3); pages 489-491 close (86.9 to 89.4); pages 492-516 alike (92.5 to 96.0); pages 517-519 close (79.3 to 86.2); pages 520-605 alike (91.2 to 95.5); page 606 different (26.4); pages 607-692 alike (90.8 to 96.1); page 693 close (89.6); pages 694-778 alike (93.1 to 94.4); page 779 different (27.8); pages 780-951 alike (92.1 to 95.8); page 952 different (28.1); pages 953-1124 alike (91.3 to 96.1); page 1125 different (28.8); pages 1126-1211 alike (93.1 to 96.6); page 1212 close (91.8); pages 1213-1297 alike (93.6 to 95.8); page 1298 different (27.4); pages 1299-1470 alike (92.7 to 96.1); page 1471 different (28.6); pages 1472-1643 alike (91.9 to 95.9); page 1644 different (29.0); pages 1645-1816 alike (92.1 to 95.9); page 1817 different (27.8); pages 1818-1989 alike (93.2 to 96.1); page 1990 different (28.2); pages 1991-2162 alike (93.7 to 96.1); page 2163 different (28.2); pages 2164-2335 alike (93.1 to 96.1); page 2336 different (27.7); pages 2337-2508 alike (92.9 to 96.1); page 2509 different (28.2); pages 2510-2595 alike (94.4 to 96.1); page 2596 close (91.8); pages 2597-2681 alike (93.6 to 95.8); page 2682 different (28.2); pages 2683-2854 alike (93.6 to 96.1); page 2855 different (28.1); pages 2856-3027 alike (93.1 to 96.1); page 3028 different (28.1); pages 3029-3200 alike (93.1 to 96.1); page 3201 different (28.1); pages 3202-3287 alike (94.4 to 96.1); page 3288 close (91.6); pages 3289-3373 alike (94.1 to 96.0); page 3374 different (29.4); pages 3375-3546 alike (93.4 to 96.3); page 3547 different (28.1); pages 3548-3719 alike (92.1 to 96.1); page 3720 different (28.1); pages 3721-3892 alike (93.7 to 96.1); page 3893 different (28.1); pages 3894-4065 alike (92.9 to 96.1); page 4066 different (28.1); pages 4067-4152 alike (94.4 to 96.1)
- Documents Analysis: page 1 close (77.6); page 2 different (58.6); page 3 close (82.5); page 4 different (63.2)

**`PUB-0208`**

- Basic features: pages 1-2 different (63.1 to 64.4)
- Advanced features: page 1 close (89.5); page 2 alike (91.4); page 3 close (82.9)

**`PUB-0210`**

- CF: pages 1-3 different (59.8 to 67.6)

**`PUB-0212`**

- Flags: page 1 different (47.3)
- Tests: pages 1-6 different (44.7 to 60.0); page 7 missing

**`PUB-0213`**

- Flags: page 1 different (48.6)
- Tests: pages 1-7 different (58.2 to 64.1); pages 8-13 missing

**`PUB-0225`**

- Profile: page 1 close (90.9)
- List: pages 1-2 close (94.7 to 95.0)
- Query: pages 1-33 different (61.5 to 69.5); pages 34-35 close (71.2 to 72.8); pages 36-45 different (65.9 to 69.5); page 46 close (72.1); pages 47-49 different (67.8 to 69.9); page 50 close (72.2); pages 51-62 different (61.4 to 69.9); pages 63-64 close (71.7 to 72.2); pages 65-243 different (51.9 to 69.5)
- dropdowns: pages 1-2 alike (90.3 to 92.4)
- query2: pages 1-33 close (75.1 to 78.5); pages 34-48 too many

**`PUB-0226`**

- Exp1: page 1 alike (94.7)
- Exp2 (2): page 1 alike (94.2)
- Exp3 (2): page 1 alike (93.8)
- Exp4: page 1 alike (95.3)
- Exp5: page 1 alike (92.8)
- Exp6 (2): page 1 alike (94.2)
- Exp7 (2): page 1 alike (94.5)
- Exp8: page 1 alike (94.6)
- Exp9: page 1 alike (93.3)
- Exp10 (2): page 1 alike (95.0)
- Exp11 (2): page 1 alike (95.2)
- Exp12: page 1 alike (95.2)

**`PUB-0238`**

- Sheet1: page 1 alike (91.5)
- Sheet6: pages 1-2 close (77.8 to 84.3)
- Sheet5: pages 1-2 close (83.2 to 84.8)
- Sheet4: page 1 close (76.8)
- Sheet3: page 1 alike (91.8)
- Sheet2: page 1 alike (91.6)
- Chart2: page 1 missing

**`PUB-0255`**

- List 2: pages 1-550 alike (95.4 to 97.1)

**`PUB-0261`**

- WGT-D01 By Production Day: pages 1-12 close (70.7 to 88.2); pages 13-24 alike (96.4)
- WGT-D01 by Nomination Point: pages 1-2 different (69.4 to 69.9); pages 3-7 close (70.4 to 72.3); pages 8-16 alike (93.1 to 96.5)

**`PUB-0271`**

- Exp1: page 1 alike (94.7)
- Exp2 (2): page 1 alike (94.2)
- Exp3 (2): page 1 alike (93.8)
- Exp4: page 1 alike (95.3)
- Exp5: page 1 alike (92.8)
- Exp6 (2): page 1 alike (94.2)
- Exp7 (2): page 1 alike (94.5)
- Exp8: page 1 alike (94.6)
- Exp9: page 1 alike (93.3)
- Exp10 (2): page 1 alike (95.0)
- Exp11 (2): page 1 alike (95.2)
- Exp12: page 1 alike (95.2)

**`PUB-0279`**

- County Ranking: page 1 different (57.0)
- xdropdown: pages 1-16 close (70.1 to 73.6); pages 17-20 different (68.2 to 69.9); pages 21-42 close (70.0 to 75.3); page 43 different (69.6); pages 44-53 close (70.4 to 74.7); pages 54-59 different (66.3 to 68.1); pages 60-66 close (71.7 to 74.2); pages 67-68 different (68.6 to 69.6); pages 69-134 alike (100.0); page 135 close (81.2); pages 136-201 alike (100.0); page 202 close (73.2); pages 203-269 alike (90.7 to 100.0); pages 270-335 too many

**`PUB-0287`**

- User Guide: page 1 different (0.0); page 2 close (100.0); pages 3-4 different (0.0); pages 5-6 close (76.5 to 81.9); pages 7-8 different (68.1 to 68.8)
- MV Calculator: pages 1-3 close (88.3 to 92.0); page 4 different (0.0); pages 5-6 alike (91.9 to 100.0)
- MV Cont. Table - Medical: pages 1-26 alike (92.6 to 95.6)
- MV Cont. Table - Rx Only: pages 1-12 alike (94.1 to 100.0)
- MV Cont. Table - Combined: pages 1-32 alike (92.3 to 95.9)

**`PUB-0289`**

- Лист 1: pages 1-4 alike (90.1 to 91.5); pages 5-6 close (89.1 to 89.3); page 7 alike (92.1); pages 8-9 close (88.9 to 89.4); pages 10-14 alike (90.2 to 93.6); page 15 close (76.8); pages 16-31 alike (90.1 to 94.3); page 32 close (80.9); pages 33-37 alike (90.8 to 93.9); page 38 close (89.6); page 39 alike (91.2); page 40 close (89.6); pages 41-45 alike (90.9 to 93.6); page 46 close (89.4); pages 47-50 alike (91.3 to 93.5); pages 51-52 close (89.6 to 89.7); pages 53-59 alike (91.3 to 93.8); page 60 close (88.2); pages 61-66 alike (91.1 to 94.5); page 67 close (87.2); pages 68-84 alike (90.9 to 94.2); page 85 close (89.9); pages 86-87 alike (90.8 to 91.0); page 88 close (89.6); pages 89-100 alike (90.6 to 94.3); page 101 close (89.4); page 102 alike (91.9); page 103 close (89.4); pages 104-141 alike (90.9 to 94.7); page 142 close (89.8); pages 143-169 alike (90.1 to 94.4); page 170 close (89.3); pages 171-200 alike (90.6 to 94.1); page 201 close (87.1); pages 202-207 alike (91.8 to 93.7); page 208 close (89.6); pages 209-243 alike (90.0 to 94.6); page 244 close (87.8); pages 245-248 alike (91.2 to 92.4); pages 249-251 close (87.8 to 89.8); pages 252-264 alike (90.6 to 93.1); pages 265-267 close (87.9 to 89.7); pages 268-270 alike (91.8 to 92.5); page 271 close (89.9); page 272 alike (90.5); pages 273-277 close (86.6 to 87.9); page 278 alike (94.1); page 279 close (88.1); pages 280-284 alike (90.7 to 93.5); page 285 close (89.3); pages 286-344 alike (90.0 to 94.1); page 345 close (89.6); pages 346-362 alike (90.0 to 94.0); page 363 close (87.5); pages 364-368 alike (91.8 to 93.8); page 369 close (85.8); pages 370-381 alike (91.0 to 93.5); page 382 close (89.5); pages 383-389 alike (91.1 to 93.8); page 390 close (89.7); pages 391-417 alike (90.2 to 94.1); page 418 close (89.9); pages 419-507 alike (90.0 to 94.5); page 508 close (88.3); pages 509-524 alike (90.2 to 94.2); page 525 close (88.2); pages 526-528 alike (93.2 to 94.1); page 529 close (89.9); pages 530-538 alike (91.0 to 93.8); page 539 close (87.5); pages 540-543 alike (90.5 to 91.8); page 544 close (88.7); pages 545-552 alike (90.9 to 92.6); page 553 close (89.2); pages 554-558 alike (90.3 to 93.7); page 559 close (89.5); page 560 alike (91.4); page 561 close (89.8); pages 562-565 alike (90.6 to 93.5); page 566 close (89.9); pages 567-568 alike (90.8 to 94.2); page 569 close (88.2); pages 570-587 alike (90.0 to 93.6); page 588 close (89.6); pages 589-597 alike (90.4 to 93.8); page 598 close (89.5); pages 599-607 alike (90.4 to 93.3); page 608 close (89.6); pages 609-611 alike (91.6 to 92.4); page 612 close (89.3); page 613 alike (92.0); pages 614-617 close (88.3 to 89.4); page 618 alike (91.0); pages 619-624 close (86.2 to 88.9); page 625 alike (90.7); pages 626-628 close (87.3 to 89.1); page 629 alike (90.6); page 630 close (89.6); pages 631-634 alike (90.0 to 92.7); page 635 close (88.7); page 636 alike (90.2); pages 637-638 close (86.2 to 89.7); pages 639-640 alike (91.5 to 91.7); page 641 close (89.6); pages 642-644 alike (90.6 to 93.1); pages 645-646 close (89.3 to 89.8); pages 647-650 alike (90.7 to 92.2); page 651 close (89.9); pages 652-657 alike (91.2 to 93.5); page 658 close (88.1); pages 659-661 alike (90.7 to 92.8); page 662 close (88.9); pages 663-676 alike (90.6 to 93.6); page 677 close (89.6); pages 678-685 alike (91.8 to 93.6); page 686 close (89.8); pages 687-690 alike (91.2 to 94.0); page 691 close (88.4); pages 692-714 alike (90.7 to 94.1); page 715 close (89.4); pages 716-721 alike (91.1 to 93.2); pages 722-724 close (87.4 to 89.7); page 725 alike (91.0); page 726 close (87.4); pages 727-729 alike (90.3 to 93.0); page 730 close (89.9); pages 731-735 alike (90.8 to 93.4); page 736 close (92.2); pages 737-782 alike (90.5 to 93.8); page 783 close (88.9); pages 784-792 alike (91.0 to 93.4); pages 793-794 close (87.2 to 89.8); pages 795-804 alike (90.2 to 93.6); pages 805-806 close (88.3 to 89.1); page 807 alike (90.4); pages 808-809 close (85.8 to 88.1); pages 810-811 alike (92.3 to 92.6); pages 812-813 close (86.9 to 87.9); pages 814-817 alike (90.0 to 92.2); page 818 close (89.4); page 819 alike (91.9); page 820 close (89.8); pages 821-826 alike (90.4 to 92.9); page 827 close (89.8); pages 828-829 alike (90.3 to 91.2); pages 830-832 close (89.1 to 90.6); page 833 alike (90.9); page 834 close (90.3); page 835 alike (90.0); page 836 close (88.8); pages 837-838 alike (91.0 to 91.8); page 839 close (87.9); pages 840-856 alike (90.1 to 93.9); page 857 close (88.3); page 858 alike (90.4); pages 859-860 close (87.5 to 89.6); pages 861-873 alike (90.7 to 93.0); page 874 close (89.6); pages 875-883 alike (90.0 to 93.1); page 884 close (88.7); page 885 alike (91.5); page 886 close (89.5); pages 887-911 alike (90.8 to 94.4); page 912 close (88.6); pages 913-935 alike (90.9 to 94.1); pages 936-937 close (89.3 to 89.6); pages 938-943 alike (90.5 to 92.8); pages 944-945 close (89.0 to 89.8); page 946 alike (92.0); pages 947-948 close (89.6 to 89.9); pages 949-955 alike (90.9 to 93.2); page 956 close (86.2); pages 957-973 alike (90.0 to 94.0); pages 974-975 close (89.4 to 89.9); pages 976-980 alike (90.7 to 92.6); page 981 close (88.7); pages 982-983 alike (91.2 to 92.0); pages 984-986 close (88.6 to 89.8); pages 987-988 alike (90.8 to 90.9); pages 989-990 close (88.6 to 89.8); pages 991-994 alike (90.6 to 92.0); pages 995-997 close (85.4 to 87.7); pages 998-999 alike (91.0 to 91.5); page 1000 close (89.9); page 1001 alike (90.7); page 1002 close (88.8); pages 1003-1005 alike (90.0 to 93.3); page 1006 close (88.2); pages 1007-1011 alike (90.1 to 93.2); page 1012 close (89.5); pages 1013-1014 alike (91.2 to 91.8); page 1015 close (86.9); page 1016 alike (91.0); pages 1017-1018 close (89.5 to 89.8); pages 1019-1020 alike (90.8); page 1021 close (89.1); pages 1022-1023 alike (90.0 to 91.2); page 1024 close (88.9); pages 1025-1026 alike (90.4 to 91.1); page 1027 close (89.7); pages 1028-1032 alike (90.4 to 92.4); pages 1033-1036 close (88.2 to 89.7); pages 1037-1043 alike (90.7 to 93.2); page 1044 close (86.0); pages 1045-1046 alike (90.9 to 92.6); page 1047 close (87.4); pages 1048-1053 alike (90.0 to 94.0); page 1054 close (89.8); pages 1055-1063 alike (90.3 to 93.0); page 1064 close (88.9); pages 1065-1079 alike (90.0 to 94.4); page 1080 close (88.7); pages 1081-1082 alike (90.2 to 92.6); page 1083 close (89.4); pages 1084-1100 alike (90.4 to 93.9); page 1101 close (89.2); pages 1102-1103 alike (91.5 to 91.9); page 1104 close (89.9); page 1105 alike (91.5); pages 1106-2214 close (70.2 to 87.9); pages 2215-3321 alike (92.6 to 95.3)

**`PUB-0331`**

- Text: page 1 close (75.6)
- Numbers: page 1 close (78.2)
- Dates: page 1 alike (92.2)
