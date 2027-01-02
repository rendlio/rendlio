# Rendlio Sheets

[![Build status](https://github.com/rendlio/rendlio/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/rendlio/rendlio/actions/workflows/build.yml?query=branch%3Amain)
[![Latest release](https://img.shields.io/github/v/release/rendlio/rendlio)](https://github.com/rendlio/rendlio/releases)
[![NuGet package version](https://img.shields.io/nuget/v/Rendlio.Sheets.Tool)](https://www.nuget.org/packages/Rendlio.Sheets.Tool)
[![Purpose Source registration status](https://api.purposesource.org/badge/repo/R_kgDOWahvqQ.svg)](https://purposesource.org/registry/repo/R_kgDOWahvqQ/badge)

<!-- Purpose Source README kit: start. Purpose Source's adoption tool changes this part only when a maintainer asks it to; to remove it, delete it down to the end line. ps:v1 kit=card+noname+mark+contributors+maintainers place=auto repo=R_kgDOWahvqQ fp=d545e729 -->
<p>
<a href="https://purposesource.org/registry/repo/R_kgDOWahvqQ"><picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://api.purposesource.org/badge/repo/R_kgDOWahvqQ-license-noname-dark.svg">
  <img src="https://api.purposesource.org/badge/repo/R_kgDOWahvqQ-license-noname.svg" width="440" alt="Purpose Source card for rendlio/rendlio, live from purposesource.org: who may use it free, and where large companies' licence fees go">
</picture></a>
<br>Using this at work? <a href="https://purposesource.org/pricing?repo=rendlio/rendlio">Check whether your company needs to pay →</a>
<br>Contributing? <a href="https://purposesource.org/for/contributors">Get certified for your charitable work →</a>
<br>Maintain a project? <a href="https://purposesource.org/for/maintainers">Your code can support charities too →</a>
</p>
<!-- Purpose Source README kit: end -->

**PDF, PDF/A-2b and PNG from Excel workbooks, on your own machines, without Office or LibreOffice.**

Rendlio Sheets is a .NET engine and command-line tool that converts `.xlsx` and `.xlsm` workbooks
into PDF, PDF/A-2b and PNG. It aims to print what Excel prints, and it is measured against Excel's
own print output. It makes no network calls. Every conversion can write a machine-readable
**compatibility report** that lists what the engine knows it did not reproduce, down to the sheet,
cell and object. The report does not name everything yet; see [Status](#status).

Website: <https://rendlio.com>

## Status

Rendlio Sheets **1.0.2** is the current release
([release notes](https://github.com/rendlio/rendlio/releases/latest)), and the engine is under active
development.

How close it is to Excel today: every page of real workbooks is held beside the page Excel prints, and
[`data/benchmarks/real-files.md`](data/benchmarks/real-files.md) says how alike they are. In the first
corpus run, on 17 September 2026 with version 1.0.0, 153 of 349 public test workbooks came out acceptable,
and the compatibility report was complete for 94 of the 132 workbooks that needed one
([every workbook's result](data/benchmarks/2026-09-17.json); [`docs/RUBRIC.md`](docs/RUBRIC.md) says what
"acceptable" means). Try your own workbooks before you rely on it.

What works in 1.0.2:

- the `rendlio sheets` command line (`convert`, `diagnose`, `fonts`, `version`) with the contract in
  [`docs/FS/FS-10-cli.md`](docs/FS/FS-10-cli.md);
- conversion to PDF, PDF/A-2b and PNG of cell values and number formats, styles, borders and fills,
  page setup and print areas, column, bar and line charts, JPEG and PNG pictures, common shapes and
  text boxes, and text with bundled metric-compatible fonts;
- the compatibility report, validated against
  [`schemas/compat-report.v1.schema.json`](schemas/compat-report.v1.schema.json);
- hostile-file limits (ZIP bombs, oversized parts, timeouts and memory caps) with documented exit codes;
- damaged files (after 1.0.2): every part of a workbook is held against its checksum. If one does not
  match, the pages are still written, the report names the part, and the exit code is 1 or higher;
- deterministic output (`--deterministic`), byte-identical across runs.

What does not work yet, or is not built:

- **1.0.2 does not draw conditional formatting or sparklines.** The current source draws them: colour
  scales, data bars, icon sets, line, column and win/loss sparklines, and the fills, fonts, borders and
  number formats that a rule sets. Still left out are rules that look at another sheet, unless they are
  icon sets, and the report names each;
- **1.0.2 prints the cells of a table without the table's style.** The current source prints them with it, Excel's
  own styles and those of the workbook: the heading, the stripes, the total row, the lines and the bold. Pivot tables
  print with theirs too, with the page breaks and repeated labels their fields ask for, and a pivot chart prints with
  its field buttons;
- **1.0.2 does not draw slicers and timelines.** The current source draws them. Still left out are the
  slicers of a data model and those inside a group, and the report names each;
- EMF and WMF pictures are not drawn; their place stays empty, and the report names them. Embedded
  objects and ActiveX controls nearly always show themselves by such a picture: the current source
  prints the box around it and the ones with another kind of picture, 1.0.2 none of them;
- **1.0.2 leaves out check boxes, option buttons, lists and the other form controls,** which its report
  names, and prints TRUE or FALSE in a cell that shows a check box. The current source draws them, ticked
  or not, with their words and the entry that is chosen, and leaves out what is set not to print. A list
  whose entries a formula finds is drawn empty, and the report names it;
- a mathematical formula in a shape prints as one line of text, with a slash for the fraction bar
  (after 1.0.2), and the report names it;
- **1.0.2 prints no page for a chart sheet,** which is a sheet that holds nothing but a chart. The current
  source prints it, with the chart in the size Excel stored; a shape beside the chart is left out, and the
  report names it;
- right-to-left text, such as Hebrew, is printed left to right; the report names it;
- text in letters that no bundled font has, such as Arabic, Chinese, Japanese and Korean, prints as
  boxes, and so does a number or a date whose format asks for digits or month names in such letters.
  A font of your own that has the letters helps: 1.0.2 uses it only where the workbook names it; after
  1.0.2 it is found in the folder you give with `--fonts-dir`, or on your computer with
  `--use-system-fonts`, whatever the workbook names, and font collections (`.ttc`) are read. The report
  names the font that was used, or the cells with letters that no font has;
- row numbers and column letters are left out where a sheet asks to print them; the report names it;
- **of the charts, 1.0.2 draws only flat column, bar and line charts**, and none of their stacked series,
  second axes and data labels. The current source draws those too, dates to scale, and pie, doughnut, area,
  scatter, radar and stock charts, a 3-D pie as a flat one. Any other kind, such as a bubble, a surface or
  a 3-D column chart, leaves an empty place; trend lines, error bars and a data table are left out of a chart that is
  drawn. The report names all of this. And 1.0.2 draws a chart from the copy of its cells that the file holds beside it,
  so one that openpyxl wrote, without that copy, is an empty frame; the current source reads the cells, as Excel does;
- 1.0.2 does not convert a workbook saved as "Strict Open XML Spreadsheet"; the current source does;
- not everything the first milestone lists (M1 in [`spec/features.yaml`](spec/features.yaml)) meets
  its bar yet; of what is drawn, charts and pictures are the weakest;
- formulas are calculated where the workbook was saved without their results, or does not say which Excel
  calculated them, as programs write it, and only if every one of them can be calculated as Excel does it:
  192 functions so far
  ([`spec/recalc-profile-v1.yaml`](spec/recalc-profile-v1.yaml)). Otherwise the saved results are
  printed, and the report names the formulas (FS-11 §3). After 1.0.2; that release prints saved results
  only;
- a plain `dotnet build` does not produce the native library that calculates the formulas in cells and in
  conditional-formatting rules. The releases carry it. Without it cells without a saved result print
  empty, those rules are not evaluated, and the report says so;
- the `Rendlio.Sheets` .NET library (M4) is not published yet, and the local HTTP service (M5) is
  specified, not built;
- shapes the engine does not know are left out and reported, and more chart types come later (`M4`,
  `M6`);
- macros, external-link refresh and other items marked `OUT` in `spec/features.yaml` are out of scope
  by design.

## Features

- **No Office, no LibreOffice, no network.** One self-contained engine; nothing phones home.
- **Excel's print model:** print areas, print titles, page breaks, scaling, headers and footers,
  merged cells. A sheet that names no paper prints on Letter, or (after 1.0.2) on the paper you name with
  `--default-paper`, for example `a4`.
- **Number formats** with Excel's rules, including locale tokens and regional profiles.
- **Charts and pictures:** column, bar and line charts with axes, titles, legends and gridlines;
  anchored JPEG and PNG pictures.
- **PDF/A-2b** for archiving, and **PNG** at 96 to 600 dpi.
- **A compatibility report on every run**, with stable feature IDs and warning codes.
- **Deterministic mode** for reproducible output in CI and document pipelines.
- **Bounded resource use:** every limit is configurable (`RENDLIO_MAX_*`) and every breach has a
  documented exit code.

## Install

- **.NET global tool**, which needs the [.NET 10 SDK](https://dotnet.microsoft.com/download) or newer:

  ```bash
  dotnet tool install --global Rendlio.Sheets.Tool
  ```

- **Self-contained archives** for Windows x64, Linux x64 and arm64, and macOS arm64, with checksums,
  an SBOM and cosign signatures, on the [latest release](https://github.com/rendlio/rendlio/releases/latest).
- **Container image** (linux/amd64):

  ```bash
  docker run --rm --user "$(id -u):$(id -g)" -v "$PWD:/data" ghcr.io/rendlio/sheets sheets convert in.xlsx -o out.pdf
  ```

  `--user` lets the container write into your folder as you.

The [release notes](https://github.com/rendlio/rendlio/releases/latest) say how to check a download
and what the known limits are.

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download). `global.json` selects the band.

```bash
git clone https://github.com/Rendlio/rendlio.git
cd rendlio
dotnet build rendlio.sln -c Release      # warnings are errors
dotnet test rendlio.sln -c Release --no-build
```

To get a `rendlio` command on your path, pack the CLI and install it as a .NET tool from the local
folder:

```bash
dotnet pack src/Rendlio.Cli -c Release -o artifacts/pkg
dotnet tool install --global --source artifacts/pkg Rendlio.Sheets.Tool
rendlio --version
```

Or run it straight from the source tree with `dotnet run --project src/Rendlio.Cli -c Release -- `
followed by the arguments below.

## Quickstart

```bash
rendlio sheets convert report.xlsx -o report.pdf
rendlio sheets convert book.xlsm -o book.pdf --format pdfa --report report.json
mkdir pages && rendlio sheets convert deck.xlsx -o pages/ --format png --dpi 150
cat in.xlsx | rendlio sheets convert - -o - > out.pdf      # bash; in PowerShell use file paths

rendlio sheets diagnose report.xlsx --report report.json   # the report of a conversion, no document
rendlio sheets fonts list                                  # the resolved font table
rendlio sheets version
```

Exit codes: `0` done, `1` done with warnings, `2` unsupported content, `3` invalid input or usage,
`4` resource limit, `5` internal error. `0` does not prove that nothing is missing: see
[Status](#status) for what the report does not name. Human-readable text goes to stderr; stdout
carries document bytes only under `-o -`. `rendlio sheets convert --help` lists the options;
[`docs/FS/FS-10-cli.md`](docs/FS/FS-10-cli.md) describes every one.

## Documentation

- [`docs/FS/FS-00-architecture.md`](docs/FS/FS-00-architecture.md): architecture, conventions and
  the index of the functional specifications (`docs/FS/`). The specifications are normative.
- [`docs/FS/FS-10-cli.md`](docs/FS/FS-10-cli.md): the command line.
- [`docs/FS/FS-09-compat-report.md`](docs/FS/FS-09-compat-report.md): the compatibility report.
- [`docs/FS/FS-12-security-hostile-files.md`](docs/FS/FS-12-security-hostile-files.md): limits and
  hostile input.
- [`spec/features.yaml`](spec/features.yaml): every feature, its milestone and its fixtures.
- [`docs/adr/`](docs/adr/): architecture decision records, including every dependency choice.
- [`docs/DEVELOPMENT.md`](docs/DEVELOPMENT.md): how the tree is developed and kept consistent.

## Contributing

Contributions are welcome: bug reports with a sample workbook, fixtures, spec corrections and code.
Read [CONTRIBUTING.md](CONTRIBUTING.md) for how to build, test and propose a change, and the
[Code of Conduct](CODE_OF_CONDUCT.md). Questions and bugs go to
[GitHub issues](https://github.com/Rendlio/rendlio/issues).

## Licence

Rendlio Sheets is licensed under the **Purpose Source License 1.0**
(`LicenseRef-PurposeSource-1.0`). The full text is in [`LICENSE.txt`](LICENSE.txt), unchanged from
<https://purposesource.org/license>. In plain words, from the licence's own summary:

- You may use, modify and share it for free, much as under Apache-2.0.
- It is free forever for personal use, smaller organizations, non-profits, public schools,
  universities and public bodies in their own work.
- Only large commercial organizations (at least 100 people, or at least USD 1 million in revenue in
  the last completed year) need to pay a licence fee that supports charities: the published fee for
  this project alone, or a single fee covering every project under this licence. The Purpose Source
  Association (<https://purposesource.org>) handles those contracts and forwards 100% of the net
  proceeds to the listed charities after published, capped costs. Even large organizations may
  contribute, evaluate the software and review its security for free, outside production.
- Authors keep their copyright, and the maintainer keeps control of the project.
- Four years after each part first becomes public under this licence, it is also licensed under
  Apache-2.0.

The summary is not the licence: `LICENSE.txt` governs. The project's copyright notice and the
third-party notices for everything Rendlio Sheets bundles or redistributes, including the SIL Open
Font License texts for the bundled fonts (Carlito, Caladea, Liberation Sans/Serif/Mono, Selawik and
Gelasio), are in [`NOTICE`](NOTICE).

## Security

Please do not report security problems in a public issue. See [SECURITY.md](SECURITY.md), or write
to **security@rendlio.com**.

## Maintainer

Rendlio Sheets is maintained by Dimitrie Vatra, a private individual in Switzerland. Contact:
[GitHub issues](https://github.com/Rendlio/rendlio/issues) or **hello@rendlio.com**.
