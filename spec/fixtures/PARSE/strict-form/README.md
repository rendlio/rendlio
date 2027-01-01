# PARSE/strict-form

**Exercises:** FS-01 §2.3 and §4.4, FS-02 §10.1 rule 8: a workbook that Excel saved as "Strict Open XML
Spreadsheet" prints as Excel prints it.

**Registered under:** `F-PARSE-strict-ooxml` (FS-01).

## Intent

`input.xlsx` is the strict file, `common.xlsx` the same workbook as Excel saved it as "Excel Workbook" in the
same minute, and `excel.pdf` Excel's page of the strict one. On its one sheet stands what Excel writes in
another way in the strict form:

| place | what it holds | in the strict file |
|---|---|---|
| `B3:B12` | dates, times and a duration; nought, five, sixty, sixty-one and minus one as dates | `t="d"` and a text; the first days of the calendar are other dates than in the common file |
| `B14` | a thick red side on the left, a thin blue one on the right | `<start>`, `<end>` |
| `B16` | a rule with a green left side | `<start>` in the `dxf` |
| `D3:E7` | a shape in a lighter accent colour, with a raised 2 in its text | `40%`, `60%`, `30%` |
| `D9:E9` | a check box | its shape stands in the drawing, among the others |
| `A3` | a note, which Excel does not print | its box is the `mc:Fallback` of an empty `mc:Choice` |
| `A21:E34` | a column chart in a darker accent colour | the chart by its strict name; `75%` |
| header | a picture | `legacyDrawingHF` inside an `mc:Choice` for VML |

## Expected outcome

Exit 1. The check box, the chart and the picture in the header are drawn in both files. A `diagnose` answers 2, because
it draws no chart and says so of every one. `common.xlsx` has one entry more, `F-PARSE-mc-compat`: Excel wraps its
sheet's `controls` in an `mc:Choice` for programs that know Excel 2010, without an `mc:Fallback`.

## Excel verdict

**Desktop Excel opens both**: 16.0.20625 saved them and exported `excel.pdf` from `input.xlsx`, 31 December
2026.

## Provenance

`tools/oracle-probe/fs01-strict-form.ps1` makes the workbook in Excel, saves it twice, takes the author's name,
the folder and the dates out of both files and exports the page.

## Assertions

`tests/Rendlio.Engine.Tests/StrictFormConversionTests.cs`: the dates of `input.xlsx` are what Excel prints, those
of `common.xlsx` too; everything else on the page is the same for both files, and the report but for the entry
named above. The rules one by one
are `tests/Rendlio.Ooxml.Tests/StrictFormTests.cs`'.

**No golden `expected.ir.json`:** the answers are Excel's.
