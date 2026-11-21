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
| ~~FS-13's Warning-codes table has two readers.~~ | One table: `Rendlio.Harness.Pipeline.Hrn`, all twelve rows, asserted whole against FS-13's own text by `tests/Rendlio.Harness.Cli.Tests/HrnTableTests`. `PipelineHrn`'s single row is gone. |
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

**PdfPig stays here, and its policy row is still the single project it always was.** It is for the
FS-13 §Fixtures HARNESS pairs and for `MinTextExtractionTests`: the pairs have to be provably
extractable by the very reader FS-13 §3 step 5 will read them with. Steps 1–3 rasterise and do not
extract text, so the library took `PDFtoImage` and not this — and nothing project-references *this*
assembly, so that row's containment did not move.

## 3. What must never happen here

**No corpus file is scored.** RUBRIC v1.0.0 §12 carries three blank signature rows, and no fidelity
result may be produced or circulated until they are filled (M1-WORK-PLAN §1.2). The mechanical
enforcement lands with the step-6 scorer, which is the verb that reads
`spec/harness-config.yaml`'s `rubric.signedDate`; until then the only inputs the pipeline sees are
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

## 6. Definition of done for a change here

Per `CONTRIBUTING.md`, with FS-13's two adaptations: the PR names its `H-*` id (FS-13 contributes no `F-*`
ids, so there is no `spec/features.yaml` entry), and "report coverage" means HRN-table coverage —
every diagnostic comes from `Rendlio.Harness.Pipeline.Hrn`, whose rows are asserted against FS-13's
own table by `tests/Rendlio.Harness.Cli.Tests/HrnTableTests`.

A diff here reaches pdfium and Skia natives, which is row 7 of `docs/DEVELOPMENT.md` §6's
platform-sensitivity checklist, and the pipeline it drives starts a process, which is row 5. Run the
Linux leg:

```bash
pwsh -File tools/linux-gate/linux-gate.ps1 engine
```

**`engine`, and not this project as a scope.** `linux-gate`'s own help offers a single test project
as a valid scope, and for this one it is not: four rows drive the built `rendlio` binary, a
project-scoped run does not build `src/Rendlio.Cli`, and the four fail with
`'/work/src/Rendlio.Cli/bin/Release' does not exist`. Those are not divergences. The reason they
fail loudly rather than skipping is §5's — a skip nobody reads is worse — but a reader following the
script needs to be told which scope answers the question.
