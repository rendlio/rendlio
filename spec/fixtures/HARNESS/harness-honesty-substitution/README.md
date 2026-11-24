# HARNESS/harness-honesty-substitution

**Exercises:** RUBRIC §8's `ofl-only` clause — FS-13 §Fixtures row 16.
**Owning FS section:** RUBRIC §8 (the clause), FS-13 §2.5 ("absence is an honest-flagging failure"),
FS-06 §1 (the reporting contract the reading rests on), FS-13 `OPEN-30`.
**Feature:** none. FS-13 contributes no `F-*` ids (FS-13 §Feature registry entries); the harness
deliverables this fixture belongs to are `H-HARN-diff-pipeline`, `H-HARN-ci-gates` and
`H-HARN-font-profiles`.

## Intent

The second arm of RUBRIC §8, isolated: *"In the `ofl-only` profile, every substituted font must
additionally appear in `fonts.substitutions`."* The report's tag arm is **correct** — its one
obligation is flagged `unsupported`, count 1, exactly as `harness-honesty-pass` — so the file's
failure can only be the substitution, and a run that reported nothing here would have been reporting
on the wrong arm all along.

The report lists `Aptos Narrow` under `fonts.missing` and declares no substitution for it, while
emitting the `W5001` FS-06 §3 pairs with that family's `missing-default` mapping. It is a document
that says "the font was not available" and does not say what was used instead.

## The pair

There is not one; the row's inputs are two prepared documents.

```
harness-honesty-substitution/
  meta.yaml               a corpus sidecar in the FS-13 §1.3 shape — its `features` list is T(f)
  report.json             an ofl-only convert report: fonts.missing carries a family, fonts.substitutions is empty
  expected.honesty.json   what RUBRIC §8 must conclude from the two
```

`harness-honesty-pass`'s README states why there is no workbook and what the `sha256` field is.

## Why the expected values hold

- **`fontProfile` is `ofl-only`.** The clause is that profile's alone (FS-13 §2.5), and the other
  three rows run under `ms-fonts`, so neither arm can stand in for the other.
- **`misses` is `["fonts.substitutions[requested=Aptos Narrow]"]`** — the record that is absent,
  named rather than paraphrased. FS-13's `HRN012` template has one slot and calls it `{featureId}`,
  because the arm it was written for has one; `OPEN-30` is where a slot of its own would be decided.
- **The reading is `fonts.missing` against `fonts.substitutions`, and it is a documented
  fallback.** Neither RUBRIC §8 nor FS-13 §2.5 says how a reader of a report establishes that a
  substitution happened, and the harness holds no independent list of the families the workbook
  asked for — that is `OPEN-30`. What grounds the reading is FS-06 §1: a family reaches
  `fonts.missing` only when the conversion "resolved it only by step 5/6", which is a resolution
  whose used family differs from the requested one, and the same sentence requires such a resolution
  to append a `fonts.substitutions` row.
- **The `W5001` in `warnings` is context and not the evidence.** FS-06 §3 emits it beside the
  `missing-default` mapping for Aptos Narrow, so a real report of this run would carry it and the
  fixture is honest to include it — but the harness reads the two `fonts` lists and not the warning
  prose. Matching a family out of a message string would put a rule inside a translated sentence.
- **`obligations` is `["F-STY-fills-gradient"]` and it is met**, so `counted` is true and the file
  is inside `honestFlagging.files`: a file can be in §8's counted population and fail on this arm.

## Assertions

`tests/Rendlio.Harness.Cli.Tests/HonestFlaggingFixtureTests.cs`, the four rows
`harness-honesty-pass`'s README tabulates, plus two this row owns: the same report under `ms-fonts`
produces no miss at all, which is what makes the clause profile-scoped rather than universal; and
the miss disappears when a `fonts.substitutions` row for the family is added, which is what makes it
about the absence rather than about the family.

## Provenance

Hand-written to FS-09 §2's shape, for the reason `harness-honesty-pass`'s README gives. `Aptos
Narrow` rather than an invented family, because FS-06 §3's table names it as one of the two with no
metric-compatible open substitute — precisely the case an `ofl-only` run meets, and the case `W5001`
exists for.
