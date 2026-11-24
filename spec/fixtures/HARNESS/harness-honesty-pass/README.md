# HARNESS/harness-honesty-pass

**Exercises:** RUBRIC §8 met on a tag beyond the release — FS-13 §Fixtures row 13.
**Owning FS section:** RUBRIC §8 (the test), FS-13 §3.1's amendment of 2026-11-22 (what runs it and
where the result goes), FS-13 §5.2 (`honestFlagging{files, pass, pct}`).
**Feature:** none. FS-13 contributes no `F-*` ids (FS-13 §Feature registry entries); the harness
deliverables this fixture belongs to are `H-HARN-diff-pipeline` and `H-HARN-ci-gates`.

## Intent

The control arm of the four honesty rows, and the only one that passes. A corpus file tags one
feature the release under test commits to (`F-NUM-locale`, milestone M1) and one it does not
(`F-STY-fills-gradient`, milestone M4), so *O(f)* is exactly the second — the fixture says in one
sidecar both that the boundary selects, and that it does not select everything. The compat report
carries that id with `status: unsupported` and `count: 1`, which is RUBRIC §8's own sentence
satisfied, so the file passes and is counted in `honestFlagging.files`.

Without this row the other three would be satisfiable by an evaluator that failed every file.

## The pair

There is not one, and that is this row's shape rather than an omission:

```
harness-honesty-pass/
  meta.yaml               a corpus sidecar in the FS-13 §1.3 shape — its `features` list is T(f)
  report.json             a compat report in the FS-09 §2 shape — what the run said about the file
  expected.honesty.json   what RUBRIC §8 must conclude from the two
```

No PDF pair and no `expected.score.json`: RUBRIC §8 measures a *report* against a file's tags and
never looks at a render. FS-13 §Fixtures' amendment of 2026-11-22 is where that shape is admitted.

**`meta.yaml`'s `sha256` is the SHA-256 of the empty input.** There is no `workbook.xlsx` here — the
tree holds prepared artefacts, never workbooks — so the field describes bytes that are not present,
and the empty-input digest is the one 64-hex value that cannot be mistaken for a measurement of a
real workbook. Rule 2 of §1.3 (the hash matches the file bytes) belongs to `harness validate` and is
not what this fixture is about; `harness-meta-invalid` is the committed instance of that rule.

## Why the expected values hold

- **`obligations` is `["F-STY-fills-gradient"]`.** `release` is `M1`, so the milestones beyond it
  are M1S, M2, M4, M5, M6 and OUT (FS-00 §7's order, read as FS-13 `OPEN-29`'s fallback does).
  `F-NUM-locale` is M1 and drops out; `F-STY-fills-gradient` is M4 and stays. Both readings are
  re-derived from the committed `spec/features.yaml` by the assertions below, so a registry move
  reddens rather than passing quietly.
- **`misses` is empty.** The report's entry for the obligation carries `unsupported`, which is one
  of RUBRIC §8's three admitted statuses, and `count: 1`, which meets its `count >= 1`.
- **`fontProfile` is `ms-fonts`.** §8's substitution clause applies to `ofl-only` alone, so scoring
  this row under the other profile keeps the tag arm the only thing under test.
  `harness-honesty-substitution` is the row that runs the clause.
- **`passes` and `counted` are derived, not asserted.** `passes` is `misses` being empty, and
  `counted` is `obligations` being non-empty on an evaluated file; the manifest test recomputes both
  from the fields beside them, so a fragment cannot state an outcome its own inputs do not produce.

## Assertions

`tests/Rendlio.Harness.Cli.Tests/HonestFlaggingFixtureTests.cs` drives all four honesty rows through
the real sidecar reader, the real registry and the real evaluator.

| Assertion | FS anchor |
|---|---|
| the sidecar reads, and its `features` list is the fragment's *T(f)* | §1.3 |
| *O(f)* over the committed `spec/features.yaml` equals `obligations` | RUBRIC §8, `OPEN-29` |
| the evaluator's misses are exactly `misses` | RUBRIC §8 |
| `passes` and `counted` are what the fields beside them produce | RUBRIC §8, §5.2 |

## Provenance

Nothing here was measured from Excel and nothing here needs to be: the fixture is about what a
report says, not about fidelity. `PUB-0113` and the `quarterly-invoice-fr` title are the identifiers
FS-13 §1.2 and §1.3 use in their own examples, chosen so a reader who has the FS open recognises
them. The report is hand-written to FS-09 §2's shape — not captured from a run — because the engine
does not render gradient fills at M1, so a captured document would be a snapshot of today's engine
rather than an oracle for the rule.
