# Rendlio Sheets

**Excel-quality XLSX printing for servers. No Office, no LibreOffice.**

Rendlio Sheets is a native, self-contained engine that converts `.xlsx`/`.xlsm` workbooks
into print-faithful **PDF**, archive-grade **PDF/A-2b**, and **PNG** — entirely on
your own machines. It never phones home. Every conversion emits a machine-readable
**compatibility report** that honestly lists anything not rendered faithfully, down
to sheet, cell, and object. No silent approximation, ever.

Rendlio Sheets is a native .NET engine and command-line tool that converts `.xlsx` and `.xlsm`
workbooks into PDF, PDF/A-2b and PNG the way Excel would print them. It makes no network calls.
Every conversion can emit a machine-readable **compatibility report** that lists anything the engine
did not reproduce faithfully, down to the sheet, cell and object, so a degraded page is never
silent.

Website: <https://rendlio.com>

## Status

**Pre-alpha.** The engine alpha (milestone M1) is under construction, targeting end
of October 2026. Nothing here is production-ready yet.

| Milestone | What ships |
|---|---|
| M2 | `rendlio` CLI as a .NET global tool + Docker image; this repository becomes public |
| M4 | `Rendlio.Sheets` NuGet library (net8.0 / net10.0) |
| M5 | Local sidecar HTTP service |

## Quickstart

*(Available from M2 — commands below are the committed CLI contract, `docs/FS/FS-10-cli.md`.)*

```bash
dotnet tool install --global Rendlio.Sheets.Tool

rendlio sheets convert report.xlsx -o report.pdf
rendlio sheets convert book.xlsm -o book.pdf --format pdfa --report report.json
cat in.xlsx | rendlio sheets convert - -o - > out.pdf

# or from the container — the ENTRYPOINT is the bare binary, so the grammar is identical
docker run ghcr.io/rendlio/sheets sheets convert report.xlsx -o report.pdf
```

Exit codes: `0` clean · `1` warnings · `2` unsupported content · `3` invalid
input/usage · `4` resource limit · `5` internal error.

## The compatibility report

Rendlio Sheets' core promise is honesty: anything the engine cannot reproduce faithfully
is reported, with its location and a stable feature ID, in a JSON report validated
against `schemas/compat-report.v1.schema.json`. See `docs/FS/FS-09-compat-report.md`.

## Building from source

```bash
git clone https://github.com/Rendlio/rendlio.git
cd rendlio
dotnet build   # SDK pinned by global.json; warnings are errors
dotnet test
```

## Specifications

This repository is spec-first. Start at `docs/FS/FS-00-architecture.md` — the
normative conventions and the index of all functional specs (FS-01…FS-15).
Feature coverage is tracked in `spec/features.yaml` (the single source of truth
for feature IDs); fixtures live under `spec/fixtures/` and are written **before**
implementation.

## Licence

Rendlio Sheets is licensed under the Purpose Source License 1.0
(`LicenseRef-PurposeSource-1.0`). The full text is in `LICENSE.txt`, unchanged from
<https://purposesource.org/license>. The summary is not the licence: `LICENSE.txt` governs.

Third-party attributions for everything Rendlio Sheets bundles or redistributes,
including the SIL Open Font License texts for the bundled Carlito and Caladea
fonts, are in `NOTICE`.

## Security

See [SECURITY.md](SECURITY.md). Report vulnerabilities to **security@rendlio.com**.
