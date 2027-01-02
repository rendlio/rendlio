# LAY/wordart

**Exercises:** FS-19 §7.7, the letters of WordArt: bent by a text warp, along a path, and with a fill, an outline and effects of
their own; §6, what the shadow and the reflection of a shape show of its text.

**Registered under:** `F-LAY-shape` and `F-LAY-textbox` (FS-19).

## Provenance

`python tools/oracle-probe/fs19-wordart.py author <dir>` writes the workbook: 193 570 bytes, SHA-256
`4c1b703d8add6525292153f3b9b204e260e575203d3201e9a8a2715c1b5cdc08`. Excel did not save it.

`excel-1.png` to `excel-7.png` are Excel's own pages of it, one to a sheet, a pixel to a point: Excel 16.0.20625 exported the
workbook on 2027-01-01, and `fs19-wordart.py pages <dir>` made the pictures out of the PDF. `excel.json`, by the same command,
says where each frame stands, in points from the first cell; the page's margin is 36 pt.

## The workbook

| sheet | frames | what they ask |
|---|---|---|
| `Warps` | one word under each of the forty warps of the standard | the form of each warp at its default adjusts |
| `Blocks` | adjusted warps; several lines under one pair of curves and under two and three; lines that wrap, that are empty, that hold blanks; an underlined word; vertical, mirrored, turned and upright text | which box is laid on the curves, and which lines go to which pair |
| `Paths` | the four warps along a path: aligned to each side, with two and three lines, longer than the path, with margins, an indent, a bullet, adjusted, mirrored, turned | where each letter stands on its path, and how a long text is shrunk |
| `Letters` | level letters with an outline, gradients, a pattern, `a:grpFill`, each effect, several at once, two looks in one line | what of a run is drawn, and how large its effects are |
| `Bent letters` | the same letters under `textSlantUp` | the same, where the effects have the size that is stated |
| `Sizes` | four effects at five sizes of letters | how the effects of level letters grow with them |
| `Thrown` | shapes with a shadow, a glow or a reflection and a text inside, or beyond, their face | which effects of a shape show its text, and how far a reflection fades |

## Assertions

`tests/Rendlio.Engine.Tests/LooksConversionTests.cs` converts the workbook to pictures of its pages and compares every one of the 192 frames,
with what stands around it, with Excel's page: the mean difference of the colours stays below a bound for each sheet. There is no
golden: an effect is a picture of its own, and what it shows is what the test compares.

The letters are Arial, for which ours are those of its stand-in Liberation Sans: as wide, a little otherwise in form, and underlined a
fourteenth of their size higher. On some curves Excel stops a fiftieth short of the end (FS-19 §7.7). The frames in which either shows most have a bound of their own.

## Expectation

Everything `rendered` but the ten shapes whose letters have a gradient fill, which are `approximated` with **W4202** (§4). Exit **1**.

## Excel verdict

`opens`. Excel 16.0.20625 opened these bytes without a prompt and printed seven pages.
