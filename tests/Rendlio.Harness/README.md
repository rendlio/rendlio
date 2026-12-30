# `Rendlio.Harness` — the byte factories, and the suite of the FS-13 differential pipeline

Two things live in this assembly, and the csproj says why they are one:

- the **hostile-input and fixture byte factories** FS-12 and FS-13 §Fixtures name
  (`HostileFileFactory`, `ZipBuilder`, `NumFixtures`, `MinimalPdf`, `HarnessPairs`), and
- the **suite of the FS-13 §3 differential pipeline**, which is next door in
  [`tests/Rendlio.Harness.Pipeline`](../Rendlio.Harness.Pipeline/README.md) and which this project
  references.

FS-13 is the contract; this file records the choices it delegates. `H-HARN-diff-pipeline`.

---

## 1. Why the pipeline is next door and its tests are here

**The pipeline used to be in this assembly, and RE-1047 moved it out.** It was here because
`spec/dependency-policy.json` admitted the pdfium rasteriser into this project and no other — and
that put steps 1–3 inside an xUnit assembly, where FS-13 §7's `score` verb could not reach code it
is specified to run. `tests/Rendlio.Harness.Pipeline` is the library that fixed it; that project's
README §1 records the choice between the two available shapes and why the FS decided it.

**What did NOT move is the suite.** The pipeline's rows are driven by the FS-13 §Fixtures HARNESS
pairs and by committed unit-fixture workbooks, and those are written here by `HarnessPairs`,
`MinimalPdf` and `CorpusWorkbookFactory`. A `.Tests` project beside the library would have had to
link those files or reference this assembly — a second copy, or a second build graph, for no gain.
So `DiffPipelineTests`, `PdfRasterTests`, `RasterPairingTests`, `RasterCacheTests`,
`RendlioSheetsCliTests` and `PipelineContractTests` stayed, and the library's types are in scope
through one `<Using Include="Rendlio.Harness.Pipeline" />` in the csproj.

**RUBRIC §8 splits the other way, and that is the exception worth stating.** `HonestFlaggingTests`
and `CompatReportFactsTests` are here, over a *synthetic* registry and hand-written report text,
because the rule is a function of a vocabulary and a document and needs neither a fixture nor a
render. What is **not** here is the four committed `harness-honesty-*` rows: reading one takes the
YAML sidecar reader and the `spec/features.yaml` loader, and both live in `tests/Rendlio.Harness.Cli`
— so `HonestFlaggingFixtureTests` is in that project's suite, where `harness-meta-invalid` already
is. The same split took `harness-worked-example` (FS-13 §Fixtures row 18) next door: reading it means
driving `harness export-benchmarks`, which is a verb. `HarnessFixtureManifestTests` still pins every
row of the table from here, because the table is the set — and the count is not restated in this
sentence, so that a row landing next door does not leave a number behind it here.

**Step 4 landed under the same rule.** `Ssim`, `Ciede2000`, `RegionAnalysis`, the region seam and
`PdfTextExtraction` are library code and went next door with the rest of the pipeline; their suites
— `SsimTests`, `Ciede2000Tests`, `RegionAnalysisTests`, `RegionAnalysisContractTests` and
`RegionSeamTests` — are here, because the pairs and the PDFs they read are written here. §6 below
carries the hand-worked SSIM derivations those rows assert, since re-deriving a committed literal is
a reader's business with the suite rather than with the library; the *design* choices step 4 makes
are in the pipeline's own README §10 and §11.

**The `ProjectReference` puts pdfium in this project's graph, transitively, and that is attested
rather than incidental.** The chain's `projects` list is no longer one entry: it is the six-project
closure of the library's referrers, every one `IsPackable=false` and none under `src/`. That closure
— and not "nothing references the harness" — is what now carries
`docs/adr/012-pdfium-rasteriser-licence-chain.md`'s conclusion that every attribution duty in its
per-component table is a duty of *redistribution* this repo never incurs.
`tests/Rendlio.Cli.Tests/Adr012RasteriserPinTests` measures the closure against the policy list and
against `IsPackable`, and `tools/licence-gate`'s DEP008 holds the list from the lock files.

Two of the three consequences that arrangement used to have are **paid off**, and the third is
unchanged:

| | |
|---|---|
| ~~The `score` verb cannot call this yet.~~ | Done, and this file's own §1 was the note that said it would be its own change. |
| ~~The FS-10 §2 argument vector exists twice.~~ | One vector: `Rendlio.Harness.Pipeline.RendlioSheetsCli.Arguments`. The copy in `tests/Rendlio.Harness.Cli/CandidateRender.cs` retired with the test that read its source to hold the two equal. `RendlioSheetsCliTests` still checks the survivor against FS-10 §2's own option table. |
| ~~FS-13's Warning-codes table has two readers.~~ | One table: `Rendlio.Harness.Pipeline.Hrn`, all **twenty-five** rows — twelve, plus `HRN013` for a step-4 region source that cannot produce its set, step 5's `HRN014`/`HRN015`/`HRN016`, FS-13 §4's `HRN017`/`HRN018`/`HRN019`, FS-13 §7's `HRN020` for a candidate render that wrote no compat report, FS-13 §1.8's `HRN021`/`HRN022` for a battery file desktop Excel would not open and for an aggregate that would carry a file identity, and FS-13 §3's three refusals of a document nobody could measure — `HRN023` for a page past the raster budget (`OPEN-36`), `HRN024` for a file still inside §3 when its per-file budget expired (`OPEN-37`) and `HRN025` for a document of more than 2,000 pages — asserted whole against FS-13's own text by `tests/Rendlio.Harness.Cli.Tests/HrnTableTests`. `PipelineHrn` is gone. What `PipelineContractTests` still holds is the pipeline's own claim on the six rows it emits, and the partition of the table between the pipeline and the FS-13 §7 verbs. |
| **This assembly still references no engine project.** | Unchanged, and now held one hop further out: the pipeline library takes no `ProjectReference` either, so `RendlioSheetsCli.Binary()` locates the built CLI by walking its own output path. §5 below. |

## 2. What the byte factories may never do

**A fixture may not follow the code under test.** `HostileFileFactory`, `ZipBuilder`, `NumFixtures`
and `MinimalPdf` write their own bytes rather than borrowing the engine's emitters, and this project
references no engine project — the csproj states it and it is the reason the factories are here at
all. A fixture built from the value the code under test computes cannot falsify it.

**And that rule now reaches one project further.** This assembly references
`tests/Rendlio.Harness.Pipeline`, so an engine edge added *there* is an engine edge here. That is
why `RendlioSheetsCli.Binary()` still walks an output path instead of taking a build-order
`ProjectReference` to `src/Rendlio.Cli` — see §5.

**PdfPig is named here and is no longer only here.** Three rows in this assembly open the committed
PDFs with the reader directly — `HarnessFixtureManifestTests`, `MinimalPdfTests` and
`MinTextExtractionTests` — because the FS-13 §Fixtures pairs have to be provably extractable by the
very reader FS-13 §3 steps 4–5 read them with, and a package a project compiles against belongs in
that project's own reference list. What changed is the *scope*: step 4 reads text, so the reader
itself is library code now, and PdfPig's `projects` row widened from this directory alone to six
directories (ADR-012 amendment 2026-11-21 — the pipeline's README §3 has the argument). Those six
were the whole pdfium closure until RE-1099 took *that* closure to seven for an engine test
project; the reader stayed at six, so the two rows are no longer the same set and PdfPig's is a
strict subset of the rasteriser's.

**The `PackageReference` above is load-bearing, and since RE-1099 it is the only thing that puts
`UglyToad.*` in this assembly's output.** It used to arrive transitively through the
`ProjectReference` as well, so the declaration was belt-and-braces; it is not any more. The
pipeline marks its own PdfPig reference `PrivateAssets="all"` — that is what keeps FS-12 §15.6's
`tests/Rendlio.Harness*` containment true now that `tests/Rendlio.Render.Png.Tests` references the
pipeline for the rasteriser — and `PrivateAssets="all"` withholds the runtime asset along with the
compile one. Measured: `Rendlio.Harness.deps.json` lists the pipeline's dependencies as
`['PDFtoImage']` alone. So do not drop this reference as redundant — though if you do, the failure
*here* is **loud**: the three rows above bind the reader through `using UglyToad.PdfPig`, so the
build fails with `CS0246` at every one of those sites and no run is ever reached. Measured by
removing the line: `Build FAILED`.

Keep that asymmetry straight, because the **quiet** version of the same failure is real and belongs
next door. No file in `tests/Rendlio.Harness.Cli` names an `UglyToad` type — it only *loads* the
reader, when FS-13 §7's `score` verb runs steps 4–5 in its own process — so a declaration going
missing there leaves a build clean at 0 warnings, and the only thing that says so is
`Rendlio.Harness.Cli.Tests/PdfReaderReachabilityTests.The_reader_resolves_at_run_time_in_this_binarys_graph`.
The rule the whole arrangement runs on is that **the project that uses the reader is the project
that names it**; this one compiles against it and that one loads it, which is why both declare it
and why only one of them needs a test to prove the declaration is there.

## 3. What must never happen here

**No corpus file is scored.** No fidelity result may be produced or circulated while RUBRIC §12 is
unsigned (M1-WORK-PLAN §1.2). Since step 6 landed that is structural: `ScoreDocument.Compose` cannot
be called without a `ScoringAuthority`, only `RubricSignatureGate.Check` makes one, and it refuses
every input outside `spec/fixtures/HARNESS/` while `spec/harness-config.yaml` records no
`rubric.signedDate`. §12 was signed on 2026-11-27 (RE-1144), so the committed config no longer
withholds that authority — and nothing in this suite changed, because no row here has ever passed a
corpus path in: every one takes the fixture exemption or states its own date.
`ScoreDocumentTests` and `RubricSignatureGateTests` take that path deliberately rather than around
it, so the exemption every row in this suite relies on is the one a real run would get. The only inputs the pipeline sees are
`spec/fixtures/HARNESS/` pairs and committed unit-fixture workbooks. A unit fixture is not a corpus
file — FS-13 §1.1 keeps the tiers distinct — and a band A over a document paired with itself is a
statement about the pipeline, not about the engine.

**No `ProjectReference` into this project.** Four test projects consume its *source* instead —
`Rendlio.Engine.Tests`, `Rendlio.NumberFormats.Tests` and `Rendlio.Ooxml.Tests` through
`<Using Include="Rendlio.Harness" />` alongside a linked `<Compile>`, and `Rendlio.Text.Tests`
through the linked `<Compile>` alone. A linked source file puts no package in the referrer's graph.
This assembly has a test floor of its own in `spec/test-assemblies.json`, and a reference to it
would put those tests inside a second assembly's build graph.

## 4. `HarnessFixturePaths`, and the one walk in the family

`HarnessFixturePaths` locates the documents this suite treats as oracles — FS-13, the rubric, the
`spec/fixtures/` trees. The **directory walk** itself is not here: `HarnessRepoPaths.Root` is, in the
pipeline library, because `RendlioSheetsCli` needs the same root to locate the built CLI. The two
were one type before the lift and split along that line; this one re-exposes `Root` and `Relative`
so a caller needs one name and not two.

## 5. Why the CLI is located and not referenced

`RendlioSheetsCli.Binary()` (in the pipeline library) walks its own output path, the way
`tests/Rendlio.Cli.Tests/CliBinary` does. A build-order edge to `src/Rendlio.Cli` would guarantee
the binary is there and would also make the library — and therefore **this** assembly, which
references it — a referrer of the engine. That is the one thing this project's csproj rules out, and
it is the same defect one hop out. Its absence is a named failure pointing at
`dotnet build rendlio.sln`, not a skip nobody reads.

## 6. The hand-worked SSIM cases

FS-13 §3 step 4 fixes SSIM's five parameters and says nothing about how an implementation of it is
to be shown correct. What RE-624 committed to instead was a cross-check against hand-computed
small-window cases, written out somewhere a reviewer can re-derive them rather than left as
literals in a test. This is that place, and the implementation is `Rendlio.Harness.Pipeline.Ssim`.

### 6.1 The three hand-worked windows

`SsimTests` checks the implementation against three 11 × 11 images — exactly one window position
each, so SSIM is a formula rather than a mean of two million of them. Each is stated below as
arithmetic a reader can redo with a calculator, and in the test as a closed form beside the literal
it produces. Throughout, `C1 = (0.01·255)² = 6.5025`, `C2 = (0.03·255)² = 58.5225`, and

```
w[k] = exp(−(k−5)² / (2·1.5²)) / Σ_j exp(−(j−5)² / (2·1.5²)),   k = 0…10
Σ_j … = 1 + 2(e^−2/9 + e^−8/9 + e^−2 + e^−32/9 + e^−50/9) = 3.759232795169263
w5   = 1 / 3.759232795169263 = 0.26601172486179436
```

The 11 × 11 window is `w[i]·w[j]`, and each marginal sums to 1 — which is what makes the three
derivations below one-dimensional.

**Case 1 — two flat fields.** `x ≡ 100`, `y ≡ 120`. Every weighted variance and the covariance are
zero, so the contrast-structure factor is `C2/C2 = 1` *whatever the weights are*, and

```
SSIM = (2·100·120 + C1) / (100² + 120² + C1) = 24006.5025 / 24406.5025 = 0.9836109249983688
```

Because the window cancels, this case checks the constants and the shape of the formula and nothing
about the Gaussian. That is why it is first: it fails for a reason that is easy to name.

**Case 2 — a lit column against a lit row.** `x` is 255 down column 5 and 0 elsewhere; `y` is 255
along row 5 and 0 elsewhere. Since each marginal sums to 1, `μx = μy = 255·w5 = 67.83298983975756`
and `σx² = σy² = 255²·w5(1 − w5) = 12696.097898537526`, so the luminance factor is exactly 1. The
two lit lines cross at exactly one pixel, whose weight is `w5²`, so `σxy = 255²·w5² − μx·μy = 0` —
the covariance vanishes. What is left is

```
SSIM = C2 / (σx² + σy² + C2) = 58.5225 / (2·12696.097898537526 + 58.5225) = 0.002299443941695184
```

Every number in it except `C2` is a function of `w5`, so this is the case that would pass with the
wrong window and fail with none.

**Case 3 — one lit column at two intensities.** `x` is 255 down column 5, `y` is 128 down the same
column. Then `μx = 255·w5`, `μy = 128·w5`, `σx² = 255²·w5(1−w5)`, `σy² = 128²·w5(1−w5)` and
`σxy = 255·128·w5(1−w5) = 6372.943258873738`, and both factors multiply out to

```
SSIM = (2·μx·μy + C1)(2·σxy + C2) / ((μx² + μy² + C1)(σx² + σy² + C2)) = 0.6437687027549396
```

Neither factor is 1 and neither is close to it, which is what separates a covariance computed as
`E[xy] − μx·μy` from one with a sign or a mean out of place.

### 6.2 The window that is not one window

The three cases above are exact and are each **one** window position, so between them they check the
formula, the constants and the Gaussian at the size where SSIM is a formula. What no assertion in
this project had was an **exact** value over more than one of them: `harness-identical-pair`
measures exactly 1.0, which two identical planes give under *any* indexing whatsoever, and the other
two pairs commit inequalities.

That is a gap about precision rather than about coverage, and it was measured rather than assumed.
Two faults of the rolling window — a vertical slot shifted by one, and a ring buffer that stops
wrapping — are each caught by one pre-existing row as well (`Hand_case_2` and the degraded pair's
bound respectively), because each was severe enough to escape them. What the row below adds is that
such a fault reds at the decimal it first moves, instead of only once it is large enough to leave a
fixture's inequality.

`RegionAnalysisContractTests.Multi_window_ssim_matches_an_independently_computed_reference` closes
that: 91 window positions over a 23 x 17 plane pair, and 32 more over one region of it, against a
value produced by a **non-separable** implementation of Wang et al. — a direct double loop applying
`w[i]·w[j]` per pixel, which shares no code path with `Ssim`'s two passes. That reference was
validated first against the three closed forms in 6.1, so the cross-check is not circular.

The planes are integer arithmetic, so a reviewer can redo this in any language without a shared
generator:

```
oracle[x, y]    = (17x + 31y + 7) mod 256
candidate[x, y] = (oracle[x, y] + (xy mod 11)) mod 256      0 <= x < 23, 0 <= y < 17
```

```
mean SSIM over the whole plane, 91 windows           = 0.8447302468422783
mean SSIM over the region (3, 2) 18 x 14, 32 windows = 0.7965690819180155
```

Both are asserted to 1e-11, which is the gap between two summation orders of the same sums and not a
tolerance on the metric — the separable pass and the naive one agree to about 1e-13 here.

## 7. Definition of done for a change here

Per `CONTRIBUTING.md`, with FS-13's two adaptations: the PR names its `H-*` id (FS-13 contributes no `F-*`
ids, so there is no `spec/features.yaml` entry), and "report coverage" means HRN-table coverage —
every diagnostic comes from `Rendlio.Harness.Pipeline.Hrn`, whose rows are asserted against FS-13's
own table by `tests/Rendlio.Harness.Cli.Tests/HrnTableTests`.

A diff here reaches pdfium and Skia natives, which is row 7 of `docs/DEVELOPMENT.md` §6's
platform-sensitivity checklist; the pipeline it drives starts a process, which is row 5; and since
step 5 landed it loads **ICU**, which is row 3 — this project opts out of the repo-wide
`InvariantGlobalization` so that step 5a's NFC does something, and the two boxes carry different ICU
builds. Run the Linux leg:

```bash
pwsh -File tools/linux-gate/linux-gate.ps1 engine
```

**`engine`, and not this project as a scope.** `linux-gate`'s own help offers a single test project
as a valid scope, and for this one it is not: four rows drive the built `rendlio` binary, a
project-scoped run does not build `src/Rendlio.Cli`, and the four fail with
`'/work/src/Rendlio.Cli/bin/Release' does not exist`. Those are not divergences. The reason they
fail loudly rather than skipping is §5's — a skip nobody reads is worse — but a reader following the
script needs to be told which scope answers the question.
