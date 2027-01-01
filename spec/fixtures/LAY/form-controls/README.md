# LAY/form-controls

**Exercises:** FS-03 §14.4, which draws form controls, and FS-01 §4.15, which reads them.

**Registered under:** `F-LAY-form-control` (FS-03).

## Intent

Every kind of form control that a workbook of today can hold, made by Excel, with the states that change what is on
the paper. Each control is named after what it is there for.

| sheet | what it holds |
|---|---|
| `Form` | at 100 %: check boxes that are ticked, empty, mixed, linked to TRUE and to `#N/A`, with two lines of words, with a fill and a line, and without words; option buttons in a group box, and a group box without a title; a label; drop-downs with an entry chosen, with none, and linked to a number; lists with one entry chosen, with several, and scrolled; two scroll bars, a spinner and a button that is set to print; three check boxes in a group of shapes |
| `Small` | six of them at 60 % |
| `Entries` | what the lists and drop-downs show: words, a number with a currency, a date, TRUE, an empty cell, `#DIV/0!` and a text of two lines |

`Hidden` and `Not printed`, on `Form`, are a check box that is not visible and a button as Excel makes it, which is not
set to print. Their words are "Nobody sees this".

## Ground truth

`excel.json` is what Excel 16.0.20625 printed of this very file on 31 December 2026, in points from the paper's
corner: per page the place of the picture that Excel makes of each control, for a check box and an option button the
state its mark shows, and the left end and the baseline of every line of words. The entries of the lists and
drop-downs are part of Excel's pictures; the test has them as they were read by eye.

`tools/oracle-probe/fs03-form-controls.ps1` makes the workbook and has Excel print it, `fs03-form-controls.py`
reads the answers.

## Excel verdict

**Desktop Excel opens it**: it wrote the workbook and exported the answers from it. The names that Excel puts into a
workbook are taken out.

## Assertions

- `tests/Rendlio.Layout.Tests/FormControlFixtureTests.cs`: every word on Excel's baseline, every control in Excel's
  place, to three quarters of a point across and down, every mark in Excel's state, the same entries, and nothing of
  the two that Excel leaves out, which the report has as `skipped`. The three quarters of a point are the offset of an
  anchor inside a cell, which Excel scales with the printed size of that cell, for every drawing alike.
- `tests/Rendlio.Engine.Tests/FormControlConversionTests.cs`: a `diagnose` says of them what a conversion says, exit 0
  both, and every run writes the same bytes.

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.
