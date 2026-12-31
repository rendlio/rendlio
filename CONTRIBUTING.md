# Contributing to Rendlio Sheets

Thank you for taking the time to look at Rendlio Sheets. Bug reports, fixture workbooks, spec
corrections and code are all welcome. This file says how to build and test the tree, the rules every
change follows, and how a change gets in.

- Questions and bug reports: [GitHub issues](https://github.com/Rendlio/rendlio/issues).
- Security problems: **not** in a public issue. See [SECURITY.md](SECURITY.md).
- Anything else: hello@rendlio.com.

Please also read the [Code of Conduct](CODE_OF_CONDUCT.md).

## Licence of contributions

Rendlio Sheets is licensed under the [Purpose Source License 1.0](LICENSE.txt). A contribution is
made under the same licence: by opening a pull request you agree that your change is licensed under
it, exactly as the rest of the tree is (see §11 of the licence).

- **You keep your copyright.** Nothing is assigned to the maintainer or to anyone else.
- **There is no CLA** to sign.
- **DCO sign-off is optional.** If you like, add a `Signed-off-by:` line to your commits
  (`git commit -s`) to certify the [Developer Certificate of Origin](https://developercertificate.org/);
  a change without one is reviewed the same way.
- Only contribute what you have the right to contribute. Never paste, port or paraphrase code from a
  competitor product or from a project whose licence is not permissive (`docs/DEVELOPMENT.md` §5).

## Read before coding

1. `docs/FS/FS-00-architecture.md`: pipeline, module map, units, conventions. **Normative.**
2. The FS module for the area you are changing (`docs/FS/FS-NN-*.md`). The FS text IS the requirement.
3. `docs/DEVELOPMENT.md`: the working rules below in full, including the platform-sensitivity checklist.

Keys such as `RE-1250`, and documents such as FS-16 or MANAGER-TODO that you will not find here, belong
to the maintainer's private planning. You do not need them to contribute.

## Hard rules

- **Never guess Excel behaviour.** If the FS does not state a rule, do NOT infer it: add an `OPEN-n`
  row to the FS module's open-decisions table with a fixture-discovery task, implement the documented
  fallback (usually: report `unsupported` plus a warning), and say so in the PR. The phrase "as Excel
  does" is banned in code, comments and PRs. The issue template "OPEN decision" tracks one.
- **No silent approximation.** Every deviation from faithful rendering is a `ReportBuilder` entry at
  the moment of decision (FS-09).
- **No network, no clock, no randomness** in engine code (`src/Rendlio.*`), enforced by analyzers
  (RENDLIO001/002). Determinism is a product feature (FS-00 §3 R4).
- **Feature IDs** only via the generated `Features.*` constants; a new feature goes into
  `spec/features.yaml` first.
- **Dependency licences:** MIT/Apache-2.0/BSD/OFL, plus CC0-1.0 for public-domain dedications
  (ADR-016) and `Unicode-3.0` for Unicode Character Database data (ADR-017); share-alike such as
  CC-BY-SA is banned like the GPL family. Adding a package, or a vendored file, requires an ADR note in
  `docs/adr/`, and widening the allow-list requires the argument in one too. `tools/licence-gate`
  enforces this in CI.
- **Fixtures before implementation.** Every feature: `spec/fixtures/<AREA>/<name>/` with
  `input.xlsx`, `README.md`, and a golden `expected.ir.json` or targeted assertions. Golden IR uses the
  canonical serializer only (FS-08 §6). Read `spec/fixtures/README.md` first.
- Units: points everywhere; top-left origin; colours resolved to sRGB before the IR. See FS-00 §6
  before writing any geometry code.

## Build & test

You need the .NET SDK that `global.json` selects (10.0.100 or a later 10.0 feature band) and nothing
else for the main solution.

```bash
dotnet build rendlio.sln -c Release   # warnings are errors
dotnet test rendlio.sln               # unit + fixture tests
dotnet format rendlio.sln --verify-no-changes   # .editorconfig gate; CI blocks on it
```

**Likeness to Excel.** Every change is held against Excel's own PDFs of fifteen workbooks and of twenty-one hard ones,
which have a number of their own, page by page, and is red when a page is worse than `data/benchmarks/real-files.md` says. The same on your computer, without an
Excel: `tools/real-workbooks/README.md`, "Without Excel". A change that moves pages names the average before and
after and every workbook that falls, in its description and in its commit's message. It commits nothing in
`data/benchmarks/`: those tables are written from `main`, once a day.

**SDK band.** `global.json` (`10.0.100`, `rollForward: latestFeature`) resolves to the newest 10.0.x
feature band installed on the machine. SDK 10.0.3xx reports CA1825 on the test projects' collection
expressions, while 10.0.2xx and 10.0.4xx build the same sources clean; treat that as a toolchain
artefact, not a defect, and build under 10.0.2xx or 10.0.4xx. The analyzer block in
`Directory.Build.props` is NORMATIVE (FS-00), so do not change sources or analyzer settings for it.

**Never claim "tests green" from a bare `dotnet test` alone.** A crashed test host still prints
`Passed!  - Failed: 0, Passed: N, Skipped: 0` for the batches that reported before it died, so a run
that lost a whole assembly reads as green. The suite-wide verdict is these commands, and the last one
is the one that counts:

```bash
rm -rf artifacts/test-results     # dotnet test adds to this directory, it does not clear it
dotnet run --project tools/test-gate -- space        # the volume has room to record the run
dotnet test rendlio.sln --no-build --logger trx --results-directory artifacts/test-results
dotnet run --project tools/test-gate -- check        # nothing aborted, nothing missing, nothing short
```

Run `check` **even when `dotnet test` exits non-zero**: that is when it has the most to say, because
it names the assembly that aborted or went missing. It cross-checks the run against
`spec/test-assemblies.json`; `tools/test-gate/README.md` has the finding codes. Removing or skipping
a test lowers a floor: refresh it with `test-gate update` from a clean run, in the same commit.

**`space` is the free-space precondition** (`TRN012`), and `check` applies the same one. A full
volume does not announce itself: it truncates a TRX (`TRN002`), loses one entirely (`TRN005`) or
stops a host short (`TRN006`), and all three read as facts about the tree. `TRN012` names the
machine instead, and it cancels the re-run below. Reclaim space and start again. `--min-free-mb 0`
switches the floor off for reading an archived results directory.

**`TRN003` / `TRN004` / `TRN005`: re-run the WHOLE solution once, into a fresh directory.** Those
three mean a test host stopped inside the test platform's own PDB reader (measured, with the trace,
in `tools/test-gate/README.md` §"Why a host stops"). The run has no verdict to give, so take a second
one:

```bash
rm -rf artifacts/test-results-retry
dotnet test rendlio.sln --no-build --logger trx --results-directory artifacts/test-results-retry
dotnet run --project tools/test-gate -- check --results artifacts/test-results-retry
```

Once, whole, and somewhere new. **Never re-run just the assembly that died**: dropped into the same
directory, the two runs together are `TRN009`. If the retry reddens the same way, it is not the
flake. `TRN006` alongside one of the three is re-run with them; `TRN006` on its own is not. Anything
else in the log, above all `TRN008` and `TRN012`, cancels the re-run. `build.yml` does this in CI,
once, under the same rule.

`dotnet format rendlio.sln` (without `--verify-no-changes`) fixes what the format gate reports. The
build enforces the code-style analyzers; the format gate also enforces the file-level rules the
compiler cannot see: charset (no UTF-8 BOM, `*.sln` excepted), LF endings, final newline, no trailing
whitespace.

Output is always `bin/<Configuration>/<TFM>/`: MSBuild `Platform` is pinned to `AnyCPU`
(`Directory.Build.props`, FS-00 §5), so a project-scoped `dotnet test <project> --no-build` runs
exactly what `dotnet build rendlio.sln` wrote. Never pass `-p:Platform=…`: it splits the output tree
in two, and a later `--no-build` run then reports a verdict for a stale assembly.

### The native lane

The Rust sources of the formula-engine shim live at `native/rendlio-recalc-shim/` (FS-11 §5.1,
ADR-019), outside `rendlio.sln`, built by `cargo` and never by MSBuild:

```bash
pwsh -File tools/recalc-shim/build.ps1          # add -Check for cargo fmt + clippy + test
```

It builds inside a pinned `rust:` container from a copy, so no local Rust toolchain is needed, and
writes `artifacts/native/<rid>/` (git-ignored), which `src/Rendlio.Recalc/Rendlio.Recalc.csproj`
globs into `runtimes/<rid>/native/`. **The absent case is the normal one:** a fresh checkout has no
`artifacts/native/`, `dotnet build` is clean, and the managed side degrades (FS-11 §2.7(g)). No work
on this tree needs a Rust build unless it is work on the shim.

The tests that P/Invoke the library are `native/tests/Rendlio.Recalc.Native.Tests/` under
`native/native.sln`, deliberately **outside** `rendlio.sln`. They **fail rather than skip** without
the native library, so they run only in their own lane:

```bash
pwsh -File tools/recalc-shim/build.ps1 && dotnet test native/native.sln
dotnet format native/native.sln --verify-no-changes
```

If your change does not touch `native/`, `src/Rendlio.Recalc/` or the shim's P/Invoke surface, this
lane is not yours and `dotnet test rendlio.sln` is the whole of your suite obligation. The lane's
Linux leg is `pwsh -File tools/linux-gate/linux-gate.ps1 native`, after `build.ps1 -Rid linux-x64`.

## Platform-sensitivity gate

Every workflow in `.github/workflows/` that builds or tests managed code runs on `ubuntu-latest`
(`release.yml`'s `native-shim` matrix builds each shipping RID's library on that RID's own operating
system, and builds nothing managed). Much local development happens on Windows, and CI's Linux
verdict lands *after* a change is on `main`, so green-on-Windows/red-on-Linux is invisible to every
local gate. The class runs both ways: `Uri.TryCreate("/a/t.png", UriKind.Absolute)` is `true` on
Unix and `false` on Windows, and `File.Move(overwrite: true)` behaves differently on the two.

**A change that touches `apps/**`, whose only test lane, `apps-ci`, is Linux-only, or that touches
any API on the platform-sensitivity checklist anywhere in the tree, runs the Linux leg before it is
proposed.** The checklist is `docs/DEVELOPMENT.md` §6.

```bash
pwsh -File tools/linux-gate/linux-gate.ps1 apps   # engine | apps | native | <path to one project>
```

It builds and tests that scope on Ubuntu in `mcr.microsoft.com/dotnet/sdk:10.0`, from a copy made
inside the container, so a Linux build never lands in the `bin/`/`obj/` tree a later Windows
`--no-build` reads. `tools/linux-gate/README.md` has the rest.

## Proposing a change

1. **Open an issue first** for anything larger than a small fix, so the approach can be agreed before
   you spend time on it. For unspecified Excel behaviour, use the "OPEN decision" issue template.
2. **Fork, branch, and keep the change focused** on one FS section where you can.
3. **Definition of done (every PR):** code + tests + fixture(s) + `spec/features.yaml` entry + report
   coverage + FS/doc updates + no new analyzer suppressions. The PR description links the FS section
   it implements (for example `FS-03 §4.2`). The pull request template lists the checks.
4. **Run the gates above** (build, the test-gate verdict, the format gate, and the Linux leg where it
   applies) and say in the PR what you ran.
5. CI runs on your pull request without any secret. A maintainer reviews; changes may be asked for.

## Naming

**Brand = Rendlio. Product = Rendlio Sheets.** "Rendlio" alone is the family umbrella and is never a
product name in new copy, spec text, package metadata, warning strings or legal text.

Display strings: product name **Rendlio Sheets** (README, engine warning prose, compat-report
`engine.name`, PDF Producer/Creator, release titles).

Machine identifiers, never mixed with display strings: product id `sheets`. `suite` is reserved for a
future bundle and has no rows anywhere.

CLI `rendlio`, grammar `rendlio sheets <verb>` (convert, diagnose, fonts, version) with
`rendlio --version` still top-level, NuGet `Rendlio.Sheets`/`Rendlio.Sheets.Tool`,
Docker `ghcr.io/rendlio/sheets` (GHCR is the registry of record, FS-00 §2), env `RENDLIO_*`. The container
ENTRYPOINT is the bare binary, so the documented invocation carries the segment too:
`docker run ghcr.io/rendlio/sheets sheets convert in.xlsx -o out.pdf`.

Unchanged, and not to be renamed: C# namespaces `Rendlio.*` (the bare `Rendlio` namespace stays
empty), csproj/solution/assembly names, analyzer ids `RENDLIO001..`, the CLI binary name `rendlio`,
`~/.rendlio/`, `/opt/rendlio`, the GitHub repository `Rendlio/rendlio`, rendlio.com/rendlio.org,
schema `$id` URLs, archive names `rendlio-<ver>-<rid>`.

Banned as product names anywhere, including comments and test names: the old working name
**"SheetRender"**, and the rejected coinages **"Cells"** and **"Spreadsheet"**.
