# `spec/fixtures/HARNESS/` — the differential harness's self-test fixtures

The twenty rows of the **Fixtures** table in
[`docs/FS/FS-13-corpus-oracle-harness.md`](../../../docs/FS/FS-13-corpus-oracle-harness.md), one
directory each. That table is the set: a directory here that the table does not name, or a row the
tree does not have, reds `HarnessFixtureManifestTests` in `tests/Rendlio.Harness`. The count is the
FS table's length and nothing else — `FsRowCount` in that suite is where it is enforced, and this
sentence is the prose beside it.

**Ten pairs** (§2) and **ten rows that are not pairs**, each saying which it is in its own README:
the one **corpus tree** `harness-meta-invalid`; the one pair of **oracle trees**
`harness-rebaseline-drift`; **four honesty rows** (§5) whose inputs are a prepared `meta.yaml` and a
prepared `report.json`; the one **gate-arithmetic row** `harness-baseline-gate`; the one **worked
example** (§6) whose inputs are three prepared `score.json` documents; the one **per-sheet
page-count row** `harness-sheet-pagecount`, whose inputs are a prepared oracle sidecar and a prepared
compat report; and the one **prepared battery run** `harness-battery-aggregate` (§7), whose inputs
are a ledger, a plan, an export document and a per-profile score set.

---

## 1. These are not workbook fixtures, and that is the FS's decision

FS-00 §11 says a fixture directory holds `input.xlsx`, a `README.md` and its expectations. FS-13
§Fixtures overrides that for this one tree: *"inputs are prepared PDF pairs plus an expected
`score.json` fragment, not workbooks."* It is the only sanctioned deviation from the FS-00 shape,
and it follows from what is under test — the differential pipeline of FS-13 §3 takes **two PDFs**
and produces a `score.json`. Feeding it a workbook would mean rendering one first, which is the
engine, not the harness.

FS-13 §Fixtures' two amendments of 2026-11-22 widen the *artefact* and not the rule. RUBRIC §8's
honest-flagging test reads a corpus file's `meta.yaml` and the compat report its run produced, and
neither is a PDF, so the four `harness-honesty-*` rows carry those two documents instead of a pair
(§5). FS-13 §5's export measures nothing at all — its input is what step 6 already wrote — so
`harness-worked-example` carries three prepared `score.json` documents and a sidecar (§6). What every
row here still obeys is the parenthesis's own point — **the inputs are prepared artefacts and never
workbooks**.

Three consequences worth stating so nobody has to rediscover them:

- **No `spec/excel-verdicts.json` rows.** That ledger covers every committed *workbook* under
  `spec/` (`tools/fixture-verdicts`, DEVELOPMENT §2.2). There are no workbooks here.
- **No `spec/features.yaml` entries.** FS-13 contributes no `F-*` ids at all (FS-13 §Feature
  registry entries); its deliverables carry `H-*` ids, and these fixtures belong to
  `H-HARN-diff-pipeline`.
- **`gen-features validate` does not check this tree.** `RegistryValidator` skips the `HARNESS`
  directory before the REG013 area check, and `tools/gen-features/README.md` §7 states it is
  "exempt from fixture checks". Do not add a required-files rule for it: the tool's own
  `AT14_the_harness_tree_is_exempt` pins an *empty* HARNESS fixture directory as valid, and FS-13
  §Fixtures' rows are pinned by the manifest test instead — one place, so the count never has to be
  restated here. The exemption is also what lets four different directory shapes live here at once —
  a required-files rule would have to be right about all four, and would red the three that are not
  pairs.

## 2. What a pair directory holds

```
harness-<row>/
  oracle.pdf            the "Excel" side of the comparison
  candidate.pdf         the "engine" side
  expected.score.json   what FS-13 + docs/RUBRIC.md say the pipeline must conclude
  README.md             intent and provenance: how the pair was made, why the numbers hold
  regions.json          probe regions, on the one row whose metric needs them
```

**Ten rows are not pairs**, and each says why in its own README:

- `harness-meta-invalid` exercises `harness validate`, so it holds a **corpus tree** —
  `public/<id>/meta.yaml` — and no PDF at all.
- `harness-rebaseline-drift` exercises `harness rebaseline`, so it holds **two oracle trees** in the
  FS-13 §1.2 shape (`oracle/<build>-<channelCode>/<id>.pdf` + `<id>.oracle.json`) and an
  `expected.review.json` rather than an `expected.score.json`. FS-13 §2.4 step 3 compares two
  baselines, and a pair of documents cannot state which files of a corpus changed.
- The four `harness-honesty-*` rows exercise RUBRIC §8, which never looks at a render, so each holds
  **two prepared documents** — a `meta.yaml` and a `report.json` — and an `expected.honesty.json`
  rather than an `expected.score.json` (§5).
- `harness-worked-example` exercises FS-13 §5's export, which measures nothing and aggregates what
  step 6 wrote, so it holds **three prepared `score.json` documents** and a sidecar, with an
  `expected.benchmarks.json` (§6).
- `harness-baseline-gate` exercises FS-13 §4.2's gate arithmetic, which compares BANDS, so it holds a
  prepared **baseline, waiver list and score set** and an `expected.gate.json`.
- `harness-sheet-pagecount` exercises §3 step 3's per-sheet half, which reads neither PDF, so it
  holds a prepared **oracle sidecar and compat report** and an `expected.sheetpages.json`.
- `harness-battery-aggregate` exercises §1.8's aggregate, which measures nothing at all, so it holds
  a prepared **battery run** — ledger, plan, export document and per-profile scores — and an
  `expected.battery.json` (§7).

All ten are pinned by `HarnessFixtureManifestTests` in the same place as the ten pairs, and each
has a shape assertion of its own there stating what it is **not** — so nobody "completes" one with a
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

## 5. The honesty rows — `meta.yaml`, `report.json`, `expected.honesty.json`

RUBRIC §8's honest-flagging test is G1's second criterion, and it never looks at a render: it asks
whether the compat report produced for a file flagged every tag whose milestone is beyond the release
under test. FS-13 §3.1's amendment of 2026-11-22 states the rule; `harness score` runs it after step
6. So the four rows that exercise it hold the two documents it reads, and no PDF:

```
harness-honesty-<row>/
  meta.yaml               a corpus sidecar in the FS-13 §1.3 shape — its `features` list is T(f)
  report.json             a compat report in the FS-09 §2 shape — what a run said about that file
  expected.honesty.json   what RUBRIC §8 must conclude from the two
  README.md               intent and provenance: why the report is the document it is
```

The four are a set and are read together: `harness-honesty-pass` is the control that passes,
`-miss` and `-rendered` are the two ways the tag arm fails, and `-substitution` is the `ofl-only`
clause on a file whose tag arm passes. The first three share one sidecar, so the tag arm's three
verdicts differ by the report and by nothing else.

**`meta.yaml`'s `sha256` is the SHA-256 of the empty input** on all four. There is no workbook here
(§1), so the field describes bytes that are not present; the empty-input digest is the one 64-hex
value nobody can mistake for a measurement of a real one. Sidecar rule 2 belongs to
`harness validate` and its committed instance is `harness-meta-invalid`.

Every fragment carries every key. There is no `null`-means-unconstrained convention here: unlike a
`score.json` fragment, each of these fields is fully decided by the two documents beside it.

| key | meaning |
|---|---|
| `schemaVersion` | `1`. |
| `fixtureId` | Must equal the directory name and an FS-13 §Fixtures row. |
| `exercises` | The FS table's **Exercises** cell for that row, verbatim. |
| `release` | RUBRIC §8's release under test, as `spec/harness-config.yaml` pins it. |
| `fontProfile` | The FS-13 §2.5 profile the row is evaluated under; only `ofl-only` runs the substitution clause. |
| `obligations` | *O(f)* — the **exhaustive**, ordinal-ordered set of tags beyond `release`. |
| `misses` | The **exhaustive**, ordered subjects RUBRIC §8 was not satisfied on: a feature id, or `fonts.substitutions[requested=<family>]`. |
| `passes` | Derived: `misses` is empty. |
| `counted` | Derived: `obligations` is non-empty on an evaluated file — FS-13 §5.2's `honestFlagging.files`. |

Two rules, and they are the pair fragments' rules one document over:

1. **Exhaustive, not a lower bound.** RUBRIC §8 is a conjunction over *O(f)* and its corpus-level
   requirement is 100 %, so there is no severity to be lenient about and nothing to leave open. A
   fragment that listed some of its obligations would be satisfiable by an evaluator that missed the
   rest.
2. **`passes` and `counted` are derived, not asserted.** `HonestFlaggingFixtureTests` recomputes both
   from the fields beside them, so a fragment cannot state an outcome its own inputs do not produce —
   the discipline §3 rule 4 applies to a band.

Fragments are written **from RUBRIC §8, FS-13 and FS-09**, never from an implementation's output,
and the reports are hand-written rather than captured: the engine does not implement the M4 feature
these rows tag, so a captured document would be a snapshot of today's engine rather than an oracle
for the rule.

## 6. The worked-example row — `meta.yaml`, three `score.json`, `expected.benchmarks.json`

RUBRIC §10 grades one file four times: once on the measurements it lists, twice more on
counterfactuals, and once over a corpus of 120 files. FS-13 §5's export is the code that has to
reproduce the first three, because it is the thing that turns per-file verdicts into published
numbers — and it measures nothing, so its prepared input is what step 6 already wrote:

```
harness-worked-example/
  meta.yaml                    PUB-0113's sidecar — §10's own tags, all three at milestone M1
  base.score.json              §10's verdict row
  counterfactual-1.score.json  §10 counterfactual 1
  counterfactual-2.score.json  §10 counterfactual 2
  expected.benchmarks.json     the aggregate each must produce, and §10's G1 cardinals
  README.md                    intent and provenance: why each verdict is §6's answer
```

**The three score documents are full FS-13 §3.1 documents, not fragments**, and that is what makes
the row an assertion rather than a restatement: `ScoreSchema` — the post-emit self-check every
`score.json` is held to — recomputes the band and the acceptance from the findings each document
lists, and the export refuses a document whose verdict does not follow from them. So the fixture
states RUBRIC §10's *measurements*, and the code decides what they mean.

The fragment is `expected.benchmarks.json` rather than `expected.score.json` because what this row
expects is an **aggregate**: a fragment named after the wrong document would be read by the wrong
suite, which is the rule `harness-rebaseline-drift`'s `expected.review.json` already states.

| key | meaning |
|---|---|
| `schemaVersion` | `1`. |
| `fixtureId` | Must equal the directory name and an FS-13 §Fixtures row. |
| `exercises` | The FS table's **Exercises** cell for that row, verbatim. |
| `corpusId` | The id the sidecar and all three documents carry — RUBRIC §10's own `PUB-0113`. |
| `fontProfile` | §10's profile: `ms-fonts`. |
| `areas` | The FS-00 §7 areas the sidecar's tags belong to — FS-13 §5.2's `perArea` keys this row lands in. |
| `inG1Denominator` | Whether every tag is at milestone M1 (RUBRIC §7.1). Re-derived from the committed registry. |
| `worlds[]` | One per score document: the file it names, the §10 sentence it is, and the verdict — `band`, `acceptable` and the three counts. |
| `g1` | §10's last paragraph as five numbers: `corpusFiles`, `denominator`, `acceptable`, `pct`, `otherFiles`. |

Three rules:

1. **The numbers are RUBRIC's, and are read back out of it.** `Rubric10WorkedExampleTests` parses
   §10's own G1 sentence and holds `g1` to it, so a rubric edit and a fixture edit have to happen in
   the same change — and neither side can be "corrected" alone.
2. **`worlds` is exhaustive.** Three documents, three §10 verdicts; a fragment listing two would be
   satisfiable by an export that lost a counterfactual.
3. **Nothing here is captured.** §10 is a worked example of the *rules*, so its numbers are the
   rubric's and their source is the document. The two things §10 does not state — which page two of
   the findings sit on, and each finding's free-text `detail` — are the fixture's, and its README
   records both.

## 7. The battery row — a prepared run, and the whole aggregate

FS-13 §1.8's local fidelity battery measures a **fourth population**: local directories of
third-party workbooks with no redistribution licence, or the operator's own private data. Nothing of
it is ever committed — that is the section's whole licence position — so the prepared input for a row
about it is the set of documents an earlier step already wrote:

```
harness-battery-aggregate/
  ledger.tsv              §1.8's ledger — five handles, four ParseOk and one screened out
  plan.json               the population census and the sample's parameters
  export.json             which handles desktop Excel opened
  ms-fonts/BAT-000n/      score.json + report.json for the three that opened
  expected.battery.json   the aggregate §1.8 rule 7 defines over all of the above
  README.md               intent and provenance: why each number is the number it is
```

**There is no workbook here and there must never be one.** `HarnessFixtureManifestTests` asserts the
absence of `*.xlsx` as well as of `*.pdf` for this row alone, because this is the one row whose
subject is a population this repository may not keep: a committed file from it would be a licensing
incident, not a fixture.

**`expected.battery.json` is the whole document, not a fragment.** It carries no `fixtureId` and no
`exercises` cell, which every other expectation in this tree does. That is the row's point rather
than an omission: §1.8 rule 7 defines the aggregate completely from the documents beside it, so there
is no unconstrained field to leave out, and a `fixtureId` key inside it would make the expectation
unequal to any aggregate a real run could produce — which is exactly the comparison the row exists to
make. The row's identity is cross-checked where every row's is, against FS-13 §Fixtures.

Two rules, and they are §3's rules one document over:

1. **Byte for byte, and twice.** The aggregate is a pure function of the prepared documents, so a run
   over this tree writes these bytes and writes them identically on a second run. LF, no BOM, one
   trailing newline, invariant numbers, ordinal ties.
2. **The run id is re-derived, not read.** FS-13 §1.8 rule 5 makes it the first twelve hexadecimal
   characters of SHA-256 over the ledger's `(relativePath, sha256)` rows, and the manifest suite
   recomputes it — so a fixture whose plan and aggregate stated an id its own ledger does not produce
   would redden rather than let an aggregate suite pass over a run that could not exist.
