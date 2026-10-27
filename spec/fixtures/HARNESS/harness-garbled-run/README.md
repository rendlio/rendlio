# HARNESS/harness-garbled-run

**Exercises:** Garble detector — FS-13 §Fixtures row 5.
**Owning FS section:** FS-13 §3 step 5c (garble rule), docs/RUBRIC.md §2 (garbled glyph run),
§3.1 C4, §11 rule 1, §6 (band D).
**Feature:** none. FS-13 contributes no `F-*` ids; the deliverable is `H-HARN-diff-pipeline`.

## Intent

A garble is not a rendering fault — it is a fault in what the rendering *says it is*. RUBRIC §2
defines a garbled glyph run as "a candidate token with > 20 % U+FFFD/private-use characters", which
is a statement about the extracted text and about nothing else. So this pair is built so that the
two pages **rasterise identically** and differ only in their text layer.

That is the whole point of the fixture, and it is the property no other row has. Every visual metric
the pipeline computes returns its identity value here: SSIM is exactly 1.0, there is no pixel diff
to attribute anti-aliasing to, no region has a colour error, nothing has drifted. If the pipeline
misses this file, it is because it is judging pictures instead of text — and a PDF whose text layer
is broken is useless for search, copy, accessibility and every automated consumer downstream, however
good it looks.

## The pair

The shared front page. `Region` — the top-left header cell — is drawn with a second font resource:

| | oracle | candidate |
|---|---|---|
| row 1, column 1, font | `/F1` | `/F2` |
| both resources | `/Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding` | same |
| `/F2` extra | — | a `/ToUnicode` CMap, plus the `/FirstChar`, `/Widths` and `/FontDescriptor` that make a reader consult it |

`/F2`'s CMap maps six codes, four of them wrong:

| code | maps to |
|---|---|
| `R` (0x52) | `U+0052` |
| `e` (0x65) | `U+0065` |
| `g` (0x67) | **`U+FFFD`** |
| `i` (0x69) | **`U+FFFD`** |
| `o` (0x6F) | **`U+FFFD`** |
| `n` (0x6E) | **`U+FFFD`** |

The token extracts as `Re����` — 4 replacement characters out of 6, **66.7 %**, against the rule's
threshold of 20 %. `Region` was chosen because its six letters are all distinct, so each entry of the
CMap is about exactly one position in the word and the percentage is not an accident of a repeated
letter.

**Why `/Widths` and a `/FontDescriptor` are there.** Measured against PdfPig 0.1.15, a Type1 font
that omits `/FirstChar` and `/Widths` takes the library's Standard-14 path, which resolves characters
through the encoding and never opens the CMap — the run comes back reading `Region` with the map in
place and ignored. Stating the metrics moves the font off that path. The widths are Helvetica's own
AFM advances, so the glyph positions do not move; `MinimalPdf.HelveticaWidths` carries the table and
`MinimalPdfTests` measures the result.

### The two pages rasterise identically

`MinimalPdfTests.The_garbled_pair_differs_in_the_text_layer_and_nowhere_else` asserts it two ways:

1. Every letter's start baseline, end baseline and font size match between the two pages — same
   glyph, same size, same place, letter for letter.
2. The text-drawing operators in the two content streams are identical, read straight out of the
   bytes with no PDF library in between: the same `Tm` positions and the same `Tj` character codes,
   in the same order.

`/ToUnicode` is metadata (PDF 32000-1 §9.10.3) and has no effect on rendering, so identical operators
over identical glyph programs give identical pixels.

## Why the expected values hold

| fragment field | basis |
|---|---|
| `pages` 1 / 1 | The committed bytes. |
| `ssimPerPage` `[{1, exactly 1.0}]` | Identical rasters. Every 11 × 11 window has `μx = μy` and `σx = σy = σxy`, so SSIM is 1 at every position. Stated even though the FS row does not, because it is the fixture's distinguishing property and it is exact rather than approximate. |
| `criticalCodes` `["C-GARBLED"]` | RUBRIC §3.1 C4. |
| `forbiddenCodes` `C-TEXT-MISSING` / `C-TEXT-EXTRA` | The wrong answer, and the interesting one. `Re����` is also "a token that changed", which rule C3 matches — but RUBRIC §11 rule 1 says one observation yields one finding, and where two rules of the same severity match, FS-13 §Fixtures row 5 names which: `C-GARBLED`. A run that reported the change generically would lose the reason it happened, which is the only thing a maintainer can act on. |
| `forbiddenCodes` `M-SSIM-FLOOR` / `N-AA` | Nothing raster-derived may fire on a pixel-identical pair. `M-SSIM-FLOOR` is doubly excluded — RUBRIC §3.2 M6's exception applies to a page carrying a CRITICAL — but `N-AA` is not, and forbidding it is a real assertion: an anti-aliasing heuristic that fired on zero pixel differences would be caught here and nowhere else. |
| `majorCodes` `[]` | Nothing moved, nothing was painted differently. |
| `verdict` band D, not acceptable | RUBRIC §6, §5. |

## Provenance

Synthetic, per FS-13 §Fixtures. Nothing was measured from Excel; a garble is a property of a
candidate's own text layer and an oracle has nothing to say about it.

Two things here **were** measured rather than assumed, both against PdfPig 0.1.15 — the reader FS-13
§3 step 5 names — and both are pinned by tests so a version bump has to come back to this file: that
a bare Standard-14 font ignores `/ToUnicode`, and that the token extracts as `Re����` once the
metrics are stated.
