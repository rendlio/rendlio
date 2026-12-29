# Feature-registry tooling — `spec/features.yaml` → `Features.g.cs` → CI

**Status:** normative specification for the registry tooling. Complements FS-00 §7 (registry definition), FS-00 §9 (analyzers), FS-09 §6 (report accumulator), FS-00 §11 (fixtures). Where this document and FS-00 disagree, FS-00 wins; raise a PR to reconcile.
**Applies to:** the `Rendlio/rendlio` engine repo, and lives here now: the tool was implemented in PR-2 (Rendlio.Report + tools/gen-features) and this document moved out of `Rendlio/ops` with it. The build contract for the tool itself is `tools/gen-features/README.md`; where the two disagree, this document wins.
**Registry as of 2026-10-07:** 216 entries across 13 areas in `spec/features.yaml`.

In this document MUST/MUST NOT are binding on the implementation; `{braces}` in message templates are placeholders, everything else is literal output.

---

## 1. Purpose and shape

FS-00 §7 declares `spec/features.yaml` the single source of truth wiring FS ↔ engine ↔ compat report ↔ fixtures ↔ docs ↔ scoreboard. A feature id that exists only as prose is decorative. This tooling makes every id load-bearing: misuse becomes a build error, missing fixtures become a gate blocker, and drift between the yaml and the FS module tables becomes a CI failure.

One console tool, `tools/gen-features`, with three verbs:

| Verb | Job | Runs |
|---|---|---|
| `generate` (default) | Emit `src/Rendlio.Report/Features.g.cs` from the yaml | Locally, after any yaml edit; output is committed |
| `check` | Fail if the committed generated file is stale | Every CI run |
| `validate` | All registry cross-checks (§6) | Every CI run |

The wire-through:

```
spec/features.yaml ──generate──▶ src/Rendlio.Report/Features.g.cs (committed)
        │                                   │
        │                     RENDLIO003 (compile time): report ids only via Features.* (§4)
        │                                   │
        │                     ReportBuilder.Add(Features.F_…) ──▶ report JSON (FS-09 §6)
        │
        ├──validate──▶ every F-… reference in src/tests/docs/spec exists (REG001)
        ├──validate──▶ fixtures under spec/fixtures/<AREA>/… cover every gate-scoped id (REG002…REG006)
        ├──validate──▶ every FS module's registry table matches the yaml (REG007…REG011)
        └──check────▶ CI fails when Features.g.cs no longer matches the yaml (GEN100)
```

Mapping to the checks FS-00 §7 promises:

| FS-00 §7 promise | Enforced by |
|---|---|
| Every id referenced in code, tests or docs exists | REG001 |
| No duplicate ids | GEN010 (all verbs) |
| Every id has ≥1 fixture before its milestone gate | REG002 (quality: REG003–REG006) |
| Every FS module's registry table matches the yaml | REG007–REG011, REG016 |
| Report output only uses registered ids | Four-layer chain, §5 |

---

## 2. `spec/features.yaml` — schema and invariants

Top level:

```yaml
version: 1
features:
  - { id: F-LAY-fit,            area: LAY, title: "fit-to-width/height",      milestone: M1,  fs: FS-03 }
  - { id: F-PDF-a2b,            area: PDF, title: "PDF/A-2b profile, veraPDF-clean", milestone: M1, fs: FS-07 }
```

(Real entries quoted from the current file. Flow-style one-line mappings are the house format; the tool accepts any valid YAML shape but new entries SHOULD match the file's style.)

Entry fields:

| Field | Required | Type | Meaning |
|---|---|---|---|
| `id` | yes | string | `F-<AREA>-<slug>`, the identity used everywhere (report JSON, fixtures, FS tables, corpus `meta.yaml` tags) |
| `area` | yes | string | Must equal the id's `<AREA>` segment (redundancy is deliberate — it catches typos) |
| `title` | yes | string | One line, ≤120 chars, human summary; becomes the XML doc comment on the generated constant |
| `milestone` | yes | token | `M1`, `M1S`, `M2`, `M4`, `M5`, `M6` or `OUT` (FS-00 §7; M0/M3 add no engine features — URS §2) |
| `fs` | yes | token | Owning FS module, `FS-NN`; must name an existing `docs/FS/FS-NN-*.md` |
| `fixtures` | no | list of strings | Fixture directories relative to `spec/fixtures/`, e.g. `NUM/general-basic`. **This list is THE fixture↔feature mapping** — fixture `README.md` files stay human-only, and corpus `meta.yaml` tags (FS-13 §1.3) are a separate mechanism for corpus files. Empty/absent means "no fixture yet" |
| `scope` | no | token | `engine` (default) or `service` (reserved by FS-16 §11 for playground/commerce-side rows). `service` entries are excluded from `Features.g.cs` and from fixture coverage; zero exist today |

Invariants (the tool enforces all of these in **every** verb; codes in §7):

- **I1** `version` is the integer `1` (GEN003 otherwise).
- **I2** `features` is a non-empty list of mappings containing exactly the fields above; required ones present (GEN004), no unknown keys (GEN005). A root mapping with no `features` key, a `features` that is not a sequence, or an empty one, is reported as GEN004 with entry `#0` and field `features`; a `features` element that is not a mapping is reported as GEN004 at that element's line with field `id`.
- **I3** `id` matches `^F-(PARSE|STY|NUM|LAY|CF|CHT|IMG|TXT|PDF|PNG|REC|LIC|SEC)-[a-z0-9]+(-[a-z0-9]+)*$` and is ≤64 chars (GEN006). This is a strict subset of the pattern in `schemas/compat-report.v1.schema.json` (no leading/trailing/double hyphen in the slug).
- **I4** `area` equals the id's `<AREA>` segment (GEN007).
- **I5** `milestone` is one of the seven tokens (GEN008).
- **I6** `fs` matches `^FS-[0-9]{2}$` (GEN009); the file `docs/FS/FS-NN-*.md` must exist (REG014, `validate` only — for `scope: service` entries the check is skipped when the doc is absent, since FS-16/17/18 stay in the ops repo).
- **I7** `title` non-empty, single-line, ≤120 chars (GEN012).
- **I8** every `fixtures` element matches `^(PARSE|STY|NUM|LAY|CF|CHT|IMG|TXT|PDF|PNG|REC|LIC|SEC|IR)/[a-z0-9]+(-[a-z0-9]+)*$` (GEN013); cross-area references are allowed (one workbook may exercise several areas); no duplicates within one entry. `IR` is in that list but is **not** a feature-id area (I3 is unchanged): it is a reserved *fixture directory* for the IR-kind fixtures of FS-08 — see §6.5. `HARNESS` is deliberately absent: harness self-tests are never listed against a feature.
- **I9** `scope`, when present, is `engine` or `service` (GEN014).
- **I10** ids unique, compared case-insensitively (GEN010).
- **I11** generated C# identifiers unique (GEN011). Distinct ids CAN collide because digit-led slug segments carry no capital marker: `F-CHT-pie-3d` and `F-CHT-pie3d` both mangle to `Pie3d`. <!-- registry:ignore -->
- **I12** within each contiguous same-area block, ids ascend in ordinal order (REG012), and each area forms at most one block (REG015). Block order in the file is the owners' choice (grouped by pipeline order today, per the yaml's own header comment).

---

## 3. The generator — `gen-features generate`

### 3.1 Identifier mangling

`F-LAY-fit-to-page` → `Features.F_LAY_FitToPage` (the FS-00 §7 illustration). <!-- registry:ignore -->

Algorithm — given the invariant-I3 id:

1. Split on `-`: `["F", AREA, seg1, seg2, …]`.
2. Identifier = `"F_" + AREA + "_" + concat(Pascal(seg) for each slug segment)`.
3. `Pascal(seg)`: if the first char is an ASCII letter, upper-case it with `char.ToUpperInvariant` and keep the rest verbatim; otherwise (digit-led segment) keep the segment verbatim.

Worked examples (all real registry ids):

| id | C# identifier |
|---|---|
| `F-LAY-fit` | `F_LAY_Fit` |
| `F-STY-xf-resolution` | `F_STY_XfResolution` |
| `F-NUM-bool-error` | `F_NUM_BoolError` |
| `F-PDF-17` | `F_PDF_17` |
| `F-PDF-a2b` | `F_PDF_A2b` |
| `F-SEC-xml-guard` | `F_SEC_XmlGuard` |

Collisions (I11) abort generation with GEN011 — rename one slug.

### 3.2 Generated file contract

Output: `src/Rendlio.Report/Features.g.cs`, containing exactly:

- a fixed `<auto-generated>` header (no timestamp, no tool version — determinism, see the design note);
- `namespace Rendlio.Report;` and a `public static class Features`;
- one `public const string` per `scope: engine` entry, **ordinal-sorted by id** regardless of yaml order, each with an XML doc comment `/// <summary>{title} ({fs}, milestone {milestone}).</summary>` (title XML-escaped);
- `public static readonly FrozenSet<string> All` (`StringComparer.Ordinal`) — the frozen set used for validation;
- `public static string MilestoneOf(string featureId)` — returns the milestone token, throws `ArgumentException` ("Unknown feature id '{id}'. Register it in spec/features.yaml and regenerate.") for unregistered ids;
- `public static bool IsRegistered(string featureId)`.

The byte-exact layout, encoding rules (UTF-8 no BOM, LF), write-if-changed behaviour and a complete golden example are normative in `bootstrap/engine/tools/gen-features/README.md` §4 — that README is the implementation contract; this section is its summary.

### 3.3 The file is committed, never generated at build time

Deliberate decision: no MSBuild target regenerates it. Rationale: (a) builds stay deterministic and yaml-toolchain-free; (b) analyzers and IDEs always see the constants; (c) staleness is caught by `gen-features check` in CI (GEN100), so drift cannot land on `main`. Whoever edits the yaml runs the generator and commits both files in the same PR.

---

## 4. How RENDLIO003 uses the generated file

RENDLIO003 (FS-00 §9: "Report feature IDs must come from the generated `Features` constants — no string literals") is implemented in `Rendlio.Analyzers` against the generated type:

- `src/Rendlio.Report/FeatureIdAttribute.cs` (hand-written, not generated) declares `[AttributeUsage(AttributeTargets.Parameter)] public sealed class FeatureIdAttribute : Attribute`.
- `ReportBuilder.Add([FeatureId] string featureId, FeatureStatus status, Location location, string? detail = null)` (FS-09 §6) carries the attribute, as does any helper that forwards a feature id.
- RENDLIO003 fires (severity **error**, category `Rendlio.Correctness`) when an argument bound to a `[FeatureId]` parameter is anything other than: (a) a direct field reference to a `const` field of `Rendlio.Report.Features`, or (b) an identifier that is itself a `[FeatureId]`-annotated parameter of the enclosing method. Literals, interpolation, concatenation, locals and `nameof` are all rejected.
- Diagnostic message: `RENDLIO003: feature id must be a generated Features.* constant — register new ids in spec/features.yaml and run tools/gen-features`.

Because the constants are compile-time, deleting or renaming a yaml entry breaks every use site at the next build — that is the design intent (FS-00 §7: "an unregistered ID is a build error, not a runtime surprise").

Belt-and-braces runtime guard: `ReportBuilder.Add` MUST also throw `ArgumentException` when `!Features.IsRegistered(featureId)` — always on, not `DEBUG`-only (a frozen-set lookup is negligible), covering any path the analyzer cannot see.

---

## 5. Enforcement chain: "report output only uses registered ids"

1. **Compile time** — RENDLIO003 (§4): only `Features.*` constants reach `ReportBuilder`.
2. **Run time** — the `ReportBuilder.Add` guard (§4) rejects unregistered ids from any dynamic path.
3. **Freshness** — `gen-features check` (GEN100/GEN101) guarantees `Features.All` is exactly the yaml, so layers 1–2 enforce against the true registry, never a stale copy.
4. **Artefact level** — the harness validates every emitted report against `schemas/compat-report.v1.schema.json` and additionally asserts every `features[].id` ∈ the registry (FS-13 CI gates); committed report/IR expectations under `spec/` are swept by REG001.

---

## 6. The CI validator — `gen-features validate`

### 6.1 Inputs

- `spec/features.yaml` (all §2 invariants re-checked first; REG checks run only if structure is clean).
- The repo tree (scan roots in §6.4).
- The current gate from `spec/gate.current` — a committed single-line file containing exactly one of `none`, `G1`, `G2`, `G4`, `G5`, `G6` (LF, whitespace trimmed). `--gate <token>` overrides it. Missing file **and** no flag → usage error. `G0`/`G3` are not valid tokens (those gates add no engine features — URS §2).

Gate lifecycle: the engine-repo bootstrap seeds the file with `none` (REG002 off, everything else on) so day-one CI is green. The engine lead flips it to `G1` once the M1 fixture backlog is authored; **scoring a gate requires `spec/gate.current` to equal that gate with CI green** — steering cannot score G1 while the file says `none`. Until the flip, the nightly non-blocking job (§8) runs `validate --gate G1` so the REG002 output IS the fixture-writing backlog.

### 6.2 Checks

In order (all findings reported, not fail-fast):

1. **Structural** — GEN001–GEN014 (§2).
2. **Ordering** — REG012, REG015 (invariant I12).
3. **FS doc existence** — REG014 (invariant I6).
4. **Reference scan** — REG001 (§6.4).
5. **Fixture coverage and quality** — REG002–REG006, REG013 (§6.5).
6. **FS-module table match** — REG007–REG011, REG016 (§6.6).
7. **Committed corpus readings** — REG017 (§6.8).

### 6.3 Milestone → gate mapping for fixture coverage (REG002)

| Registry milestone | Fixture required from gate | What the fixture proves at that gate |
|---|---|---|
| `M1` | `G1` | Faithful rendering (golden IR / targeted assertions) |
| `M1S` | `G1` | Honest flagging until implemented, fidelity after — either way a fixture must exist |
| `OUT` | `G1` | Detection + honest flagging (`unsupported`/`skipped` in the report — or `approximated`, where the OUT behaviour's absence still leaves the content drawn with a documented deviation; the status is always FS-09 §3's definitions applied to what actually happened, never a status the milestone column implies) |
| `M2` | `G2` | Per feature's FS module |
| `M4` | `G4` | Per feature's FS module |
| `M5` | `G5` | Per feature's FS module |
| `M6` | `G6` | Per feature's FS module |

Gates are ordered `G1 < G2 < G4 < G5 < G6`; `validate --gate G4` enforces the G1, G2 and G4 rows. `--gate none` skips REG002 entirely.

Why M1S and OUT are due at G1: Gate G1 requires the compat report to "correctly flag 100% of deliberately-unsupported fixtures" (URS §2, G1) and FS-00 §7 makes detection of forever-OUT content mandatory ("silence is a defect"). You cannot flag 100% of deliberately-unsupported fixtures if they do not exist, so every stretch and OUT entry needs at least one honest-flagging fixture by G1. Corpus-level honest flagging (RUBRIC §8) is additional, not a substitute.

A feature entry satisfies REG002 when its `fixtures` list is non-empty. Only the yaml list counts — a fixture that merely mentions the id does not (the yaml is the mapping, §2).

### 6.4 Reference scan (REG001)

Extract every occurrence of the id pattern `F-(PARSE|STY|NUM|LAY|CF|CHT|IMG|TXT|PDF|PNG|REC|LIC|SEC)-[a-z0-9]+(-[a-z0-9]+)*` not preceded by `[A-Za-z0-9-]` from:

- `src/**/*.cs`, `tests/**/*.cs` — excluding `**/*.g.cs`;
- `docs/**/*.md`, `spec/**/*.md`, `spec/**/*.json`, `spec/**/*.yaml` — excluding `spec/features.yaml` itself;
- excluding `tools/gen-features/**` and `tools/gen-features.Tests/**` (their test data contains deliberately-invalid ids).

Every extracted id must exist in the registry (any scope). C#-identifier forms (`F_LAY_FitToPage`) never match the pattern, so prose about constants is safe.

Escape hatch: a line containing the token `registry:ignore` anywhere (e.g. `// registry:ignore`, `# registry:ignore`, `<!-- registry:ignore -->`) is exempt from REG001. Use it only for pedagogical ids in documentation — real code never needs it, and reviewers should treat it in a `.cs` file as a red flag.

### 6.5 Fixture checks

Layout per FS-00 §11: `spec/fixtures/<AREA>/<name>/` with `input.xlsx`, `README.md` (intent, provenance), and expectations — `expected.ir.json` (golden IR, canonical serializer per FS-08 §6) and/or targeted assertions in test code. Hostile SEC fixtures keep the `input.xlsx` filename even when the content is deliberately malformed (the filename is the input contract, not a validity claim). `spec/fixtures/HARNESS/` is reserved for harness self-tests (FS-13) and is exempt from all fixture checks here.

**Fixture kinds.** A fixture's input is defined by where it sits and what it carries, never assumed to be a workbook (resolving FS-08 OPEN-3 and carrying FS-12 §Fixtures):

| selector | kind | required files | checks applied |
|---|---|---|---|
| the 13 areas | workbook fixture | `input.xlsx`, `README.md` | all of REG003–REG006, REG013 |
| the 13 areas, directory carries `gen.json` | generated fixture (FS-12 §Fixtures) — its input is too large or too dangerous to commit, so the directory carries the parameters that reproduce it at test run instead | `gen.json`, `README.md` | all of REG003–REG006, REG013 |
| the 13 areas, directory carries `expected.json` | codes-and-values fixture (FS-02 §Fixtures) — its subject is a format code and the value it prints rather than a file, so it has no input to commit; FS-02 §16.4's two regional-profile fixtures are the whole of the shape today, and each README states why a workbook would need an Excel verdict this tree cannot take | `expected.json`, `README.md` | all of REG003–REG006, REG013 |
| the 13 areas, directory carries `input.ir.json` | emitter fixture (FS-07 §1, §10) — its input *is* a hand-authored display list, because what it exercises is playback of a `DocumentIr` rather than anything a workbook decides | `input.ir.json`, `README.md` | all of REG003–REG006, REG013 |
| `IR/` | IR fixture (FS-08) — its input *is* a hand-authored display list, and at M1 no producer exists that could emit a workbook for one | `expected.ir.json`, `README.md` | all of REG003–REG006, REG013 |
| `PARSE/cli-spec-snapshot/` | CLI-spec snapshot (FS-10 §8) — the one directory FS-10's Fixtures table names for the snapshot of `cli-spec.json`, the machine-readable CLI spec the build emits beside the `rendlio` binary. The committed file *is* that artifact, so like an `IR/` golden it is an expectation rather than an input; the fixture's input — the grammar the binary was built from — is not a file at all | `cli-spec.json`, `README.md` | all of REG003–REG006, REG013 |
| `HARNESS/` | harness self-test (FS-13) | — | none |
| `REAL/` | whole workbooks as an office makes them, each with Excel's own PDF beside it (`tools/real-workbooks`); no single feature owns one | — | none |

The generated and emitter kinds are keyed on their file being present, not on an area. FS-12 and FS-07 are where each shape is normative, but neither shape is area-specific — FS-12's own table has M1S image rows, and a 60M-cell LAY fixture would want the same treatment; FS-07's emitters play back IR that a CHT or an IMG fixture could equally want to hand them — and an area-wide carve-out would stop catching a *workbook* SEC or PDF fixture that lost its `input.xlsx`, which is the argument that kept the `IR/` kind from being a blanket exemption too. So outside `IR/` the four inputs are **alternatives, not an exemption**: a directory with none of them is still REG004, and because any one would satisfy it, the finding names all four. Neither a `gen.json` nor an `input.ir.json` fills an `IR/` fixture's slot — that slot is a *golden*, and both of these are inputs; and a `gen.json` in particular never could, because a generated display list is a display list nobody authored, which is the opposite of what FS-08 asks for.

**The CLI-spec snapshot kind is keyed on one exact directory, the narrowest key of the five.** FS-10 §8 defines one artifact — `cli-spec.json`, the machine-readable CLI spec the build emits beside the `rendlio` binary, rendered from the same option table the parser reads — and FS-10's Fixtures table names one directory for its snapshot, `CLI/spec-snapshot`, which under that table's `CLI/<name>` → `<AREA>/cli-<name>` mapping is `spec/fixtures/PARSE/cli-spec-snapshot/`. The committed file is the artifact itself, so like an `IR/` fixture's `expected.ir.json` it is a *golden* rather than an input: there is no workbook because the fixture's input is the grammar the binary was built from, and no file could stand in for that. Neither key the other kinds use fits. Keyed on the file, a `PARSE` workbook fixture that had lost its `input.xlsx` could be "completed" with a stray copy of the spec — the blanket-exemption failure the paragraphs above reject, arriving by a third door; keyed on the area, every `PARSE` fixture would be exempt from the check. So `validate` knows the directory by name (`RegistryValidator.CliSpecSnapshotFixture`), asks it for `cli-spec.json` and `README.md`, and treats a `cli-spec.json` anywhere else as no input at all; every other check (REG003, REG005, REG006, REG013) applies to it unchanged. As with `gen.json`, REG004 checks that the file is *there* and reads nothing in it. Its real reader is `tests/Rendlio.Cli.Tests/CliSpecSnapshotTests.cs`, which holds the bytes against what `Rendlio.Cli.CliSpec` renders from the grammar and against the file `tools/cli-spec` wrote beside the binary, and whose failure message quotes FS-10 §9 and names the deliberate act that moves the snapshot (`dotnet run --project tools/cli-spec -- write spec/fixtures/PARSE/cli-spec-snapshot/cli-spec.json`). The decision, and the shape it was chosen over, are in §13.

**Why an emitter fixture is not a generated one.** Reusing `gen.json` — a harness generator that builds the display list at test run — was the alternative, and it fails on both halves of the generated kind's own definition. The generated kind exists for input "too large or too dangerous to commit"; a forty-line display list is neither, and committing it costs less than the generator that would replace it. And the sentence just above, which is why an `IR/` golden may not be generated, carries straight across the area boundary because it was never about the boundary: *a generated display list is a display list nobody authored*, and an emitter fixture's whole subject is what the emitter does with an exactly-known list. So the emitter kind takes the `IR/` kind's shape — a committed, hand-authored, canonical (FS-08 §6) IR document — and only its *name* differs, which is the thing that has to differ: `expected.ir.json` is the golden an IR fixture is checked against, and `input.ir.json` is the input an emitter fixture is fed. FS-07's fixtures do not move under `IR/` for the same reason: its table names `PDF/…` and `PNG/…`, and an emitter fixture's assertions are over emitted bytes, not over an IR round-trip.

**What a `gen.json` holds.** REG004 checks that the file is *there*; nothing in `gen-features` reads it, and nothing should — a validator that parsed generator parameters would have to know every generator, and the file's real reader is the test that reproduces the fixture. The shape the first generated fixtures established (`spec/fixtures/SEC/{sharedstrings-explosion,styles-overflow,merge-explosion,cells-cap}/`, FS-12 §2 T7–T9), and the one a new generated fixture should follow:

```json
{
  "generator": "Rendlio.Harness.HostileFileFactory",
  "fixture": "SEC/merge-explosion",
  "limit": "RENDLIO_MAX_MERGED_RANGES",
  "warning": "W8104",
  "parameters": { "mergedRanges": 150000 }
}
```

`generator` is the fully-qualified type that builds the bytes; `fixture` is the `<AREA>/<name>` the registry lists, repeated so the file identifies itself when it is read on its own; `limit` and `warning` are the FS-12 §5 registry row the input is built to cross and the code its breach raises, which for a non-limit fixture are simply absent; `parameters` holds the numbers the generator takes — FS-12 §Fixtures' "Exercises" column in machine-readable form. Enforcement is a test's job, not this tool's: `tests/Rendlio.Ooxml.Tests/ScaleFixtureTests.cs` pins every field of the four SEC files above against `ResourceLimitRegistry` and the generator's own constants, so a number cannot move on one side alone.

**What an `input.ir.json` holds.** A `DocumentIr` in the canonical form of FS-08 §6 — the same bytes an `IR/` golden holds, and readable by the same `IrJson.ReadUtf8`. As with `gen.json`, REG004 checks only that the file is *there*: this tool has no IR reader and must not grow one, because `IrValidator` is already the thing that says whether a display list is well formed and the fixture's own test is where it is run. Committing the input canonical is what makes an emitter fixture reviewable — a reader can see exactly which ops the emitter was handed — and it is what lets a second test assert the file is its own canonical form, so the input cannot drift into a shape FS-08 §6 would not produce. The first emitter fixture is `spec/fixtures/PNG/dpi-scaling/` (FS-07 §10.1), pinned by `tests/Rendlio.Ir.Tests/EmitterFixtureInputTests.cs`.

`IR` is a fixture directory only. It is not a feature-id area: no feature is `F-IR-*`, I3 is unchanged, and `schemas/compat-report.v1.schema.json`'s id pattern is untouched. IR fixtures are listed against the feature that owns them like any other (today `F-PDF-ir-emit`), so REG006 still catches an orphan and REG003 still catches a dangling path. An emitter fixture needs no reserved directory at all: it sits in the area whose feature it exercises, which is why `PDF/…` and `PNG/…` rows of FS-07's own Fixtures table can land where that table names them.

- **REG003** — every path in a `fixtures` list resolves to an existing directory (any milestone, any gate: a listed path must never dangle).
- **REG004** — every fixture directory (all areas except `HARNESS` and `REAL`) contains `README.md`, plus its kind's input: `input.xlsx` for a workbook fixture, `gen.json` for a generated one, `input.ir.json` for an emitter one, `expected.json` for a codes-and-values one, `expected.ir.json` for an IR fixture under `spec/fixtures/IR/`, and `cli-spec.json` for the CLI-spec snapshot at `spec/fixtures/PARSE/cli-spec-snapshot/` — that one directory, known by name. Outside `IR/` and that directory the first four are alternatives, so a directory with none of them is reported as `is missing input.xlsx, gen.json, input.ir.json or expected.json`.
- **REG005** — for fixtures listed by a **gate-required** entry (§6.3): the directory contains `expected.ir.json`, OR the string `<AREA>/<name>` appears in at least one line of `tests/**/*.cs` (not `registry:ignore`d). The match is anchored: an occurrence followed by another path character (`[A-Za-z0-9_-]`) does not count, so a fixture whose name is a prefix of a sibling's is not credited for the sibling's test. Fixtures of not-yet-required entries may sit with only `input.xlsx` + `README.md` — fixtures are written before implementation (CONTRIBUTING.md hard rules).
- **REG006** — no orphans: every `spec/fixtures/<AREA>/<name>/` outside `HARNESS/` and `REAL/` is listed by ≥1 registry entry.
- **REG013** — directories directly under `spec/fixtures/` are one of the 13 areas, `IR`, `HARNESS` or `REAL`.

### 6.6 FS-module table match

For every `docs/FS/FS-*.md` present in the repo, locate the section whose heading matches `^##+\s+(\d+\.\s+)?Feature registry entries\s*$` (covers both `## Feature registry entries` and `## 10. Feature registry entries` forms); the section ends at the next heading of the same or higher level. Parse every Markdown table in it; columns are located by header name, case-insensitively (`id`, `title`, `milestone`) — REG016 if absent. First cells are trimmed of backticks and whitespace; rows whose first cell does not match the F-id pattern are ignored (this skips FS-13's `H-*` harness rows by construction).

Row classification: a row whose title cell contains `owned by FS-NN` (regex `owned by (FS-[0-9]{2})`, case-insensitive) is a **consumed** cross-reference (the FS-16 §11 convention, e.g. "(consumed; owned by FS-12)"); every other F-row is **owned** by the module.

Checks:

- **REG007** — every F-id in the table exists in the yaml (owned and consumed rows alike).
- **REG008** — every yaml entry with `fs: FS-NN` appears as an owned row in FS-NN's table (set equality in that direction).
- **REG009** — the **leading token** of the milestone cell equals the yaml milestone (owned and consumed rows). A module may annotate the cell — `M4 (pending OPEN-8)`, `M5 (detected+reported from M1)` — and the annotation is ignored: it is prose for readers, and the yaml could not hold it anyway (GEN008 rejects it).
- **REG010** — for owned rows, the title matches the yaml title after normalisation (trim, **remove markdown code-span backticks**, collapse whitespace runs, ordinal case-insensitive; Unicode such as `–` and `→` compared exactly). Backticks are table formatting, not title text: a registry title must never have to carry markdown to satisfy the check. On mismatch the module table wins (extending the yaml header's "module tables win on id spelling" rule to titles): fix the yaml. Consumed rows are exempt — they carry annotations.
- **REG011** — for consumed rows, the claimed owner equals the yaml `fs`.

First-run note: the first full run over the 15 existing FS modules may surface reconciliation findings (title case drift and similar). Fixing them is part of standing up the engine repo, and the fix direction is defined above.

### 6.7 Output and exit codes

Findings go to stderr, one per line, sorted by (file, line, code); summary to stdout. Success: `gen-features: registry valid — {n} ids, {f} fixture directories, gate {gate}, 0 errors`. Failure: findings, then `gen-features: {e} error(s) — registry invalid`, exit 1. All checks are errors; there are no warnings. Tool exit codes: `0` success · `1` findings · `2` input unreadable/unparseable · `3` usage · `4` internal error. (These are the tool's codes — unrelated to the engine's FS-10 §4 exit codes.)

### 6.8 Committed corpus readings (REG017)

Numbered after §6.7 because §6.7's number is cited from code; it runs last, as §6.2 lists it.

`tools/corpus-mirror/flagging-probe.ps1` measures RUBRIC §8's first sentence over the corpus mirror, and it builds its population from one line: *O(f)* is every tag in a file's sidecar **whose milestone is not `M1`**. So the population is a function of this registry, and a promotion silently empties part of it — every row carrying the promoted id leaves *O(f)*, while the artifact on disk keeps them and the prose keeps counting them. The reading stops being one the tree reproduces, and no gate can notice: the probe needs a `corpus/` mirror, which FS-13 §1.1 keeps out of git.

The readings themselves are committed, which is what makes the question answerable here. REG017 holds each of them to the probe's own rule:

- **Subjects** — the readings the unpublished corpus-intake record gap-batch-2 §3.1 presents as current: `mirror-360-flagging.json` and `poi-batch-1-flagging.json` (the probe's own output, whole mirror and POI half) and `absence-convert-crosscheck.json` (the `convert` cross-check). `gap-batch-2-flagging.json` is **not** a subject: it is the superseded 2026-10-30 artifact, kept exactly as it was taken.
- **Rule** — for each subject present in the tree, collect every `rows[].tags[].featureId` (falling back to `rows[].featureId`, the cross-check's shape) and report REG017 naming every collected id the yaml now puts at `M1`. One finding per reading, ids ordinal-sorted.
- **A reading re-taken after the promotion passes, with a different id set.** That is the shape: REG017 asserts nothing about which ids belong in *O(f)*, only that the registry and the committed readings still agree about the boundary. The remedy is always to re-take the reading (§9a), never to hold a promotion back.
- **Absent is silent.** The readings are unpublished; a maintainer checkout keeps them under `corpus-intake/` at the repository root, and a tree without them validates; the readings are not something a registry edit can be asked to create. Their existence and their shape are held by `tests/Rendlio.Harness/CorpusMeasurementLimitTests`, whose `CurrentReadings` list is the same list (a census in `tools/gen-features.Tests/RealRepositoryTests` keeps the two copies together).
- **Shape-tolerant, syntax-strict.** Anything in a reading other than the two `featureId` paths above is ignored, so a reading that grows a field is not this check's business. A subject that is not JSON at all reaches the tool's unexpected-exception handler (exit 4) rather than being skipped.

REG017 is an error like every other check (§6.7) and is gate-independent — `--gate none` does not skip it.

Why here and not in `check`: `check` renders the generated file and compares bytes, and §5 step 3 is the whole of its contract. This is a cross-check between the registry and another committed artifact — the shape of REG007–REG011 — and CI runs the two verbs in one step (§8), so `validate` reports it at the same moment `check` would have.

---

## 7. Exact failure messages

Paths in messages are repo-relative with forward slashes on every OS.

| Code | Trigger | Exact message template |
|---|---|---|
| GEN001 | input unreadable | `GEN001: cannot read {path}: {os-error}` |
| GEN002 | YAML syntax error | `GEN002: spec/features.yaml:{line}: invalid YAML: {parser-message}` |
| GEN003 | wrong version | `GEN003: spec/features.yaml: version {value} is unsupported (this tool implements version 1)` |
| GEN004 | missing field | `GEN004: spec/features.yaml:{line}: entry '{id-or-#index}' is missing required field '{field}'` |
| GEN005 | unknown field | `GEN005: spec/features.yaml:{line}: entry '{id}' has unknown field '{field}' (allowed: id, area, title, milestone, fs, fixtures, scope)` |
| GEN006 | id shape | `GEN006: spec/features.yaml:{line}: id '{id}' is not F-<AREA>-<slug> (AREA one of PARSE, STY, NUM, LAY, CF, CHT, IMG, TXT, PDF, PNG, REC, LIC, SEC; slug kebab-case a-z0-9; max 64 chars)` |
| GEN007 | area contradicts id | `GEN007: spec/features.yaml:{line}: '{id}': area '{area}' contradicts the id's area segment '{segment}'` |
| GEN008 | bad milestone | `GEN008: spec/features.yaml:{line}: '{id}': milestone '{value}' is not one of M1, M1S, M2, M4, M5, M6, OUT` |
| GEN009 | bad fs token | `GEN009: spec/features.yaml:{line}: '{id}': fs '{value}' must match FS-NN (two digits)` |
| GEN010 | duplicate id | `GEN010: spec/features.yaml:{line}: duplicate id '{id}' (first defined at line {first-line})` |
| GEN011 | identifier collision | `GEN011: '{id-a}' and '{id-b}' both generate C# identifier '{identifier}' — rename one slug` |
| GEN012 | bad title | `GEN012: spec/features.yaml:{line}: '{id}': title must be non-empty, single-line and at most 120 characters` |
| GEN013 | bad fixture path | `GEN013: spec/features.yaml:{line}: '{id}': fixture '{value}' must be <AREA>/<kebab-name> relative to spec/fixtures/` |
| GEN014 | bad scope | `GEN014: spec/features.yaml:{line}: '{id}': scope '{value}' is not one of engine, service` |
| GEN100 | stale generated file (`check`) | `GEN100: src/Rendlio.Report/Features.g.cs is stale relative to spec/features.yaml — run: dotnet run --project tools/gen-features` |
| GEN101 | missing generated file (`check`) | `GEN101: src/Rendlio.Report/Features.g.cs not found — run: dotnet run --project tools/gen-features` |
| REG001 | unknown id referenced | `REG001: {path}:{line}: unknown feature id '{id}' — not in spec/features.yaml (add the entry and regenerate, or fix the reference)` |
| REG002 | no fixture at gate | `REG002: '{id}' (milestone {milestone}) needs at least one fixture at gate {gate} — create spec/fixtures/{AREA}/<name>/ and list it in the entry's fixtures field` |
| REG003 | listed fixture missing | `REG003: '{id}': listed fixture spec/fixtures/{path}/ does not exist` |
| REG004 | fixture incomplete | `REG004: spec/fixtures/{path}/ is missing {filename}` |
| REG005 | no executable expectation | `REG005: spec/fixtures/{path}/ has no expected.ir.json and is not referenced by any test under tests/ — gate {gate} requires an executable expectation` |
| REG006 | orphan fixture | `REG006: spec/fixtures/{path}/ is not listed by any entry in spec/features.yaml — list it under a feature or delete it` |
| REG007 | table id unknown | `REG007: {fs-file}:{line}: '{id}' appears in the registry table but not in spec/features.yaml` |
| REG008 | owned id absent from table | `REG008: {fs-file}: '{id}' has fs: {FS-NN} in spec/features.yaml but is missing from this module's registry table` |
| REG009 | milestone mismatch | `REG009: {fs-file}:{line}: '{id}': table milestone '{table-value}' disagrees with spec/features.yaml '{yaml-value}'` |
| REG010 | title mismatch | `REG010: {fs-file}:{line}: '{id}': table title '{table-value}' disagrees with spec/features.yaml '{yaml-value}' (module table wins — fix the yaml)` |
| REG011 | consumed-row owner wrong | `REG011: {fs-file}:{line}: '{id}' is marked consumed (owned by {FS-claimed}) but spec/features.yaml says fs: {FS-actual}` |
| REG012 | out of order | `REG012: spec/features.yaml:{line}: '{id}' is out of alphabetical order within area {AREA} (must precede '{other-id}')` |
| REG013 | unknown fixture area dir | `REG013: spec/fixtures/{dir}/ is not a registry area, HARNESS or REAL` |
| REG014 | fs doc missing | `REG014: '{id}': fs '{FS-NN}' has no matching file docs/FS/{FS-NN}-*.md` |
| REG015 | split area block | `REG015: spec/features.yaml: area {AREA} appears in more than one block (lines {line-a} and {line-b})` |
| REG016 | malformed table | `REG016: {fs-file}:{line}: registry table needs columns id, title, milestone (found: {headers})` |
| REG017 | promoted id still measured | `REG017: {reading}: measures {ids}, which spec/features.yaml now puts at M1 — tools/corpus-mirror/flagging-probe.ps1 builds its population from the tags whose milestone is not M1, so those rows have left it and this reading is not one this tree reproduces. Re-take it: docs/FEATURE-REGISTRY-TOOLING.md §9a` |

REG004's `{filename}` is whatever the fixture's kind owes and does not have: `README.md`, `expected.ir.json` for an `IR/` fixture, `cli-spec.json` for `spec/fixtures/PARSE/cli-spec-snapshot/`, or `input.xlsx, gen.json, input.ir.json or expected.json` elsewhere — the workbook, generated, emitter and codes-and-values kinds are alternatives, so a directory with none of them is told about all four (§6.5).

Usage errors (exit 3): `usage: --gate must be one of G1, G2, G4, G5, G6 (or 'none')` · `usage: spec/gate.current not found and --gate not given` · `usage: could not locate repo root (no spec/features.yaml above {cwd}) — pass --repo-root` · `usage: unknown verb '{verb}' (expected generate, check or validate)` · `usage: {option} requires a value` (an option given without its argument).

---

## 8. CI wiring

Engine repo (`Rendlio/rendlio`), in the main CI workflow, before build/test so registry drift fails fast:

```yaml
      - name: Feature registry — generated file fresh, registry valid
        run: |
          dotnet run --project tools/gen-features -- check
          dotnet run --project tools/gen-features -- validate
```

To see the G1 fixture backlog while `spec/gate.current` is `none`, run `dotnet run --project tools/gen-features -- validate --gate G1`. It is not a CI step, because a step that cannot fail tells nobody anything.

In the ops repo, `validate` is deliberately NOT a CI gate: `src/`, `tests/` and fixtures do not exist here, so REG002 would flag the entire M1 scope — and the ops repo carries only the design note, not the tool. Once the tool exists in the engine repo (PR-2), it can be run manually from there with `--repo-root` pointed at an ops checkout to exercise the yaml-structure and FS-table checks (GEN001–GEN014, REG007–REG012, REG014–REG016) during spec work.

---

## 9. Adding a feature end to end

Worked example: SVG picture parts (not currently registered — hypothetical). Every step below is required by the definition of done (CONTRIBUTING.md; FS-00 §11).

1. **Registry entry.** Edit `spec/features.yaml`; insert into the IMG block in alphabetical order:

   ```yaml
   - { id: F-IMG-svg, area: IMG, title: "SVG picture parts rasterized to PNG before the IR", milestone: M4, fs: FS-01 }  # registry:ignore — pedagogical id, not registered
   ```

   (The trailing marker is needed only because this document shows an unregistered id; real registry entries never carry it.)

2. **Regenerate.** `dotnet run --project tools/gen-features` — `Features.F_IMG_Svg` now exists. Commit the yaml and `src/Rendlio.Report/Features.g.cs` together; CI's `check` verb rejects one without the other.

3. **Fixture before implementation.** Create `spec/fixtures/IMG/svg-basic/` with `input.xlsx` (minimal workbook embedding one SVG picture), `README.md` (intent, provenance, expected behaviour at the current milestone), and the expectation. Pre-implementation, the expectation is the documented fallback: a test asserting the report contains the feature as `unsupported` plus the module's warning code (never guess rendering behaviour — CONTRIBUTING.md hard rules; ambiguities become `OPEN-n` items in the FS module). Then extend the entry: `fixtures: [IMG/svg-basic]`.

4. **FS table row.** Add the row to the owning module's `## Feature registry entries` table in `docs/FS/FS-01-parsing-model-styles.md` with the same id, title and milestone (REG008–REG010 enforce agreement).

5. **Validate locally.** `dotnet run --project tools/gen-features -- check` then `-- validate`. Both clean before pushing.

6. **Implement.** At the decision point in the pipeline stage, record the outcome through the accumulator (FS-09 §6): `report.Add(Features.F_IMG_Svg, FeatureStatus.Rendered, loc)` on the faithful path, or `FeatureStatus.Approximated`/`Unsupported` plus the FS-01 warning code on any fallback. RENDLIO003 forces the constant; the runtime guard backs it up.

7. **Report and golden.** Once implemented, flip the fixture's expectation to fidelity: add `expected.ir.json` produced by the canonical serializer (FS-08 §6) under `--deterministic`, and keep or adjust the report assertions.

8. **PR.** Code + tests + fixture + registry entry + regenerated file + FS table row + report coverage, with the FS section cited in the description — the full definition of done per CONTRIBUTING.md.

(Constants and the example id in step 6 appear here as pedagogy; the `registry:ignore` markers in this file keep REG001 quiet about them.) <!-- registry:ignore -->

---

## 9a. Promoting an id to a different milestone

Editing an entry's `milestone` is a one-word diff with one consequence outside the registry, and this section is the only place that states it. **Everything in §9 still applies** — regenerate, keep the FS module table's milestone cell in step (REG009 enforces it), `check` and `validate` clean before pushing.

**The extra obligation: promoting an id *to* `M1` takes it out of the corpus flagging probe's population.** `tools/corpus-mirror/flagging-probe.ps1` defines *O(f)*, the set it measures for a corpus file, as every sidecar tag whose milestone is **not `M1`**. So the moment an id reaches M1, every row carrying it leaves the population — while the three committed readings under the unpublished corpus-intake records still hold those rows, and two prose sections still count them. The readings stop being reproducible from the tree that now exists.

This is not hypothetical and the promotion is not the mistake: `F-SEC-image-guard` was promoted during RE-1233's review, and the readings' 21 `unreferenced` absences and eight always-absent ids became 0 and seven. The fix is always to re-take the readings, **never** to hold an id back.

**What you owe, if your promotion moves an id that any of the three readings measures.** `validate` names the ids and the readings for you (REG017, §6.8), and `CorpusMeasurementLimitTests.Every_id_the_current_readings_measure_is_still_beyond_the_release_under_test` says the same thing from the harness side:

1. **Rebuild the mirror.** `corpus/` is git-ignored (FS-13 §1.1), so it has to be put back before anything can be measured. The POI half needs an Apache POI checkout at the commit the unpublished corpus-intake record poi-batch-1.json pins — the script verifies every file by SHA-256 against the record and refuses rather than guesses:

   ```powershell
   pwsh -File tools/corpus-mirror/rebuild-poi-batch-1.ps1 -PoiPath <poi>\test-data\spreadsheet
   ```

   The synthetic half (`PUB-0329`…`PUB-0360`) is written by its own env-gated test (`tools/corpus-mirror/README.md` §3):

   ```bash
   RENDLIO_WRITE_CORPUS=1 dotnet test tests/Rendlio.Harness --filter FullyQualifiedName~CorpusBatchRegeneration
   ```

2. **Re-run the probe over both scopes.** It reads `spec/features.yaml` for the milestones and shells the built CLI, so build that first (`dotnet build src/Rendlio.Cli`). The POI half is measured on its own — probe the POI-only root before adding the synthetic half — and the whole mirror after:

   ```powershell
   pwsh -File tools/corpus-mirror/flagging-probe.ps1 -CorpusRoot <poi-half-only> -Report corpus-intake/poi-batch-1-flagging.json
   pwsh -File tools/corpus-mirror/flagging-probe.ps1 -CorpusRoot <all-360>       -Report corpus-intake/mirror-360-flagging.json
   ```

   The two must come out row-for-row identical on the POI entries — a run over one half of the mirror and a run over the whole of it should agree, and `gap-batch-2.md` §3.1 records that they did.

3. **Re-drive the `convert` cross-check** (`absence-convert-crosscheck.json`) if the promoted id was one of its rows: one `rendlio sheets convert <workbook> -o <pdf> --report <json>` per carrier file, reading `features[]` for the tag. Its own `measured` field is the provenance of record; no script in this tree drives it yet (RE-1350).

4. **Re-take the two prose homes from the run** — they restate the readings' totals and cannot be left behind: the unpublished corpus-intake record gap-batch-2 §3.1 (the readings table, the per-tag absence totals and the always-absent id list) and `tools/corpus-mirror/README.md` §2.

5. **Re-run `validate`.** REG017 is clean once the readings measure only what this registry still keeps beyond M1.

Promoting *between* stretch milestones (M1S → M4, M4 → M6, …) carries none of this: the probe's rule is `!= M1`, so the population does not move and the readings stand. Moving an id **out of** M1 is the mirror image, and REG017 stays quiet by construction: no row leaves the population, so nothing on disk stops being reproducible. The population has still grown — the next probe run will measure a tag the committed readings never looked at — so a re-take is worth taking before anyone cites their totals again, even though nothing forces one.

---

## 10. Renaming or removing a feature

Rename = remove + add: update the yaml (module tables win on id spelling — yaml header), regenerate, and let the compiler find every use site of the old constant; update fixtures' directory listing if the fixture names embedded the old slug; update the FS table. Removal additionally requires deleting or re-homing the fixtures the entry listed (REG006 catches leftovers). Ids are API for report consumers once the SDK ships (M2+): from M2 onward a removal or rename needs a note in the FS module's changelog section and a compat-report schema review — do not recycle old ids for new meanings.

---

## 11. Out of scope for this tooling

- The warning-codes union document (`docs/reference/warning-codes.md`, generated by CI per FS-00 §8) — separate generator.
- Corpus `meta.yaml` validation — `harness validate` (FS-13 §5).
- `spec/recalc-profile-v1.yaml` (FS-11, M4).
- A JSON Schema for `spec/features.yaml` — deliberately none: this document plus the tool's structural checks are the schema, and a second formalisation would be a second source of truth.

## 12. Values still owed, and by whom

- `spec/gate.current` — **seeded with `none` in PR-2.** Flipped to `G1` by the engine lead when the M1 fixture backlog is authored. A gate cannot be scored until the file names it (§6.1). `validate --gate G1` prints that backlog today: 173 entries at the time PR-2 landed.
- YamlDotNet licence-check ADR — **recorded in PR-2** as [`docs/adr/004-yamldotnet-feature-registry-tooling.md`](adr/004-yamldotnet-feature-registry-tooling.md), per FS-00 §5.

## 13. Decisions this tooling has absorbed

**FS-08 OPEN-3 — fixture shape for IR fixtures.** FS-08 named the Report+gen-features PR as the decision point. Resolved as the fixture-kind table in §6.5: `spec/fixtures/IR/` is recognised, REG004 asks it for `expected.ir.json` instead of `input.xlsx`, and every other fixture check still applies. Chosen over a blanket `HARNESS`-style exemption because a blanket exemption would stop catching an IR fixture that lost its golden, and over adding `IR` to FS-00 §7's area list because no feature id needs it and the compat-report schema's id pattern would have had to change. FS-00 §11 may still want an explicit "input is area-defined" sentence; that is editorial.

**FS-12 §Fixtures — generated fixtures under REG004.** FS-12 requires a hostile input that is too large or too dangerous to commit to be produced at test run by `Rendlio.Harness.HostileFileFactory`, with `README.md` + `gen.json` in the fixture directory instead of `input.xlsx`. Absorbed as the third fixture kind in §6.5, keyed on `gen.json` being present rather than on the `SEC/` area, and as an alternative rather than an exemption so a directory with neither input still raises REG004. Chosen this way for the reasons §6.5 gives; the alternative considered and rejected was skipping the input check for `SEC/`, which would have been the blanket exemption the `IR/` decision above already argued against. FS-00 §11 still spells the fixture layout with `input.xlsx` unconditionally — as with the IR kind, that is editorial.

**FS-07 §Fixtures — emitter fixtures under REG004 (RE-654).** At the time, FS-07's Fixtures table named ten `PDF/…` and four `PNG/…` rows, and only one of them (`PDF/size-budget`, a 51 MB synthetic output) was a generated fixture. The other thirteen had no workbook to commit and never will: §1 states the PDF emitter's contract over a `DocumentIr`, §10 rasterises PNG "from the **same** `DocumentIr`, never from the PDF", and both land before any producer that could turn a workbook into one — so under the three kinds this section had, every FS-07 fixture was red whichever way it was written (REG004 if it carried a hand-authored display list, REG003 if it was listed but not created, REG006 if it was created but not listed). Absorbed as the fourth fixture kind in §6.5, keyed on `input.ir.json` being present rather than on the `PDF/` and `PNG/` areas, and as an alternative rather than an exemption, for exactly the reasons the two decisions above give. The alternative considered and rejected was reusing `gen.json`: §6.5's "Why an emitter fixture is not a generated one" records why the generated kind's own definition excludes it on both halves. Moving FS-07's fixtures under `IR/` was rejected too — FS-07's table names `PDF/…` and `PNG/…`, and an `IR/` fixture's assertions are IR round-trip rather than emitted bytes. FS-00 §11 still spells the fixture layout with `input.xlsx` unconditionally; as with the two kinds above, that is editorial.

**FS-10 §8 — the CLI-spec snapshot under REG004 (RE-684).** FS-10 §8 has the build emit `cli-spec.json` and snapshot-test it, and FS-10's Fixtures table names the snapshot `CLI/spec-snapshot` at `spec/fixtures/PARSE/cli-spec-snapshot`. Its input is a JSON document rather than a workbook, and none of the five kinds above admitted one there: `input.xlsx` is a workbook, `gen.json` and `input.ir.json` are other inputs, and `expected.ir.json` is reserved to `IR/`. Two shapes were open — (a) extend the licence-vector mechanism with a spec-snapshot kind, or (b) keep the snapshot as plain test data under `tests/Rendlio.Cli.Tests/` and have the fixture directory carry only a README and a pointer. Absorbed as (a), the sixth fixture kind in §6.5, keyed on the exact directory rather than on the file or the area: FS-10 §8 defines one artifact and the table names one directory for it, so a wider key would be a blanket exemption of the kind the `IR/` decision above refuses, and a narrower one does not exist. (b) was rejected because it would have made the directory FS-10's table names a pointer to the fixture rather than the fixture — the registry would list a directory whose expectation lived somewhere REG004 does not look, REG005's test-reference check would be crediting a README rather than a golden, and the snapshot's diff, which is the review artefact FS-10 §9 turns on, would sit outside `spec/`, where every other committed expectation in this repo lives. FS-00 §11 still spells the fixture layout with `input.xlsx` unconditionally; as with the kinds above, that is editorial.

**The corpus flagging readings under REG017 (RE-1393).** RE-1296 made three committed measurement artifacts depend on this registry: the flagging probe's population is `milestone != M1`, so promoting a measured id takes its rows out of *O(f)* and the artifact on disk stops being reproducible. That coupling was deliberate and its shape is right — a reading re-taken after a promotion passes with a different id set — but it was documented only in the harness census's failure message and in one worked instance in `tools/corpus-mirror/README.md` §2, neither of which a promoter reads. §9 and §10 had no step for changing a milestone at all, so the obligation reached the promoter as a red twenty minutes into `dotnet test`, or reached `main`. Absorbed as §9a (the obligation and the re-take recipe, beside §9's end-to-end procedure) with a pointer to it from the `spec/features.yaml` header — the one file a promoter necessarily has open — plus REG017 in `validate` (§6.8), which says it at the registry edit whether or not either was read. Three alternatives were rejected. Loosening or deleting the harness census: it is the only thing that can see this at all, and the readings are committed precisely so the question stays answerable without a mirror. Putting the check in `check`: that verb renders the generated file and compares bytes, §5 step 3 is the whole of its contract, and CI runs both verbs in one step (§8) so `validate` reports it at the same moment. Discovering the subjects by globbing the unpublished corpus-intake record *.json: it would sweep in `gap-batch-2-flagging.json`, the superseded 2026-10-30 artifact kept as it was taken, which would red every promotion for ever — the list is explicit for the same reason the harness's `CurrentReadings` is, and a census in `tools/gen-features.Tests/RealRepositoryTests` holds the two copies together.

## 14. First-run reconciliation (historical note)

§6.6 warned that the first full run over the existing FS modules would surface drift. It did: 44 REG010 title mismatches and 3 REG009 milestone mismatches. Three of those were tooling artefacts and produced the two normalisation clarifications now in §6.6; the remaining 18 were genuine drift and were fixed in `spec/features.yaml` per REG010's direction (module table wins). One is worth a second look by the FS-14 owner rather than the registry owner: FS-14's row for `F-SEC-api-limits-options` says "mapping to FS-01 limits", while the limits registry lives in FS-12 §5. The rule was applied as written — the yaml now says FS-01 — so if the table is the thing that is wrong, fix FS-14 and the yaml together.
