# `spec/fixtures/HARNESS/` — the differential harness's self-test fixtures

The eleven rows of the **Fixtures** table in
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

`harness-meta-invalid` is the exception: it exercises `harness validate`, not the diff pipeline, so
it holds a corpus tree rather than a pair. Its own README says why.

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
| `regionColourErrorAtLeast` | `null`, or the CIEDE2000 floor the row's finding turns on. |
| `criticalCodes` | The **exhaustive** set of distinct CRITICAL codes. |
| `majorCodes` | The **exhaustive** set of distinct MAJOR codes. |
| `minorCodesAtLeast` | A **lower bound** on the distinct MINOR codes. |
| `forbiddenCodes` | Codes that must appear at no severity. |
| `totalFindings` | `null`, or the exact total where the FS row fixes it. |
| `verdict` | `{band, acceptable}` per RUBRIC §6 and §5. |

Four rules that make those fields mean one thing each:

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

Fragments are written **from the FS and the RUBRIC**, never from an implementation's output — there
is no implementation yet, which is the point (DEVELOPMENT §2.2: fixtures precede the code they
exercise). Where a value rests on the pair's geometry rather than on a rule, the fixture's README
derives it.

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
