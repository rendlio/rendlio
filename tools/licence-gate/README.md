# licence-gate — design note

The CI gate that makes the FS-00 §5 dependency licence policy load-bearing, as FS-12 §15.6
requires. **Policy of record: [`spec/dependency-policy.json`](../../spec/dependency-policy.json)**
(the machine-readable form of FS-00 §5, including the licence attestation for every dependency).
This README is the build contract for the tool plus the acceptance tests it must pass. Where it
states bytes, they are normative. Why it exists in this shape rather than as a third-party
package: [`docs/adr/007-licence-policy-gate.md`](../../docs/adr/007-licence-policy-gate.md).

**Status: implemented.** `check` and `self-test` run in CI on every build
(`.github/workflows/build.yml`), before the build, so a banned dependency fails in seconds.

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

Three inputs, all already in the repo:

| Input | What it contributes |
|---|---|
| every `packages.lock.json` (one per project, 37 today) | the resolved graph per project per framework — `Direct`, `Transitive` and `CentralTransitive` entries all count; `Project` entries are project references and are skipped |
| `Directory.Packages.props` | every `PackageVersion` pin, including pins nothing references yet |
| `spec/dependency-policy.json` | the policy: allowed licences, banned licences, banned ids, CI-only tools, and one recorded licence attestation per package |
| the local NuGet cache (`$NUGET_PACKAGES` or `~/.nuget/packages`) | each restored package's own nuspec, for the licence cross-check |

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
  `patterns`, `licence` and `evidence` on every CI-only tool. `evidence` is the FS-00 §5
  "licence check recorded" requirement in machine form — it must say where the licence was read
  from, because seven of the repo's packages declare no SPDX expression at all and can be
  admitted no other way.
- Unknown fields are rejected. Entries are listed in **ordinal order by id** with no duplicates,
  so adding a dependency is a one-line diff.
- The policy is a **mirror of pins ∪ graph**: an entry matching neither is stale and fails.

## 4. CLI contract

```
usage:
  licence-gate [check]   [--repo-root <path>] [--require-nuspec | --no-nuspec-check]
  licence-gate self-test [--repo-root <path>]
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
- Findings → stderr, one per line, sorted by (file, code, text). Summary → stdout. All paths in
  output are repo-relative with forward slashes on every OS. No timestamps, durations or
  machine/user details in any output.
- Exact summary lines (stdout):
  - clean: `licence-gate: dependency policy clean — {p} packages across {j} projects, {n} nuspec licences cross-checked, 0 errors`
  - violated (after the findings): `licence-gate: {e} error(s) — dependency policy violated`
  - unreadable input (after the findings): `licence-gate: {e} error(s) — an input could not be read, so no verdict was reached`
  - self-test, per scenario: `  ok    {name} -> {codes}` / `  FAIL  {name} -> expected {codes}, got {codes}`
  - self-test, pass: `licence-gate: self-test passed — {n} scenarios, every deliberate violation was caught`
  - self-test, fail: `licence-gate: self-test FAILED — {f} of {n} scenarios did not produce the expected findings`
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
| DEP001 | An input could not be read or is not the shape expected (policy file, a lock file, the pins file), or an input is missing entirely — no lock file anywhere, or no `Directory.Packages.props`. Exit 2, no verdict. |
| DEP002 | The policy file is malformed: bad JSON, unsupported `version`, missing/unknown field, bad `restriction`, `projects` without `projects-only` (or vice versa), duplicate id, ids out of ordinal order. |
| DEP003 | A resolved package — or a `Directory.Packages.props` pin — has no entry in the policy file. Fail-closed: record the licence and the ADR. |
| DEP004 | The recorded licence is not in `allowedLicences`. |
| DEP005 | A banned licence family — either a package's recorded licence, or `allowedLicences` itself being widened to one. |
| DEP006 | A package id matches `bannedPackagePatterns` (`iText*`, `HyperFormula*`, `*GPL*`), whether resolved or merely pinned. |
| DEP007 | A `not-in-src` package appears in a `src/**` project's graph. |
| DEP008 | A `projects-only` package appears in a project outside its allowed list. |
| DEP009 | A CI-only tool appears as a NuGet dependency (the message names the project, and says so explicitly when it is under `src/`), or is listed under `packages`. |
| DEP010 | A policy entry matches nothing in the graph and nothing in the pins — stale; remove it. |
| DEP011 | The restored package's own SPDX expression disagrees with the recorded licence: relicensed, or the entry is wrong. A disjunction (`MIT OR Apache-2.0`) is a choice, so matching one disjunct is enough; a conjunction is not. |
| DEP012 | The restored package declares no licence at all — no SPDX expression, no licence file, no `licenseUrl`. It cannot satisfy FS-00 §5 under any attestation. |
| DEP013 | `--require-nuspec` and the package is not in the local cache, so nothing was cross-checked. |

## 6. The two FS-00 §5 exceptions, as executed assertions

FS-12 §15.6 asks for these to be *verified*, not described:

- **PdfPig is harness-only.** `restriction: projects-only`, `projects: ["tests/Rendlio.Harness"]`.
  The gate asserts it appears in no other project's graph (DEP008). Exact today because nothing
  project-references the harness; if that changes, add the referencing project to `projects`.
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
- `RealRepositoryTests` — runs the exact CI invocations against this repo, asserts the
  cross-check is non-vacuous, asserts the walk sees every lock file, and asserts the committed
  policy still encodes the two FS-00 §5 exceptions and bans what FS-00 §5 bans. Three of its
  assertions cover what the gate itself cannot: that every `apps/` pin is `projects-only` rather
  than the weaker `not-in-src` (ADR-009, ADR-010); that none of those rows names a project
  directory outside `apps/` — DEP008 fires only *outside* `projects`, so a Lane B row naming an
  engine directory silences the gate about precisely what the restriction is for, and that is the
  structural `src/**` floor `not-in-src` gave for free; and that every `projects` entry in the
  policy names a directory with a committed `packages.lock.json` — a `projects` path matching
  nothing is never *outside* the list, so DEP008 cannot see it, and the row silently scopes its
  package to nothing at all.

## 8. `self-test` — why a verb and not just tests

A licence gate that never sees a bad dependency is indistinguishable from a gate that cannot
detect one. `self-test` takes the **real** policy and the **real** graph, injects one deliberate
violation per scenario, and asserts the exact DEP codes come out — through the same
`PolicyEvaluator.Evaluate` that `check` uses. Nothing is mocked.

The matrix (22 scenarios) covers: a clean graph; an unrecorded package; a GPL licence recorded in
the policy, both on a resolved package **and on a pin nothing references**; a licence outside the
allow list, likewise on both surfaces; the allow list itself widened to a copyleft family;
`iText7`; a `HyperFormula` pin; an id with `GPL` in the name; a test-only package reaching `src/`;
PdfPig in `src/`, in another test project, and (clean) in the harness; veraPDF as a `src/`
dependency, as a test dependency, and CycloneDX as a tool dependency; a CI-only tool listed under
`packages`; a relicensed package; a package declaring no licence; an un-restored package; and a
stale entry.

The pin-licence scenarios exist because round-1 review proved that case passed: the pin path
checked the id and the entry's existence but not its licence, and a pin appears in no lock file so
the resolved path cannot reach it. Both surfaces now run the same `CheckRecordedLicence`.

Every scenario is the real graph **plus** one injected violation, so `self-test` is only meaningful
on a base that is already clean — a genuine violation in the repo makes most scenarios fail as
collateral. That is why `build.yml` runs `check` first: under `bash -e` the step aborts there, and
`self-test` never reports off a dirty base.

Because it runs in `build.yml`, the evidence that a GPL package fails the gate is produced on
every build and lives in the CI log — not asserted once in a PR description.
