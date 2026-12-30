# licence-gate — design note

The CI gate that makes the FS-00 §5 dependency licence policy load-bearing, as FS-12 §15.6
requires. **Policy of record: [`spec/dependency-policy.json`](../../spec/dependency-policy.json)**
(the machine-readable form of FS-00 §5, including the licence attestation for every dependency).
This README is the build contract for the tool plus the acceptance tests it must pass. Where it
states bytes, they are normative. Why it exists in this shape rather than as a third-party
package: [`docs/adr/007-licence-policy-gate.md`](../../docs/adr/007-licence-policy-gate.md).

**Status: implemented.** `check` and `self-test` run in CI on every build
(`.github/workflows/build.yml`), before the build, so a banned dependency fails in seconds.
`sbom-merge` runs later in the same job, next to the CycloneDX step, and is the non-NuGet half of
`docs/DEVELOPMENT.md` §5's "record it in an ADR + SBOM" (§9, §10, §11).

---

## 1. Project shape

- `tools/licence-gate/licence-gate.csproj` — console app, `net10.0`, nullable enabled,
  warnings-as-errors (inherits the repo `Directory.Build.props`). Root namespace
  `Rendlio.Tools.LicenceGate`, assembly `licence-gate`.
- **Zero `PackageReference`s, and that is a requirement, not an accident.** A gate that decides
  which dependencies may enter must not widen the graph it polices (ADR-007). Everything it
  needs is in the framework: `System.Text.Json`, `System.Xml.XmlReader`,
  `System.IO.Enumeration.FileSystemName`.
- Tests: `tools/licence-gate.Tests/` (xUnit + Shouldly, `net10.0`), using only packages already
  recorded in the policy file.
- Both projects are members of `rendlio.sln`, so `dotnet build` / `dotnet test` /
  `dotnet format` cover them.
- The tool is not analyzer-covered (it is not `src/Rendlio.*`) but MUST behave as if it were: no
  network, no `Process.Start`, no clock, no randomness, fully offline. It reads only the repo and
  the local NuGet cache.
- `RepoLocator` duplicates ~20 lines of `tools/gen-features/RepoLocator.cs`. That is deliberate:
  a shared tools library would give both tools a dependency, and this one is meant to have none.

## 2. What it polices

Its inputs, all already in the repo:

| Input | What it contributes |
|---|---|
| every `packages.lock.json` (one per project, 37 today) | the resolved graph per project per framework — `Direct`, `Transitive` and `CentralTransitive` entries all count; `Project` entries are project references and are skipped |
| `Directory.Packages.props` | every `PackageVersion` pin, including pins nothing references yet |
| `spec/dependency-policy.json` | the policy: allowed licences, banned licences, banned ids, CI-only tools, vendored non-NuGet components, native components and their crate attestations, and one recorded licence attestation per package |
| the local NuGet cache (`$NUGET_PACKAGES` or `~/.nuget/packages`) | each restored package's own nuspec, for the licence cross-check |
| each `vendoredAssets` entry's provenance manifest | one row per vendored file: its SPDX licence, upstream coordinates and SHA-256 (§9) |
| every `*.icc` / `*.icm` / `*.ttf` / `*.otf` / `*.ttc` under `src/` | the inverse check — a vendored binary no entry declares (§9) |
| each `nativeComponents` entry's committed `Cargo.lock` | every crate a native library's build resolves (§11) |
| each `nativeComponents` entry's committed crate-licence snapshot | what each of those crates declares about its own licence — the crate's nuspec (§11) |
| every `Cargo.lock` in the tree | the inverse check — a crate tree no entry names (§11) |
| the native libraries of every restored package a `src/` project resolves | which of the recorded texts are in them, and the inverse check — a prebuilt library nobody measured (§12) |

Pins are policed as well as resolved packages — for the banned-id check, the missing-entry check
**and the licence checks** — because central package management makes the pin the point where a
reviewer can still say no, and `CentralPackageTransitivePinningEnabled` means a pin joins the graph
the moment anything in the repo requests that id. A pin that is *also* resolved is checked once,
through the resolved path, which has the richer evidence (which project's graph, plus the nuspec
cross-check); the pin path exists for the surface no lock file mentions.

The lock-file walk skips `bin`, `obj`, `.git`, `.vs`, `artifacts` and `node_modules`, and a repo
with **no** lock file anywhere is a DEP001 failure rather than a vacuous pass.

## 3. Policy schema — `spec/dependency-policy.json`

```jsonc
{
  "version": 1,                           // this tool implements version 1
  "allowedLicences":       ["MIT", …],     // SPDX ids, exact match
  "bannedLicencePatterns": ["GPL-*", …],   // glob, checked BEFORE the allow list
  "bannedPackagePatterns": ["iText*", …],  // glob over package ids
  "ciOnlyTools": [                         // invoked by the pipeline, never referenced
    { "id": "veraPDF", "patterns": ["*verapdf*"], "licence": "…", "evidence": "…", "why": "…" }
  ],
  "vendoredAssets": [                      // third-party FILES in this tree, not packages (§9)
    { "id": "Carlito", "licence": "OFL-1.1", "manifest": "src/…/Assets/manifest.json",
      "paths": ["src/…/Assets/Fonts/Carlito-Regular.ttf", …], "evidence": "…", "why": "…" }
  ],
  "nativeComponents": [                    // native LIBRARIES built here, and their crates (§11)
    { "id": "rendlio-recalc-shim", "licence": "MIT",
      "upstreamUrl": "https://…", "upstreamTag": "v0.0.0", "upstreamCommit": "…",
      "cargoLock": "native/…/Cargo.lock", "crateLicences": "native/…/cargo-licences.json",
      "rustVersion": "1.98.0", "rids": ["linux-x64", …],
      "crates": [{ "name": "serde", "version": "1.0.229", "licence": "MIT" },
                 { "name": "cc", "version": "1.4.5", "licence": "MIT", "linked": false }, …],
      "evidence": "…", "why": "…" }
  ],
  "packagedNatives": [                     // what PREBUILT libraries inside packages hold (§12)
    { "id": "libSkiaSharp", "version": "3.119.0", "packages": ["SkiaSharp.NativeAssets.Win32", …],
      "parts": [{ "name": "FreeType", "version": "2.13.3", "licence": "FTL", "in": ["linux"],
                  "probes": ["FREETYPE_PROPERTIES"], "offListReason": "…" },
                { "name": "libmicrohttpd", "licence": "LGPL-2.1-or-later", "in": [], "probes": ["microhttpd"] }, …],
      "evidence": "docs/adr/022-…" }
  ],
  "packages": [
    { "id": "PdfPig", "licence": "Apache-2.0", "evidence": "…",
      "restriction": "projects-only", "projects": ["tests/Rendlio.Harness"], "why": "…" }
  ]
}
```

- Globs are DOS-style simple expressions (`*`, `?`) matched **case-insensitively**, as NuGet
  compares package ids.
- `restriction` is one of:
  - `none` — may appear anywhere, including projects that ship to a consumer.
  - `not-in-src` — must never appear in the graph of a `src/**` project.
  - `projects-only` — may appear only in the graphs of the listed `projects` (repo-relative
    project directories). Requires a non-empty `projects` list.
- `licence`, `evidence` and `restriction` are **mandatory** on every package entry; `id`,
  `patterns`, `licence` and `evidence` on every CI-only tool; `id`, `licence`, `manifest`, `paths`
  and `evidence` on every vendored asset; and every field but `why` on every native component,
  including a non-empty `rids` and a non-empty `crates` whose rows each carry `name`, `version` and
  `licence`; and the fields of §12 on every prebuilt library. `evidence` is the FS-00 §5 "licence check recorded"
  requirement in machine form — it must say where the licence was read from, because seven of the
  repo's packages declare no SPDX expression at all, and a font file carries none anywhere in its
  bytes, so neither can be admitted any other way.
- Unknown fields are rejected. Entries are listed in **ordinal order by id** with no duplicates,
  so adding a dependency is a one-line diff. A native component's `crates` rows are ordered and
  duplicate-checked on `name/version` rather than on the name, because one crate at two versions is
  an ordinary state of a crate tree and the two can be licensed differently.
- All the lists are **required and may be empty**: a repo that vendors nothing says so with `[]`,
  and so does one that ships no native library. A section deleted along with the components it
  described is a DEP002, not a silent return to no coverage.
- The policy is a **mirror of pins ∪ graph**: an entry matching neither is stale and fails. The
  vendored section mirrors the tree instead, in both directions (§9), and the native section
  mirrors each component's own `Cargo.lock`, in both directions (§11).

## 4. CLI contract

```
usage:
  licence-gate [check]     [--repo-root <path>] [--require-nuspec | --no-nuspec-check]
  licence-gate self-test   [--repo-root <path>]
  licence-gate sbom-merge  --sbom <path> [--package <nupkg> [--self-contained <rid>=<path>]…
                           [--image-files <path> --image-runtimes <path> --image-base <reference>]]
                           [--repo-root <path>]
```

- Default verb: `check`.
- Repo root: `--repo-root` if given; otherwise walk up from the current directory until a
  directory containing `spec/dependency-policy.json` is found. Failure:
  `usage: could not locate repo root (no spec/dependency-policy.json above {cwd}) — pass --repo-root`,
  exit 3.
- `--require-nuspec` turns "this package is not in the local cache, so its licence could not be
  cross-checked" into a DEP013 failure. **CI passes it**: without it a machine with a cold cache
  cross-checks nothing and still passes, and a gate that verified nothing must not report green.
- `--no-nuspec-check` skips the cross-check entirely (offline use). Mutually exclusive with
  `--require-nuspec`.
- `--sbom` is **required by `sbom-merge` and rejected on the other verbs** — `check --sbom …` reads
  as "this run also produced the artifact" when it did not. A relative value is resolved against the
  **repo root**, not the current directory (CI runs from the root, so the two agree there), and
  every message quotes it exactly as given so no absolute path reaches a CI log.
- `--package` hands `sbom-merge` a finished tool package, and the list is then cut to what is in it
  (§10). `--self-contained` names the `.runtimeconfig.json` of one archive's publish. The three
  `--image-…` options describe the container image and go together: what `sha256sum` printed for the
  program's folder, what `dotnet --list-runtimes` printed, and the image it is built on with tag and
  digest. All of them only beside `--package`, and `--package` only with this verb.
- Findings → stderr, one per line, sorted by (file, code, text). Summary → stdout. All paths in
  output are repo-relative with forward slashes on every OS. No timestamps, durations or
  machine/user details in any output.
- Exact summary lines (stdout):
  - clean: `licence-gate: dependency policy clean — {p} packages across {j} projects, {n} nuspec licences cross-checked, {v} vendored files declared, {c} native crates attested, {l} prebuilt libraries read, 0 errors`
  - violated (after the findings): `licence-gate: {e} error(s) — dependency policy violated`
  - unreadable input (after the findings): `licence-gate: {e} error(s) — an input could not be read, so no verdict was reached`
  - self-test, per scenario: `  ok    {name} -> {codes}` / `  FAIL  {name} -> expected {codes}, got {codes}`
  - self-test, pass: `licence-gate: self-test passed — {n} scenarios, every deliberate violation was caught`
  - self-test, fail: `licence-gate: self-test FAILED — {f} of {n} scenarios did not produce the expected findings`
  - sbom-merge: `licence-gate: merged {c} vendored component(s), {f} file(s), {n} native component(s), {k} crate(s), {p} part(s) of prebuilt libraries, into {path}`
  - sbom-merge, before that line when `--package` is given: `licence-gate: left out what {package} does not contain: {a} package(s), {f} file(s), {k} crate(s)`
- Exit codes: `0` clean · `1` findings · `2` an input was unreadable · `3` usage error · `4`
  unexpected exception (prints the stack trace).
- **Exit 2 means no verdict was reached, and it beats exit 1.** Any DEP001 — an unparseable policy,
  a malformed lock file, a missing `Directory.Packages.props`, no lock file anywhere — stops the run
  before either verb evaluates anything. A clean-or-violated verdict computed from inputs the gate
  only half-read is worse than no verdict, and both verbs would otherwise report off a partial
  graph. Same convention as `tools/gen-features` (GEN001–GEN003 → exit 2).

## 5. Failure codes

| Code | Meaning |
|---|---|
| DEP001 | An input could not be read or is not the shape expected (policy file, a lock file, the pins file, a `vendoredAssets` manifest, a `nativeComponents` entry's `Cargo.lock` or crate-licence snapshot, or a `--sbom` target that is not a CycloneDX document), an input is missing entirely — no lock file anywhere, or no `Directory.Packages.props` — or `sbom-merge` could not write the merged document back. Exit 2, no verdict. |
| DEP002 | The policy file is malformed: bad JSON, unsupported `version`, missing/unknown field, bad `restriction`, `projects` without `projects-only` (or vice versa), a `crates` row that is not `{name, version, licence}`, duplicate id, ids out of ordinal order. |
| DEP003 | A resolved package — or a `Directory.Packages.props` pin, or a crate a `nativeComponents` entry's `Cargo.lock` resolves — has no entry in the policy file. Fail-closed: record the licence and the ADR. |
| DEP004 | The recorded licence is not in `allowedLicences` — a `packages` entry's, a `vendoredAssets` entry's, a `nativeComponents` entry's own, or one of its crate attestations'; the rule is about the record, not the surface it was recorded on. A crate attestation may be a CONJUNCTION (`MIT AND Unicode-3.0`), and then every conjunct has to be on the list. |
| DEP005 | A banned licence family — a package's recorded licence, a `vendoredAssets` entry's, a `nativeComponents` entry's own or one conjunct of a crate attestation's, or `allowedLicences` itself being widened to one. |
| DEP006 | A package id matches `bannedPackagePatterns` (`iText*`, `HyperFormula*`, `*GPL*`), whether resolved or merely pinned. |
| DEP007 | A `not-in-src` package appears in a `src/**` project's graph. |
| DEP008 | A `projects-only` package appears in a project outside its allowed list. |
| DEP009 | A CI-only tool appears as a NuGet dependency (the message names the project, and says so explicitly when it is under `src/`), or is listed under `packages`. |
| DEP010 | A policy entry matches nothing in the graph and nothing in the pins — stale; remove it. Also a crate attestation its own component's `Cargo.lock` does not resolve. |
| DEP011 | Two records of one licence disagree. For a package: the restored package's own SPDX expression against the recorded licence — relicensed, or the entry is wrong. A disjunction (`MIT OR Apache-2.0`) is a choice, so matching one disjunct is enough; a conjunction is not. **For a `vendoredAssets` entry there is no restored package and no nuspec** — it is the *manifest row's* licence against the policy entry's, and since the SBOM carries the row's, the two may not disagree (§9 rule 2). **For a crate** it is the committed licence snapshot's expression against the attestation, evaluated rather than compared (§11). |
| DEP012 | The restored package declares no licence at all — no SPDX expression, no licence file, no `licenseUrl` — or a crate's snapshot row carries no expression. Neither can satisfy FS-00 §5 under any attestation. |
| DEP013 | `--require-nuspec` and the package is not in the local cache, so nothing was cross-checked. |
| DEP014 | A path a `vendoredAssets` entry declares is not in the tree. Paths are compared ordinally against a directory listing, never with `File.Exists`, so a difference of **case** counts — that drift passes on Windows and reds the case-sensitive runner (§9). |
| DEP015 | A `*.icc` / `*.icm` / `*.ttf` / `*.otf` / `*.ttc` under `src/` that no `vendoredAssets` entry declares. An undeclared vendored binary ships without its licence, its evidence or the ADR that recorded it (`docs/DEVELOPMENT.md` §5). The message renders the list from `VendoredAssetScanner.VendorableExtensions`, so it names whatever the sweep currently covers. |
| DEP016 | The policy and the manifest do not describe the same files, in either direction: a declared path with no manifest row, or a manifest row no entry declares. Either way the gate and the SBOM would be describing different sets. |
| DEP017 | A `Cargo.lock` in the tree — anywhere but the unpublished discovery notes, §11's one carve-out — that no `nativeComponents` entry names. A crate tree here is built and shipped as a native library (FS-11 §5, FS-12 §15.1), so an unclaimed one is a whole dependency graph under no attestation — the §11 analogue of DEP015, and the rule that turns the section on when the first native component arrives. |
| DEP018 | A component's `Cargo.lock` and its crate-licence snapshot do not describe the same crates, in either direction: a locked crate with no snapshot row (so nothing cross-checked its attestation), or a snapshot row the lock does not resolve (so the snapshot is stale). |
| DEP019 | What is recorded about a download and what is in the file do not agree. In `check`: a part recorded as absent from a prebuilt library has left a text in it, or one recorded as present has left none on one of its platforms (§12). In `sbom-merge --package`: the package carries files of a package the list does not name, a file vendored under `src/` is nowhere in it, a library this repository builds is missing for a platform, or a crate marked `"linked": false` is named inside one (§10). Nothing is written then. |
| DEP020 | A package a `src/` project resolves brings a prebuilt native library that no `packagedNatives` entry names, or that was measured at another version. The package's licence is that of its wrapper, so somebody has to look inside before it ships (ADR-022). |

## 6. The two FS-00 §5 exceptions, as executed assertions

FS-12 §15.6 asks for these to be *verified*, not described:

- **PdfPig is harness-*family*-only.** `restriction: projects-only`, and since 2026-11-21 the
  `projects` list is six directories rather than `tests/Rendlio.Harness` alone. The gate asserts it
  appears in no other project's graph (DEP008). Those six were the whole pdfium closure until
  2026-11-23, when RE-1099 took that closure to seven for `tests/Rendlio.Render.Png.Tests` and held
  the reader at six: the pipeline's `PdfPig` reference is `PrivateAssets="all"`, so the package
  stops at the projects that name it and this clause keeps meaning `tests/Rendlio.Harness*` rather
  than widening to a `tests/Rendlio.*` that would assert nothing. A private reference simply stops
  appearing in a referrer's lock file, so DEP008 needed no change to enforce the narrower list.
  What widened it is FS-13 §3 step 4: it builds text-region and table masks from the oracle PDF
  "via PdfPig path enumeration", step 5 extracts both text layers with it, and after RE-1047 the
  `harness` binary reaches step code only through `tests/Rendlio.Harness.Pipeline` — so the reader
  has to resolve in that library or the two steps FS-13 §7 says `score` runs are inert. Recorded as
  a dated amendment to ADR-012 (whose closure argument it inherits verbatim, PdfPig being
  Apache-2.0, pure managed and IsPackable-false everywhere in the list) rather than as a new ADR,
  because the scope is the decision and the scope is that ADR's.
- **The pdfium rasteriser chain is scoped to the pipeline's referrers**, which is the same
  restriction over seven directories rather than one: `PDFtoImage`, the three `bblanchon.PDFium.*`
  natives and the two browser satellites are `projects-only` to `tests/Rendlio.Harness.Pipeline` —
  which holds the reference — plus every project that reaches it transitively. Six of those seven
  are the harness family; the seventh, `tests/Rendlio.Render.Png.Tests`, is an engine test project
  that rasterises a PDF page for FS-07's `PNG/pdf-raster-agreement` row, which is why this bullet
  no longer says "harness-family-only" while the `PdfPig` one above still does. DEP008 is the half the gate holds;
  the half it cannot is `IsPackable`, since a packable project added to `projects` satisfies the
  gate and turns ADR-012's whole attribution table into a bill. `Adr012RasteriserPinTests` in
  `tests/Rendlio.Cli.Tests` computes the closure from the project files and holds both halves.
- **veraPDF is CI-only.** It is not a `packages` entry at all — it is a `ciOnlyTools` entry, and
  the gate asserts the id appears as a NuGet dependency of **nothing** (DEP009), which subsumes
  "never a dependency of any `src/Rendlio.*` project" and calls that case out by name in the
  message.

Neither ships in the product.

Three more tools the pipeline invokes are recorded the same way, so the category is enforced rather
than remembered: **CycloneDX** (ADR-006, a `DotnetTool` package), **AFL++** (GPL, `apt`-installed by
`fuzz-nightly.yml` — ADR-005 puts it explicitly "in the same category as veraPDF (FS-12 §15.6)"),
and **SharpFuzz.CommandLine** (a `DotnetTool`). Note the last one's pattern is the *exact* id, not
`SharpFuzz*`: the `SharpFuzz` runtime library is a legitimate dependency of `tests/Rendlio.Fuzz`, and
a prefix pattern would ban it.

## 7. Acceptance tests

`tools/licence-gate.Tests` drives `Program.Run` in-process for the CLI contract and
`PolicyEvaluator.Evaluate` directly for the rules:

- `PolicyEvaluatorTests` — one test per DEP code, on a minimal synthetic graph, plus finding
  ordering, plus the dual-licence disjunction case.
- `PolicyLoaderTests` — DEP001/DEP002: bad JSON, wrong version, unknown fields, missing
  mandatory fields, bad restriction, duplicate and out-of-order ids.
- `ReaderTests` — the shapes NuGet actually emits: `Direct`/`Transitive`/`CentralTransitive`
  vs `Project`, multi-targeted projects, a missing `resolved`, malformed lock and props files,
  the build-output skip, and the no-lock-file-anywhere guard.
- `UsageTests` — usage errors verbatim, the default verb, root discovery by walking up, and two
  meta-tests on the self-test matrix: that it covers every policy-violation code the gate can
  emit (**derived by reflection over `Message`**, so a new `Dep014…` with no scenario fails the
  test), and that its detections come from the policy rather than a hardcoded expectation (strip
  `bannedPackagePatterns` and the iText scenario must stop reporting DEP006).
- `VendoredAssetTests` — DEP004/DEP005/DEP011/DEP014/DEP015/DEP016 on a synthetic policy, the
  `vendoredAssets` schema rules, and the scanner against a real temp tree: that it resolves a
  manifest row's `file` against the manifest's own directory, that a case-only mismatch is **not**
  found (§9), that the binary sweep skips build output, and that a malformed or absent manifest is
  DEP001 rather than a verdict. Plus three end-to-end runs: an undeclared font fails the gate with
  exit 1, a declared one passes, and a GPL attestation on a vendored component fails.
- `NativeComponentTests` — DEP003/DEP004/DEP005/DEP010/DEP011/DEP012/DEP017/DEP018 on a synthetic
  policy, the `nativeComponents` schema rules, the SPDX evaluator against the real expressions
  ADR-019's tree carries, and the two readers against a real temp tree: that a `Cargo.lock`'s
  `[[package]]` blocks are read and its path-only members skipped, that a malformed lock or
  snapshot is DEP001 rather than a verdict, and that the tree-wide sweep finds a lock file under a
  directory no entry names. Plus three end-to-end runs — an undeclared crate tree fails the gate
  with exit 1, a declared one passes and is counted, and a copyleft crate attestation fails naming
  the crate — and the merge: the library component with its pin, one `purl`-bearing component per
  crate, idempotency, and a policy the gate would reject leaving the BOM untouched.
- `SbomMergeTests` — the merge: one component per declared file carrying the manifest's own hash,
  the upstream coordinates in `externalReferences`/`properties`, the generator's own components left
  alone, idempotency by `bom-ref` (two runs, identical bytes), a stale component dropped, a BOM with
  no `components` array, deterministic order, the three exit-2 input failures, the CLI usage errors,
  and one run of the real committed policy over a generator-shaped BOM.
- `RealRepositoryTests` — runs the exact CI invocations against this repo, asserts the
  cross-check is non-vacuous, asserts the walk sees every lock file, and asserts the committed
  policy still encodes the two FS-00 §5 exceptions and bans what FS-00 §5 bans. Five of its
  assertions cover what the gate itself cannot: that every `apps/` pin is `projects-only` rather
  than the weaker `not-in-src` (ADR-009, ADR-010); that none of those rows names a project
  directory outside `apps/` — DEP008 fires only *outside* `projects`, so a Lane B row naming an
  engine directory silences the gate about precisely what the restriction is for, and that is the
  structural `src/**` floor `not-in-src` gave for free; and that every `projects` entry in the
  policy names a directory with a committed `packages.lock.json` — a `projects` path matching
  nothing is never *outside* the list, so DEP008 cannot see it, and the row silently scopes its
  package to nothing at all; that every vendorable binary in the tree is declared, that every entry
  declares exactly one licence text and that the OFL families each declare their own OFL 1.1 text;
  that the whole `allowedLicences` list is what FS-00 §5 says it is and that the reciprocal
  creative-commons family is banned — `CC0-1.0` was added for one component (ADR-016), and an
  allow-list is only worth asserting whole; that every `vendoredAssets` entry's `manifest` and cited `docs/adr/`
  document actually exist — `evidence` is an opaque attestation to the gate, so a pointer at a
  deleted ADR is the FS-00 §5 licence check reduced back to a reviewer's memory; and that every
  `Cargo.lock` in the tree is named by a `nativeComponents` entry — which is vacuous over an empty
  register, so it is paired with a run of the **committed** policy over a synthetic unnamed lock
  file, the only way to tell an empty register from an inert rule.

## 8. `self-test` — why a verb and not just tests

A licence gate that never sees a bad dependency is indistinguishable from a gate that cannot
detect one. `self-test` takes the **real** policy and the **real** graph, injects one deliberate
violation per scenario, and asserts the exact DEP codes come out — through the same
`PolicyEvaluator.Evaluate` that `check` uses. Nothing is mocked.

The matrix (45 scenarios) covers: a clean graph; an unrecorded package; a GPL licence recorded in
the policy, both on a resolved package **and on a pin nothing references**; a licence outside the
allow list, likewise on both surfaces; the allow list itself widened to a copyleft family;
`iText7`; a `HyperFormula` pin; an id with `GPL` in the name; a test-only package reaching `src/`;
PdfPig in `src/`, in another test project, and (clean) in the harness; veraPDF as a `src/`
dependency, as a test dependency, and CycloneDX as a tool dependency; a CI-only tool listed under
`packages`; a relicensed package; a package declaring no licence; an un-restored package; a stale
entry; seven on the vendored section — a licence outside the allow list, a licence in a banned
family, a component relicensed in its own manifest, a declared file that is not in the tree, a file
in the tree its manifest does not record, a manifest row the policy does not declare, and an
undeclared vendorable binary under `src/`; and nine on the native section — a component licence in
a banned family, a crate attestation outside the allow list, a crate relicensed in its own snapshot,
a crate declaring no licence at all, a locked crate with no attestation, an attestation the lock
does not resolve, a locked crate the snapshot does not carry, a snapshot row the lock does not
resolve, and a `Cargo.lock` no entry names; and seven on the prebuilt libraries — one as recorded, a
part in a banned family, a part outside the allow list with no reason beside it, a part that is there
and recorded as absent, one that is recorded and gone, a package nobody measured, and one at another
version. The files those seven look into are made up, because this verb reads no package cache.

The vendored and native scenarios take the real policy's first entry of each kind, and
**synthesise one when the policy declares none**, the way `Entry()` synthesises a package. A matrix
whose scenarios quietly drop out on a repo that has not vendored anything yet is the same failure
this verb exists to prevent, one level up — and the native half is in exactly that state today,
which is why its fixture is not optional.

The pin-licence scenarios exist because round-1 review proved that case passed: the pin path
checked the id and the entry's existence but not its licence, and a pin appears in no lock file so
the resolved path cannot reach it. Both surfaces now run the same `CheckRecordedLicence`.

Every scenario is the real graph **plus** one injected violation, so `self-test` is only meaningful
on a base that is already clean — a genuine violation in the repo makes most scenarios fail as
collateral. That is why `build.yml` runs `check` first: under `bash -e` the step aborts there, and
`self-test` never reports off a dirty base.

Because it runs in `build.yml`, the evidence that a GPL package fails the gate is produced on
every build and lives in the CI log — not asserted once in a PR description.

## 9. `vendoredAssets` — the components no package graph can see

`docs/DEVELOPMENT.md` §5 allows permissively-licensed OSS to be used "*as dependencies* or with
attribution-compliant vendoring — record it in an ADR + SBOM". Everything above this section is
about the first half of that sentence. FS-06 §2 exercised the second: eight Carlito/Caladea faces
and their two SIL OFL 1.1 texts are vendored into `src/Rendlio.Text/Assets/` and embedded in the
assembly (ADR-011) — and **all three of this project's supply-chain mechanisms were blind to them.**
`dotnet-CycloneDX rendlio.sln` enumerates the NuGet graph; `LockFileReader` reads
`packages.lock.json`; the policy file had `packages` and `ciOnlyTools` and nothing that could hold a
non-package component. ~3 MB of shipped third-party binary, in the area this project calls its
licensing moat, appearing in no bill of materials and checked by no gate. ADR-011 states that gap
rather than assuming it closed; this section and §10 are what closes it.

One entry per component:

| field | what it is |
|---|---|
| `id` | the component's name in a bill of materials, **and** the value its manifest rows carry in their `name` column — that equality is what lets the two records be compared |
| `licence` | SPDX id, checked against `allowedLicences` and `bannedLicencePatterns` exactly as a package's is |
| `manifest` | the provenance record that enumerates the component's files with their hashes and upstream coordinates |
| `paths` | every repo-relative file the entry covers, spelled out — so a reviewer reading the policy sees the components, not a pointer |
| `evidence` | where the licence was read from. A font carries no SPDX expression anywhere in its bytes, so this is the only attestation there can be |

Four rules, and the fourth is what keeps the other three alive:

1. **The licence passes the FS-00 §5 rules** (DEP005 then DEP004). A font is as capable of arriving
   under a copyleft licence as a package is — Caladea has an Apache-2.0 ChromeOS release still
   widely mirrored, which is why ADR-011 verified rather than assumed.
2. **The licence agrees with the manifest row the SBOM will carry** (DEP011). The merged component
   quotes the row, so a policy saying `OFL-1.1` over a manifest saying something else would put an
   attestation in the artifact that nothing had checked.
3. **Policy and manifest describe the same files** (DEP014, DEP016). A declared path must be in the
   tree; a declared path must have a row; a row must be declared. Without the last two the gate and
   the SBOM could describe different sets and neither would say so.
4. **Every `*.icc` / `*.icm` / `*.ttf` / `*.otf` / `*.ttc` under `src/` is declared by some
   entry** (DEP015). A section nobody is forced to update stops describing the tree in one commit;
   this is what makes vendoring a font — or a colour profile — without declaring it a red build.
   The extension list is `VendoredAssetScanner.VendorableExtensions` and widening it is a
   deliberate edit: ADR-016 is the worked instance, where FS-07 §7 row 3's bundled sRGB profile
   could otherwise have shipped under `src/` with no entry, no licence, no evidence and no ADR
   while this gate printed exactly what it prints for a clean tree.

Three boundaries, stated because each is a deliberate choice rather than an omission:

- **The gate never hashes anything.** Whether the bytes match the record is the owning project's
  test — `tests/Rendlio.Text.Tests/BundledAssetsTests.cs` hashes every embedded resource against its
  manifest row and compares the two sets in both directions. Re-deriving a hash here would give one
  claim two sources.
- **The binary sweep covers `src/` only**, because DEP015 is about what *ships*. A vendored binary
  elsewhere is covered by the arrangement its own directory uses — `spec/fuzz-seeds/README.md` and
  `tests/Rendlio.Fuzz.Tests/FuzzSeedProvenanceTests.cs` are the precedent — and widening the
  extension list is a deliberate edit, since each one added turns a class of file into a DEP015
  until it is declared.
- **Existence is decided by listing the directory, never by `File.Exists`.** This is the one gate
  that reads a path out of a committed file and looks for it on disk, and `File.Exists` answers
  "yes" to a differently-cased name on Windows and "no" on the ubuntu runner. A face declared as
  `fonts/carlito-regular.ttf` but committed as `Fonts/Carlito-Regular.ttf` would pass every local
  gate and red `main` after the merge — `docs/DEVELOPMENT.md` §6, row 2, in the exact shape that
  document warns about. Comparing leaf names ordinally makes both platforms give the same answer, so
  the divergence becomes a DEP014 on a developer's machine instead of a CI surprise.

## 10. `sbom-merge` — putting them in the artifact

```
licence-gate sbom-merge --sbom artifacts/sbom/rendlio.sbom.json
```

Reads the CycloneDX json the generator just wrote and splices in one `type: file` component per
declared file, taking every field from the provenance manifest: `name` (the repo-relative path),
`version`, `author` (the manifest's `originator`), `supplier`, `copyright`, `licenses[].license.id`,
`hashes[{alg: "SHA-256", content}]`, an `externalReferences` `vcs` entry for the upstream repository,
and `properties` carrying the component name, upstream commit and upstream path. There is no `purl`:
these are files inside an assembly, not resolvable packages.

It then splices in the native half (§11): one `type: library` component per `nativeComponents`
entry, carrying its licence, the upstream repository in `externalReferences` and the pinned tag,
commit, `Cargo.lock` path and RID list in `properties`; and one `type: library` component per
attested crate. A crate **does** have a resolvable coordinate, so it carries
`purl: pkg:cargo/<name>@<version>` — which is what lets a consumer's scanner match it against the
RustSec advisory database instead of reading a name out of a description.

Both sets are followed by what no lock file names either: the Rust standard library of each native
component, and one `type: library` component per part of a prebuilt library (§12), with the library and
the platforms in `properties`.

**A build's list and a release's list answer two questions.** `build.yml` lists everything this
repository resolves and declares, which is the set the gate polices. `release.yml` passes `--package`,
and then the list names what is in the finished tool package and nothing else (ADR-022):

- a NuGet package stays when the package's `.deps.json` gives it at least one file to load;
- a vendored file stays when its SHA-256 is that of a file in the package or of a resource embedded in
  one of its assemblies; one under `src/` that is not found is DEP019, because `src/` is what ships;
- a crate marked `"linked": false` is left out: it is for another platform or only runs in the build;
- each `--self-contained` archive adds the .NET runtime it carries, with the version read from its
  runtime configuration;
- the container image adds the shared frameworks of its own .NET and, as one `container` entry with its
  digest, the image it is built on; that entry says that its Linux packages are not listed one by one.
  Its files add `rendlio:native:containerImage` to a native component, with the platforms whose library
  the image really holds.

- **It refuses to write a BOM `check` would reject.** The rules of §9 and §11 and the licence rule of
  §12 run first, and any finding stops the merge with the file untouched. FS-06's hard rule pointed at
  the artifact: a component that cannot be represented is reported, never dropped.
- **Idempotent by `bom-ref`.** Every component it writes has one of seven prefixes: `vendored-asset:`,
  `native-component:`, `native-crate:`, `native-rust-std:`, `packaged-native:`,
  `self-contained-runtime:` and `container-image:`. A merge removes everything under them before
  appending the current set, so re-running the step, or running it over a BOM that already carries an
  older declaration, converges instead of doubling. The first prefix is also what CI counts.
- **Deterministic.** Components are appended in (component id, path) ordinal order, then the native
  ones in (component id, crate name/version) ordinal order, then the parts of the prebuilt libraries in
  the policy's order, then the runtimes and the image in the order they were given in. The file is
  rewritten with LF endings, so two runs over one tree produce identical bytes. The BOM as a whole is
  still not byte-reproducible — CycloneDX stamps `metadata.timestamp` and a random `serialNumber`
  (ADR-006) — and re-serialising escapes non-ASCII as `\uXXXX`, which is the same string to every
  parser.
- **Both workflows run it**, `build.yml` and `release.yml`, each followed by a `jq -e` assertion
  that at least one vendored component is present. A merge step that silently stopped adding
  components would otherwise upload a BOM that reads as complete;
  `SupplyChainWiringTests` asserts both halves of that wiring, in both files.

## 11. `nativeComponents` — the crate trees no package graph can see

FS-11 §5.1 puts a Rust `cdylib` — `rendlio-recalc-shim` — between Rendlio and the external formula
engine ADR-019 chose, §5.3 ships it in `runtimes/<rid>/native/`, and FS-12 §15.1 requires its
`Cargo.lock` to be checked in and the library to be built by Rendlio CI from a pinned upstream tag.
A crate tree is a dependency graph in every sense FS-00 §5 cares about and in none that anything
else here can see: `LockFileReader` reads `packages.lock.json`, `PinReader` reads
`Directory.Packages.props`, and `dotnet-CycloneDX rendlio.sln` enumerates the NuGet graph. Ninety-
odd crates would ship inside a binary in the product package, in no bill of materials and under no
gate — the same shape as §9's, one supply chain over.

One entry per shipped native library:

| field | what it is |
|---|---|
| `id` | the component's name in a bill of materials, and the crate name the shim's own manifest declares |
| `licence` | the SPDX id Rendlio relies on for the pinned upstream, checked against `allowedLicences` and `bannedLicencePatterns` exactly as a package's is — a single id, matched whole, never split |
| `upstreamUrl` / `upstreamTag` / `upstreamCommit` | the pin. A tag is what FS-12 §15.1 requires; the commit is what the tag resolved to when the licence was read, so a moved tag is visible |
| `cargoLock` | the committed lock file. An INPUT the gate reads, so an absent or malformed one is DEP001 and no verdict |
| `crateLicences` | the committed licence snapshot — the shape `cargo license --json` writes, regenerated by the native build. It is to a crate what a restored package's nuspec is to a package |
| `rustVersion` | the Rust release it is built with, whose standard library is compiled in; a test holds it to the two workflows |
| `rids` | the runtime identifiers this library ships for |
| `crates` | every crate the lock resolves, attested by name, exact version and the one licence alternative relied on — which, alone among this file's licence fields, may be a **conjunction** (`MIT AND Unicode-3.0`), because a crate can carry obligations that do not offer a choice. Each conjunct is checked on its own, and one banned conjunct bans the row. §10's BOM carries the conjuncts the gate read, joined — never this file's own punctuation, so `(MIT)` here is `MIT` there |
| `evidence` | where the licence was read from. The FS-00 §5 attestation, mandatory for the reason it is on every other entry |

Four rules, and the fourth is what keeps the other three alive:

1. **Every licence passes the FS-00 §5 rules** (DEP005 then DEP004) — the component's own and every
   crate's. This is not theoretical for a crate tree: ADR-019 §The transitive crate tree measured `zlib-rs` (`Zlib`,
   not on the allow list) in the default-feature tree of the very engine it chose, and the decision
   turns on four cargo features being off by name.
2. **The attestation and the lock describe the same crates**, in both directions (DEP003, DEP010).
   Fail-closed, exactly as the NuGet half is: a crate the lock resolves and the policy does not
   attest is a licence nobody recorded.
3. **The attestation agrees with what the crate says about itself** (DEP011, DEP012), read from the
   committed snapshot — and every locked crate has a row there to be read (DEP018). The agreement is
   **evaluated, not compared**: Cargo's `license` field carries the legacy slash form
   (`MIT/Apache-2.0`) and real conjunctions (`unicode-ident` is `(MIT OR Apache-2.0) AND
   Unicode-3.0`), and string equality against one disjunct gives the wrong answer for both.
   `SpdxExpression` parses the expression and asks whether the relied-on set satisfies it.
4. **Every `Cargo.lock` in the tree is named by some entry** (DEP017). Without it the section is a
   place to write things down, which rots in one commit — and this is the half that matters most
   right now, because `nativeComponents` is `[]`: rules 1–3 are vacuous until a native library
   exists, and DEP017 is what makes the commit that first brings a crate tree into the repo turn
   them on whether or not it remembers to declare itself.

Four boundaries, stated because each is a deliberate choice rather than an omission:

- **A `Cargo.lock` records the resolve graph, which is a superset of what links.** ADR-019 §The transitive crate tree
  measures the four linked trees per RID separately and names the crate the distinction matters for:
  `r-efi` (`MIT OR Apache-2.0 OR LGPL-2.1-or-later`) is in Formualizer's resolve graph and in none
  of the four. Attesting the superset is the conservative direction and the only one a committed
  file supports — reproducing `cargo tree -e normal --target <triple>` is not a question a lock file
  answers. The per-RID linked sets belong in the ADR, where they were measured.
- **The lock reader is a line reader over the subset Cargo writes, not a TOML parser.** ADR-007
  forbids this tool a dependency, and the file is machine-generated in one shape: `[[package]]`
  headers and unindented `key = "value"` lines. A `[[package]]` with no `source` is a path or
  workspace member — the shim's own crate — and is not a third-party dependency to attest; that is
  Cargo's own distinction, not a heuristic.
- **The sweep covers the whole working tree**, minus build output, VCS state, `target/` and one
  named subtree. `vendoredAssets` scopes its inverse check to `src/` because DEP015 is about what
  ships and `src/` is where shipped assets live; a crate tree has no such home — FS-11 §5.3 names
  where the *built library* goes and says nothing about its sources. Two consequences, both
  deliberate. It reads the **filesystem, not the index**, so an uncommitted lock counts: that is the
  direction that makes DEP017 worth having, because the commit that first brings a crate tree into
  the repo is the one that has not declared it yet. And the whole-tree scope means a `Cargo.lock`
  anywhere outside that one subtree is a DEP017 — a crate tree in the repo is a crate tree, wherever
  it sits.
- **`"linked": false` is the exception that is written down.** It marks a crate the lock resolves and no
  shipped library contains, so that a release's list can leave it out; it is attested like the others. A
  new crate has no mark and is listed. The 46 marks were computed from the lock, the dependency kinds and
  targets on crates.io and each crate's own `proc-macro` line, for the four targets, and agree with the
  tree ADR-019 measured with `cargo tree`.
- **The one exception is the unpublished discovery notes**, the discovery memos' measurement inputs
  (`NativeComponentScanner.ProbeRoot`). The spike probes there carry a `Cargo.toml` and no lock, and
  ADR-019 decision 7 tells a future version bump to **re-run** them — which writes a lock. Nothing
  under `docs/` reaches a shipped artifact, so that lock is a measurement of an upstream rather than
  a tree this repo builds; DEP017 would tell its author to declare a `nativeComponents` entry for a
  component that ships nothing, which is the wrong remedy in both directions. `.gitignore` covers
  the same two paths, so the carve-out only ever applies to scratch on a developer's disk. Nowhere
  else is exempt, and widening this is a decision, not a convenience.

## 12. `packagedNatives` — what is inside the prebuilt libraries

SkiaSharp and HarfBuzzSharp bring native libraries that somebody else compiled from some twenty projects.
The packages are MIT, and that is the licence of the wrapper. ADR-022 read the libraries; this section keeps
the result and looks again on every build, in the restored packages, which is why it costs a `check` some
seconds.

| field | what it is |
|---|---|
| `id` / `version` | the library, and the package version its parts were read at |
| `packages` | the packages that bring it, one per platform family |
| `parts[].in` | the families (`linux`, `osx`, `win`) whose library holds the part; `[]` says it was looked for and is in none |
| `parts[].probes` | ASCII texts that are in a library when the part is compiled into it. A NUL at the end marks the end of a symbol name, so that `listen` is not found in `listener` |
| `parts[].evidence` | where the claim was read from, for a part that leaves no text; then the gate cannot check it |
| `parts[].offListReason` | why a licence outside `allowedLicences` is in the download all the same |

Three rules:

1. **A part that is in a library passes the licence rules.** A banned family fails whatever stands beside it
   (DEP005). A licence that is only not on the list needs its `offListReason` (DEP004): the library comes
   whole, so the choice is to say it or to leave the package. `GPL-3.0-or-later WITH GCC-exception-3.1` counts
   as its own licence and not as the GPL. A part that is in no library is not asked.
2. **The record matches the files** (DEP019). An absent part may leave none of its texts in any library. A
   present one leaves one in at least one library of each of its families, and in none of the others: a
   compiler can turn a short text into code, so not every architecture keeps every text.
3. **Every prebuilt library is measured, at the version that ships** (DEP020). So a new version of SkiaSharp
   stops the build until somebody has read what is in it.
