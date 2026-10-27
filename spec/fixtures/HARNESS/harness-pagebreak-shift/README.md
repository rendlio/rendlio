# HARNESS/harness-pagebreak-shift

**Exercises:** Cross-page reconciliation — FS-13 §Fixtures row 6.
**Owning FS section:** FS-13 §3 step 5d, docs/RUBRIC.md §3.1 C5, §11 rule 1, §6 (band D).
**Feature:** none. FS-13 contributes no `F-*` ids; the deliverable is `H-HARN-diff-pipeline`.

## Intent

A wrong page break is a pagination fault, and FS-13 §3 step 5d exists so that it is *reported* as
one: *"if tokens missing at the tail of page N reappear as extras at the head of page N+1 (or vice
versa), reclassify those pairs as `C-PAGE-BREAK`."* Without that step the same file reads as a page
of missing content and a page of spurious content — the same severity, the same band, and a
completely misleading description of what went wrong.

RUBRIC C5 is explicit that this counts *"including when total page counts agree"*, which is the case
this fixture is: **two pages against two**. It is what separates C5 from C1, and the fragment forbids
`C-PAGE-COUNT` to say so.

## The pair

Both halves have two pages. The shared back page places its four rows in slots 1–4, leaving slot 0
empty at the same 20 pt pitch — that empty slot exists solely so a row can cross the break and land
in it without anything else moving.

```
                    oracle                          candidate
page 1, slot 0      Region  Period  Amount          Region  Period  Amount
page 1, slot 1      North   P1      1 234,56        North   P1      1 234,56
page 1, slot 2      South   P2      987,00          South   P2      987,00
page 1, slot 3      East    P3      1 002,45        --
page 2, slot 0      --                              East    P3      1 002,45   <- moved
page 2, slot 1      West    P4      512,10          West    P4      512,10
page 2, slot 2      Centre  P5      77,90           Centre  P5      77,90
page 2, slot 3      Islands P6      640,00          Islands P6      640,00
page 2, slot 4      Total   P7      4 454,01        Total   P7      4 454,01
```

**Every row that did not move kept its page and its exact baseline.** That is the design decision
that makes this fixture measure one thing: the naive way to build it — push page 2 down by a row —
would move four rows by 20 pt each and hand the pipeline a `M-EDGE-DRIFT` alongside the
reconciliation, so a run that got the reconciliation wrong could still look plausible.
`MinimalPdfTests.The_pagebreak_pair_moves_one_row_across_and_leaves_every_other_row_where_it_was`
asserts both halves of that: the words per page, and that page 2's surviving rows have the same
baselines on both sides.

## Why the expected values hold

| fragment field | basis |
|---|---|
| `pages` 2 / 2 | The committed bytes. Equal counts, so step 3 passes and steps 4–5 run. |
| `criticalCodes` `["C-PAGE-BREAK"]` | RUBRIC §3.1 C5 via FS-13 §3 step 5d. The three tokens of the moved row go missing at the tail of page 1 and reappear at the head of page 2, which is the reclassification's exact precondition. |
| `forbiddenCodes` `C-PAGE-COUNT` | The counts agree. A run that reached C5 by way of C1 would be right by accident on a file it had mis-measured. |
| `forbiddenCodes` `C-TEXT-MISSING` / `C-TEXT-EXTRA` | The row's whole point, and the pre-reclassification state of the very same observation: a pipeline with step 5d missing produces exactly these two and nothing else. |
| `forbiddenCodes` `M-EDGE-DRIFT` | Nothing drifted, by construction. Column 1's edge cluster on each page is formed from the oracle's word left-edges (FS-13 §3 step 5e) and every matched pair in it has `dx = 0`; the row lines likewise have `dy = 0` for every pair that stayed. A finding here would mean the pipeline paired tokens across pages positionally. |
| `forbiddenCodes` `M-ROW-FLOW` | RUBRIC M2's second clause — "a cell/paragraph region wraps to a different line count" — could be read onto the page that lost a row. RUBRIC §11 rule 1 settles it: several rules matching **one observation** yield the highest-severity finding only, and `C-PAGE-BREAK` is CRITICAL. Reporting both would count the moved row twice. |
| `majorCodes` `[]` | Follows from the two rows above; there is no other observation on either page. |
| `ssimPerPage` `null` | Unconstrained. Both pages carry a CRITICAL, so RUBRIC §3.2 M6's exception applies whatever the values are, and the FS row states none. |
| `verdict` band D, not acceptable | RUBRIC §6, §5. |

## Provenance

Synthetic, per FS-13 §Fixtures. No Excel measurement: a page break in this pair is where the
generator put a row, not where a paginator decided one.

The empty slot 0 on the back page is a **generator parameter**, not an accident of layout —
`HarnessPairs.BackPage()` places rows 4–7 at slots 1–4 and says why. Moving it would change what
this fixture measures, which is why the reasoning lives here as well as in the code.
