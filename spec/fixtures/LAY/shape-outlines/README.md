# LAY/shape-outlines

**Exercises:** FS-19 §2.1 and §2.2, the outlines of sixty-six presets and the shades of their faces; §2.3, a guide with a value
too many, and a line after a closed run; §7.1, where the text of a shape stands, with a text rectangle and without one.

**Registered under:** `F-LAY-shape` and `F-LAY-textbox` (FS-19).

## Provenance

`python tools/oracle-probe/fs19-looks.py author <dir>` writes the workbook: 209 843 bytes, SHA-256
`2a10cc52c17c26fbebf26abe3f83498357b8827097c5c36e6fc44ff44407f3f4`. Excel did not save it.

`excel-1.png` to `excel-4.png` are Excel's own pages of it, one to a sheet, a pixel to a point: Excel 16.0.20625 exported the
workbook on 2026-12-31, and `fs19-looks.py pages <dir>` made the pictures out of the PDF. `excel.json`, by the same command,
says where each frame stands, in points from the first cell; the page's margin is 36 pt.

## The workbook

| sheet | frames | what they ask |
|---|---|---|
| `Default` | cans, cubes, gears, scrolls, ribbons, line callouts, action buttons and the rest, `upArrow` among them, each with its name as its text at the top | the outline and the text rectangle where the file states no adjust |
| `Adjusted down` | the same, every adjust at 0.6 of its default, in taller frames, the text at the bottom | the guides behind both |
| `Adjusted up` | the same at 1.4, in lower frames, the text in the middle | the limits the guides set |
| `Markup` | freeforms whose guides have a value too many behind `+-`; texts in `line`, in `chartPlus` and in a freeform that state no text rectangle, at the top, in the middle, at the bottom, at the right and without a wrap | the value counts for nothing; the text stands about the top left corner |

## Assertions

`tests/Rendlio.Engine.Tests/LooksConversionTests.cs` converts the workbook to pictures of its pages and compares every one of the
216 frames, with what stands around it, with Excel's page: the mean difference of the colours stays below 1.5 of 255. An
outline that is missing costs 10 and more, a text at the wrong place about 4. There is no golden.

## Expectation

Every frame `rendered`. Exit **0**.

## Excel verdict

`opens`. Excel 16.0.20625 opened these bytes without a prompt and printed four pages. It opens no workbook with a guide that has
a value too many behind `val` or `max`, or one too few, which is why the sheet `Markup` holds none.
