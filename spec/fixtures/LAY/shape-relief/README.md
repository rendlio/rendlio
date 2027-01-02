# LAY/shape-relief

**Exercises:** FS-19 §5, lines of two and three strips; §6.1, a shape's light and its bevel, and what a body does to its
effects.

**Registered under:** `F-LAY-shape`, `F-LAY-group-shape` and `F-IMG-picture` (FS-19, FS-01).

## Provenance

`python tools/oracle-probe/fs19-wordart.py author <dir>` writes the workbook: 104 748 bytes, SHA-256
`7a6eb2bbb0db802fab0c5d19e069b1043ec7fdec9c8b1143859226ca1c28ebff`. Excel did not save it.

`excel-1.png` to `excel-4.png` are Excel's own pages of it, one to a sheet, a pixel to a point: Excel 16.0.20625 exported the
workbook on 2027-01-01, and `fs19-wordart.py pages <dir>` made the pictures out of the PDF. `excel.json`, by the same command,
says where each frame stands, in points from the first cell; the page's margin is 36 pt.

## The workbook

| sheet | frames | what they ask |
|---|---|---|
| `Strips` | the four kinds of `@cmpd` about a rectangle, an ellipse, a triangle and a line; dashed, with line ends, half transparent, of a gradient, very thin; on an arc that is mirrored and turned; at sharp, cut and pointed corners | how wide each strip is, on which side the thick one lies, and where the inner strips of a corner meet |
| `Bevels` | the twelve presets; a bevel wider than half the shape, a high one, on an ellipse, a star, a ring, a fold, a picture; on a line alone; on a gradient and a half transparent fill; three materials; a `bevelB` and a height alone | how the light falls on the slope, and from where the slope counts |
| `Lights` | the twenty-seven light rigs on a half ball; seven directions; `a:rot` beside `@dir`; a shape that is turned or mirrored | the colour and the place of each light, and what it turns with |
| `Bodies` | a soft edge and an inner shadow with a light, a body or both; a shadow, a glow and a reflection of a bevelled shape; members of mirrored and turned groups | what makes a body, which effects it takes away, and that a reflection shows no light |

## Assertions

`tests/Rendlio.Engine.Tests/LooksConversionTests.cs` converts the workbook to pictures of its pages and compares every one of the 136 frames,
with what stands around it, with Excel's page: the mean difference of the colours stays below a bound for each sheet. There is no
golden: a lit shape is a picture, and what it shows is what the test compares.

## Expectation

Everything `rendered` but two shapes that are `approximated`: `a ramp`, a gradient, with **W4202** (§4), and `with heads`, two line ends, with
**W4207** (§5.2). Exit **1**.

## Excel verdict

`opens`. Excel 16.0.20625 opened these bytes without a prompt and printed four pages.
