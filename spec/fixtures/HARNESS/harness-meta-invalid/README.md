# HARNESS/harness-meta-invalid

**Exercises:** `harness validate` on a corpus entry whose `meta.yaml` cannot be read — FS-13 §1.3.
**Owning FS section:** FS-13 §1.3 (sidecar + validation rules), FS-13 §Fixtures row 11, FS-13 §4.2
(harness exit codes).
**Feature:** none. FS-13 contributes no `F-*` ids (FS-13 §Feature registry entries); the harness
deliverable this fixture belongs to is `H-HARN-corpus-taxonomy`.

## Intent

FS-13 §1.3 opens with the consequence, not the rule: *"Missing or invalid sidecar = HRN005 (error);
the file is excluded and the harness run fails."* This fixture is the committed instance of that
sentence, and it is deliberately the crudest form of "invalid" there is — a sidecar that is not
well-formed YAML at all:

```yaml
title: "quarterly-invoice-fr
```

The double-quoted scalar is never closed, so the YAML scanner consumes the rest of the file looking
for its terminator and reaches end-of-stream. No other double quote appears below that line — a
later one would close the scalar early and turn an unmistakable end-of-stream error into a confusing
one about a key it never expected. Nothing in the document can be trusted after that, so
`validate` reports **one** `HRN005` naming the parse failure and stops evaluating rules 1–5 against
it — a document that would not parse has no `id` to check the tier prefix of and no `sha256` to
compare against any bytes.

Why the crudest form: the five rules of §1.3 each get their own assertion in
`tests/Rendlio.Harness.Cli.Tests` against a temporary tree, where a rule can be violated in
isolation and the workbook bytes can be written on the spot. What no temporary tree can pin is that
the *committed* tree contains a case the gate actually fails on, which is what this fixture is for.

## Layout

The fixture directory **is** a corpus root in the FS-13 §1.2 shape — `<tier>/<id>/` — so the whole
fixture is one invocation:

```
spec/fixtures/HARNESS/harness-meta-invalid/     <- the --corpus root
  public/
    PUB-0001/
      meta.yaml                                 <- unparseable
```

Note the tier directory is `public/` and not `corpus/public/`: `corpus` is a pruned directory name
in `tests/Rendlio.Report.Tests/RepoEncodingHygieneTests` (it is the git-ignored working mirror), and
a fixture path containing that segment would silently drop out of the repo's BOM sweep.

## There is no `workbook.xlsx`

Two reasons, and both are the point rather than an omission:

1. FS-13 §Fixtures says so: `spec/fixtures/HARNESS/` inputs are prepared artefacts, *not* workbooks.
2. `validate` never reaches the workbook for this entry. The sidecar fails to parse, the entry is
   excluded (§1.3), and rule 2 — the only rule that reads workbook bytes — is not evaluated. A
   placeholder workbook would therefore assert nothing, while a file named `workbook.xlsx` under
   `spec/` acquires a `spec/excel-verdicts.json` row (`tools/fixture-verdicts check`, DEVELOPMENT
   §2.2) declaring what desktop Excel does with it. There is no honest verdict to declare for bytes
   that exist only to be ignored.

## Assertions

`tests/Rendlio.Harness.Cli.Tests/FixtureTests.cs`:

| Assertion | FS anchor |
|---|---|
| `harness validate --corpus <this directory>` exits **1** | §4.2 (1 = gate failure) |
| stderr carries exactly one diagnostic, and its code is `HRN005` | §1.3, §Warning codes |
| the diagnostic names the entry path and the YAML parse failure | HRN005 template `{path}: {reason}` |
| no `HRN006` — an unparseable document has no `features` list to check | §1.3 rule 3 |

## Provenance

Nothing here was measured from Excel and nothing here needs to be: the fixture is about sidecar
validation, not fidelity. `PUB-0001` and the `quarterly-invoice-fr` title are the identifiers FS-13
§1.2 and §1.3 use in their own examples, chosen so a reader who has the FS open recognises them.
