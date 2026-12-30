# ADR-006 — CycloneDX for the SBOM

**Status:** accepted (`.github/workflows/build.yml`, `.github/workflows/release.yml`); amended
2026-12-30 by ADR-022: a release's list is cut to what the finished files hold
**Context:** FS-12 §15.3 (an SBOM per release), FS-00 §5 (every new package needs a licence
check recorded in `docs/adr/`), CONTRIBUTING.md ("Adding a package requires an ADR note")

## Decision

SBOMs are generated with the **CycloneDX .NET global tool, pinned to 6.2.0**, in two places:

| Workflow | When | Output | `--exclude-dev` |
|---|---|---|---|
| `build.yml` | every PR and push to `main` | `sbom-cyclonedx` artifact, 30-day retention | no |
| `release.yml` | every `v*` tag | `rendlio-<version>.sbom.json`, cosign-signed, attached to the draft release | yes |

`release.yml` already produced a release SBOM; FS-12 §15.3 was satisfied only for releases, and
there is no M1 release, so in practice **no SBOM existed at all**. `build.yml` now produces one
on every build.

## Licence check

| Package | Version | Licence | SPDX | Allowed by FS-00 §5 |
|---|---|---|---|---|
| CycloneDX | 6.2.0 | Apache-2.0 | `Apache-2.0` | yes |

Read from the package's own nuspec: `<license type="expression">Apache-2.0</license>`, with
`licenseUrl` `https://licenses.nuget.org/Apache-2.0` and project URL
`https://github.com/CycloneDX/cyclonedx-dotnet`. Its `packageType` is `DotnetTool` and its nuspec
declares no package dependencies, so it adds nothing to any project's transitive graph.

**It is never a `PackageReference`.** Like veraPDF, it is CI-only: installed as a global tool by
the workflow, invoked, discarded. `spec/dependency-policy.json` records it under `ciOnlyTools`,
and `tools/licence-gate` asserts the id never appears as a NuGet dependency of any project
(DEP009) — including, explicitly, any `src/Rendlio.*` project.

## Why CycloneDX

- It is the format the release pipeline already used, so this is continuity rather than a new
  choice; changing it would have invalidated the cosign-signed artifact shape described in
  `release.yml`'s header.
- CycloneDX and SPDX are the two formats OWASP/NTIA-style consumers accept. CycloneDX has a
  first-class, maintained .NET tool that reads `project.assets.json` directly, so it sees the
  real resolved graph — the same surface `tools/licence-gate` polices from
  `packages.lock.json`. The SPDX .NET tooling has no comparable single-command story.
- Apache-2.0, no transitive graph, no telemetry, no network calls beyond the NuGet restore the
  build performs anyway (GitHub licence resolution is opt-in via `--enable-github-licenses` and
  is **not** enabled — it would need a token, and `build.yml` takes no secrets).

## Pinning, and the option-name break it prevents

The version is pinned. An unpinned `dotnet tool install` inside the supply-chain step of a
supply-chain workflow is unreviewed code with write access to a release artifact.

This is not hypothetical. `release.yml` invoked the tool as
`dotnet-CycloneDX rendlio.sln -o … -fn … -j --exclude-dev`. In CycloneDX 6.x, `--json` and
`--out` are deprecated in favour of `--output-format` and `--output`, and the short form `-j` is
gone: 6.2.0 answers `Unrecognized command or argument '-j'` and exits 1. Because no release has
ever run, nothing caught it. Both workflows now use the current long-form options, and a pinned
version means the next such change surfaces in a Dependabot PR rather than in a release.

## `--exclude-dev`, and why the two workflows differ

Dev-dependency exclusion is **transitive**: excluding `Microsoft.NET.Test.Sdk` and
`xunit.runner.visualstudio` removes their whole subtree. Measured on this repo, the full graph is
**35** components and `--exclude-dev` reduces it to **14** — it drops **21 of 35**, all of them the
xunit/VSTest subtree, because `src/` still has almost no shipping dependencies of its own and
nearly everything else the repo restores reaches it through a test project.

These numbers move whenever `main` does — they were 21/2 when this ADR was written and 24/5 one
rebase later. **Re-measure rather than derive them.** The "drops 19" that survived the first rebase
did so by arithmetic coincidence (21−2 and 24−5 are both 19) while its denominator had already gone
stale, which is exactly how a wrong number looks right.

- `build.yml` therefore does **not** pass it. A 14-component SBOM is not a bill of materials for a
  35-package graph, and the routine SBOM's value is that it covers exactly the same 35 packages the
  licence gate polices, so the two artifacts can be read against each other. The step fails if the
  BOM has zero components, so an empty artifact cannot be uploaded as evidence.
- `release.yml` keeps it: a release SBOM describes what ships. It reads the shipped project and not the
  solution, and since ADR-022 `sbom-merge --package` takes out what was resolved and left no file.

## What CycloneDX cannot see, and what fills it in

`dotnet-CycloneDX` reads `project.assets.json`, so its components are the **NuGet graph**. A
third-party file vendored into the tree and shipped as an `EmbeddedResource` is not a package and
appears in nothing it writes — which is exactly what FS-06 §2 did with eight Carlito/Caladea faces
and their two SIL OFL 1.1 texts (ADR-011). ~3 MB of shipped third-party binary, in no bill of
materials, while `docs/DEVELOPMENT.md` §5 requires vendored OSS to be recorded "in an ADR +
SBOM".

Both workflows therefore run one more step after the generator:

```
dotnet run --project tools/licence-gate -c Release -- sbom-merge --sbom <the BOM just written>
```

It splices in one `type: file` component per declared file, reading every field — including the
SHA-256 — from the provenance manifest `spec/dependency-policy.json` names, so the hash a consumer
verifies has one source in the repo. It refuses to write a BOM the licence gate would reject, and
each step follows it with a `jq -e` assertion that at least one vendored component is present: a
merge step that silently stopped adding them would otherwise upload a BOM that reads as complete.
Contract and rules: `tools/licence-gate/README.md` §9–§10.

`release.yml` gets the same treatment and one more: it hands the merge the finished tool package, so a
vendored file that only tests use is not in a release's list. 1.0.2's named six of those (ADR-022).

## Consequences

- **The SBOM is not byte-reproducible.** CycloneDX stamps `metadata.timestamp` and a random
  `serialNumber` UUID. FS-00 §3 R4 determinism is a property of *engine output*, not of CI
  artifacts, so this is accepted rather than worked around. `--no-serial-number` exists if a
  future reproducibility requirement needs it; the timestamp would still differ.
- **CycloneDX's own licence resolution is weaker than the policy file's.** For
  `Microsoft.NETCore.Platforms` 1.1.0 it emits `"name": "Unknown - See URL"`, because that
  package predates SPDX expressions. That is precisely why `spec/dependency-policy.json` carries
  a written `evidence` attestation per package rather than relying on a scan — see ADR-007.
- **The vendored components are added, not generated.** They come from a manifest a human wrote at
  vendoring time and a gate keeps honest, not from a scan — because there is nothing to scan: a
  `.ttf` carries no licence metadata. The merge is idempotent by `bom-ref` and orders its components
  deterministically, so the step is re-runnable and its output diffable.
- Dependabot's `github-actions` ecosystem does not see a `dotnet tool install --version`, so the
  pin is bumped by hand. It is one line in each of two workflows, and the licence check above is
  re-done at that point.
