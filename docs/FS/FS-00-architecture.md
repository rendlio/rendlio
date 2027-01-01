# FS-00 — Architecture, Vocabulary & Conventions

**Status:** normative. Every other FS module builds on this document. Where another FS module and FS-00 conflict, FS-00 governs; file an issue to reconcile.

Where two **peer** modules conflict, neither governs by seniority; **§15** states the three rules that resolve it and works the first example.

**Traceability:** URS §1, §3 (ENG-*), §5 (PKG-*), ENG-60 (language decision), ENG-33 (determinism).

## 1. Purpose

Rendlio Sheets is a native, self-contained engine that converts `.xlsx`/`.xlsm` workbooks into print-faithful **PDF 1.7**, **PDF/A-2b**, and **PNG** — with no Microsoft Office and no LibreOffice — plus a machine-readable **compatibility report** for every conversion. This document fixes the architecture, module boundaries, shared vocabulary, and conventions that make the FS modules composable and the codebase implementable by parallel contributors without coordination meetings.

## 2. Product naming (fixed)

| Thing | Name |
|---|---|
| Brand / family umbrella | **Rendlio** — never a product name on its own |
| Product (this engine) | **Rendlio Sheets** |
| CLI binary / dotnet tool command | `rendlio` · command grammar `rendlio sheets <verb>` (verbs: convert, diagnose, fonts, license, version); `rendlio --version` stays top-level |
| NuGet packages | `Rendlio.Sheets.Tool` (global tool, M2) · `Rendlio.Sheets` (library, M4) |
| Docker image | `ghcr.io/rendlio/sheets` (registry of record) · the Docker Hub account `rendlio` is reserved (name-hold account); it holds the namespace only and implies no `rendlio/sheets` publication, which is deferred until an explicit signal — see ops DOCKER-REGISTRY-DECISION.md §5, §6.3 |
| GitHub org | `rendlio` (the repository `rendlio/rendlio` is **not** renamed — only the image name carries the product segment) |
| Domains | `rendlio.com` (product, docs, playground) · `rendlio.org` (Rendlio, transparency) |
| Env var prefix | `RENDLIO_` |
| Schema URLs | `https://rendlio.com/schemas/<name>/v<major>.json` |

The former working name "SheetRender" must not appear anywhere in code, docs, or marketing. Neither may "Cells" or "Spreadsheet" as a product name — both are rejected coinages. "Rendlio" alone is the brand umbrella: in any new prose, package metadata, warning string or legal text, the product is **Rendlio Sheets**.

Machine identifiers and display strings never mix. The machine product id is `sheets`; the display string is "Rendlio Sheets". `suite` is reserved for a future bundle and has no rows anywhere.

C# namespaces do not carry the product segment: the bare Rendlio namespace stays empty forever; generic-named namespaces (Model/Layout/Ooxml/Engine) are flagship-scoped until IR change control promotes them to shared spine.

`RENDLIO_*` environment variables are family-scoped: an identical name carries identical semantics in every Rendlio engine binary, and an unrecognised `RENDLIO_*` variable is ignored, never an error. Where an engine needs a divergent value, the engine-prefixed form `RENDLIO_<ENGINE>_*` takes precedence over the family name in that engine only. Service-side operational flags (e.g. `PLAY_ENABLED`) are ops-internal and exempt.

## 3. The pipeline

One-way data flow. Every stage has a single input type and a single output type; stages never reach backward.

```
 .xlsx/.xlsm bytes
        │
 ┌──────▼───────┐   guarded ZIP/OPC + hardened XmlReader          (FS-01, FS-12)
 │ 1. PARSE     │──► raw parts → typed part models
 └──────┬───────┘
 ┌──────▼───────┐   immutable workbook model; theme/indexed/tint
 │ 2. MODEL     │   colors resolved to sRGB; styles flattened      (FS-01)
 └──────┬───────┘
 ┌──────▼───────┐   saved results, or all formulas calculated
 │ 3. VALUES    │   through an external engine                     (FS-11)
 └──────┬───────┘
 ┌──────▼───────┐   number-format engine → display strings         (FS-02)
 │ 4. FORMAT    │   CF evaluation → resolved cell facets           (FS-04)
 └──────┬───────┘
 ┌──────▼───────┐   grid metrics (MDW), text measurement/shaping,
 │ 5. LAYOUT    │   print model, pagination                        (FS-03, FS-06)
 └──────┬───────┘   charts → vector geometry                       (FS-05)
 ┌──────▼───────┐
 │ 6. IR        │   DocumentIr — serializable display list         (FS-08)
 └──────┬───────┘
 ┌──────▼───────┐   IR → PDF (IPdfEmitter)                         (FS-07)
 │ 7. EMIT      │   IR → PNG (SkiaSharp)                           (FS-07)
 └──────┬───────┘
 ┌──────▼───────┐
 │ 8. REPORT    │   compat report accumulates across ALL stages    (FS-09)
 └──────────────┘
```

Rules:

- **R1.** The IR (stage 6) is the only interface the emitters see. Emitters know nothing about spreadsheets; layout knows nothing about PDF.
- **R2.** The compat report is an accumulator threaded through every stage (`ReportBuilder`), not a post-hoc scan. A stage that skips or approximates anything records it at the moment of decision.
- **R3.** No stage performs I/O except PARSE (read) and EMIT (write). No network anywhere, ever (ENG-34; analyzer-enforced, see §9).
- **R4.** Everything after PARSE is deterministic pure computation over the model. Given identical input bytes + options, the IR is byte-identical when serialized canonically (ENG-33).

## 4. Solution layout

```
rendlio/
├── src/
│   ├── Rendlio.Ooxml/           # stage 1: guarded OPC/ZIP + SpreadsheetML parsing
│   ├── Rendlio.Model/           # stage 2: immutable workbook model + style resolution
│   ├── Rendlio.NumberFormats/   # stage 4: format engine (no deps on Model — pure)
│   ├── Rendlio.Layout/          # stage 5: grid metrics, print model, pagination, CF paint
│   ├── Rendlio.Charts/          # stage 5: ChartML → IR geometry
│   ├── Rendlio.Images/          # FS-01 §2.1 media normalisation, FS-12 §11 image guards
│   ├── Rendlio.Text/            # font resolution, metrics, shaping (HarfBuzzSharp)
│   ├── Rendlio.Ir/              # stage 6: IR types + canonical JSON (de)serialization
│   ├── Rendlio.Render.Pdf/      # stage 7: IPdfEmitter + PdfSharp-backed M1 emitter
│   ├── Rendlio.Render.Png/      # stage 7: SkiaSharp rasterizer
│   ├── Rendlio.Report/          # stage 8: ReportBuilder, schema types, serializer
│   ├── Rendlio.Recalc/          # stage 3 adapter (M4, gated) — see FS-11
│   ├── Rendlio.Engine/          # the orchestrator: options → pipeline → outputs
│   ├── Rendlio.Cli/             # thin shell over Rendlio.Engine — see FS-10
│   └── Rendlio.Sheets/          # the .NET library: all of the above but the shell, in one assembly — see FS-14
├── tests/                       # one test project per src project + Rendlio.Harness/ + Rendlio.Fuzz/ (FS-12 fuzz targets)
├── native/                      # Rust sources of the shipped native libraries — NOT in rendlio.sln
│   └── rendlio-recalc-shim/     # FS-11 §5.1's cdylib over the ADR-019 formula engine; Cargo.lock committed
├── spec/
│   ├── features.yaml            # THE feature registry (single source of truth)
│   ├── fixtures/<AREA>/...      # unit fixtures (input.xlsx + expected + README)
│   └── recalc-profile-v1.yaml   # the functions that are calculated, for rules and for cells
├── schemas/
│   └── compat-report.v1.schema.json
├── apps/
│   ├── container/               # the image ghcr.io/rendlio/sheets
│   └── cli-conformance/         # the contract suite of the command line
├── site/                        # FS-17 Astro + Starlight (M2)
└── docs/                        # URS, FS, RUBRIC, MANAGER-TODO, ADRs
```

Dependency direction is strictly downward in the pipeline order; `Rendlio.Ir`, `Rendlio.Report`, and `Rendlio.NumberFormats` are leaf libraries with no project references. `Rendlio.Engine` is the only project that references everything.

`native/` is the one tree MSBuild does not own. Its crates are built by `cargo` — in a container on the developer loop (`tools/recalc-shim/build.ps1`), on a per-OS runner matrix in CI (ADR-019 decision 8) — and the resulting libraries reach a build as `runtimes/<rid>/native/` payloads on the one project permitted to P/Invoke them (FS-11 §5.3), never as a project reference. So `dotnet build rendlio.sln` neither needs a Rust toolchain nor fails without one: the payload is absent from a fresh checkout and the managed side degrades (FS-11 §2.7(g)). The tests that do require the library live in their own solution outside `rendlio.sln`, because §11's definition of done makes the solution-wide suite mandatory on every change: an assembly inside it that fails without a Rust build would put a container build in front of every work item in the tree, whatever that item touched.

## 5. Platform & dependency policy

- **.NET 10 / C#**, `LangVersion latest`, nullable enabled, warnings-as-errors.
- The engine targets `net8.0;net10.0` (library) and publishes the CLI as framework-dependent dotnet tool + self-contained NativeAOT-ready binaries per RID (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`).
- **Which tests run on `net8.0`.** What ships for both frameworks is tested on both: `Rendlio.Sheets.Tests` holds the library on each of them to the bytes of the command line, which runs on `net10.0`. Of the engine's own test projects those run on both where the runtime has a say: `Ooxml`, `Model`, `NumberFormats`, `Text`, `Charts`, `Ir`, `Report`, `Render.Pdf` and `Engine`. The others run on `net10.0` alone, because a second framework doubles their time and a difference in what they hold shows in the bytes. One difference between the runtimes to know when writing engine code: a `double` that does not fit an `int` or a `long` is cut to the nearest value from .NET 9 on, and is left to the processor on .NET 8. Check the range before the cast.
- **MSBuild `$(Platform)` is pinned to `AnyCPU` repo-wide** in `Directory.Build.props` rather than left to the SDK default, so build output is always `bin/<Configuration>/<TFM>/` with no platform segment. `rendlio.sln` maps every project to `Any CPU`, so a project-level build must resolve the same `bin/<Config>/` a solution build writes to; without the pin, a shell that exports a `Platform` variable (every VsDevCmd does, as do CI images and developer shells) silently redirects project-level output to `bin/x64/<Config>/`, and every no-build step then reads a missing or stale assembly — reporting a verdict, green as easily as red, for code it never compiled. Architecture selection is `RuntimeIdentifier` — the per-RID publishes above — never `Platform`. The solution's `x64`/`x86` configurations are kept: they all map onto `Any CPU`, so removing them closes nothing for a bare-project build and makes a solution build fail (MSB4126) wherever `Platform` is set. Pinned by `tests/Rendlio.Cli.Tests/BuildOutputPathTests.cs` and `tests/Rendlio.Cli.Tests/RepoBuildConfigurationTests.cs`.
- **Dependency licence policy: MIT / Apache-2.0 / BSD / OFL, plus CC0 for public-domain dedications and `Unicode-3.0` for the Unicode Character Database.**
  - Approved: `SkiaSharp`, `HarfBuzzSharp`, `PdfSharp` 6.2+ (M1 emitter, behind `IPdfEmitter` — ADR-001), `PdfPig` (harness only), veraPDF (CI only, Java acceptable in CI).
  - Banned: anything GPL/AGPL/LGPL, iText, HyperFormula, closed-source SDKs. **Share-alike is copyleft**: `CC-BY-SA-*` is banned for the same reason `LGPL-*` is, and the distinction from `CC0-1.0` below is the whole of why that one is admissible.
  - **`CC0-1.0` was added by ADR-016** and the argument is recorded there rather than here: a public-domain dedication attaches *no* condition to redistribution, so it grants strictly more than the four licences above, which each attach at least notice retention. Admitting it widens the list and narrows nothing about what Rendlio Sheets may ship. It is not a general licence for creative-commons work — the reciprocal families stay banned — and every component claiming it still owes its own ADR and its own `evidence` (DEP003). Instances to date: FS-07 §7 row 3's bundled sRGB ICC profile, which the widening was argued for (ADR-016).
  - **`Unicode-3.0` was added by ADR-017**, and the argument is there rather than here: the Unicode Character Database is where the engine's `Line_Break` (FS-06 §12) and `Bidi_Class` (FS-06 §6.3) tables come from, the only alternatives are a property .NET does not expose and the host's ICU (FS-00 §3 R4 rules that out), and the licence's only condition is notice retention — strictly less than OFL-1.1's, and not share-alike. **One id, not a family**: `Unicode-DFS-2015`, `Unicode-DFS-2016` and `Unicode-TOU` stay off the list, and a component claiming one brings its own ADR. ADR-017 also settles what "vendored" means for UCD data: a *derived* table (`LineBreakProperty`, `BidiClass`) is source and carries its provenance — every source file's URL and SHA-256, and the derivation — in its own remarks, while a UCD file committed byte-for-byte is a component and is declared below. Instance to date: `spec/fixtures/TXT/linebreak-uax14/LineBreakTest.txt`, Unicode's conformance data for UAX #14, with its licence text beside it.
  - Every new package requires a licence check recorded in `docs/adr/` and lands in the SBOM.
  - **Enforced, not just documented.** The machine-readable form of this policy is `spec/dependency-policy.json`, and `tools/licence-gate` fails CI on any violation — including transitive dependencies, `Directory.Packages.props` pins nothing references yet, and the two exceptions above (PdfPig harness-only, veraPDF never a dependency). A package with no recorded licence check fails the gate. See FS-12 §15.6 and ADR-007.
  - **Vendored third-party files count as dependencies**, and no package graph can see one. `docs/DEVELOPMENT.md` §5 permits attribution-compliant vendoring of MIT/Apache/BSD/OFL work "recorded in an ADR + SBOM"; the machine-readable half of that record is the same policy file's `vendoredAssets` section, which declares each component's SPDX licence, its `evidence`, the provenance manifest that carries its hashes, and every path it covers. The gate holds it to the rules above, asserts the declaration and the manifest describe the same files, and fails on a `*.ttf`/`*.otf`/`*.ttc` under `src/**` that nothing declares — so the section cannot drift out of step with the tree. `licence-gate sbom-merge` then puts those components into the CycloneDX SBOM the generator cannot produce them for (FS-12 §15.3, ADR-006, ADR-011). First instance: FS-06 §2's OFL font faces and their licence texts — eight faces and two texts when
ADR-011 opened the section, twenty-six and five since ADR-018, which is the point of a gate that
compares the declaration against the tree rather than against a number. Second, and the one that made the sweep's extension list a maintained thing rather than a font rule: FS-07 §7 row 3's bundled sRGB ICC profile and its CC0 text (ADR-016), which is why `.icc` joined `.ttf`/`.otf`/`.ttc` there — a vendored binary the sweep does not recognise is a component that can ship with no licence, no evidence and no ADR while every gate stays green. Third: FS-06 §12's Unicode conformance data and the Unicode licence text beside it (ADR-017), under `spec/fixtures/`, which the `src/**` sweep does not reach either — what holds it in step is the suite that reads the file, which pins its SHA-256.
  - **A native library's crate tree counts as dependencies too**, and no package graph can see one either: a crate is in no `packages.lock.json`, no `Directory.Packages.props` pin and no CycloneDX run over the solution, so ninety-odd of them can be compiled into a `cdylib` that ships in the product package under no licence check at all. The same policy file's `nativeComponents` section is the machine-readable record: one entry per shipped native library, carrying the upstream pin (URL, tag, commit), the SPDX id relied on, the RIDs it ships for, the committed `Cargo.lock` and crate-licence snapshot the gate reads, and one attested row per crate. The gate holds every row to the rules above, asserts that the lock, the snapshot and the attestation describe the same crates, and fails on **any `Cargo.lock` in the tree that no entry names** — the whole tree, minus one carve-out for the spike probes' scratch under the unpublished discovery notes, which measures an upstream rather than describing anything this repo builds (ADR-019 decision 7, `tools/licence-gate/README.md` §11) — so the section cannot drift out of step with the tree, and the first commit that brings a crate tree in cannot land without its attestation. `licence-gate sbom-merge` then puts the crates into the CycloneDX SBOM the generator cannot produce them for, each with its `pkg:cargo/…` purl (FS-12 §15.1/§15.3, ADR-019). First instance: FS-11 §5.1's `rendlio-recalc-shim` and the Formualizer tree behind it — decided and attested by ADR-019, and the register is empty until the shim's own commit fills it.
  - **What is compiled into a prebuilt library of a package counts too**, and the package's licence does not cover it: SkiaSharp and HarfBuzzSharp are MIT and their libraries hold some fifteen other projects. `packagedNatives` in the same policy file names them, and the gate looks for them in the restored packages. A GPL, AGPL or LGPL part is banned there as everywhere. A part under another licence outside the list above may ship only if the policy names it with the reason: a library comes whole, and the alternative is to compile it ourselves. The nine licences this admits today, one of them closed source, and what each asks for, are in ADR-022.
- Language decision (URS ENG-60): **.NET core now**; Rust components only as pre-built native deps (recalc engines, M4). Flip-to-Rust criteria are pre-registered in the URS and scored at G3 — never argued mid-build. The IR and report schemas are language-neutral so a core swap never invalidates fixtures, harness, or scoreboard.

## 6. Units, coordinates, colors

| Convention | Rule |
|---|---|
| Canonical length unit | **points** (`double`), 1 pt = 1/72 in. All IR geometry, page sizes, font sizes in pt. |
| EMU conversion | `pt = emu / 12700.0` (drawings, chart positions) |
| Pixel math | Columns and rows are whole pixels of a **600 dpi** printer, 0.12 pt each, as Excel's PDF export has them (FS-03 §2, §3) |
| Excel column width | stored as 1/256 of Normal-font MDW characters — formulas in FS-03 §2 |
| Row height | stored directly in points |
| Page coordinates | origin **top-left**, +x right, +y down, in pt |
| Text origin | `TextRun.yBaselinePt` is the **baseline**, not the ascender |
| Colors | resolved to **sRGB RGBA** (`uint` 0xRRGGBBAA) in stage 2. Theme slots, indexed palette, and tint/shade math live in FS-01; nothing downstream of MODEL ever sees a theme reference |
| Angles | degrees, clockwise-positive (matches ChartML `firstSliceAng`) |
| Dates | serial date system per workbook (1900 incl. leap-bug rule / 1904), converted to `DateTime` only inside FS-02 formatting |

## 7. The feature registry — `spec/features.yaml`

The single source of truth wiring FS ↔ engine ↔ compat report ↔ fixtures ↔ docs ↔ scoreboard.

- Feature ID format: `F-<AREA>-<slug>` with `AREA ∈ {PARSE, STY, NUM, LAY, CF, CHT, IMG, TXT, PDF, PNG, REC, LIC, SEC}`.
- Registry entry fields: `id`, `area`, `title`, `milestone` (`M1 | M1S | M2 | M4 | M5 | M6 | OUT` — M2 covers launch-surface features such as licence tooling), `fs` (owning FS doc), `fixtures` (list).
- **Every FS module declares its features**; CI validates that (a) every feature ID referenced in code (`Features.F_LAY_FitToPage` style constants generated from the yaml), tests, or report output exists in the registry, and (b) every registry feature has ≥1 fixture.
- The engine's report accumulator only accepts registered feature IDs — an unregistered ID is a build error, not a runtime surprise.
- Statuses a feature occurrence may carry in a report: `rendered | approximated | unsupported | skipped` (definitions in FS-09 §3). Content that is OUT of scope forever must still be **detected** at parse time and reported — silence is a defect (URS "no silent approximation").

## 8. Warning codes & exit codes

Warning code ranges (each FS module defines its codes in a table; the union is [`docs/public/warning-codes.md`](../public/warning-codes.md), which `PublicWarningCodesTests` writes from the code and compares with these tables):

| Range | Domain | Owner |
|---|---|---|
| W1xxx | parse / OPC / ZIP | FS-01 |
| W2xxx | styles / number formats | FS-01 (W2001–W2099), FS-02 (W2100–W2199) |
| W25xx | conditional formatting | FS-04 |
| W3xxx | layout / print | FS-03 |
| W4xxx | charts / drawings / images | FS-05 (W4001–W4099), FS-01 (W4101–W4199), FS-19 (W4201–W4299) |
| W5xxx | fonts / text | FS-06 |
| W6xxx | formulas / recalculation | FS-11 |
| W7xxx | PDF / PNG output | FS-07 |
| W8xxx | limits / security | FS-12 |
| W9xxx | reserved, family-shared | none (the range stays reserved) |

W9xxx meanings are family-shared and are never redefined per product (FS-09 §2, 'Family scope of this contract').

Exit codes (normative, FS-10 §4): `0` clean · `1` rendered-with-warnings · `2` unsupported-content present · `3` invalid input · `4` resource limit hit · `5` internal error.

## 9. Enforced invariants (Roslyn analyzers)

Custom analyzers ship in `Rendlio.Analyzers` and fail the build:

| Rule | Invariant |
|---|---|
| `RENDLIO001` | No `HttpClient`/sockets/DNS/`Process.Start` anywhere under `src/Rendlio.*` (engine has no network and spawns nothing) |
| `RENDLIO002` | No `DateTime.Now`/`Random`/`Guid.NewGuid` in engine code paths — inject `IClock`/derive from input hash (determinism) |
| `RENDLIO003` | Report feature IDs must come from the generated `Features` constants (no string literals) |
| `RENDLIO004` | Public API changes require the `PublicAPI.*.txt` baseline update. The library `Rendlio.Sheets` is the one public API there is, and `Microsoft.CodeAnalysis.PublicApiAnalyzers` holds this rule there (FS-14 §3) |
| `RENDLIO005` | No unguarded `XmlReader`/`XDocument` creation — XML parsing only through the hardened settings factory (FS-12) |

## 10. Error philosophy

- **Unsupported content is not an error.** The engine renders what it can, reports what it can't, and exits 2 only to signal "the report contains unsupported entries". It never throws for content.
- Exceptions are reserved for: invalid input (not a workbook / encrypted / corrupt beyond recovery → exit 3), resource limits (exit 4, partial outputs deleted), and bugs (exit 5).
- Every user-facing message states what happened *and what to do about it* (file, location, remedy or docs link).

## 11. Testing & definition of done

- **Fixture-driven.** Every feature ID has ≥1 fixture under `spec/fixtures/<AREA>/<name>/` containing `input.xlsx`, `README.md` (intent, provenance), and expectations: `expected.ir.json` (golden IR) and/or targeted assertions.
- **Fixture-input validity is declared, not assumed.** A fixture input is input: opening cleanly in desktop Excel is **not** a requirement, because hostile fixtures (FS-12 §2) and tolerance fixtures (FS-01 OPEN-9) exist precisely to be refused, and the `input.xlsx` filename is an input contract rather than a validity claim. What *is* required is that every workbook committed under `spec/` — fixtures and `spec/fuzz-seeds/` alike — carries a row in `spec/excel-verdicts.json` declaring its expected Excel verdict (`opens` / `refuses-by-design` / `refuses-undeclared`), pinned to the bytes by SHA-256, with a pointer to where that expectation is written down. A new workbook fixture lands with its ledger row **in the same PR**; `tools/fixture-verdicts check` fails otherwise, and changing a workbook's bytes fails until the row is refreshed by `tools/fixture-verdicts probe` against a real Excel. Note that hostility and Excel-openability are orthogonal — a decompression bomb is well-formed OOXML that Excel loads happily. Taxonomy and workflow: `spec/fixtures/README.md`.
- **Golden IR** comparison is the unit-level oracle; the Excel-oracle visual diff (FS-13) is the corpus-level oracle; **RUBRIC.md** defines pass/fail bands.
- Deterministic mode makes golden-file tests exact: same input + options ⇒ identical canonical IR JSON and identical PDF bytes.
- Definition of done for any PR: code + tests + fixture(s) + feature-registry entry + compat-report coverage + docs touched. CI enforces registry/fixture cross-checks, analyzer rules, corpus non-regression (nightly), veraPDF (for PDF/A paths), and fuzz smoke.

## 12. Development contract

The conventions that keep the work consistent are specified in `docs/DEVELOPMENT.md` and `CONTRIBUTING.md`; the load-bearing ones: work is sliced per FS section; the FS text is the requirement (contributors must not invent behavior — anything ambiguous becomes an `OPEN-n` item with a fixture-discovery task, never a guess); golden fixtures are written before implementation; "as Excel does" is banned in code comments and PRs alike.

## 13. ADR index

Architecture decisions live in `docs/adr/NNN-*.md`. Seeded:

- **ADR-001 (accepted):** M1 PDF emitter = PdfSharp 6.2 (MIT) behind `IPdfEmitter`. Swap-to-own-writer triggers, evaluated at M4: PDF/A-2b conformance gaps vs veraPDF, non-deterministic output that can't be pinned, subsetting quality, or >2× file-size vs budget.
- **ADR-002 (accepted):** cached-values-first; recalculation only via external permissive engines behind `IRecalcEngine` (FS-11). We never write a formula engine.
- **ADR-003 (accepted):** .NET core, Rust only as pre-built deps; flip criteria pre-registered (URS ENG-60).
- **ADR-019 (accepted):** the external formula engine ADR-002 leaves unnamed is **Formualizer**, pinned at `v0.9.3`, for FS-11's conditional-formatting evaluation — chosen on capability, not licence, and IronCalc disqualified for that scope rather than deferred. Carries the pin, the MIT branch elected out of the upstream's disjunction, the full 103-crate transitive tree with zero licences outside §5's list, the FS-11 §5.4 isolation measurement, the cross-RID build decision and FS-11 OPEN-1's answer (a columnar C ABI wire format).

## 14. Family-shared contracts

The following are family-shared contracts: the Layout IR (FS-08), the compat-report envelope core (FS-09), Rendlio.NumberFormats' public behavior (FS-02), Rendlio.Text's resolution/shaping policy (FS-06), and the FS-12 hardening layer's limits registry. Each has a named owner. Changing one requires a written RFC with cross-product impact review; for the Layout IR the owner's default answer is **no**.

| Contract | FS anchor | Owner |
|---|---|---|
| Layout IR — type set, the frozen nine ops, canonical JSON form | FS-08 (freeze: §2 rule 4) | governed collectively per ops IR-CHANGE-CONTROL.md |
| Compat-report envelope core | FS-09 §2 | governed collectively per ops IR-CHANGE-CONTROL.md |
| `Rendlio.NumberFormats` public behavior | FS-02 | governed collectively per ops IR-CHANGE-CONTROL.md |
| `Rendlio.Text` resolution / shaping policy | FS-06 §1, §6 | governed collectively per ops IR-CHANGE-CONTROL.md |
| Hardening-layer limits registry | FS-12 §5 | governed collectively per ops IR-CHANGE-CONTROL.md |

Ownership is collective: every row above is governed per ops `docs/IR-CHANGE-CONTROL.md`, which fixes who reviews an RFC and what the default answer is. A row naming a collective owner does not waive the RFC requirement above.

## 15. Reconciling peer-module conflicts

Where another FS module and FS-00 conflict, the Status line above governs. Where two **peer** modules conflict, neither governs by seniority and this document does not arbitrate case by case. The conflict is resolved by scope, on three rules:

1. **The module that owns the construct states what is drawn.** A general mechanic stated elsewhere reaches that construct only where the mechanic's own scope clause names it. Appearing in another module's ordering, layer table or z-order list is placement, not scope, and never widens a mechanic to cover something its own text does not.
2. **Fidelity breaks the tie.** Where both readings stay open, the one that discards measured Excel output is the one that owes a report entry at the moment of decision (§3 R2); the faithful one owes nothing. That asymmetry is the whole tie-break and it is all this rule fixes: whether the entry also carries a **warning code**, and whether a new `spec/features.yaml` **row** is owed, is answered by §8, §7 and the owning module's own tables — a module whose warning table has no row for the shape owes no warning, and inventing one is banned, while a deviation is normally counted against a feature that is already registered. A reading that costs fidelity *and* costs a report entry is never the default.
3. **Close it in every module a reader arrives from.** File the reconciliation as an `OPEN-n` row in the owning module, then land the outcome as normative text in *every* module a reader could arrive from, in the same change — a decision recorded in one module is a decision the other module's reader never sees.

First instance, and the worked example: FS-03 §8.10's per-cell clip wrapper against FS-04 §5.10's overhanging CF icon.
