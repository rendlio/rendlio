# `Rendlio.Harness.Pipeline` — the FS-13 §3 differential pipeline, where `harness score` can call it

Steps **1–6** of [FS-13 §3](../../docs/FS/FS-13-corpus-oracle-harness.md), as a library rather than
as test code: `DiffPipeline`, `PdfRaster`, `RasterPairing`, `RasterCache`, `ICandidateAdapter` and
`RendlioSheetsCliAdapter` for steps 1–3; `RegionAnalysis`, `Ssim`, `Ciede2000` and the region seam
(`IRegionSource`, `OracleRegionMasks`, `FixtureRegionFile`, `PdfTextExtraction`) for step 4;
`TextLayer`, `TokenAlignment`, `TextLayerDiff`, `EdgeDrift` and `TextExtractionStore` for step 5;
`RubricClassifier`, `ScoreDocument`, `ScoreSchema` and `ChartCfAdjudication` for step 6, with
`RubricSignatureGate` in front of all of it; plus the two things the family shares with them —
FS-13's Warning-codes table (`Hrn`) and FS-10 §2's candidate-render argument vector
(`RendlioSheetsCli`).

FS-13 is the contract; this file records the choices it delegates. `H-HARN-diff-pipeline`.

Its test suite is **`tests/Rendlio.Harness`**, not a `.Tests` project of its own — §5 says why.

---

## 1. Why this project exists, and why it is neither of its neighbours

RE-621 landed steps 1–3 inside `tests/Rendlio.Harness`, an xUnit assembly, because
`spec/dependency-policy.json` admitted the pdfium rasteriser into that project and no other. That
left FS-13 §7's `score` verb — specified to run §3 steps **1–6** — unable to reach the code it is
specified to run: `tests/Rendlio.Harness.Cli` is the `harness` binary, and its README rules out
referencing a test suite from a gate binary. Step 6 cannot compose a `score.json` out of a run state
it cannot construct.

Two shapes could have fixed that. This is the one that was taken, and the reason is a sentence in
the FS rather than a preference:

| | |
|---|---|
| **Move the pipeline into `tests/Rendlio.Harness.Cli`** | Rejected. FS-13 §7 says of that binary that it "holds itself to no `Process.Start`, no clock and no Excel", and its csproj and README say it twice more. FS-13 §3 step 1 starts a process by construction — it calls the CLI "the surface under test", and an in-process call would measure a library while the scoreboard claimed to measure the product. Putting the pipeline there makes that rail a carve-out; the saving is one project and no licence work at all, because the containment argument has to be restated either way. |
| **Lift it into a library that verb references** | Taken. The process start stays behind `ICandidateAdapter`, which is FS-13 §6.2's seam and the reason it is an interface rather than a method — §2 below. The sentence about `harness` stays literally true of that assembly's own source. |

`tests/Rendlio.Harness.Cli`'s csproj had already reserved this shape by name: *"when the rig runner
needs the sidecar records or the HRN table, that is the point at which they are lifted into a
`Rendlio.Harness.<Part>` library."* It runs the direction that comment fixed — that project
references this one, never the reverse.

## 2. The seam, and the one rail that crosses it

`ICandidateAdapter` is FS-13 §6.2's contract — `Name`, `Version`, `ConvertAsync(xlsxPath,
pdfOutPath, ct)` — plus `CacheIdentity`, for the reason §4 gives. §6 rule 1 says a competitor
benchmark run changes step 1 and nothing else, so the pipeline is written against this interface and
against nothing about the Rendlio Sheets CLI.

`RendlioSheetsCliAdapter` is the implementation for the engine under test, and it starts a
**process**. That is the whole of what this project does that `harness` may not, it is on the far
side of the interface, and it is the reason §1 chose a library: a verb gets a candidate render by
handing an adapter to `DiffPipeline`, never by starting anything itself. **Do not add
`Process.Start` to `tests/Rendlio.Harness.Cli`** — the adapter is how that is reached.

**Skipping step 1 is the other half, and it is the shape most runs take.** `DiffPipeline.RunAsync`
takes the adapter as nullable; with no adapter it starts at step 2 over two prepared PDFs. That is
how `harness rebaseline` diffs two oracle trees (FS-13 §2.4) and how every pair under
`spec/fixtures/HARNESS/` runs — FS-13 §Fixtures: *"inputs are prepared PDF pairs plus an expected
`score.json` fragment, not workbooks."* A no-op adapter would have had to invent an exit code it
never saw.

**`ICompetitorAdapter` is that same seam, refined — not a second one beside it.** FS-13 §6.2 writes
the competitor contract with the three members `ICandidateAdapter` already declares, so the
competitor interface *derives* from it: the pipeline goes on consuming the base and knows nothing
about competitors, and §6 rule 1's "unchanged" is a fact about the code rather than a claim in
prose. It adds one member, `ReportedVersionAsync`, because §6 rule 3's drift check happens at
start-up and compares two versions — the pin, which for a competitor is what `Version` means, and
what the build says about itself — and §6.2's three members can supply only one of them.
`AdapterResult` is reused verbatim and gains nothing for competitors, **including no timing**: this
project holds no clock, a duration is not a fidelity measurement, and FS-13 §3.1's document has no
field for one. Nothing here implements the interface; `tests/Rendlio.Harness.Cli/README.md` §11 has
why, and it is not a gap.

## 3. The pdfium chain and the PDF reader live here now, and that is a licence fact

`spec/dependency-policy.json` admits `PDFtoImage` and the three `bblanchon.PDFium.*` natives
`projects-only`. The list used to be one project and is now eight: this one, which holds the
`PackageReference`, plus `tests/Rendlio.Harness`, `tests/Rendlio.Harness.Cli`,
`tests/Rendlio.Harness.Cli.Tests`, `tests/Rendlio.Harness.OracleRunner`,
`tests/Rendlio.Harness.OracleRunner.Tests`, `tests/Rendlio.Harness.RealWorkbooks` and
`tests/Rendlio.Render.Png.Tests`, which reach it transitively.

**`PdfPig` is on seven of those eight, and the difference is deliberate (RE-1099).**
`tests/Rendlio.Render.Png.Tests` is an *engine* test project; it references this library because
FS-07's `PNG/pdf-raster-agreement` row compares a PNG against a rasterised PDF page, so it needs
step 2's renderer and step 4's SSIM definitions in one process with both emitters. It has no
business with a PDF *reader* — the engine writes PDFs and never reads them — and FS-12 §15.6 says
normatively that `PdfPig` "appears only inside the `tests/Rendlio.Harness*` family's dependency
graph". So this project's `PdfPig` reference is `PrivateAssets="all"`: the reader stops at the
projects that name it, and the clause stays true without being reworded to a `tests/Rendlio.*` that
would assert nothing. `PrivateAssets="all"` withholds the runtime asset too, which is why
`tests/Rendlio.Harness.Cli` had to start declaring `PdfPig` itself — the project that loads the
reader is the project that names it. (`tests/Rendlio.Harness` names it as well and always has, for
the other half of the same rule: three of its rows `using UglyToad.PdfPig` and bind its types, so
what a private reference withholds from *it* is the compile asset, and dropping its declaration
fails at `CS0246` rather than at run time.) The `harness` binary runs steps 4–5 in its own
process, and measured without the Cli's declaration its `deps.json` carried no `PdfPig` at a build
still clean at 0 warnings, while
`Rendlio.Harness.Cli.Tests/PdfReaderReachabilityTests.The_reader_resolves_at_run_time_in_this_binarys_graph`
failed `FileNotFoundException` on `UglyToad.PdfPig`. The build is what stays silent; that row is
what speaks.

`docs/adr/012-pdfium-rasteriser-licence-chain.md` enumerates pdfium's components one by one and
concludes that every attribution duty in that table is a duty of **redistribution** this repo never
incurs. That conclusion survives the lift, but its argument does not: the ADR used to rest it on
*"no project has a `ProjectReference` to it"*, which is exactly what this project gives up. The
re-read is recorded in the ADR's own "Do we owe anything today" section, and what carries it now is
the closure:

- the eight projects are **exactly** the policy's `projects` list for the pdfium ids, so a ninth
  referrer is a DEP008 failure on its first restore rather than a silent widening;
- **every one of them is `IsPackable=false`**, which is the property that was always doing the work
  — a referrer only matters if it *ships*;
- **none of them is under `src/`**, and every engine edge inside the closure points outward
  (`tests/Rendlio.Harness.Cli` → `src/Rendlio.Ooxml`, FS-13 §1.5 step 2; `tests/Rendlio.Render.Png.Tests`
  → `src/Rendlio.Ir` and `src/Rendlio.Render.Png`, its own subject), so a package cannot travel
  them.

`tests/Rendlio.Cli.Tests/Adr012RasteriserPinTests` computes that closure from the project files and
holds it against both halves, because `tools/licence-gate` cannot see `IsPackable`: a packable
project added to `projects` would satisfy DEP008 and turn the whole duty table live in silence.

**`PdfPig` is here too, and that widened its row past one directory** (ADR-012 amendment 2026-11-21,
RE-624) — but not to the closure enumerated above, not any more.
**PdfPig scope: `tests/Rendlio.Harness*`** — the family `spec/dependency-policy.json`'s `projects`
row for the reader forms. It was the whole pdfium closure when RE-624 widened it, and is a strict
subset of that closure since RE-1099 took the rasteriser to seven for an engine test project.
`Directory.Packages.props` and `.github/workflows/build.yml` state that scope in the same words, and
`Adr012RasteriserPinTests` holds all three to the policy row, so none of them can go stale alone.
It used to be `projects-only` to `tests/Rendlio.Harness` alone, on the argument
that steps 1–3 rasterise and do not read text. Step 4 reads text: FS-13 §3 step 4 takes its
text-region masks from "oracle word bounding boxes" and its table masks "via PdfPig path
enumeration", step 5 extracts both text layers with it, and FS-13 §7 says the `score` verb runs
"Steps 1–6". Since the lift, `harness` reaches step code only through this project — so a reader
anywhere else would leave steps 4–5 **inert in every real run** while looking implemented, which is
the outcome the FS forbids by naming those steps at all. One reader, here: `PdfTextExtraction`, which
step 5 consumes as it stands.

That last sentence is asserted rather than left as prose, and from inside the binary's own graph:
`tests/Rendlio.Harness.Cli.Tests/PdfReaderReachabilityTests` holds the reader's assembly to be this
one and drives an extraction through it. Both halves are needed, because neither failure is visible
to anything else here — a reader moved back into `tests/Rendlio.Harness` compiles (that assembly
declares `PdfPig` itself) and every suite exercising step 4 runs inside it, while asset flow is not a
reference at all, so nothing that reads the reference graph can see whether the reader reaches the
`harness` binary's output. The reference below is `PrivateAssets="all"`, which withholds the runtime
asset as well as the compile-time one, so what puts the reader beside `harness.dll` is
`tests/Rendlio.Harness.Cli`'s own `PackageReference`. Delete that as redundant and the build stays
clean at 0 warnings while the extraction half reds
`FileNotFoundException : Could not load file or assembly 'UglyToad.PdfPig'` — measured, twice and
independently, under RE-1099.

Three things make that a scope edit rather than a decision: `PdfPig` 0.1.15 is **Apache-2.0**, which
FS-00 §5 admits and ADR-007 already attested; it is **pure managed with no native assets**, so it
adds no component to ADR-012's per-component table and no platform to reason about; and its
containment is the three bullets above, which are about the *graph* and never mention pdfium.
`tests/Rendlio.Harness` keeps its own `PackageReference` as well — three of its rows open the
committed pairs with the reader directly, and a package a project compiles against belongs in that
project's reference list — but that is a second name on one list, not a seventh directory.
`Adr012RasteriserPinTests` measures each package against the closure of the projects that **declare**
it: the six pdfium ids against one walk, because only `PDFtoImage` is named and the other five arrive
under it, and the reader against its own. One walk for both was right while the two scopes were one
set (RE-624, "a copy can drift from the original"); RE-1099 made them differ, and a row asserting
them equal would now be asserting something false.

## 4. Three things this project may not do

**No `ProjectReference` out of it, and the reason is now transitive.** `RendlioSheetsCli.Binary()`
locates the built `rendlio` binary by walking its own output path, the way
`tests/Rendlio.Cli.Tests/CliBinary` does. A build-order edge to `src/Rendlio.Cli` would guarantee
the binary is there — and `tests/Rendlio.Harness` references *this* project, so it would also make
that assembly a referrer of the engine, which is the one thing its csproj rules out: a byte factory
whose fixtures followed the code under test could not falsify it. The rule did not weaken in the
lift; it acquired a second project to hold. The binary's absence is a named failure pointing at
`dotnet build rendlio.sln`, not a skip nobody reads.

**No clock, no network, no randomness.** The `RENDLIO001`–`005` analyzers do not see this project
(it is not under `src/`), and it behaves as if they did apart from the stated `Process.Start`. A
raster cache key that read the clock would be no key at all.

**No corpus file is scored.** No fidelity result may be produced or circulated while RUBRIC §12 is
unsigned (M1-WORK-PLAN §1.2). Since step 6 that is **structural** rather than a rule to remember:
`ScoreDocument.Compose` takes a `ScoringAuthority`, the only way to obtain one is
`RubricSignatureGate.Check`, and the gate refuses any input outside `spec/fixtures/HARNESS/` while
`spec/harness-config.yaml` records no `rubric.signedDate` — so there is no value a corpus
`score.json` could be composed with. §12 was signed on 2026-11-27 (RE-1144) and the mechanism is
untouched; what this project sees is unchanged, because its inputs are fixtures. §15 has the rest. The only inputs this
pipeline sees today are `spec/fixtures/HARNESS/` pairs and committed unit-fixture workbooks. A unit
fixture is not a corpus file — FS-13 §1.1 keeps the tiers distinct — and a band A over a document
paired with itself is a statement about the pipeline, not about the engine.

## 5. Why the suite is `tests/Rendlio.Harness` and not `…Pipeline.Tests`

Every other non-test project in this tree is an `X` + `X.Tests` pair, and this one is the exception
on purpose. The pipeline's rows are driven by the FS-13 §Fixtures HARNESS pairs and by committed
unit-fixture workbooks, which `HarnessPairs`, `MinimalPdf` and `CorpusWorkbookFactory` write — and
those live in `tests/Rendlio.Harness`, which references this project. A `.Tests` project of its own
would have had to link those files or reference that assembly, which is a second copy or a second
graph for no gain, and it would add a `spec/test-assemblies.json` floor whose rows already exist.

So the suites are: `DiffPipelineTests`, `PdfRasterTests`, `RasterPairingTests`, `RasterCacheTests`,
`RendlioSheetsCliTests` and `PipelineContractTests` for steps 1–3, `SsimTests`, `Ciede2000Tests`,
`RegionAnalysisTests`, `RegionAnalysisContractTests` and `RegionSeamTests` for step 4 — all in
`tests/Rendlio.Harness` — and `HrnTableTests` in `tests/Rendlio.Harness.Cli.Tests` for the shared
table. The step-4 rows are there for the same reason as the rest: they are driven by the HARNESS
pairs and by PDFs `MinimalPdf` writes, and `tests/Rendlio.Harness/README.md` §6 carries the
hand-worked SSIM derivations they assert, because re-deriving a literal is a reader's business with
the suite rather than with the library.

## 6. The shared readers this lift made single

Both existed twice before, held equal by tests that read the other copy, because neither project
could reference the other:

| | |
|---|---|
| **FS-10 §2's argument vector** | `RendlioSheetsCli.Arguments` is the one vector. `tests/Rendlio.Harness.Cli/CandidateRender.cs` used to carry a second copy for `score`, and `RendlioSheetsCliTests` held them equal by parsing its source; both retired here. What is left over there is `ActiveFontProfile.RenderOptions` — the mapping from a *verified* profile to the pins, which was never the duplicated part. `RendlioSheetsCliTests` still checks the vector against FS-10 §2's own option table, from both sides. |
| **FS-13's Warning-codes table** | `Hrn` is the one table, all **sixteen** rows — twelve, plus `HRN013` for a step-4 region source that cannot produce its set and step 5's `HRN014`/`HRN015`/`HRN016`. `PipelineHrn` carried the rows the pipeline could emit and is gone; `HrnTableTests` holds the survivor whole against FS-13's own text. The rows in `PipelineContractTests` that verified the pipeline's copy against the FS retired with the copy — what stayed is the pipeline's own claim on which rows it emits, which since steps 4 and 5 is five of the sixteen, and is about pages and documents the apparatus could not measure rather than about the table. |

`HarnessRepoPaths` is the third: the repo-root walk is here, because `RendlioSheetsCli` needs the
same root to locate the built CLI, and `tests/Rendlio.Harness/HarnessFixturePaths.cs` is the fixture
half that reads it from here. One walk in the family.

`CompatReportFacts` (§16) is the fourth, and the only one that was never two *projects*: the
compat-report parse lived inline in `RendlioSheetsCliAdapter` for step 5e's substitutions, and
RUBRIC §8 needed the same document's `features[]`. One reader answers both.

## 7. Step 2, and the one pixel FS-13 does not account for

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
  but step 4 maps probe regions from points into pixels, where the shortfall accumulates to 0.48 pt
  over 792 pt, just inside RUBRIC §3.3 N2's 0.5 pt noise floor. FS-13 states the factor without
  stating the extent, so which of the two mappings a mask uses was step 4's decision to take: it
  takes the **factor** and records the clip where a rectangle then runs off the raster (§10).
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

## 8. The raster cache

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

## 9. What steps 1–3 and step 5 produce

`DiffPipelineState` — the run state. Not `score.json`: FS-13 §3 step 6 emits that document and is a
sibling change, so what this front owes is a value carrying everything §3.1's record will need from
the steps that ran. The fields §3.1 has and this has not (`Oracle`, `FontProfile`, `RubricVersion`,
`WorstFindings`) belong to the run's configuration. `SsimPerPage` was on that list until step 4
landed and now arrives through `Regions` (§11); `TextDiffs` was on it until step 5 landed and now
arrives through `TextLayer` (§13).

`Findings` carries steps 1–3's and step 5's classifications together, because `Verdict` is
`RubricVerdict.From(Findings)` and RUBRIC §6's band has to be over all of them. Step 4 is the one
step that adds nothing to it: it measures, and its output is `Regions`.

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

**A rasterisation REFUSAL is a fourth outcome and not a fourth stop** (FS-13 `OPEN-36`,
`HRN023`). Step 2 reads both documents' media boxes before it rasterises anything and declines a
document any of whose pages is past `RasterConstants.MaxPagePixels` — `Array.MaxLength / 4`, the
largest plane `PdfRaster.Read` can address. The three rows above are stops: a step recorded a
finding, the finding decides the band, and step 6 emits a `score.json` saying so. This one records
**no finding, no band and no `score.json`** — `DiffPipelineState.NotMeasured` carries the reason
instead, and the caller composing step 6 branches on it first, because a finding-free state reads
band A under RUBRIC §6 and a band A for a file nobody measured is the one outcome the shape exists
to prevent. So the sentence above about `stepsSkipped` is untouched: it is a `score.json` field, and
a refused document has no `score.json` for it to appear in.

Why not `HRN004` and band D. HRN004's "When" is pdfium *returning an error*, and the band beside it
is a verdict about a render. A page this front cannot hold is a ceiling of the apparatus — scoring
it as band D would publish that ceiling as a fidelity result, and on the oracle side as one against
Excel. §3.1's finding set is closed and holds no member for it, which is `HRN015`'s reason under
`OPEN-22` and `OPEN-24`'s under a page too small to measure; this is the third of that family. What
the ceiling is **not** is a promise the machine can honour: it is arithmetic, so the same corpus file
is refused on every box, and a page well under it can still be more memory than the box has. That
case belongs to the scoring loop, which records the document, scores every id after it, and takes
FS-13 §4.2's exit 2 — a corpus front cannot have one file cost every file after it.

## 10. Step 4 — per-page SSIM, region masks, colour error

`RegionAnalysis.Run(state, sources, ct)` is FS-13 §3 step 4. It is a **separate call** rather than
part of `DiffPipeline.RunAsync` because it needs the region sources, and which sources a run has is
a property of the run rather than of the two documents. It returns the same run state with `Regions`
filled and any `HRN013` merged into `Diagnostics`; a run that skipped step 4 comes back untouched,
because `stepsSkipped` already records the skip and a second refusal beside it would say one thing
twice.

**Measurements, not findings.** Step 4 produces numbers and step 6 classifies them. The one place
the two nearly touch is `PageSsim.BelowFloor`, which is the raw comparison against RUBRIC §4's
0.9700 and carries *none* of RUBRIC §11 rule 2's suppression — a page already carrying a CRITICAL
adds no M6, but that is a fact about the page's other findings, and a measurement that arrived
pre-suppressed could not be reproduced from the rasters, which RUBRIC §1.3 requires of everything a
verdict cites. The four pixel counts on `RegionMeasurement` exist for the same reason: RUBRIC §3.3
N1 is *stated* as "pixel diffs eliminated by 1-px erosion", so `DifferingPixels > 0` with
`ErodedDifferingPixels == 0` is N1's condition, and step 6 can read it off the record instead of
going back to the images.

### The region seam

Step 4 consumes an abstract per-page region set — `RectPt` rectangles in **points**, top-left origin
— and knows nothing about where they came from. Nothing on this side of the seam is
format-specific, which is what lets the workbook probe source land later without step 4 moving.
FS-13 §3 step 4 names three sources and all three are `IRegionSource`:

| source | `Name` | what it reads |
|---|---|---|
| `OracleRegionMasks` | `oracle-masks` | the **oracle** PDF: word boxes inflated by 1.5 pt, and stroked segments over 36 pt |
| `FixtureRegionFile` | `fixture-regions` | a committed `regions.json` — `spec/fixtures/HARNESS/README.md` §4 |
| `WorkbookProbeSource` | `workbook-probes` | the **workbook**: chart frames from each `xl/drawings/drawing*.xml`, CF ranges from each `conditionalFormatting/@sqref`, mapped through grid metrics and pagination — §10.1 |
| `RegionSources.WorkbookProbes()` | `workbook-probes` | nothing, for a run that has no workbook: a HARNESS pair's inputs are prepared PDFs (FS-13 §Fixtures), so the third source is recorded absent rather than left out of the list |

**An absent source is recorded, never silently empty.** A region list that is empty because the page
had nothing and one that is empty because nobody could read it produce identical metrics and mean
opposite things. So a source that cannot run contributes an explicitly empty set, a
`RegionSourceRecord` carrying its reason, and an `HRN013` — the row RE-624 added to FS-13's
Warning-codes table, at severity **warn**. The severity is the load-bearing half: every HARNESS pair
emits one, because a prepared PDF pair has no workbook behind it (FS-13 §Fixtures), and an
error-severity row would fail every fixture in the tree under FS-13 §4.2.

**The mask is the union; the region is the rectangle.** FS-13 §3 step 4 asks for a "union of oracle
word bounding boxes inflated by 1.5 pt" and then for a measurement over "each text region", so the
two are different objects. The mask eroded is the union of that page's regions **of that kind**, and
each region's numbers are taken over what survives inside its own rectangle. It is not cosmetic:
two words whose inflated boxes touch share an interior boundary, and eroding them one at a time
would throw away a band of pixels down the middle of a run of text that no anti-aliasing ever
touched. Per *kind* rather than across all four, because a CF fill under a word is two regions of
two kinds, and merging their masks would make each one's erosion depend on the other being there.

**Region SSIM is over the rectangle; colour error is over the eroded mask.** That split is the FS's
own sentence, and it is why both come back with their populations beside them — `SsimWindows` and
`ErodedPixels`. Either can legitimately be **zero**, and then the metric is `null` rather than 0.0:
a region under 11 px in an axis admits no window, and one under 3 px loses everything to the
erosion. A table mask over a hairline rule is both. `0.0` would read as a total structural mismatch
and `1.0` as a perfect match, and neither was measured.

**Points to pixels: the FS's factor, and the clip is recorded.** §7 above leaves this open for step
4. `RectPt.ToPixels` uses FS-13 §3 step 2's stated `150/72`, not the raster's own scale: the factor
is specification and the one-pixel shortfall is one wrapper's arithmetic, which a pdfium bump could
move again. A rectangle that then runs past the raster is clipped at the point of use and
`RegionMeasurement.Clipped` says so, rather than the difference being absorbed into a second,
unstated resolution.

**What FS-13 does not state about table masks is FS-13 OPEN-21**, and this front implements that
row's fallbacks: a segment is horizontal (vertical) when its endpoints differ perpendicular by less
than **one raster pixel** — 72/150 = 0.48 pt, the finest distinction the rasters carry — and the mask
is the segment's own bounding box grown by half the stroke's line width on each side, the area the
stroke inks and nothing more. No inflation: the FS gives text regions 1.5 pt and gives table masks
none, and stretching one over the other would widen every rule by three pixels a side and pull the
cells' contents into a measurement about their border. A line width of 0 is ISO 32000-1 §8.4.3.2's
thinnest line and takes one raster pixel, so a hairline gets a mask rather than nothing.

### 10.1 The workbook probe source — two halves, and the arithmetic between them

FS-13 §3 step 4's third source is one composition of two seams, because the two have different
dependencies — and, until RE-1086, different availability. Splitting them is still what lets an
`HRN013` name the half that could not answer:

| half | interface | implementation | where it lives, and why |
|---|---|---|---|
| the workbook | `IWorkbookProbeReader` | `WorkbookProbeReader` | `tests/Rendlio.Harness.Cli` — the `Rendlio.Ooxml` edge FS-13 §1.5 step 2 and §3 step 4 both call for is already there, and this project declares no `ProjectReference` (§4) |
| grid metrics + pagination | `ISheetProbeGeometry` | `LayoutProbeGeometry` | the same project, over FS-03 §13.1's `LayoutProbe.Pages`, whose model and style table come from FS-01 §3.1's report-free intake. A `score` run wires `LayoutProbeGeometry.Hosted(workbookPath, render)`, which reads the workbook on the first sheet it is asked about — §10.1 |

**The reader.** Every part is opened with `GuardedPackage` under `ResourceLimits.Defaults` and driven
through `GuardedXml.CreateReader`, and the relationship graph is walked with `OpcRelationships` +
`RelationshipRegistry` — so which part is a worksheet and which a drawing is the engine's answer, not
a filename pattern. `xdr:col`/`xdr:row` count from zero and become 1-based, and EMU becomes points at
that boundary: `pt = emu / 12700` (FS-00 §6; 914 400 EMU and 72 pt are both an inch, so the *divisor*
is an exact integer — a whole multiple of it leaves no residue, and an offset that is not a multiple
lands on the nearest `double`, which is below every tolerance step 4 compares under). An anchor is a **chart** frame
when its `a:graphicData/@uri` is the DrawingML chart namespace — step 4 asks for "chart frames" and
names *both* anchor elements as their source, so the element is not the discriminator and an anchored
picture is not a probe box. **Neither is a `chartEx` frame**, decided in FS-13 §3 (RE-1338) and not
here: Excel's carry `…/office/drawing/2014/chartex` on that attribute and sit inside an `mc:Choice`
FS-01 §2.3 rejects, so the walk is handed the `mc:Fallback`'s shape and the engine's own
`DrawingReader` calls the frame `Other` as well — RE-1321 is the change that would move all three
together. A token of a `@sqref` that names no cells makes the whole source
unavailable with the token in the message: the engine answers that with W1016 and drops the range,
and a probe with no W-code to raise must not let a range nobody could place pass for a range that is
not there. Both accumulations in that grammar are bounded **inside** their loop, the shape
`A1Reference` takes and for the reason it states — bounded afterwards, a row number wider than an
`int` wraps modulo 2^32 and lands back inside the grid (`A4294967396` is row 100), and a probe box
at a row the file never named is worse than no box because it is measured and reported like a real
one.

**`mc:AlternateContent` is resolved by the engine's own filter, and only a wrapper it resolves to
*nothing* is refused — FS-13 `OPEN-26`.** FS-01 §2.3 requires the wrapper be resolved before a
consumer reads it, and the engine's resolver is a reader *decorator* precisely because "a helper is
something a reader can forget to call". The probe used to be unable to wrap it — the resolver took a
`ReportBuilder` and §4's rule forbids this project's consumer from binding one — so it refused every
part that carried one. **RE-1076 landed the report-free overload** (`AlternateContent.CreateReader(XmlReader, Action)`,
FS-01 §2.3), and RE-1093 consumes it: each of the three SpreadsheetML parts the reader opens is
wrapped once, where it is opened, so all **four** walks read through the filter — including `Anchor`,
which consumes a subtree with a read loop of its own and which therefore had to hold a rule of its
own under the old arrangement and holds none now. The `.rels` parts stay unwrapped, which is
`PartReader`'s own answer (`applyMarkupCompatibility: false` for the OPC parts, "where Markup
Compatibility has no meaning") rather than an omission.

What that buys is the engine's answer in both directions: a chart in a branch §2.3 **takes** is one
frame, a chart in a rejected `mc:Choice` beside a `mc:Fallback` holding an `xdr:sp` is **no** frame,
and a rejected Choice's `@sqref` is no box — where an unfiltered read gives two, one and one. What
is left is the §2.3 **drop**: a wrapper with neither an understood Choice nor a Fallback, FS-01's
W1029 case, whose content the filter reads past. The probe cannot tell what that content was and a
region set short by a chart frame reads exactly like a workbook that has none, so the drop is
*counted* — the callback is required, never an empty delegate — and a non-zero count makes the
source unavailable with the part and the count in the `HRN013`. One test row per walk for the
resolved case and one per walk for the drop, for exactly the reason the decorator exists.

**Measured 2026-11-22, re-counted 2026-12-30 (RE-1149 added three fixtures, RE-1148 one, RE-1151
four, RE-1152 four, RE-1147 one, RE-1150 two, RE-1158 eight desktop-Excel saves, RE-1180 two — one
directory, `CF/expression-refused`, holding two generator-authored workbooks — RE-1157 four
generator-authored drawing-flagging packages, RE-1179 three more generator-authored ones under
`CF/`, RE-1153 two more, RE-1163 one, RE-1228 five, RE-1163 six desktop-Excel saves under
`CHT/`, RE-1233 two generator-authored image fixtures under `IMG/` and `SEC/`, RE-1240 one more
desktop-Excel save under `CHT/chartex`, RE-1368 one more committed copy of an existing save under
`LAY/hash-hinting-budget`, RE-1246 seven more desktop-Excel saves under `CHT/`, RE-1185
**seven** more under `REC/format-eval-certify-*` — the second, third, fourth, fifth and sixth
landings to move all three cardinals, the fourth of those without a new Excel reading behind it
and the last two second in size only to the first, RE-1158's eight — RE-1244 four
generator-authored render fixtures under `CHT/`, which move the first two only, and RE-1298 and
RE-1857 one more desktop-Excel save each under `IMG/picture-crop` and `IMG/grouped-pictures`, the
seventh and eighth landings to move all three, from a second and a third Excel build), and it is why
`OPEN-26` is narrowed rather than closed.** The cardinals below are gated rather than recorded —
`WorkbookProbeReaderTests` walks the whole of `spec/fixtures/` and asserts each one, so a new Excel
save or an unexpected wrapped drawing part reddens instead of leaving this paragraph quietly false.
Of 269 workbooks under `spec/fixtures/`, 261 open as packages and **forty-two** are desktop-Excel
saves — the third cardinal has moved seven times since the measurement, when RE-1158's eight and
RE-1153's two landed, again when RE-1163's six did, again when RE-1240's one did and again when
RE-1246's seven did and again when RE-1185's seven formatting-profile certification fixtures
did, and again when RE-1298's one and RE-1857's one did, from Excel 16.0.20430 and 16.0.20625 where
the forty before them are all 16.0.20326, and not one of
those thirty-three is the counter-example the row is waiting for; one of the forty-two is not a
move of that kind at all but a second *copy* of one of RE-1163's six (RE-1368 committed
`CHT/date-axis`'s bytes again as `LAY/hash-hinting-budget`, for the `@bestFit` column width FS-03
§8.1 needs and re-packing would destroy), so it is one more package carrying an Excel save's markup
and no more Excel readings than before; RE-1233's two image fixtures, RE-1244's four `CHT/`
render fixtures, RE-1248's `IMG/anchored-pictures`, RE-1163's two line render fixtures, RE-1342's
`LAY/show-zeros`, RE-1922's `LAY/default-paper`, RE-1921's `PARSE/tables`, RE-1254's `IMG/svg-icons` and
`IMG/svg-fallback` and RE-1920's `SEC/damaged-part` moved the first two and not the third: fourteen are
generator-authored, and `PARSE/tables` was made in Excel and written again without its traces; all forty-two
carry an `mc:AlternateContent` in `xl/workbook.xml` — the `x15ac:absPath` wrapper, one
`mc:Choice Requires="x15"` and no `mc:Fallback` — and `x15` is not in `OoxmlNamespaces.Understood`.
So every workbook desktop Excel saves lands on the drop branch, at the first walk. **Two of the
forty-six** packages in the tree that hold a drawing part carry the wrapper, and only one of them
leaves what the count is evidence for where it was: `LAY/shapes-basic` carries it because RE-1228
wrote it in on purpose — FS-03 §14's form-control recognition row records Excel writing a control's
shape inside an `mc:AlternateContent`, so FS-19's fixture carries one for the resolver to be
asserted against — and it is generator-authored, so it says nothing about a *producer's* save. The
eighth
package arrived with `LAY/drawing-extent` (RE-1147), the ninth through twelfth with RE-1157's four
drawing-flagging packages, the thirteenth with RE-1163's `LAY/drawing-frame-pages` and the
fourteenth through eighteenth with RE-1228's five, every one of them generator-authored rather than
saved by a producer, so they moved the count without touching what the count is evidence for. The
nineteenth through twenty-fourth are RE-1163's six chart probes, and those *are* producer saves —
the first drawing parts here Excel itself wrote. None carries the wrapper, so the count now says
something it could not say while every drawing part was a generator's. The twenty-fifth and
twenty-sixth are RE-1233's `IMG/dangling-blip` and `SEC/image-100mp`, generator-authored again and
carrying one unwrapped drawing part each. The twenty-seventh is
RE-1240's `CHT/chartex`, a producer's save too, and it **does** carry one: Excel wraps a chartEx
graphic frame in an `mc:Choice Requires="cx1"` with an `mc:Fallback` holding a placeholder
`xdr:sp`, one per chart (the unpublished oracle-probe record FS-05-open-1-13 §13). That wrapper has a
Fallback, so §2.3 **resolves** it rather than dropping it, and the drop census this paragraph rests
on is unmoved. The twenty-eighth is RE-1368's `LAY/hash-hinting-budget`, the last of RE-1163's six
probes committed a second time; it is the same bytes and therefore the same answer, which is why it
moves the cardinal and nothing the cardinal argues. What has moved is the claim that no real
producer wraps a drawing — sixteen of the seventeen *packages* here whose drawing parts a producer
wrote carry none, and the one carries it with a Fallback. The twenty-ninth through thirty-fifth are
RE-1246's seven M6 family probes (the unpublished oracle-probe record FS-05-m6-families), producer
saves every one, and not one of their forty-four drawing parts is wrapped — so what separates the
single wrapped package is measured rather than assumed: it is the only one of the seventeen holding a
*chartEx* frame, and Excel leaves an ordinary chart frame bare. The thirty-sixth through
thirty-ninth are RE-1244's four `CHT/` render fixtures — `column-clustered-basic`,
`bar-clustered-negative`, `axis-autoscale-matrix` and `no-cache-detect` — generator-authored too,
and none carrying the wrapper either. The fortieth is RE-1248's `IMG/anchored-pictures`,
generator-authored as well, with two unwrapped drawing parts; the forty-first and forty-second are
RE-1163's two line render fixtures, `CHT/line-markers-gaps` and `CHT/series-color-cycle`,
generator-authored too and carrying four unwrapped drawing parts between them; and the forty-third
and forty-fourth are RE-1254's `IMG/svg-icons` and `IMG/svg-fallback`, generator-authored with one
unwrapped drawing part each. The forty-fifth and forty-sixth are RE-1298's `IMG/picture-crop` and
RE-1857's `IMG/grouped-pictures`, producer's saves from a second and a third Excel build, whose one
drawing part each is unwrapped. The cardinal counts packages
holding a drawing part rather than drawing parts, and since RE-1163 the two differ:
`LAY/drawing-frame-pages` holds two, each chart probe holds between three and eighteen,
`CHT/axis-autoscale-matrix` holds eight, `CHT/no-cache-detect` two and `IMG/anchored-pictures`
two, and every part of each is read for the wrapper.
The question `OPEN-26` now holds is whether a §2.3 drop — content the *engine* does not read
either — is a short measurement or an agreement with the engine; answering it needs a `@Requires` or
an `mc:Ignorable` the `Action` callback does not carry, which is an `Rendlio.Ooxml` change.

**The mapping — this front's own arithmetic.** `WorkbookProbeMapping`, over the metrics it is given:

1. `Offsets(extents)` is the prefix sum, `n + 1` long, so the trailing edge of the last line is
   addressable. Computed **once per sheet**, which is what makes the comparisons in step 4 below
   exact: two references to the offset of column *c* are the same `double` bit for bit, so a range
   whose right edge is a page boundary needs no invented tolerance.
2. A cell box `(r1,c1)-(r2,c2)` spans `colX(c1) … colX(c2+1)` and `rowY(r1) … rowY(r2+1)`.
   A two-cell anchor spans corner to corner, each corner being its cell's leading edge plus its
   offset; a one-cell anchor spans its `from` corner plus its `xdr:ext`.
3. `TryPageWindows` turns each page's own slice `(R1,C1)-(R2,C2)` into a sheet-space window by the
   same cell-box arithmetic, **once per sheet**. A window is a property of the pagination, not of
   any range on it, so asking per range would ask one question per rectangle and could answer it
   two ways on one sheet. A page whose slice runs past the metrics has no honest rectangle and no
   remedy short of refusal: it makes the whole source unavailable, naming the sheet and the page.
   Returning the pages it could place instead would report a *measured* empty set for the page it
   could not — the one confusion the region seam exists to prevent. `Regions` therefore takes
   windows that are known to exist and has no unplaceable-page arm to get wrong.
4. The range is clipped to that window — FS-03 §6.6 clips a column at the page edge, so the slice is
   what the page shows.
5. Each surviving rectangle is `origin + (sheetCoordinate − sliceOrigin) × scale`. The origin is
   already a page coordinate (FS-03 §6.5) so it is never scaled; the delta always is (§5.3).

A range that survives on two pages therefore yields **one rectangle per page**, never one spanning
both — step 4 measures a region against one page's raster, and a rectangle covering both would
measure pixels that are not there.

**A CF range past the metrics is clipped; a chart frame past them is refused on any sheet that
printed — FS-13 `OPEN-27`.**
FS-01 §4.6 expands `A:A` to 1 048 576 rows and no grid a sheet is paginated over holds that many
lines, so a whole-column `@sqref` never fits — and it is the ordinary shape, not an exotic one:
`ConditionalFormattingReader` records that Excel's own output spells a whole column `A1:A1048576`,
and FS-04's **W2509** exists for it. The engine does not refuse such a range, it *intersects* it —
FS-04 §4 intersects a rule's ranges with FS-01 §3's used range, and W2509 says what that amounts to,
"whole-column CF range evaluated over rendered cells only". `TryClipCfBox` borrows that **shape** of
answer and not the extent, and `OPEN-27` states the difference rather than eliding it: what this seam
is handed is the grid the sheet was *paginated* over, which FS-03 §4 builds per print area (§4.1's is
"not trimmed", §4.2's is trimmed on all four sides), while FS-04 §4 names §4.2's trimmed print range
as exactly what the engine's own clip is not. Two consequences, both stated in the row. The clip
changes no rectangle that is **emitted** — every page slice lies inside these metrics, so the area
cut away is area no page shows, and clipping rather than refusing decides only whether one range
voids the sheet's whole set. And where the extent is *wider* than the cells the engine paints CF on
— a §4.1 area reaching past them — the box is wider too and §3.1 attributes findings there to CF;
that residual is `OPEN-27`'s, because the seam gets one extent and the pages are indexed into it, so
demanding the used range instead would leave such a print area unplaceable and refuse the sheet. A
range *beginning* past the extent contributes no region and no diagnostic: it meets no page. A chart
frame is refused instead, and the asymmetry is deliberate — narrowly so since RE-1147. The engine
does read drawing anchors now (`Rendlio.Ooxml.DrawingReader` into `Sheet.Drawings`, resolved by
FS-03 §14's `AnchorGeometry`), and since RE-1162 phase 4a §12's layer 7 draws FS-19's autoshapes,
connectors and groups — and a chart too, since RE-1244 composes FS-05's painter on every conversion.
**The premise this refusal used to rest on is therefore gone, and the refusal stands without it**: a
frame outside the metrics is on no page at all, so clipping it to them would not trim a rectangle but
move one, onto the edge of the grid where nothing is drawn — a guess whatever the frame's family
renders, where the CF clip above only removes area no page shows.
**With one exception, and it is the same argument the CF sentence above makes:** on a sheet that
printed **no page at all** the frame is no region and no diagnostic either. Such a sheet's grid is
empty, so every anchor on it is past the metrics; there is no page for the frame to be missing from;
and refusing would discard every region on every *other* sheet, this source being never partially
available. Nothing is clipped and no rectangle is guessed at — the frame simply appears nowhere in
the document. RE-1147 changed which shape that is: clause (e) is implemented, so a worksheet whose
only content is an embedded chart now *does* have a significant cell and *does* paginate, and a
sheet with no pages is one §4.3 gave none — FS-10's `--sheets` excluded it, or it is hidden, or
nothing on it is significant. The clip is not recorded per region — the HRN table is closed,
W2509 is the engine's code, and a
`clipped` flag on `ProbeRegion` would widen a seam three sources share for one producer's benefit;
`OPEN-27` is where that trade is written down.

**Worked example — the numbers the tests assert.** Grid: eight columns of 48 pt, twelve rows of
15 pt. Pagination: two pages split between rows 6 and 7, both anchored with their body corner at
(72, 90) pt at 100 %.

| | column offsets | row offsets |
|---|---|---|
| | `A`→0, `B`→48, `C`→96, `D`→144, `E`→192, `F`→240, `G`→288, `H`→336, past `H`→384 | `1`→0, `2`→15, `3`→30, `4`→45, `5`→60, `6`→75, `7`→90, `8`→105, `9`→120, `10`→135, `11`→150, `12`→165, past `12`→180 |

Page 1 shows sheet `x ∈ [0, 384)`, `y ∈ [0, 90)`; page 2 shows the same `x` and `y ∈ [90, 180)`.

| range or anchor | sheet-space rect | page 1 | page 2 |
|---|---|---|---|
| `A1:A8` | (0, 0) 48 × **120** | (72, 90) 48 × 90 | (72, 90) 48 × **30** |
| `C1:C4` | (96, 0) 48 × 60 | (168, 90) 48 × 60 | — |
| `A1:A6` | (0, 0) 48 × 90 | (72, 90) 48 × 90 | — (it *touches* page 2's first row and encloses none of it) |
| `A:A`, i.e. `A1:A1048576` | clipped to `A1:A12`, so (0, 0) 48 × 180 | (72, 90) 48 × 90 | (72, 90) 48 × 90 |
| `A1:A4` | (0, 0) 48 × 60 | (72, 90) 48 × 60 | — |
| a two-cell anchor `D2`→`G6` | (144, 15) 144 × 60 | (216, 105) 144 × 60 | — |

The anchor row is the same arithmetic from two corners rather than from a box: `xdr:from` (column 4,
row 2) is `colX(4) = 144`, `rowY(2) = 15` and `xdr:to` (column 7, row 6) is `colX(7) = 288`,
`rowY(6) = 75`, both offsets zero. An anchor's far corner is a *leading* edge, so it stops at
`rowY(6) = 75` where a cell box ending at row 6 reaches `rowY(7) = 90`. That difference, the sub-cell
offsets and a one-cell anchor's extent are why a frame and a box do not share one `SheetRect`.

A box's bottom edge is the **trailing** edge of its last row, so `A1:A8` reaches `rowY(9) = 120` and
not `rowY(8) = 105`: rows 1..8 are eight rows of 15 pt. The two numbers of the wrong reading are
self-consistent (90 + 15 = 105), which is exactly what makes it easy to read past — and
`WorkbookProbeTests` asserts 90 and 30.

`spec/fixtures/CF/dup-unique/input.xlsx` states `sqref="A1:A8 C1:C4"` and then `sqref="A1:A8"`, so
over this pagination it is five regions: 2 + 1 + 2. The repeat is FS-13 **`OPEN-25`**'s implemented
reading — each `conditionalFormatting` element states its own ranges, and collapsing them here would
be a rule about CF the FS does not state.

**The layout half — published by RE-1073, implemented by RE-1077, hosted by RE-1086.** RE-637
measured `src/Rendlio.Layout` on 2026-11-21 and found nothing to call: `SheetGridBuilder`
(FS-03 §2/§3), `SheetPaginator` (§6.3) and `PageGeometry` (§6.5) were all `internal`, as were
`SheetPages`, `AreaPages` and `PagePlacement`, and the published entry point returned a
`DocumentIr` whose `IrPage` is a width, a height and a display list. **That is no longer the state
of the tree.** FS-03 §13.1 publishes `LayoutProbe.Pages(model, options, styles, fontOptions, limits,
cfReferenceDate)` — static, returning one `ProbePage` per printed page, and obliging its caller to
name no `Rendlio.Report` type — and `tests/Rendlio.Harness.Cli/LayoutProbeGeometry` is the
`ISheetProbeGeometry` over it.

Composing the call took one more change, and it was FS-01's. Two of the six arguments are that
module's reader outputs — the model (whose sheets need `WorksheetReader`, without which
`Sheet.Print` is null and a probe measures nothing) and the style table — and every reader that
produces them takes a `ReportBuilder`, which `tests/Rendlio.Harness.Cli` may not bind
(`HrnTableTests.The_tool_cannot_reach_a_compat_report`, measured red on 2026-11-22 with one such
binding). FS-01 **§3.1** now publishes a report-free form of that intake: the same sequence over the
same readers, with the accumulator composed behind its own signature and discarded. So `ScoreRun`
wires `LayoutProbeGeometry.Hosted(workbookPath, render)` — the pins from the same
`CandidateRenderOptions` the argument vector is built from, so the probe and the render cannot be
given different fonts, a different culture or a different reference date — and a workbook-backed
run contributes real per-page rectangles instead of an `HRN013`.

The recorded-empty rule has not gone anywhere; it applies to what the geometry can still refuse. A
package FS-01 §3.1's read will not open, a workbook that trips an FS-12 §5 cap in either stage, and
a sidecar `locale` outside FS-02 §15.4's set each make the source unavailable with an `HRN013` whose
reason names the stage that refused and how many frames and ranges the workbook half had already
read. That count is the point: an empty region list over a workbook holding eight charts and one
over a workbook holding none are otherwise the same run. **No new HRN code is owed** — `HRN013`'s
When column is already "a §3 step 4 region source cannot produce its set".

A workbook that holds **neither** a chart frame nor a CF range gets no `HRN013` at all, and pays
nothing for the geometry either: `Collect` asks the geometry half once per sheet the probe set
names, so it is never asked, and `Hosted` defers FS-01 §3.1's read until it is.

**The two grid shapes, and what goes in the gap.** `SheetProbeGrid` is one grid per *sheet*, dense
from column 1 and row 1; `Rendlio.Layout.SheetGrid` is one per *print area* and need not begin at
either — it begins where that area does, or at a §6.1 print-title band ahead of it. `ColMetric.Index`
exists, in its own words, "because a `SheetGrid` may describe a print area rather than the whole
sheet", and a sheet whose `_xlnm.Print_Area` lists two rectangles (FS-03 §4.1) has two of them, with
the columns between them measured by neither.

This README used to say an adapter owed `SheetGeometryOutcome.Unavailable` at such an index, because
"invented widths for the lines before an area move every rectangle on that area's pages". **That was
wrong, and FS-03 §13.1 property 2 says why:** every offset the mapping reads is subtracted from
another offset on the same page, the range is clipped to that page's slice first, and a slice lies
wholly inside one area — so both ends of every difference are indices one §2 pass measured, and the
unmeasured index cancels. Refusing would have voided every region on every sheet whose print area
does not start at `A1`. `LayoutProbeGeometry` fills the index with **zero** and records it here; the
residual cost is that a reader of the array alone cannot tell a gap from a hidden line.
`LayoutProbeGeometryTests.A_multi_area_sheet_flattens_to_the_engine_s_widths_with_the_unmeasured_column_at_zero`
pins the fill over `LAY/print-area-multi` and
`...The_collapsed_gap_moves_no_rectangle_on_either_area_s_pages` pins the cancellation on both of its
areas. The honest half of the old worry is still caught mechanically — a page whose own slice runs
past the metrics refuses the sheet — and the records' remarks say the rest, including that
`SheetProbePage` deliberately carries no area index.

**Where the assertions live.** `tests/Rendlio.Harness/WorkbookProbeTests` holds the mapping against
the hand-computed table above, over a stated grid; `tests/Rendlio.Harness.Cli.Tests/WorkbookProbeReaderTests`
holds the reader against committed workbooks — `CF/dup-unique` for the `@sqref`s,
`CHT/detect-families` for eight chart anchors, `IMG/raster-transcode` for three anchored pictures
that are *not* frames — and runs the whole source end to end over those bytes against a grid whose
every number is in the assertion. Those expectations are computed by hand, which is what makes a
moved rectangle legible; what it cannot falsify is the adapter reading the engine differently from
the engine. `tests/Rendlio.Harness.Cli.Tests/LayoutProbeGeometryTests` is that half: the same
workbooks through the real `LayoutProbe.Pages`, with every expected rectangle computed from the
`ProbePage`'s own grid, slice, scale and origin. It composes the FS-01 read itself — that project
may bind a `ReportBuilder`, and the tool may not, which is the whole shape of the gap above.

### SSIM and CIEDE2000 are implemented here

No imaging or colour package was added, and none was needed. Both are fully specified by public
standards, both are about a hundred lines, and every constant in them has to be traceable to FS-13
or the RUBRIC in any case — a dependency would need an ADR and a licence chain (FS-00 §5) and would
put a third party between a signed threshold and the number measured against it.

- **`Ssim`** is Wang, Bovik, Sheikh and Simoncelli (2004) with FS-13's five constants. The Gaussian
  is separable, so a window position costs two passes of eleven multiply-adds rather than a hundred
  and twenty-one, and the intermediate rows are a rolling eleven-row buffer instead of five maps of
  two million doubles. **Two identical rasters give exactly 1.0**: the five weighted sums are
  accumulated in the same order from the same values, so the numerator and the denominator are the
  same two products, and a mean of exact ones is exact. `harness-identical-pair` commits
  `exactly 1.0` and means it.
- **`Ciede2000`** is the CIE 2001 formula with `kL = kC = kH = 1`, in Sharma, Wu and Dalal's (2005)
  arrangement; all 34 of their supplementary pairs are asserted in `Ciede2000Tests`. sRGB to Lab
  uses IEC 61966-2-1's transfer function and matrix with **that standard's own D65 chromaticity**,
  (0.9504559, 1, 1.0890578). The published matrix's rows sum to the four-decimal rounding of the
  same white, so pure white lands at `a* = 0.0025`, `b* = 0.014` rather than exactly neutral. The
  pair is kept as published because it is the one
  `spec/fixtures/HARNESS/harness-colour-delta/README.md` tabulates its Lab coordinates under, and
  reproducing those to four decimals is worth more than the cosmetic property. It makes no
  difference to the metric — that fixture measures the spread across all three legitimate readings
  of D65 at 0.0059 — but D50 does: the same pair comes out at 5.86 under it.

**FS-13 OPEN-7's parameters ship verbatim and are *not* in `spec/harness-config.yaml`.** That row's
discovery task ends "fix parameters in harness config", which is the state *after* the sweep. Before
it, a config key would be a movable face on a number nobody may move — and `HarnessConfigReader`
rejects an undeclared key, and `Fs07DoubleRunGateTests` reddens on a new top-level key there, so it
could not land quietly even if it should. `SsimTests` pins both halves: the parameters against
FS-13's and the RUBRIC's own sentences, and the config against declaring any key named for one.

## 11. What step 4 produces, and what step 6 reads

`DiffPipelineState.Regions` — a `RegionAnalysisResult` carrying one `PageSsim` per paired page, one
`RegionMeasurement` per probed region, and one `RegionSourceRecord` per source consulted.
`SsimPerPage` is offered as FS-13 §3.1 types it, `IReadOnlyList<double>`, **or null**: §3.1 has no
way to say "this page has no measurement", so rather than invent a value or silently shorten the
list — which would misalign every page after it — the whole list is unavailable and `Pages` says
which page it was. Composing the serialised field is step 6's (§14); this is the shape it composes
from, and a run whose list is unavailable emits `[]` rather than a short list. `ScoreSchema` then
holds that to "empty, or one value per candidate page" — **and refuses an empty list from a document
that counted a candidate page and carries no `C-PAGE-COUNT`**, because `[]` is also what a stop
before step 4 writes and step 3's is the only such stop that gets as far as counting a page. Not
"carries no CRITICAL", which was the first form of the rule: step 5 runs inside `DiffPipeline` and
step 4 after it, so a step-5 `C-TEXT-NUM` sits in the findings while step 4 measures, and a severity
therefore says nothing about which step ran. `ScoreDocument.UnmeasuredPages` is what names the page
beside the refusal, since §3.1 has no field for it — and it can never be the only record, because a
page is named only when step 4 ran and a run that reached step 4 carries no `C-PAGE-COUNT`, so the
guard refuses every document that has one to name. FS-13 `OPEN-24`.

Region provenance travels on the region and on the record, because FS-13 §3.1's chart/CF attribution
turns a region into a finding code (`M-CF-VISUAL` against `M-COLOUR`), and a reader of that finding
has to be able to ask which source drew the box.

**The geometry of that attribution is here; the code choice is step 6's.**
`RegionSet.AttributionOf(page, region)` answers §3.1's "intersects a chart probe box … likewise CF"
with a `RegionAttribution(Chart, Cf)` — **both flags**, not a winner. §3.1 states no order for a
region that intersects one of each, which is what a chart anchored over a conditionally formatted
range produces, so the seam reports what it measured; §3.1 also makes `M-CHART-STRUCT` and
`M-CF-VISUAL` adjudication inputs on a corpus file (`OPEN-4`), which is the same division of labour.
Touching is not intersecting: neighbouring CF ranges share their edges by construction — they are
prefix sums over one grid — so a shared edge must not attribute a finding to the box next door.

## 12. Step 5 — extraction, normalisation, alignment, classification, drift

FS-13 §3 step 5's five sub-steps are four types: `TextLayer` (5a, normalisation and ordering),
`TokenAlignment` (5b), `TextLayerDiff` (5c and 5d, and the orchestration) and `EdgeDrift` (5e).
`TextExtractionStore` persists what RUBRIC §1.3 asks a cited finding to be reproducible from.

**One reader for steps 4 and 5, and the FS is what makes it one.** Step 4's text-region masks come
"from step 5's PdfPig extraction of the ORACLE pdf", so the numbering is not the dependency.
`PdfTextExtraction` (§6) is the only thing here that opens a PDF for text, and one open hands out
both the word boxes step 4 inflates and the whitespace-free `PdfWordRun`s step 5a normalises. That
is a correctness property, not a performance one: the reader is a pure function of the bytes, so the
mask that says a difference is inside a word and the token list that says which word cannot
disagree.

**What is shared is the reader, not yet the read.** `TextLayer.Extract` and
`OracleRegionMasks.Collect` each call it for themselves, so a run that does step 5 in
`DiffPipeline.RunAsync` and then step 4 in `RegionAnalysis.Run` parses the oracle **twice** — which
`RegionAnalysisContractTests` does today and the `score` verb will do per tier. It costs a second
parse and cannot cost a different answer. Closing it is **RE-1069**, deliberately not done here: the
step-4 seam takes region sources built by the caller *from bytes*, so sharing the read means a
source built from an already-read document, and carrying that read on the run state holds every word
box of every page for the length of a run — a memory decision that belongs with the step-6 wiring
that first has a real caller. Both this paragraph and `PdfTextExtraction`'s class remark are written
to the half that holds; when RE-1069 lands they both change.

**One read at a time, because PdfPig carries state that outlives a document.** `Extract` takes
`PdfTextExtraction.Gate` around the whole read. Measured on **RE-1096**: a cold process, N threads
released together on a barrier, each with its **own** copy of the bytes and its **own**
`PdfDocument` over `spec/fixtures/HARNESS/harness-identical-pair/oracle.pdf` — 965 bytes, one page,
one Standard-14 `/Helvetica` — failed three times in about two hundred cold processes at 48–64
threads on a 24-core box, and never below 32. Every failure was
`InvalidOperationException: Could not find the font with name /F1 in the resource store. It has not
been loaded yet.` Those threads shared no byte array and no document, so the state the failure names
is PdfPig's own.

**Which structure loses the race is not established**, and the type's remark records the three
candidates that were measured and closed rather than leaving them to be redone:
`Standard14.Standard14Cache` is not lazily grown (39 entries before a first read, 39 after),
`CMapCache.Cache` is untouched by this document (0 and 0), and `OperatorToken.PooledNames` is grown
by a read (22 → 27, adding `Tj Tm f rg trailer`) but faulted in none of 12 cold processes under
32 threads interning 4 000 distinct keys each. The remedy for shared state a caller cannot reach is
to stop being two callers, so the gate does not depend on the answer.

Only the **first** reads of a process are exposed, which is the whole shape of the report: RE-1096
never reproduced under `--filter` in three tries, and a solution-wide run — every assembly's cold
start at once under heavy oversubscription — reddened `Rendlio.Harness.Cli.Tests` about one time in
four, as an `HRN015` that `test-gate` reports as `TRN008` and CONTRIBUTING.md gives no sanctioned retry
for. The concurrency is xUnit's; neither this pipeline nor `harness` reads two documents at once, so
the gate costs a run nothing. `PdfTextExtractionGateTests` pins the exclusion rather than the
symptom — a row that ran N extractions and asserted they all passed would pass with the gate
removed, because a warm process has no window left to lose. Two of its rows point that same wait at
step 4's `OracleRegionMasks.Collect` and step 5's `TextLayer.Extract` — the two call sites the
`HRN015` was actually raised from — so a step handed a reader of its own reddens rather than
leaving the reader's own row green. What the gate does **not** reach is this suite's own three
`PdfDocument.Open` helpers, which hold a document open across a whole test body; that is filed
separately.

The `PdfWordRun`s exist because RUBRIC §2 makes a token whitespace-delimited and PdfPig's word
extractor does not: a no-break space inside `1 234,56` (the space is U+00A0) comes back as one word
holding two tokens, and only the letters know where the second one starts. That split happens inside
the walk, so the glyphs are never retained — the cost is bounded by the token count, not by the
character count.

Four readings the FS delegates, each decided once and pinned:

- **A token's left edge is the pen origin, not the ink.** Step 5e clusters oracle left-edges within
  0.5 pt, and a glyph's ink begins at its own left side bearing — Helvetica's `R`, `N`, `S` and `E`
  span 0.42 pt of that tolerance at 10 pt. A column of four words that share an origin exactly would
  be clustered by their bearings instead of by the grid, and a bearing moves with the face under the
  very substitution step 5e measures. The pen origin is also what a laid-out cell's text origin is,
  which is the thing whose drift the rule is about.
- **Lines and clusters are anchored, not chained.** "Within 2.0 pt" and "within 0.5 pt" say how far
  a member may be from the cluster; single-linkage answers "from its neighbour", so a hundred tokens
  each 0.1 pt below the last would be one line spanning 10 pt. Every group is measured from the
  value that opened it, so no group is ever wider than its tolerance.
- **Whitespace includes U+00A0, so the amount rows do not depend on the reader.** Step 5a collapses
  any whitespace run, so the French-grouped number above is two tokens whether the reader split it
  or not — which is what `spec/fixtures/HARNESS/harness-number-typo` is built not to care about.
- **Two of step 5's rules are written against a region and are evaluated over the page.** Step 5c's
  "empty extraction where the oracle has text in the same region" and step 5e's "wrapped line count
  per region" want step 4's masks. Those masks now exist, and they are still not available here:
  step 4 reads step 5's extraction, so it runs after the classification that would consume it.
  Region-scoping the two rules means interleaving the steps, which is an FS-13 §3 edit rather than a
  caller's. **RE-1057** is the tracker key; the page is the coarsest reading that invents no
  boundary.

**RUBRIC M2's first clause cannot fire, and nothing is lost by it.** "Matched tokens change relative
vertical order within a page" is unobservable under an LCS: step 5a orders a page line-major and the
alignment is increasing in both index sequences, so the matched pairs' line numbers are
non-decreasing on both sides by construction. A candidate that swapped two rows comes out of step 5c
as a deletion and an insertion per moved token — CRITICAL, against M2's MAJOR, which is what RUBRIC
§11 rule 1 asks for. `A_page_whose_rows_were_swapped_is_reported_at_critical_and_not_as_row_flow`
holds it, and RE-1057 carries the rest.

**Step 5a's NFC needs an executable that is not globalization-invariant, and this library cannot be
one.** `InvariantGlobalization` "only takes effect for executables" (`Directory.Build.props`), so the
property is inert here while the code that needs it lives here. In invariant mode `string.Normalize`
returns its input and `IsNormalized` answers true for everything, so a decomposed `e`+U+0301 never
meets a composed U+00E9 — a `C-TEXT-MISSING` and a `C-TEXT-EXTRA` over a word both documents spell
the same way. Both hosts that run this code opt out in their own csproj: `tests/Rendlio.Harness` for
the suites, and `tests/Rendlio.Harness.Cli` for the `harness` binary FS-13 §7 gives "Steps 1-6" to.
The second is the one nothing else can see — the suites pass either way — and
`HarnessGlobalizationTests` is what reddens if it is removed.

**Three HRN rows landed with this step**, all in FS-13's Warning-codes table:

| | |
|---|---|
| `HRN014` (warn) | FS-13 OPEN-3's documented fallback. The FS rule runs as written and any page carrying a bidirectional control character, strongly right-to-left script or a private-use character is named. Warn, not error: the page is measured, and failing the run would put every right-to-left corpus file out on a question nobody has answered. U+FFFD is deliberately not a trigger — that is step 5c's `C-GARBLED` and says nothing about order. |
| `HRN015` (error) | FS-13 OPEN-22's documented fallback: the reader refused a document pdfium had opened. Reaching step 5 proves only that *pdfium* opened both files, and pdfium is the more lenient of the two parsers — "rasterises, will not extract" is the case that survives. The file's text layer is then not measured on **either** side, and no finding is produced, for `HRN016`'s reason. Document-scoped rather than page-scoped so that a page that threw can never be mistaken for a page with no text — which is step 5c's garble rule, and a CRITICAL. `ParsingOptions.SkipMissingFonts` is deliberately left at its default: it trades a loud refusal for a quiet partial extraction, and a partial extraction is indistinguishable from missing content. The classification is `PdfTextExtraction`'s single `IsExtractionFailure`, so step 4's `HRN013` and this row can never disagree about whether a document is readable. |
| `HRN016` (error) | A page past `TokenAlignment.MaxCells`. The page is not aligned and produces **no** finding: a bound the harness hit is not a fidelity result, and reporting the page's tokens as missing would attribute it to the engine. The message carries both counts and the bound, because the reader who has to decide whether to raise it cannot decide that from "exceeded". It is `HRN016` and not the `HRN013` it was written as — step 4 landed first and took that id. |

## 13. What step 5 produces

`DiffPipelineState.TextLayer` — a `TextLayerDiffResult` carrying the two normalised extractions, the
per-page alignments, FS-13 §3.1's `TextDiffs`, the shared edges step 5e measured, the findings and
the diagnostics. The whole of step 5 hangs off one property rather than six because the six are one
measurement: the extractions are the evidence RUBRIC §1.3 asks a finding to be reproducible from and
the alignment is what the findings were derived through, so a caller able to read a diff without the
extraction it came out of could cite a finding nobody could reproduce.

## 14. Step 6 — classification, the document, and the self-check

Four types, and the split is FS-13's own: measurement, classification, emission, validation.

`RubricClassifier` applies RUBRIC §3 to step 4's numbers — the only step whose output is measurement
without classification — under §11's precedence:

- **Rule 1, one observation one finding.** A probed region yields at most one finding, the
  highest-severity rule that matches. A CF range whose colour error is 9.8 is `M-CF-VISUAL`, not
  that beside an `N-COLOUR`. Steps 1–3 and step 5 apply the same rule at their own points of
  decision.
- **Rule 2, a CRITICAL page adds no M6.** The page is band D whatever its SSIM is. Every *other*
  finding on it is still recorded — the rule suppresses `M-SSIM-FLOOR` and nothing else, and says so.
- **Text regions carry no colour rule.** RUBRIC M7's scope is "fills, chart regions", M4's is a CF
  range, N3 is the same measurement one severity down; FS-13 §Fixtures row 8 fixes band A for a
  3.0 pt column drift, and band A admits no MAJOR, so ink moving inside an oracle word box cannot
  raise a colour finding or that row's band is unreachable. The reading is
  `spec/fixtures/HARNESS/README.md` §3's, written there for this to read.
- **Rule 3, nothing disappears — region by region.** §11.3's subject is the difference and §11
  rule 1's is the observation, which here is the probed region: so every region that visibly differs
  and that nothing accounts for takes its own MINOR naming RUBRIC §11.3, the measured error and the
  rectangle. `Accounted` is the test, and it has three arms — a rule of §3 fired over the region, a
  finding on the page carries a `Region` overlapping it, or a finding on the page carries no
  `Region` at all and so cannot be shown not to be about it. A page-scoped gate would drop the
  second difference on a page as soon as the first was recorded. The closed finding-code set has no
  member for §11.3's category and cannot grow one from this front — that is **FS-13 OPEN-23**, whose
  documented fallback is the nearest MINOR code with the stretch spelled out in the detail, and
  whose second half is what "captured" means.
- **M3 is not derived, and that is a boundary rather than a gap.** `M-CHART-STRUCT` is a missing
  series, a wrong axis bound or a different chart type, none of which is a pixel measurement, and
  the automation level for adjudicating chart and CF structure on corpus files is **FS-13 OPEN-4**.
  `ChartCfAdjudication` carries the flagged candidates to the two reviewers that row's fallback
  names, with every reviewer field empty. No series-mark counting, no axis-label parsing.

`ScoreDocument` composes FS-13 §3.1's record field for field and renders it: camelCase, indented, LF,
one trailing newline, no BOM, enums as §3.1's own identifiers. `WorstFindings` is up to ten,
CRITICAL > MAJOR > MINOR then by page, with a file-level finding ahead of every paged one of its
severity and a stable sort under both keys — FS-13 §4.2 quotes that list into an auto-filed issue, so
two runs over one file have to quote the same ten in the same order.

`ScoreSchema` is **HRN010**, and it reads the written bytes rather than the record: every §3.1 field
present and in order with nothing extra, every code in the closed set, every severity the one RUBRIC
§3 gives its code, the verdict's counts equal to the finding list's and its band and acceptance
recomputed from them, `ssimPerPage` empty — and then only for a document carrying a `C-PAGE-COUNT`,
or with no candidate page counted at all — or one value per page, and `worstFindings` the ten worst
of `findings` themselves, checked against
`ScoreDocument.Worst` over the document's own list rather than for monotonicity alone: ten correctly
ordered MINORs pass a monotonicity check while a CRITICAL sits unquoted, and that list is what an
auto-filed regression issue quotes. A check over the record the serializer was handed would pass on a
run whose serializer dropped a field.

Writing is not here. FS-13 §1.6's isolation guard is `tests/Rendlio.Harness.Cli`'s, because it is
about what leaves a run, so this hands back bytes and the verb checks them before they reach a disk.

## 15. The rubric-signature gate

`RubricSignatureGate.Check` is the whole of M1-WORK-PLAN §1.2 in one function, and
`ScoringAuthority` — which only it constructs, and which `ScoreDocument.Compose` requires — is what
makes the rule structural. Two conditions, failing differently:

- **The signature** says *whether* a corpus may be scored. Absent `rubric.signedDate`, any input
  outside `spec/fixtures/HARNESS/` is refused. The committed config has recorded a date since
  2026-11-27 (RE-1144), so the refusal is reachable from here only by passing a null explicitly —
  which every row that exercises it does.
- **The version** says *which* document the verdict is computed under, and is checked on every run,
  fixture ones included: `rubric.version` in the config must equal what `docs/RUBRIC.md`'s header
  states, which `RubricDocument` parses rather than restating. A fixture verdict under a rubric that
  has moved is as wrong as a corpus one.

The exemption is path-based and rooted at the repo the run resolved, so a corpus mirror holding a
directory of that name cannot buy it, and `spec/fixtures/HARNESSED/` is not `spec/fixtures/HARNESS/`.
It is a property of the whole input list, not of each entry: nine fixtures and one corpus file is a
corpus scoring result.

## 16. RUBRIC §8 — the honest-flagging evaluator, and the compat-report reader under it

`HonestFlagging` is the second criterion of the M1 engine-alpha gate, and it is deliberately **not**
a step of §3: §3 measures a render against an oracle, and §8 measures a *report* against a corpus
file's own tags. `harness score` runs it after step 6 (FS-13 §3.1's amendment of 2026-11-22); this
project owns the rule, and the verb owns the two inputs the rule cannot fetch for itself.

- **`Beyond(release, milestoneOrder)`** derives the milestone set *O(f)* is selected by. Both
  arguments come from the caller — the vocabulary is `spec/features.yaml`'s and `gen-features` is
  its gate, and this project references nothing — so a hard-coded token list here would be right for
  exactly one release and would go silently wrong the day the `release` pin moves. `OUT` is added by
  name and not by position, because RUBRIC §8's "or OUT" is a clause of its own.
- **`Select(tags, milestoneOf, beyond)`** returns *O(f)* **and** the tags no registry entry
  declares, separately. An unregistered tag has no milestone, so it is neither inside the set nor
  outside it; returning it is what lets the verb raise FS-13 §1.3 rule 3's `HRN006` instead of
  letting one typo delete a file's whole obligation.
- **`Evaluate(id, obligations, report, profile)`** applies §8's three conditions per obligation, and
  its `ofl-only` clause once. A **null** report is `Evaluated: false` — §8's subject is "the compat
  report produced for *f*", and a file whose run wrote none has no subject, which is a different
  state from a report that declared nothing. `HonestFlaggingAggregate` counts the population §8's
  corpus-level sentence names and FS-13 §5.2 publishes; an empty population has **no** percentage.
- **What the `ofl-only` clause is measured against is FS-13 `OPEN-30`.** The implemented fallback is
  `fonts.missing` ⊆ `fonts.substitutions[].requested`, grounded in FS-06 §1's reporting contract; a
  substitution that left no trace in the report at all is invisible to every reader of that report,
  and the row says so.

`CompatReportFacts` is the reader under it, and it is the **fourth** shared reader this project owns
(§6, which counts `HarnessRepoPaths` third): `RendlioSheetsCliAdapter` used to parse
`fonts.substitutions` inline for step 5e, and now delegates, so one parser answers both RUBRIC
rules. It reads three lists and not FS-09 §2's whole shape — the compat report is the engine's
public contract and `schemas/compat-report.v1.schema.json` is its source of truth, so a second full
model here would be a second declaration of a schema this project does not own. `Read` answers
**null** for a document that will not parse and `CompatReportFacts.Empty` for one that declared
nothing, for the reason above. `FeatureStatuses` holds FS-09 §3's four tokens as data, because the
enum that names them lives in `src/Rendlio.Report` and §4 forbids the edge;
`tests/Rendlio.Harness.Cli.Tests/HonestFlaggingFixtureTests` is where the four are held against
both that enum and FS-09 §3's own table.

## 17. Definition of done for a change here

Per `CONTRIBUTING.md`, with FS-13's two adaptations: the PR names its `H-*` id (FS-13 contributes no `F-*`
ids, so there is no `spec/features.yaml` entry), and "report coverage" means HRN-table coverage —
every diagnostic comes from `Hrn`, whose rows are asserted against FS-13's own table by
`tests/Rendlio.Harness.Cli.Tests/HrnTableTests`.

A change that adds a referrer to this project is a **licence** change: `spec/dependency-policy.json`
needs the new directory in the `projects` list of the **six** pdfium-chain ids, the new project has
to be `IsPackable=false`, and ADR-012's closure paragraph has to still be true of the result. §3
above is the checklist. `PdfPig` is the seventh scoped id and is deliberately *not* on that list
since RE-1099: its reference here is `PrivateAssets="all"`, so a new referrer does not resolve it
and must not be added to its row — a directory outside `tests/Rendlio.Harness*` on that row
falsifies FS-12 §15.6, which is a change to the FS before it is a change to a csproj.

A diff here reaches pdfium and Skia natives, which is row 7 of `docs/DEVELOPMENT.md` §6's
platform-sensitivity checklist; it starts a process, which is row 5; and since step 5 landed it
loads **ICU**, which is row 3 — the two boxes carry different ICU builds, and step 5a's NFC is the
one question in this tree that is put to the library rather than answered in it. Run the Linux leg:

```bash
pwsh -File tools/linux-gate/linux-gate.ps1 engine
```

**`engine`, and not a single project as a scope.** `linux-gate`'s own help offers one test project as
a valid scope, and for this front it is not: four rows drive the built `rendlio` binary, a
project-scoped run does not build `src/Rendlio.Cli`, and the four fail with
`'/work/src/Rendlio.Cli/bin/Release' does not exist`. Those are not divergences. The reason they
fail loudly rather than skipping is §4's — a skip nobody reads is worse — but a reader following the
script needs to be told which scope answers the question.
