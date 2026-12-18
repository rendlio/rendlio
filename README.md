# Rendlio Sheets

[![Build status](https://github.com/rendlio/rendlio/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/rendlio/rendlio/actions/workflows/build.yml?query=branch%3Amain)
[![Latest release](https://img.shields.io/github/v/release/rendlio/rendlio)](https://github.com/rendlio/rendlio/releases)
[![NuGet package version](https://img.shields.io/nuget/v/Rendlio.Sheets.Tool)](https://www.nuget.org/packages/Rendlio.Sheets.Tool)
[![Purpose Source registration status](https://api.purposesource.org/badge/repo/R_kgDOWR8Ucg.svg)](https://purposesource.org/registry/repo/R_kgDOWR8Ucg/badge)

**Print-faithful PDF, PDF/A-2b and PNG from Excel workbooks, on your own machines, without Office
or LibreOffice.**

Rendlio Sheets is a native .NET engine and command-line tool that converts `.xlsx` and `.xlsm`
workbooks into PDF, PDF/A-2b and PNG the way Excel would print them. It makes no network calls.
Every conversion can emit a machine-readable **compatibility report** that lists anything the engine
did not reproduce faithfully, down to the sheet, cell and object, so a degraded page is never
silent.

Website: <https://rendlio.com>

<table>
<tr>
<td>

<a href="https://purposesource.org" aria-label="Purpose Source"><picture><source media="(prefers-color-scheme: dark)" srcset="https://purposesource.org/brand/purpose-source-mark-dark.svg"><img src="https://purposesource.org/brand/purpose-source-mark.svg" height="28" align="absmiddle" alt=""></picture></a>&nbsp; **Purpose Source License**

### We want our code to also help those who may never use it.

That's why we chose a licence that supports charities.

Only large companies pay a licence fee. Free for everyone else.

The non-profit [Purpose Source Association](https://purposesource.org) handles all the [billing](https://purposesource.org/pricing?repo=rendlio/rendlio) for us, assumes full legal responsibility for it and distributes the proceeds to [charities](https://purposesource.org/causes). Contributors keep their copyright.

Using this at work? [Check whether your company needs to pay →](https://purposesource.org/for/companies#threshold)<br>
Contributing? [Get certified for your charitable work →](https://purposesource.org/for/contributors)<br>
Maintain a project? [Your code can support charities too →](https://purposesource.org/for/maintainers)

</td>
</tr>
</table>

## Status

Rendlio Sheets **1.0.0** is the first release
([release notes](https://github.com/rendlio/rendlio/releases/tag/v1.0.0)), and the engine is under
active development.

What works in 1.0.0:

- the `rendlio sheets` command line (`convert`, `diagnose`, `fonts`, `version`) with the contract in
  [`docs/FS/FS-10-cli.md`](docs/FS/FS-10-cli.md);
- conversion to PDF, PDF/A-2b and PNG for the first milestone's feature set (M1 in
  [`spec/features.yaml`](spec/features.yaml)): cell values and number formats, styles, borders and
  fills, page setup and print areas, conditional formatting, the common chart types, pictures, and
  text with bundled metric-compatible fonts;
- the compatibility report, validated against
  [`schemas/compat-report.v1.schema.json`](schemas/compat-report.v1.schema.json);
- hostile-file limits (ZIP bombs, oversized parts, timeouts and memory caps) with documented exit codes;
- deterministic output (`--deterministic`), byte-identical across runs.

What does not work yet, or is not built:

- fidelity is still being measured against Excel on a real-world corpus, and not every M1 feature
  meets its bar; anything the engine cannot do is reported rather than guessed;
- formulas are not recalculated: the engine renders the values the workbook already holds (FS-11),
  and `--recalculate=strict-v1` is not available yet. The native library that evaluates
  conditional-formatting formulas ships in the releases, but a plain `dotnet build` does not
  produce it;
- the `Rendlio.Sheets` .NET library API (M4) and the local HTTP service (M5) are specified, not built;
- shapes, text boxes, pie and scatter charts are stretch goals (`M1S`), and more chart types come
  later (`M4`, `M6`);
- macros, external-link refresh and other items marked `OUT` in `spec/features.yaml` are out of scope
  by design.

## Features

- **No Office, no LibreOffice, no network.** One self-contained engine; nothing phones home.
- **Excel's print model:** print areas, print titles, page breaks, scaling, headers and footers,
  merged cells.
- **Number formats** with Excel's rules, including locale tokens and regional profiles.
- **Conditional formatting:** colour scales, data bars, built-in icon sets and rule-based formats.
- **Charts and pictures:** column, bar and line charts with axes, titles, legends and gridlines;
  anchored JPEG and PNG pictures.
- **PDF/A-2b** for archiving, and **PNG** at 96 to 600 dpi.
- **A compatibility report on every run**, with stable feature IDs and warning codes.
- **Deterministic mode** for reproducible output in CI and document pipelines.
- **Bounded resource use:** every limit is configurable (`RENDLIO_MAX_*`) and every breach is a
  documented exit code, never a crash.

## Install

- **.NET global tool**, which needs the [.NET 10 SDK](https://dotnet.microsoft.com/download) or newer:

  ```bash
  dotnet tool install --global Rendlio.Sheets.Tool
  ```

- **Self-contained archives** for Windows x64, Linux x64 and arm64, and macOS arm64, with checksums,
  an SBOM and cosign signatures, on the [latest release](https://github.com/rendlio/rendlio/releases/latest).
- **Container image** (linux/amd64):

  ```bash
  docker run --rm -v "$PWD:/data" ghcr.io/rendlio/sheets sheets convert in.xlsx -o out.pdf
  ```

The [release notes](https://github.com/rendlio/rendlio/releases/tag/v1.0.0) list how to check a
download and the known limits of each.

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
dotnet tool install --global --add-source artifacts/pkg Rendlio.Sheets.Tool
rendlio --version
```

Or run it straight from the source tree with `dotnet run --project src/Rendlio.Cli -c Release -- `
followed by the arguments below.

## Quickstart

```bash
rendlio sheets convert report.xlsx -o report.pdf
rendlio sheets convert book.xlsm -o book.pdf --format pdfa --report report.json
mkdir pages && rendlio sheets convert deck.xlsx -o pages/ --format png --dpi 150
cat in.xlsx | rendlio sheets convert - -o - > out.pdf

rendlio sheets diagnose report.xlsx --report report.json   # report only, nothing rendered
rendlio sheets fonts list                                  # the resolved font table
rendlio sheets version
```

Exit codes: `0` clean, `1` rendered with warnings, `2` unsupported content, `3` invalid input or
usage, `4` resource limit, `5` internal error. Human-readable text goes to stderr; stdout carries
document bytes only under `-o -`. Run `rendlio sheets` with no arguments for the usage text;
[`docs/FS/FS-10-cli.md`](docs/FS/FS-10-cli.md) describes every option.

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

- It works like open source: anyone may use, change and share it under this licence.
- It is free forever for personal use, smaller organizations, non-profits, public schools,
  universities and public bodies in their own work.
- Only large organizations (at least 100 people, or at least USD 1 million in revenue in the last
  completed year) have to support charity: through a published fee for this project, or one annual
  Pass covering all software under this licence. The Purpose Source Association
  (<https://purposesource.org>) handles those contracts and forwards 100% of the net proceeds to the
  listed charities after published, capped costs. Even large organizations may contribute, evaluate
  the software and review its security for free, outside production.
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
