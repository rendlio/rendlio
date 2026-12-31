# Excel's own slicer styles and timeline styles

`built-in.xml` holds the look of the 14 styles Excel ships for slicers and the 12 it ships for timelines. A workbook only
names them, so a renderer has to know them. FS-01 §6.10; the engine embeds the file and reads it with the reader of a
workbook's own styles.

Read out of desktop Excel 16.0.20625 on 2026-12-31 by `tools/oracle-probe/fs03-slicers.ps1`, stored by
`fs03_slicer_styles.py`, never edited by hand. Each style was duplicated and the workbook saved, which makes Excel write
it down in the words of the file format.

## How to read it

It is the style part of a workbook with nothing else in it:

- `dxfs` holds the formats of the whole and of the header, and `tableStyles` says which style has which.
- `x14:dxfs` and `x14:slicerStyles` hold the buttons: selected or not, with data or without.
- `x15:dxfs` and `x15:timelineStyles` hold the texts and the blocks of the timelines.
- Each format stands there once, whoever uses it. The parts for a button under the pointer are left out: no page has one.
- Most colours are slots of the workbook's theme, some with a tint, so a style changes with the theme.
