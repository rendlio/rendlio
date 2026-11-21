# `Rendlio.Harness.Pipeline` — the FS-13 §3 differential pipeline, where `harness score` can call it

Steps **1–3** of [FS-13 §3](../../docs/FS/FS-13-corpus-oracle-harness.md), as a library rather than
as test code: `DiffPipeline`, `PdfRaster`, `RasterPairing`, `RasterCache`, `ICandidateAdapter` and
`RendlioSheetsCliAdapter`, plus the two things the family shares with them — FS-13's Warning-codes
table (`Hrn`) and FS-10 §2's candidate-render argument vector (`RendlioSheetsCli`).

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

## 3. The pdfium chain lives here now, and that is a licence fact

`spec/dependency-policy.json` admits `PDFtoImage` and the three `bblanchon.PDFium.*` natives
`projects-only`. The list used to be one project and is now six: this one, which holds the
`PackageReference`, plus `tests/Rendlio.Harness`, `tests/Rendlio.Harness.Cli`,
`tests/Rendlio.Harness.Cli.Tests`, `tests/Rendlio.Harness.OracleRunner` and
`tests/Rendlio.Harness.OracleRunner.Tests`, which reach it transitively.

`docs/adr/012-pdfium-rasteriser-licence-chain.md` enumerates pdfium's components one by one and
concludes that every attribution duty in that table is a duty of **redistribution** this repo never
incurs. That conclusion survives the lift, but its argument does not: the ADR used to rest it on
*"no project has a `ProjectReference` to it"*, which is exactly what this project gives up. The
re-read is recorded in the ADR's own "Do we owe anything today" section, and what carries it now is
the closure:

- the six projects are **exactly** the policy's `projects` list, so a seventh referrer is a DEP008
  failure on its first restore rather than a silent widening;
- **every one of them is `IsPackable=false`**, which is the property that was always doing the work
  — a referrer only matters if it *ships*;
- **none of them is under `src/`**, and the one engine edge inside the closure points outward
  (`tests/Rendlio.Harness.Cli` → `src/Rendlio.Ooxml`, FS-13 §1.5 step 2), so a package cannot travel
  it.

`tests/Rendlio.Cli.Tests/Adr012RasteriserPinTests` computes that closure from the project files and
holds it against both halves, because `tools/licence-gate` cannot see `IsPackable`: a packable
project added to `projects` would satisfy DEP008 and turn the whole duty table live in silence.

**`PdfPig` is not here**, and its row is still the single project it always was. Steps 1–3
rasterise; step 5 extracts text and will need it. That row widens when step 5 lands — to this
closure, or to a second reader of the same PDFs.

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

**No corpus file is scored.** RUBRIC v1.0.0 §12 carries three blank signature rows, and no fidelity
result may be produced or circulated until they are filled (M1-WORK-PLAN §1.2). The mechanical
enforcement lands with the step-6 scorer, which is the verb that reads
`spec/harness-config.yaml`'s `rubric.signedDate`; until then the only inputs this pipeline sees are
`spec/fixtures/HARNESS/` pairs and committed unit-fixture workbooks. A unit fixture is not a corpus
file — FS-13 §1.1 keeps the tiers distinct — and a band A over a document paired with itself is a
statement about the pipeline, not about the engine.

## 5. Why the suite is `tests/Rendlio.Harness` and not `…Pipeline.Tests`

Every other non-test project in this tree is an `X` + `X.Tests` pair, and this one is the exception
on purpose. The pipeline's rows are driven by the FS-13 §Fixtures HARNESS pairs and by committed
unit-fixture workbooks, which `HarnessPairs`, `MinimalPdf` and `CorpusWorkbookFactory` write — and
those live in `tests/Rendlio.Harness`, which references this project. A `.Tests` project of its own
would have had to link those files or reference that assembly, which is a second copy or a second
graph for no gain, and it would add a `spec/test-assemblies.json` floor whose rows already exist.

So the suites are: `DiffPipelineTests`, `PdfRasterTests`, `RasterPairingTests`, `RasterCacheTests`,
`RendlioSheetsCliTests` and `PipelineContractTests` in `tests/Rendlio.Harness`, and
`HrnTableTests` in `tests/Rendlio.Harness.Cli.Tests` for the shared table.

## 6. The two shared readers this lift made single

Both existed twice before, held equal by tests that read the other copy, because neither project
could reference the other:

| | |
|---|---|
| **FS-10 §2's argument vector** | `RendlioSheetsCli.Arguments` is the one vector. `tests/Rendlio.Harness.Cli/CandidateRender.cs` used to carry a second copy for `score`, and `RendlioSheetsCliTests` held them equal by parsing its source; both retired here. What is left over there is `ActiveFontProfile.RenderOptions` — the mapping from a *verified* profile to the pins, which was never the duplicated part. `RendlioSheetsCliTests` still checks the vector against FS-10 §2's own option table, from both sides. |
| **FS-13's Warning-codes table** | `Hrn` is the one table, all twelve rows. `PipelineHrn` carried the one row steps 1–3 can emit and is gone; `HrnTableTests` holds the survivor whole against FS-13's own text. The rows in `PipelineContractTests` that verified the pipeline's copy against the FS retired with the copy — what stayed is the pipeline's own claim on `HRN004`, which is about a page that did not come out and not about the table. |

`HarnessRepoPaths` is the third: the repo-root walk is here, because `RendlioSheetsCli` needs the
same root to locate the built CLI, and `tests/Rendlio.Harness/HarnessFixturePaths.cs` is the fixture
half that reads it from here. One walk in the family.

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

## 9. What steps 1–3 produce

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

## 10. Definition of done for a change here

Per `CONTRIBUTING.md`, with FS-13's two adaptations: the PR names its `H-*` id (FS-13 contributes no `F-*`
ids, so there is no `spec/features.yaml` entry), and "report coverage" means HRN-table coverage —
every diagnostic comes from `Hrn`, whose rows are asserted against FS-13's own table by
`tests/Rendlio.Harness.Cli.Tests/HrnTableTests`.

A change that adds a referrer to this project is a **licence** change: `spec/dependency-policy.json`
needs the new directory in the `projects` list of all six chain ids, the new project has to be
`IsPackable=false`, and ADR-012's closure paragraph has to still be true of the result. §3 above is
the checklist.

A diff here reaches pdfium and Skia natives, which is row 7 of `docs/DEVELOPMENT.md` §6's
platform-sensitivity checklist, and it starts a process, which is row 5. Run the Linux leg:

```bash
pwsh -File tools/linux-gate/linux-gate.ps1 engine
```

**`engine`, and not a single project as a scope.** `linux-gate`'s own help offers one test project as
a valid scope, and for this front it is not: four rows drive the built `rendlio` binary, a
project-scoped run does not build `src/Rendlio.Cli`, and the four fail with
`'/work/src/Rendlio.Cli/bin/Release' does not exist`. Those are not divergences. The reason they
fail loudly rather than skipping is §4's — a skip nobody reads is worse — but a reader following the
script needs to be told which scope answers the question.
