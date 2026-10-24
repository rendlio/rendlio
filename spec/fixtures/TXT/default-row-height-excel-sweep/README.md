# TXT/default-row-height-excel-sweep — what Excel stores as `defaultRowHeight`, size by size

Eight workbooks authored **by desktop Excel**, one per Normal-style font size FS-06 OPEN-2's
discovery task names, so that §5's derivation has something other than its own arithmetic to be
held against. They are the input *and* the reading: what is being measured is Excel's own
`sheetFormatPr/@defaultRowHeight`, which Excel computes and writes when it saves.

Driver: [`tools/oracle-probe/fs06-open-2.ps1`](../../../../tools/oracle-probe/fs06-open-2.ps1)
(`-Verb author` produced these bytes; `-Verb read` re-derives the table below from them, with no
Excel involved). Full working, and the two findings that came out of it:
[`docs/internal/oracle-probes/FS-06-open-2-row-padding.md`](../../../../docs/internal/oracle-probes/FS-06-open-2-row-padding.md).

## The files

`input.xlsx` is the **11 pt** member. It carries the canonical name because 11 pt is the only size
either FS module states an expectation for — FS-06 §5's acceptance anchor, and FS-03 §3.1's "Excel
writes 15 for Calibri 11" — so it is the one a reader arriving at this directory wants first. The
other seven are `input-<size>pt.xlsx`, on the `input-<variant>.xlsx` convention of
`REC/stale-calcchain` and `STY/theme-sysclr-no-lastclr`.

Every one of the eight states, in its own bytes:

- `xl/styles.xml`: the Normal cell style's font is **Calibri** at the size in the file name. The
  Normal *style* and not a cell's font — FS-01 §6.1 keys the derivation to
  `cellStyles/cellStyle[@name='Normal']`, and a cell-level override does not move
  `sheetFormatPr/@defaultRowHeight` at all.
- `xl/worksheets/sheet1.xml`: a `sheetFormatPr` **with** `@defaultRowHeight`, which is the reading.
  Present rather than absent, which is the opposite of the sibling fixture
  `TXT/metrics-default-row-height` — that one omits `sheetFormatPr` entirely so that FS-03 §3.1 has
  to *derive* a default, while these eight exist to say what Excel *stored*.

Read the stored attribute and never the UI value. `Worksheet.StandardHeight` over COM answers 10.8
where the package says 10.75, and 18.5 where it says 18.45; a probe that trusted it would have
recorded four of these eight wrong.

## What they read (Excel 16.0.20326.20100, display 3840×2160 at 168 dpi)

`lineHeightPt` is FS-06 §5's, from the vendored Carlito's summed extent 2500 over a 2048 em —
which is also real Calibri's under §5's rule 1, though the two faces reach it from different
numbers (§9 of the record). `padPx96` is what FS-06 §5's `ROW_PADDING_PX` would have to be for the
rule to reproduce the reading.

| size pt | Excel `@defaultRowHeight` | twips | `lineHeightPt` | `lineHeightPx` (96 dpi) | Excel px at 96 dpi | implied `padPx96` | device px at 168 dpi |
|---|---|---|---|---|---|---|---|
| 8 | 10.75 | 215 | 9.765625 | 14 | 14.3333 | 0.3333 | 25 |
| 9 | 12 | 240 | 10.986328125 | 15 | 16.0000 | 1.0000 | 28 |
| 10 | 12.9 | 258 | 12.20703125 | 17 | 17.2000 | 0.2000 | 30 |
| 11 | 14.6 | 292 | 13.427734375 | 18 | 19.4667 | 1.4667 | 34 |
| 12 | 15.9 | 318 | 14.6484375 | 20 | 21.2000 | 1.2000 | 37 |
| 14 | 18.45 | 369 | 17.08984375 | 23 | 24.6000 | 1.6000 | 43 |
| 18 | 23.15 | 463 | 21.97265625 | 30 | 30.8667 | 0.8667 | 54 |
| 24 | 30.9 | 618 | 29.296875 | 40 | 41.2000 | 1.2000 | 72 |

**These readings do not refit `ROW_PADDING_PX = 2`, and are not evidence against it either.** Two
things have to be read together before the `padPx96` column means anything:

1. **The last column is the one Excel rounded on.** Every reading in this table — and all 32 of the
   record's cross-family ones — is exactly `ceilToTwip(N × 72/dpi)` for an integer `N` at this
   box's 168 dpi. Excel stored a whole number of *device* pixels. At 96 dpi that same model
   predicts a whole number of 96-dpi pixels, i.e. an exact multiple of 0.75 pt, which is precisely
   the grid FS-06 §5 assumes; at 168 dpi it predicts multiples of 3/7 pt, and 14.6 is one.
2. **So this box cannot see §5's anchor.** The anchor is `20 px = 15.0 pt`, which is exactly what
   the model above predicts at 96 dpi for the font and size this directory's `input.xlsx` reads
   14.6 for at 168 dpi. The disagreement is the display, not the padding. It is a *prediction*,
   though, and not a second reading: **no workbook in this repository is an Excel reading of a
   default row height at 96 dpi.** Four committed files do state `defaultRowHeight="15"` at
   Calibri 11 — three of them our own generator's output and one hand-authored per
   `spec/excel-verdicts.json` — and §7 of the record is where they are weighed and set aside.

What the sweep *did* settle is a question about the rule's **shape**, and that answer is
DPI-independent: Arial and Times New Roman are identical in every field FS-06 §5 reads (both take
rule 1; both sum to 2355 design units over a 2048 em) and Excel gives them different heights — 24
against 25 device px at 8 pt, 52 against 53 at 18 pt, 70 against 71 at 24 pt. No value of
`ROW_PADDING_PX`, constant or not, makes one line height produce two row heights. The record's §8
is that reading; FS-06 OPEN-2 stays open on the back of it.

## Regeneration

Not generated. There is no `TextFixtures` entry and no byte-for-byte generator, because the bytes
are Excel's own output and a generator that reproduced them would be asserting the answer rather
than measuring it — the same reason `CF/data-bar-classic-defaults` and the sibling
`TXT/metrics-default-row-height` sit outside the regeneration census. To take the readings again:

```
pwsh -File tools/oracle-probe/fs06-open-2.ps1 -Verb author   # needs desktop Excel
pwsh -File tools/oracle-probe/fs06-open-2.ps1 -Verb read     # needs only these bytes
```

`author` writes to `oracle-output/`, which `.gitignore` keeps out of the tree; promoting its output
here is a deliberate copy. Re-authoring on a box with a different display DPI will produce
**different** bytes and different readings — which is the finding, not a flake — so the SHA-256 of
each file is pinned in the record and asserted by
`Fs06Open2ProbeEvidenceTests.The_probe_records_hashes_are_the_committed_fixtures_hashes`.
