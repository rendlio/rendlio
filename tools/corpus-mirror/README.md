# corpus-mirror — putting the local corpus mirror back

FS-13 §1.1 keeps `corpus/` out of git: the public corpus is real-world workbooks and authored ones,
and the local tree under `corpus/` is a working mirror.
That is the right call and it has one consequence nobody can work around — **a mirror exists only in
the working copy that last wrote it, and a removed worktree takes it.** The gates FS-13 defines
(`harness validate`, `harness intake`, `harness coverage`) are meaningless without one.

**To have it back, `tools/real-workbooks/fetch.ps1` is enough for 345 of the 360**: they, their records and Excel's PDFs
of them are one file (RE-1910). It goes without fifteen of Apache POI's, because of the rights of others or because they
are about private people (RE-1936). The scripts here make all of them again from where they come from and from what *is*
committed. Neither ships anything, neither is referenced from `src/`, and no gate depends on either.

## 0. `picture-transform-census.ps1` — how often a real file transforms a picture

Counts, per `xdr:pic` in a directory of workbooks, the constructs FS-03 §14.1 states a rule for and
the ones it does not: `@rot`, `@flipH`/`@flipV`, `a:srcRect`, `a:tile`, a stated `a:fillRect`,
`a:alphaModFix`, the recolour effects, `a:duotone`, `cNvPr/@hidden`, `clientData/@fPrintsWithSheet`,
the anchor kind, and whether the picture is inside a group.

```powershell
pwsh -File tools/corpus-mirror/picture-transform-census.ps1 -Path <a directory> -Detail
```

**Markup only.** It opens no Excel and renders nothing, so what it produces is a fact about the
files — "how many pictures state this attribute" — and never evidence of what Excel draws. That half
is the rig's (FS-13 §2) and lives in `tools/oracle-probe/fs03-pictures.ps1`. `-Detail` prints one
row per picture that carries anything, so a summary count can be traced to the file and the shape
name it came from; the machine-readable census lands in
`artifacts/corpus-mirror/picture-transform-census.json`.

It exists because a rule nobody's files exercise and a rule one file in six exercises are different
priorities, and RE-1241 needed the number to decide a follow-up's tier rather than to guess it. Over
the 35 staged Microsoft templates it found 150 anchored pictures in 15 workbooks, 22 of them
carrying a construct FS-03 §14 stated no rule for, across 6 workbooks — the counts are §8 of
the unpublished oracle-probe record FS-03-pictures.

## 1. `rebuild-poi-batch-1.ps1` — the Apache POI half

[`records/poi-batch-1.json`](records/poi-batch-1.json) records, for each of `PUB-0001`…`PUB-0328`, the
source file name, its SHA-256, its byte length, its §1.4 size class, its `locale`, the canonical URL,
its feature tags, its `title` and its `notes`, and at batch level the one `addedDate` every sidecar
of the batch carries. Given the POI checkout at the commit that record pins, that is enough to write
the entries and their sidecars back.

```powershell
pwsh -File tools/corpus-mirror/rebuild-poi-batch-1.ps1 -PoiPath <poi>\test-data\spreadsheet
```

It **verifies rather than trusts**: a source file whose SHA-256 does not match the record is not
copied and is named in the output, and the script exits 1 if anything was missing or mismatched. The
`smoke` flag comes from [`records/gap-batch-2.json`](records/gap-batch-2.json)'s `smokeSet`, so the two halves of the mirror agree about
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
additionally appear in `fonts.substitutions`. This probe runs `diagnose` with the bundled fonts alone,
not under that profile, so no run of it says anything about that sentence either way. Nine of the honest-flagging
population's workbooks default to Aptos precisely to exercise it, and the POI half holds a tenth
(`PUB-0265`, measured 2026-09-15 off font id 0 and the theme's minor latin face — the **only** one of
the 328).

> **The blocker on that sentence has moved twice and is now the profile.** It was written as
> "`sheets convert` has no layout stage and no output stage in this build", which stopped being true
> and was not noticed (RE-886, corrected by RE-1157): `convert` paginates and emits PDF and PNG
> today. It was then read as the population — on the belief that the nine authored workbooks were
> unrecoverable — which §3 of this file disproves in six lines. **Both halves rebuild, all ten files
> are reachable, and a `convert` run over the ten (RE-1296) reports `fonts.substitutions` on every
> one.** What is left is that §8's sentence is conditioned on the `ofl-only` profile: `sheets
> convert` has no font-profile selector (FS-10 §2 lists `--fonts-dir` and `--use-system-fonts` and
> nothing else), and that profile's 32 faces live in no checkout — `spec/font-profiles/ofl-only/fonts.lock.json`
> locks them, 51 MB, fetched by `tools/font-profiles/fetch.ps1` into a git-ignored `fonts/ofl-only/`
> (ADR-014). Since 1 January 2027 (RE-1479) a `diagnose` names the substituted fonts as a conversion does,
> so this probe needs no other mode for §8's second sentence, only a way to select the profile.

```powershell
dotnet build src/Rendlio.Cli
pwsh -File tools/corpus-mirror/flagging-probe.ps1
```

It is a **measurement, not a gate**, and it is not scoring: a fidelity number comes out of
`harness score`, and this probe produces nothing of the kind. It exits 0 whatever it finds — the
finding is the output, and every reading it has given is in
the unpublished corpus-intake record gap-batch-2 §3.1:

| Reading | Population | Artifact | Result |
| --- | --- | --- | ---: |
| 2026-08-30 | all 360 entries | `gap-batch-2-flagging.json` (`schemaVersion` 1) | 61 of 145 |
| 2026-09-15 | the 328 POI entries alone | superseded in place by the row below it | 65 of 123 |
| 2026-09-15 | all 360 entries, both halves rebuilt | superseded in place by the row below it | 79 of 140 |
| 2026-09-16 | the 328 POI entries alone | superseded in place by the row below it | 70 of 122 |
| 2026-09-16 | all 360 entries, both halves rebuilt | superseded in place by the row below it | 83 of 138 |
| 2026-10-10 | the 328 POI entries alone | superseded in place by the row below it | 72 of 118 |
| 2026-10-10 | all 360 entries, both halves rebuilt | superseded in place by the row below it | 85 of 134 |
| 2026-10-11 | the 328 POI entries alone | `poi-batch-1-flagging.json` (`schemaVersion` 2) | 82 of 118 |
| 2026-10-11 | all 360 entries, both halves rebuilt | `mirror-360-flagging.json` (`schemaVersion` 2) | **94 of 132** |

The last is the current one and the one above it is its POI half taken separately — row for row
identical, which is what a run over the whole mirror and a run over one half of it should be. §3.1
attributes every file of the movement between the first and the last.

**Both `schemaVersion` 2 artifacts were re-emitted on 2026-09-16 from the probe as it now stands**,
each over a mirror rebuilt from this repository and verified entry by entry against the batch records,
and **neither reading moved**: 79 of 140 and 65 of 123 again, with zero pass flips on either half.
What did move is the population. `F-SEC-image-guard` was promoted from M1S to M1 while this branch was
in review (RE-1233), and *O(f)* is every sidecar tag whose milestone is not M1, so the id and its
**21 file-tag pairs** left both artifacts: 402 pairs to **381** on the whole mirror, 369 to **348** on
the POI half, and `absentUnreferenced` 21 to **0** on each. Every other id, status, count and pass
flag is byte-equal across the promotion.

**Later the same day a second promotion moved the readings themselves, by the same mechanism**
(RE-1244, FS-05 §3.1's two clustered bar families over the §4 pipeline). Nine ids went M1S → M1 —
`F-CHT-column-clustered`, `-bar-clustered`, `-axis-value`, `-axis-category`, `-axis-numfmt`,
`-gridlines`, `-legend`, `-title`, `-series-colors` — and **166 file-tag pairs across 29 files** left
*O(f)* with them: 381 pairs to **215** on the whole mirror, 348 to **191** on the POI half,
`absentUnreported` 103 to **63** and 100 to **60**. Both artifacts were re-taken over rebuilt,
SHA-256-verified mirrors rather than edited, and again **not one pair that stayed changed its
verdict**. The numerator moved because the tags six files were failing on are the ones that left, and
the denominator because two files' *O(f)* went empty (`PUB-0147`, `PUB-0352`) — gap-batch-2.md §3.1
names all eight. A `diagnose`-only probe saw nothing of the rendering that earned the promotion:
that verb ran no LAYOUT stage then, so the charts front's new occurrences reached `convert` and not this
measurement.

**A third promotion, 2026-10-10, by the same mechanism** (RE-1163, FS-05 §3.2's line family with
§8's markers). `F-CHT-line` and `F-CHT-markers` went M1S → M1, and **24 file-tag pairs across 16
files** left *O(f)* with them: 215 pairs to **191** on the whole mirror, 191 to **169** on the POI half,
`absentUnreported` 63 to **55** and 60 to **52**. Both artifacts were re-taken over rebuilt mirrors —
328 of 328 POI entries SHA-256-verified, the synthetic 32 written back with `gap-batch-2.json`
unchanged — and **not one pair that stayed changed its verdict**. Four files' *O(f)* went empty
(`PUB-0114`, `PUB-0168`, `PUB-0237`, `PUB-0270`) and three crossed the pass line (`PUB-0002`,
`PUB-0246`, `PUB-0247`); gap-batch-2.md §3.1 names them.

**On 2026-10-11 both artifacts were re-taken again (RE-1253), and this time the readings moved as
well as the population — for two different reasons.** RE-1253's raster transcode took
`F-IMG-transcode` from M1S to M1, so its **2 file-tag pairs** left *O(f)* — 191 pairs to **189** on
the whole mirror, the POI half's 169 untouched — and two files left the population with it:
`PUB-0353`, whose *O(f)* was that id alone, and `PUB-0358`, whose *O(f)* the third promotion had
narrowed to it. Separately, RE-1458 reached `main` after the 2026-10-10 re-take was measured and gave
`diagnose` FS-03 §5's print-settings classification, so `F-LAY-headings`, `F-LAY-hf-path` and
`F-LAY-bw-draft` are reported now on all **12** of the file-tag pairs the earlier artifacts recorded
absent: **11 files crossed the pass line**, ten on the POI half and `PUB-0356` on the synthetic one,
and `absentUnreported` fell 55 to **43** and 52 to **41**. Outside those twelve pairs every id,
status, count and pass flag is byte-equal across the re-take, and the two runs agree row for row on
the POI entries. Both mirrors were rebuilt from this repository and verified entry by entry — 360 of
360 against the two batch records. gap-batch-2.md §3.1 names every file.

**A later promotion, by the same mechanism, is newer than both artifacts** (RE-1163, FS-05 §3.4's
area family). `F-CHT-area` went M1S → M1, so its **2 file-tag pairs** — `PUB-0246` and `PUB-0247`,
both POI entries, both already passing at `unsupported` — are in no *O(f)* any more, and
`PUB-0247`'s is empty; the two artifacts were taken before it and still hold the pairs.

**So are the promotions of 2026-12-30** (RE-1263, RE-1933): the pie and scatter charts, pictures
(`F-PDF-images`) and the links of cells (`F-PARSE-hyperlinks`), which are drawn, and among those no corpus
file carries, shapes, text boxes, connectors, groups and `F-SEC-hyperlink-scheme`. What the artifacts say of
them was true on the day they were taken. The reading of today's engine is `harness score`, which runs
`convert` and prints the line `honest flagging`: 93 of 95 files on that day, after 80 of 119 before it.
**So is the one of 2026-12-31** (RE-1908): printed row numbers and column letters, `F-LAY-headings`, went M4 → M1.
Its **9 file-tag pairs**, `unsupported` in both artifacts, were true on the day they were taken; `convert` and
`diagnose` do not report the id as missing any more.
**And the one of the evening of that day** (RE-1944): justified and distributed text, `F-LAY-halign-justify`, went
M4 → M1. The artifacts hold its pairs as absent, because `diagnose` lays nothing out; `convert` reports it `rendered`.

**Since 1 January 2027 a `diagnose` is a conversion that writes no document** (RE-1479, FS-09 §5), so this probe
hears every stage. Run over all 360 entries on that day it reads **55 of 55**, and no tag is absent; both artifacts
are older than that.

The dates in the table are the dates the *readings* were
taken; the artifacts on disk are reproducible from this tree today.

An **absent** tag is two findings, and the report says which. An
`absence` of `unreferenced` means no front references the id anywhere in `src/`, so nothing detects
the construct and no stage of any build would report it — a gap against "no silent approximation".
An `absence` of `unreported` means a front does reference it and the run did not report it. In both
artifacts that is a stage `diagnose` did not run on their day: `F-LAY-halign-justify` was the standing
example until it was built, emitted `approximated` by `Rendlio.Layout`'s cell-content pass at LAYOUT. It was
`F-LAY-bw-draft` until RE-1458 gave `diagnose` the print-settings classification that reports that id (the 2026-10-11
re-take above). There the first is about the product, the second about the measurement, and reading
them as one overstates the product's silence. In a run of today both are about the product, because a
`diagnose` runs every stage. Both fail §8, which asks for the entry and does not care why it is missing.

**`unreported` is a claim about a stage nobody had run, and RE-1296 ran it.** Driving `convert` over
every carrier of every always-absent id (`absence-convert-crosscheck.json`) confirms the class on
five ids and breaks it on two: `F-CHT-stacked` has a real `report.Add` front and is reported by
neither mode, and `F-PDF-images` is classified `unreported` on the strength of its constant appearing
**inside a `NotSupportedException` message** — this classifier matches `Features.*` textually, and a
string literal is not a front.

**The two breakages are different findings and only one of them is this tool's.** `F-PDF-images`'s
**21 file-tag pairs** are the classifier being wrong, and they are the ones filed on the wrong side of
the line the split exists to draw — **RE-1350**; until it is fixed, read an `unreported` here as "some
file under `src/` mentions the id", which is weaker than what the word says. `F-CHT-stacked`'s 2 are
**not** a classification error: the id has a real emit site at `src/Rendlio.Charts/ChartParts.cs:233`,
so `unreported` is the defensible word for it, and what the render's silence exposes is a product gap
in the charts front (**RE-1267**, via §3.1's chartsheet census). Acting on 23 would move
`F-CHT-stacked` to `unreferenced`, which its emit site makes false. Both chart sheets have their entries since
RE-1933, in `convert` and in `diagnose`.

The unpublished corpus-intake record gap-batch-2-flagging.json is the 2026-08-30 reading and is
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

## 5. `metafile-census.ps1` — which files carry a metafile, and what is inside it

RE-1227 asked whether EMF/EMF+/WMF could ever reach the IR, and the half of that question nobody
could answer from the tree was the empirical half: *how often does a real workbook carry one, and
which records does it use?* This script is that measurement, kept so the next person to ask does not
rebuild it.

```powershell
pwsh -File tools/corpus-mirror/metafile-census.ps1                               # corpus/, when a mirror exists
pwsh -File tools/corpus-mirror/metafile-census.ps1 -Root <dir> -Json <out.json>  # any tree of workbooks
```

It walks every `*.xlsx`/`*.xlsm` under `-Root` (and any bare `*.emf`/`*.wmf`), finds each part whose
declared content type — or, failing that, extension — makes it a metafile, and **opens it**. That is
the deliberate difference from the engine: FS-01 §2.1 classifies a media part from its declaration
and opens nothing, which is what makes an EMF a safe payload to commit. This is a research
instrument, nothing under `src/` calls it, and no gate depends on it.

Three record vocabularies come out separately, because they are three formats:

| format | enumeration | record types |
|---|---|---|
| EMF | [MS-EMF] §2.1.1 `RecordType` (`EMR_*`) | 119 |
| WMF | [MS-WMF] §2.1.1.1 `RecordType` (`META_*`) | 70 |
| EMF+ | [MS-EMFPLUS] §2.1.1.1 `RecordType` | 58 |

**EMF+ is not a third extension.** It rides inside an EMF, in `EMR_COMMENT` records whose data opens
with `EMR_COMMENT_EMFPLUS` (`0x2B464D45`), so one `.emf` part can carry two disjoint record streams
and a census that walked only the outer one would report a file full of `EMR_COMMENT` and conclude it
draws nothing. Both are walked. An id the tables do not know is reported as `EMR_0x…` rather than
dropped: a census whose unknowns vanish cannot tell "nothing exotic here" from "this script cannot
see it".

**The three name tables were scraped, not typed.** A hand-transcribed table of 247 constants is an
oracle nothing checks, so each was extracted from its own specification page and the extraction is in
the script's header beside the table it produced. To re-take one:

```powershell
$h = (Invoke-WebRequest 'https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-emf/1eec80ba-799b-4784-a9ac-91597d590ae1' -UseBasicParsing).Content
[regex]::Matches(($h -replace '<[^>]+>',"`n"), '(EMR_[A-Z0-9_]+)[\s\S]{0,120}?0x([0-9A-Fa-f]{8})') | ForEach-Object { $_.Groups[1].Value }
```

**A malformed length ends a stream, not the run.** Every length in a metafile is supplied by the
file — `nSize`, `EMR_COMMENT`'s `DataSize`, EMF+ `Size`, WMF `RecordSize` — and so is the uncompressed
size a package's central directory declares for the part itself. Each is validated where it is read,
and a bound computed from one is computed in `[long]` and cast once *after* the clamp: an `[int]`
cast on an out-of-range length throws, `$ErrorActionPreference = 'Stop'` makes that terminating, and
a census that dies on file 200 of 360 has measured nothing. A length that does not fit is reported —
`notes` on the part, `unreadable` on the file — and the walk stops there. `-MaxPartBytes` (default
64 MiB) bounds every allocation sized from a declared length, so a part declaring 4 GB is read up to
the cap and reports its own census as partial. Both casts that posture turns on are probed: a
48-byte EMF whose `EMR_COMMENT` declares `DataSize 0xFFFFFFF0`, and a workbook whose central
directory declares `0xFFFFFF00` bytes for a ten-byte part. RE-1227's record has the readings.

**And those probes are a test rather than the memory of one.**
`tests/Rendlio.Harness/MetafileCensusTests` writes both malformed parts — beside a well-formed EMF
carrying an EMF+ stream, a placeable WMF, and a record type above `Int32.MaxValue` — walks the tree
with this script, and holds it to what was written. Against the instrument as first committed every
row of that class reds, and it reds on the thing that matters: exit 1, no census written, the whole
population lost to one part. The same file is where the three vocabulary sizes tabled above stop
being numbers nobody reads — they are held against the live tables, against this README, and against
FS-01 §2.1's sentence, which states them a third time.

It is a **measurement, not a gate**: it exits 0 whatever it finds, and it exits 0 saying so when
`-Root` does not exist, because FS-13 §1.1 keeps `corpus/` out of git and an absent mirror is a fact
about the checkout rather than a finding about the population. The reading RE-1227 took, and the
decision it fed, are in that change's record.

## 6. `new-staging-notes.ps1` — the `NOTES.md` skeleton for a staging batch

`harness intake --staging <dir>` reads a `NOTES.md` whose grammar is `docs/CORPUS-INTAKE.md` §4:
one `## <file>` block per staged workbook, five keys, one fact per line, headings naming their files
relative to the staging root and forward-slashed. For a batch acquired in one sitting — the Excel
template gallery walk of `docs/CORPUS-INTAKE.md` §8 is the case that prompted this — four of the
five keys are the same on every block, and typing a hundred of them by hand is how a typo gets into
a `permissionRef`.

```powershell
pwsh -File tools/corpus-mirror/new-staging-notes.ps1 `
    -Staging "$env:USERPROFILE\datasets\staging\templates-2026-12-02" `
    -Origin "Microsoft Excel template gallery, saved through the New pane by the operator" `
    -PermissionRef '2026-11-microsoft-template-terms.md' `
    -Locale en-US -Publishable no
```

**It is a typing aid, and the operator is the author.** It fills in the four constants, writes
`visual:` **empty** on every block, and prints the block count. It allocates no id, opens no
workbook, copies no bytes and authors no permission evidence — the operator reviews every block and
writes every `visual` line before the sweep is run. `visual` is what a person saw in the workbook,
which is exactly the field a tool has nothing to say about.

**The sweep is the check that the skeleton parses.** Nothing here asserts that its own output is
readable; `StagingNotes` is the reader, and a run that produced 100 blocks and 100 rows is the
evidence. That is also why this script matches the reader rather than approximating it: it
enumerates recursively, names files relative to the staging root and forward-slashed, orders them
**ordinally** — `IntakeProcedure.OverStaging` orders the tree it walks the same way, and ordinal is
what keeps one staging tree to one verdict on Windows and on Linux alike — and matches `.xlsx` and
`.xlsm` case-insensitively, as `IsWorkbook` matches them. Anything else in the directory gets no
block, because the sweep sets those aside unscreened and a block naming a `PROVENANCE.md` would be a
note about a file that is not a candidate.

It refuses rather than guesses, five times, and each refusal is a decision it declines to make:

| Refusal | Why it is not a default |
|---|---|
| `-Staging` names no directory | There is nothing to enumerate, and a skeleton over a guessed root is worse than none. |
| A `NOTES.md` is already there | Its `visual` lines are hand-written and exist in one copy. An overwrite destroys the only part of the file a tool cannot reproduce. |
| `-PermissionRef` names no file | `docs/CORPUS-INTAKE.md` §1 — no evidence, no intake, no override. Hearing it now costs nothing; hearing it from the sweep costs a hundred hand-written `visual` lines. |
| No `.xlsx`/`.xlsm` under `-Staging` | A `NOTES.md` with no block is a file the sweep reports as holding nothing triaged, so a staging mistake would be turned into a triage finding. |
| `-Origin`, `-PermissionRef` or `-Locale` carries a line break | The grammar is one fact per line, and a wrapped value writes a file that cannot parse. |

**Where `-PermissionRef` is resolved is the sweep's own rule, mirrored.** A `publishable: no` batch
resolves inside the confidential legal store (`<store>/legal/`) on the machine
`spec/harness-config.yaml` registers, and everything else resolves inside this repository — which is
what `IntakeProcedure` does with the same two cases. Off the registered machine there is no store to
look in and the repo root is the answer on both sides, there too. The store root is read out of that
committed pin rather than written down here: **no path of the operator's machine is in this script**,
and the staging root is always an argument.

No network, no clock, no randomness, and **no native command is invoked at all** — the extension
filter is a comparison rather than a pattern, so there is no argument for a shell to glob
(`docs/DEVELOPMENT.md` §6 checklist row 8). The gate for that row parses only the scripts a
workflow runs, and no workflow runs this one, so the rule is kept here as a convention rather than
enforced. Nothing under `src/` calls it and no gate depends on it.
