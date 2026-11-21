# `Rendlio.Harness` — the FS-13 differential pipeline, and the byte factories

Two things live in this assembly, and the csproj says why they are one:

- the **hostile-input and fixture byte factories** FS-12 and FS-13 §Fixtures name
  (`HostileFileFactory`, `ZipBuilder`, `NumFixtures`, `MinimalPdf`, `HarnessPairs`), and
- the **differential pipeline** of [FS-13 §3](../../docs/FS/FS-13-corpus-oracle-harness.md), steps
  1–3 so far.

FS-13 is the contract; this file records the choices it delegates. `H-HARN-diff-pipeline`.

---

## 1. Why the pipeline is here and not in `harness`

`tests/Rendlio.Harness.Cli` is the `harness <verb>` binary and owns FS-13 §7's `score` verb, which
will one day run this pipeline. The pipeline is nevertheless here, for one reason that is not a
preference:

**`spec/dependency-policy.json` admits `PdfPig` and `PDFtoImage` — and the three
`bblanchon.PDFium.*` natives — into `tests/Rendlio.Harness` and into no other project.** The
restriction is `projects-only` with a one-entry list, and it is load-bearing rather than
bookkeeping: `docs/adr/012-pdfium-rasteriser-licence-chain.md` enumerates pdfium's components one by
one and concludes that every attribution duty in that table is a duty of *redistribution*, which
this repo never incurs because this project is `IsPackable=false` and nothing project-references it.
`tests/Rendlio.Cli.Tests/Adr012RasteriserPinTests.cs` holds both halves from the outside, and FS-13
§3 step 2 names pdfium as the renderer. So the rasteriser goes where the renderer is allowed, and the
steps around it go with it.

Three consequences, all deliberate, all visible in the code:

| | |
|---|---|
| **The `score` verb cannot call this yet.** | Lifting the pipeline into a library that verb can reference means putting pdfium into a second project's graph, which is a dependency-policy edit and a re-read of ADR-012's containment argument. That is its own change; nothing here pre-empts it. |
| **The FS-10 §2 argument vector exists twice.** | `tests/Rendlio.Harness.Cli/CandidateRender.cs` has it for `score`; `RendlioSheetsCli.cs` has it here. This project references no other project in the repo — the condition ADR-012 attaches, and what keeps the byte factories independent of the code that reads them — so they cannot be shared. `RendlioSheetsCliTests` reads that file and asserts the two option sets are equal; both are separately checked against FS-10 §2's own option table. |
| **FS-13's Warning-codes table has two readers.** | `PipelineHrn` carries the one row steps 1–3 can emit (`HRN004`); `tests/Rendlio.Harness.Cli/Hrn.cs` carries all twelve. Both are asserted against the FS's own table, so neither can drift, and the same arrangement already applies to `HarnessRepoPaths`' copy of the repo-root walk. |

## 2. The seam: step 1 is swappable *and* skippable

`ICandidateAdapter` is FS-13 §6.2's contract — `Name`, `Version`,
`ConvertAsync(xlsxPath, pdfOutPath, ct)` — plus one member §6.2 does not have, `CacheIdentity`, for
the reason §4 below gives. FS-13 §6 rule 1 says a competitor benchmark run changes step 1 and
nothing else, so the pipeline is written against this interface and against nothing about the
Rendlio Sheets CLI.

**Skipping step 1 is the other half, and it is the shape most runs take.** `DiffPipeline.RunAsync`
takes the adapter as nullable; with no adapter it starts at step 2 over two prepared PDFs. That is
how `harness rebaseline` diffs two oracle trees (FS-13 §2.4) and how every pair under
`spec/fixtures/HARNESS/` runs — FS-13 §Fixtures: *"inputs are prepared PDF pairs plus an expected
`score.json` fragment, not workbooks."* A no-op adapter would have had to invent an exit code it
never saw.

`RendlioSheetsCliAdapter` is the implementation for the engine under test. It starts a **process**,
because FS-13 §3 step 1 calls the CLI "the surface under test" and an in-process call would measure a
library while the scoreboard claimed to measure the product. `harness` holds itself to no
`Process.Start` (its README §1); this assembly makes no such claim, and the seam that crosses that
line is exactly this interface.

## 3. Step 2, and the one pixel FS-13 does not account for

FS-13 §3 step 2 asks for 150 dpi, a 24-bit sRGB PNG per page, an 8-bit grayscale derivation
`Y = round(0.299R + 0.587G + 0.114B)`, and `1 pt = 150/72 px ≈ 2.0833 px`. All four are constants in
`RasterConstants`, traceable to that sentence, and `PdfRasterTests` reads the sentence back out of
the FS.

Four readings the FS leaves to an implementation, each measured rather than assumed:

- **`round` is round-half-away-from-zero**, the arithmetic reading of the word, not .NET's
  round-half-to-even default. The two differ only on an exact `.5` and only by one grey level, but
  the derivation is the input to a signed SSIM floor, so it is written out rather than inherited from
  whichever overload came to hand.
- **The raster is one pixel short of the conversion, and that is pdfium's arithmetic.** A 612 × 792
  pt page rasterises to 1275 × **1649** px on pdfium 139.0.7215 through `PDFtoImage` 5.1.1 — exact on
  the width, one short on the height, on both arms of the wrapper's aspect-ratio switch. It is pinned
  as a literal, because ADR-012 says outright that a pdfium bump "can move antialiasing by a pixel,
  which re-baselines the whole corpus": if the extent moves, that has to arrive as a red test. This
  front asks the renderer for 150 dpi and records what it gives rather than forcing pixel dimensions,
  which would be rasterising *to a size* instead of *at a resolution*. **Steps 1–3 do not depend on
  the difference** — a page pair goes through one rasteriser, so both halves get the same extent —
  but the step-4 sibling maps probe regions from points into pixels, where the shortfall accumulates
  to 0.48 pt over 792 pt, just inside RUBRIC §3.3 N2's 0.5 pt noise floor. Which of the two mappings
  a mask uses is a decision that front has to take deliberately, and FS-13 states the factor without
  stating the extent.
- **The media box comes from pdfium, not from the raster.** Back-converting 1649 px would give
  791.52 pt, and the media-box delta this feeds to the drift rule is compared against that same
  0.5 pt floor.
- **A document pdfium will not open at all fails on page 1.** `HRN004`'s template is page-scoped
  ("Rasterisation failed for {pdf} page {n}") and a document that never opened has no page of its
  own; page 1 is the first unit of work asked for and not delivered, which is a page that really did
  not come out rather than a number invented for the slot. The rasteriser therefore works page by
  page even though the wrapper offers a whole-document call.

`PlatformNotSupportedException`, not `HRN004`, on a platform with no pdfium native: FS-13 §4.2 calls
that an infrastructure error (exit 2), and a harness that scored a missing native library as band D
would publish it.

## 4. The raster cache

Keyed by content, under `runs/raster-cache/` — `runs/` being FS-13 §1.2's CI-artefact tree, which
`.gitignore` root-anchors so it can never be committed.

| | Key |
|---|---|
| candidate | `("candidate", sha256(workbook), CacheIdentity, engine name, engine version)` |
| oracle | `("oracle", <build>-<channelCode>, sha256(pdf))` |

Components are joined with `U+0000` — which none of them can contain — so no two component lists
produce one joined string, and the kind enters first so the two shapes cannot collide.

**Why the candidate key is sound, and the one thing it rests on.** FS-13 §3 step 1: *"Determinism
makes candidate bytes a pure function of (input, options, engine version), so rasters are cached by
that key."* That determinism is `--deterministic`'s, and the flag is on every vector
`RendlioSheetsCli.Arguments` builds. Take it off and this stops being a key.

**`CacheIdentity`, and why it is not the report's `options`.** FS-10 §7.1's
`canonicalizedOptionsJson` is the engine's own record of a run and is what the run state stores —
but it carries the resolved `fontsDirs`, an absolute path on the machine that ran. Two runners
scoring one corpus into two scratch directories would then produce two keys for one render. So the
key uses the adapter's own machine-independent identity: the same pins, with the paths out and
`--fonts-dir` rendered as the FS-13 §2.5 **profile name** — which is the machine-independent identity
of that directory, because `tools/font-profiles` verifies it against a committed hash lock before a
run may score.

**Rasters, not renders.** A hit skips step 2 and nothing else; step 1's exit code and compat report
are part of the file result and are not derivable from a raster. The saving that matters is on the
other side — an oracle PDF is fixed for the life of a build pin, so on the nightly full-corpus run
every oracle raster is a hit.

**A hit is the same raster or it is a miss.** The manifest records a SHA-256 per plane, and
`TryRead` verifies both before it hands anything back. The extent alone does not identify a raster:
a PNG truncated after its IHDR still decodes to the declared size with blank trailing rows, and one
overwritten with different pixels at the same size decodes perfectly — either would be served up and
produce a wrong SSIM with no diagnostic at all. An absent digest is a miss too, so an entry written
before the field existed is re-earned rather than trusted. The media box is written round-trippable
for the same reason one step out: at four decimals A4's 595.2760009765625 pt came back 595.276, so a
page that hit the cache and the identical page that missed it reported a non-zero `MediaBoxDelta` —
which is the first question the step-5 drift rule asks.

**No sampling, and therefore no seed.** The reproducibility rail asks that any cache-bypass or
sampling behaviour be seeded and the seed recorded. There is none to seed: the cache is consulted
for every document, and the only way past it is an explicit `bypass` boolean a caller sets and the
run state records as `Bypassed`. A probabilistic bypass would need a random source, which this
harness does not have by design.

## 5. What steps 1–3 produce

`DiffPipelineState` — the run state. Not `score.json`: FS-13 §3 step 6 emits that document and is a
sibling change, so what this front owes is a value carrying everything §3.1's record will need from
steps 1–3. The fields §3.1 has and this has not (`Oracle`, `FontProfile`, `RubricVersion`,
`SsimPerPage`, `TextDiffs`, `WorstFindings`) belong to the run's configuration or to steps 4–5.

The verdict is **derived**: `RubricVerdict.From` is RUBRIC §6 applied to the finding list, and §5's
acceptance with it. A band that could be set alongside its own findings is a band nobody could
reproduce from the evidence RUBRIC §1.3 requires — the same rule
`HarnessFixtureManifestTests` already applies to the committed fragments.

Three stops, and what each records:

| Condition | Finding | HRN | `stepsSkipped` |
|---|---|---|---|
| step 1 exits 3, 4 or 5 | `C-RENDER-FAIL` | — | 2, 3, 4, 5 |
| either document will not rasterise | `C-RENDER-FAIL` | `HRN004` | 3, 4, 5 |
| `oraclePages != candidatePages` | `C-PAGE-COUNT` | — | 4, 5 |

**Every step observes the cancellation token**, including on the step-1-skipped path — which is
the shape most runs take, and the path on which step 1, the only step that used to read it, does not
execute at all. It is read at the entry, after step 1, before each rasterisation, once per page
inside the rasteriser and once per page of a cache write, which is where the time actually goes. A
render the caller has **already** cancelled starts no engine at all, and one cancelled in flight
kills the child and its tree. Both halves are needed and the first is the one that was missing: an
unkilled child renders to completion into a directory the caller is unwinding and holds a handle on
it, which over a corpus is one orphan `rendlio` per in-flight file and a next run whose clean-up
fails on a locked file.

**The launch guard is why that is now testable, and the story is worth keeping.** The first draft
started the engine even for an already-cancelled call and relied on the kill to catch it — correct
reasoning, and exactly the defect: between the launch and the kill there is a window the parent
loses under load. A unit fixture renders in about a second and `dotnet test rendlio.sln` runs thirty
assemblies at once, so the child finished first, and the row watching for that failed on Ubuntu
while passing on Windows and passing again with this assembly alone. Guarding the launch closes the
window and makes the absence of a document unconditional. The mid-render kill stays best-effort by
nature, so nothing asserts an absence of bytes for it; `Terminate` is pinned directly instead,
against a child a test starts and holds open through `sheets convert -`'s unwritten standard input.

Step 6 is never in `stepsSkipped`: *"emit `score.json` with band D, stop for this file"* means the
score is emitted. And step 1's own failure is a finding rather than a diagnostic — RUBRIC §3.1 rule
C6 — because a candidate engine that cannot render is a fidelity result about the engine, not a fault
in the measuring apparatus.

Both sides take the same three: step 2 *ran* and failed, so it is not itself skipped, and an
oracle-side failure happens before the candidate is ever rasterised. Which side it was is in the
finding's detail — RUBRIC §3.1 C6's wording is about the *candidate* engine and FS-13 §3 step 2 says
"band D" without distinguishing the two, so a bad baseline scores a CRITICAL whose code reads as a
claim about the engine. FS-13 offers no second code, so what this front owes is that a reader can
tell them apart without opening the run.

A rasterisation failure carries a `C-RENDER-FAIL` **beside** its `HRN004`, because FS-13 says "band
D" and a band is a property of a finding list under RUBRIC §6. There is no code for "the harness
could not read it", and the honest reading of a document that will not rasterise is that no usable
PDF came out of the render.

## 6. What must never happen here

**No corpus file is scored.** RUBRIC v1.0.0 §12 carries three blank signature rows, and no fidelity
result may be produced or circulated until they are filled (M1-WORK-PLAN §1.2). The mechanical
enforcement lands with the step-6 scorer, which is the verb that reads
`spec/harness-config.yaml`'s `rubric.signedDate`; until then the only inputs this pipeline sees are
`spec/fixtures/HARNESS/` pairs and committed unit-fixture workbooks. A unit fixture is not a corpus
file — FS-13 §1.1 keeps the tiers distinct — and a band A over a document paired with itself is a
statement about the pipeline, not about the engine.

**No `ProjectReference` out of this project.** `RendlioSheetsCli.Binary()` locates the built CLI by
walking this assembly's own output path, the way `tests/Rendlio.Cli.Tests/CliBinary` does. A
build-order edge to `src/Rendlio.Cli` would guarantee the binary is there and would also make this
assembly a referrer of the engine — the one thing the csproj rules out. Its absence is a named
failure pointing at `dotnet build rendlio.sln`, not a skip nobody reads.

## 7. Definition of done for a change here

Per `CONTRIBUTING.md`, with FS-13's two adaptations: the PR names its `H-*` id (FS-13 contributes no `F-*`
ids, so there is no `spec/features.yaml` entry), and "report coverage" means HRN-table coverage —
every diagnostic comes from `PipelineHrn`, whose rows are asserted against FS-13's own table by
`PipelineContractTests`.

A diff here now reaches pdfium and Skia natives, which is row 7 of `docs/DEVELOPMENT.md` §6's
platform-sensitivity checklist, and it starts a process, which is row 5. Run the Linux leg:

```bash
pwsh -File tools/linux-gate/linux-gate.ps1 engine
```

**`engine`, and not this project as a scope.** `linux-gate`'s own help offers a single test project
as a valid scope, and for this one it is not: four rows drive the built `rendlio` binary, a
project-scoped run does not build `src/Rendlio.Cli`, and the four fail with
`'/work/src/Rendlio.Cli/bin/Release' does not exist`. Those are not divergences. The reason they
fail loudly rather than skipping is §6's — a skip nobody reads is worse — but a reader following the
script needs to be told which scope answers the question.
