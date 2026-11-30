# HARNESS/harness-baseline-gate

**Exercises:** §4.2's gate arithmetic over a prepared baseline, waiver list and score set — FS-13
§Fixtures row 17.
**Owning FS section:** FS-13 §4.2 rules 2–4 (the comparison, the waiver clause and the ratchet),
RUBRIC §6 (the bands the comparison is over), FS-13 §4.1 rule 2 (which runs the same arithmetic).
**Feature:** none. FS-13 contributes no `F-*` ids (FS-13 §Feature registry entries); the harness
deliverable this fixture belongs to is `H-HARN-ci-gates`.

## Intent

FS-13 §4.2's comparison is the one part of the gate that will decide whether `main` is open on the
day the corpus first produces bands, and it is the part no other fixture reaches: the ten pairs are
about §3's pipeline, `harness-meta-invalid` is about §1.3 and the four `harness-honesty-*` rows are
about RUBRIC §8. This row is the committed statement of what rules 2–4 conclude, for a score set
holding every shape those rules name at once.

`NightlyGateTests` covers the same rules one at a time and over a wider spread of inputs. This is the
*table-is-minimum* half: a committed document a reviewer can read against the FS, over a set where
the shapes interact — a waived regression and an expired one on the same file, an improvement and a
regression in the same run, a rubric bump beside both.

## The tree

There is no pair, and that is this row's shape rather than an omission:

```
harness-baseline-gate/
  corpus-baseline.json    a baseline in the spec/corpus-baseline.json shape — five recorded rows
  corpus-waivers.yaml     two waivers in the spec/corpus-waivers.yaml shape, one live, one lapsed
  measured.json           the score set a run is pretending to have produced, plus its rubric
                          version and the UTC day it ran on
  expected.gate.json      what FS-13 §4.2 must conclude from the three
```

No PDF and no `expected.score.json`: §4.2 compares BANDS, and a band is a letter and a count by the
time this arithmetic sees it. `harness-meta-invalid` (a corpus tree), `harness-rebaseline-drift`
(two oracle trees) and the four honesty rows (a sidecar and a report) are the other rows of that
kind — FS-13 §Fixtures' amendment of 2026-11-22 is where the shape is admitted, and the rule every
one of them obeys is that **the inputs are prepared artefacts and never workbooks**.

## The six rows, and why each concludes what it does

`asOf` is `2026-06-15`; the run's rubric version is `1.0.0`.

| file | profile | recorded | measured | conclusion | why |
|---|---|---|---|---|---|
| PUB-0001 | ms-fonts | A (0) @1.0.0 | C (0) | `Regressed`, waived | A→C is a multi-letter worsening (RUBRIC §6). The live waiver suppresses the failure and nothing else |
| PUB-0001 | ofl-only | A (0) @1.0.0 | B (0) | `Regressed` | A→B. Its waiver expired on 2026-05-31, so §4.2 rule 3's "expired waivers fail the run again" applies |
| PUB-0002 | ms-fonts | D (1) @1.0.0 | D (3) | `Regressed` | The letter cannot get worse. Two more CRITICALs is rule 3's second disjunct — FS-13 `OPEN-31` |
| PUB-0002 | ofl-only | C (0) @1.0.0 | A (0) | `Improved` | Rule 4's ratchet writes the measured band through |
| PUB-0003 | ms-fonts | A (0) @**0.9.0** | D (2) | `RubricChanged` | Rule 2 keys on the rubric version, so this row is not comparable. **Not a regression**, despite A→D |
| PUB-0003 | ofl-only | — | B (0) | `Introduced` | The baseline has no row. This is the populate path, and it fails nothing |

**The one row worth reading twice is PUB-0003 / ms-fonts.** A→D is the worst movement in the table
and the gate must not report it, because the two letters were computed under two documents. A gate
that compared them would fail the whole corpus on the day a rubric version moves, caused by the
move — which is exactly the failure that would make everyone stop trusting the gate.

## Why the expected values hold

- **`diagnostics` is three lines and not five.** Rows are visited ordinal by `(fileId, profile)`, so
  the order is fixed. PUB-0001/ms-fonts is waived and produces none — a waiver is not a downgraded
  diagnostic, it is a signed decision that the movement does not fail the run. PUB-0001/ofl-only
  produces the `HRN017` *and* the `HRN019` that explains why a run which was green last month is red
  today. PUB-0002/ms-fonts produces the `HRN017`. The improvement, the rubric bump and the new file
  produce nothing.
- **No fourth `HRN019`.** The lapsed-waiver sweep at the end reports every expired waiver that is
  *not* already attached to a regression, so the one above is not reported twice — and the live
  waiver is not reported at all.
- **`baselineAfter` moves two rows and leaves three alone.** PUB-0002/ofl-only is the improvement;
  PUB-0003/ms-fonts is re-recorded under `1.0.0` because the row it replaces was not comparable;
  PUB-0003/ofl-only is added. The three regressions — waived or not — keep their recorded bands. A
  regression that ratcheted the baseline down would fail once and pass forever after, and a waived
  one that did so would turn a dated suspension into a permanent re-baseline.
- **`failed` is `true` on two rows out of six.** §4.2 rule 3 has no threshold: one unwaived
  regression fails the nightly.

## Assertions

`tests/Rendlio.Harness.Cli.Tests/BaselineGateFixtureTests.cs` reads the three inputs through the real
readers — `BandBaseline`, `RegressionWaivers` — and runs the real `NightlyGate`, then compares every
field of the fragment. Nothing here is hand-checked against a transcription.

| Assertion | FS anchor |
|---|---|
| the prepared baseline and waivers read clean under the committed readers | §4.2 rules 2–3 |
| each row's movement and waived flag are the fragment's | §4.2 rules 2–3 |
| the six counts and the run's verdict are the fragment's | §4.2 rules 3–4 |
| the diagnostics are the fragment's, line for line and in order | §Warning codes |
| the baseline the ratchet leaves is the fragment's, row for row | §4.2 rule 4 |

## Provenance

Nothing here was measured, and nothing here could be: no corpus file has ever been scored, because
the `ms-fonts` font profile is unregistered and FS-13 §2.5 lets nothing be scored under a profile
that is not a verified closed set. Until 2026-11-27 RUBRIC §12's blank signature rows forbade it
outright as well, and the oracle build was unpinned besides; §12 was signed and the rig commissioned
on that date (RE-1144, RE-1143) and the fact is unchanged, which
is why this fixture is unchanged. Every band in the two documents is chosen to place one
shape of §4.2 rule 3 in front of the arithmetic. `PUB-0001` and `PUB-0113`-style ids are FS-13's own
example ids (§1.2, §1.3), chosen so a reader with the FS open recognises them.
