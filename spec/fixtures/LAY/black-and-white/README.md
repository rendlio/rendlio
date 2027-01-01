# LAY/black-and-white

**Exercises:** FS-03 §5.5, what a sheet prints that asks for black and white (`pageSetup/@blackAndWhite`) or for a draft
(`@draft`), and FS-05 §7.2, its charts in black and white.

**Registered under:** `F-LAY-bw-draft` (FS-03).

## Intent

One sheet four times, and one chart sheet, each on a page of A4:

| sheet | asks for |
|---|---|
| `colour` | nothing |
| `black-and-white` | black and white |
| `draft` | a draft |
| `both` | both |
| `chart-sheet` | both; it holds one chart, and Excel heeds black and white alone |

The sheet has whatever the two options treat in a way of its own: text in white, in red, green and blue, underlined, and
coloured by a number format; a solid, a patterned and a gradient fill, a rule's and a colour scale's; data bars, an icon
and a sparkline; a thin, a thick and a double border in colour, a thin one in the system's background colour
(`indexed="65"`), and a thin red one on an edge where the other cell has a thick one in that colour; gridlines and
headings; a header of three sections, one in one look, one whose second word is bold, and one with two codes before its
text; a picture, a shape with text, one with a gradient, one with a pattern, a line, a group of a shape and a picture;
and four charts: columns without a fill beside one that states its own, columns with the style part that Excel 2013
writes, lines with markers, and negative bars that change places with their background.

`data`, a hidden sheet, holds what the charts draw: Excel reads the values again from there.

## Ground truth

`excel.json` is Excel's answer, for each page:

| key | what it is |
|---|---|
| `texts` | every text of the page and its colour, sorted |
| `places` | a rectangle in points from the top left of the page, and the mean of the colours in it |
| `lines` | the same with a line in it, and the colour of its darkest dot |

It was read, at 288 dots per inch, off the PDF that Excel 16.0.20625 exported from this very file on 1 January 2027.
`tools/oracle-probe/fs03-black-and-white.py` writes the workbook (`author`) and the answers (`answers`),
`fs03-printed-grid.ps1` drives Excel between the two, and `look` marks the places on Excel's pages.

## Excel verdict

**Desktop Excel opens it**: it exported the answers from it. The script writes the workbook part by part.

## Assertions

`tests/Rendlio.Engine.Tests/BlackAndWhiteFixtureTests.cs` converts the workbook once and asks of every page:

- each place has Excel's colour to 24 of 255, each line to 96, for a line of an eighth of a point is as dark as the dots
  it falls among; a gradient fill in colours is left out, for it is painted flat, which the report says;
- the texts and their colours are Excel's;
- in a draft nothing is drawn but text;
- the report warns of neither option, and names data bars, sparklines and drawings that Excel leaves out as skipped.

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.

## Both verbs

`rendlio sheets convert` answers **exit 1**: it draws the charts and the shapes, and names what it approximates of them.
`rendlio sheets diagnose` answers **exit 2**. It lays out no page, so it offers the charts to no renderer and says **W4021**
and their `F-CHT-*` ids `unsupported`, as it does for every chart (FS-05 OPEN-32 (l)).
`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` reads the difference off the two reports.
