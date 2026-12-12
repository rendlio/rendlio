# ADR-005 — SharpFuzz for the FS-12 §14 fuzzing programme

**Status:** accepted (`tests/Rendlio.Fuzz`)
**Context:** FS-00 §5 (dependency licence policy), FS-12 §14 (fuzzing plan), FS-12 §15.6 (licence
policy gate), `.github/workflows/fuzz-nightly.yml`

## Decision

`tests/Rendlio.Fuzz` takes exactly one package dependency: **SharpFuzz 2.3.0**, pinned in
`Directory.Packages.props`. Nothing under `src/` references it, nothing that ships to a consumer
references it, and the harness project is `IsPackable=false`.

The matching **SharpFuzz.CommandLine** instrumentation tool is *not* a package reference. The
nightly workflow installs it with `dotnet tool install --global` and runs it over the published
engine assemblies; it never enters the restore graph, so it cannot become a transitive dependency
of anything.

## Licence check

| Package | Version | Scope | Licence | SPDX | Allowed by FS-00 §5 |
|---|---|---|---|---|---|
| SharpFuzz | 2.3.0 | direct, `tests/Rendlio.Fuzz` | MIT | `MIT` | yes |
| SharpFuzz.Common | 2.2.0 | transitive | MIT | `MIT` | yes |
| dnlib | 4.4.0 | transitive | MIT | `MIT` | yes |
| SkiaSharp | 3.119.0 | transitive, via `src/Rendlio.Layout` and `Rendlio.Charts` | MIT | `MIT` | yes |
| SkiaSharp.NativeAssets.Win32 | 3.119.0 | transitive | MIT | `MIT` | yes |
| SkiaSharp.NativeAssets.macOS | 3.119.0 | transitive | MIT | `MIT` | yes |
| HarfBuzzSharp | 8.3.1.1 | transitive, via `src/Rendlio.Layout` and `Rendlio.Charts` | MIT | `MIT` | yes |
| HarfBuzzSharp.NativeAssets.Win32 | 8.3.1.1 | transitive | MIT | `MIT` | yes |
| HarfBuzzSharp.NativeAssets.macOS | 8.3.1.1 | transitive | MIT | `MIT` | yes |

The first three declare `<license type="expression">MIT</license>` in their `.nuspec`. SharpFuzz's
`.NETStandard2.0` dependency group also lists `System.Memory 4.6.0` (MIT); it does **not** appear
in `tests/Rendlio.Fuzz/packages.lock.json`, because the type is inbox on `net10.0` and the SDK's
conflict resolution drops the package.

**The six Skia/HarfBuzz rows are not a new dependency**; they are an existing one entering one more
project's graph, and they arrived with FS-12 §14.1's `fuzz-svg` target (RE-1238). That target drives
FS-01 §2.1.1's translator, which lives in `src/Rendlio.Layout`, which references `src/Rendlio.Text`
for FS-03 §11's shaping — so referencing the one drags in the other two
packages and their non-mobile native satellites. All six are already recorded unrestricted in
`spec/dependency-policy.json` and are already in the shipped closure, so `tools/licence-gate` has
nothing new to clear; what moved is this table, which is the harness's own record of its resolved
graph. Nothing in the harness calls either package: no fuzz target shapes text or rasterises
anything, and the SVG translator emits path segments rather than pixels (ADR-020 §B.5).

**Amended 2026-12-03 (RE-1244).** Those six rows now have a second route into this graph, and it is
no more a new package than the first was: FS-05 §7 makes chart text "resolved and shaped by
`Rendlio.Text`", so RE-1244 gave `Rendlio.Charts` a `Rendlio.Text` reference when it implemented
§3.1's rendering — and this harness references `Rendlio.Charts` for its ChartML target, so the two
families would resolve here now even without the `fuzz-svg` route. Both are already pinned in
`Directory.Packages.props` and cleared under FS-00 §5. The fuzz scope is otherwise unchanged: no
target reaches either library.

`dnlib` is the IL reader/writer SharpFuzz uses for instrumentation. It arrives even though the
harness itself never instruments anything — the `Fuzzer` runtime type and the `Instrument` API
ship in one assembly. It is inert at run time.

AFL++ itself is installed by `apt` on the CI runner. It is GPL-licensed, and that is fine: it is
an external *tool the pipeline invokes*, in the same category as veraPDF (FS-12 §15.6) — never a
package reference, never linked, never shipped. The GPL ban in FS-00 §5 is a ban on dependencies
of the product.

## Why fuzz at all, and why SharpFuzz

FS-12 §1.1 states the premise the whole module rests on: *"The input file is hostile."* §3 and §4
are the two guards that make that survivable, and both are hand-written byte-level parsers — a ZIP
central-directory reader and a delegating `XmlReader`. Hand-written parsers over attacker bytes are
precisely what coverage-guided fuzzing is for, and FS-12 §14 already commits to it with a nightly
budget and a 24-hour crash SLA.

The alternatives on .NET:

- **SharpFuzz.** The only maintained bridge from managed code to AFL++/libFuzzer. It rewrites the
  IL of the assemblies under test to emit AFL's coverage bitmap, and provides the fork server that
  makes per-execution cost bearable. MIT, no transitive graph outside MIT, actively released
  (2.3.0 is current).
- **No fuzzer — property tests only.** Cheaper, and strictly worse at this job: the bugs being
  hunted are in the handling of byte sequences nobody would think to write down. A property test
  finds the cases its author imagined.
- **Fuzz from outside via the CLI, one process per input.** No dependency at all, but process
  start-up dominates by orders of magnitude and there is no coverage feedback, which reduces AFL to
  random mutation. It would also fuzz the CLI's argument handling rather than the guards.

## What the instrumentation costs the harness's shape

Worth recording because it is not obvious from SharpFuzz's README and it is invisible in every
build that is not instrumented. `sharpfuzz` rewrites each basic block of the assemblies under test
to write a coverage byte through `SharpFuzz.Common.Trace.SharedMem`, a raw pointer that only
`Fuzzer.Run` populates. Engine code reached before `Fuzzer.Run` — or without it, as a naive
single-input reproduction path would do — therefore dereferences null.

So the harness holds one invariant: **no engine code runs outside `Fuzzer.Run`**, including on the
reproduction path, which calls it purely for that setup and ignores the stdin stream it is handed.
`tests/Rendlio.Fuzz/README.md` records the measured symptom; the nightly workflow's
`Reproduction smoke test` step is the guard, because the PR test suite runs uninstrumented and
structurally cannot catch a regression of it.

## Scope limits

- The `PackageReference` is in `tests/Rendlio.Fuzz/Rendlio.Fuzz.csproj` only. A reference from
  anywhere under `src/` fails review — and would breach FS-12 §13's RENDLIO001 scope rule in
  spirit, since SharpFuzz's instrumentation path touches assembly loading.
- The harness is outside `src/Rendlio.*`, so the RENDLIO001–005 analyzers do not see it. It is
  written as if they did: no network, no `Process.Start`, no clock, no randomness. Its one reading
  of ambient state is `ResourceLimits.FromProcessEnvironment()`, which is the FS-12 §5 mechanism
  and is memoised on the first iteration — so every input in a run is measured against the same
  registry and no verdict depends on when it was tried.
- **Skia's** image codecs are an explicit non-target (FS-12 §14.3): they are tracked through CVE
  monitoring (§15.4) rather than fuzzed. That clause is about whose code it is, not about what the
  format is, so it does not bound this project's target list: `PngDecode` drives FS-07 §6's
  first-party `Rendlio.Ir.PngDecoder` over encoded image bytes, and `ImageHeader` drives FS-12
  §11.2's header read — both `live` rows in FS-12 §14.1. What this bullet exists to bound is
  unchanged by them: neither reaches a SkiaSharp decode. Both enter through `Rendlio.Ir`, which has
  no SkiaSharp reference and may not gain one (FS-07 §1) — so fuzzing an image added nothing to the
  dependency scope above. **Amended 2026-11-29 (RE-1225)**: the two image targets landed with FS-07
  §6's decoder; the decision is unchanged, only this description of what the scope contains.
  **Amended again 2026-12-03 (RE-1244)**: this bullet used to add "and no project this harness
  references carries one", and that clause is now false — `Rendlio.Charts` gained a `Rendlio.Text`
  reference when FS-05 §3.1's rendering landed, and `Rendlio.Text` is where SkiaSharp and
  HarfBuzzSharp live. The clause was never what the bullet rested on: what bounds the decision is
  that **no target** reaches a Skia codec, which is a statement about the entry points in
  `FuzzTargets` and not about the reference graph. `Rendlio.Ir`'s own half is unchanged, and it is
  the one FS-07 §1 makes normative.

## Consequences

- More entries in the SBOM, in the test scope rather than the shipping scope — one when this
  ADR was written and nine since RE-1244 (see the licence table's amendment); none of the six
  added there is a package this repository did not already ship.
- Dependabot will propose bumps; each goes through the FS-00 §5 licence check as usual. The
  regression net for a bump is `tests/Rendlio.Fuzz.Tests`, which builds and executes every target
  against the committed seeds on every PR.
- The nightly job stays disarmed until `NIGHTLY_ENABLED` is set (self-hosted runner, minutes
  budget). Until then the harness is exercised only by that test suite and by hand — which is why
  the suite asserts the seed corpora and the workflow matrix, not just the code. The arming
  procedure and its preconditions are the unpublished fuzzing-ops note §2.
- **Linux runners only** (FS-12 OPEN-4, resolved 2026-10-03). The third alternative rejected above
  — one process per input — is also the only arrangement a Windows-native job could use, because
  the fork server that makes the first alternative viable is POSIX. Measured on this project's
  targets, that is 2.5 execs/sec against an in-process ceiling of 4 900–118 000; the method and the
  full numbers are in the unpublished fuzzing-ops note §5. A Windows leg via SharpFuzz's
  `libfuzzer-dotnet` bridge would be a second driver with its own toolchain and its own ADR, not a
  second runner on this one.
