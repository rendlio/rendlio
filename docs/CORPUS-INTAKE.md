# Corpus intake — the operator's procedure

FS-13 §1.5 is the requirement; this file is how it is carried out, and what `harness intake` does
and does not do on your behalf. `docs/FS/FS-13-corpus-oracle-harness.md` wins wherever the two
disagree.

```
dotnet run --project tests/Rendlio.Harness.Cli -- intake
dotnet run --project tests/Rendlio.Harness.Cli -- intake --staging <dir> --report intake.json
```

## 1. What the tool does, and what stays yours

| Step (FS-13 §1.5) | The tool | You |
|---|---|---|
| 1. Permission evidence | Checks that the document a `permissionRef` names exists under `legal/permissions/`, or that a public-licence file carries a URL and an approved SPDX licence. Refuses the file otherwise. | Obtain the permission. Scan it into `legal/permissions/`. |
| 2. Hostile-file screen | Runs `Rendlio.Ooxml`'s guarded parse under the FS-12 §5 **default** limits over the whole package, and rejects anything that trips one. | Decide what happens to a rejected file. |
| 3. Strip nothing | Hashes the bytes before and after the screen and rejects the file if they moved. | Keep the file byte-for-byte as received. Redaction is the contributor's job, done **before** contributing. |
| 4. `meta.yaml` + `harness validate` | Runs the §1.3 rules over the whole tree, and admits nothing from a tree that does not pass. | Author the sidecar. Allocate the id. Tag the features. |
| 5. Queue the oracle export | Lists every admitted id with no baseline under the pinned build. | Run the rig (FS-13 §2). |

**An entry holds one workbook, named `workbook.xlsx` or `workbook.xlsm`.** The macro-enabled spelling
is FS-13 §2.2 rule 2's ("`workbook.xlsm` files are opened with macros force-disabled") and the §Scope
table has `.xlsm` in scope, so a macro-enabled workbook keeps its own extension — renaming it would
leave a package whose content type contradicts its name, which is step 3 broken at the file-name
level. Put **exactly one** of the two in an entry directory: two candidate files and the sidecar's one
`sha256` and one `sizeClass` no longer say which bytes they describe, so `validate` reports `HRN005`
and `intake` refuses the entry before the screen.

**No evidence, no intake — absolute.** Step 1 has no override and no warning form. The tool never
writes into `legal/permissions/`, never edits a workbook, never copies one anywhere, and never
authors a `spec/fixtures/SEC/` fixture. Each of those is a decision, and a tool that made it would be
manufacturing the record that the decision was made.

## 2. Exit codes and what they mean here

FS-13 §4.2, unchanged: `0` every candidate was admitted, `1` at least one was refused or rejected,
`2` nothing was screened — no corpus, no staging tree, no candidate in it, or a configuration that
would not load. A run that judged nothing never exits 0.

## 3. A file that trips a limit

Step 2's screen reports the engine warning code the guard raised (`W8004`, `W8013`, `W8005`, …) and
a recommendation, and the file is **never admitted**. FS-13 §1.5 step 2 gives it two possible fates,
and both are somebody's call:

- **Refuse it.** Nothing further to do; the corpus does not carry it.
- **Keep it as a limits fixture** under `spec/fixtures/SEC/`. That is the FS-12 front's decision, not
  intake's: a SEC fixture is a row in FS-12's Fixtures table, a row in `spec/excel-verdicts.json` and
  a `README.md`, none of which intake is entitled to author. Take the recommendation there.

What must never happen is the third thing — a limit-tripper quietly sitting in the corpus. It would
fail every nightly run for a reason nobody recorded, and it would break the honest-flagging criterion
the scoreboard rests on.

## 4. The operator staging sweep

`harness intake --staging <dir>` triages a directory of files awaiting intake. It is the same five
steps over a different input shape, and it exists because the operator's own files arrive as a folder
rather than as a corpus tree.

The directory carries a **`NOTES.md`** with one block per file. Everything before the first `##` is
preamble and is ignored:

```markdown
Files pulled off the old invoicing box, 2026-08.

## quarterly-invoice-fr.xlsx
origin: ACME SA sample pack, operator's own copy
permissionRef: legal/permissions/2026-10-operator-self.md
publishable: yes
locale: fr-FR
visual: three sheets, fr-FR grouping with NBSP, data bars on column G

## payroll-2025.xlsx
origin: operator's own records
permissionRef: legal/permissions/2026-10-operator-self.md
publishable: no
locale: de-CH
visual: merged header band, negative currency in red
```

- Every key is required except `visual`. `publishable` is exactly `yes` or `no`.
- The shape is closed: an undeclared key is a finding, because a block carrying `publishible: yes`
  would be a file that quietly became a hold.
- One fact per line. A wrapped sentence is a finding rather than a continuation — a reader that
  guessed at continuations would swallow a mistyped key.
- File names are matched **ordinally**, so one staging tree gets one verdict on Windows and on Linux
  alike. A block naming a file that is not there is reported; the usual cause is a rename.
- A heading names its file **relative to the staging root and forward-slashed** —
  `## 2026-Q1/quarterly.xlsx`, never `## 2026-Q1\quarterly.xlsx`. The sweep normalises the names it
  reads off the tree and deliberately does not normalise the ones it reads out of `NOTES.md`, so the
  Windows spelling matches nothing on Windows either: the grammar is one grammar rather than
  whichever one the operator's machine happens to speak. A run that meets it says so twice over —
  the file is reported as un-triaged, and the heading as naming nothing.

### What the sweep concludes

| `publishable` | Outcome |
|---|---|
| `yes` | **corpus-public candidate.** The public tier is published as a separate repository at M5 and must alone satisfy FS-13 §1.7's M1 coverage rule, so only files you may genuinely publish go here. |
| `no` | **confidential hold — parked**, on every machine. A sweep allocates no id and moves no bytes, so there is nothing it can do with a confidential-tier candidate except say where it has to go: FS-13 §1.6's registered store, by hand, per `docs/CORPUS-INTAKE.md`. There is no shortcut for a friendly contributor. Its `permissionRef` is read differently on the registered machine — see §5. |

A hold is still screened. A hostile file is worth knowing about whichever tier it was headed for.

### What the sweep sets aside

Anything that is not an `.xlsx` or `.xlsm` is listed under `setAside` in the report and is never
screened and never scored. That includes the hand-exported **`*.reference.pdf`** companions: they are
human context, and an oracle baseline is something else entirely — FS-13 §2.2 and §2.3 pin one to a
recorded Excel build and an `oracle.json` sidecar, and scoring against anything else is `HRN003`.
A PDF somebody exported by hand has neither and can never be stored or scored as one.

### After a sweep

The report carries what the tool measured — the SHA-256, the §1.4 size class, the locale, the
`source.kind: contributed` and the `permissionRef`. What it cannot supply is the id (you allocate
those), the feature tags (`visual` is prose; the tags are `spec/features.yaml` ids), `title`, `smoke`
and `addedDate` — the harness contains no clock, deliberately, so it cannot date anything. Write the
sidecar, upload the bytes to the blob container, and run `harness validate` and then `harness intake`
over the corpus tree.

## 5. Confidential files

Everything in FS-13 §1.6 applies, and two clauses in it are promises made to a contributor at the
moment they grant permission:

- **KILL clause** — on a kill, every confidential file is destroyed within 30 calendar days (the
  whole registered store: corpus, oracle PDFs, run artefacts — and any blob, when a container
  exists) and the deletion record goes to `legal/deletions/`, unless the contributor re-consents in
  writing to continued retention.
- **Re-consent** — contributors are re-contacted at each milestone gate that materially changes
  usage; first use in competitor benchmarking requires explicit consent.

Mechanically, the harness enforces the isolation on the way out: a `CNF-` id or a `confidential/`
path about to reach a verdict or a report aborts the run under `HRN008`. An intake run over a
checkout that has a confidential entry stops rather than describing it, on every machine. That is
the isolation working.

**Where the confidential tier actually is, since 2026-11-28 (RE-1274).** FS-13 `OPEN-5` is signed off
**for the operator's workstation** and the tier lives in a registered store on it — one rooted
directory outside every checkout, pinned by `spec/harness-config.yaml`'s `confidentialRunner` block.
In plain words, for whoever thinks of sending a workbook: confidential workbooks are kept on one
machine of the maintainer, outside this repository, under the maintainer's own account. Nothing
uploads them anywhere. Three things follow that an operator meets in this
procedure:

- **A `confidential/` directory in a git checkout is never the tier**, on any machine. It is the
  store or it is HRN008 — a checkout is removed, and §1.6's KILL clause needs one known location.
- **A confidential file's `permissionRef` resolves in `<store>/legal/`**, which is the "confidential
  legal store" FS-13 §1.3 rule 4 has always named and which now exists. Off the registered machine
  the reference is checked for presence only, because there is nothing there to resolve it against.
- **On the registered machine the tier is scored, not just held.** `harness validate`, `intake`,
  `coverage`, `oracle-export`, `score`, `pagecount` and `export-benchmarks` read it; the run prints
  one line on stderr saying which world it is in. `run --nightly`, `rebaseline` and `competitors`
  read no store anywhere — a confidential file has no band baseline (FS-13 `OPEN-34`).

What FS-13 §1.6 asks for and this store does not have is not waived: no Azure container, no RBAC to a
managed identity, no access logging, no separate runner, no
confirmation that the disk is encrypted, and no band baseline (FS-13 `OPEN-34`).

## 6. Coverage

`harness coverage` answers FS-13 §1.7's M1 row: every `milestone: M1` feature in
`spec/features.yaml` must be tagged by **at least 3 public-tier corpus files**. The confidential tier
is counted, never as part of the verdict — the scoreboard has to be reproducible from public data.
Off the registered store that count comes from `spec/corpus-confidential-index.yaml`, which is the
only thing a public run can see; on the registered machine it comes from the store's own sidecars and
the index's row count is printed beside it, so an index that has drifted from the tier it describes
shows up in the verdict instead of being resolved silently in favour of one of them.

```
dotnet run --project tests/Rendlio.Harness.Cli -- coverage --report coverage.json
```

Exit 1 on any gap. The gap report is what the corpus-growth work reads to decide which workbooks to
go and find.

**It will not reach exit 0, and you are not looking at a shortfall when it does not.** 41 of the 142
M1 feature ids are out of the corpus's reach: 39 name behaviour no workbook can select — output-side
properties of the render, engine options, the CLI surface, and the two layout consequences
with no markup — and two more are inputs this mirror may not hold, for two different reasons:
`F-PARSE-xlsb-refusal`, because FS-13's §Scope table puts `.xlsb` out, and `F-PARSE-encrypted-detect`,
which is a `spec/fixtures/SEC/` case rather than a corpus one. Every one of the 41 sits at zero
tagged files, not one or two, so none of them is a near miss more workbooks would carry over the
line. That is a tension in §1.7's own wording rather than in the corpus, it is FS-13 `OPEN-18`, filed
for arbitration as `docs/rfc/0004-fs13-m1-coverage-rule.md` — whose Appendix A names all 41 — and the
evidence with the per-feature counts is the unpublished corpus-intake record gap-batch-2 §5. What the report is still good for is the
*other* gaps: a feature a workbook can select and that is under three files is real corpus work.

## 7. Getting the mirror back

`corpus/` is git-ignored (FS-13 §1.1), so a mirror exists only in the working copy that last wrote
it. Both halves come back from what is committed:

```powershell
# The real-world half: 328 entries, re-hashed against the unpublished corpus-intake record poi-batch-1.json.
pwsh -File tools/corpus-mirror/rebuild-poi-batch-1.ps1 -PoiPath <poi-checkout>\test-data\spreadsheet

# The synthetic half: 32 entries, written by their generator.
$env:RENDLIO_WRITE_CORPUS = '1'
dotnet test tests/Rendlio.Harness --filter FullyQualifiedName~CorpusBatchRegeneration
Remove-Item Env:\RENDLIO_WRITE_CORPUS
```

Then `harness validate` and `harness intake` over the tree, which is where you would have started
anyway. `tools/corpus-mirror/README.md` has the rest. The rebuild derives no sidecar field: every
value is a constant of the batch or a field the record states, `addedDate` included, and a record
missing one is an error rather than a guess — raised before the first directory is created, so a
short record leaves you with no mirror rather than part of one.

## 8. Acquiring templates from Excel's New pane

FS-13 §1.7 puts the corpus at ≥ 300 files for M4 (`H-HARN-corpus-300`), and the cheapest hundred
real workbooks anyone can obtain are Microsoft's own: the template gallery behind Excel's **New**
pane is several hundred genuine Excel-written packages spanning budgets, calendars, invoices,
trackers and charts. They are acquired by **an operator driving Excel by hand**, one template at a
time. There is no scraping step and no download script in this procedure and there is not going to
be one: the terms permit *use*, and a crawler is not use.

Everything acquired this way is `publishable: no`. Microsoft's template terms permit use and not
redistribution, so none of these files is public-tier eligible (§4) and every one of them is a
confidential hold (§5). Nothing from the staging directory is ever copied into this repository.

### 8.1 Reserve the rig, before Excel opens

**Do this first.** The rig is a single-user instrument — `docs/ops/oracle-rig.md` §2 rule 3 is
"Nothing steals focus during a run. Hands off the machine while a run executes" — and this session
occupies it by hand for hours. An oracle export that overlaps it is destroyed, whole, and it is a
multi-hour export. So the rig is **reserved before Excel opens and released the moment Excel
closes**, and the reservation is not a note to yourself: it is a real exclusion that stops any rig
run from starting while you hold it.

The reservation is tracker key **RE-1287**. The two commands, the three moves that look like a
release and are not, and the check that the release actually happened are `docs/ops/oracle-rig.md`
§8 — the record you are already reading when you are standing at the rig.

Four things about it belong here, because they are requirements of *this* procedure:

- **Open Excel only once the reservation reports held.** The reservation is taken before anything
  runs against it, so a progress event on RE-1287 is proof the rig is yours; the absence of one is
  not proof of anything.
- **Close the reservation the moment Excel is closed**, before the notes and the sweep and before
  you get up. An unreleased reservation blocks every later rig run — the oracle export of this
  batch and its onboarding included — and nothing is running at that point to notice, so it is
  found later by somebody wondering why nothing dispatches.
- **One session takes one reservation.** RE-1287 is spent when this session ends. A later batch
  files a fresh reservation rather than re-opening a closed key, so this procedure does not rot onto
  a key that stopped meaning anything.
- **Check the run dashboard before you reserve.** It is how you see an export already in progress —
  the reservation protects the rig from the next run, not from the one already going.

### 8.2 Before you start

- **The rig machine, with Excel's UI in en-US.** The gallery is localised; a different UI language
  gives different templates under the same category names, and the batch's `locale` would then
  describe some of its files and not others.
- **A fresh staging directory**, `%USERPROFILE%\datasets\staging\templates-<yyyy-MM-dd>\`. That is
  the repo convention for third-party workbook sets (`tools/zoo-sweep/README.md` §2): outside every
  git checkout, because a worktree is removed under automation and would take the batch with it, and
  outside every cloud-sync root, because FS-13 §2.1 rule 6 keeps sync agents off these paths. One
  directory per batch, named by the date it was acquired, never added to.
- **The permission record.** A confidential file's `permissionRef` resolves in `<store>/legal/` on
  the registered machine (§5), and the sweep refuses a file whose reference names nothing there.
  Write the record first: a dated statement, in the shape `legal/permissions/README.md` asks for, of
  who granted what, over which files, on what terms — for a gallery batch that is the terms position
  itself, stated by the operator and dated. `harness intake` never authors it and neither does any
  script here.

### 8.3 The gallery walk

`File > New`. Browse the category tiles or search by category name, and cover at least:

> Budgets · Calendars · Invoices · Lists · Planners and trackers · Schedules · Business · Personal ·
> Financial management · Logs · Inventories · Charts

**Keep the charts.** Chart *rendering* is M1S, but chart *detection* is committed M1 scope, so a
chart workbook exercises a feature this release is scored on rather than one it is not.

Per template, and in this order:

1. **`Create`.** The template opens as a new unsaved workbook.
2. **`File > Save As` immediately**, as `.xlsx`, into the staging directory, under **the template's
   own name**. Excel appends a `1` — `Simple invoice1.xlsx` — and that is kept: renaming is an edit
   to the record of what was downloaded.
3. **No edits. No cell touched.** Not a click into a cell, not a scroll that moves the selection
   Excel would save. The file's value here is that it is exactly what Excel wrote.
4. **Close it.**

Two things to write down as you go, because nobody can reconstruct them afterwards:

- **A template that fails to download** — note the name and move on. A gap in the gallery is worth
  recording once; chasing it is not.
- **A template branded by a third party** (Vertex42 and the like — batch 3's `Simple Gantt chart1`
  is one). Their terms are not Microsoft's, so the batch's one terms position does not cover them,
  and a note now is the only way anyone knows which files that applies to.

**The target is ≥ 100 distinct templates.** *Distinct* means one save per gallery item: two sizes,
two colourways or two paper formats of one template are one template, not two, and the second adds
a near-duplicate package to a corpus that is measured by what it covers. **Skip the 35 already in
`templates-2026-11-27`** — that batch is staged and its names are in its `PROVENANCE.md`.

### 8.4 `PROVENANCE.md`

One per batch, written into the staging directory, in the shape `templates-2026-11-27/PROVENANCE.md`
already has: the source, the date, the machine, the Excel build (`Application.Build` over COM, or
`File > Account > About Excel`), the terms position, and the list of names with their categories. It
is not the `NOTES.md` the sweep reads and it is not replaced by one — it is the human record of
where a directory full of somebody else's files came from, and it is the thing that stops being
recoverable first.

### 8.5 `NOTES.md`, then the sweep

`NOTES.md` is §4's grammar, one block per workbook. Four of its five keys are the same for every
file of a batch acquired in one sitting, so there is a typing aid for those four:

```powershell
pwsh -File tools/corpus-mirror/new-staging-notes.ps1 `
    -Staging "$env:USERPROFILE\datasets\staging\templates-<yyyy-MM-dd>" `
    -Origin "Microsoft Excel template gallery, saved through the New pane by the operator" `
    -PermissionRef '<the record you wrote in §8.2>' `
    -Locale en-US -Publishable no
```

It writes one block per staged workbook with `visual` **empty**, and it decides nothing: **review
every block and write every `visual` line by hand** before sweeping. `visual` is what a person saw
in the workbook and no tool can supply it. `tools/corpus-mirror/README.md` §6 has the refusals.

Then the sweep, on the registered machine:

```powershell
dotnet run --project tests/Rendlio.Harness.Cli -- intake `
    --staging "$env:USERPROFILE\datasets\staging\templates-<yyyy-MM-dd>" `
    --report <store>/runs/intake/templates-<yyyy-MM-dd>.staging.json
```

What a good run looks like, and it is **not** exit 0:

- Every workbook is screened and every one lands at tier `confidential-hold`, `verdict: refuse`,
  `step: 1.6` — which is §4's table working, not a fault. A hold is parked by definition: a sweep
  allocates no id and moves no bytes, so `refuse` is the only thing it can say about a file whose
  destination is the store. **The run therefore exits 1**, because exit 0 means every candidate was
  admitted (§2), and a batch of holds admits none. Read the rows, not the exit code.
- **Zero un-triaged files and zero headings naming nothing.** Those two are the real failures here,
  and they are each other's mirror: both come from a rename between writing the notes and running
  the sweep.
- **Any `reject` is an FS-12 §5 limit tripped**, carries its warning code, and is triaged per §3 —
  refused or kept as a limits fixture. It is never admitted and never quietly left in the batch.
- `PROVENANCE.md` appears under `setAside`. That is correct: it is not a workbook.

Record the sweep's counts — files, holds, rejects by code, set-aside — in
the unpublished corpus-intake record templates-batch-4-staging. **Titles and counts only**: no path, no
hash, nothing that would put a confidential file's contents or location into a committed file.

Onboarding the batch — allocating `CNF-` ids, writing sidecars, the oracle export and the scoring —
is not part of this procedure. It happens on the registered machine, by hand, per §5.
