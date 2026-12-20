# Rendlio Sheets — the `rendlio` command

**Excel-quality XLSX printing for servers. No Office, no LibreOffice.**

Rendlio Sheets is a native, self-contained engine that converts `.xlsx`/`.xlsm` workbooks
into print-faithful **PDF**, archive-grade **PDF/A-2b**, and **PNG** — entirely on your
own machines. It never phones home. Every conversion emits a machine-readable
**compatibility report** that lists anything not rendered faithfully, down to sheet,
cell, and object. No silent approximation, ever.

This package installs the `rendlio` command as a .NET global tool. The same binary ships as
the container `ghcr.io/rendlio/sheets` and as self-contained archives on the GitHub
release — one grammar everywhere.

## Install

```bash
dotnet tool install --global Rendlio.Sheets.Tool
rendlio --version
```

Requires the .NET 10 SDK (or a newer major — the tool rolls forward).

## Use

```bash
rendlio sheets convert report.xlsx -o report.pdf
rendlio sheets convert book.xlsm -o book.pdf --format pdfa --report report.json
rendlio sheets convert deck.xlsx -o pages/ --format png --dpi 150
cat in.xlsx | rendlio sheets convert - -o - > out.pdf

rendlio sheets diagnose report.xlsx --report report.json   # report only, nothing rendered
rendlio sheets version
```

Exit codes: `0` clean · `1` warnings · `2` unsupported content · `3` invalid input or
usage · `4` resource limit · `5` internal error. Human text goes to stderr; stdout carries
document bytes only under `-o -`.

The full command reference is generated from the CLI itself:
<https://rendlio.com/docs/cli>.

## The compatibility report

Anything the engine cannot reproduce faithfully is reported, with its location and a stable
feature id, in a JSON document validated against the published schema
(`compat-report.v1`). Read the report before trusting the PDF — that is the point of it.

## Licence

Licensed under the Purpose Source License 1.0 (https://purposesource.org/license). You may use,
modify and share it for free, much as under Apache-2.0, and it is free for personal use, smaller
organizations, non-profits, public schools, universities and public bodies. Only large commercial
organizations (at least 100 people, or at least USD 1 million in revenue) need to pay a licence fee
that supports charities: the published fee for this project, or a single fee covering every project
under this licence. The full text, which governs, is the `LICENSE.txt` inside this package.

Built and maintained by **Dimitrie Vatra**. Security reports: **security@rendlio.com**.
