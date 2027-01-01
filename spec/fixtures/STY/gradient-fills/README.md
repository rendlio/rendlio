# STY/gradient-fills

**Exercises:** FS-01 §6.5: a cell's gradient has every colour where Excel has it, and a pattern the dots
and the share of its two colours that Excel prints.

**Registered under:** `F-STY-fills-gradient` (FS-01).

## Intent

`input.xlsx` holds each measured rule once, `excel.pdf` is Excel's own print of it, and `colours.tsv` names
121 places of its four pages with the colour that Excel printed there. The stops are red, gold and blue, or red
and blue.

| page | what stands on it |
|---|---|
| 1 | six angles, 45° in a cell twice as wide as high among them; stops from 0.2 to 0.8, a hard edge, one stop, no stop; a `path` without insets, from the centre, from a corner, from a rectangle, with crossed insets; four patterns |
| 2, 3 | a gradient over nine merged cells, over a range with a hidden column in it, and over one that a page break divides; one that a row's style gives to its cells; one that a rule sets, over a cell of another colour and over a merged range; a rule's colour over a pattern |
| 4 | an angle, a `path` and two patterns at 50 % |

## Expected outcome

Exit 0. The report has no entry but for what is drawn, and the font's stand-in.

## Excel verdict

**Desktop Excel opens it**: 16.0.20625 exported `excel.pdf` from it on 31 December 2026.

## Provenance

`python tools/oracle-probe/fs01-gradients.py author <dir>` writes the workbook byte for byte, `export <dir>` has
Excel print it, and `read <dir>` reads the places off Excel's pages: 0.96 by 0.96 pt at 600 dots to the inch,
the mean of a pattern's dots and the middle one of a gradient's colours. No Excel saved it, so it carries no
name and no folder.

## Assertions

`tests/Rendlio.Engine.Tests/FillColoursConversionTests.cs` converts it to pictures and compares every place:
none differs by more than 20 of 255 in a channel, and they differ by no more than 6 on average (Excel's bands
and ours do not end at the same dots). The rules one by one are `tests/Rendlio.Layout.Tests/CellGradientsTests.cs`,
`GradientBandsTests.cs` and `CellFillLayerTests.cs`.

**No golden `expected.ir.json`:** the answers are Excel's.
