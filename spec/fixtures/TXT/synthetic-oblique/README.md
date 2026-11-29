# `TXT/synthetic-oblique`

**Exercises** — FS-06 §14.2: the same Regular-only family its `TXT/synthetic-bold` sibling uses is
asked for in **Italic**, and then in **Bold Italic**, so §1's style preference order returns the
Regular face and both FS-07 back-ends shear its outlines — and, for the third cell, shear *and*
embolden them, which is the only place the two syntheses meet.

**Feature ids** — `F-TXT-synthetic-style`, `F-TXT-resolution`, `F-TXT-fonts-dir`.

**Warning codes** — `W5009` (info).

The `F-TXT-synthetic-style` occurrence is `approximated` per FS-09 §3 — the text is drawn, with a
documented deviation, because a shear is not an italic: a real italic redraws letterforms, and this
leans the upright ones. The suites below build their reports in Diagnose mode for the reason
`TXT/synthetic-bold`'s README gives.

## What is in here

| file | what it is |
|---|---|
| `input.xlsx` | one sheet, three cells of `0123456789`, whose style records name `Rendlio Fixture Sans` in Regular (`A1`), in Italic (`A2`) and in Bold Italic (`A3`), all at 11 pt |
| `fonts/RendlioFixtureSans-Outlined-Regular.ttf` | the family the workbook asks for — **Regular only**, byte-identical to its `TXT/synthetic-bold` sibling's copy |

**Why the third cell.** Bold Italic is the one request that makes `ResolvedFont.Synthetic` carry
**both** flags, and the two syntheses are applied in different places by both back-ends — the PDF
front puts the shear in the `Tm` and the weight in the text render mode; the raster front puts the
shear in the cached outline and the weight in the paint. A fixture with only the single-flag cases
would let either front apply one and drop the other silently.

**Why all three cells are 11 pt.** The shear is a pure ratio: FS-06 §14.2 displaces a point at
height *h* by *h · shear* whatever the em is, so a second size would pin nothing here that the
`sizePt / 32` stroke width needs it for in the sibling. The size that matters for this fixture is
the one it shares with `A1`, its control.

The digits, the Regular control cell and the face's provenance are all its sibling's — see
[`../synthetic-bold/README.md`](../synthetic-bold/README.md), which records the generator, the
rebuild command, why this face carries outlines where every other fixture face is empty, and its
licence position. The two workbooks differ only in their style tables' toggles.

## Assertions

`tests/Rendlio.Text.Tests/SyntheticStyleFixtureTests.cs`, class `SyntheticObliqueFixtureTests`:

| case | what it pins |
|---|---|
| the Regular cell | `Synthetic` is `None` and no `W5009` — the control |
| the Italic cell | `Source = UserDir`, family honoured, `UsedItalic` false, reason null, `W5009` (info), and `ResolvedFont.Synthetic == SyntheticStyle.Oblique` |
| the Bold Italic cell | `Synthetic` carries **both** flags, from one request — the case no single-attribute row reaches |
| the report details | three distinguishable `F-TXT-synthetic-style` details across the fixture pair: the emboldening, the shear, and both — each citing the FS-06 subsection it performs |
| three requests, three ids | `SyntheticStyleFontIdentityTests` — the three cells reach **one** face and are **three** `IrFontId`s, because FS-06 §1 makes §14's flags part of what gives a face its id. A page that drew them alike would be this fixture's failure mode |

Both fronts are pinned in their own suites, for the FS-00 §3 R1 reason the sibling gives:

- `tests/Rendlio.Render.Pdf.Tests/PdfSyntheticStyleTests.cs` — the `Tm`'s `c` operand at FS-06
  §14.2's constant on every run of that font, `0` for a font that synthesises nothing, and the
  baseline landing unmoved by it.
- `tests/Rendlio.Render.Png.Tests/PngSyntheticStyleTests.cs` — the outline's points displaced by
  `−shear · y` about **each glyph's own origin**, with the baseline point not displaced at all, and
  the raised-glyph case FS-06 §14.2's pivot clause turns on.

Each of those is handed the flag, because a front may not know where it came from. The journey
itself — resolution to subset to each back-end — is pinned from this workbook's own bytes in
`tests/Rendlio.Engine.Tests/SyntheticStyleConversionTests.cs`, which converts the file and finds the
shear in the emitted PDF's `Tm` and the lean in the emitted PNG's pixels, with the upright cell
beside them unmoved in both.

## Excel verdict

Desktop Excel opens this workbook. The package shape is its `TXT/synthetic-bold` sibling's and the
two differ only in their style tables' toggles; nothing in it is meant to be refused. The row in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) pins that to these exact bytes.

**What the verdict does and does not say.** It says Excel **loads** these bytes. It says nothing
about the lean Excel draws for a missing italic — that is a reading of what Excel *prints*, it needs
the FS-13 §2.1 oracle rig, and it is **FS-06 OPEN-21**. The 12° this fixture pins is the
DirectWrite/GDI API default standing in as OPEN-21's documented fallback, not a measurement.
