# ADR-012 — Late-bound COM for the Excel oracle runner; no interop package

**Status:** accepted (`tools/fixture-verdicts`, and binding on `Rendlio.Harness.OracleRunner`
before it takes any dependency)
**Context:** FS-13 §2.1 (the oracle rig), FS-13 §2.2 (the export runner and its pinned COM
settings), FS-00 §5 (dependency licence policy: MIT / Apache-2.0 / BSD / OFL only, licence check
recorded in `docs/adr/`), ADR-007 (`tools/licence-gate` + `spec/dependency-policy.json`),
`docs/DEVELOPMENT.md` §3 (discovery runs go through the oracle rig, and the driver is committed
the turn it is built)

## Decision

`Rendlio.Harness.OracleRunner` (FS-13 §2.2) drives desktop Excel through **late-bound COM** —
`Type.GetTypeFromProgID("Excel.Application")` plus `Type.InvokeMember` over IDispatch — and takes
**no package reference of any kind** for it. In particular it does not reference
`Microsoft.Office.Interop.Excel` or any other Office primary interop assembly.

This is not a new pattern being chosen on paper. It is the pattern already committed and running in
this repo, extended by one call.

## What the committed driver does today

`tools/fixture-verdicts probe` is the repo's COM driver, named as such by
`docs/DEVELOPMENT.md` §3 step 2 ("`tools/fixture-verdicts probe` is the committed COM driver for
the open-or-refuse question, and extending it beats writing a third one"). Read from the code rather
than from its description:

| Fact | Where |
|---|---|
| Excel is reached over IDispatch: `Type.GetTypeFromProgID("Excel.Application")`, then `InvokeMember` with `GetProperty` / `SetProperty` / `InvokeMethod` | `tools/fixture-verdicts/ExcelProbe.cs` |
| The project has **zero** `PackageReference`s, stated in the csproj as a requirement rather than an accident | `tools/fixture-verdicts/fixture-verdicts.csproj` |
| Its resolved graph is empty — `"net10.0": {}` | `tools/fixture-verdicts/packages.lock.json` |
| It applies the FS-13 §2.2 pinned settings verbatim: `AutomationSecurity = msoAutomationSecurityForceDisable` (3), `DisplayAlerts = false`, `AskToUpdateLinks = false`, `Workbooks.Open(…, CorruptLoad: xlNormalLoad)` | `tools/fixture-verdicts/ExcelProbe.cs` |
| It is `[SupportedOSPlatform("windows")]`, and its `check` verb still builds and runs on a machine that has never had Office installed | `tools/fixture-verdicts/ExcelProbe.cs` |

What the oracle runner adds to that is one more late-bound call —
`Workbook.ExportAsFixedFormat` — on the same object graph the probe already opens and closes. The
probe answers "does Excel load these bytes"; the runner answers "and what PDF does it print". The
binding mechanism does not change between those two questions.

## The licence question, and why this decision dissolves it

FS-00 §5 admits MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause and OFL-1.1, and nothing else; CONTRIBUTING.md
restates it and requires an ADR note for every package added. `Microsoft.Office.Interop.Excel` is a
Microsoft-distributed interop assembly and is not published under any of those five licences, so
taking it would need an explicit, argued exception to the allow-list rather than an ordinary
attestation row.

**This ADR does not evaluate or attest that package's terms, because it does not take that
package.** Recording a licence for a dependency means reading that dependency's own licence
declaration and writing down what it says; nothing here does that, and nothing here should be read
as having done it. The decision above removes the question rather than answering it: with no package
in the graph, `spec/dependency-policy.json` has no dependency to attest and `tools/licence-gate` has
nothing new to check.

The Office licence that *is* in play is the operator's own Microsoft 365 / Office licence on their
own machine, which FS-13 §2.1 registers as a property of the rig. That is a licence the operator
holds, not a dependency this repository redistributes, and §2.1 says in terms that there is no
per-account assignment to record.

### Why the veraPDF / AFL++ precedent does not fit

The reflex reading is "Excel is an external tool the pipeline invokes, like veraPDF (FS-12 §15.6)
and AFL++ (ADR-005) — so give it a `ciOnlyTools` row and move on". That analogy produces the wrong
artefact, for three reasons:

1. **The process boundary is not the distinguishing feature here.** veraPDF and AFL++ are carved out
   because they are invoked as separate processes instead of being linked. COM automation is
   *already* an out-of-process boundary: `EXCEL.EXE` is a separate process either way, and the PIA
   would not change that — it would only change how this repo names the members it calls. So the
   carve-out's own reasoning does not reach the question the PIA raises.
2. **A `ciOnlyTools` row is an attestation.** The schema requires `licence` and `evidence` on every
   entry (ADR-007), which is exactly the licence evidence this decision declines to author. A row
   asserting terms nobody read would be worse than no row.
3. **CI never invokes Excel.** veraPDF and AFL++ run in workflows. The rig is operator-run on a
   licensed Windows machine (FS-13 §2.1) and is explicitly not a CI step —
   `tools/fixture-verdicts` draws the same line between its `check` verb (CI, any OS, no Excel) and
   its `probe` verb (Windows, licensed Excel, operator-run). "CI-only tool" is the wrong category
   for something CI cannot run.

## The gate entry

`spec/dependency-policy.json` gains one `bannedPackagePatterns` glob:

```jsonc
"Microsoft.Office.Interop.*"
```

Strictly, the gate was green before this and stays green after it — nothing in the tree matches, so
the pattern fires on nothing today. That is the point. It is the same move ADR-005's AFL++ row
makes in the other direction and for the same stated reason: "recorded here so that is an executed
assertion rather than a sentence in an ADR". Without it, this decision is prose that a later change
can contradict silently; with it, adding the PIA is **DEP006** in seconds, before the build, and the
person adding it has to come back and amend this document.

Nothing else in the policy file changes. No package entry is added, because no package is added.

## What late binding costs, recorded honestly

It is not free, and the cost is worth writing down because it is invisible until someone writes the
first call:

- **No named arguments.** IDispatch late binding is positional, so `Workbooks.Open`'s fifteen
  parameters are passed by ordinal with `Type.Missing` in the gaps — see the ordinal list committed
  as a comment in `ExcelProbe.cs`. `ExportAsFixedFormat` has the same shape. A miscounted position
  is a silent wrong argument rather than a compile error, which is why FS-13 §2.2's pinned settings
  are worth asserting in a test rather than trusting to review.
- **No compile-time member checking.** A typo in a member name is a run-time
  `MissingMethodException`, not a red build.
- **No enum constants.** `msoAutomationSecurityForceDisable` and `xlNormalLoad` are hand-declared
  integers (`3` and `0`), with the spelled-out name in a doc comment beside each.

What it buys, against those three: the harness builds and its non-Excel verbs run on Linux CI and on
any machine without Office; the licence question above never arises; and the dependency graph the
licence gate polices stays exactly as wide as it is.

## Scope limits

- **Harness only, never shipped.** No `src/Rendlio.*` project may reach Excel by any binding. The
  engine is a from-scratch renderer with no Office on the machine — that is the product — and
  FS-13 §2's rig exists to produce the ground truth it is scored against, not to participate in
  rendering.
- **Windows only, operator-run.** The COM path is `[SupportedOSPlatform("windows")]` and is never a
  CI step. Any project carrying it keeps a non-Excel verb that builds and runs everywhere, as
  `tools/fixture-verdicts check` does.
- **The RENDLIO analyzers do not see `tools/**` or `tests/Rendlio.Harness`, and the rules still
  hold in spirit** — no network, no clock, no randomness. Creating an out-of-process COM server and
  reaping it through `System.Diagnostics.Process` is the one deliberate exception, load-bearing for
  the driver and forbidden to the engine.
- **This ADR is upstream of the runner.** It merges before `Rendlio.Harness.OracleRunner` takes any
  interop dependency, so the runner is built against a decision rather than the decision being
  reverse-engineered from the runner.

## Consequences

- The SBOM does not grow. There is no new package, no new transitive graph, and no new Dependabot
  surface.
- FS-13 §2.2's snippet writes the pinned settings against early-bound
  `Microsoft.Office.Interop.Excel` names, because that is how the Excel object model is documented.
  What is normative there is the **settings** — "these exact values, never varied" — and late
  binding reaches the identical members on the identical objects. Making that explicit in §2.2 is an
  FS edit tracked separately; until it lands, this section is what settles the binding style.
- A future need the late-bound path genuinely cannot meet (COM events, for instance, which want a
  typed sink) is a reason to amend this ADR and argue the allow-list exception on the record — not
  a reason to add the package quietly. The banned-pattern glob is what makes that argument
  unavoidable.
