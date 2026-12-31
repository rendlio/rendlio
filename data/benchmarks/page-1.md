# Page 1 against Excel's page 1

Written by `harness score`, never by hand. Rendlio Sheets 1.0.2, fonts `ofl-only`, against the PDFs of Excel 16.0.20625.20254-CC. State of the source: `1c52c4936386d1e433ec930e7d5211c57265356e` ([what that is](schema.md#the-state)).

**Alike** goes from 0 to 100: of everything that is on the two sheets, how much is the same in the same place. 100 is Excel's own page, 0 is an empty sheet or a page whose content stands somewhere else. White paper does not count.

| | Files |
|---|---:|
| Compared | 336 |
| **Alike, on average** | **92.2** |
| As many pages as Excel | 331 |
| Every word and number there, and no other | 270 |
| Acceptable by [the rubric](../../docs/RUBRIC.md) | 241 |
| Nothing to print, in Excel and here | 15 |
| Not opened by Excel | 9 |
| Not measured | 0 |

## Where page 1 first differs

Read from the top left. Everything after the first difference is usually its consequence.

| First difference | Files |
|---|---:|
| word | 49 |
| drawing | 23 |
| columns | 18 |
| page break | 9 |
| extra word | 5 |
| start | 4 |
| pages | 4 |
| rows | 2 |
| paper | 1 |

## The files

Words: missing / too many, over the whole document. A word of page 1 that Excel shows whole and we cut off or cover is missing.

| File | Alike | Pages | Excel's | Words | Band | First difference |
|---|---:|---:|---:|---:|---|---|
| PUB-0001 | 95.3 | 3 | 3 | 0 / 0 | D | from 'Click' on, words stand 6 pt too far left |
| PUB-0002 | - | - | - | - | - | not in Excel: Open method of Workbooks class failed |
| PUB-0003 | 92.1 | 2 | 2 | 0 / 0 | D | from '운영' on, words stand 5 pt too far left |
| PUB-0004 | - | - | - | - | - | nothing to print |
| PUB-0005 | - | - | - | - | - | nothing to print |
| PUB-0006 | 92.9 | 11 | 11 | 65 / 24 | D | C-SHEET-PAGE-COUNT: sheet 'Hires by Function': oracle prints 0 page(s), candidate prints 1 |
| PUB-0007 | 92.9 | 11 | 11 | 65 / 24 | D | C-SHEET-PAGE-COUNT: sheet 'Hires by Function': oracle prints 0 page(s), candidate prints 1 |
| PUB-0008 | 95.3 | 2 | 2 | 0 / 0 | B | from 'test' on, words stand 12 pt too far right |
| PUB-0009 | 95.3 | 2 | 2 | 0 / 0 | B | the first word, 'testdoc', stands 11 pt too far right |
| PUB-0010 | 92.6 | 10 | 10 | 67 / 26 | D | 'workbook' reads 'workbook.xlsx' |
| PUB-0011 | 83.5 | 45 | 45 | 0 / 0 | A | - |
| PUB-0012 | 98.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0013 | 98.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0014 | 100.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0015 | - | - | - | - | - | nothing to print |
| PUB-0016 | 92.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0017 | 97.9 | 4 | 4 | 0 / 0 | A | - |
| PUB-0018 | 91.5 | 4 | 4 | 126 / 0 | D | 'g' is missing |
| PUB-0019 | 93.3 | 2 | 2 | 0 / 0 | A | - |
| PUB-0020 | 87.6 | 17 | 17 | 127 / 0 | D | from 'Cosine' on, words stand 4 pt too far right |
| PUB-0021 | 84.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0022 | 82.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0023 | 95.5 | 2 | 2 | 0 / 0 | D | C-TEXT-NUM: oracle 'SubHeader1SubHeader2SubHeader3SubHeader4SubHeader5SubHeader6SubHeader7SubHeader8' reads 'SubHeader1' in the candidate, at (56.4, 106.46) pt |
| PUB-0024 | 99.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0025 | 99.0 | 4 | 4 | 0 / 0 | A | - |
| PUB-0026 | 98.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0027 | 97.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0028 | 88.1 | 2 | 2 | 0 / 0 | D | '4' is missing |
| PUB-0029 | 95.0 | 2 | 2 | 30 / 0 | D | '5' is missing |
| PUB-0030 | 96.2 | 4 | 4 | 26 / 0 | D | '1/2' is on page 2, Excel prints it on page 1 |
| PUB-0031 | 97.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0032 | 98.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0033 | 98.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0034 | 96.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0035 | 97.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0036 | 98.3 | 38 | 38 | 0 / 0 | A | - |
| PUB-0037 | 98.7 | 23 | 23 | 5 / 4 | D | C-TEXT-NUM: oracle '$R\[\]{B,shee$tRL\[in\]{kA=,tsrhueee,rteLpineka=tNtruume}=2}' reads '$R\[\]{B,shee$tLRi\[n\]k{A=t,srhuee,erteLpineka=tNtruume}=2}' in the candidate, at (159.14, 65.76) pt |
| PUB-0038 | 97.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0039 | 97.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0040 | 96.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0041 | 97.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0042 | 98.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0043 | 36.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0044 | 99.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0045 | - | - | - | - | - | nothing to print |
| PUB-0046 | 96.0 | 6 | 6 | 0 / 1 | D | C-TEXT-EXTRA: candidate '現代の代表的な企業形態の一。株主は株式の引受価額を限度とする有限の出資義務を負うだけとなる' at (-441.84, 225.15) pt is not in the oracle |
| PUB-0047 | 53.6 | 3 | 12 | 0 / 0 | D | prints 3 pages, Excel prints 12 pages |
| PUB-0048 | 98.6 | 4 | 4 | 0 / 0 | A | - |
| PUB-0049 | 96.5 | 2 | 2 | 0 / 0 | A | - |
| PUB-0050 | 98.8 | 48 | 48 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.96859 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0051 | 99.2 | 2 | 2 | 0 / 0 | A | - |
| PUB-0052 | 99.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0053 | 99.6 | 4 | 4 | 0 / 0 | A | - |
| PUB-0054 | 59.9 | 1 | 2 | 0 / 0 | D | the first word, 'Balance', stands 4 pt too high |
| PUB-0055 | - | - | - | - | - | nothing to print |
| PUB-0056 | - | - | - | - | - | not in Excel: Open method of Workbooks class failed |
| PUB-0057 | 97.8 | 4 | 4 | 6 / 6 | D | C-PAGE-BREAK: 'Lorena' is on page 2 in the oracle and page 3 in the candidate |
| PUB-0058 | 98.6 | 35 | 35 | 4 / 0 | D | C-GARBLED: the candidate page extracts no text at all where the oracle has 1 token(s) |
| PUB-0059 | 98.8 | 1821 | 1821 | 0 / 0 | A | - |
| PUB-0060 | 98.5 | 4 | 4 | 2 / 0 | D | C-GARBLED: the candidate page extracts no text at all where the oracle has 2 token(s) |
| PUB-0061 | 95.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0062 | 98.0 | 3 | 3 | 0 / 0 | A | - |
| PUB-0063 | 99.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0064 | 98.6 | 2 | 2 | 0 / 0 | A | - |
| PUB-0065 | 98.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0066 | 97.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0067 | 72.0 | 2 | 1 | 1 / 1 | D | '𝝊𝝋𝝌𝝍𝝎𝝏𝝐𝝑𝝒𝝓𝝔𝝕𝝖𝝗𝝘𝝙𝝚𝝛𝝜𝝝...' reads '                                        ...' |
| PUB-0068 | 96.5 | 4 | 4 | 0 / 0 | B | M-SSIM-FLOOR: page SSIM 0.95646 is below RUBRIC §4's floor of 0.9700, over 2143890 window position(s) |
| PUB-0069 | 98.4 | 14 | 14 | 3 / 1 | D | C-TEXT-MISSING: oracle 'Soco/E' reads 'Soco/En' in the candidate, at (155.06, 363.53) pt |
| PUB-0070 | 98.4 | 14 | 14 | 3 / 1 | D | C-TEXT-MISSING: oracle 'Soco/E' reads 'Soco/En' in the candidate, at (155.06, 363.53) pt |
| PUB-0071 | 99.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0072 | 92.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0073 | 72.1 | 3 | 3 | 0 / 0 | A | from 'About' on, words stand 6 pt too far left |
| PUB-0074 | 99.0 | 3 | 3 | 0 / 0 | A | - |
| PUB-0075 | 88.6 | 2 | 2 | 0 / 0 | B | M-CF-VISUAL: colour error 7.684 over the conditional-formatting probe is above RUBRIC M4's 5.0 |
| PUB-0076 | - | - | - | - | - | nothing to print |
| PUB-0077 | 29.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0078 | 99.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0079 | 96.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0080 | 97.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0081 | 98.4 | 3 | 3 | 0 / 0 | A | - |
| PUB-0082 | 97.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0083 | 88.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0084 | 97.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0085 | 96.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0086 | 94.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0087 | - | - | - | - | - | nothing to print |
| PUB-0088 | 97.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0089 | 47.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0090 | 80.8 | 1 | 1 | 0 / 0 | A | - |
| PUB-0091 | 65.9 | 23 | 23 | 0 / 0 | C | from '08:38' on, words stand 4 pt too far right |
| PUB-0092 | 97.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0093 | 98.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0094 | 98.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0095 | 77.8 | 1 | 1 | 1 / 2 | D | '#NAME?' reads 'pls.' |
| PUB-0096 | 98.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0097 | 99.1 | 2 | 2 | 0 / 3 | D | C-TEXT-EXTRA: candidate 'my' at (-60.667, 194.32) pt is not in the oracle |
| PUB-0098 | 100.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0099 | 98.8 | 2 | 2 | 0 / 0 | A | - |
| PUB-0100 | 97.0 | 5 | 5 | 2 / 2 | D | 'workbook' reads 'workbook.xlsx' |
| PUB-0101 | 99.8 | 1 | 1 | 0 / 0 | A | - |
| PUB-0102 | 98.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0103 | 98.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0104 | 98.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0105 | 98.8 | 11 | 11 | 0 / 0 | A | - |
| PUB-0106 | 96.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0107 | 98.6 | 2 | 2 | 0 / 0 | A | - |
| PUB-0108 | 98.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0109 | 98.0 | 10 | 10 | 0 / 0 | A | - |
| PUB-0110 | 99.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0111 | 91.1 | 84 | 84 | 20436 / 86 | D | 'Bearbeitung' is on page 2, Excel prints it on page 1 |
| PUB-0112 | 99.8 | 1 | 1 | 0 / 0 | A | - |
| PUB-0113 | 98.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0114 | 99.1 | 3 | 3 | 23 / 5 | D | C-TEXT-NUM: oracle '14' is not in the candidate, at (168.17, 280.2) pt |
| PUB-0115 | 98.8 | 1 | 1 | 0 / 0 | A | - |
| PUB-0116 | 97.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0117 | 98.1 | 27 | 27 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.92555 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0118 | 98.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0119 | 98.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0120 | 98.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0121 | 99.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0122 | 98.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0123 | 98.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0124 | 100.0 | 1064 | 1064 | 0 / 0 | A | - |
| PUB-0125 | 98.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0126 | 94.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0127 | 0.0 | 4 | 4 | 90 / 0 | D | 'Area' is on page 2, Excel prints it on page 1 |
| PUB-0128 | 67.8 | 1 | 1 | 3 / 0 | D | 'C:\\Users\\Leo\\' is missing |
| PUB-0129 | 98.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0130 | 99.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0131 | 98.7 | 3 | 3 | 6 / 4 | D | 'VanDervJoimrt' is cut off |
| PUB-0132 | - | - | - | - | - | nothing to print |
| PUB-0133 | 98.3 | 108 | 108 | 0 / 0 | A | - |
| PUB-0134 | 88.5 | 1 | 1 | 4 / 5 | D | '(dG' reads 'd(G' |
| PUB-0135 | 53.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0136 | 96.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0137 | 98.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0138 | 97.3 | 2 | 2 | 0 / 0 | A | - |
| PUB-0139 | 99.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0140 | 99.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0141 | 99.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0142 | 98.4 | 2 | 2 | 0 / 0 | A | - |
| PUB-0143 | 93.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0144 | 99.0 | 2 | 2 | 0 / 0 | A | - |
| PUB-0145 | 96.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0146 | 97.7 | 2 | 2 | 0 / 0 | A | - |
| PUB-0147 | 97.6 | 2 | 2 | 0 / 16 | D | 'Demo' is on page 1, Excel prints it on page 2 |
| PUB-0148 | 94.8 | 4 | 4 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.9478 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0149 | 99.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0150 | 100.0 | 2 | 2 | 0 / 0 | A | - |
| PUB-0151 | 98.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0152 | 99.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0153 | 97.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0154 | 93.9 | 1 | 1 | 2 / 2 | D | '67.10' reads '0.067' |
| PUB-0155 | 98.1 | 2 | 2 | 0 / 0 | A | - |
| PUB-0156 | 97.9 | 11 | 11 | 0 / 0 | A | - |
| PUB-0157 | 98.8 | 1 | 1 | 0 / 0 | A | - |
| PUB-0158 | 96.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0159 | 94.9 | 1 | 1 | 0 / 0 | A | from '-' on, words stand 5 pt too far right |
| PUB-0160 | 97.6 | 9 | 9 | 16 / 0 | D | '1/2' is on page 9, Excel prints it on page 1 |
| PUB-0161 | 98.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0162 | 97.9 | 2 | 2 | 0 / 0 | A | - |
| PUB-0163 | 99.5 | 2 | 3 | 6 / 0 | D | prints 2 pages, Excel prints 3 pages |
| PUB-0164 | 99.1 | 4 | 4 | 16 / 35 | D | C-TEXT-NUM: oracle '9' is not in the candidate, at (408.55, 181.08) pt |
| PUB-0165 | 98.4 | 1 | 1 | 2 / 1 | D | 'DeDnVt' is cut off |
| PUB-0166 | 94.7 | 2 | 2 | 0 / 0 | A | - |
| PUB-0167 | 98.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0168 | - | - | - | - | - | not in Excel: Open method of Workbooks class failed |
| PUB-0169 | 99.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0170 | 98.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0171 | - | - | - | - | - | nothing to print |
| PUB-0172 | 96.8 | 3 | 3 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.9581 is below RUBRIC §4's floor of 0.9700, over 2143890 window position(s) |
| PUB-0173 | 99.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0174 | - | - | - | - | - | nothing to print |
| PUB-0175 | 98.1 | 67 | 67 | 11 / 27 | D | C-TEXT-EXTRA: candidate 'uals' at (515.76, 382.923) pt is not in the oracle |
| PUB-0176 | 93.3 | 36 | 36 | 22 / 22 | D | C-TEXT-MISSING: oracle 'workbook' reads 'workbook.xlsx' in the candidate, at (291.41, 43.56) pt |
| PUB-0177 | 99.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0178 | 30.8 | 4 | 4 | 3 / 3 | D | C-TEXT-MISSING: oracle 'ShowImportExApuotrotFViatlidationAEprpreonrsd' reads 'ShowImportExApuotrotVFiatlidationAEprrpoernsd' in the candidate, at (52.8, 108.62) pt |
| PUB-0179 | 99.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0180 | 99.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0181 | 98.6 | 4 | 4 | 8 / 0 | D | 'e' is missing |
| PUB-0182 | 96.3 | 2 | 2 | 1 / 1 | D | 'Ѿ▼ᵚḊʥ12﴿﴾ﷺ' reads 'ﷺ﴾﴿Ѿ▼ᵚḊʥ12' |
| PUB-0183 | 93.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0184 | 99.2 | 2 | 2 | 0 / 0 | A | - |
| PUB-0185 | 94.3 | 3 | 3 | 0 / 0 | B | M-EDGE-DRIFT: max edge drift 4.022 pt on the column edge at x = 323.23 pt, median over 8 matched pair(s) of a 8-word cluster |
| PUB-0186 | 93.0 | 3 | 3 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.91894 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0187 | 93.0 | 8 | 8 | 10 / 10 | D | C-TEXT-NUM: oracle '1293' reads '75' in the candidate, at (157.944, 186.26) pt |
| PUB-0188 | 75.7 | 3 | 3 | 0 / 0 | A | - |
| PUB-0189 | 84.5 | 2 | 2 | 0 / 0 | A | - |
| PUB-0190 | 91.0 | 2 | 2 | 43 / 0 | D | 'Документ-в-докуме' is missing |
| PUB-0191 | 97.1 | 30 | 30 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.95581 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0192 | 98.4 | 12 | 12 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.94076 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0193 | 98.9 | 3 | 3 | 0 / 0 | A | - |
| PUB-0194 | 94.2 | 3 | 3 | 0 / 0 | B | M-SSIM-FLOOR: page SSIM 0.90576 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0195 | 94.2 | 4 | 4 | 0 / 0 | B | M-SSIM-FLOOR: page SSIM 0.87947 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0196 | 98.8 | 2 | 2 | 0 / 0 | A | - |
| PUB-0197 | 98.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0198 | 98.1 | 116 | 116 | 10 / 11 | D | from 'D' on, words stand 8 pt too low and 7 pt too far left |
| PUB-0199 | 98.7 | 5 | 5 | 0 / 0 | A | - |
| PUB-0200 | 94.6 | 9 | 9 | 0 / 0 | C | M-EDGE-DRIFT: max edge drift 4.801 pt on the column edge at x = 363.07 pt, median over 10 matched pair(s) of a 10-word cluster |
| PUB-0201 | 99.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0202 | - | - | - | - | - | nothing to print |
| PUB-0203 | 96.1 | 1 | 1 | 2 / 2 | D | from '#Missing' on, words stand 29 pt too low and 52 pt too far right |
| PUB-0204 | 75.5 | 1 | 1 | 0 / 0 | A | from 'text' on, words stand 10 pt too far left |
| PUB-0205 | 98.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0206 | 98.9 | 2 | 2 | 0 / 0 | A | - |
| PUB-0207 | 98.0 | 4156 | 4180 | 5286 / 5276 | D | '/N0C0A0C50A' reads '/N0C0A0C5A0' |
| PUB-0208 | 83.2 | 5 | 5 | 88 / 28 | D | 'l' is missing |
| PUB-0209 | 98.3 | 7 | 7 | 0 / 0 | A | - |
| PUB-0210 | 98.7 | 3 | 3 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.96526 is below RUBRIC §4's floor of 0.9700, over 2143890 window position(s) |
| PUB-0211 | 97.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0212 | 94.5 | 8 | 8 | 254 / 285 | D | C-TEXT-NUM: oracle '#VALUE!' reads '\|1e5\|' in the candidate, at (120.98, 108.5) pt |
| PUB-0213 | 94.5 | 14 | 14 | 0 / 0 | D | C-TEXT-MISSING: oracle 'Fractions,' reads 'Fra' in the candidate, at (-2.64, 445.87) pt |
| PUB-0214 | 98.9 | 4 | 4 | 0 / 0 | A | - |
| PUB-0215 | 99.3 | 2 | 2 | 0 / 0 | A | - |
| PUB-0216 | - | - | - | - | - | nothing to print |
| PUB-0217 | 97.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0218 | 99.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0219 | 96.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0220 | 98.6 | 2 | 2 | 0 / 0 | A | - |
| PUB-0221 | 98.2 | 2 | 2 | 0 / 0 | A | - |
| PUB-0222 | 98.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0223 | 44.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0224 | 98.9 | 2 | 2 | 0 / 0 | A | - |
| PUB-0225 | 93.6 | 281 | 281 | 0 / 0 | D | C-TEXT-NUM: oracle '46,097,753' is not in the candidate, at (110.18, 254.45) pt |
| PUB-0226 | 97.5 | 12 | 12 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.96037 is below RUBRIC §4's floor of 0.9700, over 2143890 window position(s) |
| PUB-0227 | 35.9 | 3 | 3 | 0 / 0 | A | - |
| PUB-0228 | 98.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0229 | 93.0 | 2 | 2 | 0 / 0 | B | M-SSIM-FLOOR: page SSIM 0.9148 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0230 | 99.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0231 | 99.4 | 2 | 2 | 0 / 0 | A | - |
| PUB-0232 | 84.1 | 2 | 2 | 0 / 0 | A | - |
| PUB-0233 | 84.8 | 1 | 1 | 0 / 0 | A | - |
| PUB-0234 | 98.3 | 7 | 7 | 0 / 0 | A | - |
| PUB-0235 | 98.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0236 | 99.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0237 | 98.4 | 2 | 2 | 0 / 0 | A | - |
| PUB-0238 | 98.1 | 9 | 9 | 10 / 10 | D | C-TEXT-NUM: oracle '2007' is not in the candidate, at (114.02, 108.62) pt |
| PUB-0239 | 93.4 | 1 | 1 | 0 / 0 | B | M-CF-VISUAL: colour error 12.958 over the conditional-formatting probe is above RUBRIC M4's 5.0 |
| PUB-0240 | 42.6 | 2 | 2 | 0 / 0 | B | M-SSIM-FLOOR: page SSIM 0.94086 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0241 | 73.6 | 1 | 1 | 24 / 0 | D | '1' is missing |
| PUB-0242 | 97.8 | 1 | 1 | 0 / 0 | A | - |
| PUB-0243 | 27.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0244 | 97.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0245 | 98.2 | 2 | 2 | 0 / 14 | D | C-TEXT-NUM: candidate '1.' at (-248.88, 103.114) pt is not in the oracle |
| PUB-0246 | 98.3 | 4 | 4 | 0 / 18 | D | C-TEXT-EXTRA: candidate 'Sheet' at (-244.988, 83.739) pt is not in the oracle |
| PUB-0247 | 98.3 | 4 | 4 | 0 / 13 | D | C-TEXT-NUM: candidate '120' at (-406.57, 72.968) pt is not in the oracle |
| PUB-0248 | 98.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0249 | 97.7 | 3 | 3 | 36 / 36 | D | 'overwritStehnould' reads 'overwrittSehnould' |
| PUB-0250 | 96.1 | 6 | 6 | 0 / 0 | A | - |
| PUB-0251 | 82.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0252 | 97.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0253 | 99.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0254 | 87.6 | 5 | 5 | 2 / 0 | D | C-TEXT-NUM: oracle '0.00' is not in the candidate, at (118.94, 81.62) pt |
| PUB-0255 | 98.4 | 550 | 550 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.95703 is below RUBRIC §4's floor of 0.9700, over 2143890 window position(s) |
| PUB-0256 | 99.5 | 2 | 2 | 0 / 0 | A | - |
| PUB-0257 | 70.6 | 1 | 1 | 2 / 0 | D | 'Apache\_POI\_project\_logo\_(2018).pdf' is missing |
| PUB-0258 | 98.7 | 1 | 1 | 0 / 0 | B | page 1 is 612 x 792 pt, Excel's is 595 x 842 pt |
| PUB-0259 | 100.0 | 5 | 5 | 51 / 0 | D | C-GARBLED: the candidate page extracts no text at all where the oracle has 17 token(s) |
| PUB-0260 | 66.5 | 1 | 1 | 0 / 0 | D | C-TEXT-NUM: oracle '2' reads '246.00' in the candidate, at (312.05, 111.26) pt |
| PUB-0261 | 73.0 | 40 | 40 | 0 / 1 | D | from 'Gas' on, words stand 5 pt too low |
| PUB-0262 | 99.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0263 | - | - | - | - | - | not in Excel: Open method of Workbooks class failed |
| PUB-0264 | 99.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0265 | 93.8 | 1 | 1 | 0 / 0 | A | - |
| PUB-0266 | 98.6 | 2 | 2 | 0 / 16 | D | '6' is on page 1, Excel prints it on page 2 |
| PUB-0267 | 98.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0268 | 98.8 | 1 | 1 | 0 / 0 | A | - |
| PUB-0269 | 99.0 | 2 | 2 | 0 / 0 | A | - |
| PUB-0270 | - | - | - | - | - | not in Excel: Open method of Workbooks class failed |
| PUB-0271 | 97.5 | 12 | 12 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.96037 is below RUBRIC §4's floor of 0.9700, over 2143890 window position(s) |
| PUB-0272 | 99.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0273 | 98.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0274 | 96.9 | 2 | 2 | 0 / 0 | A | - |
| PUB-0275 | 98.8 | 2 | 2 | 0 / 8 | D | C-TEXT-EXTRA: candidate 'conditional' at (2.88, 65.096) pt is not in the oracle |
| PUB-0276 | 96.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0277 | 47.6 | 3 | 3 | 0 / 0 | C | M-SSIM-FLOOR: page SSIM 0.9603 is below RUBRIC §4's floor of 0.9700, over 2073335 window position(s) |
| PUB-0278 | 86.6 | 1 | 1 | 3 / 2 | D | 'workbook' reads 'workbook.xlsx' |
| PUB-0279 | 76.7 | 270 | 270 | 40 / 40 | D | '70.5' reads '71' |
| PUB-0280 | 99.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0281 | 41.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0282 | 98.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0283 | 98.8 | 1 | 1 | 0 / 0 | A | - |
| PUB-0284 | 95.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0285 | 95.0 | 1 | 1 | 0 / 0 | A | - |
| PUB-0286 | 17.0 | 1 | 1 | 1 / 1 | D | '#REF!' reads '30' |
| PUB-0287 | 100.0 | 84 | 84 | 340 / 4 | D | 'Introduction' is on page 5, Excel prints it on page 1 |
| PUB-0288 | 98.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0289 | 97.6 | 3321 | 3321 | 894 / 884 | - | - |
| PUB-0290 | - | - | - | - | - | not in Excel: Open method of Workbooks class failed |
| PUB-0291 | 99.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0292 | 98.2 | 3 | 3 | 0 / 0 | B | M-SSIM-FLOOR: page SSIM 0.96695 is below RUBRIC §4's floor of 0.9700, over 2143890 window position(s) |
| PUB-0293 | 99.1 | 3 | 3 | 0 / 0 | A | - |
| PUB-0294 | 99.1 | 3 | 3 | 0 / 0 | A | - |
| PUB-0295 | 99.3 | 2 | 2 | 0 / 0 | A | - |
| PUB-0296 | - | - | - | - | - | not in Excel: Open method of Workbooks class failed |
| PUB-0297 | 99.2 | 2 | 2 | 11 / 17 | D | C-TEXT-MISSING: oracle 'صن' reads 'Sص' in the candidate, at (132.14, 65.04) pt |
| PUB-0298 | - | - | - | - | - | not in Excel: Open method of Workbooks class failed |
| PUB-0299 | 98.7 | 2 | 2 | 0 / 0 | A | - |
| PUB-0300 | 98.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0301 | 94.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0302 | - | - | - | - | - | nothing to print |
| PUB-0303 | 92.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0304 | 88.3 | 2 | 2 | 2 / 11 | D | '$3,750' is missing |
| PUB-0305 | 39.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0306 | 90.6 | 1 | 1 | 0 / 0 | B | the first word, '사이버서당', stands 11 pt too far right |
| PUB-0307 | 98.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0308 | 62.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0309 | 46.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0310 | 97.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0311 | 88.4 | 1 | 1 | 3 / 3 | D | '#NAME?' reads '\_abc' |
| PUB-0312 | 99.2 | 3 | 3 | 0 / 0 | A | - |
| PUB-0313 | 98.4 | 1 | 1 | 0 / 0 | A | - |
| PUB-0314 | 98.8 | 1 | 1 | 0 / 0 | A | - |
| PUB-0315 | 96.8 | 2 | 2 | 0 / 0 | A | - |
| PUB-0316 | 97.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0317 | 96.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0318 | 99.5 | 1 | 1 | 0 / 0 | A | - |
| PUB-0319 | 99.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0320 | - | - | - | - | - | nothing to print |
| PUB-0321 | 92.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0322 | 92.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0323 | 92.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0324 | - | - | - | - | - | nothing to print |
| PUB-0325 | 99.0 | 3 | 3 | 0 / 0 | A | - |
| PUB-0326 | 88.9 | 1 | 1 | 4 / 5 | D | 'Column\_2\_ECxotelunmdend\_3' reads 'Column\_2\_ECxotleunmdne\_d3' |
| PUB-0327 | - | - | - | - | - | not in Excel: Excel cannot open the file 'workbook.xlsx' because the file format or file extension is not valid. Verify that the file has not been corrupted and that the file extension matches the format of the file. |
| PUB-0328 | 97.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0329 | 97.6 | 1 | 1 | 0 / 0 | B | M-CF-VISUAL: region SSIM 0.83597 over the conditional-formatting probe is below RUBRIC M4's 0.90, over 28304 window position(s) |
| PUB-0330 | 96.6 | 1 | 1 | 0 / 0 | B | M-CF-VISUAL: region SSIM 0.74425 over the conditional-formatting probe is below RUBRIC M4's 0.90, over 28304 window position(s) |
| PUB-0331 | 98.2 | 3 | 3 | 0 / 0 | C | M-CF-VISUAL: region SSIM 0.79856 over the conditional-formatting probe is below RUBRIC M4's 0.90, over 28304 window position(s) |
| PUB-0332 | 78.3 | 1 | 1 | 0 / 0 | D | from 'N' on, words stand 27 pt too far left |
| PUB-0333 | 78.7 | 1 | 1 | 0 / 0 | D | from 'N' on, words stand 27 pt too far left |
| PUB-0334 | 76.6 | 1 | 1 | 0 / 0 | D | from 'N' on, words stand 27 pt too far left |
| PUB-0335 | 98.1 | 1 | 1 | 0 / 0 | A | - |
| PUB-0336 | 98.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0337 | 97.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0338 | 91.6 | 1 | 1 | 3 / 0 | D | '30' is missing |
| PUB-0339 | 79.1 | 1 | 1 | 6 / 3 | D | 'alpha' reads '1' |
| PUB-0340 | 89.1 | 2 | 2 | 12 / 6 | D | '10' is on page 2, Excel prints it on page 1 |
| PUB-0341 | 93.0 | 1 | 1 | 0 / 0 | A | the first word, 's', stands 7 pt too low |
| PUB-0342 | 92.5 | 1 | 1 | 0 / 0 | A | the first word, 's', stands 7 pt too low |
| PUB-0343 | 79.4 | 1 | 1 | 0 / 0 | D | the first word, 's', stands 11 pt too low |
| PUB-0344 | 98.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0345 | 48.8 | 1 | 1 | 0 / 0 | A | - |
| PUB-0346 | 96.2 | 1 | 1 | 0 / 0 | A | - |
| PUB-0347 | 98.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0348 | 98.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0349 | 98.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0350 | 98.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0351 | 99.8 | 1 | 1 | 0 / 0 | A | - |
| PUB-0352 | 99.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0353 | 99.6 | 1 | 1 | 0 / 0 | A | - |
| PUB-0354 | 97.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0355 | 67.6 | 1 | 1 | 0 / 0 | D | from 'a' on, words stand 16 pt too far left |
| PUB-0356 | 97.9 | 1 | 1 | 0 / 0 | A | - |
| PUB-0357 | 97.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0358 | 99.3 | 1 | 1 | 0 / 0 | A | - |
| PUB-0359 | 98.7 | 1 | 1 | 0 / 0 | A | - |
| PUB-0360 | 66.7 | 1 | 1 | 0 / 0 | B | from 'paragraph' on, words stand 8 pt too far left |
