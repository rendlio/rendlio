# ADR-007 — In-repo, zero-dependency licence-policy gate

**Status:** accepted (`tools/licence-gate` + `spec/dependency-policy.json`)
**Numbering:** authored as ADR-005 and renumbered to 007 before merge. `docs/adr/005-*` did not
exist at the branch point, and **three** work items ended up claiming it in parallel — this one, RE-54
(SharpFuzz, FS-12 §14) and RE-49 (no analyzer-testing package, FS-12 §13). Files with different names
collide without a git conflict, so nothing went red at any point; the repo simply accumulated
duplicate ADR-005s. `tests/Rendlio.Cli.Tests/AdrNumberingTests.cs` closes that: it fails on a
duplicate prefix, on a gap, on an H1 that disagrees with its filename, and on a citation that
resolves to nothing.

**005 survived on the SharpFuzz document**, because every bare `ADR-005` citation in the repo means
that one; RE-49's analyzer-testing ADR moved to 008 and its two path citations
(`Directory.Packages.props`, `tests/Rendlio.Analyzers.Tests/*.csproj`) moved with it. That is a file
this WI does not own, edited here because the guard added by this WI fires on it — see the round-3
and round-4 sections of an internal design note. Internal per-WI review,
test and review records predate the renumbers and still say "ADR-005"; they are dated records and
are deliberately left as written, which is also why the citation tests skip that tree.
**Context:** FS-00 §5 (dependency licence policy), FS-12 §15.6 (licence-policy gate),
`.github/dependabot.yml` header (which until now said a human does this by hand)

## Decision

The FS-00 §5 licence policy is enforced by **`tools/licence-gate`**, a console tool in this
repo with **zero `PackageReference`s**, driven by **`spec/dependency-policy.json`**. It runs in
`build.yml` on every PR and every push to `main`, before the build, in two invocations:

```
dotnet run --project tools/licence-gate -c Release -- check --require-nuspec
dotnet run --project tools/licence-gate -c Release -- self-test
```

A third invocation joined the SBOM step later, when FS-06 §2 vendored the first non-NuGet
third-party files into the tree:

```
dotnet run --project tools/licence-gate -c Release --no-build --   sbom-merge --sbom artifacts/sbom/rendlio.sbom.json
```

The full contract — every DEP code, the policy schema, the exit codes — is
`tools/licence-gate/README.md`. This ADR records only *why* it is a tool we wrote rather than a
package we took.

## Licence check

Nothing was added to the dependency graph, so there is nothing to check:

| Package | Version | Licence | Allowed by FS-00 §5 |
|---|---|---|---|
| *(none)* | — | — | n/a |

`tools/licence-gate/licence-gate.csproj` has no `PackageReference` at all. Everything it needs
is in the framework: `System.Text.Json` for the lock files and the policy,
`System.Xml.XmlReader` for `Directory.Packages.props` and nuspecs,
`System.IO.Enumeration.FileSystemName` for the id/licence glob patterns. Its test suite
(`tools/licence-gate.Tests`) uses only packages already recorded in
`spec/dependency-policy.json` — xunit, Shouldly, `Microsoft.NET.Test.Sdk` — so the gate widens
nothing, and it passes the very policy it implements.

## Why not a third-party gate tool

The obvious candidates were `nuget-license` and `dotnet-project-licenses`. Both are
permissively licensed and would have worked, and both were rejected:

- **A licence gate that is itself an unreviewed dependency is a circular argument.** The gate is
  the thing that decides whether a new dependency may enter. Bootstrapping it on a package
  whose own transitive graph nobody has reviewed inverts the control it is supposed to provide,
  and every version bump of the gate becomes a review of the gate rather than of the code.
- **The two FS-00 §5 exceptions are not expressible in a generic tool.** The requirement is not
  "every licence is on a list"; it is *"PdfPig appears only inside the `tests/Rendlio.Harness*`
  family's dependency graph, and veraPDF never appears as a NuGet dependency of any `src/Rendlio.*`
  project"*. Those are graph-shape assertions about which project may reach which package. A
  generic licence reporter emits a list of licences and leaves the reading to a human — which
  is exactly the manual step `dependabot.yml` documented and §15.6 asks us to automate.
- **Fail-closed needs a recorded attestation, not a scan.** Seven of the repo's 35 packages
  (`Microsoft.NETCore.Platforms`, `NETStandard.Library`, `xunit.abstractions`, and the pre-SPDX
  corefx four — `System.Buffers`, `System.Memory`, `System.Numerics.Vectors`,
  `System.Threading.Tasks.Extensions`) declare **no SPDX expression** — only a legacy
  `licenseUrl`. A scanner reports every one of them as "unknown" and either fails on all seven
  forever or is configured to ignore unknowns, which is the same as having no gate. `spec/dependency-policy.json` instead demands a written `evidence` field per package,
  which *is* the "licence check recorded" FS-00 §5 asks for, and the gate cross-checks it
  against the package's own nuspec wherever the package declares an SPDX expression.

## Design consequences worth knowing

- **Fail-closed on both the graph and the pins.** A resolved package with no policy entry fails
  (DEP003), and so does a `Directory.Packages.props` pin nothing references yet. Central package
  management makes the pin the moment a reviewer can still say no, and
  `CentralPackageTransitivePinningEnabled` means a pin enters the graph as soon as anything in
  the repo requests that id. The policy is therefore a mirror of pins ∪ graph: a stale entry
  fails too (DEP010). The **licence** rules run on both surfaces through one shared
  `CheckRecordedLicence`, because a pin appears in no lock file and the resolved path cannot
  reach it — round-1 review proved a GPL attestation on an unreferenced pin passed the gate when
  only the resolved path ran those checks.
- **No verdict beats a partial one.** Any DEP001 — unparseable policy, malformed lock file,
  missing `Directory.Packages.props`, no lock file anywhere — exits 2 before either verb
  evaluates. A "clean" computed from inputs the gate only half-read is the one failure mode a
  gate must never have.
- **Relicensing is caught automatically.** DEP011 compares the recorded licence against the
  restored package's own SPDX expression. FluentAssertions v8 moving to a paid commercial
  licence is the motivating case; a manifest nobody re-reads would not have noticed.
- **The gate polices its own configuration.** Widening `allowedLicences` to a GPL/AGPL/LGPL
  family fails (DEP005), so the allow-list cannot be quietly relaxed to let a package through.
- **It reads the SPDX expression, not the licence text.** A package that ships
  `<license type="file">` is admitted on the reviewer's `evidence` alone; the gate cannot verify
  the file's contents and does not pretend to.
- **`--require-nuspec` is what makes the run non-vacuous.** Without it, a machine with an empty
  NuGet cache cross-checks nothing and still passes. CI passes it.
- **ADR-001's confinement is not enforceable here.** ADR-001 says no PdfSharp *type* may leak
  outside `src/Rendlio.Render.Pdf`. That is a type-visibility rule; this gate sees package
  graphs, so PDFsharp is recorded `restriction: none` and the confinement stays a review rule.
  The `projects-only` restriction is exact only while its `projects` list is the whole closure of
  the graph the package can be reached from — if a referrer appears, it must be added to the
  entry's list. **That contingency has since been exercised three times, and never by weakening the
  restriction:** RE-1047 lifted the FS-13 §3 pipeline into `tests/Rendlio.Harness.Pipeline` and took
  the pdfium chain's row from one directory to six; RE-624 took PdfPig's row to the same six when
  FS-13 §3 step 4's PDF reader followed it; and RE-1099 took the pdfium row to seven for an engine
  test project while holding PdfPig at six (ADR-012, amended 2026-11-19, 2026-11-21 and 2026-11-23,
  is where the closure argument for all three lives).

  **RE-1099 is the one worth reading twice, because it is the case where "the closure" stopped being
  a single thing.** Two packages declared side by side in one csproj can have different closures:
  `PrivateAssets="all"` makes a reference resolve in its own project and in none of its referrers.
  That is a *tightening* and the gate handles it with no change — DEP008 reads lock files, and a
  private reference simply stops appearing in them — but it does change what a correct `projects`
  list looks like, so the rule stated exactly is: **a package's list is the closure of the projects
  that declare it, following only the declarations that flow.** Reaching for it is a deliberate act
  with a cost the gate cannot see, and the cost is runtime rather than build-time: private assets
  are withheld from a referrer's `deps.json` as well as from its compile, so a library whose
  in-process caller executes the private package's code needs that caller to declare the package
  itself, and nothing in a clean build says so — **only a test that actually loads the package from
  inside the caller's own graph will**, which is what
  `Rendlio.Harness.Cli.Tests/PdfReaderReachabilityTests` does for this one. Anybody reaching for
  `PrivateAssets` to tighten a scope owes that row before the tightening is safe. Whether the split
  is *worth* that cost is a
  question for the FS clause the containment serves, not for this gate — here it was, because
  FS-12 §15.6 names the family PdfPig may appear in and an engine test project is not in it.
- **The remit is "third-party code this repo ships", not "NuGet packages".** That distinction only
  became visible when FS-06 §2 vendored eight OFL font faces as `EmbeddedResource`s: they are in no
  lock file, no pin and no CycloneDX run, so the mechanism this ADR built could not see them at all
  (ADR-011 records that gap; `tools/licence-gate/README.md` §9 records closing it). The
  `vendoredAssets` section is the same shape as everything else here — a declared SPDX licence, a
  mandatory `evidence` attestation, fail-closed in both directions — and it keeps the gate's central
  property: **the section cannot rot**, because an undeclared font binary under `src/` is a finding
  (DEP015) exactly as an unrecorded package is (DEP003). What it deliberately does not do is hash
  anything; whether the bytes match the record belongs to the owning project's tests, so the claim
  has one source.
- **`self-test` is part of the gate, not the test suite.** `tools/licence-gate.Tests` covers the
  same rules, but a unit test proves the code works; `self-test` proves the *committed policy*
  rejects a GPL package, an iText package, a PdfPig outside the harness, a veraPDF dependency and
  an undeclared vendored font, using the real policy, the real graph and the real tree, in the CI
  log, on every build.

## What the first run found

The gate's first run against `main`'s dependency graph failed, on a defect nothing else had:

`Directory.Packages.props` pinned **`UglyToad.PdfPig` 0.1.10**. The real package id is
**`PdfPig`** (`UglyToad.PdfPig` is only its root namespace). The id `UglyToad.PdfPig` on
nuget.org is an unrelated package with **no licence declaration, no repository, no project URL**,
the default `dotnet pack` description ("Package Description"), and two versions
(`0.1.9-alpha001-patch1`, `1.7.0-custom-5`) — and no `0.1.10`, so the pinned version does not
exist. Nothing referenced it, so restore never resolved it and no gate was red; the first
`PackageReference` or Dependabot bump would have pulled an unlicensed package into the graph.
Fixed in the same change: the pin now reads `PdfPig` 0.1.15 (Apache-2.0, `UglyToad/PdfPig`), with
the licence check recorded in `spec/dependency-policy.json`.

Structural defence against the *class* of defect — NuGet `packageSourceMapping` and trusted
signers — is deliberately out of scope here and filed separately.
