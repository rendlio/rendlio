# Warning codes

<!-- Written by PublicWarningCodesTests from the code; do not edit. -->

These are the 185 codes that the engine has for `warnings[]` of a compatibility report. A few of them
are no longer raised, or not yet. `convert` and `diagnose` raise the same ones over the same workbook.

Words in braces are filled in when the message is written: with a place in the workbook, a part, a font,
a format or a limit, never with what stands in a cell.

A code of severity `info` leaves the exit code as it is; `warn` and `error` make it at least 1.

## W1xxx: reading the file

The container, its parts, the cells and the sheets.

| Code | Severity | Message |
|---|---|---|
| W1001 | error | `Input is not a ZIP archive (missing PK signature).` |
| W1002 | error | `Input is an OLE compound file: {detail}.` |
| W1003 | error | `Required part missing or unreadable: {part}.` |
| W1004 | error | `Malformed XML in required part {part}: {detail}.` |
| W1005 | warn | `Optional part {part} cannot be read; part skipped.` |
| W1006 | error | `Binary .xlsb workbook: {part}; not supported — save as .xlsx and retry.` |
| W1008 | error | `Strict Open XML workbook; not supported — save as Excel Workbook (.xlsx) and retry.` |
| W1009 | warn | `Unknown part ignored: {part}.` |
| W1010 | info | `VBA project present; macros are never executed.` |
| W1011 | info | `External links present; not refreshed; cached values rendered.` |
| W1012 | warn | `{kind} present; ignored.` |
| W1013 | info | `Comments/notes present; not printed.` |
| W1015 | warn | `{count} data-validation rules skipped.` |
| W1016 | warn | `Cell reference {ref} outside sheet limits; cell skipped.` |
| W1017 | warn | `Shared-string index out of range; blank used.` |
| W1018 | warn | `Unknown error literal rendered as text.` |
| W1019 | warn | `Unparseable numeric value rendered as text.` |
| W1020 | warn | `Overlapping merged range {ref} dropped.` |
| W1021 | warn | `Embedded object '{name}' not rendered.` |
| W1022 | warn | `ISO date outside date-system range; rendered as text.` |
| W1023 | warn | `Defined name '{name}' is not a literal reference union; ignored for print.` |
| W1024 | info or warn | `Sheet '{name}' ({kind}) not rendered.` |
| W1025 | info or warn | `Phonetic guide text present{, displayed but not rendered}.` |
| W1026 | warn | `Table formatting on '{name}' not applied.` |
| W1027 | info | `Workbook/sheet protection present; no rendering effect.` |
| W1029 | info | `AlternateContent element skipped (no understood Choice, no Fallback).` |
| W1030 | warn | `Out-of-order rows/cells in sheet '{name}'; order normalised.` |

## W20xx: styles

Colours, fills and style records.

| Code | Severity | Message |
|---|---|---|
| W2001 | warn | `Unknown numFmtId {id}; General used.` |
| W2002 | warn | `Invalid colour on {element}; default substituted.` |
| W2003 | info | `Pattern fill '{patternType}' approximated as coverage blend.` |
| W2004 | info | `Too many gradient fills on a page of sheet '{sheet}'; some are drawn in visible steps.` |
| W2005 | warn | `Indexed colour {i} out of palette; default used.` |
| W2006 | warn | `dxf index {i} out of range; differential format ignored.` |
| W2007 | info | `xfId {i} out of range; named-style membership unresolved (no effect on formatting).` |
| W2009 | info | `Legacy run properties (outline/shadow/condense/extend) ignored.` |
| W2010 | warn | `Unknown enum value '{v}' on {attr}; default used.` |
| W2011 | warn | `A cell format states {attribute} {i}, which names no record; the default was used.` |

## W21xx: number formats

Format codes, dates and locales.

| Code | Severity | Message |
|---|---|---|
| W2101 | warn | `Invalid number format code '{code}': {reason}; General used` |
| W2102 | warn | `Format modifier '{token}' not supported; token ignored` |
| W2103 | warn | `Number format {id} approximated with '{code}'` |
| W2104 | info | `Unknown locale id {locale}; engine culture '{culture}' used` |
| W2105 | warn | `No condition of the number format '{code}' takes the value of the cell; the cell shows #` |
| W2106 | warn | `Negative date or time, which the workbook's date system does not have; the cell shows #` |
| W2107 | info | `Fractional-second precision clamped to 3 digits` |
| W2108 | info | `Additional '*' fill tokens ignored (one per section)` |
| W2109 | warn | `Format code longer than 255 UTF-16 units rejected; General used` |
| W2110 | info | `System format [$-{F800\|F400}] expanded to fixed pattern` |
| W2111 | warn | `The value of the cell has no date in the calendar of its number format; the cell shows #` |
| W2112 | info | `Built-in numFmtId {id} has no single code; pinned to '{code}'` |
| W2113 | info | `Built-in numFmtId {id} composed from regional profile '{name}' as '{code}'` |

## W25xx: conditional formatting

The rules, and what of them was not evaluated.

| Code | Severity | Message |
|---|---|---|
| W2501 | warn | `CF rule operand '{operand}' is not a literal or a single-cell reference on the rule's own sheet; rule not applied` |
| W2502 | warn | `CF expression not evaluated ({reason}); rule not applied` |
| W2503 | info | `timePeriod rule evaluated against reference date {date}; result is date-dependent` |
| W2504 | error | `CF rule references missing dxfId {id}; formatting skipped` |
| W2505 | warn | `Malformed cfvo ({detail}); rule not applied` |
| W2506 | info | `Data bar gradient drawn in up to 64 strips of one colour each` |
| W2507 | warn | `Custom icon entry names no icon; the one of the set {name} used in its place` |
| W2508 | info | `Unknown icon set '{name}'; drawn as 3TrafficLights1, as in Excel` |
| W2509 | info | `Whole-column CF range evaluated over rendered cells only` |
| W2510 | info | `dxf facet '{facet}' of a conditional format not drawn` |
| W2511 | info | `dxf gradient fill drawn in the colour of its first stop` |
| W2512 | error | `CF limit exceeded ({what}); remaining rules skipped` |
| W2513 | warn | `Pivot-table CF not supported; rule skipped` |
| W2514 | warn | `x14 CF twin '{id}' matches no single classic rule ({detail}); classic attributes used` |

## W3xxx: layout and print

Pages, breaks, scaling, headers and footers.

| Code | Severity | Message |
|---|---|---|
| W3001 | warn | `Unknown paperSize {code}; Letter substituted` |
| W3002 | info | `scale {value} outside 10–400; clamped to {clamped}` |
| W3003 | info | `Column {col} ({pt} pt) does not fit on its page; the part past the edge is not printed (matches Excel)` |
| W3004 | info | `Row {row} ({pt} pt) does not fit on its page; the part past the edge is not printed (matches Excel)` |
| W3005 | info | `Manual page breaks ignored (fit-to-page active)` |
| W3006 | warn | `The print area is no plain range of this sheet and was not used; used range substituted` |
| W3008 | warn | `Header/footer picture (&G) not rendered: {reason}` |
| W3009 | info | `alignWithMargins=false treated as true` |
| W3010 | warn | `Alignment '{align}' is not drawn yet; '{fallback}' is used` |
| W3011 | info | `Shrink-to-fit floor reached in {ref}; text clipped` |
| W3012 | warn | `The print titles are no range of whole rows and columns of this sheet; ignored` |
| W3013 | info | `Merged range {ref} crosses a page break; drawn clipped per page` |
| W3014 | warn | `Fit-to-page target {fw}x{fh} unreachable at 10%; emitting {nx}x{ny} pages` |
| W3015 | info | `Sheet background image not printed (matches Excel)` |
| W3016 | warn | `cellComments='{value}': not every note is printed as in Excel` |
| W3017 | info | `Rotated text emitted as outlines; not text-extractable; runs: {count}` |
| W3018 | info | `The print option {option} is not supported yet and is ignored` |
| W3019 | warn | `Unparseable header/footer sequence '{seq}' rendered literally` |
| W3020 | warn | `The &Z field (the folder of the workbook) prints nothing` |
| W3021 | info | `Sheet '{name}' has no printable content; skipped` |
| W3023 | info | `Picture '{name}': {constructs} not applied; the rest of the picture is drawn` |

## W40xx: charts

Kinds of charts and parts of them.

| Code | Severity | Message |
|---|---|---|
| W4001 | warn | `Series {n} has no cached values; rendered as no-data` |
| W4002 | warn | `Chart type {element} not supported; plot omitted` |
| W4003 | warn | `Grouping '{grouping}' not supported; series not rendered` |
| W4004 | info | `Smoothed line rendered as straight segments` |
| W4005 | info | `Manual plot-area layout ignored; automatic layout used` |
| W4006 | warn | `Pie chart has {n} extra series; only the first rendered` |
| W4007 | info | `Pie slice explosion ignored` |
| W4008 | warn | `Pie value at idx {i} zero or non-numeric; slice skipped` |
| W4009 | info | `Non-numeric or multi-level category/X data coerced to ordinal indices` |
| W4010 | info | `Rotated chart text rendered as upright glyph stack / horizontal` |
| W4011 | info | `Minor gridlines/ticks not rendered` |
| W4012 | info | `Legend entries clipped after {n}` |
| W4013 | info | `Data labels approximated` |
| W4014 | warn | `Unknown marker symbol '{name}'; circle used` |
| W4015 | info | `Gradient/pattern/picture fill simplified` |
| W4016 | warn | `Logarithmic axis unsupported; linear scale used` |
| W4017 | info | `Date axis treated as category axis` |
| W4018 | info | `Chart style part ignored; built-in defaults used` |
| W4019 | warn | `Series bound to secondary axis not rendered` |
| W4020 | error | `Chart XML malformed ({detail}); chart skipped` |
| W4021 | warn | `Chart '{name}' ({types}) not rendered.` |
| W4022 | info | `Turned chart text drawn as outlines; it cannot be selected or searched` |

## W41xx: pictures

Picture files in the workbook.

| Code | Severity | Message |
|---|---|---|
| W4101 | info | `Image '{name}' transcoded ({codec} → png).` |
| W4102 | warn | `Vector metafile '{name}' ({codec}) not rendered.` |
| W4103 | warn | `Image '{name}' ({codec}) not rendered.` |
| W4104 | warn | `SVG picture '{name}' not rendered.` |
| W4105 | info | `SVG picture '{name}': construct '{construct}' not carried as written; {rule}.` |
| W4106 | warn | `An anchored picture references an image part the package does not hold; not rendered.` |

## W42xx: shapes and text boxes

Outlines, fills, lines and text in shapes.

| Code | Severity | Message |
|---|---|---|
| W4201 | warn | `Shape preset '{preset}' not implemented; outline not drawn` |
| W4202 | info | `Gradient fill banded into strips; strips: {count}` |
| W4203 | info | `Pattern '{pattern}' is none of the format; its foreground colour is painted flat` |
| W4204 | warn | `Picture fill not rendered; shape drawn without it` |
| W4205 | info | `Shape effects or 3-D not rendered in full` |
| W4206 | info | `Dash preset '{preset}' is not a known one; line drawn continuous` |
| W4207 | info | `Arrowhead '{type}' approximated: {detail}` |
| W4208 | info | `Text of shapes emitted as outlines; not text-extractable; runs: {count}` |
| W4209 | info | `Text in '{objectId}' approximated: {detail}` |
| W4210 | warn | `Custom geometry in '{objectId}' could not be evaluated: {detail}` |
| W4211 | warn | `Drawing frame '{objectId}' skipped: {detail}` |
| W4212 | info | `Drawing frames cut by a page break; drawn clipped per page; frames: {count}` |
| W4213 | info | `Drawing frame '{objectId}' repeated with its title band; drawn once per page it reaches` |
| W4214 | info | `Drawing frame '{objectId}' past the print area drawn clipped to the page's content block` |
| W4215 | info | `Line of '{objectId}' approximated: {detail}` |
| W4216 | info | `Transform of '{objectId}' approximated: {detail}` |

## W5xxx: fonts and text

Replaced fonts, missing characters and scripts.

| Code | Severity | Message |
|---|---|---|
| W5001 | warn | `Font '{requested}' has no metric-compatible substitute; used '{used}'. Glyph shapes differ from Excel and line breaks may drift; column widths follow Excel's own metrics for '{requested}' where they have been measured.` |
| W5002 | info | `Font '{requested}' substituted by metric-compatible '{used}'.` |
| W5003 | warn | `Font '{requested}' not available; fell back to '{used}'.` |
| W5004 | warn | `{count} character(s) in {location} have no glyph in any available font; rendered as placeholder.` |
| W5005 | warn | `Right-to-left text detected in {location}; it is drawn from left to right, because its right order is not supported yet.` |
| W5006 | warn | `CJK text detected in {location} with no covering font; supply one via --fonts-dir (e.g. Noto Sans CJK), or allow the fonts of this computer with --use-system-fonts.` |
| W5007 | warn | `Font file '{file}' in fonts directory could not be read; ignored.` |
| W5008 | warn | `Font '{family}' forbids embedding (fsType); not used.` |
| W5009 | info | `Style {bold/italic} of '{family}' not available; used '{style}'.` |
| W5010 | warn | `Some characters are not in the font used for '{requested}'; they are drawn with '{used}'.` |

## W6xxx: formulas

The results the workbook was saved with, new ones, and why there are none.

| Code | Severity | Message |
|---|---|---|
| W6001 | warn | `Sheet '{sheet}': {n} formula cell(s) have no cached result and were rendered empty` |
| W6002 | info | `Workbook requests full recalculation on load or has an inconsistent calc chain; cached values may be stale` |
| W6100 | info or warn | `Formulas not calculated: {what}, in {n} formula(s)` |
| W6101 | info or warn | `Formulas not calculated: {n} of them read another workbook` |
| W6102 | info or warn | `Formulas not calculated: one of them reads its own result` |
| W6103 | info or warn | `Formulas not calculated: {what}` |
| W6104 | info or warn | `Formulas not calculated: {what} is not in the workbook or cannot be read, in {n} formula(s)` |
| W6105 | info or warn | `Formulas not calculated: {n} of them could not be read` |
| W6106 | info | `{n} formula cell(s) calculated, with {m} function(s)` |
| W6107 | info or warn | `Formulas not calculated: {detail}` |
| W6109 | info or warn | `Formulas not calculated: {n} of them pass the limits of the file format (8192 characters, 64 levels, 255 arguments)` |

## W7xxx: PDF and PNG output

What the output format changed.

| Code | Severity | Message |
|---|---|---|
| W7001 | warn | `Output PDF is {sizeMB} MB (budget 50 MB); consider --dpi/image-heavy input review.` |
| W7002 | info | `{count} missing glyph(s) drawn as placeholder boxes to satisfy PDF/A-2b (.notdef forbidden).` |
| W7003 | info | `Image '{id}' transcoded ({from} → {to}).` |
| W7005 | warn | `Image '{id}' not drawn: {reason}.` |
| W7006 | warn | `Image '{id}' not drawn: {reason}.` |

## W8xxx: limits and security

A limit that was hit, or a container that was refused.

| Code | Severity | Message |
|---|---|---|
| W8001 | error | `Input file is {size} bytes; limit is {max} (RENDLIO_MAX_FILE_SIZE)` |
| W8002 | error | `Archive has {n} entries; limit is {max} (RENDLIO_MAX_ZIP_ENTRIES)` |
| W8003 | error | `Total uncompressed size exceeds {max} bytes (RENDLIO_MAX_UNCOMPRESSED_TOTAL)` |
| W8004 | error | `Entry '{part}' exceeds compression ratio {max}:1 (RENDLIO_MAX_COMPRESSION_RATIO)` |
| W8005 | error | `Invalid OPC part name '{name}' (traversal or malformed)` |
| W8006 | error | `Duplicate OPC part name '{name}'` |
| W8007 | error | `ZIP local header does not match central directory for '{part}'` |
| W8008 | error | `Unsupported ZIP feature: {feature} (encryption, multi-disk, or compression method)` |
| W8009 | error | `XML DOCTYPE/DTD content is prohibited (part '{part}')` |
| W8010 | error | `XML depth exceeds {max} in part '{part}' (RENDLIO_MAX_XML_DEPTH)` |
| W8013 | error | `Entry '{part}' exceeds the per-entry uncompressed cap {max} (RENDLIO_MAX_ENTRY_UNCOMPRESSED)` |
| W8014 | error | `Entry '{part}' does not hold a decodable deflate stream (damaged or truncated container)` |
| W8015 | warn | `Damaged part '{part}': {detail}.` |
| W8016 | warn | `Not checked for damage: {n} of the parts that nothing is printed from; together they exceed {max} bytes (RENDLIO_MAX_UNCOMPRESSED_TOTAL)` |
| W8101 | error | `Shared string count exceeds {max} (RENDLIO_MAX_SHARED_STRINGS)` |
| W8102 | error | `String longer than {max} characters in part '{part}' (RENDLIO_MAX_STRING_LENGTH)` |
| W8103 | error | `Style record count exceeds {max} (RENDLIO_MAX_STYLES)` |
| W8104 | error | `Merged range count exceeds {max} (RENDLIO_MAX_MERGED_RANGES)` |
| W8105 | error | `Sheet '{sheet}' has more than {max} images (RENDLIO_MAX_IMAGES_PER_SHEET)` |
| W8106 | warn | `Image '{objectId}' on sheet '{sheet}' is {w}x{h} px, over the {max}-pixel decode cap; skipped` |
| W8107 | error | `Workbook has {n} sheets; limit is {max} (RENDLIO_MAX_SHEETS)` |
| W8108 | error | `Cells {where} total {n}; limit is {max} (RENDLIO_MAX_CELLS)` |
| W8109 | error | `Conversion exceeded the {t}-second timeout` |
| W8110 | error | `Memory use exceeded the {max}-byte cap` |
| W8111 | info | `Conversion cancelled by host request` |
| W8112 | error | `Option '{option}' is disabled in sandbox mode` |
| W8113 | error | `Pagination reached {n} pages; limit is {max} (RENDLIO_MAX_PAGES)` |
| W8114 | error | `Print-area grids total {n} rows and columns; limit is {max} (RENDLIO_MAX_GRID_ENTRIES)` |
| W8115 | error | `Edited pictures and painted effects total {n} pixels; limit is {max} (RENDLIO_MAX_EDITED_PIXELS)` |
| W8116 | error | `The content of page {n} of the PDF exceeds {max} bytes (RENDLIO_MAX_PAGE_CONTENT)` |
