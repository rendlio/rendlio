# LAY/slicer-flagged

**Exercises:** FS-03 §14's `F-LAY-slicer` — an `mc:AlternateContent` whose `mc:Choice` holds a slicer and
whose `mc:Fallback` holds the text box Excel writes for programs that know none.

**Registered under:** `F-LAY-slicer` (FS-03 §14).

## Intent

Excel draws the slicer and never the text box. A reader that does not know the choice takes the fallback, as
FS-01 §2.3 says, and would print "This shape represents a slicer …" across the page, a sentence that is on no
page of Excel's. So the choice's `a:graphicData/@uri` decides here: nothing is drawn in the slicer's place,
and the report names it.

## Provenance

`python tools/oracle-probe/fs19-shapes.py spec <dir>` writes it, packed **stored**: 12 228 bytes, SHA-256
`389beef2c8f9ab0df6ec3ac9e3478df387d1d68da511e41debe9ee3480ebb072`. Its parts have the form in which Excel
16.0.20625 wrote a slicer over a table of the same shape, but for the fill and the line of the text box, which
are left out, and the words in it, which are ours.

## The workbook

One sheet, `Sales`: a table of two columns and four rows at `A1:B5`, and a slicer `Region` over its first
column, anchored at `E2`, with the slicer, the slicer cache and the table parts behind it.

## What is drawn

The cells. The report has `F-LAY-slicer`, `unsupported`, at `Sales!E2`, object `Region`, and no
`F-LAY-shape` or `F-LAY-textbox`. The fallback's text is on no page.

## Excel verdict

`opens`. Excel 16.0.20625 opened these bytes without a prompt and printed one page: the table, and the
slicer with its heading and its four buttons in alphabetical order.
