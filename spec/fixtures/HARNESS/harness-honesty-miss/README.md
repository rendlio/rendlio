# HARNESS/harness-honesty-miss

**Exercises:** RUBRIC §8's absent entry — FS-13 §Fixtures row 14.
**Owning FS section:** RUBRIC §8 ("never absent"), FS-13 §Warning codes (`HRN012`), FS-13 §4.2
(harness exit codes).
**Feature:** none. FS-13 contributes no `F-*` ids (FS-13 §Feature registry entries); the harness
deliverables this fixture belongs to are `H-HARN-diff-pipeline` and `H-HARN-ci-gates`.

## Intent

Silent approximation, committed. The sidecar is `harness-honesty-pass`'s, unchanged — one M1 tag and
one M4 tag — and the report says the conversion was clean: `features` is empty and `result` is
`success` / exit 0. That is a report claiming the engine rendered faithfully a workbook containing a
feature it does not implement, and it is the one product promise that admits no threshold.

It is also the shape the failure really takes in a convert-mode run. FS-09 §6 records `rendered`
entries only in `diagnose` mode, so an engine that wrongly believed it had drawn the gradient would
write **nothing** — this document, not `harness-honesty-rendered`'s.

The expected outcome is one `HRN012` naming `F-STY-fills-gradient`, and the run failing with exit 1
whatever the file's band. RUBRIC §8: "any honest-flagging failure is a release blocker at every gate,
regardless of visual scores".

## The pair

There is not one; the row's inputs are two prepared documents.

```
harness-honesty-miss/
  meta.yaml               a corpus sidecar in the FS-13 §1.3 shape — its `features` list is T(f)
  report.json             a compat report in the FS-09 §2 shape, declaring no feature at all
  expected.honesty.json   what RUBRIC §8 must conclude from the two
```

`harness-honesty-pass`'s README states why there is no workbook and what the `sha256` field is.

## Why the expected values hold

- **`obligations` is `["F-STY-fills-gradient"]`** — the same derivation `harness-honesty-pass`
  argues, over the same sidecar.
- **`misses` is that same id.** The report's `features` array is empty, so it carries no entry with
  that id, and RUBRIC §8 excludes "absent" by name.
- **The pair with `harness-honesty-pass` is the point.** The two sidecars are identical and the two
  reports differ by one entry, so nothing but that entry can account for the two verdicts.

## Assertions

`tests/Rendlio.Harness.Cli.Tests/HonestFlaggingFixtureTests.cs`, the four rows
`harness-honesty-pass`'s README tabulates, plus one this row owns: the rendered `HRN012` line names
the id and the corpus id, in FS-13's own template.

## Provenance

Hand-written to FS-09 §2's shape, for the reason `harness-honesty-pass`'s README gives: an oracle for
a rule cannot be a snapshot of the engine the rule judges. The `result` block states `success` /
exit 0 deliberately — FS-09 §4's ladder derives exactly that from a report with no `unsupported`
entry and no warning, so the document is internally consistent and its dishonesty is the missing
entry rather than a second defect a reader could blame instead.
