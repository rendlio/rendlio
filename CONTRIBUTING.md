# Contributing to Rendlio

Rendlio is a native `.xlsx`/`.xlsm` → PDF / PDF/A-2b / PNG rendering engine (no Office, no LibreOffice) with a machine-readable compatibility report on every conversion. .NET 10 / C#. Built spec-first.

## Read before coding

1. `docs/FS/FS-00-architecture.md` — pipeline, module map, units, conventions. **Normative.**
2. The FS module you're implementing (`docs/FS/FS-NN-*.md`). The FS text IS the requirement.
3. `docs/DEVELOPMENT.md`: the working rules below in full, including the platform-sensitivity checklist.

## Hard rules

- **Never guess Excel behavior.** If the FS doesn't state a rule, do NOT infer it: add an `OPEN-n` row to the FS module's Open-decisions table with a fixture-discovery task, implement the documented fallback (usually: report `unsupported` + warning), and flag it in the PR. The phrase "as Excel does" is banned in code, comments, and PRs.
- **No silent approximation.** Every deviation from faithful rendering is a `ReportBuilder` entry at the moment of decision (FS-09).
- **No network, no clock, no randomness** in engine code (`src/Rendlio.*`) — analyzer-enforced (RENDLIO001/002). Determinism is a product feature (FS-00 §3 R4).
- **Feature IDs** only via generated `Features.*` constants; new features go in `spec/features.yaml` first.
- **Dependency licences:** MIT/Apache-2.0/BSD/OFL only. Adding a package requires an ADR note in `docs/adr/`.
- **Fixtures before implementation.** Every feature: `spec/fixtures/<AREA>/<name>/` with `input.xlsx`, `README.md`, and golden `expected.ir.json` or targeted assertions. Golden IR uses the canonical serializer only (FS-08 §6).
- Units: points everywhere; top-left origin; colors resolved sRGB before IR. See FS-00 §6 before writing any geometry code.

## Build & test

```bash
dotnet build rendlio.sln -c Release   # warnings are errors
dotnet test rendlio.sln               # unit + fixture tests
dotnet format rendlio.sln --verify-no-changes   # .editorconfig gate; CI blocks on it
```

`dotnet format rendlio.sln` (without `--verify-no-changes`) fixes what the gate reports.
The build enforces the code-style analyzers; the format gate additionally enforces the
file-level rules the compiler cannot see — charset (no UTF-8 BOM, `*.sln` excepted),
LF endings, final newline, no trailing whitespace.

Output is always `bin/<Configuration>/<TFM>/`: MSBuild `Platform` is pinned to `AnyCPU`
(`Directory.Build.props`, FS-00 §5), so a project-scoped `dotnet test <project> --no-build`
runs exactly what `dotnet build rendlio.sln` wrote. Never pass `-p:Platform=…` — it overrides
the pin, splits the output tree in two, and a later `--no-build` run then reports a verdict —
green as easily as red — for a stale assembly.

## Definition of done (every PR)

Code + tests + fixture(s) + `spec/features.yaml` entry + report coverage + FS/doc updates + no new analyzer suppressions. PR description links the FS section (e.g. `FS-03 §4.2`) it implements.

## Naming

Product = **Rendlio** everywhere. CLI `rendlio`, NuGet `Rendlio`/`Rendlio.Tool`, Docker `rendlio/rendlio`, env `RENDLIO_*`. The old name "SheetRender" must not appear.
