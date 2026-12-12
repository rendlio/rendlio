# HARNESS/harness-rebaseline-drift

**Exercises:** §2.4 step 3's oracle-vs-oracle diff — FS-13 §Fixtures row 12.
**Owning FS section:** FS-13 §2.4 (steps 2, 3, 5), §2.3 (baseline trees), §7 (`harness rebaseline`),
`HRN011`; docs/RUBRIC.md §3.2 M1 and §6 for the one changed file's band.
**Feature:** none. FS-13 contributes no `F-*` ids; the deliverable is `H-HARN-oracle-versioning`.

## Intent

FS-13 §2.4 step 3 runs the §3 pipeline **oracle against oracle**: the retiring build's export is the
"oracle" and the new build's export is the "candidate", and every file whose verdict comes out worse
than band A goes to human review. Nothing else in the tree exercises that shape. The ten pairs above
are one document against one document; this row is two **trees** against each other, which is where
three things live that a pair cannot reach:

- the run has **no step 1 at all** — neither side is a render, so no engine is asked for anything;
- the unit of work is a *tree of ids*, so "which files changed" is a question with an answer, and
  `HRN011`'s count is that answer;
- the review list has to contain the changed file **and nothing else**, which is the property a
  single-file fixture cannot state.

## The trees

An oracle root in the FS-13 §1.2 shape, one directory per baseline (§2.3's
`<build>-<channelCode>`), three ids in each, both artefacts of §2.2 rule 3 per id:

```
oracle/
  16.0.19029.20144-MEC/     PUB-0001 PUB-0002 PUB-0003   (.pdf + .oracle.json each)
  16.0.20228.20190-MEC/     PUB-0001 PUB-0002 PUB-0003
```

Every PDF is the shared front page `../README.md` §2 describes — the same one every pair in this
tree is built from — **except `PUB-0002` under the new build**, which is
[`../harness-drift-5pt/`](../harness-drift-5pt/README.md)'s candidate half: the same page with
column 1 drawn 5.0 pt further right.

| | `16.0.19029.20144-MEC` | `16.0.20228.20190-MEC` |
|---|---|---|
| `PUB-0001` | shared front page | byte-identical |
| `PUB-0002` | shared front page | column 1 at 77.0 pt, not 72.0 pt |
| `PUB-0003` | shared front page | byte-identical |

Two builds on **one channel**: §2.4 is about an update the pinned channel published, and a channel
move is a different event (§2.3 keys a tree on both halves). The build numbers are the two FS-13 and
the unpublished oracle-probe record FS-01-open-1-6-7-9 already use as worked examples; neither is the
build of the registered rig, which is `16.0.20326.20144-CC` (`docs/ops/oracle-rig.md` §1), and
neither names a rig at all.

## Why the expected values hold

| fragment field | basis |
|---|---|
| `filesCompared` 3 | Three ids are present in both trees with a readable sidecar naming their own id — which is what makes an id one of a tree's, per §2.2 rule 3. |
| `unpaired` `[]` | Both trees hold all three, so §2.4 step 2's full re-export is complete here. The empty list is the control for the run that is missing one. |
| `reviewRequired` 1 | §2.4 step 3 sends every file worse than band A. `PUB-0001` and `PUB-0003` are byte-identical across the two builds, so their verdict is band A exactly (`../harness-identical-pair/README.md`), and only `PUB-0002` is left. |
| `PUB-0002` `majorCodes` `["M-EDGE-DRIFT"]` | RUBRIC §3.2 M1: 5.0 > 4.0 pt on a column edge line. The derivation is `../harness-drift-5pt/README.md` in full — the cluster, the median, and why the other two columns and all four row lines contribute nothing — and it is not repeated here, because the bytes are that row's. |
| `PUB-0002` `forbiddenCodes` | Row 7's, for row 7's reasons: `N-DRIFT` would double-count one observation (RUBRIC §11 rule 1), `M-ROW-FLOW` is not a horizontal shift, `M-SSIM-FLOOR` is out of reach by row 7's window-count bound, and `M-COLOUR` is scoped to fills, chart and CF regions (`../README.md` §3). |
| `PUB-0002` `band` B | RUBRIC §6: 0 CRITICAL, 1 MAJOR. Derived by the manifest test from the two exhaustive sets above, never read from this cell. |
| `hrn011` | FS-13's own template with `{n}` = 1 and the two build directories. Stated whole rather than as "an HRN011 appears": the count and the review list are two statements of one fact, and a fixture that checked neither against the other would pass with them disagreeing. "1 files" is the template's wording, and the template is the contract. |

### What this row does **not** state

**No `oldBand`/`newBand` pair.** A re-baseline diff runs the pipeline **once** over each id, so a
file has exactly one verdict; the old build measured against itself is band A by construction, and
FS-13 names no other measurement to put beside it. One band per row is therefore the whole of what
§2.4 step 3 produces.

**No classification.** §2.4 step 4's `excel-change` / `rig-fault` columns are emitted empty and this
fixture asserts they are: whether a 5 pt column shift is Excel's own rendering change or a rig fault
is a judgement, and the FS gives the harness no rule to make it with. A fixture that stated one
would be asserting the automation §2.4 step 4 declines to specify.

## Provenance

Synthetic, per FS-13 §Fixtures. Written by
`tests/Rendlio.Harness/HarnessPairs.RebaselinePdfBytes` / `RebaselineSidecar` and rebuilt with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Harness --filter FullyQualifiedName~HarnessFixtureRegeneration
```

`HarnessFixtureRegeneration` holds the committed bytes against that generator, on both an invariant
and a hostile ambient culture; `HarnessFixtureManifestTests` holds the tree shape, the one-file
difference and this fragment; and `RebaselineFixtureTests` in `tests/Rendlio.Harness.Cli.Tests` runs
`harness rebaseline` over the trees and holds the run against the fragment.

**The sidecars are written by the fixture generator and not by `OracleRecord.ToJson`** — a fixture
whose bytes follow the code that reads them cannot falsify it, the rule `MinimalPdf` and `ZipBuilder`
already live by. Their nine fields are §2.2 rule 3's, in the FS's order, two-space indent, LF, one
trailing newline. Of the four digests, one is measured and three are stated, because a prepared tree
has no workbook, no font directory and no desktop behind it:

| field | value |
|---|---|
| `sha256OfPdf` | SHA-256 of the committed PDF beside it. Real, and checkable. |
| `sha256OfInput` | SHA-256 of the UTF-8 bytes of `synthetic workbook for <id>`. |
| `fontListHash` | SHA-256 of the UTF-8 bytes of `harness-fixture font list`. |
| `resolvedPaletteHash` | SHA-256 of the UTF-8 bytes of `harness-fixture palette`. |
| `machine` | `harness-fixture` — not a rig, and not the registered one either: that is `DEV-PC` (`docs/ops/oracle-rig.md` §1). |
| `exportedAtUtc` | Fixed: `2026-03-14T09:00:00Z` and `2026-06-20T09:00:00Z`. This tree contains no clock. |

Each stated digest's input is written above so that it is reproducible rather than plausible: a
hex string nobody can re-derive is indistinguishable from a measurement, and these are not
measurements of anything.
