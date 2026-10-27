# HARNESS/harness-number-typo

**Exercises:** Numeric token rule — FS-13 §Fixtures row 3.
**Owning FS section:** FS-13 §3 step 5c, docs/RUBRIC.md §2 (numeric token), §3.1 C2, §6 (band D).
**Feature:** none. FS-13 contributes no `F-*` ids; the deliverable is `H-HARN-diff-pipeline`.

## Intent

The product promise this fixture guards is the one RUBRIC §10's first counterfactual is about: a
number rendered wrongly is a CRITICAL no matter how good everything else looks. Rule C2 says *"any
numeric token wrong or missing"*, and FS-13 §3 step 5c routes it to `C-TEXT-NUM` rather than to the
generic text codes — a distinction that only exists because the two are handled differently by
everyone downstream.

So the difference here is one transposition inside one amount, in a page that is otherwise identical
run for run: `1 234,56` in the oracle, `1 234,65` in the candidate. Same length, same characters,
same width to the glyph — a difference a visual metric would have to be looking very hard to find,
and one the text diff cannot miss.

## The pair

The shared front page. One cell changes:

| | oracle | candidate |
|---|---|---|
| row 2, column 3 | `1 234,56` | `1 234,65` |

The space is **U+00A0**, the no-break space fr-FR groups thousands with, exactly as FS-13
§Fixtures' own row writes it. Nothing else on the page differs, and
`MinimalPdfTests.The_number_typo_changes_one_amount_and_nothing_else` asserts that: the two pages
yield the same number of tokens, and exactly one of them differs.

### The amount arrives as two tokens, and the fixture is built not to care

Measured against PdfPig 0.1.15, `1 234,56` comes out of the text layer as **`1`** and **`234,56`**:
the no-break space separates words. FS-13 §3 step 5a reads the same way — it collapses whitespace
runs and its tokens are whitespace-delimited — but the FS does not say so about a locale-grouped
number, and this fixture is not the place to decide it. It does not have to be decided here:

- `234,56` and `234,65` both contain ASCII digits, so RUBRIC §2 calls each a **numeric token**
  whichever way the amount is split.
- The mismatch is therefore rule C2 under either reading, so the code is `C-TEXT-NUM` and the band
  is D either way.
- What *does* vary with the reading is how many findings the diff produces. That is why this
  fixture's fragment states code sets and leaves `totalFindings` `null` — see `../README.md` §3
  rule 2.

## Why the expected values hold

| fragment field | basis |
|---|---|
| `pages` 1 / 1 | The committed bytes. |
| `criticalCodes` `["C-TEXT-NUM"]` | RUBRIC §3.1 C2 via FS-13 §3 step 5c. |
| `majorCodes` `[]` | Nothing moved, so M1/M2 have no observation, and there is no probed region other than the text ones — no workbook, so no chart or CF probe, and the page paints no fill and strokes no path. What is left is the changed word's own text region, and that is `M-COLOUR`'s row below. |
| `forbiddenCodes` `M-COLOUR` | The digits do swap places, so the raster inside the oracle's word box differs and a mean CIEDE2000 over it would be well past 5.0. It raises no finding for two independent reasons, both in `../README.md` §3 "Why no text row expects a colour finding": M7's colour rules are scoped to fills, chart and CF regions (FS-13 §Fixtures row 8's band A forces that reading), and RUBRIC §11 rule 1 records one finding per observation — the CRITICAL. |
| `forbiddenCodes` `C-TEXT-MISSING` / `C-TEXT-EXTRA` | The wrong answer: a token-level differ that never asked whether the token was numeric would report the change as a deletion and an insertion. Both are CRITICAL too, so the band would still be D and the mistake would be invisible in the verdict — which is exactly why it is forbidden by name. |
| `forbiddenCodes` `M-SSIM-FLOOR` | RUBRIC §3.2 M6 and FS-13 §3 step 4 both carve out a page that already carries a CRITICAL. This page does, so no SSIM finding may be added to it. Pinning it here is cheap and the exception is easy to forget. |
| `ssimPerPage` `null` | Unconstrained. Two digits swap places inside one word, so the rasters differ over a few dozen square points; the value is not what this row is about and the FS states none for it. |
| `verdict` band D, not acceptable | RUBRIC §6, §5. |

## Provenance

Synthetic, per FS-13 §Fixtures. The amounts are the ones FS-13's own table writes; the surrounding
sheet is the shared page from `../README.md` §2, whose column totals are arithmetically real so a
reader has no reason to distrust the data while checking the expectations.

The tokenisation above is a **measurement**, not an assumption:
`MinimalPdfTests.Every_word_the_front_page_draws_comes_back_out_of_the_text_layer` pins the exact
token sequence PdfPig returns, so a future PdfPig that stopped splitting on U+00A0 would red that
test and bring somebody back to this paragraph.
