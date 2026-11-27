# LAY/cli-split-sheets

**Exercises:** FS-10 §2's `--split-sheets` — one document per selected sheet, `-o` naming the
directory they go into, one compat report describing the whole set — and its composition with
`--format png`, along with the four pairings §2 refuses.

**Registered under:** `F-LAY-cli-sheet-export` (FS-10). FS-10's Fixtures table names this directory.

**Assertions:** `tests/Rendlio.Cli.Tests/SheetExportFixtureTests.cs`.

## The input is a copy, on purpose

`input.xlsx` is a **byte-for-byte copy of `spec/fixtures/LAY/paper-orientation/input.xlsx`**. It is
not a new workbook, and that is deliberate: this fixture's subject is a *command line* over a
workbook that paginates to several sheets, and `LAY/paper-orientation` is the multi-sheet fixture in
this tree that gives one page per sheet — four sheets, four pages, four different paper sizes. The
same route `PNG/cli-pages` takes for the same reason, and for one more: a fresh workbook would need
an Excel verdict of its own for bytes nothing here is about.

Its `spec/excel-verdicts.json` row **is its own probe of those bytes** rather than a transcription of
the source's, so the two rows carry one `sha256` because the files are identical and not because a
number was copied across.
`SheetExportFixtureRegeneration.The_split_fixture_is_the_byte_for_byte_copy_its_ledger_row_says_it_is`
compares the two files, so regenerating either one alone reds a named test rather than leaving both
ledger rows describing a hash neither file has.

| index | sheet | pages |
|---|---|---|
| 0 | `A4Landscape` | 1 |
| 1 | `UnknownCode` | 1 |
| 2 | `ExplicitDimensions` | 1 |
| 3 | `Default` | 1 |

**What the choice bought.** The four sheets have four different page setups, so the documents a
split writes are genuinely different documents rather than four copies — and the index in each name
is the *workbook's*, which row 3 below is what proves.

## Rows

| # | command line | expected |
|---|---|---|
| 1 | `--split-sheets -o out/` | four files — `input-00-A4Landscape.pdf`, `input-01-UnknownCode.pdf`, `input-02-ExplicitDimensions.pdf`, `input-03-Default.pdf` — and **one** report whose `pages.count` is 4 and whose four `sheets[]` rows each carry their own `output` |
| 2 | *(the same run)* | every `output` is a **file name and not a path**, so two runs into two directories produce identical reports (FS-09 §2) |
| 3 | `--split-sheets --sheets "ExplicitDimensions,Default" -o out/` | two files, named `input-02-…` and `input-03-…` — the **workbook's** index, so a document's name does not move when the selection does |
| 4 | `--split-sheets --format png -o out/` | four PNGs, `{stem}` in the pattern standing for each document's own name — the two flags composing, neither owning the other's naming |
| 5 | `--split-sheets --format png --png-pattern "p{page}.png"` | exit 3 — the pattern names the same file for every document, so each would be written over the last; the message names `{stem}` |
| 6 | `--split-sheets -o -` | exit 3 — one stream cannot carry several documents |
| 7 | `--split-sheets --pages 2` | exit 3 — FS-10 **OPEN-25**: `--pages` selects within *the* document and a split run has none |
| 8 | `--split-sheets --emit-ir ir.json` | exit 3 — one path, N display lists, and neither picking one nor dropping the flag is honest |
| 9 | `--split-sheets` from stdin | exit 3 — no file name for `{stem}`, the refusal ~~OPEN-22~~ already takes for `--png-pattern` |
| 10 | `--split-sheets -o` *a path that is not a directory* | exit 3 before the input is opened, and the message names `--split-sheets` rather than `--format png` |
| 11 | `--split-sheets` where a document fails to write | the directory is left exactly as it was found — FS-12 §10 item 2's all-or-nothing, applied to a set of documents rather than a set of pages |
| 12 | `--split-sheets --deterministic` | the four documents carry **four different** `/ID`s — FS-10 **OPEN-26**'s fallback, which folds each document's file name into the run's own id |

**Row 12 is the row a naive implementation fails silently.** FS-07 §8.2 derives one id per *run*,
and a split run that used it unchanged would write a directory of PDFs an archival consumer cannot
tell apart — no exit code, no warning, nothing in the report.

**Row 10's message matters as much as its exit code.** `-o` names a directory under `--format png`
already (FS-10 **OPEN-21**), and a `--split-sheets` run told about `--format png` would send the
user looking for a flag they did not pass.

## Excel verdict

`opens`, recorded in [`spec/excel-verdicts.json`](../../../excel-verdicts.json) and obtained by
handing the committed bytes to `tools/fixture-verdicts -- probe` (Excel 16.0.20326) — the same
verdict, from the same bytes, as the fixture it copies.

## Regenerating

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Cli.Tests --filter FullyQualifiedName~SheetExportFixtureRegeneration
```

which re-copies the source workbook. Then review the diff, re-probe `spec/excel-verdicts.json` and
commit the bytes.
