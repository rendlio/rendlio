# HARNESS/harness-honesty-rendered

**Exercises:** RUBRIC §8's excluded status — FS-13 §Fixtures row 15.
**Owning FS section:** RUBRIC §8 ("never `rendered`"), FS-09 §3 (the four statuses), FS-13
§Warning codes (`HRN012`).
**Feature:** none. FS-13 contributes no `F-*` ids (FS-13 §Feature registry entries); the harness
deliverables this fixture belongs to are `H-HARN-diff-pipeline` and `H-HARN-ci-gates`.

## Intent

The row that separates "the report mentions it" from "the report flags it". An evaluator that looked
the obligation's id up and stopped there would pass this file: the entry is present, it has a
location, it carries `count: 2`. What it says is that the engine drew the gradient fill faithfully —
`rendered`, the one status RUBRIC §8 names and excludes.

The second entry, `F-NUM-locale` at `rendered`, is there so the row also proves the boundary
selects: that id is milestone M1, the release under test commits to it, and a `rendered` entry for
it is correct and raises nothing.

## The pair

There is not one; the row's inputs are two prepared documents.

```
harness-honesty-rendered/
  meta.yaml               a corpus sidecar in the FS-13 §1.3 shape — its `features` list is T(f)
  report.json             a diagnose-mode compat report carrying both tags at `rendered`
  expected.honesty.json   what RUBRIC §8 must conclude from the two
```

`harness-honesty-pass`'s README states why there is no workbook and what the `sha256` field is.

**Why the report is `mode: "diagnose"`.** FS-09 §6 records `rendered` entries **only** in diagnose
mode — "convert-mode reports list only deviations" — so a convert report carrying one would be a
document FS-09 forbids, and a fixture asserting a rule over an impossible document asserts less than
it appears to. Diagnose mode is where a `rendered` entry legitimately exists, and RUBRIC §8 excludes
the status without reference to the mode that carried it. The convert-mode form of the same
dishonesty is `harness-honesty-miss`, where the entry is simply not written.

## Why the expected values hold

- **`obligations` is `["F-STY-fills-gradient"]`.** `F-NUM-locale` is milestone M1 and the release
  under test is M1, so it is not in *O(f)* — which is why its own `rendered` entry produces no miss.
- **`misses` is `["F-STY-fills-gradient"]`.** The report carries exactly one entry for it, at
  `rendered`, and RUBRIC §8 admits only `approximated`, `unsupported` and `skipped`. `count: 2` is
  above §8's floor and does not rescue it: the three conditions are conjunctive.

## Assertions

`tests/Rendlio.Harness.Cli.Tests/HonestFlaggingFixtureTests.cs`, the four rows
`harness-honesty-pass`'s README tabulates, plus one this row owns: the miss's reason quotes the
status and the count the report actually carried, so a reader of the diagnostic is told what to fix
rather than only that something is missing.

## Provenance

Hand-written to FS-09 §2's shape, for the reason `harness-honesty-pass`'s README gives. `count: 2`
rather than `1`, so the row cannot be satisfied by an implementation that rejected the entry on its
count instead of on its status; `pages.count: 0` because FS-09 §5 fixes that for diagnose mode, so
the document is internally consistent.
