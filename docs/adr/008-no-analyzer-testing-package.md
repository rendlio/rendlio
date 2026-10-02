# ADR-008 — No analyzer-testing package; the RENDLIO rules are tested against raw compilations

**Status:** accepted (RENDLIO001, RENDLIO002, RENDLIO003 + RENDLIO005, `src/Rendlio.Analyzers`)
**Context:** FS-00 §5 (dependency licence policy), FS-00 §9 + FS-12 §13 (the analyzer rules),
`Directory.Packages.props`

## Decision

`tests/Rendlio.Analyzers.Tests` takes **no new package dependency**. It drives the analyzers
through `Microsoft.CodeAnalysis.CSharp` — already pinned at 4.14.0 for `src/Rendlio.Analyzers` —
building a throwaway `CSharpCompilation` per case and reading back
`GetAnalyzerDiagnosticsAsync`. The harness is
`tests/Rendlio.Analyzers.Tests/AnalyzerHarness.cs`, about sixty lines.

The obvious alternative, `Microsoft.CodeAnalysis.CSharp.Analyzer.Testing.XUnit`, is **not**
adopted.

## Licence check

| Package | Version | Licence | SPDX | Allowed by FS-00 §5 |
|---|---|---|---|---|
| Microsoft.CodeAnalysis.CSharp | 4.14.0 | MIT | `MIT` | yes (already pinned) |

Nothing new enters the SBOM: the analyzer project already resolves this graph, and the test
project reuses the same pin. `CentralPackageTransitivePinningEnabled` has nothing new to pin.

## Why not the testing package

1. **It would be the larger dependency change, not the smaller one.** The 1.1.2 family
   (`Microsoft.CodeAnalysis.CSharp.Analyzer.Testing.XUnit` →
   `...Analyzer.Testing` → `Microsoft.CodeAnalysis.Testing`, `...Workspaces.Common`,
   `...CSharp.Workspaces`, `DiffPlex`, `Microsoft.CodeAnalysis.Testing.Verifiers.XUnit`) is six
   new packages to licence-check and pin, against zero.
2. **Roslyn version skew.** That family pins Roslyn 4.0.x while these analyzers are built against
   4.14.0. Mixing `Microsoft.CodeAnalysis.Workspaces.Common` 4.0.1 with
   `Microsoft.CodeAnalysis.Common` 4.14.0 in one test host is a runtime-binding problem to
   diagnose, not a convenience.
3. **The scope rule needs control the verifier does not hand over.** FS-12 §13's scope is a
   function of the *assembly name*: `Rendlio.Ooxml` is enforced, `Rendlio.Ooxml.Tests` and
   `Rendlio.Harness` are exempt, and `Rendlio.Text`/`Rendlio.Recalc` alone may declare
   `DllImport`. Testing that means compiling the same source under seven different assembly
   names, which is one argument to `CSharpCompilation.Create` and a fight with
   `AnalyzerTest<>.TestState`.
4. **The markup syntax buys little here.** These rules report one diagnostic per reference, so a
   test asserts an id, a severity and a substring of the message. The `{|RENDLIO001:...|}`
   span markup that justifies the verifier pays off for rules with many overlapping spans; it
   is overhead for these.

## Consequences

- The harness is ours to maintain. It is deliberately small, and it does two things the
  verifier's defaults do not: it **fails the test outright** if the snippet does not compile
  (otherwise a "the rule stays silent" case passes for the wrong reason), and it fails on
  `AD0001` so an analyzer that throws cannot read as "found nothing".
- References come from the test host's own shared framework
  (`TRUSTED_PLATFORM_ASSEMBLIES`), so the rules are matched against real BCL symbols rather than
  stubs — `System.Net.Http.HttpClient`, `System.Xml.XmlReader`, `System.Type.GetType(string)`.
- If a future rule genuinely needs code-fix verification, revisit this ADR then — a code-fix test
  is the case the testing package is actually built for. RENDLIO003 was the anticipated candidate
  and turned out not to be one: it ships no code fix, because a fix would have to guess which
  `Features.*` constant the author meant, and the case that actually matters is the one where the
  id is not in `spec/features.yaml` at all — which no code fix can repair.
- Unit tests cannot see whether the analyzers are *attached* to the engine projects, so that is
  pinned separately in `tests/Rendlio.Analyzers.Tests/AnalyzerWiringTests.cs`.
