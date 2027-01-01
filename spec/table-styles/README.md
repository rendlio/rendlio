# Excel's own table styles

`built-in.json` holds the look of the 60 styles Excel ships for tables and the 84 it ships for pivot tables. A
workbook only names them, so a renderer has to know them. FS-01 §6.9; `Rendlio.Ooxml` carries the file and reads it for
the first workbook that has a table or a pivot table with a style. What each part of a pivot table's style covers: §6.12.

Read out of desktop Excel 16.0.20625 on 2026-12-29 by `tools/oracle-probe/fs01-table-styles.ps1`, stored by
`fs01_table_styles.py`, never edited by hand. Excel was asked twice: each style was duplicated and the workbook
saved, which makes Excel write it down in the words of the file format, and each part of the original was read
through the object model. The two agree on all 1,399 parts.

## How to read it

```jsonc
"TableStyleMedium9": {
  "headerRow": {                                   // the parts are ST_TableStyleType, in the format's order
    "bold": true,                                  // only ever true
    "text": {"theme": 0},                          // the colour of the letters
    "fill": {"theme": 4},                          // a solid fill
    "lines": {"bottom": {"style": "thick", "theme": 0}}
  }, …
```

- `theme` is the `@theme` of a `color` element and `tint` its `@tint` (FS-01 §6.7.2): 0 is the background, 1 the
  text, 4 to 9 are the six accents. No style has a colour of its own.
- `lines` has `left`, `right`, `top`, `bottom`, and `vertical` and `horizontal` for the lines between the cells of
  the part. `style` is `thin`, `medium`, `thick`, `double` or `none`; `none` is a side that the style states without
  a line, which is not the same as a side it leaves out.
- What is left out is left as it is. Every stripe is one row or one column wide.
- `defaultTable` and `defaultPivotTable` are what Excel gives to a new table.
