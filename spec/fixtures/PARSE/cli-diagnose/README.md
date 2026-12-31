# PARSE/cli-diagnose

**Exercises:** FS-10 §3's `rendlio sheets diagnose <input>` end to end — the command, the FS-09 §5
diagnose report it produces, and the FS-09 §4 exit code it returns.

**Registered under:** `F-PARSE-diagnose` (FS-09 — "structure-only diagnose mode", M1).

**Expected outcome:** `mode: "diagnose"`, `pages.count: 0`, `rendered` entries present,
at least one `unsupported` entry, **exit 2**, and **no file written anywhere** unless `--report`
names one.

## Intent

The other `PARSE/` fixtures ask what the parse makes of a construct. This one asks what the
**binary** does: that a diagnose run reaches the FS-09 report at all, that the report is the
diagnose shape rather than the convert one, that the run writes no document even into the
directory it was invoked from, and that the exit code is the ladder's rather than a literal.

FS-09 §4 gives diagnose's exit 2 a meaning of its own — "this file contains content Rendlio Sheets
would not fully render" — so the fixture has to contain such content, and FS-09 §3 keeps `rendered`
entries out of a convert-mode report, so it has to contain some of those too. This workbook has
both: three ordinary worksheets read faithfully, a dialog sheet and an Excel 4.0 macro sheet, which
are never rendered (FS-01 §4.9), and a chart sheet with no chart on it, which prints no page (FS-03
§4.3, OPEN-64).

## Provenance

**Byte-for-byte `spec/fixtures/PARSE/workbook-sheets/input.xlsx`** — same SHA-256,
`a256a776387ff3e97a2f812b68671279079efa36392f89350e88c018854f0361`. The bytes are not authored
here and must not be edited here: `CliDiagnoseFixtureTests.The_fixture_is_the_workbook_sheets_bytes`
compares the two files and fails if either moves, which is the signal to re-copy and re-hash rather
than to let the two drift.

Copying rather than pointing the test at the other directory is the fixture tree's own contract:
a fixture is a directory with an `input.xlsx` and a `README.md`
(`docs/FEATURE-REGISTRY-TOOLING.md` §6.5, REG004). `spec/fuzz-seeds/` sets the precedent for the
same bytes appearing under a second path with its own ledger row.

Reusing an already-probed workbook is deliberate and not a convenience: `spec/excel-verdicts.json`
requires an **observed** verdict to name the Excel that observed it (`XLV021`), and no expectation
in this fixture is measured from Excel in the first place — every value asserted below is stated by
FS-09, FS-10 or FS-01. Authoring fresh bytes would have meant either a probe this fixture does not
need or a declaration nobody had measured.

Why *these* bytes, of the workbooks already in the tree: they are the only committed workbook whose
parse alone — no LAYOUT, no EMIT — produces both halves the assertions need. `PARSE/detect-only-parts`
is deliberately free of anything `unsupported` (its own README says so, and its headline assertion is
exit 1); `PARSE/strict-namespace` reaches exit 2 and then stops before walking the workbook, so it has
no `rendered` entries to show; every other `PARSE/` fixture is exit 0 or 1.

## What the workbook holds

Six sheets, from `spec/fixtures/PARSE/workbook-sheets/README.md`:

| index | name | kind | this run reports |
|---|---|---|---|
| 0–2 | `Alpha`, `Beta`, `Gamma` | worksheet | `F-PARSE-worksheet` **rendered** |
| 3 | `Chart` | chartsheet | `F-LAY-chartsheet` **unsupported** (FS-03 §4.3, OPEN-64: no chart, no page) |
| 4 | `Dialog` | dialog sheet | `F-PARSE-workbook` **unsupported** (FS-01 §4.9, OPEN-26) |
| 5 | `Macro4` | macro sheet | `F-PARSE-workbook` **unsupported**, aggregated with `Dialog` |

Plus `F-PARSE-workbook` **rendered** for `xl/workbook.xml` itself, `F-PARSE-diagnose` **rendered**
for the inspection, and `F-REC-stale-detect` **rendered** for the workbook's
`calcPr/@fullCalcOnLoad` (FS-11 §2.3).

**No cell carries any content.** Every sheet part is a stub, which is what lets the privacy half of
the assertions below be about the command rather than about this workbook's luck: the report cannot
contain a cell's contents because there are none. The FS-09 §5 sentinel leak test — a workbook whose
cells hold known strings, asserted absent from the output — is the `PARSE/report-diagnose-privacy`
fixture's, and is not this one.

**The dialog and macro sheets are reported `unsupported` and not `skipped`**, which turns on the
print selection FS-01 §4.9 takes as an input. A diagnose run paginates nothing and so resolves no
selection; it supplies the whole workbook, because nothing was excluded by a `--sheets` this command
does not have and because FS-09 §4 makes diagnose's exit 2 a statement about what the *file*
contains. That reading is **FS-09 OPEN-6**, together with what `sheets[].printed` means before
LAYOUT exists — here, `false` for all six, since none of the three worksheets carries a row and the
chart sheet holds no chart. Its `unsupported` turns on no selection: without a chart FS-03 §4.3 has
nothing to print whichever sheets are chosen.

**`sheets[].hidden` is not part of that question.** FS-09 §2 makes it a fact about the file,
`@state` of `hidden` or `veryHidden`, and a run that paginates nothing can state that outright. So it
reads `true` for `Beta` and `Gamma` and `false` for the other four, which is what a conversion of
these bytes reports too (RE-1489).

## Excel verdict

**Desktop Excel refuses these bytes, by design**, for the two constructs
`spec/fixtures/PARSE/workbook-sheets/README.md` §"Desktop Excel refuses this workbook, by design"
bisected at build 16.0.20326: a chart sheet with no `drawing`, and a macro sheet in a macro-free
package. Both are constructs this fixture is *for*. Recorded in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) as `refuses-by-design`, the one verdict a
README may carry on its own (`tools/fixture-verdicts/README.md` §2).

## Assertions

`tests/Rendlio.Cli.Tests/CliDiagnoseFixtureTests.cs`, driving the command:

1. The fixture's bytes are still `PARSE/workbook-sheets`'.
2. Exit **2**, `result.status = "unsupported-content"`, and `result.exitCode` equal to the process's.
3. `mode` is `"diagnose"` and `pages.count` is `0` (FS-09 §5).
4. `rendered` entries are present (FS-09 §3 shows them in diagnose mode only) — at least
   `F-PARSE-diagnose` and `F-PARSE-worksheet`.
5. The `unsupported` entries are `F-PARSE-workbook`'s, for the dialog and macro sheets, and
   `F-LAY-chartsheet`'s, for the chart sheet, and nothing else.
6. **Nothing is written anywhere**: the whole scratch directory the command runs in is empty
   afterwards, and stays empty when `--report` is not passed.
7. `--report <path>` writes exactly that one file, and it validates against
   `schemas/compat-report.v1.schema.json`.
8. `--report -` puts the same JSON on stderr and creates no file.
9. `-o out.pdf` is refused, exit 3, with FS-10 §3's reason — and writes nothing.
10. No string anywhere in the report or on stderr contains a cell's contents, which for this
    workbook is checkable outright: it has no cells.

## Expectation at this milestone

No `expected.ir.json`: a diagnose run produces no IR, and this fixture's subject is the report.
`convert` has since landed, and over these bytes it does not exit 2: it answers **exit 3** at
FS-10 §2's pre-flight without reading FS-09 §4's ladder, which *Both verbs* below states as this
fixture's design.

## Both verbs

The other verb over these same bytes answers **exit 3**, and that is this fixture's design rather
than FS-09 §4's ladder disagreeing with itself: no sheet here carries printable content — every sheet
part is a stub — so `rendlio sheets convert` is refused by FS-10 §2's pre-flight
(`invalid-input`) without ever reading the ladder, while the diagnose above reads it and finds the
chart, dialog and macro sheets `unsupported`.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` sweeps both verbs over every committed
workbook fixture and asserts that the exit-2 rung agrees; this fixture is one of its stated rows,
where the difference is asserted instead. That sweep is what RE-1458 added after eight
fixtures were found diagnosing **exit 0** against a conversion's **exit 2** with nothing in the tree
to see it.
