# HARNESS/harness-pagecount-mismatch

**Exercises:** Step 3 early exit — FS-13 §Fixtures row 2.
**Owning FS section:** FS-13 §3 step 3, docs/RUBRIC.md §3.1 C1, §6 (band D).
**Feature:** none. FS-13 contributes no `F-*` ids; the deliverable is `H-HARN-diff-pipeline`.

## Intent

FS-13 §3 step 3 is one sentence with three separate consequences: *"`oraclePages !=
candidatePages` → finding `C-PAGE-COUNT` (CRITICAL), verdict band D, skip steps 4–5, emit
`score.json`."* This fixture is the committed instance of all three, and the third — the *skip* — is
the one no other row in this tree can pin.

A pipeline that reported `C-PAGE-COUNT` and then went on to compare page 1 against page 1 anyway
would look right on the finding and be wrong about everything else: it would pair pages the oracle
never intended to pair, and the `score.json` it emitted would carry SSIM values and text diffs for a
comparison the FS says was not made. Hence `stepsSkipped: [4, 5]`, `ssimPerPage: []` — *must be
empty*, not merely unconstrained — and a `totalFindings` of exactly 1.

**Step 2 is not skipped.** It runs before step 3 and rasterises both files; the FS's own wording
names steps 4 and 5 and stops there. A run that failed to rasterise would report `HRN004`, which is
a different fixture's business.

## The pair

`oracle.pdf` is the shared front page **and** the shared back page. `candidate.pdf` is the front
page alone. Nothing else differs — the front page is byte-for-byte the same content in both — so a
`C-PAGE-COUNT` this fixture produces cannot be a side effect of some other divergence.

```
page 1 (both)          page 2 (oracle only)
Region  Period  Amount     West     P4   512,10
North   P1  1 234,56       Centre   P5   77,90
South   P2  987,00         Islands  P6   640,00
East    P3  1 002,45       Total    P7   4 454,01
```

Two pages against one, rather than three against two or one against two, only because it is the
smallest difference that exists. The rule is `!=`; the size of the gap is not a parameter of it.

## Why the expected values hold

| fragment field | basis |
|---|---|
| `pages` 2 / 1 | The committed bytes; the manifest test opens both with PdfPig and counts. |
| `stepsSkipped` `[4, 5]` | FS-13 §3 step 3, verbatim. |
| `ssimPerPage` `[]` | Step 4 is where `ssimPerPage[]` is filled. It does not run, so the array is empty — and an empty array is a different claim from "unconstrained", which is what `null` would say. |
| `criticalCodes` `["C-PAGE-COUNT"]` | RUBRIC §3.1 C1. |
| `totalFindings` `1` | FS-13 §Fixtures row 2: "Single `C-PAGE-COUNT`". |
| `forbiddenCodes` | `M-SSIM-FLOOR` is what a run that skipped nothing would add on the two unequal-length page sequences; `C-TEXT-MISSING` / `C-TEXT-EXTRA` are what a step 5 that ran anyway would report for every token of the oracle's second page. Each names a wrong answer that looks plausible. |
| `verdict` band D, not acceptable | RUBRIC §6: ≥ 1 CRITICAL. RUBRIC §5. |

## Provenance

Synthetic, per FS-13 §Fixtures. No Excel measurement is involved and none would help: the rule under
test compares two integers.

The bytes come from `tests/Rendlio.Harness/HarnessPairs.cs`
(`MinimalPdfTests.The_pagecount_pair_differs_only_in_how_many_pages_it_has` asserts the two page
counts and that the shared page's words are identical), written by
`tests/Rendlio.Harness/MinimalPdf.cs`.
