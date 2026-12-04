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

1. `docs/FS/FS-00-architecture.md` — pipeline, module map, units, conventions. **Normative.**
2. The FS module you're implementing (`docs/FS/FS-NN-*.md`). The FS text IS the requirement.
3. `docs/DEVELOPMENT.md`: the working rules below in full, including the platform-sensitivity checklist.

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

```bash
dotnet build rendlio.sln -c Release   # warnings are errors
dotnet test rendlio.sln               # unit + fixture tests
dotnet format rendlio.sln --verify-no-changes   # .editorconfig gate; CI blocks on it
```

**SDK band — note of 2026-11-17.** `global.json` (`10.0.100`, `rollForward: latestFeature`) resolves to
the **newest 10.0.x feature band installed** on the machine, not to a pinned band — CI resolves the
same file to 10.0.4xx. SDK 10.0.3xx reports CA1825 on the test projects' collection expressions
(`TheoryData<string> data = [];` and the like — 34 sites across the test projects), while 10.0.2xx and
10.0.4xx build the same sources clean; treat that as a toolchain artefact, not a defect. Build locally
under 10.0.2xx or 10.0.4xx (install one, or build from a directory whose `global.json` pins it) and
change neither the sources nor the analyzer settings for it — the analyzer block in
`Directory.Build.props` is NORMATIVE (FS-00), so a real pin is an FS-00 decision deferred to its own
change window.

**Never claim "tests green" from a bare `dotnet test` alone.** A crashed test host still prints
`Passed!  - Failed: 0, Passed: N, Skipped: 0` for the batches that reported before it died, and the
abort line lands dozens of lines earlier in a twenty-five-assembly log — so a run that lost a whole
assembly reads as green. The suite-wide verdict is two commands, and the second one is the one that
counts:

```bash
rm -rf artifacts/test-results     # dotnet test adds to this directory, it does not clear it
dotnet run --project tools/test-gate -- space        # the volume has room to record the run
dotnet test rendlio.sln --no-build --logger trx --results-directory artifacts/test-results
dotnet run --project tools/test-gate -- check        # nothing aborted, nothing missing, nothing short
```

Run `check` **even when `dotnet test` exits non-zero** — that is when it has the most to say, because
it names the assembly that aborted or went missing. It cross-checks the run against
`spec/test-assemblies.json`; `tools/test-gate/README.md` has the finding codes and the reproduction.
Removing or skipping a test lowers a floor: refresh it with `test-gate update` from a clean run, in
the same commit.

**`space` is the free-space precondition** (`TRN012`, RE-1150), and `check` applies the same one —
`space` only asks it before the twenty minutes rather than after. `C:` on this box has been measured
at *exactly* zero bytes free mid-gate, recovering minutes later with nothing deleted, and a full
volume does not announce itself: it truncates a TRX (`TRN002`), loses one entirely (`TRN005`) or
stops a host short (`TRN006`), and all three read as facts about the tree. `TRN012` is the one code
that names the box, and it **cancels the re-run below** — a retry writes a second whole results
directory to the volume that just said it has no room for the first. Reclaim space and start again;
do not re-run into it. `--min-free-mb 0` switches the floor off for reading an archived results
directory on a box whose free space says nothing about the run that produced it.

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
the log — above all `TRN008` and `TRN012` — cancels the re-run even when a `TRN003` is sitting next
to it: a short count and a failing test are facts about the tree, and a run that crashed *and*
failed a test is still a run that failed a test. `TRN012` cancels it for the opposite reason — the
fault is the box, and asking a full volume a second time is the wrong direction, not just a wasted
one. `build.yml` does this for you in CI, once, under the same rule.

`dotnet format rendlio.sln` (without `--verify-no-changes`) fixes what the gate reports.
The build enforces the code-style analyzers; the format gate additionally enforces the
file-level rules the compiler cannot see — charset (no UTF-8 BOM, `*.sln` excepted),
LF endings, final newline, no trailing whitespace.

Output is always `bin/<Configuration>/<TFM>/`: MSBuild `Platform` is pinned to `AnyCPU`
(`Directory.Build.props`, FS-00 §5), so a project-scoped `dotnet test <project> --no-build`
runs exactly what `dotnet build rendlio.sln` wrote. Never pass `-p:Platform=…` — it overrides
the pin, splits the output tree in two, and a later `--no-build` run then reports a verdict —
green as easily as red — for a stale assembly.

**The native lane is a FOURTH lane, and `dotnet test rendlio.sln` does not run it.** The Rust
sources of the shipped formula-engine shim live at `native/rendlio-recalc-shim/` (FS-11 §5.1,
ADR-019) — one top-level directory, outside `rendlio.sln`, built by `cargo` and never by MSBuild.
Build it on this box with:

```bash
pwsh -File tools/recalc-shim/build.ps1          # add -Check for cargo fmt + clippy + test
```

It builds inside a pinned `rust:` container from a copy, so no local Rust toolchain is needed, and
writes `artifacts/native/<rid>/` (git-ignored), which `src/Rendlio.Recalc/Rendlio.Recalc.csproj`
globs into `runtimes/<rid>/native/`. **The absent case is the normal one:** a fresh checkout has no
`artifacts/native/`, `dotnet build` is clean, and the managed side degrades (FS-11 §2.7(g)). No work
on this tree needs a Rust build unless it is work on the shim.

The tests that P/Invoke the library are `native/tests/Rendlio.Recalc.Native.Tests/` under
`native/native.sln`, and they are deliberately **outside** `rendlio.sln`, with no row in
`spec/test-assemblies.json` and no `tools/test-gate` entry. They **fail rather than skip** without
the native library — correct inside a lane whose own gate builds it first, and the reason the lane
exists at all: the solution-wide verdict above is mandatory on every change, so an assembly inside
`rendlio.sln` that failed without a Rust build would put a container build in front of every change
in the tree, whatever it touched. The one command that runs the lane is its own:

```bash
pwsh -File tools/recalc-shim/build.ps1 && dotnet test native/native.sln
```

The lane carries its own **format** gate too, because `dotnet format rendlio.sln
--verify-no-changes` cannot reach a project outside that solution — the same answer
`apps-ci.yml` gives for its two lanes, in the lane's own job:

```bash
dotnet format native/native.sln --verify-no-changes
```

Who runs it: RE-1153 phases 2a-ii, 3e and 3f. Nothing else — if your change does not touch
`native/`, `src/Rendlio.Recalc/` or the shim's P/Invoke surface, this lane is not yours and
`dotnet test rendlio.sln` remains the whole of your suite obligation.

The lane's Linux leg is `pwsh -File tools/linux-gate/linux-gate.ps1 native`, and it needs the
linux-x64 library first (`build.ps1 -Rid linux-x64`): the SDK container has no Rust toolchain, so
`run-inside.sh` stages `artifacts/native/` into the copy for that scope and for no other.

## Platform-sensitivity gate

Every workflow in `.github/workflows/` that builds or tests managed code runs on `ubuntu-latest`
(`release.yml`'s `native-shim` matrix builds each shipping RID's library on that RID's own operating
system, and builds nothing managed). Much local development happens on Windows, and CI's Linux
verdict lands *after* a change is on `main`, so green-on-Windows/red-on-Linux is invisible to every
local gate. The class runs both ways: `Uri.TryCreate("/a/t.png", UriKind.Absolute)` is `true` on
Unix and `false` on Windows, and `File.Move(overwrite: true)` behaves differently on the two.

**A diff that touches `apps/**` — whose only test lane, `apps-ci`, is Linux-only — or that touches
any API on the platform-sensitivity checklist anywhere in the tree, runs the Linux leg before it is
proposed.** The checklist is `docs/DEVELOPMENT.md` §6.

```bash
pwsh -File tools/linux-gate/linux-gate.ps1 apps   # engine | apps | native | <path to one project>
```

It builds and tests that scope on Ubuntu in `mcr.microsoft.com/dotnet/sdk:10.0`, from a copy made
inside the container, so a Linux build never lands in the `bin/`/`obj/` tree a later Windows
`bin/`/`obj/` tree a later Windows `--no-build` reads. `tools/linux-gate/README.md` has the rest.

## Definition of done (every PR)

Code + tests + fixture(s) + `spec/features.yaml` entry + report coverage + FS/doc updates + no new analyzer suppressions. PR description links the FS section (e.g. `FS-03 §4.2`) it implements.

## Naming

**Brand = Rendlio. Product = Rendlio Sheets.** "Rendlio" alone is the family umbrella and is never a product name in new copy, spec text, package metadata, warning strings or legal text — the product is **Rendlio Sheets**.

Display strings: product name **Rendlio Sheets** (README, engine warning prose, compat-report `engine.name`, PDF Producer/Creator, release titles).

Machine identifiers — never mixed with display strings: product id `sheets`. `suite` is reserved for a future bundle and has no rows anywhere.

CLI `rendlio`, grammar `rendlio sheets <verb>` (convert, diagnose, fonts, version) with `rendlio --version` still top-level, NuGet `Rendlio.Sheets`/`Rendlio.Sheets.Tool`, Docker `ghcr.io/rendlio/sheets` (GHCR is the registry of record — FS-00 §2), env `RENDLIO_*`. The container ENTRYPOINT is the bare binary, so the documented invocation carries the segment too: `docker run ghcr.io/rendlio/sheets sheets convert in.xlsx -o out.pdf`.

Unchanged, and do **not** "helpfully" rename any of them: C# namespaces `Rendlio.*` (the bare `Rendlio` namespace stays empty forever), csproj/solution/assembly names, analyzer ids `RENDLIO001..`, the CLI binary name `rendlio`, `~/.rendlio/`, `/opt/rendlio`, GitHub org and repo names (`rendlio/rendlio` the repo is **not** renamed — only the image), rendlio.com/rendlio.org, schema `$id` URLs, archive names `rendlio-<ver>-<rid>`.

Banned as product names anywhere, including comments and test names: the old working name **"SheetRender"**, and the rejected coinages **"Cells"** and **"Spreadsheet"**.
