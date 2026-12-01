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
source file name, its SHA-256, its byte length, its §1.4 size class, its `locale`, the canonical URL,
its feature tags, its `title` and its `notes`, and at batch level the one `addedDate` every sidecar
of the batch carries. Given the POI checkout at the commit that record pins, that is enough to write
the entries and their sidecars back.

```powershell
pwsh -File tools/corpus-mirror/rebuild-poi-batch-1.ps1 -PoiPath <poi>\test-data\spreadsheet
```

It **verifies rather than trusts**: a source file whose SHA-256 does not match the record is not
copied and is named in the output, and the script exits 1 if anything was missing or mismatched. The
`smoke` flag comes from `gap-batch-2.json`'s `smokeSet`, so the two halves of the mirror agree about
the FS-13 §4.1 set.

**No sidecar field is re-derived.** Every value is a constant of the batch (`source.kind`, `licence`,
`permissionRef`) or a field read out of the record, and a record missing one is an error rather than
a guess. `title`, `notes` and `addedDate` were the three that were not: RE-668 rebuilt all 328
entries with `title` taken off the source file name, `notes` composed in the script, and `addedDate`
supplied as a parameter. `addedDate` is why it mattered — `harness validate` checks only that the
value parses as a date, so a wrong one restamps 328 entries' provenance and still exits 0, and
nothing downstream would catch it. All three are now record fields, `addedDate` at batch level where
`gap-batch-2.json` already keeps it, and the script takes no parameter that could override any of
them.

That error comes before the mirror does. The record is read whole — every entry, every field — before
the first directory is created, so a record with a gap in it **stops** a rebuild rather than
interrupting one: nothing is written, and there is no part-built tree to reason about under a root
git cannot show you. It matters more than it sounds. Read entry by entry, a gap on the second of 328
leaves the first one complete on disk, and a field first read while composing the sidecar leaves an
entry directory holding a workbook and no `meta.yaml` — while the throw skips the closing
`corpus: N of M entries written` line, so the run never says how far it got.

## 2. `flagging-probe.ps1` — what the compat report says about the stretch tags

RUBRIC §8 has two requirements and this probe measures one of them.

**Measured** — §8's first sentence: for a corpus file *f*, every tag in *O(f)* — the tags whose
milestone is beyond the release under test — must appear in the compat report with a status of
`approximated`, `unsupported` or `skipped`, never `rendered` and never absent. This runs
`rendlio sheets diagnose --report` over every entry with a non-M1 tag and reads the `features[]` it
produced.

**Not measured** — §8's second sentence: in the `ofl-only` profile every substituted font must
additionally appear in `fonts.substitutions`. That needs a render, and this probe runs `diagnose`,
which writes no document (FS-10 §3). Nine of the honest-flagging population's workbooks default to
Aptos precisely to exercise it.

> **That sentence used to end "and `sheets convert` has no layout stage and no output stage in this
> build", which stopped being true and was not noticed (RE-886).** `convert` paginates and emits PDF
> and PNG today — `tests/Rendlio.Cli.Tests/CliPagesFixtureTests` runs it over committed workbooks and
> reads the documents back — so the blocker is no longer the command. **Re-running this probe over
> `convert` is now work somebody can do**, and it is the only way §8's second sentence gets measured
> at all.

```powershell
dotnet build src/Rendlio.Cli
pwsh -File tools/corpus-mirror/flagging-probe.ps1
```

It is a **measurement, not a gate**, and it is not scoring: a fidelity number comes out of
`harness score`, which still refuses every corpus file — RUBRIC §12 was signed on 2026-11-27
(RE-1144) and the oracle build pinned the same day (RE-1143), so the refusal is now FS-13 §2.5's
font-profile lock, `ms-fonts` being unregistered — and this probe produces nothing of the kind
either way. It exits 0 whatever it finds — the
finding is the output, and the reading it gave on 2026-10-30 is
`docs/internal/corpus-intake/gap-batch-2.md` §3.1.

The same missing render is why an **absent** tag is two findings, and the report says which. An
`absence` of `unreferenced` means no front references the id anywhere in `src/`, so nothing detects
the construct and no stage of any build would report it — a gap against "no silent approximation".
An `absence` of `unreported` means a front does reference it and `diagnose` did not reach that stage:
`F-LAY-bw-draft` is the standing example, emitted `approximated` by `Rendlio.Layout`'s
`PageSetupResolver`. The first is about the product, the second about this measurement, and reading
them as one overstates the product's silence. Both still fail §8, which asks for the entry and does
not care why it is missing.

`docs/internal/corpus-intake/gap-batch-2-flagging.json` is the 2026-10-30 reading and is
`schemaVersion` 1, which has neither the `absence` split nor the `measured`/`notMeasured` fields; a
run today writes `schemaVersion` 2.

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
