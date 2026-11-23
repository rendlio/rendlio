# `spec/fixtures/HARNESS/` — the differential harness's self-test fixtures

The twelve rows of the **Fixtures** table in
[`docs/FS/FS-13-corpus-oracle-harness.md`](../../../docs/FS/FS-13-corpus-oracle-harness.md), one
directory each. That table is the set: a directory here that the table does not name, or a row the
tree does not have, reds `HarnessFixtureManifestTests` in `tests/Rendlio.Harness`.

---

## 1. These are not workbook fixtures, and that is the FS's decision

FS-00 §11 says a fixture directory holds `input.xlsx`, a `README.md` and its expectations. FS-13
§Fixtures overrides that for this one tree: *"inputs are prepared PDF pairs plus an expected
`score.json` fragment, not workbooks."* It is the only sanctioned deviation from the FS-00 shape,
and it follows from what is under test — the differential pipeline of FS-13 §3 takes **two PDFs**
and produces a `score.json`. Feeding it a workbook would mean rendering one first, which is the
engine, not the harness.

Three consequences worth stating so nobody has to rediscover them:

- **No `spec/excel-verdicts.json` rows.** That ledger covers every committed *workbook* under
  `spec/` (`tools/fixture-verdicts`, DEVELOPMENT §2.2). There are no workbooks here.
- **No `spec/features.yaml` entries.** FS-13 contributes no `F-*` ids at all (FS-13 §Feature
  registry entries); its deliverables carry `H-*` ids, and these fixtures belong to
  `H-HARN-diff-pipeline`.
- **`gen-features validate` does not check this tree.** `RegistryValidator` skips the `HARNESS`
  directory before the REG013 area check, and `tools/gen-features/README.md` §7 states it is
  "exempt from fixture checks". Do not add a required-files rule for it: the tool's own
  `AT14_the_harness_tree_is_exempt` pins an *empty* HARNESS fixture directory as valid, and the
  eleven rows are pinned by the manifest test instead.

## 2. What a pair directory holds

```
harness-<row>/
  oracle.pdf            the "Excel" side of the comparison
  candidate.pdf         the "engine" side
  expected.score.json   what FS-13 + docs/RUBRIC.md say the pipeline must conclude
  README.md             intent and provenance: how the pair was made, why the numbers hold
  regions.json          probe regions, on the one row whose metric needs them
```

**Two rows are not pairs**, and each says why in its own README:

- `harness-meta-invalid` exercises `harness validate`, so it holds a **corpus tree** —
  `public/<id>/meta.yaml` — and no PDF at all.
- `harness-rebaseline-drift` exercises `harness rebaseline`, so it holds **two oracle trees** in the
  FS-13 §1.2 shape (`oracle/<build>-<channelCode>/<id>.pdf` + `<id>.oracle.json`) and an
  `expected.review.json` rather than an `expected.score.json`. FS-13 §2.4 step 3 compares two
  baselines, and a pair of documents cannot state which files of a corpus changed.

Both are pinned by `HarnessFixtureManifestTests` in the same place as the ten pairs, and each has a
shape assertion of its own there stating what it is **not** — so nobody "completes" either with a
pair that would never be read.

**The pairs are generated, not hand-drawn.** `tests/Rendlio.Harness/HarnessPairs.cs` states every
one as a one-line difference from a shared page, and `tests/Rendlio.Harness/MinimalPdf.cs` writes
the bytes: uncompressed content streams, no `/Info`, no `/ID`, no dates, every number formatted
invariant. So the committed bytes are a pure function of the model and do not depend on which
runtime packed them. To rebuild after editing the generator:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Harness --filter FullyQualifiedName~HarnessFixtureRegeneration
```

Then read the diff **and** re-read the affected READMEs: the expected values are argued from the
pair's geometry, and moving the geometry can invalidate the argument without changing a single
assertion.

## 3. `expected.score.json` — the fragment

*This section is about the ten pairs.* `harness-rebaseline-drift` carries an
`expected.review.json` instead — a fragment of the FS-13 §2.4 step 3 **review report**, which has
its own keys — and that row's own README documents them. Rules 1–5 below still hold there and are
enforced by the same suite: exhaustive at CRITICAL and MAJOR, sets rather than counts, forbidden
codes naming the wrong answers, and the band derived rather than asserted.

A **fragment** of FS-13 §3.1's `score.json`, not a whole one: the fields a fixture can fix from the
FS and the RUBRIC alone. Everything a run supplies about itself — engine version, oracle build, font
profile, rubric version — is absent on purpose, because a fixture that pinned those would be pinning
the run rather than the measurement.

Every fragment carries every key. `null` means *unconstrained*; it never means "empty".

| key | meaning |
|---|---|
| `schemaVersion` | `1`. |
| `fixtureId` | Must equal the directory name and an FS-13 §Fixtures row. |
| `exercises` | The FS table's **Exercises** cell for that row, verbatim. |
| `pages` | `{oracle, candidate}` — the page counts of the two committed PDFs. |
| `stepsSkipped` | FS-13 §3 step numbers the run must **not** reach. `[]` for a run that goes all the way. |
| `ssimPerPage` | `null`, `[]` (must be empty — step 4 never ran), or one entry per constrained page: `{page, exactly}` or `{page, atMost}`. |
| `probeRegions` | `null`, or the name of the region file to feed the step-4 probe-region seam. |
| `regionColourError` | `null`, or `{expected, tolerance}` — the **pair's own** mean CIEDE2000 over its probed region, and how far an implementation may land from it. |
| `criticalCodes` | The **exhaustive** set of distinct CRITICAL codes. |
| `majorCodes` | The **exhaustive** set of distinct MAJOR codes. |
| `minorCodesAtLeast` | A **lower bound** on the distinct MINOR codes. |
| `forbiddenCodes` | Codes that must appear at no severity. |
| `totalFindings` | `null`, or the exact total where the FS row fixes it. |
| `verdict` | `{band, acceptable}` per RUBRIC §6 and §5. |

Five rules that make those fields mean one thing each:

1. **Exhaustive at CRITICAL and MAJOR, a lower bound at MINOR.** Bands depend on nothing else
   (RUBRIC §6), so the two severities that decide a verdict are stated completely and the one that
   does not is not. `N-AA` in particular is a judgement about anti-aliasing that no fixture can
   predict, and a fixture that forbade it by omission would be asserting something it does not know.
2. **Sets of distinct codes, never counts.** How many findings one observation yields is an
   implementation choice FS-13 §3 does not make — three moved tokens might be three
   `C-PAGE-BREAK` findings or one. `totalFindings` is stated only where the FS row itself fixes it
   ("Single `C-PAGE-COUNT`", "zero findings").
3. **`forbiddenCodes` names the wrong answers**, not the complement of the code set: the plausible
   misclassifications the row exists to rule out. It is deliberately redundant with the exhaustive
   sets where restating a code is what makes the row's point legible.
4. **The band is derived, not asserted.** Given the two exhaustive sets, RUBRIC §6 fixes the letter
   and RUBRIC §5 fixes `acceptable`. `HarnessFixtureManifestTests` recomputes both from the sets, so
   a fragment cannot state a band its own findings do not produce.
5. **A stated number states the pair's value, not the rule's threshold.** `regionColourError` is
   what the committed bytes carry, with a tolerance; the threshold that turns it into a finding is
   RUBRIC's and lives in the manifest test. Stating the threshold instead would be the same defect
   rule 4 exists to prevent, one field over: RUBRIC §3.2 M4 fires *strictly above* 5.0, so a
   fragment reading "at least 5.0" is satisfiable at exactly 5.0 — where M4 does not fire and the
   exhaustive `majorCodes` beside it is false.
   `A_stated_colour_error_produces_the_finding_its_own_fragment_expects` checks that every value the
   interval admits is above the threshold, and that the two fields agree in both directions.

Fragments are written **from the FS and the RUBRIC**, never from an implementation's output —
originally because there was no implementation, which was the point (DEVELOPMENT §2.2: fixtures
precede the code they exercise), and now because that is what makes them an oracle rather than a
snapshot. Where a value rests on the pair's geometry rather than on a rule, the fixture's README
derives it.

**Since RE-631 every fragment is answered whole.** FS-13 §3 step 6 exists, so a run over each pair
produces the finding set, the band and the acceptance the fragment states, and
`tests/Rendlio.Harness/ScoreDocumentTests` holds all ten against them — the two exhaustive severity
sets, the MINOR lower bound, the forbidden codes, `stepsSkipped`, `pages` and `ssimPerPage`. Before
that each suite could only answer the part of a fragment its own step reached. A fragment is
therefore now the thing that fails when a classification rule moves, which is what it was written to
be: change a rule and read this tree's diff before believing the change.

### Why no text row expects a colour finding

FS-13 §3 step 4 measures a mean CIEDE2000 over **every** probed region, and RUBRIC §2's list of
probed regions opens with "a text region". Five rows here differ inside an oracle text region — the
two drift rows move a column, and number-typo, missing-word and pagebreak-shift change what is drawn
in one — so on the most literal reading of RUBRIC M7 ("colour error > 5.0 over any other probed
region (fills, chart regions)") each of them would raise `M-COLOUR`. All five forbid it. Two
independent reasons, and the first is the FS's own:

1. **FS-13 §Fixtures row 8 fixes band A for a 3.0 pt column drift**, and band A admits no MAJOR
   (RUBRIC §6). A positional-only difference inside a text region therefore does not raise a colour
   finding — if it did, that row's stated band would be unreachable, and with it RUBRIC N2's whole
   MINOR band, since every drift large enough to measure moves ink inside some word box. So M7's
   parenthetical is a scope and not an example list, and the colour rules (M4, M7, N3) are about
   fills, chart regions and CF ranges. Text regions are measured for SSIM and for drift.
2. **Where the row also carries a CRITICAL, RUBRIC §11 rule 1 settles it independently:** several
   rules matching *one* observation record the highest severity only. The missing `South` and the
   colour error over the box it vacated are one observation, not two.

Neither reason is stated in FS-13, which is why all five rows name `M-COLOUR` in `forbiddenCodes`
rather than excluding it by omission: the reading is the fixture's, so it is written where a pipeline
child reads it. It is also filed as a follow-up against FS-13's Open-decisions table.

## 4. `regions.json` — probe regions as fixture data

FS-13 §3 step 4 computes chart and conditional-formatting probe regions by loading the **workbook**
through `Rendlio.Ooxml` + `Rendlio.Layout`. There is no workbook here, so the row that needs a probe
region supplies one directly, through the same seam:

```json
{
  "schemaVersion": 1,
  "units": "points, top-left origin, relative to the page media box",
  "regions": [
    { "page": 1, "kind": "cf", "leftPt": 72.0, "topPt": 240.0, "widthPt": 180.0, "heightPt": 48.0 }
  ]
}
```

`page` is 1-based. `kind` is `cf` or `chart`, matching the two probe kinds step 4 names. Points and
a top-left origin, per FS-00 §6 — a PDF's own origin is bottom-left, and the conversion belongs in
one place rather than in every reader of this file.

**This is a fixture-injection seam and not a substitute for the workbook path.** Deriving probe
regions from `conditionalFormatting/@sqref` through grid metrics and pagination is layout work with
its own child; nothing about it is settled here.
