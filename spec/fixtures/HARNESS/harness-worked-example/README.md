# HARNESS/harness-worked-example

**Exercises:** RUBRIC §10's worked example end to end — FS-13 §Fixtures row 17.
**Owning FS section:** RUBRIC §10 (the example), §5–§7 (the rules it applies), FS-13 §5.1–§5.3 (the
export that aggregates it).
**Feature:** none. FS-13 contributes no `F-*` ids (FS-13 §Feature registry entries); the harness
deliverable this fixture belongs to is `H-HARN-scoreboard-export`.

## Intent

RUBRIC §10 is the one place the rubric grades a file itself, and it grades it four times: once on
the measurements it lists, twice more on counterfactuals, and once over a corpus of 120 files. All
four are prose. This row makes each of them a thing the code has to reproduce — the three verdicts as
committed `score.json` documents that `harness export-benchmarks` aggregates, and the corpus
arithmetic as the four cardinals a synthetic 120-file run has to land on.

Nothing here re-implements the rubric. The three documents state *measurements* and a verdict, and
`ScoreSchema` — the post-emit self-check every `score.json` is held to — is what decides whether that
verdict is RUBRIC §6's answer to those measurements. So a fixture whose band did not follow from its
own findings is refused by the export rather than believed by it.

## The files

There is no pair, and no PDF:

```
harness-worked-example/
  meta.yaml                    PUB-0113's sidecar — §10's own tags, all three at milestone M1
  base.score.json              §10's verdict row: 0 CRITICAL, 2 MAJOR, 1 MINOR -> band B
  counterfactual-1.score.json  §10 counterfactual 1: the numeric token -> band D
  counterfactual-2.score.json  §10 counterfactual 2: the third MAJOR -> band C
  expected.benchmarks.json     what the aggregate must show for each, and §10's G1 cardinals
```

FS-13 §Fixtures' amendment of 2026-11-22 is where a row whose inputs are prepared documents rather
than a PDF pair is admitted; `harness-meta-invalid`, `harness-rebaseline-drift` and the four
`harness-honesty-*` rows are the earlier ones. **`meta.yaml`'s `sha256` is the SHA-256 of the empty
input** for the reason `harness-honesty-pass` gives: the tree holds prepared artefacts and never
workbooks, so the field describes bytes that are not present, and the empty-input digest is the one
64-hex value that cannot be mistaken for a measurement of a real workbook.

## Why the expected values hold

**The three verdicts are RUBRIC §10's own, and the arithmetic is §5 and §6's.**

| Row | Findings | §6 | Acceptable (§5) |
|---|---|---|---|
| base | `M-EDGE-DRIFT` p1, `M-SSIM-FLOOR` p3, `N-COLOUR` p2 | 0 CRITICAL, 2 MAJOR → **B** | yes, at the ≤ 2 limit |
| counterfactual 1 | the three above plus `C-TEXT-NUM` p2 | ≥ 1 CRITICAL → **D** | no |
| counterfactual 2 | `M-EDGE-DRIFT` p1, `M-CF-VISUAL` p2, `M-SSIM-FLOOR` p3 | 0 CRITICAL, 3 MAJOR → **C** | no |

- **The measurements are §10's, to the digit.** SSIM `[0.993, 0.988, 0.961]` with page 3 under
  RUBRIC §4's 0.9700 floor; the column edge at x = 312.4 pt with median dx = 4.6 pt, past §3.2 M1's
  4.0 pt; the CF region at colour error 3.1 and region SSIM 0.94, inside §3.3 N3's bounds. Three
  pages both sides, so §3.1 C1 is not triggered.
- **Counterfactual 2 replaces the MINOR rather than adding to it.** §10 raises the *same* CF region's
  colour error from 3.1 to 9.8, and RUBRIC §11.1 records one finding per observation at the highest
  severity that matches — so the region's `N-COLOUR` becomes an `M-CF-VISUAL` and the file carries
  three MAJOR and no MINOR, which is exactly what §10's own sentence counts ("0 CRITICAL, 3 MAJOR").
- **Counterfactual 1's CRITICAL is on page 2, and that is load-bearing.** RUBRIC §11.2 suppresses a
  page's `M-SSIM-FLOOR` when that page already carries a CRITICAL. Page 3 is the one under the floor,
  so putting the numeric token there would delete a MAJOR and make the row assert something §10 does
  not. The token is on page 2 and the two MAJOR findings stand, which is what "regardless of every
  other score" means: the band is D *while* the rest of the file scores as it did.
- **The pages of the two unlocated rows are this fixture's choice.** §10 gives a page only for the
  SSIM row; the edge drift is on page 1 and the CF region on page 2 here because a `score.json` field
  is not nullable in the way prose is. Neither choice moves a count, and therefore neither moves a
  band.
- **`ssimPerPage` is three values for three candidate pages**, which `ScoreSchema` requires; and
  `worstFindings` is `findings` ordered CRITICAL > MAJOR > MINOR then by page, which it also checks.

**The G1 block is §10's last paragraph, verbatim.** 120 corpus files; 97 carry only M1 tags, so
RUBRIC §7.1's denominator is 97; 89 of those render acceptably, so §7.2's metric is 89/97 = **91.8 %**
per profile; the other 23 carry a stretch, later-milestone or OUT tag, are excluded from the
denominator by §7.3 and must all pass §8. `Rubric10WorkedExampleTests` builds a synthetic corpus of
exactly those shapes and holds the export's `g1` and `honestFlagging` blocks to the four numbers —
and reads them out of `docs/RUBRIC.md` §10's own sentence as well, so a rubric edit and a fixture
edit have to happen in the same change.

**`PUB-0113` is in the denominator.** Its three tags — `F-NUM-locale`, `F-LAY-titles`,
`F-CF-data-bar` — are all M1 in the committed `spec/features.yaml`, which the assertions re-read
rather than assume.

## Assertions

`tests/Rendlio.Harness.Cli.Tests/Rubric10WorkedExampleTests.cs` drives `harness export-benchmarks`
over a synthetic repository holding this row's documents.

| Assertion | FS anchor |
|---|---|
| each `score.json` is a valid FS-13 §3.1 document and its band is §6's over its own findings | FS-13 §3.1, RUBRIC §6 |
| the aggregate's bands, acceptance and per-file row are the fragment's, per world | RUBRIC §10, FS-13 §5.2 |
| `g1` over a 120-file corpus is 97 / 89 / 91.8 | RUBRIC §7, §10 |
| the other 23 files are `honestFlagging`'s whole population and all pass | RUBRIC §8, §10 |
| one miss among the 23 takes `honestFlagging.pct` off 100 | RUBRIC §8 |
| the fragment's cardinals are the ones `docs/RUBRIC.md` §10 states | RUBRIC §10 |

## Provenance

Nothing here was measured, from Excel or from a render, and nothing here needs to be: RUBRIC §10 is
a worked example of the *rules*, so the numbers are the rubric's own and their source is the
document. The two things not stated by §10 — the pages of two findings, and the free-text `detail`
of each — are this fixture's, and both are recorded above. The `rubricVersion` field states `1.0.0`
because `docs/RUBRIC.md` does; a version bump re-signs the rubric (RUBRIC §12) and these documents
are re-scored under it in the same change, which is what the suite's version assertion says when it
reddens.
