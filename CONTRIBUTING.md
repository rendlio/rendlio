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

**Never claim "tests green" from a bare `dotnet test` alone.** A crashed test host still prints
`Passed!  - Failed: 0, Passed: N, Skipped: 0` for the batches that reported before it died, and the
abort line lands dozens of lines earlier in a twenty-five-assembly log — so a run that lost a whole
assembly reads as green. The suite-wide verdict is two commands, and the second one is the one that
counts:

```bash
rm -rf artifacts/test-results     # dotnet test adds to this directory, it does not clear it
dotnet test rendlio.sln --no-build --logger trx --results-directory artifacts/test-results
dotnet run --project tools/test-gate -- check        # nothing aborted, nothing missing, nothing short
```

Run the second **even when the first exits non-zero** — that is when it has the most to say, because
it names the assembly that aborted or went missing. It cross-checks the run against
`spec/test-assemblies.json`; `tools/test-gate/README.md` has the finding codes and the reproduction.
Removing or skipping a test lowers a floor: refresh it with `test-gate update` from a clean run, in
the same commit.

**`TRN003` / `TRN004` / `TRN005`: re-run the WHOLE solution once, into a fresh directory.** Those
three mean a test host stopped, and it stops inside the test platform's own PDB reader, on a
teardown step whose only consumer is an IDE's gutter — measured, with the trace, in
`tools/test-gate/README.md` §"Why a host stops". Nothing in this tree caused it and the run has no
verdict to give, so take a second one:

```bash
rm -rf artifacts/test-results-retry
dotnet test rendlio.sln --no-build --logger trx --results-directory artifacts/test-results-retry
dotnet run --project tools/test-gate -- check --results artifacts/test-results-retry
```

Once, whole, and somewhere new. **Never re-run just the assembly that died** — the other
twenty-five would still be the failed run's, and dropped into the same directory the two runs
together are `TRN009`. If the retry reddens the same way, it is not the flake — say so and stop.

**A crash code has to be there, and nothing else may be.** `TRN006` alongside one of the three is
the crash-that-lost-tests case and is re-run with them; `TRN006` on its own is not. Anything else in
the log — above all `TRN008` — cancels the re-run even when a `TRN003` is sitting next to it: a
short count and a failing test are facts about the tree, and a run that crashed *and* failed a test
is still a run that failed a test. `build.yml` does this for you in CI, once, under the same rule.

`dotnet format rendlio.sln` (without `--verify-no-changes`) fixes what the gate reports.
The build enforces the code-style analyzers; the format gate additionally enforces the
file-level rules the compiler cannot see — charset (no UTF-8 BOM, `*.sln` excepted),
LF endings, final newline, no trailing whitespace.

Output is always `bin/<Configuration>/<TFM>/`: MSBuild `Platform` is pinned to `AnyCPU`
(`Directory.Build.props`, FS-00 §5), so a project-scoped `dotnet test <project> --no-build`
runs exactly what `dotnet build rendlio.sln` wrote. Never pass `-p:Platform=…` — it overrides
the pin, splits the output tree in two, and a later `--no-build` run then reports a verdict —
green as easily as red — for a stale assembly.

## Platform-sensitivity gate

Every workflow in `.github/workflows/` runs on `ubuntu-latest`; every gate in this project's local
loop runs on Windows; merges are fast-forward pushes. CI's Linux verdict therefore lands *after* `main` has
moved, so green-on-Windows/red-on-ubuntu is invisible to every pre-merge gate we have — that is how
a refusal branch keyed on `Uri.TryCreate("/a/t.png", UriKind.Absolute)`, which is `true` on Unix
and `false` on Windows, rode three consecutive pushes to `main` before `b156759c`. The class runs
the other way too, and there CI is the blind one: `File.Move(overwrite: true)` throws on Windows
only.

**A diff that touches `apps/**` — whose only test lane, `apps-ci`, is Linux-only — or that touches
any API on the platform-sensitivity checklist anywhere in the tree, runs the Linux leg before it is
proposed.** The checklist is `docs/DEVELOPMENT.md` §6.

```bash
pwsh -File tools/linux-gate/linux-gate.ps1 apps   # engine | apps | licence | <path to one project>
```

It builds and tests that scope on Ubuntu in `mcr.microsoft.com/dotnet/sdk:10.0`, from a copy made
inside the container, so a Linux build never lands in the `bin/`/`obj/` tree a later Windows
`bin/`/`obj/` tree a later Windows `--no-build` reads. `tools/linux-gate/README.md` has the rest.

## Definition of done (every PR)

Code + tests + fixture(s) + `spec/features.yaml` entry + report coverage + FS/doc updates + no new analyzer suppressions. PR description links the FS section (e.g. `FS-03 §4.2`) it implements.

## Naming

Product = **Rendlio** everywhere. CLI `rendlio`, NuGet `Rendlio`/`Rendlio.Tool`, Docker `ghcr.io/rendlio/rendlio` (GHCR is the registry of record — FS-00 §2), env `RENDLIO_*`. The old name "SheetRender" must not appear.
