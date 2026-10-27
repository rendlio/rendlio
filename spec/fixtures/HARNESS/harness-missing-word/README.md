# HARNESS/harness-missing-word

**Exercises:** Text diff — FS-13 §Fixtures row 4.
**Owning FS section:** FS-13 §3 steps 5b and 5c, docs/RUBRIC.md §3.1 C3, §6 (band D).
**Feature:** none. FS-13 contributes no `F-*` ids; the deliverable is `H-HARN-diff-pipeline`.

## Intent

The plain case of RUBRIC C3, *"any non-numeric text content wrong, missing, or spurious"*: one word
the oracle draws and the candidate does not. It is the fixture the alignment of step 5b has to get
right — a longest-common-subsequence over the two token sequences, with a single deletion in the
middle of it.

Deliberately a **non-numeric** token. Dropping an amount would be rule C2 and code `C-TEXT-NUM`,
which is row 3's business; dropping a region name is the only way to reach C3's own code. The
fragment forbids `C-TEXT-NUM` for that reason: a differ that classified every unmatched token as
numeric — or that read `South` as numeric because it sat in a table of numbers — would produce a
CRITICAL, and a band D, and be wrong.

## The pair

The shared front page. One cell is not drawn at all:

| | oracle | candidate |
|---|---|---|
| row 3, column 1 | `South` | *(nothing)* |

`MinimalPdfTests.The_missing_word_pair_drops_exactly_one_non_numeric_token` asserts that the
candidate has exactly one token fewer, that the missing one is `South`, and that it carries no ASCII
digit.

Row 3's other two cells are still drawn, at their original positions, so the deletion is a hole in
the middle of a line rather than a whole line vanishing — the case an alignment can mis-handle by
resynchronising on the wrong row.

## Why the expected values hold

| fragment field | basis |
|---|---|
| `pages` 1 / 1 | The committed bytes. |
| `criticalCodes` `["C-TEXT-MISSING"]` | RUBRIC §3.1 C3 via FS-13 §3 step 5c. |
| `majorCodes` `[]` | Nothing moved. Column 1's edge cluster is formed from the **oracle**'s four word left-edges (FS-13 §3 step 5e), so removing one candidate word leaves three matched pairs in it, all with `dx = 0`; a median of zero is below the 0.5 pt noise floor and is ignored. The page paints no fill and strokes no path, and with no workbook there is no chart or CF probe — so the only probed region with an observation in it is the vacated word box, and that is `M-COLOUR`'s row below. |
| `forbiddenCodes` `M-COLOUR` | The candidate paints the oracle's `South` box white, so a mean CIEDE2000 over that text region would be far past 5.0. It raises no finding for two independent reasons, both in `../README.md` §3 "Why no text row expects a colour finding": M7's colour rules are scoped to fills, chart and CF regions (FS-13 §Fixtures row 8's band A forces that reading), and RUBRIC §11 rule 1 records one finding per observation — the vacated box *is* the missing word, not a second defect beside it. |
| `forbiddenCodes` `C-TEXT-NUM` | The wrong answer, and the one that hides: it is CRITICAL too, so the band would still be D. |
| `forbiddenCodes` `C-TEXT-EXTRA` | A deletion is not an insertion. An aligner that resynchronised badly would report both. |
| `forbiddenCodes` `M-SSIM-FLOOR` | RUBRIC §3.2 M6's exception for a page already carrying a CRITICAL. |
| `ssimPerPage` `null` | Unconstrained; the FS row states none, and the missing word's ink is a few hundred square points on a 612 × 792 pt page. |
| `verdict` band D, not acceptable | RUBRIC §6, §5. |

## Provenance

Synthetic, per FS-13 §Fixtures. `South` was chosen over the other three region names for one reason:
it is in the middle of the page rather than at either end, so an aligner that simply truncated or
skipped a leading run would still fail.

The bytes come from `tests/Rendlio.Harness/HarnessPairs.cs` — the candidate is the shared page with
one cell omitted, and that omission is the entire diff between the two files.
