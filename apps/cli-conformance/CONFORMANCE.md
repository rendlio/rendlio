# The contract of the command line

This suite runs a finished `rendlio` binary the way a program would: a command line, two streams, an exit
code, a document and a report. FS-10 is the contract, FS-09 the report; where this page and one of them
disagree, they are right.

```bash
dotnet publish src/Rendlio.Cli -c Release -o artifacts/engine-cli
CLI_UNDER_TEST="$PWD/artifacts/engine-cli/Rendlio.Cli" dotnet test apps/apps.sln -c Release
```

Without `CLI_UNDER_TEST` it takes the build output of `rendlio.sln` in the same configuration.
`.github/workflows/apps-ci.yml` runs it on every change of the engine.

## The command lines

Every run has `RENDLIO_SANDBOX=1` (FS-12 §16).

| | Command line |
|---|---|
| C1 | `rendlio sheets convert {in}.xlsx -o {out}.pdf --deterministic --timeout 60 --max-memory 3072 --report {report}.json` |
| C2 | C1 + `--format pdfa` |
| C3 | `rendlio sheets convert {in}.xlsx -o {folder}/ --format png --dpi 96 --pages {selection} --png-pattern "thumb-{page}.png"` |
| C4 | `rendlio sheets diagnose {in}.xlsx --report {report}.json` |

## What every run is held to

1. A run that read the input writes a report, and the report validates against
   `schemas/compat-report.v1.schema.json`.
2. `result.exitCode` is the exit code of the process, `result.status` is FS-09 §4's word for it, and `mode`
   names the command.
3. stdout is empty. Text for people is on stderr.
4. Exit 3 and above leaves no document behind.

## The rows

| Row | Input | Command line | Exit | Also |
|---|---|---|---|---|
| T1 | `valid.xlsx` | C1 | 0 | no warning above `info`; both sheets named; the hash and the size of the input; the limits echoed as `timeoutSeconds` and `maxMemoryBytes`; the PDF has as many pages as the report says |
| T2 | `valid.xlsx` | C2 | 0 | as T1; the format echoed as `pdfa` |
| T3 | `valid.xlsx` | C1, then C3 for its first three pages | 0 | one PNG for each page, and each decodes |
| T4 | `notazip.xlsx` | C1 | 3 | `invalid-input` |
| T5 | `encrypted.xlsx` | C1 | 3 | `invalid-input` |
| T6 | `renamed.xlsx`, a text document | C1 | 3 | `invalid-input` |
| T7 | `vba.xlsm` | C1 | 0 | the document is written; the macros are reported as `skipped`, with `W1010` (`info`): no page depends on them |
| T11 | `valid.xlsx` | C4 | 0 | `pages.count` 0; no document anywhere; no text of a cell in the report or on stderr |
| T12 | `vba.xlsm` | C4 | 0 | as T7, and no document |
| T13 | an unknown command; no `sheets`; no `-o`; `--recalculate strict-v1` | | 3 | a message on stderr and no report, because the input was never opened |
| T14 | `valid.xlsx` | C1 | 0 | the sandbox does not fail the run |
| T15 | `valid.xlsx` | C1 + `--sheets NoSuchSheet` | 3 | a report is written: the name was looked for in the workbook that was read |
| T16 | `valid.xlsx` | C3 with `--pages 1-99` | 3 | no image; the message names the option and its value |

Row numbers that are missing belonged to a stand-in for the command, which is gone.
