# Page 1 against Excel's page 1

Written by `harness score`, never by hand. Rendlio Sheets 1.0.2, fonts `ofl-only`, against the PDFs of Excel 16.0.20625.20254-CC. State of the source: `226d6adea039e5f90a215baae1c58a96299b13c4` ([what that is](schema.md#the-state)).

**Alike** goes from 0 to 100: of everything that is on the two sheets, how much is the same in the same place. 100 is Excel's own page, 0 is an empty sheet or a page whose content stands somewhere else. White paper does not count.

| | Files |
|---|---:|
| Compared | 336 |
| **Alike, on average** | **85.4** |
| As many pages as Excel | 310 |
| Every word and number there, and no other | 251 |
| Acceptable by [the rubric](../../docs/RUBRIC.md) | 217 |
| Nothing to print, in Excel and here | 15 |
| Not opened by Excel | 9 |
| Not measured | 0 |

Of the acceptable files 1 are less than 25 alike, and in 0 a word or number is missing, cut off or covered. The rubric does not notice a nearly empty page whose few words stand in the wrong place, so read the two together.

## Where page 1 first differs

Read from the top left. Everything after the first difference is usually its consequence.

| First difference | Files |
|---|---:|
| word | 55 |
| columns | 30 |
| drawing | 28 |
| pages | 11 |
| page break | 10 |
| start | 4 |
| rows | 3 |
| extra word | 3 |
| no document | 2 |
| paper | 1 |

## The files

Words: missing / too many, over the whole document. A word of page 1 that Excel shows whole and we cut off or cover is missing.

| File | Alike | Pages | Excel's | Words | Band | First difference |
|---|---:|---:|---:|---:|---|---|
| PUB-0001 | 88.9 | 3 | 3 | 0 / 0 | D | from 'enter' on, words stand 5 pt too far left |
| PUB-0002 | - | - | - | - | - | not in Excel: Open method of Workbooks class failed |
| PUB-0003 | 90.3 | 2 | 2 | 38 / 38 | D | '가나다' reads '   ' |
| PUB-0004 | - | - | - | - | - | nothing to print |
| PUB-0005 | - | - | - | - | - | nothing to print |
| PUB-0006 | 90.9 | 11 | 11 | 65 / 26 | D | C-SHEET-PAGE-COUNT: sheet 'Profile of Class': oracle prints 3 page(s), candidate prints 4 |
| PUB-0007 | 91.1 | 11 | 11 | 65 / 26 | D | C-SHEET-PAGE-COUNT: sheet 'Profile of Class': oracle prints 3 page(s), candidate prints 4 |
| PUB-0008 | 95.0 | 2 | 2 | 0 / 0 | B | from 'Country' on, words stand 9 pt too far left |
| PUB-0009 | 95.3 | 2 | 2 | 0 / 0 | B | the first word, 'testdoc', stands 11 pt too far right |
| PUB-0010 | 90.8 | 9 | 10 | 67 / 25 | D | 'workbook' reads 'workbook.xlsx' |
| PUB-0011 | 82.5 | 45 | 45 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.96232 is below RUBRIC §4's floor of 0.9700, over 2143890 window position(s) |
| PUB-0012 | 93.8 | 1 | 1 | 0 / 0 | A | - |
| PUB-0013 | 92.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0014 | 100.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0015 | - | - | - | - | - | nothing to print |
| PUB-0016 | 85.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0017 | 97.9 | 4 | 4 | 0 / 0 | A | - |
| PUB-0018 | 91.4 | 4 | 4 | 126 / 0 | D | 'g' is missing |
| PUB-0019 | 77.2 | 2 | 2 | 0 / 0 | A | - |
| PUB-0020 | 73.7 | 16 | 17 | 136 / 0 | D | the first word, 'Angle', stands 9 pt too far right |
| PUB-0021 | 83.1 | 1 | 1 | 0 / 0 | A | from '2' on, words stand 4 pt too far left |
| PUB-0022 | 82.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0023 | 95.6 | 2 | 2 | 0 / 0 | D | C-TEXT-NUM: oracle 'SubHeader1SubHeader2SubHeader3SubHeader4SubHeader5SubHeader6SubHeader7SubHeader8' reads 'SubHeader1' in the candidate, at (56.4, 106.46) pt |
| PUB-0024 | 94.4 | 1 | 1 | 0 / 0 | B | M-SSIM-FLOOR: page SSIM 0.9496 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0025 | 86.5 | 4 | 4 | 0 / 0 | A | - |
| PUB-0026 | 98.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0027 | 95.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0028 | 74.8 | 2 | 2 | 0 / 0 | D | from 'Status' on, words stand 6 pt too far right |
| PUB-0029 | 94.9 | 2 | 2 | 30 / 0 | D | '5' is missing |
| PUB-0030 | 86.8 | 4 | 4 | 57 / 30 | D | '￥100.00' reads ' 100.00' |
| PUB-0031 | 90.8 | 1 | 1 | 0 / 0 | A | - |
| PUB-0032 | 93.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0033 | 92.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0034 | 92.8 | 1 | 1 | 0 / 0 | A | - |
| PUB-0035 | 92.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0036 | 92.9 | 38 | 38 | 0 / 0 | A | - |
| PUB-0037 | 97.5 | 23 | 23 | 28 / 23 | D | '図形１' reads '   ' |
| PUB-0038 | 93.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0039 | 91.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0040 | 97.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0041 | 90.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0042 | 94.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0043 | 35.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0044 | 99.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0045 | - | - | - | - | - | nothing to print |
| PUB-0046 | 62.5 | 6 | 6 | 55 / 53 | D | '豊田' reads '  ' |
| PUB-0047 | 53.6 | 3 | 12 | 0 / 0 | D | prints 3 pages, Excel prints 12 pages |
| PUB-0048 | 94.8 | 4 | 4 | 0 / 0 | A | - |
| PUB-0049 | 90.8 | 2 | 2 | 0 / 0 | A | - |
| PUB-0050 | 94.2 | 48 | 48 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.90161 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0051 | 95.1 | 2 | 2 | 0 / 0 | A | - |
| PUB-0052 | 95.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0053 | 98.7 | 4 | 4 | 0 / 0 | A | - |
| PUB-0054 | 60.2 | 1 | 2 | 0 / 0 | D | from 'Transaction' on, words stand 5 pt too far right |
| PUB-0055 | - | - | - | - | - | nothing to print |
| PUB-0056 | - | - | - | - | - | not in Excel: Open method of Workbooks class failed |
| PUB-0057 | 93.1 | 4 | 4 | 24 / 23 | D | 'Frederic.Adl' reads 'Frederic.Adle' |
| PUB-0058 | 93.0 | 35 | 35 | 4 / 0 | D | C-GARBLED: the candidate page extracts no text at all where the oracle has 1 token(s) |
| PUB-0059 | 93.1 | 1821 | 1821 | 0 / 0 | A | - |
| PUB-0060 | 94.5 | 4 | 4 | 2 / 0 | D | C-GARBLED: the candidate page extracts no text at all where the oracle has 2 token(s) |
| PUB-0061 | 92.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0062 | 98.0 | 3 | 3 | 0 / 0 | A | - |
| PUB-0063 | 97.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0064 | 98.5 | 2 | 2 | 0 / 0 | A | - |
| PUB-0065 | 89.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0066 | 87.2 | 1 | 1 | 0 / 0 | B | M-SSIM-FLOOR: page SSIM 0.96702 is below RUBRIC §4's floor of 0.9700, over 2143890 window position(s) |
| PUB-0067 | 72.0 | 2 | 1 | 1 / 1 | D | '𝝊𝝋𝝌𝝍𝝎𝝏𝝐𝝑𝝒𝝓𝝔𝝕𝝖𝝗𝝘𝝙𝝚𝝛𝝜𝝝...' reads '                                        ...' |
| PUB-0068 | 96.3 | 4 | 4 | 0 / 0 | B | from 'formulas' on, words stand 6 pt too far left |
| PUB-0069 | 96.2 | 14 | 14 | 5 / 2 | D | C-TEXT-MISSING: oracle 'Cal' is not in the candidate, at (6.12, 201.38) pt |
| PUB-0070 | 96.2 | 14 | 14 | 5 / 2 | D | C-TEXT-MISSING: oracle 'Cal' is not in the candidate, at (6.12, 201.38) pt |
| PUB-0071 | 94.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0072 | 86.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0073 | 72.3 | 3 | 3 | 2 / 2 | D | from 'About' on, words stand 6 pt too far left |
| PUB-0074 | 94.5 | 3 | 3 | 0 / 0 | A | - |
| PUB-0075 | 88.6 | 2 | 2 | 0 / 0 | B | M-CF-VISUAL: colour error 7.684 over the conditional-formatting probe is above RUBRIC M4's 5.0 |
| PUB-0076 | - | - | - | - | - | nothing to print |
| PUB-0077 | 23.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0078 | 93.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0079 | 91.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0080 | 93.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0081 | 92.8 | 3 | 3 | 0 / 0 | A | - |
| PUB-0082 | 94.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0083 | 90.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0084 | 92.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0085 | 94.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0086 | 91.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0087 | - | - | - | - | - | nothing to print |
| PUB-0088 | 94.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0089 | 45.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0090 | 80.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0091 | 66.4 | 23 | 23 | 0 / 0 | C | from '2' on, words stand 5 pt too high |
| PUB-0092 | 96.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0093 | 93.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0094 | 94.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0095 | 71.1 | 1 | 1 | 1 / 2 | D | '#NAME?' reads 'pls.' |
| PUB-0096 | 86.5 | 1 | 1 | 0 / 0 | D | C-TEXT-MISSING: oracle 'dlgkdflgdfjkl' reads 'dlgkdflgdfjkldlgkdflgdfjkl' in the candidate, at (115.46, 67.68) pt |
| PUB-0097 | 94.3 | 2 | 2 | 0 / 3 | D | from 'text' on, words stand 7 pt too far right |
| PUB-0098 | 0.0 | 0 | 1 | - | D | found nothing to print, Excel prints 1 page |
| PUB-0099 | 92.8 | 2 | 2 | 0 / 0 | A | - |
| PUB-0100 | 95.6 | 6 | 5 | 4 / 4 | D | 'workbook' reads 'workbook.xlsx' |
| PUB-0101 | 97.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0102 | 94.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0103 | 93.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0104 | 91.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0105 | 93.3 | 11 | 11 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.86293 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0106 | 94.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0107 | 90.7 | 2 | 2 | 0 / 0 | A | - |
| PUB-0108 | 89.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0109 | 92.2 | 10 | 10 | 0 / 0 | A | - |
| PUB-0110 | 97.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0111 | 90.5 | 92 | 84 | 20474 / 186 | D | 'Bearbeitung' is on page 2, Excel prints it on page 1 |
| PUB-0112 | 95.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0113 | 89.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0114 | 94.2 | 3 | 3 | 23 / 5 | D | C-TEXT-NUM: oracle '14' is not in the candidate, at (168.17, 280.2) pt |
| PUB-0115 | 98.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0116 | 92.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0117 | 97.2 | 27 | 27 | 1 / 543 | D | C-TEXT-EXTRA: candidate 'Adoption;Actor's' at (338.34, -2796.916) pt is not in the oracle |
| PUB-0118 | 93.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0119 | 94.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0120 | 51.8 | 1 | 1 | 0 / 0 | A | the first word, 'test', stands 13 pt too far left |
| PUB-0121 | 93.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0122 | 96.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0123 | 93.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0124 | 100.0 | 1064 | 1064 | 0 / 0 | A | - |
| PUB-0125 | 91.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0126 | 94.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0127 | 0.0 | 2 | 4 | 90 / 0 | D | 'Area' is on page 2, Excel prints it on page 1 |
| PUB-0128 | 35.2 | 1 | 1 | 3 / 0 | D | 'C:\\Users\\Leo\\' is missing |
| PUB-0129 | 94.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0130 | 94.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0131 | 93.5 | 3 | 3 | 13 / 13 | D | 'VanDervBoorbt' reads 'VanDervBoortb' |
| PUB-0132 | - | - | - | - | - | nothing to print |
| PUB-0133 | 91.1 | 108 | 108 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.96278 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0134 | 87.9 | 1 | 1 | 4 / 5 | D | '(dG' reads 'd(G' |
| PUB-0135 | 51.0 | 1 | 1 | 0 / 0 | B | M-SSIM-FLOOR: page SSIM 0.96799 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0136 | 92.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0137 | 91.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0138 | 95.7 | 2 | 2 | 0 / 0 | A | - |
| PUB-0139 | 97.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0140 | 90.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0141 | 93.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0142 | 94.2 | 2 | 2 | 2 / 1 | D | C-TEXT-MISSING: oracle '\[t%ud\]' reads '\[t%u\]dy' in the candidate, at (108.696, 65.04) pt |
| PUB-0143 | 87.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0144 | 95.5 | 1 | 2 | 14 / 0 | D | prints 1 page, Excel prints 2 pages |
| PUB-0145 | 94.5 | 1 | 1 | 0 / 0 | D | C-TEXT-MISSING: oracle 'Text' reads 'TextTest' in the candidate, at (126.351, 79.58) pt |
| PUB-0146 | 96.1 | 2 | 2 | 0 / 0 | A | - |
| PUB-0147 | 96.8 | 2 | 2 | 0 / 16 | D | 'Demo' is on page 1, Excel prints it on page 2 |
| PUB-0148 | 89.9 | 4 | 4 | 0 / 18 | D | the first word, 'SP', stands 8 pt too far right |
| PUB-0149 | 95.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0150 | 100.0 | 2 | 2 | 0 / 0 | A | - |
| PUB-0151 | 95.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0152 | 94.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0153 | 93.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0154 | 93.4 | 1 | 1 | 2 / 2 | D | '67.10' reads '0.067' |
| PUB-0155 | 97.4 | 2 | 2 | 0 / 0 | A | - |
| PUB-0156 | 95.1 | 11 | 11 | 0 / 0 | A | - |
| PUB-0157 | 92.8 | 1 | 1 | 0 / 0 | A | - |
| PUB-0158 | 88.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0159 | 94.4 | 1 | 1 | 0 / 0 | A | from '-' on, words stand 4 pt too far right |
| PUB-0160 | 94.4 | 9 | 9 | 16 / 0 | D | '1/2' is on page 9, Excel prints it on page 1 |
| PUB-0161 | 93.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0162 | 97.2 | 2 | 2 | 0 / 0 | A | - |
| PUB-0163 | 90.5 | 2 | 3 | 6 / 0 | D | prints 2 pages, Excel prints 3 pages |
| PUB-0164 | 95.8 | 4 | 4 | 16 / 35 | D | C-TEXT-NUM: oracle '9' is not in the candidate, at (408.55, 181.08) pt |
| PUB-0165 | 93.2 | 1 | 1 | 2 / 1 | D | 'DeDnVt' is cut off |
| PUB-0166 | 94.6 | 2 | 2 | 0 / 0 | A | - |
| PUB-0167 | 95.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0168 | - | - | - | - | - | not in Excel: Open method of Workbooks class failed |
| PUB-0169 | 97.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0170 | 91.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0171 | - | - | - | - | - | nothing to print |
| PUB-0172 | 95.0 | 3 | 3 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.9059 is below RUBRIC §4's floor of 0.9700, over 2143890 window position(s) |
| PUB-0173 | 91.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0174 | - | - | - | - | - | nothing to print |
| PUB-0175 | 95.3 | 65 | 67 | 76 / 124 | D | 'Field' is on page 2, Excel prints it on page 1 |
| PUB-0176 | 92.3 | 37 | 36 | 28 / 28 | D | prints 37 pages, Excel prints 36 pages |
| PUB-0177 | 93.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0178 | 31.1 | 4 | 4 | 3 / 3 | D | C-TEXT-MISSING: oracle 'ShowImportExApuotrotFViatlidationAEprpreonrsd' reads 'ShowImportExApuotrotVFaitlidationAErprpoersnd' in the candidate, at (52.8, 108.62) pt |
| PUB-0179 | 95.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0180 | 95.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0181 | 93.2 | 4 | 4 | 8 / 0 | D | 'e' is missing |
| PUB-0182 | 85.5 | 2 | 2 | 1 / 1 | D | 'Ѿ▼ᵚḊʥ12﴿﴾ﷺ' reads '   Ѿ▼ᵚḊʥ12' |
| PUB-0183 | 94.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0184 | 92.4 | 2 | 2 | 0 / 0 | B | M-SSIM-FLOOR: page SSIM 0.95921 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0185 | 48.8 | 3 | 3 | 33 / 0 | D | 'A' is missing |
| PUB-0186 | 50.1 | 3 | 3 | 103 / 0 | D | 'A' is on page 2, Excel prints it on page 1 |
| PUB-0187 | 50.1 | 11 | 8 | 333 / 4 | D | 'A' is missing |
| PUB-0188 | 72.8 | 3 | 3 | 0 / 0 | A | - |
| PUB-0189 | 80.1 | 2 | 2 | 0 / 0 | A | - |
| PUB-0190 | 87.4 | 2 | 2 | 43 / 0 | D | 'Документ-в-докуме' is missing |
| PUB-0191 | 87.2 | 30 | 30 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.85009 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0192 | 98.4 | 12 | 12 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.94076 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0193 | 93.3 | 3 | 3 | 0 / 0 | A | - |
| PUB-0194 | 48.7 | 3 | 3 | 68 / 0 | D | 'A' is missing |
| PUB-0195 | 48.6 | 3 | 4 | 121 / 0 | D | 'A' is missing |
| PUB-0196 | 91.5 | 2 | 2 | 0 / 0 | A | - |
| PUB-0197 | 91.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0198 | 96.9 | 119 | 116 | 13 / 13 | D | from 'D' on, words stand 8 pt too low and 7 pt too far left |
| PUB-0199 | 96.9 | 5 | 5 | 0 / 0 | A | - |
| PUB-0200 | 49.1 | 9 | 9 | 394 / 0 | D | 'A' is missing |
| PUB-0201 | 93.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0202 | - | - | - | - | - | nothing to print |
| PUB-0203 | 94.5 | 1 | 1 | 2 / 2 | D | from '#Missing' on, words stand 29 pt too low and 52 pt too far right |
| PUB-0204 | 74.8 | 1 | 1 | 0 / 0 | A | from 'text' on, words stand 10 pt too far left |
| PUB-0205 | 95.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0206 | 97.9 | 2 | 2 | 0 / 0 | A | - |
| PUB-0207 | 92.6 | 4156 | 4180 | 21012 / 20036 | D | the first word, 'IA', stands 8 pt too low and 18 pt too far left |
| PUB-0208 | 68.4 | 5 | 5 | 97 / 25 | D | 'l' is missing |
| PUB-0209 | 93.2 | 9 | 7 | 0 / 0 | D | prints 9 pages, Excel prints 7 pages |
| PUB-0210 | 96.0 | 3 | 3 | 0 / 0 | C | M-CF-VISUAL: region SSIM 0.88119 over the conditional-formatting probe is below RUBRIC M4's 0.90, over 55458 window position(s) |
| PUB-0211 | 92.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0212 | 47.7 | 7 | 8 | 586 / 285 | D | 'A' is missing |
| PUB-0213 | 49.1 | 8 | 14 | 699 / 0 | D | 'A' is missing |
| PUB-0214 | 91.0 | 4 | 4 | 0 / 0 | A | - |
| PUB-0215 | 90.1 | 2 | 2 | 0 / 0 | A | - |
| PUB-0216 | - | - | - | - | - | nothing to print |
| PUB-0217 | 34.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0218 | 91.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0219 | 95.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0220 | 93.9 | 2 | 2 | 0 / 0 | A | - |
| PUB-0221 | 97.8 | 1 | 2 | 18 / 0 | D | prints 1 page, Excel prints 2 pages |
| PUB-0222 | 96.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0223 | 43.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0224 | 94.3 | 2 | 2 | 0 / 0 | A | - |
| PUB-0225 | 93.6 | 296 | 281 | 0 / 114 | D | prints 296 pages, Excel prints 281 pages |
| PUB-0226 | 95.1 | 12 | 12 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.93155 is below RUBRIC §4's floor of 0.9700, over 2143890 window position(s) |
| PUB-0227 | 35.2 | 3 | 3 | 0 / 0 | A | - |
| PUB-0228 | 93.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0229 | 50.0 | 2 | 2 | 40 / 0 | D | 'A' is missing |
| PUB-0230 | 94.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0231 | 95.9 | 2 | 2 | 0 / 0 | B | M-CF-VISUAL: colour error 5.557 over the conditional-formatting probe is above RUBRIC M4's 5.0 |
| PUB-0232 | 84.1 | 2 | 2 | 0 / 0 | A | - |
| PUB-0233 | 84.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0234 | 91.0 | 7 | 7 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.94074 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0235 | 95.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0236 | 89.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0237 | 93.3 | 2 | 2 | 0 / 0 | A | - |
| PUB-0238 | 91.5 | 8 | 9 | 31 / 0 | D | prints 8 pages, Excel prints 9 pages |
| PUB-0239 | 88.8 | 1 | 1 | 0 / 0 | B | M-CF-VISUAL: colour error 13.794 over the conditional-formatting probe is above RUBRIC M4's 5.0 |
| PUB-0240 | 42.7 | 2 | 2 | 0 / 0 | B | M-SSIM-FLOOR: page SSIM 0.9415 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0241 | 42.7 | 1 | 1 | 24 / 0 | D | '1' is missing |
| PUB-0242 | 88.4 | 1 | 1 | 0 / 0 | B | M-SSIM-FLOOR: page SSIM 0.96967 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0243 | 26.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0244 | 97.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0245 | 95.4 | 2 | 2 | 0 / 14 | D | '1.' is on page 2, Excel prints it on page 1 |
| PUB-0246 | 93.8 | 4 | 4 | 0 / 18 | D | C-TEXT-EXTRA: candidate 'Sheet' at (-244.988, 83.739) pt is not in the oracle |
| PUB-0247 | 93.8 | 4 | 4 | 0 / 13 | D | C-TEXT-NUM: candidate '120' at (-406.57, 72.968) pt is not in the oracle |
| PUB-0248 | 88.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0249 | 90.6 | 3 | 3 | 42 / 40 | D | 'overwritStehnould' reads 'overwrittSehnould' |
| PUB-0250 | 96.1 | 6 | 6 | 0 / 0 | A | - |
| PUB-0251 | 74.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0252 | 83.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0253 | 99.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0254 | 92.2 | 5 | 5 | 3 / 1 | D | C-TEXT-NUM: oracle '0.00' is not in the candidate, at (118.94, 81.62) pt |
| PUB-0255 | 97.2 | 550 | 550 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.91767 is below RUBRIC §4's floor of 0.9700, over 2143890 window position(s) |
| PUB-0256 | 99.5 | 2 | 2 | 0 / 0 | A | - |
| PUB-0257 | 0.0 | 0 | 1 | - | D | found nothing to print, Excel prints 1 page |
| PUB-0258 | 95.8 | 1 | 1 | 0 / 0 | B | page 1 is 612 x 792 pt, Excel's is 595 x 842 pt |
| PUB-0259 | 100.0 | 5 | 5 | 51 / 0 | D | C-GARBLED: the candidate page extracts no text at all where the oracle has 17 token(s) |
| PUB-0260 | 64.4 | 1 | 1 | 0 / 0 | D | C-TEXT-NUM: oracle '2' reads '246.00' in the candidate, at (312.05, 111.26) pt |
| PUB-0261 | 71.6 | 40 | 40 | 0 / 1 | D | from 'Mass' on, words stand 5 pt too low |
| PUB-0262 | 96.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0263 | - | - | - | - | - | not in Excel: Open method of Workbooks class failed |
| PUB-0264 | 93.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0265 | 91.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0266 | 98.0 | 2 | 2 | 0 / 16 | D | '6' is on page 1, Excel prints it on page 2 |
| PUB-0267 | 98.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0268 | 97.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0269 | 95.5 | 1 | 2 | 14 / 0 | D | prints 1 page, Excel prints 2 pages |
| PUB-0270 | - | - | - | - | - | not in Excel: Open method of Workbooks class failed |
| PUB-0271 | 95.1 | 12 | 12 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.93155 is below RUBRIC §4's floor of 0.9700, over 2143890 window position(s) |
| PUB-0272 | 89.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0273 | 96.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0274 | 86.5 | 2 | 2 | 0 / 0 | A | - |
| PUB-0275 | 95.8 | 2 | 2 | 0 / 8 | D | C-TEXT-EXTRA: candidate 'conditional' at (2.46, 65.296) pt is not in the oracle |
| PUB-0276 | 90.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0277 | 43.6 | 3 | 3 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.94604 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0278 | 85.3 | 1 | 1 | 3 / 2 | D | 'workbook' reads 'workbook.xlsx' |
| PUB-0279 | 71.7 | 336 | 270 | 40 / 40 | D | '70.5' reads '71' |
| PUB-0280 | 93.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0281 | 41.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0282 | 94.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0283 | 92.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0284 | 83.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0285 | 92.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0286 | 15.8 | 1 | 1 | 1 / 1 | D | '#REF!' reads '30' |
| PUB-0287 | 100.0 | 84 | 84 | 323 / 29 | D | 'Introduction' is on page 5, Excel prints it on page 1 |
| PUB-0288 | 91.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0289 | 93.5 | 3321 | 3321 | 45548 / 44798 | - | from 'Бизнес-папки.' on, words stand 4 pt too far left |
| PUB-0290 | - | - | - | - | - | not in Excel: Open method of Workbooks class failed |
| PUB-0291 | 97.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0292 | 97.7 | 3 | 3 | 0 / 0 | B | M-SSIM-FLOOR: page SSIM 0.96695 is below RUBRIC §4's floor of 0.9700, over 2143890 window position(s) |
| PUB-0293 | 90.9 | 3 | 3 | 0 / 0 | A | - |
| PUB-0294 | 90.2 | 3 | 3 | 0 / 0 | A | - |
| PUB-0295 | 97.5 | 2 | 2 | 0 / 0 | A | - |
| PUB-0296 | - | - | - | - | - | not in Excel: Open method of Workbooks class failed |
| PUB-0297 | 91.0 | 2 | 2 | 12 / 6 | D | C-TEXT-MISSING: oracle 'صن' reads '  ' in the candidate, at (132.14, 65.04) pt |
| PUB-0298 | - | - | - | - | - | not in Excel: Open method of Workbooks class failed |
| PUB-0299 | 93.7 | 2 | 2 | 0 / 0 | A | - |
| PUB-0300 | 96.6 | 1 | 1 | 0 / 0 | B | M-SSIM-FLOOR: page SSIM 0.96927 is below RUBRIC §4's floor of 0.9700, over 2143890 window position(s) |
| PUB-0301 | 88.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0302 | - | - | - | - | - | nothing to print |
| PUB-0303 | 74.0 | 1 | 1 | 0 / 0 | A | from 'cell' on, words stand 8 pt too far left |
| PUB-0304 | 82.0 | 2 | 2 | 2 / 11 | D | from 'MONTHLY' on, words stand 10 pt too far left |
| PUB-0305 | 38.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0306 | 83.6 | 1 | 1 | 48 / 48 | D | '사이버서당' reads '     ' |
| PUB-0307 | 91.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0308 | 61.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0309 | 45.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0310 | 97.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0311 | 85.1 | 1 | 1 | 3 / 3 | D | '#NAME?' reads '\_abc' |
| PUB-0312 | 93.9 | 3 | 3 | 0 / 0 | B | M-SSIM-FLOOR: page SSIM 0.92825 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0313 | 92.8 | 1 | 1 | 0 / 0 | A | - |
| PUB-0314 | 89.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0315 | 92.5 | 2 | 2 | 0 / 0 | A | - |
| PUB-0316 | 92.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0317 | 77.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0318 | 89.8 | 1 | 1 | 0 / 0 | A | - |
| PUB-0319 | 95.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0320 | - | - | - | - | - | nothing to print |
| PUB-0321 | 74.0 | 1 | 1 | 0 / 0 | A | from 'cell' on, words stand 8 pt too far left |
| PUB-0322 | 74.0 | 1 | 1 | 0 / 0 | A | from 'cell' on, words stand 8 pt too far left |
| PUB-0323 | 74.0 | 1 | 1 | 0 / 0 | A | from 'cell' on, words stand 8 pt too far left |
| PUB-0324 | - | - | - | - | - | nothing to print |
| PUB-0325 | 92.2 | 3 | 3 | 0 / 0 | A | - |
| PUB-0326 | 87.0 | 1 | 1 | 4 / 5 | D | 'Column\_2\_ECxotelunmdend\_3' reads 'Column\_2\_ECxotleunmdne\_d3' |
| PUB-0327 | - | - | - | - | - | not in Excel: Excel cannot open the file 'workbook.xlsx' because the file format or file extension is not valid. Verify that the file has not been corrupted and that the file extension matches the format of the file. |
| PUB-0328 | 93.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0329 | 94.3 | 1 | 1 | 0 / 0 | C | M-CF-VISUAL: region SSIM 0.89803 over the conditional-formatting probe is below RUBRIC M4's 0.90, over 48024 window position(s) |
| PUB-0330 | 93.6 | 1 | 1 | 0 / 0 | C | M-CF-VISUAL: region SSIM 0.85742 over the conditional-formatting probe is below RUBRIC M4's 0.90, over 48024 window position(s) |
| PUB-0331 | 93.9 | 3 | 3 | 0 / 0 | C | M-CF-VISUAL: region SSIM 0.89803 over the conditional-formatting probe is below RUBRIC M4's 0.90, over 48024 window position(s) |
| PUB-0332 | 74.0 | 1 | 1 | 0 / 0 | D | from 'N' on, words stand 27 pt too far left |
| PUB-0333 | 74.6 | 1 | 1 | 0 / 0 | D | from 'N' on, words stand 27 pt too far left |
| PUB-0334 | 71.9 | 1 | 1 | 0 / 0 | D | from 'N' on, words stand 27 pt too far left |
| PUB-0335 | 91.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0336 | 91.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0337 | 88.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0338 | 87.1 | 1 | 1 | 3 / 0 | D | '30' is missing |
| PUB-0339 | 75.3 | 1 | 1 | 6 / 3 | D | 'alpha' reads '1' |
| PUB-0340 | 82.7 | 2 | 2 | 12 / 6 | D | '10' is on page 2, Excel prints it on page 1 |
| PUB-0341 | 88.5 | 1 | 1 | 0 / 0 | A | the first word, 's', stands 7 pt too low |
| PUB-0342 | 87.9 | 1 | 1 | 0 / 0 | A | the first word, 's', stands 7 pt too low |
| PUB-0343 | 72.8 | 1 | 1 | 0 / 0 | D | the first word, 's', stands 11 pt too low |
| PUB-0344 | 94.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0345 | 47.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0346 | 93.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0347 | 94.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0348 | 94.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0349 | 94.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0350 | 94.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0351 | 53.3 | 1 | 1 | 0 / 0 | C | the first word, 'region', stands 26 pt too far right |
| PUB-0352 | 46.6 | 1 | 1 | 0 / 0 | C | the first word, 'region', stands 25 pt too far right |
| PUB-0353 | 57.4 | 1 | 1 | 0 / 0 | B | the first word, 'region', stands 31 pt too far right |
| PUB-0354 | 90.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0355 | 65.3 | 1 | 1 | 0 / 0 | D | from 'a' on, words stand 16 pt too far left |
| PUB-0356 | 90.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0357 | 77.9 | 1 | 1 | 3 / 3 | D | '都市' reads '  ' |
| PUB-0358 | 72.1 | 1 | 1 | 0 / 0 | C | the first word, 'region', stands 26 pt too far right |
| PUB-0359 | 94.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0360 | 67.5 | 1 | 1 | 0 / 0 | A | from 'paragraph' on, words stand 8 pt too far left |
