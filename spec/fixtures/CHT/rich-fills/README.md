# CHT/rich-fills

**Exercises:** FS-05 §7.1: the gradients, the patterns and the pictures that fill the elements of a chart have
every colour where Excel has it.

**Registered under:** `F-CHT-series-colors` (FS-05).

## Intent

`input.xlsx` holds the rules on four sheets, `excel.pdf` is Excel's own print of them, and `colours.tsv` names 352
places of the four pages with the colour that Excel printed there. The gradients are red, gold and blue, or red and
blue; the picture is two by two fields of red, green, blue and yellow.

| page | what stands on it |
|---|---|
| 1, first chart | eleven bars with a gradient: down, at 45°, and at 45° scaled with the bar; as rectangles from the middle, as circles, and as rectangles from another point; over a tile longer than the bar; from a corner with a tile that says nothing; two stops at one place; two that are partly clear |
| 1, second and third | six patterns, one of them half clear; the picture stretched, piled up in its own shape and to a scale, cut, set in, half clear, and laid as tiles from a corner and from the middle |
| 1, below | bars over and under nought whose series states `c:invertIfNegative`; bars on their side; the slices of a pie; an area over a plot with a picture and a chart with a gradient |
| 2 | two gradients, two patterns and two tiled pictures at 50 %, on a sheet whose margins are no whole number of tiles |
| 3 | bars under nought: what a `c:dPt` says of being turned against its series, what outline a turned bar keeps, and one without a fill; the picture cut and stretched, piled up and in tiles |
| 3, fourth chart | gradients of three stops, the last in the first one's colour: down with the middle at 68 %, as rectangles and as circles with the middle at 30 %, and with the middle at 0 %; and one whose last colour is one level off |
| 3, last two | the picture as tiles at 30, 36 and 15 % of its size and piled up in bars of 9 pt, after larger ones on the pages before: at 30 % and in the piles it is drawn larger than stated |
| 4, above | the picture piled up to a scale in a chart of 100 %, 25 and 20 per cent long, in columns and in bars on their side |
| 4, below | piled up in its own shape and to a scale, over and under nought, on a value axis that runs from the other end |

## Expected outcome

Exit 1. The two bars that are partly clear are `F-CHT-series-colors` `approximated` with **W4015** each; the other
entries are the font's stand-in.

## Excel verdict

**Desktop Excel opens it**: 16.0.20625 exported `excel.pdf` from it on 1 January 2027.

## Provenance

`python tools/oracle-probe/fs01-gradients.py author <dir>` writes the workbook byte for byte as `rich-fills.xlsx`,
`export <dir>` has Excel print it, and `read <dir>` reads the places off Excel's pages: 0.96 by 0.96 pt at 600 dots
to the inch, and 0.24 by 0.24 pt for the middle of a pattern's dot. No Excel saved it, so it carries no name and no
folder.

## Assertions

`tests/Rendlio.Engine.Tests/FillColoursConversionTests.cs` converts it to pictures and compares every place:
none differs by more than 20 of 255 in a channel, and they differ by no more than 6 on average. The rules one by
one are `tests/Rendlio.Charts.Tests/ChartRendererTests.Fills.cs` and `ChartFillReaderTests.cs`.

**No golden `expected.ir.json`:** the answers are Excel's.
