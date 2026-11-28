# HARNESS/harness-sheet-pagecount

**Exercises:** Step 3's per-sheet compare — FS-13 §Fixtures row 19.
**Owning FS section:** FS-13 §3 step 3 (as amended 2026-11-27), §2.2 rule 3, FS-09 §2, docs/RUBRIC.md §3.1 C1.
**Feature:** none. FS-13 contributes no `F-*` ids; the deliverable is `H-HARN-diff-pipeline`.

## Intent

FS-13 §3 step 3 used to compare one number against one number. The amendment of 2026-11-27 added the
same comparison per sheet, and this fixture is the committed instance of the case that motivated it:
**the two document totals agree and the sheets do not.**

That case is the whole argument. A run whose oracle prints 6 pages and whose candidate prints 6 pages
passes the document-level rule, reaches steps 4 and 5, and is measured page-by-page against a
sequence the oracle never produced — because the candidate put three pages where the oracle put two
and three where the oracle put four. The document count cannot see it. Two `C-SHEET-PAGE-COUNT`
findings can, and they name which sheets.

**This is not a pair.** There is no `oracle.pdf` and no `candidate.pdf`: the comparison reads the
`sheetPages` of an `<id>.oracle.json` and the `sheets[]` of an FS-09 compat report, and neither is a
PDF. The four `harness-honesty-*` rows are the same shape one document further on, and FS-13
§Fixtures' amendment of this date records it.

## The two documents

`oracle.json` is a **v2 sidecar** (FS-13 §2.2 rule 3): the nine v1 fields unchanged, plus
`sheetPages` and `regional`. `report.json` is a **`schemaVersion` 1.1** compat report — the minor
bump FS-09 §2 gives `sheets[].pages`.

| Sheet | Oracle `sheetPages` | Candidate `sheets[]` | Compared? |
|---|---|---|---|
| Summary | visible, 2 | printed, 3 | yes → **diverges** |
| Detail | visible, 4 | printed, 3 | yes → **diverges** |
| Scratch | **hidden**, 9 | not printed, 0 | **no** |
| *total over compared sheets* | **6** | **6** | — |

## Why the expected values hold

| fragment field | basis |
|---|---|
| `comparedSheets` | FS-13 §3 step 3's pairing rule: by name, visible oracle sheets only, and only where the report carries a `pages`. |
| `excludedSheets` `["Scratch"]` | The hidden-sheet rule, which keys on the sidecar's `visible` flag and not on the number beside it. This row is what makes the exclusion testable rather than asserted: a comparison that read the hidden row would produce a third CRITICAL, `9` against `0`, about a sheet neither side printed. `9` is an arbitrary value placed far from `0` precisely so a rule that compared it could not pass by coincidence — **not** a claim about what Excel answers for a hidden sheet, which is unmeasured here and is FS-13 OPEN-33's discovery task. |
| `documentCountsAgree` `true` | 2 + 4 = 6 = 3 + 3. `report.json`'s own `pages.count` is 6 as well, so no reading of either side makes the document-level rule fire. |
| `forbiddenCodes` `["C-PAGE-COUNT"]` | The document-level finding names a wrong answer that looks plausible: a pipeline that derived it from the per-sheet divergence would report a page-count mismatch on a file whose page counts match. |
| `criticalCodes` two `C-SHEET-PAGE-COUNT` | RUBRIC §3.1 C1 — one finding per diverging sheet, not one per file. The list carries the code twice because the count is part of the claim. |
| `details` | FS-13 §3 step 3 requires the finding to name the sheet and both counts; RUBRIC §1.3 requires a cited finding to be reproducible from the evidence. The strings are pinned verbatim, so a message that stopped naming one of the three numbers reddens. |
| `totalFindings` `2` | The two diverging sheets. Not three (Scratch), not one (a per-file finding), not zero. |

## Provenance

Synthetic, per FS-13 §Fixtures. No Excel measurement is involved and none would help: the rule under
test pairs two lists of integers by name. The hash fields of `oracle.json` are
`harness-rebaseline-drift`'s `PUB-0001` values verbatim — they are cross-checked by nothing in this
row, and inventing fresh digests would suggest they had been measured.

The `regional` block is present because a v2 sidecar carries one, and no assertion in this row reads
it: what it pins is that the reader accepts the whole v2 shape, which is the half a fixture built
from `sheetPages` alone would leave untested.
