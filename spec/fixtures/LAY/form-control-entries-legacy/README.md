# LAY/form-control-entries-legacy

**Exercises:** FS-03 §14.4 and FS-01 §4.15, for a workbook whose controls stand in the legacy drawing alone, as
Excel 2007 wrote them.

**Registered under:** `F-LAY-form-control` (FS-03).

## Intent

The workbook of `LAY/form-control-entries` without the parts of its controls, without the worksheet's `controls` and
without the stand-ins of the drawing part. What a list holds is then in its `x:ListItem` elements only.

## Ground truth

`excel.json` is what Excel 16.0.20625 printed of this very file on 31 December 2026, with the same facts as beside
`LAY/form-control-entries`. The two files are the same: Excel prints the two workbooks alike.

`tools/oracle-probe/fs03-form-controls.ps1` takes the parts out and has Excel print what is left,
`fs03-form-controls.py` reads the answers.

## Excel verdict

**Desktop Excel opens it** and exported the answers from it.

## Assertions

- `tests/Rendlio.Layout.Tests/FormControlEntriesFixtureTests.cs`, which reads both workbooks.
- `tests/Rendlio.Engine.Tests/FormControlConversionTests.cs`: every run writes the same bytes.

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.
