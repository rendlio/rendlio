# HARNESS/harness-identical-pair

**Exercises:** Whole pipeline on byte-identical PDFs — FS-13 §Fixtures row 1.
**Owning FS section:** FS-13 §3 (all six steps), §3.1 (`score.json`), docs/RUBRIC.md §6 (band A).
**Feature:** none. FS-13 contributes no `F-*` ids; the deliverable is `H-HARN-diff-pipeline`.

## Intent

The identity case, and the only fixture in the tree that measures the pipeline's *floor* rather
than one of its rules. `oracle.pdf` and `candidate.pdf` are the same bytes, so every quantity FS-13
§3 computes has exactly its identity value: page counts agree, every raster window is pixel-for-pixel
equal, the two token sequences align with no unmatched element, every matched pair has `dx = dy = 0`,
and every region metric is zero.

It is the fixture that fails when something is *always* wrong. A pipeline that reported a MINOR on
every file — a rounding artefact in the SSIM mean, a drift threshold applied at `>= 0.5` rather than
`> 0.5`, an anti-aliasing heuristic that fires on identical pixels — would still pass every other
row in this tree, because those rows all assert the presence of a finding. This one asserts the
absence of all of them, which is why its `totalFindings` is `0` rather than a code list.

## The pair

Both halves are the shared front page described in `../README.md` §2 and stated in
`tests/Rendlio.Harness/HarnessPairs.cs`: 612 × 792 pt, Helvetica 10 pt, three columns at
x = 72 / 216 / 360 pt and four baselines at 96 / 116 / 136 / 156 pt from the page's top edge.

```
Region    Period    Amount
North     P1        1 234,56      <- U+00A0 between the 1 and the 234
South     P2        987,00
East      P3        1 002,45      <- U+00A0
```

`candidate.pdf` is not "generated the same way" as `oracle.pdf` — it is the same call, so the two
files are byte-identical, which `MinimalPdfTests.The_identical_pair_is_byte_identical` asserts. The
distinction matters: a pair generated twice could differ in some byte nobody looked at, and then
this fixture would be measuring the generator rather than the pipeline.

## Why the expected values hold

| fragment field | basis |
|---|---|
| `pages` 1 / 1 | One page each, asserted from the committed bytes by the manifest test. |
| `ssimPerPage` `[{1, exactly 1.0}]` | Identical images give every 11 × 11 window `μx = μy`, `σx = σy = σxy`, so SSIM is 1 at every position and the mean over all of them is 1. Not "approximately": exactly. |
| `criticalCodes` / `majorCodes` `[]` | No rule of RUBRIC §3 can match a zero difference. |
| `totalFindings` `0` | FS-13 §Fixtures row 1: "zero findings". The strongest statement in the tree, and the reason `forbiddenCodes` is empty — a total of zero forbids all eighteen codes at once. |
| `verdict` band A, acceptable | RUBRIC §6: 0 CRITICAL, 0 MAJOR. RUBRIC §5 makes that acceptable. |

## Provenance

Nothing here was measured from Excel and nothing here needs to be: the pair is synthetic by
construction (FS-13 §Fixtures: HARNESS inputs are prepared PDFs, not workbooks) and the expected
values follow from the arithmetic of the metrics rather than from any render. The 1.0 above is the
SSIM definition applied to two equal images, not a number anybody observed.

The bytes come from `tests/Rendlio.Harness/MinimalPdf.cs`, which writes uncompressed streams and no
dates, so they are a pure function of the model —
`HarnessFixtureRegeneration.The_committed_pair_is_what_the_generator_writes` re-derives them on
every run and compares.
