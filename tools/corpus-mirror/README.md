# corpus-mirror — putting the local corpus mirror back

FS-13 §1.1 keeps `corpus/` out of git: the public corpus is real-world workbooks and authored ones,
backed by blob storage with its own regime, and the local tree under `corpus/` is a working mirror.
That is the right call and it has one consequence nobody can work around — **a mirror exists only in
the working copy that last wrote it, and a removed worktree takes it.** The gates FS-13 defines
(`harness validate`, `harness intake`, `harness coverage`) are meaningless without one.

These scripts put it back from what *is* committed. Neither ships anything, neither is referenced
from `src/`, and no gate depends on either.

## 1. `rebuild-poi-batch-1.ps1` — the Apache POI half

`docs/internal/corpus-intake/poi-batch-1.json` records, for each of `PUB-0001`…`PUB-0328`, the
source file name, its SHA-256, its byte length, its §1.4 size class, its `locale`, the canonical URL
and its feature tags. Given the POI checkout at the commit that record pins, that is enough to write
the entries and their sidecars back.

```powershell
pwsh -File tools/corpus-mirror/rebuild-poi-batch-1.ps1 -PoiPath <poi>\test-data\spreadsheet
```

It **verifies rather than trusts**: a source file whose SHA-256 does not match the record is not
copied and is named in the output, and the script exits 1 if anything was missing or mismatched. The
`smoke` flag comes from `gap-batch-2.json`'s `smokeSet`, so the two halves of the mirror agree about
the FS-13 §4.1 set.

**Three** sidecar fields are **re-derived** rather than restored, because the record carries none of
them: `title` (the source file name without its extension), `notes`, and `addedDate` (the
`-AddedDate` parameter, defaulting to the value `poi-batch-1.md` records). No gate reads any of them
— and `addedDate` is a parameter rather than a constant because `harness validate` checks only that
it parses as a date, so a wrong one restamps 328 entries' provenance and still exits 0.

## 2. `flagging-probe.ps1` — what the compat report says about the stretch tags

RUBRIC §8: for a corpus file *f*, every tag in *O(f)* — the tags whose milestone is beyond the
release under test — must appear in the compat report with a status of `approximated`, `unsupported`
or `skipped`, never `rendered` and never absent. This runs `rendlio sheets diagnose --report` over
every entry with a non-M1 tag and reads the `features[]` it produced.

```powershell
dotnet build src/Rendlio.Cli
pwsh -File tools/corpus-mirror/flagging-probe.ps1
```

It is a **measurement, not a gate**, and it is not scoring: `docs/RUBRIC.md` v1.0.0 §12 carries three
blank signature rows and `spec/harness-config.yaml` records `rubric.signedDate: null`, so no fidelity
number may exist. It exits 0 whatever it finds — the finding is the output, and the reading it gave
on 2026-10-30 is `docs/internal/corpus-intake/gap-batch-2.md` §3.1.

`sheets convert` is not available in this build, so a tag the engine only reaches in layout or in the
writer cannot be observed at all and shows as `absent`. That is a statement about the build, not
about the file; the batch summary separates the two.

## 3. The synthetic half is not here

`PUB-0329`…`PUB-0360` are written by their own generator, in `tests/Rendlio.Harness`
(`CorpusBatch`, `CorpusBatchPlans`, `CorpusWorkbookFactory`), through an env-gated test:

```bash
RENDLIO_WRITE_CORPUS=1 dotnet test tests/Rendlio.Harness --filter FullyQualifiedName~CorpusBatchRegeneration
```

It lives there rather than here because it is a byte factory of the same family as
`HostileFileFactory` and `NumFixtures`, and that project deliberately references no engine project —
so what it writes cannot follow the code that reads it.

## 4. Why these are committed

The standing rule from the operator's ruling on question `3365ebdd`: keep-worthy tooling is committed
in the same turn it is built, because git-ignored areas do not survive the pipeline. The first
corpus batch's own mirror is the case in point — it was gone by the time the second batch needed it,
and only the committed record made it recoverable.
