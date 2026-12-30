# Rendlio Sheets — the `rendlio` command

**PDF, PDF/A-2b and PNG from Excel workbooks. No Office, no LibreOffice.**

Rendlio Sheets converts `.xlsx` and `.xlsm` workbooks into PDF, PDF/A-2b and PNG, entirely on your
own machines. It makes no network calls. It aims to print what Excel prints, and every conversion can
write a machine-readable **compatibility report** that lists what the engine knows it did not
reproduce, down to sheet, cell and object.

How close it is to Excel today: every page of real workbooks is held beside the page Excel prints, and
[data/benchmarks/real-files.md](https://github.com/rendlio/rendlio/blob/main/data/benchmarks/real-files.md)
says how alike they are. In the first corpus run, on 17 September 2026 with version 1.0.0, 153 of 349
public test workbooks came out acceptable against Excel's own print output, and the report was
complete for 94 of the 132 workbooks that needed one
([every workbook's result](https://github.com/rendlio/rendlio/blob/main/data/benchmarks/2026-09-17.json)).

This package installs the `rendlio` command as a .NET global tool. The same binary ships as
the container `ghcr.io/rendlio/sheets` and as self-contained archives on the
[GitHub release](https://github.com/rendlio/rendlio/releases/latest).

## Install

```bash
dotnet tool install --global Rendlio.Sheets.Tool
rendlio --version
```

Requires the .NET 10 SDK or newer.

## Use

```bash
rendlio sheets convert report.xlsx -o report.pdf
rendlio sheets convert book.xlsm -o book.pdf --format pdfa --report report.json
mkdir pages
rendlio sheets convert deck.xlsx -o pages/ --format png --dpi 150
cat in.xlsx | rendlio sheets convert - -o - > out.pdf      # bash; in PowerShell use file paths

rendlio sheets diagnose report.xlsx --report report.json   # report only, nothing rendered
rendlio sheets version
```

Exit codes: `0` done · `1` done with warnings · `2` unsupported content · `3` invalid input or
usage · `4` resource limit · `5` internal error. Human text goes to stderr; stdout carries
document bytes only under `-o -`.

The full command reference is generated from the CLI itself:
<https://rendlio.com/docs/cli>.

## The compatibility report

What the engine knows it did not reproduce is reported, with its location and a stable feature id, in
a JSON document that follows the published schema (`compat-report.v1`). Read the report before you
trust the PDF.

Conditional formatting is drawn: colour scales, data bars, icon sets, sparklines, and the fills, fonts,
borders and number formats that a rule sets. What of it is not drawn, or not exactly, is in the report:
the icon sets of stars, triangles and boxes, rules that look at another sheet, the rules of a pivot table,
a sparkline with an axis or a direction of its own, a gradient that is drawn in strips. The other known
limits are in the [release notes](https://github.com/rendlio/rendlio/releases/latest).

## Licence

Licensed under the Purpose Source License 1.0 (https://purposesource.org/license). You may use,
modify and share it for free, much as under Apache-2.0, and it is free for personal use, smaller
organizations, non-profits, public schools, universities and public bodies. Only large commercial
organizations (at least 100 people, or at least USD 1 million in revenue) need to pay a licence fee
that supports charities: the published fee for this project, or a single fee covering every project
under this licence. The full text, which governs, is the `LICENSE.txt` inside this package.

Built and maintained by **Dimitrie Vatra**. Security reports: **security@rendlio.com**.
