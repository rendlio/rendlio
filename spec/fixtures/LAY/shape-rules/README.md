# LAY/shape-rules

**Exercises:** the rules of FS-19 that were read out of Excel's own PDF — §4's colours and gradients, §5's
lines, §7's text, §9.1's child space without a height and §10.1's frames without a width or a height — with
one shape for each.

**Registered under:** `F-LAY-shape`, `F-LAY-connector`, `F-LAY-textbox` and `F-LAY-group-shape` (FS-19).

## Provenance

`python tools/oracle-probe/fs19-shapes.py spec <dir>` writes it, packed **stored**: 53 612 bytes, SHA-256
`a0e52cb16d06816723d2b4593af05ffbd165736950bde02e101236bb67f9ca24`. The theme's twelve colours all differ
from each other and its line styles differ in width, colour, dash, cap and join, so every reading says where
it came from. The same script asks the wider questions behind each rule (`author`) and has Excel print them
(`export`); this workbook is one shape out of each answer.

## The workbook

| sheet | what its shapes ask |
|---|---|
| `Colours` | what `tx1`, `bg1`, `tx2` and `bg2` are; transforms in document order; colours by name, by light and by hue; the same names in a line, a run, a `fontRef` and a `fillRef`; a `phClr` that no reference fills |
| `Lines` | what an `a:ln` takes from the line style its `lnRef` names; a line of no width; dashes under each cap; the join that nobody states; a level and an upright line, a rectangle without a height, a point, and a group whose child space has no height |
| `Text` | a list style's levels, numbers per level, line spacing below and above the font's own, kerning, an automatic fit, spaces at the end of a line, a word wider than its box, the theme's headings face, an upright body in a shape lying across, a body turned by itself, and a text box without a height |
| `Gradients` | two opaque stops against three on one line, `@scaled`, and a path without a focus |

## What Excel prints, and ours

Compared on Excel's PDF of these bytes. Colours: every shape the same. Lines: every width, dash and place
the same; the point is on no page of either. Text: every line divided at the same place, its beginning and its
baseline within 0.1 pt, but for the heading: the face that stands for Cambria sets it 0.6 pt higher.
Gradients: the same colours, in at most 64 bands where Excel writes a smooth shading.

Excel's colour for a few of them, as read:

| shape | colour |
|---|---|
| `tx1`, `bg1`, `tx2`, `bg2` | the theme's `dk1`, `lt1`, `dk2` and `lt2` |
| `accent1 lumMod=60000 lumOff=40000` | `8FAADC` |
| `accent1 lumOff=40000 lumMod=60000` | `517CC8` |
| `accent1 tint=40000 shade=60000` | `A5AABA` |
| `phClr without a reference` | `203040`, the theme's `dk1` |

## Excel verdict

`opens`. Excel 16.0.20625 opened these bytes without a prompt and printed four pages, one for each sheet.
