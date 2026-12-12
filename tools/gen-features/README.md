# gen-features — design note

Generator and validator that make `spec/features.yaml` load-bearing. **Specification of record: [`docs/FEATURE-REGISTRY-TOOLING.md`](../../docs/FEATURE-REGISTRY-TOOLING.md)** (schema invariants I1–I12, all check semantics, exact failure messages). This README is the build contract for the tool, plus the acceptance tests it must pass. Where this README states bytes, they are normative.

**Status: implemented** (PR-2, `Rendlio.Report` + `tools/gen-features`). The `check` and `validate` verbs run in CI on every build (`.github/workflows/build.yml`). Clarifications made to the contract during implementation, all recorded in the spec of record:

- GEN004 covers a malformed `features` node (§2 I2).
- REG010 strips markdown code-span backticks before comparing titles; REG009 compares only the leading token of the milestone cell (§6.6).
- `usage: {option} requires a value` is the fifth usage error (§7).
- **Fixture kinds** (§6.5): `spec/fixtures/IR/` is a recognised fixture directory whose REG004 input is `expected.ir.json` rather than `input.xlsx`, resolving FS-08 OPEN-3. `IR` is a fixture directory only — never a feature-id area. **Extended after PR-2** (FS-12 §Fixtures): a directory carrying `gen.json` is a *generated* fixture and that file fills the input slot, so no `input.xlsx` is required. **Extended again** (FS-07 §Fixtures, RE-654): a directory carrying `input.ir.json` is an *emitter* fixture — a hand-authored display list the PDF/PNG emitters play back — and that file fills the slot too. **Extended for FS-10 §8** (RE-684): `spec/fixtures/PARSE/cli-spec-snapshot/` — one directory, known by name — is the *CLI-spec snapshot*, and `cli-spec.json`, the artifact the build emits beside the `rendlio` binary, fills its slot: a golden like an `IR/` fixture's, so a copy of the file anywhere else completes nothing. Outside `IR/` and that directory the three are alternatives, so a directory with none of them still raises REG004 and the finding names every one that would complete it.
- REG005's test-reference match is anchored, so a fixture is not credited for a longer sibling's test (§6.5).
- **REG017** (§6.8, RE-1393): `validate` holds the three corpus flagging readings — unpublished; a maintainer checkout keeps them under `corpus-intake/` — to the flagging probe's own population rule — a measured id the yaml now puts at `M1` has left *O(f)*, so the reading is no longer reproducible and owes a re-take (§9a). Gate-independent; a tree carrying no readings validates.

---

## 1. Project shape

- `tools/gen-features/gen-features.csproj` — console app, `net10.0`, nullable enabled, warnings-as-errors (inherits the repo `Directory.Build.props`). Root namespace `Rendlio.Tools.GenFeatures`.
- One package dependency: **YamlDotNet** (MIT), pinned to an exact version in the csproj; record the licence check in `docs/adr/` per FS-00 §5. Nothing else.
- Parse via YamlDotNet's representation model (`YamlStream`) — it preserves line/column marks, which the failure messages require. Do not use the convenience deserializer.
- Tests: `tools/gen-features.Tests/` (xUnit, `net10.0`), test data under `tools/gen-features.Tests/testdata/`.
- Both projects are members of `rendlio.sln`, so `dotnet build` / `dotnet test` cover them.
- The tool is not analyzer-covered (it is not `src/Rendlio.*`) but MUST behave as if it were: no network, no `Process.Start`, fully offline.
- **One other tool consumes these internals.** `tools/sec-status` (FS-12 §14.6) reads the SEC half of its status through `RegistryLoader`/`Registry` rather than parsing `spec/features.yaml` a second time, via `InternalsVisibleTo` in the csproj. Changing those two types' shape is therefore not purely internal — `tools/sec-status.Tests` is part of their regression net.

## 2. CLI contract

```
usage:
  gen-features [generate] [--repo-root <path>]
  gen-features check      [--repo-root <path>]
  gen-features validate   [--repo-root <path>] [--gate none|G1|G2|G4|G5|G6]
```

- Default verb: `generate`.
- Repo root: `--repo-root` if given; otherwise walk up from the current directory until a directory containing `spec/features.yaml` is found. Failure: `usage: could not locate repo root (no spec/features.yaml above {cwd}) — pass --repo-root`, exit 3.
- `validate` reads the gate from `spec/gate.current` (single line, one of `none|G1|G2|G4|G5|G6`); `--gate` overrides. Missing both → `usage: spec/gate.current not found and --gate not given`, exit 3.
- Findings → stderr, one per line, sorted by (file, line, code). Summary → stdout. All paths in output are repo-relative with forward slashes on every OS. No timestamps, durations or machine/user details in any output.
- Exact summary lines (stdout):
  - generate, file written: `gen-features: wrote src/Rendlio.Report/Features.g.cs ({n} ids)`
  - generate, no change: `gen-features: src/Rendlio.Report/Features.g.cs up to date ({n} ids)`
  - check, success: `gen-features: src/Rendlio.Report/Features.g.cs is fresh ({n} ids)`
  - validate, success: `gen-features: registry valid — {n} ids, {f} fixture directories, gate {gate}, 0 errors`
  - validate, failure (after the findings): `gen-features: {e} error(s) — registry invalid`
- Exit codes: `0` success · `1` findings (stale, or any GEN/REG error) · `2` input unreadable or unparseable (GEN001–GEN003) · `3` usage error · `4` unexpected exception (print the stack trace).

## 3. Input contract

`spec/features.yaml` as specified in `docs/FEATURE-REGISTRY-TOOLING.md` §2. Structural checks GEN001–GEN014 run in **every** verb and short-circuit generation (no output file is written when any structural error exists). Entries with `scope: service` are accepted, validated for shape and uniqueness, and excluded from generation and from fixture coverage.

## 4. Output contract — `src/Rendlio.Report/Features.g.cs`

### 4.1 Identifier mangling

1. Split the id on `-`: `["F", AREA, seg1, seg2, …]`.
2. Identifier = `"F_" + AREA + "_" + concat(Pascal(seg))` over the slug segments.
3. `Pascal(seg)`: first char an ASCII letter → `char.ToUpperInvariant(first) + rest verbatim`; digit-led segment → verbatim.

Examples: `F-LAY-fit` → `F_LAY_Fit` · `F-STY-xf-resolution` → `F_STY_XfResolution` · `F-PDF-17` → `F_PDF_17` · `F-PDF-a2b` → `F_PDF_A2b`. Distinct ids can collide (`F-CHT-pie-3d` vs `F-CHT-pie3d` → both `Pie3d`): detect and fail with GEN011. <!-- registry:ignore -->

### 4.2 Byte-exact golden example (normative)

Given this input:

```yaml
version: 1

features:
  - { id: F-LAY-fit,           area: LAY, title: "fit-to-width/height",       milestone: M1, fs: FS-03 }
  - { id: F-PDF-17,            area: PDF, title: "PDF 1.7 baseline output",   milestone: M1, fs: FS-07 }
  - { id: F-STY-xf-resolution, area: STY, title: "cellXfs/cellStyleXfs group resolution + row/col precedence", milestone: M1, fs: FS-01 }
```

the tool MUST produce exactly (UTF-8, no BOM, LF line endings, trailing newline, 4-space indents):

```csharp
// <auto-generated>
//   Generated by tools/gen-features from spec/features.yaml.
//   Do not edit by hand. Regenerate: dotnet run --project tools/gen-features
// </auto-generated>

#nullable enable

using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace Rendlio.Report;

/// <summary>
/// Feature ids generated from spec/features.yaml (FS-00 §7). The registry is the
/// single source of truth; edit the yaml and regenerate — never this file.
/// </summary>
public static class Features
{
    /// <summary>fit-to-width/height (FS-03, milestone M1).</summary>
    public const string F_LAY_Fit = "F-LAY-fit";

    /// <summary>PDF 1.7 baseline output (FS-07, milestone M1).</summary>
    public const string F_PDF_17 = "F-PDF-17";

    /// <summary>cellXfs/cellStyleXfs group resolution + row/col precedence (FS-01, milestone M1).</summary>
    public const string F_STY_XfResolution = "F-STY-xf-resolution";

    /// <summary>Every registered engine feature id, ordinal-sorted.</summary>
    public static readonly FrozenSet<string> All = new[]
    {
        F_LAY_Fit,
        F_PDF_17,
        F_STY_XfResolution,
    }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, string> s_milestones = new KeyValuePair<string, string>[]
    {
        new(F_LAY_Fit, "M1"),
        new(F_PDF_17, "M1"),
        new(F_STY_XfResolution, "M1"),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Milestone token (M1, M1S, M2, M4, M5, M6 or OUT) for a registered id.</summary>
    public static string MilestoneOf(string featureId) =>
        s_milestones.TryGetValue(featureId, out var m)
            ? m
            : throw new ArgumentException(
                $"Unknown feature id '{featureId}'. Register it in spec/features.yaml and regenerate.",
                nameof(featureId));

    /// <summary>True when the id exists in spec/features.yaml.</summary>
    public static bool IsRegistered(string featureId) => All.Contains(featureId);
}
```

### 4.3 Generation rules

- Constants, the `All` array and the milestone pairs are **ordinal-sorted by id**, regardless of yaml order.
- XML doc comments: escape `&` → `&amp;`, `<` → `&lt;`, `>` → `&gt;` in titles; quotes and non-ASCII (`–`, `→`) pass through.
- `scope: service` entries are omitted everywhere.
- Empty registry edge (never expected, must not crash): emit `Array.Empty<string>().ToFrozenSet(StringComparer.Ordinal)` and `Array.Empty<KeyValuePair<string, string>>().ToFrozenDictionary(StringComparer.Ordinal)` in place of the collection initialisers, no constants.
- The header comment is fixed text — no timestamp, no tool version, no entry count, no paths beyond those shown.
- **Write-if-changed:** before writing, compare the rendered content with the existing file after normalising `\r\n` → `\n` on both sides; identical → do not touch the file (print the `up to date` line). Recommend `src/Rendlio.Report/Features.g.cs text eol=lf` in the engine repo's `.gitattributes`.

## 5. Determinism requirements

Output MUST be byte-identical for identical input across OS, machine, user, locale, time zone and repeated runs:

- No `DateTime`, environment values, absolute paths or tool version in the output (also analyzer-spirit: RENDLIO002).
- All casing and formatting via invariant culture (`char.ToUpperInvariant`, `CultureInfo.InvariantCulture`). Turkish-I hazard: under `tr-TR`, `ToUpper('i')` is `İ` — a culture-sensitive call would corrupt identifiers; AT-03 exists to catch exactly this.
- Input entry order is irrelevant: the generator sorts (AT-09).
- Line endings are LF as written bytes; comparisons (write-if-changed, `check`) normalise newlines first so CRLF working copies do not thrash.

## 6. `check` mode

Render the file in memory, read `src/Rendlio.Report/Features.g.cs`, compare after `\r\n` → `\n` normalisation (BOM or any other byte difference counts as stale). Equal → success line, exit 0. Different → `GEN100: src/Rendlio.Report/Features.g.cs is stale relative to spec/features.yaml — run: dotnet run --project tools/gen-features`, exit 1. Missing → `GEN101: src/Rendlio.Report/Features.g.cs not found — run: dotnet run --project tools/gen-features`, exit 1. `check` never writes.

## 7. `validate` mode

Implement checks REG001–REG017 exactly as specified in `docs/FEATURE-REGISTRY-TOOLING.md` §6 (semantics) and §7 (messages): the reference scan with its scan roots, exclusions (`**/*.g.cs`, `spec/features.yaml`, `tools/gen-features/**`, `tools/gen-features.Tests/**`) and the `registry:ignore` line token; fixture coverage against the gate mapping (M1/M1S/OUT → G1, M2 → G2, M4 → G4, M5 → G5, M6 → G6; gate `none` skips REG002); fixture well-formedness; orphan detection; and the FS-module table match including consumed rows (`owned by FS-NN`) and numbered headings (`## 10. Feature registry entries`); and the committed-corpus-reading cross-check of §6.8 (REG017) with its three named subjects, its skip-if-absent rule and its shape tolerance. `spec/fixtures/HARNESS/` is exempt from fixture checks. Do not invent additional checks or reword messages — the spec's message table is the contract, and tests assert it verbatim.

## 8. How it runs

Locally (from anywhere inside the repo):

```bash
dotnet run --project tools/gen-features                # regenerate after editing spec/features.yaml
dotnet run --project tools/gen-features -- check       # what CI will do
dotnet run --project tools/gen-features -- validate    # gate from spec/gate.current
dotnet run --project tools/gen-features -- validate --gate G1   # preview the G1 fixture backlog
```

Workflow: edit yaml → run generator → commit **both** `spec/features.yaml` and `src/Rendlio.Report/Features.g.cs` in the same PR. The generated file is committed and never produced during `dotnet build` (rationale in the spec §3.3).

CI (engine repo, before build/test):

```yaml
      - name: Feature registry — generated file fresh, registry valid
        run: |
          dotnet run --project tools/gen-features -- check
          dotnet run --project tools/gen-features -- validate
```

plus, while `spec/gate.current` is `none`, the informational backlog step from the spec §8 (`validate --gate G1` with `continue-on-error: true`).

## 9. Acceptance tests

All in `tools/gen-features.Tests/`; goldens in `testdata/`. The suite MUST pass before the tool's PR merges.

| # | Test | Arrange / assert |
|---|---|---|
| AT-01 | Golden generation | `testdata/sample.features.yaml` (the §4.2 input) → output equals `testdata/Features.golden.cs` byte-for-byte after newline normalisation. `testdata/Features.golden.cs` was generated by the tool and verified byte-identical to the §4.2 listing in this file |
| AT-02 | Golden compiles | `testdata/Features.golden.cs` is a `<Compile>` item of the test project (it does not reference `Rendlio.Report`, so no type clash); `dotnet build` proves validity, plus a smoke assert that `Features.All.Count == 3` and `Features.MilestoneOf(Features.F_PDF_17) == "M1"` against the compiled golden |
| AT-03 | Culture determinism | Generate with thread culture and UI culture forced to `tr-TR`; bytes identical to an invariant-culture run |
| AT-04 | Repeatability + write-if-changed | Two consecutive `generate` runs: identical bytes; second run leaves `LastWriteTimeUtc` unchanged and prints the `up to date` line |
| AT-05 | Order independence | Input with entries shuffled (and area blocks interleaved) → identical output bytes to AT-01 |
| AT-06 | Mangling table | Unit-test the mangler: `F-LAY-fit`→`F_LAY_Fit`, `F-STY-xf-resolution`→`F_STY_XfResolution`, `F-NUM-bool-error`→`F_NUM_BoolError`, `F-PDF-17`→`F_PDF_17`, `F-PDF-a2b`→`F_PDF_A2b` |
| AT-07 | Collision | Input containing `F-CHT-pie-3d` and `F-CHT-pie3d` → exit 1, stderr contains the exact GEN011 message with identifier `F_CHT_Pie3d` <!-- registry:ignore --> |
| AT-08 | Structural errors | Table-driven: one bad input per code GEN003–GEN010, GEN012–GEN014 → exit 1 and the exact message from the spec §7 (including line numbers for GEN010) |
| AT-09 | XML escaping | Title `alpha & "beta" <gamma>` → doc comment reads `alpha &amp; "beta" &lt;gamma&gt;`; output included in a compile check |
| AT-10 | `check` fresh/stale/missing | Fresh file → exit 0 and the `is fresh` line; one flipped byte → exit 1 GEN100; deleted file → exit 1 GEN101 |
| AT-11 | `check` CRLF tolerance | Convert the fresh generated file to CRLF on disk → `check` still exits 0 |
| AT-12 | REG001 + escape hatch | Temp repo with a `src/**.cs` line referencing `F-LAY-no-such` → exit 1, exact REG001 with `{path}:{line}`; same line suffixed `// registry:ignore` → clean <!-- registry:ignore --> |
| AT-13 | Gate logic | Entry milestone `M4`, no fixtures: `validate --gate G1` passes, `--gate G4` yields REG002; entry milestone `OUT`, no fixtures: REG002 at `--gate G1`; `--gate none` yields no REG002 at all |
| AT-14 | Fixture checks | Temp `spec/fixtures/` trees triggering each of REG003, REG004 (missing `input.xlsx`, missing `README.md`), REG005, REG006, REG013 with exact messages; `HARNESS/` present and untouched; the `IR/` fixture kind accepted without `input.xlsx` but still REG004'd when its golden is missing; the generated kind accepted with `README.md` + `gen.json` and no workbook, and the emitter kind accepted with `README.md` + `input.ir.json`, both still REG004'd when the directory has no input at all or no README, and neither file ever standing in for an `IR/` golden; REG005's anchored match |
| AT-15 | FS-table checks | Minimal `docs/FS/FS-99-test.md` with heading `## 10. Feature registry entries`, one owned row, one consumed row (`(consumed; owned by FS-98)`), one `H-*` row: exercise REG007, REG008, REG009, REG010, REG011, REG016; `H-*` row ignored |
| AT-16 | Usage errors | Unknown verb, bad `--gate` token, missing gate file, unlocatable repo root → exit 3 with the exact `usage:` messages |

AT-17 (added in implementation): `RealRepositoryTests` runs `check` and `validate` against THIS repository and asserts exit 0, dumping stderr on failure. Every other test works in a temp tree so the suite stays stable as the registry grows; without AT-17 the invocation CI actually gates on had no coverage at all.

AT-18 (added in test): GEN001 is the one structural code AT-08 does not reach — it fires on an I/O failure rather than on file content. `StructuralTests` puts a directory where `spec/features.yaml` belongs (the one unreadable-path trigger Windows and Linux agree on) and asserts `RegistryLoader.Load` returns the exact GEN001 line with `Unreadable: true`, which is what separates exit 2 from exit 1.

AT-19 (added in RE-1393): `CorpusReadingTests` drives REG017 in a temp tree — a reading measuring a promoted id is the exact §7 message, several promoted ids are one finding with the ids ordinal-sorted, one finding per reading that carries the id, both reading shapes read, a re-taken reading passes, the superseded 2026-10-30 artifact is not a subject, and a tree with no readings validates. `RealRepositoryTests` carries its census half: REG017's subject list and the harness census's `CurrentReadings` are two copies of one list, and nothing else would notice them drifting.

CI integration smoke (not a unit test): the workflow itself runs `check` + `validate` against the real repo — with 216 entries the whole run must stay comfortably under 10 seconds; there is no other performance requirement.

## 10. Definition of done for the tool PR

Per CONTRIBUTING.md: the tool + the full AT suite green + `rendlio.sln` updated + the CI steps added + the YamlDotNet licence-check ADR in `docs/adr/` + `src/Rendlio.Report/Features.g.cs` generated from the real `spec/features.yaml` and committed + `spec/gate.current` seeded with `none` + the `.gitattributes` line for the generated file. **All of the above landed in PR-2.** If any contract in this README has to change, change the README (and `docs/FEATURE-REGISTRY-TOOLING.md` where affected) in the same PR — the docs and the tool must never disagree.
