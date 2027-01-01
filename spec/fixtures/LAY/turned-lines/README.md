# LAY/turned-lines

**Exercises:** FS-03 §8.6, and §8.2, §8.3, §9.2 and §9.3 with it: where the lines of a turned and the columns of a
stacked text stand, and how a cell leans with a text at a slant.

**Registered under:** `F-LAY-rotation`, `F-LAY-stacked`, `F-LAY-wrap` and `F-LAY-borders`.

## Intent

A long heading at an angle takes several lines in Excel: the height of the row divides it and not the width of the
column, and the lines stand side by side. The borders and the fill of its cell go along with it. Each sheet is one page
of A4 whose first row and first column are grey, so that every place can be read from the corner of the first cell.

| sheet | what it holds |
|---|---|
| `Wrapped` | six words that wrap, at 90, 60, 30, -30, -60 and -90 degrees, under eight alignments: none, `left` and `top`, centred both ways, `right`, and `justify` and `distributed` across and down |
| `Stacked` | stacked text under the same eight: two words, a line feed with and without `wrapText`, and three words, which need more columns than one |
| `Leaning` | rows of headings side by side with borders and fills: at one angle under three alignments and in two lines, at -45 and -60 degrees, leaning apart and against each other, one that only the cell beside it makes lean and one that nothing makes lean; and a long and a short text at 15 degrees over cells with upright borders |
| `Heads` | at 90 and at -90 degrees, each under `justify` and `distributed` down the cell, `distributed` across it with an indent, and `fill` with `distributed`: one word, two lines by a line feed, words with two blanks between them and one at the end, and numbers whose format writes blanks or leaves room for signs |
| `Columns` | stacked text. First with blanks: under `justify` and `distributed` down the cell, with an indent, and under `fill`, one column and several, and two numbers with blanks in their format. Then two texts with Japanese and Chinese letters, in two columns each, under six alignments |

Every word begins with the only `l` it has, so the places of that letter are the places of the words.

## Ground truth

`excel.json` holds, in points from the corner of the first cell, where Excel prints each word (of stacked text each
letter), from where to where each border of `Leaning` goes, and which colour begins where on three level lines through
its rows. It was read off the PDF that Excel 16.0.20625 exported from this very file through "Microsoft Print to
PDF" on 1 January 2027. `tools/oracle-probe/fs03-turned-text.py` writes the workbook (`author <dir>`) and the answers
(`answers <dir>`), `fs03-printed-grid.ps1` drives Excel between the two.

## Excel verdict

**Desktop Excel opens it**: it exported the answers from it. It is written by the script part by part and holds
no document properties.

## Assertions

`tests/Rendlio.Layout.Tests/TurnedTextFixtureTests.cs`: every word stands within 1.1 points of its place in Excel's print,
and no word is there that Excel does not print; so do both ends of every border and every change of colour in the fills.
On `Leaning` the words have 2.5 points, for the end of the long text at 15 degrees: Excel sets the letters of turned text
closer than here, by up to 2 % (FS-03 §8.6). The report calls nothing of all this approximated. It names two other things:
the Chinese and Japanese letters of `Columns` are in no font of the package, so their signs are missing here while their
places are Excel's (`F-TXT-cjk` and `F-TXT-shaping`).

**No golden `expected.ir.json`:** the answers are Excel's.
