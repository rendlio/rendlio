# LAY/smartart

**Exercises:** FS-19 §9.4, a SmartArt diagram is drawn from the finished drawing the file brings, and §2.3
rule 3, a freeform without a grid of its own counts in EMU.

**Registered under:** `F-LAY-smartart` (FS-03).

## Provenance

`python tools/oracle-probe/fs19-diagrams.py author <dir>` writes the workbook with the data, the layout, the
colours and the style of five diagrams, all four written by that script, so that no layout of Excel's is in it.
`save <dir>` has Excel open it, put a picture into one shape, lay the five out, save and print them. Then the
names and the folder that Excel writes into a workbook are taken out and the dates made fixed: 38 262 bytes,
SHA-256 `4543d731db21256080fc3bb83e71ced6e8062da06d518ed6b5d3c59ca28bc38d`.

## The workbook

Five sheets, A4 upright, margins 36 pt, one frame each, whose corner is an absolute anchor at 24, 36 pt. The
texts are Arial.

| sheet | the diagram | what it is for |
|---|---|---|
| `Row` | three rounded boxes, an arrow between each two | the background of the diagram under its shapes, and the outline of the whole over them |
| `Tree` | a head and three hands | the lines between them are freeforms whose points are EMU |
| `Turned` | three tags, each a quarter turn round | the texts stay upright: `dsp:txXfrm` turns them back |
| `Group` | two boxes and an arrow, in a group beside a green box | the group is narrower than its child space, and the diagram is laid out for what is left |
| `Pictures` | two ellipses | one is filled with a picture, a part that the finished drawing's own relationships name |

## What Excel prints

Read off Excel's own PDF (2026-12-31, 16.0.20625), in points on the page: left, top, width, height.

| sheet | |
|---|---|
| `Row` | background 60, 72, 360, 120. Boxes 94.57 wide and as high as the frame at 60.32, 192.71 and 325.11; arrows 154.89, 78, 37.82, 108 and 287.29. Last the outline, 3 pt, round the frame |
| `Tree` | head 187.09, 103.22, 105.82, 52.91; hands of the same size at 60.10, 187.09 and 314.07, 187.87. Lines from 113.02, 156.13 over 126.98 × 31.74, from 240 straight down, and to 366.98 |
| `Turned` | 99.90 wide and 140 high at 60.15, 160.05 and 259.95; the first letters at 99.84, 195.82 and 290.69, all level |
| `Group` | boxes 79.97 × 115.20 at 60.04 and 171.99, 74.40; the arrow 140.01, 103.20, 31.98, 57.60; the green box 264, 102, 36, 60 |
| `Pictures` | ellipses 149.94 × 120 at 60.07 and 240, 72; the first holds the picture |

Ours are the same numbers, to 0.15 pt for a side and 0.25 pt for the first letter of a line.

**Made larger.** The same frames, 4 % larger on `Row` and 5 % wider and 3 % higher on `Tree`, were printed
too: Excel lays both diagrams out anew, and our scaled drawings stand where its shapes do.

## Assertions

`tests/Rendlio.Engine.Tests/SmartArtConversionTests.cs` holds the numbers above, the order in which the
background, the shapes and the outline are painted, the larger frames, a drawing that is missing, empty or
broken, a hidden diagram, one in a mirrored group, and what the report says of each. There is no golden: the
shapes' own ink is FS-19 §2 to §7's and has its goldens.

## Expectation

`F-LAY-smartart` `approximated`, five times: Excel lays a diagram out anew for the size it prints at, and this
release scales the one in the file. Exit **1** in both verbs.

## Excel verdict

`opens`. Excel 16.0.20625 opened these bytes without a prompt and printed five pages.
