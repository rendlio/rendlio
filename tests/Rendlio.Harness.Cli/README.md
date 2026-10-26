# `harness` — the FS-13 differential-harness CLI

The `harness <verb>` front end of [FS-13 §7](../../docs/FS/FS-13-corpus-oracle-harness.md). FS-13 is
the contract; this file is the build contract and the record of the choices FS-13 delegates.

```
dotnet run --project tests/Rendlio.Harness.Cli -- validate
dotnet run --project tests/Rendlio.Harness.Cli -- --help
```

Assembly name is `harness`, so the built binary is invoked exactly the way FS-13 §7 writes it.

## 1. Project shape

- `tests/Rendlio.Harness.Cli/Rendlio.Harness.Cli.csproj` — console app, `net10.0`, nullable enabled,
  warnings-as-errors (inherits the repo `Directory.Build.props`). Root namespace
  `Rendlio.Harness.Cli`, assembly name `harness`, `IsPackable=false`.
- A member of `rendlio.sln`, so `dotnet build` covers it, `dotnet restore rendlio.sln` warms its
  packages for `tools/licence-gate`, and it cannot rot silently.
- Two references, both load-bearing:
  - **YamlDotNet** (ADR-004, the existing 16.3.0 pin) for the `meta.yaml` sidecars.
    `spec/dependency-policy.json` restricts it to `not-in-src`, which this is.
  - **`tools/gen-features`** for `RegistryLoader`, so FS-13 §1.3 rule 3 checks feature tags with the
    registry's own parser rather than a second one that could disagree with it. `tools/sec-status`
    already does this, for the same reason; the reach is confined to `FeatureRegistry.cs`.
- `tests/Rendlio.Harness.Cli.Tests` is the acceptance suite and the way `dotnet test` reaches this
  tool. It has a row of its own in `spec/test-assemblies.json`.

### Why not inside `tests/Rendlio.Harness`

That project is an xUnit assembly holding the hostile-input byte factories FS-12 names, and its
csproj records why it references no engine project. Making it also the harness executable would ship
a test suite inside a gate binary and give one assembly two jobs. Every tool in this repo is a
`tools/X` + `tools/X.Tests` pair instead, and this follows it. `dotnet test tests/Rendlio.Harness`
is untouched, and its 93-test floor in `spec/test-assemblies.json` is unchanged.

### Cluster: FAMILY-SHARED HARNESS

Everything here is format-agnostic measurement machinery. No Excel specifics, no COM, and **no
compile-time dependency on the Excel-rig cluster** (`Rendlio.Harness.OracleRunner`, FS-13 §2.2) —
ever. The dependency runs the other way. When the rig runner needs `CorpusMeta` or the HRN table,
that is the point at which they are lifted into a `Rendlio.Harness.<Part>` library, with its
requirements in hand rather than guessed at now.

### Determinism

Not under `src/`, so the `RENDLIO001`–`005` analyzers do not see this project. It behaves as if they
did: no network, no `Process.Start`, no clock, no randomness. Directory enumeration is ordinal-sorted
and diagnostics are emitted in entry order then rule order, so two runs over one corpus produce
identical bytes — which is what makes a CI log diffable and a diagnostic reproducible on another box.
The one quantity that needs a date is `referenceDate` in `spec/harness-config.yaml`, which is data.

## 2. Verbs

All eight verbs of FS-13 §7 parse and route. `validate` is implemented; the other seven exit `2`
naming themselves and their FS section.

| Verb | Status |
|---|---|
| `harness validate` | implemented |
| `harness coverage` | routes, exit 2 |
| `harness oracle-export [--build <b>]` | routes, exit 2 |
| `harness rebaseline --old <b1> --new <b2>` | routes, exit 2 |
| `harness score --profile <p> [--ids …]` | routes, exit 2 |
| `harness run --nightly` | routes, exit 2 |
| `harness competitors [--name <n>]` | routes, exit 2 |
| `harness export-benchmarks` | routes, exit 2 |

**Why the unimplemented seven route rather than not existing.** The grammar is the contract a
workflow and an operator's muscle memory are written against, and it is settled once. A dispatcher
grown a verb at a time spends the whole of M1 answering `harness rebaseline` with "unknown verb",
which reads exactly like a typo and sends the reader looking for one.

Two global options are not in §7's table because they are not verb-specific; FS-13 §7 records them
beside the table:

| Option | Default |
|---|---|
| `--corpus <dir>` | `paths.corpus` from `spec/harness-config.yaml` |
| `--repo-root <dir>` | the nearest ancestor directory holding `rendlio.sln` |

`--help` (or `-h`) **anywhere** on the line writes the grammar and exits `0`, before the verb is
parsed — so `harness rebaseline --help` answers the question rather than reporting an option
`rebaseline` does not take. It is the first thing typed after one of the seven routing verbs exits
`2` pointing at the grammar.

## 3. Exit codes

FS-13 §4.2, and **not** the engine's ladder of FS-10 §4:

| Code | Meaning |
|---|---|
| 0 | pass |
| 1 | gate failure — the corpus, or a gate over it, said no |
| 2 | infrastructure error — nothing was judged |

The two ladders collide on `1` and `2` with different meanings, which is why the distinction is
worth stating twice: a workflow reading a harness `2` as the engine's "unsupported content present"
would treat a missing corpus as a fidelity result.

Everything upstream of the corpus having spoken is a `2`: a command line that does not parse, a
configuration that will not load, a registry that will not read, a corpus root that is not there, a
corpus root holding no entries, a verb this build cannot carry out, and any unforeseen exception.
**A run that judged nothing never exits 0** — that is the same rule `tools/test-gate` exists for, and
an empty-tree pass is worse than no gate because it produces a green line saying so.

A `warn`-severity HRN does not fail the run; an `error`-severity one does. FS-13's Warning-codes
table owns which is which.

## 4. `harness validate` — FS-13 §1.3

Enumerates every `<tier>/<id>/` directory under the corpus root (§1.2: tiers are `public/` and
`confidential/`), then applies §1.3's five rules and §1.4's size bands to each. **Every violation is
reported**, because §1.3 says "all violations are errors" — a sidecar with three problems produces
three lines. The one exception is a sidecar that will not parse: nothing after that can be read, so
it produces exactly one `HRN005` and the entry is excluded, which is §1.3's own consequence.

| Rule | Checked | Code |
|---|---|---|
| 1 | `id` matches `^(PUB\|CNF)-\d{4}$`; the prefix matches the tier; the id matches its directory (§1.1 makes the blob prefix the id); the id is unique across both tiers | `HRN005` |
| 2 | `sha256` is 64 hex characters and equals the SHA-256 of `workbook.xlsx` | `HRN005` |
| 3 | every `features` entry exists in `spec/features.yaml` | `HRN006` |
| 4 | `permissionRef` present, and the document exists, for `kind: contributed`; present for `kind: confidential` | `HRN005` |
| 5 | `kind: public-licence` carries `url` and an SPDX `licence` from the approved redistribution list | `HRN005` |
| §1.4 | the declared `sizeClass` agrees with the workbook's length | `HRN005` |
| §1.2 | a tier directory holds `<id>/` directories and nothing else — a file lying directly in one is named, not skipped | `HRN005` |

Rules 1, 2, 4, 5 and the §1.4 check ride on `HRN005` because FS-13's table gives them no code of
their own and HRN005's own "When" column reads "Sidecar validation failure". Rule 3 has `HRN006` by
name. **No code is invented here**: a genuinely new HRN is an edit to FS-13's Warning-codes table in
the same change.

### The sidecar shape is closed

An undeclared key is a violation, not a shrug — the rule `tools/gen-features` already applies to
`spec/features.yaml`. Every field of §1.3 changes what a run does (`smoke` selects the PR-time set,
`locale` becomes `--culture`, `features` feeds the coverage matrix), so a sidecar carrying
`smokes: true` is a file that silently left the smoke set.

### Rule 4, and what `validate` cannot see

`permissionRef` resolves against the repo root, per FS-13 §1.5's `legal/permissions/` and §1.3's own
example. That tree does not exist in this repo yet and no `kind: contributed` corpus file does
either; this is the check that makes the evidence arrive with the first one.

**Containment is asserted, not assumed** (`OPEN-11`). `Path.Combine` returns its second operand
unchanged when that operand is rooted — on Windows and on Linux both — so a reference of
`C:/Windows/win.ini` or `../../../../etc/hostname` would otherwise satisfy the rule against a file
the repo does not carry, on whichever box happened to run the gate. A reference that is rooted or
climbs out with `..` is `HRN005` under its own reason. Rooted is judged from the characters rather
than by `Path.IsPathRooted`, which answers differently on the two operating systems this repo gates
on (`docs/DEVELOPMENT.md` §6 checklist row 2): one sidecar gets one verdict everywhere.

For `kind: confidential`, §1.3 rule 4 asks a deliberately different question — the document is
"present in the confidential legal store", which §1.6 places in a separate container this process
cannot reach. So presence of the reference is all `validate` asserts. Asserting more would be a check
that passes by pretending.

### Three things FS-13 does not state

They are `OPEN-9`, `OPEN-10` and `OPEN-11` in FS-13's Open-decisions table, implemented here as the
fallback each row documents, and all three fail the run under `HRN005` rather than passing quietly:

- **A sidecar with no `workbook.xlsx`.** §1.3 covers the mirror case (a workbook with no sidecar) and
  not this one. Rule 2 cannot be evaluated without the bytes, so the sidecar is not valid *for that
  entry*.
- **A declared `sizeClass` that disagrees with the bytes.** §1.4 defines the bands; §1.3's rule list
  does not say who checks the declaration against them. Unchecked, the field is decoration — and it
  is the field a run budget is planned from.
- **A `permissionRef` that resolves outside the repo.** §1.3's example writes it repo-relative and
  §1.5 step 1 scans permission into `legal/permissions/`, but rule 4 says only that the document
  "exists". Unconstrained, the rule is satisfied by any file on the machine running the gate, and the
  evidence never has to be committed at all.

## 5. `spec/harness-config.yaml`

The pins a run may not choose for itself: the §2.3 oracle build and channel, the §2.5 font profiles,
the §1.2 paths, the `--reference-date` candidate renders are anchored to, and the rubric attestation.
A problem with it is an infrastructure error (`2`) and never a gate failure — the corpus has not
spoken yet.

Two values are `null` on purpose and the file says why at length: the **oracle pin**, because the rig
is not registered yet and FS-13's worked example would be a fabricated build number indistinguishable
from a measured one; and the **rubric `signedDate`**, because RUBRIC v1.0.0 §12 carries three blank
signature rows and no scoring output may exist before the signatures.

**No secret ever goes in that file** — not a storage key, not a SAS token, not a connection string.
The corpus containers are reached with the nightly workflow's federated OIDC identity.

## 6. Fixtures

`spec/fixtures/HARNESS/harness-meta-invalid` is FS-13's §Fixtures row 11: a broken sidecar, `HRN005`,
run fails. The fixture directory *is* a corpus root, so the whole fixture is one invocation. Its
`README.md` records why it commits no `workbook.xlsx`.

`spec/fixtures/HARNESS/` is exempt from `tools/gen-features`' fixture checks by design
(`tools/gen-features/README.md` §"HARNESS"): its inputs are prepared artefacts rather than workbooks.
Do not add a required-files rule for the tree — `gen-features` has a test asserting an empty
directory under it validates clean.

## 7. Definition of done for a change here

Per `CONTRIBUTING.md`, with FS-13's two adaptations: the PR names its `H-*` id (FS-13 contributes no `F-*`
ids, so there is no `spec/features.yaml` entry), and "report coverage" means HRN-table coverage —
every diagnostic comes from `Hrn`, and `Hrn.All` is asserted against FS-13's own table by
`tests/Rendlio.Harness.Cli.Tests/HrnTableTests.cs`. Removing or skipping a test lowers a floor:
refresh `spec/test-assemblies.json` with `test-gate update` from a clean run, in the same commit.
