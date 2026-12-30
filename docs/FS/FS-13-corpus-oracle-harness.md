# FS-13 — Corpus, Oracle & Differential Harness

## Purpose

This module specifies the test corpus (taxonomy, metadata, intake, target counts), the Excel oracle rig that produces ground-truth PDFs from desktop Excel, and the differential pipeline that scores every Rendlio Sheets output against its oracle and emits a machine-readable `score.json` per file. It also specifies how those scores gate CI merges, feed the public fidelity scoreboard, and drive competitor benchmark runs. Severity thresholds and verdict bands are NOT defined here — they are defined normatively in `docs/RUBRIC.md` (URS COR-20); this module defines how every quantity referenced by the rubric is measured.

## Scope

| Item | In scope | Milestone |
|---|---|---|
| Fixture layout under `spec/fixtures/<AREA>/` (per FS-00 testing conventions) | Referenced, not redefined | M1 |
| Corpus taxonomy: blob containers `corpus-public` / `corpus-confidential`, sidecar `meta.yaml` | Yes | M1 |
| Corpus target ≥100 files, per-feature coverage ≥3 files per M1 feature ID | Yes | M1 |
| Excel oracle rig (licensed local Windows machine, `ExportAsFixedFormat` runner, build-versioned baselines, re-baseline policy) | Yes | M1 |
| Dual candidate font profiles (ms-fonts, ofl-only) captured and published (URS ENG-22) | Yes | M1 |
| Differential pipeline (rasterise, SSIM, region analysis, text-layer diff, `score.json`) | Yes | M1 |
| Nightly corpus CI run gating merges; PR-time fixture + smoke gate | Yes | M1 |
| Local fidelity battery (§1.8): a fourth population of local third-party or private workbook directories — no `meta.yaml`, no id in any artefact, aggregate-only output, never a corpus tier | Yes | M1 |
| Scoreboard data flow `score.json` → `data/benchmarks/` → site build (URS WEB-05) | Yes | M2 |
| Competitor benchmark adapters, version pinning, legal pre-clearance (URS COR-30 / GOV-03) | Yes | M2 |
| Corpus growth ≥300 files; confidential corpus onboarding at volume; chart certification runs | Yes | M4 |
| Corpus growth ≥1,000 files; CJK/RTL corpus expansion | Yes | M5 |
| Rendering features themselves | No — FS-01…FS-12 | — |
| Severity thresholds, verdict bands, gate arithmetic | No — `docs/RUBRIC.md` | — |
| `.xls` / `.xlsb` corpus files, macro-execution fixtures | No | OUT |

---

## 1. Corpus taxonomy

### 1.1 Three tiers

| Tier | Location | Contents | Redistributable | Storage |
|---|---|---|---|---|
| Unit fixtures | `spec/fixtures/<AREA>/<fixture-name>/` | Hand-built minimal workbooks, one per behaviour: `input.xlsx` + `expected.ir.json` and/or expected assertions + `README.md` (FS-00 convention). Every feature ID has ≥1 fixture. | Yes (authored by us) | Git repo |
| Public corpus | Azure Blob container `corpus-public`, prefix `<id>/` (never in git) | Real-world-shaped workbooks: (a) synthetic files we author, (b) files under a public licence permitting redistribution, (c) files explicitly contributed with written permission on record. | Yes — published as a separate repository at M5, not before | Blob storage; local working copy under `corpus/` is git-ignored |
| Confidential corpus | Azure Blob container `corpus-confidential` (never in git) | Permissioned private user/partner files. | No | Separate container, separate access (§1.6) |

Fixtures are the unit-level oracle (golden IR JSON comparison). The corpus is the system-level oracle (Excel visual diff). A file may exist in only one tier; no duplication.

**There is a fourth population, and it is not a tier — §1.8.** The heading above and the
one-artefact-one-tier rule beside it are unchanged and stay true: the local fidelity battery reads
directories of third-party or private workbooks that are never corpus files, carry no `meta.yaml` and
have no id anywhere, so nothing in it is in a tier to be duplicated out of. It is named here because
a reader who learns this section's taxonomy and stops has no way to find out that the battery exists
at all.

**Amended 2026-11-28 (RE-1274, on the operator ruling recorded against RE-1156): the Confidential
row's Location and Storage are the registered store, and the container is future.** `OPEN-5` asked
for storage hardening to be signed off before the first confidential file is accepted, and it is
signed off **for the operator's workstation and for nothing else** — the machine `docs/ops/oracle-rig.md`
§1 already registers as the rig, over which no cloud-sync client runs (§2.1's rule 6; rule 5's disk
encryption has not been confirmed there). So the confidential tier's Location reads "the registered confidential
store — one rooted directory outside every checkout, on the machine `spec/harness-config.yaml`'s
`confidentialRunner` pins", its Storage reads "that machine's file system; access is the operator's
own Windows profile", and the Azure container `corpus-confidential`, the RBAC restriction to a
managed identity and the access logging **stay future and are recorded as NOT MET rather than
waived** — `docs/CORPUS-INTAKE.md` §5 is the list. Everything else about the row is
unchanged: the contents are still permissioned private user/partner files, they are still not
redistributable, and the tier is still never in git.

### 1.2 Directory layout

```
corpus/                       # LOCAL, git-ignored, never committed — the working mirror of the two
                              # blob containers, and the probe tier below, which mirrors nothing
  public/
    PUB-0001/
      workbook.xlsx           # or workbook.xlsm for a macro-enabled workbook (§2.2 rule 2);
      meta.yaml               # exactly one of the two, never both — one sha256, one sizeClass
    PUB-0002/
      workbook.xlsm
      meta.yaml
    PUB-0003/
      ...
  probe/                      # THE PROBE TIER — oracle-probe INPUTS, one directory per FS module
                              # (probe/FS-02/…). Local only: never uploaded to either container,
                              # never scored, and outside §1.1's three corpus tiers, which are the
                              # taxonomy of corpus FILES. A probe input is a workbook authored to
                              # ask desktop Excel a question an open decision leaves unanswered,
                              # so it must assert nothing — which is also why it cannot live under
                              # spec/fixtures/ — and it carries no meta.yaml and no §1.1 row.
                              # §1.1's one-artefact-one-tier rule still binds: a workbook is a
                              # fixture or a probe input, never both. What IS committed for one is
                              # its generator, the SHA-256 of the bytes and the load verdict Excel
                              # gave them, in the unpublished oracle-probe records — never the workbook.
spec/
  corpus-baseline.json        # per-file band baseline used by the nightly gate (§4.2) — committed.
                              # One row per (fileId, profile), each carrying the rubricVersion the
                              # band was measured under and the CRITICAL count behind it; §4.2 rule
                              # 2's key is all three of file, profile and rubric version.
  corpus-waivers.yaml         # recorded regression waivers (§4.2) — committed
  merge-freeze.json           # §4.2 rule 3's freeze state — committed. Written by the nightly and
                              # read by build.yml, which fails while it says frozen; the file
                              # itself and the harness README record exactly what that enforces
                              # and what it merely signals.
  harness-config.yaml         # the pins a run may not choose for itself — committed. Holds the one
                              # current oracle build + channel (§2.3) and the docs/ops/rebaseline-log.md
                              # entry that reviewed it (§2.4 step 5), the active candidate font
                              # profiles (§2.5), the three paths below, the fixed --reference-date
                              # every candidate render is given (FS-10; FS-04 §5.7), the release
                              # under test that RUBRIC §8's honest-flagging boundary is computed
                              # from, and the rubric version + signature date the scoring verbs
                              # check before emitting a score. No secret, SAS token or storage key,
                              # ever: the containers are reached with the workflow's federated OIDC
                              # identity.
oracle/                       # oracle PDFs, keyed by Excel build (§2.3) — blob container `corpus-public`, prefix oracle/ (git-ignored locally)
  16.0.19029.20144-MEC/
    PUB-0001.pdf
    PUB-0001.oracle.json
runs/                         # candidate renders + scores, per engine version (CI artefacts, not committed)
  <engineVersion>/<profile>/<id>/candidate.pdf, report.json, score.json
  rebaseline/<oldBuild>__<newBuild>/review.json, review.md
                              # §2.4 step 3's review report. NOT under an engine version, because a
                              # re-baseline has no engine: both sides are Excel.
  nightly/gate.json, summary.md, issue.md
  smoke/gate.json, summary.md # §4's two gate verdicts. NOT under an engine version either, and for
                              # a reason of their own: a gate compares BANDS across every profile a
                              # run measured, so its verdict belongs to the run and not to one
                              # engine/profile/file leg of it. `issue.md` is the body §4.2 rule 3's
                              # auto-filed issue is created from and exists only on a frozen run;
                              # `smoke/` never holds one, because §4.1 files nothing and freezes
                              # nothing. Per-file rows in all three are PUBLIC tier only — the
                              # confidential tier reaches them as counts (§1.6).
data/
  benchmarks/                 # scoreboard export (§5) — committed
```

**An entry holds exactly one workbook, under one of two names.** `workbook.xlsx`, or `workbook.xlsm` when the file is macro-enabled — which the §Scope table admits and §2.2 rule 2 names by name. The extension is not decoration: renaming a macro-enabled package to `.xlsx` leaves a container whose content type and `vbaProject.bin` part contradict its own name, which is §1.5 step 3's byte-for-byte rule broken at the file-name level. **Both names present at once is a validation failure** (`HRN005`): the sidecar records one `sha256` and one `sizeClass`, so with two candidate files neither field says which bytes it describes, and a run that picked one would score a file nobody chose.

Confidential corpus mirrors the `<id>/workbook.xlsx + meta.yaml` shape inside the private container, IDs prefixed `CNF-`. A redacted index (`id`, `sizeClass`, `locale`, `features` only — no source, no names) is committed to `spec/corpus-confidential-index.yaml` so coverage accounting (§1.7) works without exposing anything.

**Amended 2026-11-28 (RE-1274): the confidential trees hang off the registered store, and the store
is a pin.** `spec/harness-config.yaml` gains an optional top-level block — so the annotation above
now enumerates the oracle build and channel of §2.3, the `docs/ops/rebaseline-log.md` entry that
reviewed it, the active font profiles of §2.5, the four paths, the fixed `--reference-date`, the
release under test, the rubric version with its signature date, **and the `confidentialRunner` block
of `machine` and `store`** — and nothing else; a sample is still not among them, and as of 2026-12-04
that is a ruling rather than a gap. `OPEN-20` is resolved (RE-1155): **the corpus sample is
`spec/corpus-sample.json`**, a committed list of the `smoke: true` ids of §4.1, public tier only —
a file beside the pins rather than a block inside them, because every value in this one is a pin
whose movement is a reviewed procedure and a thirty-one-id list is data a batch moves. The
layout under the store is:

```
<store>/                      # ROOTED, outside every checkout. Worktrees are created and removed
                              # under automation, so a confidential mirror inside one would be
                              # deleted with it, and §1.6's KILL clause needs ONE known location to
                              # delete from. The pin is `confidentialRunner.store`; the registration
                              # record is docs/CORPUS-INTAKE.md §5.
  corpus/
    confidential/
      CNF-0001/
        workbook.xlsx         # or workbook.xlsm — §1.2's own rule, unchanged
        meta.yaml
  legal/                      # THE confidential legal store §1.3 rule 4 names. The permissionRef of a
                              # `kind: confidential` sidecar IN THIS STORE resolves HERE, and containment
                              # is asserted the way OPEN-11 asserts it for the public tree. One in a
                              # checkout keeps the presence-only check: that tree is not the store.
  oracle/
    16.0.20326.20144-CC/      # keyed exactly like the public tree (§2.3), and never under
      CNF-0001.pdf            # paths.oracle — OPEN-16's answer
      CNF-0001.oracle.json
  runs/
    <engineVersion>/<profile>/CNF-0001/    # §1.2's own shape, rooted here instead of at the repo
  battery/                    # §1.8's LOCAL FIDELITY BATTERY, one directory per run id:
    <runId>/                  #   ledger.tsv   the sampled files, their BAT-nnnn handles and their
                              #                screen verdicts — the ONLY record of which third-party
                              #                files a run measured, and it never leaves this store
                              #   plan.json    the population census and the sample's parameters
                              #   oracle/      BAT-nnnn.pdf + BAT-nnnn.oracle.json, §2.2's shape
                              #   <profile>/BAT-nnnn/{candidate.pdf, report.json, score.json}
                              #   export.json  which handles desktop Excel opened
                              #   aggregate.json  counts, and the one artefact that may be published
```

**The run path is a deviation from the ruling this amendment implements, and it is flagged rather
than absorbed.** The ruling (RE-1156, item 2) writes the confidential run artefacts as
`runs/confidential/`. What is built is `<store>/runs/<engineVersion>/<profile>/CNF-nnnn/` — a
store-rooted mirror of this section's public shape. Two things follow from mirroring instead, and
they are the whole of the argument: there is still exactly **one** run-directory shape in the tree,
which is what `Fs13RunLayoutContractTests` holds the harness's artefact-name constants to, and §5's
`export-benchmarks` walks both trees with one reader rather than growing a second traversal. An
operator who prefers the ruling's spelling overturns this by moving the layout and the record
together.

A `public/` directory under the store is reported as stray and never scanned as a tier, and a
`confidential/` directory under `paths.corpus` — a git checkout — is never the confidential tier on
any machine: each entry in it takes **HRN008**, whose template ("referenced outside confidential
runner paths") is now literally true of it.

### 1.3 Sidecar `meta.yaml`

Every corpus file (both tiers) carries a sidecar. Missing or invalid sidecar = HRN005 (error); the file is excluded and the harness run fails.

```yaml
id: PUB-0113                      # ^(PUB|CNF)-\d{4}$, unique
title: quarterly-invoice-fr
source:
  kind: contributed               # synthetic | public-licence | contributed | confidential
  origin: "ACME SA sample pack"   # free text: where it came from
  url: null                       # for public-licence files: canonical URL
  licence: "written-permission"   # SPDX id for public-licence; "written-permission" otherwise
  permissionRef: "legal/permissions/2026-03-ACME.pdf"  # REQUIRED for contributed/confidential
sha256: "3f5a...c821"             # of workbook.xlsx bytes; verified at every run
sizeClass: M                      # S | M | L | XL (§1.4)
locale: fr-FR                     # BCP-47; drives --culture on the candidate render (FS-10)
features:                         # feature IDs from spec/features.yaml this file exercises
  - F-NUM-locale
  - F-LAY-titles
  - F-CF-data-bar
smoke: false                      # true = included in the PR-time smoke set (§4.1)
addedDate: 2026-03-14
notes: "3 sheets, fr-FR number grouping with NBSP, data bars on col G"
```

C# sketch (deserialised by `Rendlio.Harness`):

```csharp
public sealed record CorpusMeta(
    string Id, string Title, CorpusSource Source, string Sha256,
    SizeClass SizeClass, string Locale, IReadOnlyList<string> Features,
    bool Smoke, DateOnly AddedDate, string? Notes);
public sealed record CorpusSource(SourceKind Kind, string? Origin, string? Url,
    string? Licence, string? PermissionRef);
public enum SourceKind { Synthetic, PublicLicence, Contributed, Confidential }
public enum SizeClass { S, M, L, XL }
```

Validation rules (run by `harness validate`, all violations are errors):
1. `id` matches tier prefix and is unique across both tiers.
2. `sha256` matches the file bytes.
3. Every entry in `features` exists in `spec/features.yaml` (else HRN006).
4. `permissionRef` present and the referenced document exists for `kind: contributed`; present in the confidential legal store for `kind: confidential`.
5. `kind: public-licence` requires `url` and an SPDX `licence` from the approved redistribution list (CC0-1.0, CC-BY-4.0, MIT, Apache-2.0).

### 1.4 Size classes

| Class | Workbook size |
|---|---|
| S | ≤ 256 KiB |
| M | > 256 KiB and ≤ 2 MiB |
| L | > 2 MiB and ≤ 16 MiB |
| XL | > 16 MiB |

### 1.5 Intake procedure

1. Verify permission evidence (written permission scanned into `legal/permissions/`, or licence check for public files). No evidence, no intake.
2. Hostile-file scan: run `Rendlio.Ooxml` guarded parse with default limits; a file that trips limits is either rejected or deliberately kept as a limits fixture under `spec/fixtures/SEC/` — never in the corpus unannotated.
3. Strip nothing. Corpus files are kept byte-for-byte as received (fidelity testing requires the real thing). Contributors who need redaction redact before contributing.
4. Author `meta.yaml`; run `harness validate`.
5. Export oracle PDF(s) on the rig (§2) before first use.

`harness intake` (§7) runs the half of this procedure a process can be held to: it checks that the
permission evidence exists (step 1) — it never authors any — runs the step-2 screen, proves the bytes
did not move under step 3, gates every admission on step 4, and lists what step 5 owes. Authoring the
evidence, allocating an id, tagging the features and driving the rig stay human. The operator's
procedure, including the staging-tree sweep, is `docs/CORPUS-INTAKE.md`.

### 1.6 Confidential corpus handling

- Storage: Azure Blob container `corpus-confidential`, encryption at rest, RBAC restricted to the confidential CI runner's managed identity plus at most 3 named maintainers. Access is logged.
- Confidential files are processed only on the dedicated confidential runner and the oracle VM; they never appear in public CI logs, artefacts, or the scoreboard. Scoreboard aggregates may include confidential files only as counts inside aggregate percentages, never per-file rows.
- Any harness invocation that would copy a `CNF-` file outside the confidential paths aborts with HRN008.
- KILL clause: if the project ends, every confidential file is deleted within 30 calendar days (blobs plus oracle PDFs plus run artefacts), with a deletion record (file id, deletion date, operator) written to `legal/deletions/`, unless the contributor re-consents in writing to continued retention.
- Re-consent: contributors are re-contacted at each milestone gate that materially changes usage (first use in competitor benchmarking requires explicit consent).

**Amended 2026-11-28 (RE-1274, on the operator ruling recorded against RE-1156).** `OPEN-5` is signed
off **for the operator's workstation as the confidential store**, and this section's five bullets are
read against that registration as follows. Nothing here relaxes a rule; what moves is where the rules
are met and where they are still outstanding; `docs/CORPUS-INTAKE.md` §5 says what the store is.

**Storage** is the registered store: one rooted directory, outside every checkout, on the machine
`spec/harness-config.yaml`'s `confidentialRunner.machine` names — which is the rig `docs/ops/oracle-rig.md`
§1 registers, over which no cloud-sync client runs (§2.1 rule 6; rule 5's disk encryption has not been
confirmed there). Access is the operator's own Windows profile. The Azure container `corpus-confidential`,
encryption at rest as a property of that container, the RBAC restriction to a CI runner's managed
identity plus at most three named maintainers, and the access logging are **not met and not waived**:
they are recorded as outstanding in `docs/CORPUS-INTAKE.md` §5, which is the list that has
to shorten before any of them may be called done.

**The dedicated confidential runner** is likewise not built. What the ruling provides instead is that
a run can now be *told* which it is: the config pins the machine, a run compares it to its own name
once at dispatch, and on the registered machine — and only there — a `CNF-` id may reach a stdout
verdict and may reach an artefact **whose path is inside the store**. That is `OPEN-15`'s answer.
Everywhere else nothing moves.

**"Outside the confidential paths" is outside the store.** Composed with the layout of §1.2, that
makes the third bullet mechanical rather than a judgement: any harness invocation about to write a
`CNF-` reference to a destination the store does not contain aborts with HRN008, and a
`confidential/` directory inside a git checkout is not the store on any machine. `data/benchmarks/`
is not inside the store under any configuration, so the second bullet's "counts inside aggregate
percentages, never per-file rows" holds by this same guard rather than by a second rule.

**The KILL clause and the re-consent bullet are unchanged.** What the registration adds to
the KILL clause is the one thing it needed to be executable: a single known location to delete from,
which is why the store is a pin and lives outside every checkout. The deletion record still goes to
`legal/deletions/`. Blob upload for a `CNF-` file is **disabled by construction** rather than by
policy — there is no container, no SAS token and nothing to upload to.

**What still refuses, and why it is a decision rather than an omission.** `run --nightly`,
`rebaseline` and `competitors` read no store on any machine: the first two gate on a band baseline
and `spec/corpus-baseline.json` is committed, so a confidential file has no comparable row and
cannot acquire one without the per-file record this section forbids; the third publishes what it
produces (§6.4). `OPEN-34` carries that question.

### 1.7 Target counts and coverage requirement

| Milestone | Corpus size (public + confidential) | Coverage requirement |
|---|---|---|
| M1 | ≥ 100 files | Every feature ID with milestone M1 in `spec/features.yaml` appears in the `features` tags of ≥ 3 corpus files. The public tier alone must satisfy this, so the scoreboard is reproducible from public data. |
| M4 | ≥ 300 files | M1 rule extended to all M1S + M4 feature IDs; every chart family ≥ 15 tagged files (fixtures + corpus) for certification (RUBRIC §9) |
| M5 | ≥ 1,000 files | Extended to M5 feature IDs; ≥ 100 files with non-Latin locales (CJK, RTL) |

`harness coverage` computes the tag matrix and emits HRN007 for every gap; it blocks each milestone gate review until clean, and its intended CI cadence is weekly — a cadence the nightly corpus workflow satisfies a fortiori, which is why the paragraph below plans the step there rather than as a second scheduled job, and why RFC-0004 §4 proposes that this sentence name that workflow instead of a bare "weekly" once the step exists.

**Amended 2026-11-22 (RE-650): the step exists, in the workflow this paragraph named, and it is
informational until `OPEN-18` is settled.** Until that date nothing in `.github/workflows/` invoked
the verb, so the one check this section names as the enforcement of its own rule had never run in CI
— which is why the M1 row's unsatisfiability surfaced from a corpus batch rather than from a red
build. Two things gated the wiring and only one of them has moved. The verb needs a corpus tree,
which is git-ignored (§1.1) and arrives only through the blob fetch `corpus-nightly` performs, so
the step is in that workflow after the fetch rather than in a second scheduled job — a nightly
cadence satisfies a weekly one a fortiori, which is what the paragraph above says and what RFC-0004
§4 proposes this section say in place of the bare "weekly". What has NOT moved is `OPEN-18`: the M1
row still cannot go clean, so `harness coverage` still reports every gap and exits 1, and a gate that
cannot pass may not be the thing that reddens a nightly whose job is to find fidelity regressions.
The step therefore runs `continue-on-error` and prints its gaps into the job summary.
**Flipping it to
blocking is `OPEN-18`'s change and nothing else's**; the verb's own exit code is already the blocking
one, so what that change moves is a line of YAML rather than any rule here. The whole job remains
disabled behind the `NIGHTLY_ENABLED` variable, the self-hosted `corpus` runner and a
`CORPUS_STORAGE_ACCOUNT` that does not exist yet, so nothing described here has executed.

**The M1 row as written cannot be satisfied by any corpus, and that is `OPEN-18`.** Measured over 360 public files (RE-663's 328 real-world entries plus RE-668's 32 synthetic ones), 101 of the 142 M1 feature IDs reach three files and 41 do not — and 39 of the 41 name behaviour no workbook can select: output-side properties of the render (`F-PDF-*`, `F-PNG-*`), engine options and CLI surface (`F-SEC-*` runtime guards, `F-TXT-*` font-pipeline ids, and `F-PARSE-cli-convert`, `F-PARSE-cli-stdin-stdout`, `F-PARSE-diagnose`, `F-PARSE-report-emit`), and two layout consequences with no markup of their own (`F-LAY-spill`, `F-NUM-hash-fill`). The other two are out of reach for a narrower reason: the §Scope table puts `.xlsb` out, and an encrypted container is a `spec/fixtures/SEC/` case. Closing them would mean tagging files with features they do not exercise, which would produce a green line saying the corpus is covered — the one outcome worse than a failing gate. Until `OPEN-18` is decided the verb reports every gap and exits 1, which is what it does today; the evidence is the unpublished corpus-intake record gap-batch-2 §5.

**The M4 and M5 rows inherit this the moment they extend the rule.** M4 extends it to "all M1S + M4 feature IDs" and M5 to the M5 ids, and neither extension touches the 41 — an id that no workbook can select is not selectable at a later milestone either, so every one of the 41 is still in the M4 population and still in the M5 one. Whatever amends the M1 row has to say what the other two inherit, or they re-acquire the same defect by wording alone.

**The 41 are now all held by a fixture.** `OPEN-18`'s second shape points them at §1.1's tier, and 0 of the 41 have no fixture to be pointed at: the list is empty — 0 of them from the 14-strong output-side class, which is the class least able to be corpus-covered in the first place and was the first to have no gap left in it. Measured on this tree by `gen-features validate --gate G1`, whose REG002 rows are §1.1's requirement mechanised. The count is a function of the registry on the day and it moves: `F-PDF-17` left this list when RE-676 landed `spec/fixtures/PDF/clip-nesting`, `F-PDF-outputintent` left it when RE-686 landed `spec/fixtures/PDF/a2b-verapdf`, `F-PARSE-cli-stdin-stdout` when RE-677 landed `spec/fixtures/PARSE/cli-stdin-stdout`, `F-PNG-naming` when RE-674 landed `spec/fixtures/PNG/pattern-naming`, `F-PDF-size-budget` when RE-687 landed `spec/fixtures/PDF/size-budget`, `F-PDF-alpha` when RE-685 landed `spec/fixtures/PDF/alpha-extgstate`, `F-PDF-embed-subset` and `F-PDF-tounicode` together when RE-688 landed `spec/fixtures/PDF/min-text`, `F-PDF-metadata` when RE-943 landed `spec/fixtures/PDF/metadata-xml-escape`, `F-PDF-a2b` when RE-690 listed `spec/fixtures/PDF/a2b-verapdf` on it — the fixture RE-686 had already created, which is why that move needed no new directory — `F-LAY-spill` when RE-644 landed `spec/fixtures/LAY/spill`, and a third id, since withdrawn, when RE-810 landed two fixtures on it, which is what took this list to empty — so re-measure before ruling rather than reading the number here. The shortfall is reported but not blocking — `spec/gate.current` reads `none`, so the blocking `gen-features validate` step skips REG002, while `build.yml`'s informational `validate --gate G1` step prints these rows on every CI run. So those 0 M1 ids are held by no oracle at either tier today: every one of the 41 now has a fixture, so `OPEN-18`'s second shape has a destination for all of them and carries no fixture-authoring rider. What that shape still needs is the stated basis its first half wants; the emptiness of this list removes a cost from it, not the question.

### 1.8 Local fidelity battery

**Added 2026-12-02 (RE-1277, on the operator ruling recorded against RE-1156, item 4).** A **fourth
population** exists beside §1.1's three tiers. It is a local directory of third-party workbooks with
no redistribution licence — FUSE, the Common Crawl spreadsheet corpus of Barik et al. (2015),
249,376 GUID-named files under the operator's own `datasets/fuse-dec2014/cc-binaries/` — or of the
operator's own private business data. It exists so that this engine can be measured against desktop
Excel over workbooks nobody authored for it, which is the one thing a corpus of a hundred curated
files cannot do.

**What it is not, and every clause is load-bearing.** It is **never a corpus tier**: no file of it is
admitted under §1.5, and §1.1's one-artefact-one-tier rule is untouched because nothing here is in a
tier. It is **never a fixture**: nothing is committed. It is **never uploaded**: there is no
container and nothing to upload to. It carries **no `meta.yaml`**, so §1.3's five rules are not asked
of it and cannot be. It has **no id in any artefact**: §1.3 rule 1's grammar is unchanged, and
`CorpusValidator.IsWellFormedId` refuses a battery handle. Its output is **aggregate-only**: counts,
histograms over counts, and nothing that names a file. File identity lives in one place — a local
ledger under the registered store of §1.6 — and in no other.

**RE-158's ruling is honoured in its narrower form, and `tools/zoo-sweep/README.md` §2 says so.**
That ruling recorded FUSE as "never committed, never uploaded, never fidelity-scored, no oracle
export, no `meta.yaml`". What this section changes is exactly two of those five clauses and nothing
else: a screened slice of the population **is** fidelity-scored and **does** get an oracle export,
both on the operator's own registered machine and both into the store. Nothing from FUSE becomes a
corpus row, an index entry or a sidecar anywhere in this repository, and nothing leaves the store
except counts. A reader of the zoo-sweep record is told the same thing there, dated, rather than
finding a sentence that has quietly gone false.

**1. The population.** Files under `--dir`, walked recursively, enumerated ordinally by relative
path. A file is **in scope** when its bytes open with the ZIP magic, the container carries an entry
named literally `xl/workbook.xml`, and it carries **no** `xl/vbaProject.bin` entry. That is
`tools/zoo-sweep` §5.1's sniff — two container magics and one literal byte search, no ZIP walk —
re-implemented in the harness rather than referenced, for the reason that tool states about its own
pre-filter: a filter sharing the guarded reader's code could not fail independently of it. Everything
else is **counted by class and never opened**: an OLE2 container, a ZIP with no workbook part,
neither magic, a file too short to hold one, a file past FS-12 §3.1 step 1's size cap, and one the
host would not read. A macro-enabled package is **excluded**, not labelled: §2.1's amendment admits
this population on the rig only for files that are macro-free by container inspection.

**2. The sample.** `--sample <n> --seed <s>` selects the `n` in-scope files with the smallest
SHA-256 of the seed, a newline and the relative path, over UTF-8 bytes, with the relative path
forward-slashed and compared ordinally; ties break by ordinal path. It is a **pure function** — no
`Random`, no clock — so any reader holding the directory, the seed and the count can recompute which
files a run measured, and two plans over one unchanged directory write identical ledgers. There is no
other record to check a battery run against, which is why reproducibility is a definition here rather
than a property.

**3. The screen, and where it runs.** FS-12 §5's guarded screen under default limits — the same
`HostileFileScreen` `harness intake` step 2 runs — is applied to the **sampled** files and not to the
whole population. A sampled file that is not `ParseOk` is recorded `screened-out` with the engine
warning code that refused it, counted in the aggregate, and **never handed to the rig**. Screening the
sample rather than the population is a cost decision and is stated rather than left to be discovered:
a guarded parse of seventeen thousand arbitrary files is an unwatched hour, `tools/zoo-sweep`'s
per-file watchdog is not in the harness, and what the battery owes instead is that the denominator is
reported. So the rig sees only `ParseOk` files, and the aggregate says how many it did not see.

**4. Handles.** `BAT-nnnn`, 1-based, ordinal by relative path within **one** run's sample. **A handle
is a position, not an id.** §1.3 rule 1's grammar is unchanged and refuses it; a handle appears in no
`spec/` file, no `data/benchmarks/` file, no baseline, no waiver and no index; and it is meaningless
outside the ledger that minted it — two runs' `BAT-0001` are two different files.
`OracleRecord.TryRead` takes the id grammar as an argument so that a battery `.oracle.json` can be
read without widening what an id is anywhere else. **Four digits bound the sample**: `--sample` is at
least 1 and at most **9999**, refused at parse time in both directions and before anything is walked,
because the walk and the screen run before the first handle is minted and a bound checked at minting
time would arrive after the expensive half of the verb. A population larger than that is several
runs, each with its own seed; a handle does not carry across two of them in any case.

**5. The run id, and the layout.** The first 12 hexadecimal characters of SHA-256 over the ledger's
`(relativePath, sha256)` rows — a population digest like `tools/zoo-sweep`'s, and no clock. Twelve
and not sixteen so that it sits below rule 7's digest floor and can appear in an aggregate.
Everything of one run lives at `<store>/battery/<runId>/`, whose contents §1.2 lists.

**6. The verbs.** §7's `harness battery (--plan | --score | --aggregate)`, and
`oracle-runner battery-export --run <id>`. `--plan` writes the ledger and the plan, prints the counts,
and prints the `oracle-runner battery-export` line — the same split `oracle-export` has, because
`harness` starts no process and drives no Excel. `battery-export` reads the ledger, builds one export
item per `ParseOk` handle into `<store>/battery/<runId>/oracle/`, and runs §2.2 rule 1's loop
unchanged: 300 s per file, kill and retry once on a timeout, `HRN001` on a second failure, and the run
continues. A failed attempt is Excel refusing the file: it takes **`HRN021`** (warn), the handle is
counted "not opened", and it is never scored. `--score --run <id> --profile <p>` runs §3 steps 1–6
over every opened handle **through the differential pipeline directly** — not through the `score`
verb, whose every step reads a corpus entry this population does not have — under the same three
gates in the same order: §3.1's rubric-signature gate, §2.3's oracle pin, §2.5's font-profile lock.
`--aggregate --run <id> [--report <path>]` composes counts only, and `--report` writes the JSON and a
markdown rendering beside it. The committed home of a published pair is
`the unpublished fidelity-battery record <dataset>-<runId>.{json,md}` — **never `data/benchmarks/`**, and a
battery aggregate never reaches §5's scoreboard denominator.

**Amended 2026-12-09 (RE-1487, on run `e25e523124ad` measured under RE-1278): "a failed attempt is Excel refusing the file" is true of a failed
attempt, and was not true of every attempt that failed.** §2.2's amendment of the same date
separates the two things that used to arrive as one, and this is what the separation changes here. An
attempt that found the COM server gone answered nothing about the handle it was given: such a handle
is **not** `HRN021` and is **not** counted "not opened". §2.2 rule 1 now rebuilds the rig and gives
the handle one more attempt, and what that second attempt says is what is recorded — so the two
outcomes a handle can carry are unchanged, `opened` or `refused` with an `HRN021`. A third,
**`not-attempted`**, exists only on a run that stopped part-way — for the handle it stopped at, which
the rig was handed but got no answer about, and for every handle behind it — and is counted as
neither.

**A run that did not finish its queue says so, and may not be aggregated.** `export.json` carries an
`abandoned` member — null on a run that reached the end of its queue, otherwise the rig's own words
for why it stopped — and `battery-export` exits **2** for such a run, which is the code it did not
have: `refused > 0` is exit 1 on a healthy run with one declined file, so a run that died was
indistinguishable from one that worked. `--aggregate` refuses a run carrying an `abandoned` member
outright. Rule 7's are counts over the sample, an abandoned run has none to publish, and a document
of counts has nowhere to put a qualifier a reader of the JSON would see. `--score` is **not** refused:
it scores the handles that opened, each of which has a real PDF and sidecar, and makes no claim about
the population.

**What this cost before it was written down.** Run `e25e523124ad` (FUSE, 2,000 files sampled, 1,997
queued) published `opened: 1379, refused: 618, hrn001: 618` after desktop Excel died on the 1,392nd
handle. Eleven of the 618 were real — eight timed out twice, two were declined, one was the death
itself. The other 607 were that one dead server recorded once per remaining handle, in the one
artefact of a battery run that may leave the store, about a population this project has no other
record of. The hazard is about one death per 1,400 files on this population, so a 1,997-handle queue
completes untouched about a quarter of the time: an Excel dying on arbitrary web-crawled input is the
expected case here, not the exceptional one.

**7. What the aggregate carries, and what the guard refuses.** Dataset, run id, enumerated, per-class
counts, in-scope, macro-excluded, the sample size, the seed, screened-out by warning code, opened,
refused (`HRN021`) and export failures (`HRN001`); then per profile: scored, bands A/B/C/D,
`acceptablePct` — **null over an empty population and never 100** — a finding-code histogram (files
per §3.1 code), `C-RENDER-FAIL` split by engine exit code, a warning-code histogram (files per W-code,
counted once per file), and "top failing construct classes": compat-report feature ids whose status is
`unsupported`, `approximated` or `skipped`, by file count, top 25. Before any aggregate byte reaches
disk or stdout, **`HRN022`** (error) refuses it if it carries a `BAT-` handle, a ledger relative path
or file name, a run of sixteen or more hexadecimal characters, the `--dir` root, the store root, the
machine name or the account name. Two values are allowed through and both are named: the run id,
which is a digest of the population, and the seed, which is what the operator typed.

**8. What the score is biased by, stated rather than discovered.** §3 step 1 takes `--culture` from
the entry's sidecar `locale`; a battery file has no sidecar and its locale is unknown, so every file
is rendered under **`en-US`** and the whole population is compared against oracles Excel exported
under the rig's own regional settings. A file whose numbers Excel formatted under another locale
therefore compares two regional shapes and lands at band D through `C-TEXT-NUM` — the same shape step
1 already states for built-in ids 15–17 and for the same reason, and it is a known bias of the score
rather than a fault it found. **OPEN-35** carries the measurement that would size it. Whatever step 1
does about `--regional-profile`, the battery does identically: it builds the same render options the
`score` verb builds and passes no second reading of the flags.

**9. RUBRIC §8's honest-flagging test is not evaluated, and the aggregate carries no row for it.**
§8 measures a compat report against a corpus file's own `features` tags, and a battery file has no
tags. A run that evaluated it over an empty obligation set would report a hundred per cent honest
flagging over a population it asked nothing of, which is worse than reporting nothing.

**10. The first real run is not this change.** What lands here is the population rule, the two verbs,
the handles, the two warning codes, the guard and the `harness-battery-aggregate` fixture, all
exercised against prepared artefacts and a fake rig. No Excel is driven by it, and no directory of
third-party files is read by any test.

---

## 2. Excel oracle rig

### 2.1 Machine and licensing

**Amended 2026-10-07 (operator decision, RE-493).** Until that date this section specified two dedicated Azure Windows 11 VMs (`oracle-01`, `oracle-02`) on per-VM named-account licences. What is **superseded** is the provisioning, not the operating system: the rig runs on the operator's own dedicated local Windows 11 machine, which already carries a licensed Office install with COM available, and is operated by a single named oracle engineer — there is nothing to provision and nothing to buy. The Windows 11 pin carries across this amendment unchanged. The operating runbook is ops `docs/ORACLE-RIG-TASKLIST.md`: it is the procedure, this section is the requirement, and where the two disagree **this section wins** — the runbook's own standing rule. The carve-out under which the runbook won on §2.1 while this amendment was outstanding expired when the amendment landed; a later move of the rig is an amendment to this section, not a runbook-only edit. The rest of §2 is unchanged and binding — the pinned COM export settings and `oracle.json` sidecar records (§2.2), per-build versioning (§2.3), the manual re-baseline procedure (§2.4) and the font profiles (§2.5).

- **One dedicated local Windows 11 machine** runs the rig — at minimum a dedicated Windows profile that nobody touches while a run executes. Microsoft Office is installed on it and COM is available; no machine is provisioned for this purpose. The Windows **version** is pinned, not incidental: FS-01 §6.7.2 pins its `sysClr` constants to the Windows 11 light-theme palette on the strength of what this rig runs, so a rig on another Windows version silently invalidates those baselines.
- **The desktop theme is pinned as tightly as the Windows version: Windows 11 light theme — `AppsUseLightTheme = 1` under `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize` — with high contrast off.** Excel resolves `a:sysClr` from the live OS palette at export time, so the rig's theme is an input to every baseline that touches a theme colour, and FS-01 §6.7.2 asks this section for the pin that keeps its 14 `sysClr` constants reproducible. What the evidence establishes is **where those constants were read, not what they become anywhere else**: the probe record the unpublished oracle-probe record FS-01-open-1-6-7-9 §1 and §4 (RE-33, Excel 16.0.20228.20190) records the reading on a Windows 11 machine in that light theme, lists the live system palette it resolved against, and flags `a:sysClr` as machine-dependent by nature. Neither a dark-theme nor a high-contrast arm was run, and high contrast is a separate OS setting from the light/dark switch — so what is pinned is the whole theme state the constants were read on, rather than the one switch someone reasoned was the operative one. **OPEN-12** carries the measurement that could narrow this pin; until it is run the pin does not move on argument, and a rig on another theme is simply not the machine FS-01 §6.7.2's constants were read on. The theme is a row of the registration record, and the export runner (§2.2) records a hash of the resolved palette in each `oracle.json` sidecar, so a theme drift is a cross-check failure rather than a re-baseline nobody noticed.
- The licence is the operator's existing Microsoft 365 / Office licence on that machine. There are no per-VM named accounts and no licence assignment to make or record. What is registered is the machine — name, Windows build, Excel build + channel (§2.3), font-list hash (§2.5), the named account the Office install is signed in under, operator, date — in `docs/ops/oracle-rig.md`, which the `oracle.json` sidecars (§2.2) cross-check against. The same machine and licence cover Word and PowerPoint for the later sibling-engine oracles.
- Excel COM automation is only supported by Microsoft in interactive user sessions. The run profile therefore holds a permanently logged-in interactive desktop session with screen lock and sleep disabled, and the runner executes inside that session; nothing may steal focus while a run executes — Excel COM dies on lock, on sleep, and on focus-stealing. Hands off the machine while a run executes.
- Isolation is a property of the profile rather than of a network boundary: the profile's only jobs are Excel, the runner and the artefact uploads, nothing else is installed in it, and the machine is not used for anything else while a run executes. Corpus files are the only user data the rig handles, and the rig never opens fuzz/zoo/hostile files — curated corpus files only. The disk carries BitLocker and no cloud-sync client (OneDrive/Dropbox/Drive) may see the corpus or oracle working directories, because the confidential corpus (§1.6) touches this disk.
- **Stock font set only** (§2.5): the font list is audited against a stock Windows 11 + Office install, hashed, recorded in `docs/ops/oracle-rig.md`, and re-verified before every full run — any drift stops the run. No font is ever installed on this machine without a deliberate re-baseline.
- Excel updates are **disabled in-app at a recorded build** (Excel → Account → Update Options → Disable Updates, or an Office Deployment Tool install pinned by `Version=`) and the channel is pinned (OPEN-2); a build move is deliberate, never silent, and is applied only through the re-baseline procedure (§2.4).

**Commissioned 2026-11-27 (operator decision, RE-1143).** The rig now exists and is registered in `docs/ops/oracle-rig.md` §1; `spec/harness-config.yaml` pinned `16.0.20326.20132-CC` against the commissioning entry `RB-0001`. Three things about *which* machine that is belong here, in the requirement, rather than only in the record.

**Re-baselined 2026-12-03 (RE-1341); the pin is `16.0.20326.20144-CC` against `RB-0002`.** The commissioning pin lasted four days. Current Channel published a new build and this rig took it, because the update-suppression bullet below is among the requirements of §2.1 the registered machine does not meet — the "A registered rig is not a qualified rig" paragraph below lists them, and this is the one of them that governs updates — `docs/ops/oracle-rig.md` §3 item 2 is unticked and says so — and from 2026-12-02 until the move every `oracle-runner export` refused with HRN003, which blocked every reading queued at the rig. What §2.3 and §2.4 are for worked exactly as written: the drift was loud, the pin moved only through a reviewed entry, and the pin and its citation moved in one commit. What this establishes about the *requirement*, and not merely about the record, is worth stating: **on a rig without update suppression, §2.4 is not an occasional procedure but a recurring one**, and the first symptom each time is a one-line refusal before a workbook is opened. `RB-0002` is also the first **degenerate** re-baseline — no `oracle/` tree existed on this machine under either build when the pin moved, so §2.4 steps 2 and 3 had nothing to re-export and nothing to diff, and the entry records that rather than a comparison. (The first baseline tree under the new build was written on 2026-12-04, RE-1275, and is a new-build tree only, so the *next* move has an old side where this one had none.) A rig that has never exported a baseline can still be moved off its build by its channel, and this section's procedure has to survive that case; it does, because step 5's gate is the log entry and an entry can honestly say a diff was impossible.

**The registered machine is the operator's own workstation, and their own profile.** This section asks for one dedicated machine "or at minimum a dedicated Windows profile that nobody touches while a run executes", and neither was provisioned: the registered rig is the workstation the operator works on and every automated change to this repository is built and tested on. The decision was taken deliberately, and the reason is that the alternative had already been tried for six months — commissioning was a step in a runbook that nothing in the pipeline could ever reach, so the rig stayed absent, and every Excel observation in the repository had to be qualified as a dev-box reading. A registered machine that is honest about what it is beats an unregistered one that is ideal.

**What replaces the dedicated profile is exclusion in time.** Everything that drives Excel on the rig takes the exclusive lock `excel-oracle-rig` before it runs, so at most one such run holds the machine at a time. That serves the *purpose* of the isolation bullet above — nothing else drives Excel while a run executes — and it does not meet its letter, because the profile is shared with the operator's own use. The bullet is therefore **not** relaxed: it stands as written, `docs/ops/oracle-rig.md` §3 items 1 and 2 stay unticked against it, and a rig that later gets a dedicated profile ticks them without this section moving. A future amendment may decide the lock is sufficient; this one does not.

**A registered rig is not a qualified rig, and the record says which it is.** Four requirements above are not yet met on the registered machine and are recorded as outstanding rather than waived: the in-app update suppression of the bullet directly above (the machine is on Current Channel with updates live), the stock-font audit of §2.5 (`font-profiles record` refused with `FNT007` — the machine has no `Aptos`), the locale packs `docs/ops/oracle-rig.md` §3 item 5 requires (no ja-JP, so **FS-01 OPEN-37**'s exports are not runnable on this rig — that row is FS-01's, and this module's own `OPEN-37` is a different decision entirely), and OPEN-8's 72-hour soak. What stands in for the first of those meanwhile is that drift is loud rather than silent: §2.2 rule 3's build cross-check runs before any export and refuses a build that is not the pinned one (HRN003), so an Excel update stops exports instead of quietly re-baselining them. Each item names its own state in `docs/ops/oracle-rig.md` §3; none of them is a reason to treat a baseline produced under the pinned build as anything other than what it is.

**Amended 2026-12-02 (RE-1277, on the operator ruling recorded against RE-1156, item 4): the
isolation bullet's "curated corpus files only" admits EXACTLY §1.8's battery population, under three
conditions and with the residual risk named.** The bullet above reads "Corpus files are the only user
data the rig handles, and the rig never opens fuzz/zoo/hostile files — curated corpus files only",
and §1.8 opens a screened slice of a web-crawled corpus on this machine. That is a real change to
this section and it is written here rather than absorbed into a runbook.

**The three conditions, all checked before Excel is started.** A file reaches the rig from a battery
run only if it is **macro-free by container inspection** — no `xl/vbaProject.bin` entry, decided by
§1.8 rule 1's sniff and recorded in the run's ledger; only if it is **`ParseOk` under FS-12 §5's
default limits**, decided by the same guarded screen `harness intake` step 2 runs and recorded in the
same ledger; and only under **§2.2's pinned `AutomationSecurity = ForceDisable`**, which every export
on this runner already carries. `oracle-runner battery-export` queues a handle whose ledger row says
anything else for no machine and no operator.

**The residual risk, in plain words.** Desktop Excel's own file parser is exposed to web-crawled
input on the operator's workstation, and that workstation is also the registered confidential store.
The three conditions above reduce what reaches the parser; they do not make Excel's parser safe, and
nothing in this repository can. A malicious file that is macro-free, that this engine's guarded
reader accepts, and that then exploits Excel would be executing on the machine that holds the
confidential corpus, the oracle baselines and the operator's own data. That is the trade the ruling
takes, stated so that a later reader can re-take it rather than rediscover it. `docs/ops/oracle-rig.md`
§2 rule 10 carries the same statement; if the two ever differ in substance rather than in wording,
this one governs.

**What is NOT admitted, and stays exactly as written.** Fuzz corpora, mutation outputs, hostile-file
fixtures under `spec/fixtures/SEC/`, and any file this engine's guarded parse refused. The bullet is
narrowed by one population and not relaxed: a file the battery screened out is a file the rig never
sees, which is a stricter rule than "curated only" ever was for anything that did reach it.

### 2.2 Export runner

A C# console app (`Rendlio.Harness.OracleRunner`) drives desktop Excel via COM interop. Pinned settings — these exact values, never varied:

```csharp
var excel = new Microsoft.Office.Interop.Excel.Application();
excel.AutomationSecurity = MsoAutomationSecurity.msoAutomationSecurityForceDisable; // macros NEVER run
excel.DisplayAlerts = false;
excel.AskToUpdateLinks = false;
var wb = excel.Workbooks.Open(inputPath,
    UpdateLinks: 0, ReadOnly: true, IgnoreReadOnlyRecommended: true,
    CorruptLoad: XlCorruptLoad.xlNormalLoad);
wb.ExportAsFixedFormat(
    Type: XlFixedFormatType.xlTypePDF,
    Filename: outputPath,
    Quality: XlFixedFormatQuality.xlQualityStandard,
    IncludeDocProperties: false,
    IgnorePrintAreas: false,
    OpenAfterPublish: false);          // From/To omitted => all pages, whole workbook
wb.Close(SaveChanges: false);
```

Operational rules:
1. One workbook at a time per VM; 300 s timeout per file; on timeout kill `EXCEL.EXE`, retry once, then record HRN001 and continue.
2. `workbook.xlsm` files are opened with macros force-disabled (above); the oracle therefore reflects cached values, matching Rendlio Sheets' cached-value rendering model.
3. After each export, write `<id>.oracle.json`: `{corpusId, sha256OfInput, excelBuild, channel, exportedAtUtc, machine, sha256OfPdf, fontListHash, resolvedPaletteHash, sheetPages?, regional?}`. `excelBuild` is read from `excel.Build` cross-checked against registry `ProductReleaseIds`/`VersionToReport`. `fontListHash` is §2.5's hash of the rig's installed font list, computed by `tools/font-profiles` — reachable as `font-profiles hash-list --dir <the machine's font directory>`, and as `oracle-runner rig-state`, which prints it beside the other values §2.1 registers — and cross-checked against the machine's row in `docs/ops/oracle-rig.md` (§2.1); a baseline exported under a font set that is not the registered one is not a baseline of the registered rig.

**Amended 2026-12-09 (RE-1487): rule 1's retry covers an instance that DIED as well as one that
hung, and the run stops rather than recording files it never asked about.** Rule 1 attached the
kill-and-retry-once to a timeout, and everything else a COM call could do was one outcome: Excel
refused this workbook. Those are opposite claims and they arrive through the same catch — a refusal
is Excel reading the bytes and declining them, and a dead server said nothing about any file — so
rule 1 now reads:

> One workbook at a time per VM; 300 s timeout per file. **On a timeout**, kill `EXCEL.EXE`; **on a
> COM failure whose HRESULT says the server is gone**, the instance is already gone. Either way
> rebuild the rig, retry the file **once**, and record what the second attempt says: an export, or
> `HRN001` and continue. A COM failure that is *not* one of those HRESULTs is Excel refusing the
> workbook and is not retried — it refuses identically the second time, and retrying every refusal
> would spend a second 300 s per file across a corpus to learn nothing.

**Which HRESULTs, and where the list is.** `RPC_S_SERVER_UNAVAILABLE` (`0x800706BA`) and
`RPC_S_CALL_FAILED` (`0x800706BE`) were both measured on the registered rig on 2026-12-09 — the
second as the instance died mid-export, the first on every call after it — and the rest of the list
is their documented siblings in the same two ranges. The list is
`tests/Rendlio.Harness.OracleRunner/RigLoss.cs`, held as data by its own suite, and it is deliberately
conservative: nothing Excel itself raises is on it, because everything Excel raises is Excel
answering. **OPEN-39** carries the task of widening it from a rig log.

**Two conditions end a run, and it ends with what it has.** A rig that will not restart, and a fresh
instance that dies on the file the last instance could not finish — whether that one died or hung.
The first means no later attempt can produce an answer at all. The second cannot be told apart from
it at that point — a workbook that kills every Excel it is handed and a machine that will fail every
later file look the same from inside one file — and continuing on the chance that it is the workbook
would risk the invented refusals this amendment exists to end. So the run stops: everything exported
up to that point stands — the PDFs and sidecars are written per file as the run goes — the handle it
stopped at and every handle behind it are recorded as attempted by nothing, and the verb exits
**2**. The price is stated rather than discovered: a workbook that kills Excel on every attempt ends
every run of the same queue at the same handle, and nothing yet lets an operator set one aside. §1.8's amendment of the same date says what the
battery half of this writes down; on the corpus side the backlog re-queues what was not exported,
which is what a backlog is for. **A run that stopped is never a run that refused**: the whole defect
this amends is that one Excel death was published as 607 files declining to be opened.

**Amended 2026-11-27 (RE-1145): rule 1's 300 s budget covers rule 3's per-sheet read as well as the
export.** `sheetPages` exists only while the workbook is open in the Excel that printed it, so the
per-sheet reading is taken inside the same apartment call the timeout is measured over: the budget
is now the export *plus* one `PageSetup.Pages.Count` per worksheet, and that call repaginates the
sheet it is asked about. The number is unchanged at 300 s, and the two failure modes are not
symmetric — which is why this is written down rather than left to be inferred. A COM failure on the
per-sheet read degrades to a v1 sidecar and the export still stands (rule 3's amendment below). A
budget exhausted by that read does not degrade: it is a rule 1 timeout like any other, so a
completed export is killed, retried once, and recorded as HRN001.

**Amended 2026-11-27 (RE-1145): the sidecar is v2, and the two new members are optional.**
`sheetPages` is `[{name, visible, pages}]`, one row per worksheet in `Worksheets` order, read over
COM in the same call that exported the workbook and before it is closed —
`Worksheets(i).Name`, `Worksheets(i).Visible` and `Worksheets(i).PageSetup.Pages.Count`. `regional`
is `{shortDate, longDate, shortTime, dateSeparator, timeSeparator, listSeparator, currencySymbol,
decimalSeparator, groupSeparator, lcid}`, read from the rig machine's user locale
(`HKCU\Control Panel\International`) by the same reader `rig-state` prints from, so the registration
record and every sidecar carry one reading and not two. **The nine existing fields are unchanged, and
a v1 sidecar — one carrying neither member — is still read**: no export has happened on any rig, so
there is nothing to migrate, and a reader that refused a v1 would be refusing a file that cannot
exist. What a v1 costs is stated where it is paid — §3 step 3 makes no per-sheet comparison for one.

**Why each is on the sidecar rather than computed later.** `sheetPages` cannot be recovered from the
PDF: the document has a page count and no record of which sheet contributed which page, so the
per-sheet reading exists only while the workbook is open in the Excel that printed it. `regional` is
the machine-dependence §2.1 already registers fonts and the resolved palette for, one store over:
FS-02 §16.3 composes built-in number-format ids 14–17 and 20–22 out of the machine's short-date and
short-time patterns and 5–8, 42 and 44 out of its currency, so two rigs agreeing on build, fonts and
theme still export different digits for the same cell. A candidate scored against a baseline whose
locale nobody recorded can be reported as having a numeric-token CRITICAL that is really the rig's
Control Panel. It is **recorded, not resolved**: what a run should do with the values is FS-02's
question, and the sidecar's job is that the reading exists and is attributable.

**Amended 2026-12-29 (RE-1436): rules 4 to 7. What Excel prints depends neither on the day nor on the
desk, and what it does not print is on record.**

4. **A workbook whose cells read the clock or draw random numbers is printed with its stored values.**
   Excel recalculates `TODAY`, `NOW`, `RAND`, `RANDBETWEEN` and `RANDARRAY` every time it opens a file,
   so two exports of the same bytes differed, and the engine, which prints the values a workbook was
   saved with, was charged for the difference. When a cell formula or a defined name calls one of them,
   the runner opens an empty workbook first, sets `Application.Calculation` to manual and
   `Application.FormatStaleValues` to false, exports, and puts both back as they were. The second setting
   is needed because Excel strikes every value through that it was kept from calculating, on paper too,
   and nobody who opens the workbook sees those lines. An Excel without it still exports, and the run says
   that values may be struck through. Every other workbook is calculated as Excel does it for a person who opens the file; some
   were written by programs and hold no result at all. Measured: `PUB-0104` stores 7/3/2014 for a
   `TODAY()` and is printed with 7/3/2014. Three public files are affected. The sidecar gains
   `storedValues`, and `day`: the calendar day Excel's clock showed. A conditional format stores no
   value, so a rule about today is asked about `day` on both sides (§3 step 1).
5. **A sheet that names no paper is given Letter.** A worksheet with no `pageSetup` element, or with
   `paperSize="0"`, is printed on whatever the default printer holds: A4 on the computer of 2026-12-29,
   Letter on the one before. 218 of the 360 public files hold such a sheet. The file format's default is Letter
   (`paperSize` 1), Excel itself uses it for a `pageSetup` that merely omits the attribute, and so does
   the engine (FS-03 §5.1), so the runner sets it before the export. A sheet that names its paper is
   not touched.
6. **A workbook Excel declines leaves `<id>.refused.txt`**, one line with Excel's reason, where its PDF
   would have stood. It is not asked for again under that build until the note is deleted, and the table
   of §3.2 prints the reason. Only Excel's own answer about the workbook is remembered: a time-out, a file
   that cannot be written, a failure after the workbook was opened are `HRN001`, and the next run asks
   again. Folders are taken out of the reason, because the table is published. Finding nothing to print is not a refusal: the note then says
   so, and §3.2 compares it like any other answer. (Excel answers an empty workbook with that message or
   with a document that has no page; both occur, and both mean the same.)
7. **A workbook that prints the folder it lies in is exported from a neutral one.** `&Z` in a header or
   footer, `CELL("filename")` and `INFO("directory")` put the real folder on the page, and a folder inside
   a user's profile names the user. The runner looks for them in the workbook, does not export it from
   there, and says so. A search through the PDF's bytes finds nothing afterwards, because it holds its
   words as numbers of glyphs; only reading its text does. One public file asks, `PUB-0111`, and its
   export shows the folder `R:\public\PUB-0111`. What the engine prints for `&Z` is compared with the folder the comparison gives it, never with the one of
   the computer that runs it; until the engine prints `&Z` at all (FS-03 §11.2, M4) the folder's words
   count as missing.

`oracle-runner export --minutes <n>` takes no further file after n minutes and leaves the rest to the
next run, because one Excel serves everybody on the machine in turns. The name in `machine` is
`oracle.machine` of `spec/harness-config.yaml` when it is set: an export of a public workbook may be
published, and a computer's network name need not be.

`docs/ops/oracle-rig.md` §1 registers the ten regional values for the rig alongside the two digests,
and `oracle-runner rig-state` prints them in the same TAB-separated shape so §1 is filled from the
reader rather than by hand. They are printed rather than hashed: a digest would say the locale moved
without saying what it moved to, and the point of the rows is that FS-02 §16.3's ids can be read off
them.

`fontListHash` and `resolvedPaletteHash` — the last two of rule 3's nine required fields, not the two optional members the amendment above adds — are **not** an addition to what this section requires; they are the two hashes §2.5 and §2.1 already require of every sidecar, folded into the sketch that predated them. `fontListHash` is §2.5's ("the VM's font list is hashed into each `oracle.json`"), which is what makes a font install on the rig a detectable event rather than a silent re-baseline. `resolvedPaletteHash` is §2.1's ("the export runner records a hash of the resolved palette in each `oracle.json` sidecar, so a theme drift is a cross-check failure rather than a re-baseline nobody noticed"); it covers the 14 `a:sysClr` names FS-01 §6.7.2 pins, read on the rig as the live OS resolves them, and is cross-checkable against those pinned constants — the reading they were taken from is the RE-33 probe record the unpublished oracle-probe record FS-01-open-1-6-7-9 §4, which lists that machine's system palette and flags `a:sysClr` as machine-dependent by nature.

**A hash is evidence only if both ends agree on the bytes it was taken over**, so each canonical form is stated once, in code, and tested — and each has exactly one implementation:

| Field | Form | Where |
|---|---|---|
| `fontListHash` | one line per FILE, `family` TAB `file` TAB `sha256`, whole lines ordinal-sorted, UTF-8 no BOM | `tools/font-profiles/FontListHash.cs`, held by `font-profiles.Tests` |
| `resolvedPaletteHash` | one line per pinned name, `name=RRGGBB` upper-case hex, ordinal-sorted by name, UTF-8, trailing newline | `tests/Rendlio.Harness.Cli/OracleHashes.cs`, held by `OracleHashesTests` |

Both are SHA-256 with lower-case hex output. **The font-list form is `tools/font-profiles`' and is not restated anywhere else**: that project owns §2.5, the export runner reaches it through `OracleHashes.FontList`, which delegates and does nothing else, and `OracleHashesTests` asserts the two agree rather than asserting the form a second time. The rule this enforces is that project's own — "One helper, so the rig runner and the profile machinery cannot compute it two ways" — and it is worth stating here because the two were briefly written twice, over *family names* on one side and *files* on the other, agreeing on no machine that holds more than one file per family. That is every machine, and the disagreement would have read as exactly the drift the hash exists to detect.

The font list is taken over the machine's font **directory**, not over the Windows font registry: registry value names are per-face display names (`Calibri Bold Italic (TrueType)`), which no other reader can reproduce. A partial reading of the palette is refused rather than hashed smaller — the digest of a shorter list is not a weaker record, it is a different machine's.

`docs/ops/oracle-rig.md` §1 registers both values for the rig, and a sidecar disagreeing with the registration is the cross-check this section exists to make possible. The registration side has a producer: **`oracle-runner rig-state`** prints the machine name, the font directory and both digests, from the same reader the export path uses, so the two cannot differ except by a real change to the machine. It needs no Excel and no pinned build — commissioning fills §1 from it before §2.3's pin exists.

The binding style for every COM member named in this section is **late-bound IDispatch, with no `Microsoft.Office.Interop.*` reference of any kind** — `docs/adr/013-excel-com-interop.md`, which is binding on the runner. The snippet above is written against early-bound interop names because that is how the Excel object model is documented; what is normative is the **settings**, and late binding reaches the identical members on the identical objects. Because IDispatch has no named arguments, the runner passes every argument positionally, and `tests/Rendlio.Harness.OracleRunner/PinnedExportSettings.cs` holds the pinned values and their ordinals as data so a test asserts them without a licensed Excel.

### 2.3 Oracle versioning

Oracle outputs are versioned per Excel build number: stored under `oracle/<build>-<channelCode>/` (e.g. `16.0.19029.20144-MEC` for Monthly Enterprise Channel). We store the build number and channel, NOT a copy of Excel and NOT `.xlsb` snapshots — the workbook bytes plus the recorded build fully identify how a baseline was produced. The harness config pins exactly one oracle build as current; scoring against any other build is HRN003 (error).

### 2.4 Re-baseline policy on Excel updates

1. Updates are applied manually on the rig (never silently) when the pinned channel publishes a new build.
2. The full corpus is re-exported under the new build into a new `oracle/<newBuild>-.../` tree. The old tree is retained (keep the last 2 builds).
3. The differential pipeline (§3) is run oracle-vs-oracle: old baseline as "oracle", new baseline as "candidate". Every file whose verdict is worse than band A (RUBRIC §6) goes to human review.
4. Reviewers classify each change as (a) Excel rendering change — accept new baseline, note in `docs/ops/rebaseline-log.md`; or (b) rig fault — fix and re-export. HRN011 summarises the diff count.
5. Only after review does the harness config pin move to the new build. The scoreboard records which Excel build each published score used.

**Amended 2026-11-22 (RE-646): step 5 is a gate rather than an instruction, and the log is what
gates it.** Steps 1, 2 and the step-4 classification are the operator's and the reviewers'; steps 3
and 5 are the harness's, and the second of them was a sentence nobody could be held to. A rule of
that shape is worthless as written — the move that breaks it is the move nobody remembered was
forbidden — so `oracle.reviewRef` in `spec/harness-config.yaml` names the `docs/ops/rebaseline-log.md`
entry that reviewed the pinned build, the harness resolves the citation on **every** run, and a pin
whose entry is missing, reviewed a different build or recorded a `rejected` outcome (step 4 (b),
which re-exports rather than moving the pin) is a configuration error under §4.2 exit 2. The pin and
its authorisation therefore move in one commit or not at all.

**Amended 2026-12-29 (RE-1436): step 2 has a verb.** `oracle-runner export --build <newBuild>` exports
into the new build's tree while the pin still names the old one, and says on stderr that nothing is
scored against it yet. Excel itself must be of that build, or the run ends with HRN003.

Two consequences the steps above do not state and this amendment does. **Every pinned build resolves
to a log entry, including the first**: a configuration cannot know what the previous pin was, so
requiring only *moves* to be authorised would leave the commissioning pin — and any edit made while
the log is still empty — unrecorded. The first pin's entry is the rig's commissioning record (§2.1)
and writes `—` where a re-baseline writes the build it left. And **step 2's retention is reported,
never enforced**: `harness rebaseline` names the trees outside the last-2 window, and never proposes
the pinned build or either side of the diff being reviewed — an oracle tree costs a full corpus
export to produce, and a pinned build outside the window is a rig fault to resolve rather than a tree
to delete. Deleting one stays a manual act.

### 2.5 Font profiles (URS ENG-22)

The oracle is always desktop Excel on Windows with the stock Microsoft font set (Aptos, Calibri, Cambria, Arial, Times New Roman, Segoe UI installed — the VM's font list is hashed into each `oracle.json`). The CANDIDATE (Rendlio Sheets) is rendered twice, under two pinned font directories:

| Profile | Candidate font set | Mirrors | Runs on |
|---|---|---|---|
| `ms-fonts` | Same Microsoft fonts available to Rendlio Sheets font resolution | Windows user with Office fonts | Windows CI runner |
| `ofl-only` | OFL/libre set only: Carlito, Caladea, Liberation family, Noto Sans/Serif + Noto CJK/Arabic | Linux/container user without Microsoft fonts | Linux CI runner, `ghcr.io/rendlio/sheets` image |

Each profile directory carries a `fonts.lock.json` (family, file, sha256). Every corpus file yields two `score.json` results, one per profile; the scoreboard publishes both columns. Font substitutions in the `ofl-only` run must appear in the compat report `fonts.substitutions` — absence is an honest-flagging failure (RUBRIC §8).

**A profile is a named, hash-locked font directory, and the lock is a gate.** The committed half is `spec/font-profiles/<name>/` — the lock, plus whatever record says where its bytes come from; the materialised half is a directory the candidate render is given as `--fonts-dir` (FS-10), and `--use-system-fonts` is never passed, which is what makes the set closed and the two scoreboard columns differ by their font sets and by nothing else. **Before any run under a profile, every locked file must exist and hash-match**; a mismatch, a missing file, a font the lock does not declare, or a profile whose lock records nothing is an infrastructure error (§4.2 exit 2) and never a score. The mechanism is `tools/font-profiles` (its README is the contract); it is format-agnostic and belongs to the family-shared harness, while the contents of a profile are rig-side.

`family` is the family a file's own OpenType `name` table declares — ID 16 where present, else ID 1, the same rule FS-06 §1 matches a request against — never its file name: `NotoSansCJK-Regular.ttc` declares ten families and none of them is "Noto Sans CJK". A collection's remaining families are recorded alongside, so the profile can state which families it does and does not offer without opening a font.

Neither profile's font binaries are committed to this repository, for two unrelated reasons. `ms-fonts` is Microsoft's stock set, which is not redistributable and is already installed on the rig (§2.1): its lock is *recorded* there at commissioning and is committed in a clearly-marked unregistered state until then — a fabricated hash would be indistinguishable from a measured one, and the lock exists precisely so that a font set nobody checked cannot produce a score. `ofl-only` is ~50 MB of OFL faces, of which Noto Sans CJK is three quarters; it carries a locked fetch manifest (canonical URLs plus, for a family upstream distributes as an archive, that archive's own hash) and is materialised against the lock. `docs/adr/014-ofl-only-font-profile-locked-fetch.md` records that decision and the licence check behind every family.

**The font-list hash of this section** — the value §2.2 item 3 writes into every `oracle.json` as `fontListHash` and §2.1 registers for the machine — has one canonical form: one line per file, `family` TAB `file` TAB `sha256`, lines sorted ordinally as whole lines, LF-separated, UTF-8 without a BOM, then a single SHA-256 in lower-case hex. It is computed by the same helper on both sides, so a rig's installed set and a candidate profile are hashed by one implementation and not two.

---

## 3. Differential pipeline

Inputs per corpus file: `workbook.xlsx`, `meta.yaml`, pinned oracle PDF. Steps, in order:

1. **Render candidate.** Invoke the Rendlio Sheets CLI (surface under test; exact flag names normative in FS-10): render to PDF with `--deterministic`, compat report emission on, `--culture` from `meta.yaml` `locale`, font directory = active profile, and **`--regional-profile` = the rig's own regional settings**. That last one is not an option of the score's — it is a condition of the comparison being one. The oracle PDF was exported by an Excel on the rig, and FS-02 §16.3 measures **thirteen** built-in `numFmtId`s — 5–8, 14–17, 20–22, 42 and 44 — that Excel composes from that machine's own short-date, time and currency settings, so a candidate rendered through FS-02 §16's pinned codes and an oracle exported through the rig's would differ on every dated cell, and the difference would be scored as a text fault of this engine's rather than as the two machines it is. The rig's settings are recorded in `docs/ops/oracle-rig.md` §1, and the profile the harness passes is the one derived from that record; a rig whose §1 does not state them cannot be scored on a dated corpus file, which is a gap in the rig rather than a band for the engine. **The profile closes ten of the thirteen, not all of them, and the residual is stated rather than left to be discovered.** FS-02 §16.4 composes ids 5–8, 14, 20–22, 42 and 44 from the profile; **15, 16 and 17** stay on §16's pin under any profile, because the probe established no rule for their separator (FS-02 **OPEN-27**). A corpus file with an id 15, 16 or 17 cell — §16's `d-mmm-yy`, `d-mmm` and `mmm-yy` — therefore still compares two regional shapes even with the rig's profile passed, and step 5 scores the difference against this engine: the tokens carry digits, so it lands as `C-TEXT-NUM` (CRITICAL) and RUBRIC C2 takes the file to band D. That is a known bias of the score rather than a fault it found, it closes when OPEN-27 is measured on the rig, and until then a band D reached solely through those three ids is to be read against this sentence and not as a regression. Record engine version, options, CLI exit code. Exit code 3/4/5 → finding `C-RENDER-FAIL` (CRITICAL), emit `score.json` with band D, stop for this file. Determinism makes candidate bytes a pure function of (input, options, engine version), so rasters are cached by that key.
2. **Rasterise both PDFs at 150 dpi.** Renderer: pdfium via the PDFtoImage NuGet package (MIT wrapper over pdfium), pinned at 5.1.1 and referenced by `tests/Rendlio.Harness.Pipeline` alone, `projects-only` to that project and the six that reach it (RE-1047; RE-1099 added the sixth, `tests/Rendlio.Render.Png.Tests`, for FS-07's `PNG/pdf-raster-agreement` row); the licence chain of the wrapper and of the native pdfium binaries is enumerated in `docs/adr/012-pdfium-rasteriser-licence-chain.md`, which closes OPEN-1. Output per page: 24-bit sRGB PNG, plus an 8-bit grayscale derivation `Y = round(0.299R + 0.587G + 0.114B)`. 1 pt = 150/72 px ≈ 2.0833 px. If a page pair differs in pixel dimensions, the smaller is padded bottom/right with white before comparison and the media-box delta in points is fed to the drift rule (page edges are shared edges — RUBRIC §4). Rasterisation failure → HRN004, band D, stop.
3. **Page-count compare.** `oraclePages != candidatePages` → finding `C-PAGE-COUNT` (CRITICAL), verdict band D, skip steps 4–5, emit `score.json`. Pages are otherwise paired index-to-index. **Per sheet as well** (amended 2026-11-27): the oracle sidecar's `sheetPages` (§2.2 rule 3) against the candidate compat report's `sheets[].pages` (FS-09 §2), paired by sheet NAME; every sheet whose two counts differ → finding `C-SHEET-PAGE-COUNT` (CRITICAL, one per sheet, naming the sheet and both counts), same band and same skip.
4. **Per-page SSIM + region analysis.**
   - Global SSIM per page on the grayscale rasters: 11×11 Gaussian window, σ = 1.5, K1 = 0.01, K2 = 0.03, L = 255, stride 1, mean over all window positions, no downsampling. Result per page → `ssimPerPage[]`. SSIM < 0.9700 → finding `M-SSIM-FLOOR` for that page (unless the page already carries a CRITICAL).
   - Text-region masks: union of oracle word bounding boxes (from step 5's PdfPig extraction of the ORACLE pdf) inflated by 1.5 pt, mapped to pixels.
   - Table masks: horizontal/vertical stroked path segments longer than 36 pt extracted from the oracle PDF content streams via PdfPig path enumeration.
   - Probe regions: the harness computes chart frames and CF ranges in page coordinates by loading the workbook in-process through `Rendlio.Ooxml` + `Rendlio.Layout` (probe mode, no rendering): chart frames from `xdr:twoCellAnchor`/`xdr:oneCellAnchor` in `xl/drawings/drawing*.xml`, CF ranges from `conditionalFormatting/@sqref` in each `xl/worksheets/sheet*.xml`, both mapped through grid metrics and pagination to per-page rectangles.
   - Region sources: the three above are collected through one seam and arrive as rectangles in points on a top-left origin, so nothing downstream of it is format-specific. A source that cannot produce its set — a document whose text layer will not read, a malformed region file, or a run with no workbook to probe (§Fixtures) — contributes an explicitly recorded empty set with an `HRN013` entry and a provenance record naming it, never a silently empty region list: an empty set that was measured and an empty set that was never read produce identical metrics and mean opposite things.
   - Per region (each text region, table mask, chart probe, CF probe): region SSIM (same parameters, windows fully inside the region) and mean colour error = mean CIEDE2000 over region pixels after 1-px erosion of the mask (erosion discards anti-aliased edges). sRGB → Lab conversion uses D65. These metrics feed the RUBRIC classification (M-COLOUR, M-CF-VISUAL, N-AA, N-COLOUR).
5. **Text-layer diff.** Extract ordered text from BOTH PDFs with PdfPig (harness-only dependency, approved):
   a. Words per page; normalise: Unicode NFC, collapse internal whitespace runs to one space, trim. Group words into lines by baseline Y with 2.0 pt tolerance; order lines top-to-bottom, words left-to-right within a line (RTL ordering normalisation is OPEN-3).
   b. Align oracle vs candidate token sequences per page by longest common subsequence over normalised tokens.
   c. Classify every non-match: token containing ≥ 1 ASCII digit after normalisation is a *numeric token*; any numeric-token mismatch → `C-TEXT-NUM` (CRITICAL). Any other missing/extra/changed token → `C-TEXT-MISSING` / `C-TEXT-EXTRA` (CRITICAL). A candidate token where > 20% of characters are U+FFFD or private-use, or an empty extraction where the oracle has text in the same region → `C-GARBLED` (CRITICAL).
   d. Cross-page reconciliation: if tokens missing at the tail of page N reappear as extras at the head of page N+1 (or vice versa), reclassify those pairs as `C-PAGE-BREAK` (wrong page-break row/column assignment — still CRITICAL, but reported as a pagination fault, not a content fault).
   e. Drift measurement from matched pairs: for each matched word pair compute `dx = candidate.left − oracle.left`, `dy = candidate.baselineY − oracle.baselineY` (points). Cluster oracle word left-edges per page with 0.5 pt tolerance; clusters with ≥ 3 words are *column edge lines*; baseline clusters with ≥ 3 words are *row lines*. Edge drift = median |dx| over the cluster (|dy| for rows). Max edge drift > 4.0 pt → `M-EDGE-DRIFT`; in (0.5, 4.0] → `N-DRIFT`; ≤ 0.5 pt ignored. Matched tokens whose relative vertical order changed within a page, or whose wrapped line count per region differs → `M-ROW-FLOW`. Substitution recorded in the compat report AND changed line count → `M-FONT-LINES`; same line count → `N-KERN`.
6. **Emit `score.json`** (schema below): findings classified per RUBRIC, verdict band computed per RUBRIC §6, `worstFindings` = up to 10 findings ordered CRITICAL > MAJOR > MINOR then by page.

**Amended 2026-12-29 (RE-1436): both sides are asked the same question, and only a difference counts.**

- **Step 1.** `--reference-date` is the sidecar's `day` and `--culture` the culture of the sidecar's
  `regional.lcid`; the config's date and the entry's `locale` stand in for a sidecar without them. Excel
  writes numbers and dates the way its computer is set up, whatever language a workbook was made in, so
  the ten public files whose `locale` is not `en-US` were compared against numbers no such Excel
  had written. `--deterministic` is left out when the sidecar has a `day`: it prints 1 January 2000 for
  `&D` whatever the reference date (FS-03 §11.2). What it fixes besides is the document's own dates and
  id, which nothing here reads. The run directory is emptied first, so a render that dies is not judged
  on the report of the one before it.
- **Step 3 comes before step 2.** It needs no raster, and a file it stops uses none. Four public files,
  the longest with 4,180 pages against 3,826, had taken more than ten minutes and 39 GB to be stopped.

**Amended 2026-11-27 (RE-1145): step 3's per-sheet half, and the four things it decides.** A
document page count is the sum of the sheets' and says nothing about the addends: a corpus file
measured at 28 pages against 22 is reported identically whether one sheet of twenty diverged or all
twenty did, and a reader has no way to act on it. The per-sheet comparison is the same rule one level
down, over data both sides now carry, and it is the cheapest measurement in §3 — no rasterisation, no
window walk.

1. **Paired by NAME, never by index.** The oracle's ordinal is Excel's `Worksheets` position, which
   skips chart sheets; FS-09 §2's `index` is the workbook's own order, which does not. A workbook
   with a chart sheet in the middle would pair every later sheet against the wrong one, naming sheets
   that are fine and missing the sheet that is not. The name is the one key both sides read out of
   the same file.
2. **Only sheets both sides declare with a count are compared, and an unpaired name is not a
   finding.** A sheet on one side and not the other is a disagreement about which sheets exist, which
   is a parsing fact rather than a pagination one, and §3.1's closed set has no code for it —
   recording it under a page-count code would put a CRITICAL naming a page count on a sheet nobody
   counted. It is reported on the `pagecount` table, where a reader can see it. Hidden oracle sheets
   are excluded rather than compared as zero: a sheet Excel did not export has no reading behind the
   number `Pages.Count` returns for it. What it *does* return there is unmeasured and is **OPEN-33**;
   the exclusion keys on the `visible` flag §2.2 rule 3's reading carries and not on the number
   beside it, so nothing in this step waits on that row closing.
3. **The consequence is step 3's, unchanged: band D and steps 4–5 skipped**, including when the
   document totals agree and a sheet's counts do not. That case is not milder than the other — the
   page sequences still diverge from the first diverging sheet onward, so a step 4 that ran would
   compare pages the oracle never intended to pair, which is exactly what
   `spec/fixtures/HARNESS/harness-pagecount-mismatch` exists to forbid at the document level. Both
   findings are recorded when both fire, the document-level one first.
4. **A run with nothing to compare makes no comparison and records nothing.** A v1 sidecar, a
   prepared pair, `harness rebaseline`, or a report whose `sheets[]` carries no `pages` — each leaves
   this half of step 3 unrun. An empty comparison and an agreeing one would otherwise be the same
   output, which is the confusion §3 step 4's region-source rule spends a paragraph forbidding; the
   difference is visible because `pagecount` prints how many sheets it compared and `oracle-export`
   is what fills a v1 in.

**Amended 2026-11-21 (RE-627): step 5's three guards, and where they are recorded.** Step 5b asks for
a longest common subsequence, which is quadratic, and nothing above this pipeline is a watchdog — so
the implementation is bounded and a page past the bound is **HRN016**: the page is not aligned, no
finding is produced for it, and the run fails (§4.2 exit 1). A page nobody could measure is a fact
about the measuring apparatus, and §3.1's closed finding set has no code for one; the nearest,
`C-RENDER-FAIL`, would name the engine for something the engine did not do. Step 5a's ordering rule
is `OPEN-3` and is run **as written** until that row is decided, with **HRN014** recorded against any
page carrying bidirectional control characters, strongly right-to-left script or private-use
characters — a warning, because the page is still measured, and never a silent misorder. Both rows
are in the Warning-codes table below; the bound itself is a harness constant rather than a
specification threshold, and the diagnostic names it so that raising it is an informed decision.
A document whose text layer the reader *refuses* — as opposed to one that extracts to nothing — is
`OPEN-22` and takes **HRN015**, leaving the file's text layer unmeasured on both sides for the same
reason: reaching step 5 proves only that pdfium opened the file, and pdfium is the more lenient of
the two parsers.

**Amended 2026-11-21 (RE-627): step 5c and step 5e read a page, not a region, and the reason is now
composition order rather than absence.** Step 5c's "empty extraction … in the same region" and step
5e's "wrapped line count per region" are evaluated over the **page**, which is the coarsest reading
that invents no boundary. Step 4's region masks exist — RE-624 built them — but they are not
available to step 5 as the two steps are composed: step 4 reads *step 5's* extraction of the oracle,
so it runs after the extraction, while step 5c and 5e classify during it. Region-scoping those two
rules therefore means interleaving the steps rather than reading a property that is already there,
and it is a change to this section rather than to a caller. **RE-1057** is the tracker key.

**Amended 2026-11-21 (RE-637): step 4's workbook probe source is built, and its layout half is
recorded absent rather than pending.** The probe reads the workbook itself — chart frames from the
`xdr:twoCellAnchor`/`xdr:oneCellAnchor` elements of each `xl/drawings/drawing*.xml` a worksheet
relates to, CF ranges from every `conditionalFormatting/@sqref` in each `xl/worksheets/sheet*.xml`,
both through `Rendlio.Ooxml`'s guarded package and guarded XML reader and its own relationship
registry, with EMU turned into points at that boundary (`pt = emu / 12700`, FS-00 §6). An anchor is
a *chart* frame when its `a:graphicData/@uri` is the DrawingML chart namespace: this step says
"chart frames" and names both anchor elements as their source, so the anchor element is not the
discriminator and a picture anchored the same way is not a probe box. The mapping from a cell box or
a resolved anchor to a rectangle **on every page the range paints** is step 4's own arithmetic and is
implemented: prefix sums over the grid, clipping to each page's slice in sheet space, then the
slice's page origin plus the scaled delta — so a range crossing a page break is one rectangle per
page, never one rectangle spanning both.

What is *not* available is the mapping's input. Measured against `src/Rendlio.Layout` on
2026-11-21: FS-03 §2/§3's `SheetGridBuilder`, §6.3's `SheetPaginator` and §6.5's `PageGeometry` are
all `internal`, as are the records that carry their output; the module's published entry point
returns a `DocumentIr` plus one page count per sheet, and a page of that IR carries no sheet, no
slice and no grid. So no published surface maps a cell range to a page rectangle, and this step's
own recorded-empty rule is what applies: the source contributes an explicitly empty set, a
provenance record and an **`HRN013`** whose reason names the missing surface *and* how many chart
frames and CF ranges the workbook half did read — an empty set over a workbook holding three charts
is a different fact from an empty set over a workbook holding none. **No new warning code is owed
for this**: `HRN013`'s When column is already "a §3 step 4 region source cannot produce its set",
which is exactly this, and a second code for the same condition would split one diagnostic in two.
Publishing the layout surface is FS-03's decision and is filed against that module.

**Superseded in part 2026-11-22 (RE-1077): the surface was published, the adapter is written, and
the `HRN013` now names FS-01's intake.** FS-03 §13.1 publishes `LayoutProbe.Pages(model, options,
styles, fontOptions, limits, cfReferenceDate)` — static, one `ProbePage` per printed page, obliging
its caller to name no `Rendlio.Report` type — so the paragraph above is history as of that date and
the sentence "no published surface maps a cell range to a page rectangle" is no longer true of the
tree. `tests/Rendlio.Harness.Cli/LayoutProbeGeometry` implements `ISheetProbeGeometry` over it, and
`tests/Rendlio.Harness.Cli.Tests/LayoutProbeGeometryTests` is this step's end-to-end case: the same
committed workbooks through the real probe, with every expected rectangle computed from the
`ProbePage`'s own grid, slice, scale and origin rather than by hand.

**Completed 2026-11-22 (RE-1086): the call is composed, and a workbook-backed run contributes real
rectangles.** What was left after RE-1077 was FS-01's front: two of the six arguments are that
module's reader outputs — the model (and `WorksheetReader.Read` for its sheets, without which
`Sheet.Print` is null and a probe measures nothing) and the style table — and every reader that
produces them takes a `ReportBuilder`, which `tests/Rendlio.Harness.Cli` may not bind. That was not
a prediction: one `new ReportBuilder(ParseWarnings.Messages)` in that project was measured on
2026-11-22 to put `Rendlio.Report` into its emitted assembly references and redden
`HrnTableTests.The_tool_cannot_reach_a_compat_report`, which is the HRN namespace's whole guarantee.
FS-01 **§3.1** now publishes the composed PARSE→MODEL read in two forms, the second of which
composes its accumulator internally and discards it — safe for the reason that section gives and
step 1 supplies, since the same workbook is rendered through the CLI with report emission on. So the
run wires `LayoutProbeGeometry.Hosted(workbookPath, render)` and the geometry half answers.

**Every pin the probe runs under is the candidate render's own, read off the same record.** The
`CandidateRenderOptions` that `RendlioSheetsCli.Arguments` turns into the argument vector is what
`Hosted` maps onto FS-03 §13.1's six: `--fonts-dir` becomes the probe's only font directory with the
OS set off, `--culture` becomes the `CultureSpec` through FS-02 §15.4's snapshot, `--reference-date`
becomes both §5.7's **R** and the header date, and `--deterministic` is passed as it was. A second
reading of the flags would be free to differ from the render on exactly the workbooks a run is
measuring — FS-03 §13.1 makes that argument for the font sources, and it holds for the other three.
Limits are `ResourceLimits.Defaults`, the registry the workbook half already opens the same file
under. Three `RenderOptions` members are left at their defaults and none can move a page boundary:
the vector passes no `--sheets`, `Title` reaches FS-08 §3's metadata only, and FS-03 §12's layer 9
is reserved and draws nothing.

**What the geometry half can still refuse, and it is the recorded-empty rule unchanged.** A package
FS-01 §3.1's read will not open, a workbook that trips an FS-12 §5 cap in either the parse or the
layout stage, and a sidecar `locale` outside FS-02 §15.4's set each make the source unavailable with
an `HRN013` naming the stage that refused *and* how many chart frames and CF ranges the workbook
half had already read. The count is the point: an empty set over a workbook holding three charts is
a different fact from an empty set over a workbook holding none.

**Three consequences of the adapter, stated here rather than left in code.** *(a)* A workbook
holding **neither** a chart frame nor a CF range records no `HRN013` at all: the geometry half is
asked once per sheet the probe set names, so it is never asked, and the run records a measured empty
set — which is what a workbook with nothing to probe is. It also pays nothing for the geometry,
because `Hosted` defers FS-01 §3.1's read to the first sheet it is asked about. *(b)* The seam's
`SheetProbeGrid` is one dense-from-index-1 array per sheet and FS-03 builds one grid per print
**area**, so a multi-range `_xlnm.Print_Area` leaves indices no §2 pass measured
(`Areas!$H$1:$M$40,Areas!$A$1:$F$40` never asks about column 7). Those indices are filled with
**zero** and that is recorded here, because zero is also what the seam gives a hidden line: a reader
of the array alone cannot tell the two apart. It cannot move a rectangle that is emitted — FS-03
§13.1 property 2 states why, and the mapping's own clip is what makes it hold — and refusing instead
would void every region on every sheet whose print area does not start at `A1`. *(c)* Two print
areas covering one line and disagreeing about its extent make the sheet unavailable rather than
picking one: nothing in FS-03 states that they must agree, so the two readings are compared instead
of assumed equal.

**Three open decisions opened by the same change.** Whether two `conditionalFormatting` blocks whose
`@sqref` names the same rectangle are one CF probe region or two — `OPEN-25`; the implemented
fallback is the literal reading, two, because this step derives its ranges from `@sqref` and each
element states its own. And what the probe does with a part carrying `mc:AlternateContent`, which
FS-01 §2.3 requires be resolved before a consumer reads it — `OPEN-26`; **the probe resolves it as
of RE-1093**, through the report-free `AlternateContent.CreateReader(XmlReader, Action)` RE-1076
landed, so a branch §2.3 takes is read and a branch it rejects is not. What is still refused is
narrowed to a wrapper §2.3 resolves to *nothing* — FS-01's W1029 case — whose dropped elements the
probe counts and names rather than swallows, because a region count is what reaches step 6. And whether
a CF range the grid metrics do not reach — a whole-column `@sqref` is the ordinary case — is clipped
or refused over: `OPEN-27`; the implemented fallback is clipped, because intersecting rather than
refusing is what FS-04 §4 and W2509 already do with the same range. The extent is *not* the engine's,
the row says so, and it says what that costs: these metrics are the grid the sheet was paginated
over, which FS-03 §4 builds per print area, and FS-01 §3's used range is a different rectangle. A
chart frame outside the metrics of a sheet that **printed** stays refused, there being no engine
reading of a drawing anchor to mirror; on a sheet that printed no page at all there is no page for
the frame to be missing from, and it contributes no region and no diagnostic — the same reading a
CF range beginning past the grid takes.

**Decided 2026-12-04 (RE-1338): step 4's "chart frames" does not reach a `chartEx` frame, and the
rule above is not this section's to widen.** The question is a live one rather than a technicality: a
`chartEx` chart is anchored exactly like a ChartML one, so a reader who takes "chart frames" at its
word expects a probe box over a treemap or a sunburst and gets none. Measured on
`spec/fixtures/CHT/chartex/input.xlsx` — the Excel `16.0.20326` save RE-1240 committed — by reading
`xl/drawings/drawing1.xml` out of the committed bytes, there are **two** independent reasons, and
naming only the first would leave the wrong remedy looking sufficient.

1. **The frame's `a:graphicData/@uri` is not the DrawingML chart namespace.** It is
   `http://schemas.microsoft.com/office/drawing/2014/chartex`, on each frame the drawing carries,
   where this step's discriminator is `…/drawingml/2006/chart`. That is not a gap peculiar to the
   harness: FS-05 §1 states the same one on the engine's side of the wall — `DrawingReader.Graphic()`
   maps the ChartML and diagram graphic-data URIs and nothing else, so a `chartEx` frame is
   `GraphicFrameContent.Other` in the engine's own model too.
2. **The frame sits in a branch FS-01 §2.3 rejects, so this walk never reads it at all.** Excel wraps
   each frame in an `mc:Choice Requires="cx1"` — `cx1` = `…/office/drawing/2015/9/8/chartex`, the
   **2015** namespace, where the frame's own `@uri` is the **2014** one — beside an `mc:Fallback`
   holding a placeholder `xdr:sp`. `cx1` is not in `OoxmlNamespaces.Understood`, so §2.3 takes the
   Fallback, and `OPEN-26`'s wrap means the probe reads what §2.3 left it: a shape, carrying no
   `a:graphicData` of any URI. The walk's own remarks described this shape before the fixture
   existed — an `mc:Choice` the engine rejects holding the `xdr:graphicFrame` while the `mc:Fallback`
   holds an `xdr:sp`, "so FS-01 §2.3's answer is *no* chart frame and an unfiltered read reports one".

**So widening the rule here would move nothing, and widening enough to move something would break
the property `OPEN-26` settled.** Admitting the 2014 URI alone changes no region on Excel's own
output, because the element carrying it is filtered out one layer earlier; reaching it as well needs
this probe to read a Choice the engine rejects, which is the precise failure that row forbids — "a
chart written into both branches yields two frames where the engine resolves to one". That the
probe's set is exactly the engine's reading of the part is the property, not a limitation of it.

**What the residue costs, stated rather than left to be found.** The oracle's Excel understands `cx1`
and draws the chart; the engine's resolved reading of that anchor is a shape, which FS-19 carries at
`M1S` (`F-LAY-shape`, `F-LAY-textbox` — flagged, not drawn), so no ink of this engine's lands in that
rectangle at M1 and the whole-frame difference falls into the unattributed residue rather than against
CHT. It is not *lost*: the page's global SSIM carries it, step 5 records whatever text the chart drew
as `C-TEXT-MISSING`, and the engine has already named the cause in the one place FS-09 requires —
`F-CHT-other`, `unsupported`, W4002 (FS-05 §1). What the residue loses is the *area* attribution, and
a chart probe box is the wrong way to buy it: §3.1 attributes every finding whose `Region` intersects
a chart box to charts and makes it an `M-CHART-STRUCT` candidate for two reviewers, which would name
chart structure over a rectangle where the engine's model holds no chart — and, once RE-1162 phase 6
takes `F-LAY-shape` and `F-LAY-textbox` to `M1`, holds a *drawn* placeholder whose `xdr:sp` carries
Excel's own "This chart isn't available in your version of Excel." prose, which the oracle never
wrote and step 5 will read as `C-TEXT-EXTRA`. On the engine's reading that rectangle is a LAY region
and on the oracle's it is a CHT one; step 4 has no drawing-region source, and inventing a chart one
is the wrong half of the pair.

**What reopens this, and where the obligation sits.** **RE-1321** is the engine-side change FS-05 §1
names — `cx1` into `OoxmlNamespaces.Understood` *and* the `chartEx` URI into
`DrawingReader.Graphic()` — and its landing, not a re-reading of this section, is what would make the
rule above wrong. Only its first half reaches here on its own: this probe resolves through
`Rendlio.Ooxml`'s own filter, so a widened `Understood` set starts handing this walk the
`xdr:graphicFrame` with nothing in the harness changed, while the discriminator is spelled and
pinned separately in `tests/Rendlio.Harness.Cli` — the half RE-1321 widens is the `private`
`DrawingReader.Graphic()`, which no probe calls — and would go on refusing it.
**RE-1321 therefore owes this step an edit in the same change: widen the discriminator to the pair and
say so here.** Half a widening is the one outcome nothing above argues for, because it leaves the
harness reading a frame the engine calls a chart and calling it something else. No `OPEN-n` row is
opened for this: the rule is stated, the probe obeys it, and the condition that would change it is
another module's filed work rather than an absence here.

**Amended 2026-12-04 (RE-1432): steps 1–6 carry a per-file budget, and it is the scoring side's
first.** §2.2 rule 1 has budgeted one Excel export at 300 s since this module was written; the
scoring side has had no budget at all, and the asymmetry was an omission rather than a decision. It
cost a measurement: on 2026-12-04 a `run --nightly` over the 360-entry public mirror reached one
document and was still on it twenty-five minutes later, with nothing to stop it, so §4.2's gate could
not complete over that corpus in any time worth waiting for. The rule:

1. **A run gives one corpus file a bounded wall-clock for the whole of steps 1–6.** Past it the run
   stops waiting, records **`HRN024`** (error) naming the file and the budget, does not measure the
   document on either side — no band, no finding, no `score.json` — and goes on to the next id.
   §4.2's exit **2**, for `HRN023`'s reason: the apparatus giving up on a document is not the corpus
   speaking.
2. **Every verb that scores a file against an oracle carries it** — `score`, `run --smoke`,
   `run --nightly` and `competitors`, which are one code path and not four: the last three reach
   §3 through `score`'s own loop. A cap carried by the nightly alone would let `harness score` and
   `run --nightly` disagree about whether a given file has a verdict, and §6 rule 1 makes a
   competitor run this run with a different step 1, so a competitor measured under a different
   budget would be measured under a different rule.

   **Two callers of §3 are outside it, named here rather than left to be discovered.** §1.8's
   `battery` and §2.4's `rebaseline` also drive the §3 pipeline, and neither is budgeted — so the
   unbounded case this amendment exists to end is still reachable through both, and through
   `battery` in particular, whose population §1.8 defines as arbitrary third-party input. That is a
   gap and is recorded as one; it is **not** a claim that those two cannot hang, which would be
   false, nor that their inputs are safer, which is false of `battery` in the other direction. What
   keeps them out for now is that neither has anywhere to put a file it did not measure: this
   section's answer is §4.2's exit 2, `battery` has no infrastructure arm once it is *scoring*
   (it refuses upstream with that code and then scores pass-or-fail), and `rebaseline`'s per-file result is an input to §2.4's report counts rather than
   something that can be absent. Giving each one is a decision for its own section, and **`OPEN-38`**
   carries it.
3. **It bounds the run and not the work, and that distinction is the whole of what it buys.** The
   rasteriser §3 step 2 names takes no cancellation of any kind, so a pathological page cannot be
   interrupted from outside it: what the budget can do is stop the *loop* waiting. The abandoned work
   keeps its thread and its memory until the process exits, and the run says so rather than implying
   otherwise — every artefact a scoring run writes is under that file's own id, so an abandoned
   writer and the files after it never contend for a path, and the file's cancellation IS signalled,
   so work that is merely slow rather than stuck unwinds at its next step boundary.
4. **The number is `RunBudget.PerFile` and is stated in code rather than in `spec/harness-config.yaml`**,
   for `OPEN-7`'s reason: §1.2's pin list rejects an undeclared key, and putting a movable face on a
   number nobody has measured invites the one edit a budget must not admit — moving it until a run
   comes out. **`OPEN-37`** carries the measurement that would set it and the two consequences this
   rule accepts meanwhile: a file near the budget can be measured on a quiet machine and abandoned on
   a busy one, and a run whose every file timed out would still take the budget times the corpus.

### 3.1 `score.json` schema

```csharp
public sealed record ScoreJson(
    int SchemaVersion,                 // 1
    string CorpusId,
    EngineInfo Engine,                 // {name, version}
    OracleInfo Oracle,                 // {excelBuild, channel}
    string FontProfile,                // "ms-fonts" | "ofl-only"
    string RubricVersion,              // from docs/RUBRIC.md header
    PageCounts Pages,                  // {oracle, candidate}
    IReadOnlyList<double> SsimPerPage,
    IReadOnlyList<TextDiff> TextDiffs,
    IReadOnlyList<Finding> Findings,
    Verdict Verdict,
    IReadOnlyList<Finding> WorstFindings);
public sealed record TextDiff(int Page, TextDiffKind Kind, string? OracleText,
    string? CandidateText, RectPt? OracleBox);
public enum TextDiffKind { NumericMismatch, MissingToken, ExtraToken, GarbledRun, PageBreakMoved }
public sealed record Finding(Severity Severity, string Code, int? Page, string Detail, RectPt? Region);
public enum Severity { Critical, Major, Minor }
public sealed record Verdict(char Band, int Criticals, int Majors, int Minors, bool Acceptable);
```

Finding codes (closed set; RUBRIC references them): `C-RENDER-FAIL`, `C-PAGE-COUNT`, `C-SHEET-PAGE-COUNT`, `C-TEXT-NUM`, `C-TEXT-MISSING`, `C-TEXT-EXTRA`, `C-GARBLED`, `C-PAGE-BREAK`, `M-SSIM-FLOOR`, `M-EDGE-DRIFT`, `M-ROW-FLOW`, `M-CHART-STRUCT`, `M-CF-VISUAL`, `M-FONT-LINES`, `M-COLOUR`, `N-AA`, `N-DRIFT`, `N-COLOUR`, `N-KERN`.

Chart/CF attribution: a finding whose `Region` intersects a chart probe box is chart-attributed; likewise CF. For fixtures, expected chart structure (series count, axis min/max/major unit, chart type) is recorded in the fixture README and asserted mechanically; for corpus files, `M-CHART-STRUCT` and `M-CF-VISUAL` candidates flagged by region metrics are adjudicated by two reviewers (automation level is OPEN-4).

PNG output is not corpus-diffed: PNG fidelity is covered at unit level by golden IR + deterministic PNG hash assertions in `Rendlio.Render.Png` tests.

**Amended 2026-11-21 (RE-631): what step 6 emits, what it may not emit, and the five things the
record above leaves to the emitter.**

1. **`RubricVersion` is parsed from the header of `docs/RUBRIC.md` at run time**, never a constant.
   The rubric is signed before results exist and amended only by a version bump plus re-signature
   (RUBRIC §12), so this field is the one thing in a `score.json` that says which document the
   verdict was computed under; a constant would keep answering `1.0.0` after the document moved and
   every score emitted in between would claim a rubric nobody signed. `rubric.version` in
   `spec/harness-config.yaml` is the operator's *attestation* of the same number and the two must be
   equal — a run whose attestation names a version the document does not state is refused (point 4).
2. **A file that never reached step 3 carries `pages` `{0, 0}`.** Steps 1 and 2 both emit a
   `score.json` for a file that stopped before anything was counted, and `PageCounts` is not
   nullable. Zero is not a measurement there; the `C-RENDER-FAIL` beside it says which stop it was —
   from step 1, the engine's exit code and that it wrote no document; from step 2, the side that did
   not rasterise and its `HRN004` line — and `ssimPerPage` is `[]` for the same reason.
3. **RUBRIC §11.3's uncaptured difference has no code in the closed set**, and that gap is `OPEN-23`
   with a documented fallback: it is recorded, at MINOR, under the closed set's nearest member, and
   never dropped. **The unit is the difference, not the page.** §11.3's subject is "*any* visible
   difference", and §11 rule 1's is the observation, which for step 4 is the probed region — so the
   backstop is read once per region that visibly differs, and one region's record is never the reason
   another region's difference goes unrecorded. A region's difference counts as captured when a rule
   of §3 fired over that region, when a finding on the page carries a `Region` that overlaps it — the
   same ink seen by a second observation — or when a finding on the page carries **no** `Region` at
   all. The last arm is the honest one rather than a convenience: steps 1–3 and step 5 record without
   a rectangle, so a `C-TEXT-NUM`'s token or an `N-DRIFT`'s moved ink cannot be shown *not* to be
   this region's difference, and a MINOR recorded beside it would assert something no measurement
   supports. It is also what keeps §Fixtures row 8's band A reachable. `M-SSIM-FLOOR` is in that last
   arm by the same rule and not by a precedence of its own: RUBRIC gives exactly one suppression
   (§11 rule 2, which suppresses M6 and nothing else), and §4 says the floor "never excuses findings
   under any other rule".
4. **THE RUBRIC-SIGNATURE GATE.** No fidelity result over a corpus file may be produced or
   circulated until RUBRIC §12 is signed. (It was signed on 2026-11-27, RE-1144; the gate is
   unchanged and re-arms the moment `rubric.signedDate` is null again, which is what makes it a
   recorded decision rather than a constant.)
   `harness score` — and `harness run`, in both its modes, through the scoring legs it is made of
   — **refuses**, with §4.2's exit code
   2 and a message naming the gate, unless `spec/harness-config.yaml` records both a
   `rubric.signedDate` and a `rubric.version` equal to the document's. The refusal is checked before
   the oracle pin, before the font profile and before any candidate is rendered: a refusal that
   arrived after the engine had written a PDF would be a refusal to *publish*, and the rule forbids
   *producing* the result. **The gate exempts a check whose every input lies under
   `spec/fixtures/HARNESS/`** — a prepared pair has no corpus file and no Excel oracle behind it, so
   scoring one is not a fidelity result about anything — and the exemption is decided by where the
   documents are, under the repo the run resolved, rather than by a flag a caller passes. That
   exemption belongs to the gate and is exercised by the suites that call it over a pair; `score`
   itself cannot take it, because the input list it hands the gate carries each entry's path under
   `paths.oracle` as well, so a verb run over a corpus tree is never wholly fixture-borne even when
   the tree is one. Fail-closed in the direction that matters: the verb's answer to a corpus is the
   refusal.
5. **A page that admits no SSIM window makes the whole document refuse itself.** §3.1 types
   `SsimPerPage` as `IReadOnlyList<double>`, which has no way to say "this page has no measurement",
   and step 4 hands step 6 no list at all when any one page admits no window — a page under 11 px in
   either raster axis, about 5.3 pt at 150 dpi — rather than inventing a value for it or shortening
   the list and misaligning every page after it. Step 6 therefore composes `[]`, which is also what a
   stop before step 4 carries, and the two would be byte-identical: no finding, no diagnostic, and a
   band computed over nothing. So **`HRN010` refuses the one a stop does not explain**, and it asks
   the question by the *code* rather than by a severity. **Exactly one §3 stop reaches step 6 having
   counted a page: step 3's, which compares the two counts and records `C-PAGE-COUNT`.** Steps 1 and
   2 stop before anything is counted and carry `pages` `{0, 0}`. So an empty `ssimPerPage` beside a
   non-zero `pages.candidate` and no `C-PAGE-COUNT` describes a run that cannot exist, and a
   post-emit self-check is exactly where a document that cannot describe its own run is caught.
   **A severity will not do the same work**, and the pipeline's own order is why: step 5 runs inside
   `DiffPipeline` and step 4 after it, so a step-5 `C-TEXT-NUM` sits in the findings *while step 4
   measures* — a file with a numeric typo and one page too small to measure would carry a CRITICAL,
   an empty list and a lost measurement at once, and a rule reading "carries no CRITICAL" would pass
   a document that asserts a stop while exhibiting the step that stop precludes. The page itself is
   named on stderr beside the refusal, with the window count, because no field of §3.1 can carry it —
   and that pairing is structural rather than lucky: a page can only be named when step 4 ran, step 4
   only runs when no stop fired, and a run with no stop carries no `C-PAGE-COUNT`, so every document
   with a page to name is refused. Which shape §3.1 should grow for this is `OPEN-24`.

**Amended 2026-11-22 (RE-640): RUBRIC §8's honest-flagging test, where its inputs come from, and
what it does to the run.** It is the second criterion of the M1 engine-alpha gate and it is not a
step of §3: §3 measures a render against an oracle, and §8 measures a *report* against a corpus
file's own tags. The scoring verb runs it once per file, after step 6, from three inputs it already
holds — the entry's `meta.yaml` `features` list (§1.3), the compat report step 1 captured (FS-09 §2),
and the profile of §2.5 — plus two run-wide ones: `spec/features.yaml`, for the milestone every tag
carries, and `release` in `spec/harness-config.yaml`, for the boundary. Five things follow, and they
are stated here because none of them is derivable from RUBRIC §8 alone.

1. **The milestone set is derived from the registry and the pin, never listed.** *O(f)* is every tag
   whose milestone is beyond the release under test, or OUT; the vocabulary is `spec/features.yaml`'s
   and its order is FS-00 §7's. A run does not get to choose the boundary and a source edit is not
   how it moves — which is why `release` is a pin beside the oracle build rather than a constant.
   What a release *other than M1* commits to is `OPEN-29`.
2. **The result is not in `score.json`.** §3.1's shape is closed and is validated field for field
   after it is written (`HRN010`), so a sixth list in it would be a `schemaVersion` bump for a value
   that is not a measurement of the render. The per-file outcome and the run's aggregate go to the
   verb's verdict on stdout, and each miss is an `HRN012` on stderr naming what was not reported and
   what the report said instead.
3. **One miss fails the run, whatever the bands say.** `HRN012` is error severity, so §4.2's exit 1
   follows, and RUBRIC §8 makes that unconditional — "any honest-flagging failure is a release
   blocker at every gate, regardless of visual scores". A file that renders byte-identically to its
   oracle and does not declare what it could not render is a failing run.
4. **A tag no registry entry declares stops the run rather than shrinking *O(f)*.** Its milestone is
   unknown, so it is neither inside the set nor outside it, and a run that passed over it would let
   one typo delete a file's whole obligation. The code is §1.3 rule 3's own, `HRN006`.
5. **A file whose run produced no compat report is recorded, not judged.** §8's subject is "the
   compat report produced for *f*"; there is none, so there is nothing to test and nothing to count.
   The absence is named on stderr and in the verdict — the rule step 4 already states for a region
   source that could not produce its set, one level up: a population that was measured and one that
   was never read give the same percentage and mean opposite things. The file's own failure is the
   `C-RENDER-FAIL` beside it.

**Chart/CF attribution produces a review report, and `OPEN-4` says what is in it.** The candidates
this front flags — every `M-CHART-STRUCT` and `M-CF-VISUAL`, and every finding whose `Region`
intersects a chart probe box or a CF range — are written for a corpus file as `adjudication.json`
beside its `score.json`, one row each, with the two reviewer fields, the verdict and the date left
empty. Nothing in the harness fills them. A flagged candidate is a finding in `score.json` at its
RUBRIC severity before any reviewer sees it: a candidate the reviewers reject was counted and can be
waived (§4.2), while one held back until two people looked at it would be a file scoring better than
its measurements for as long as nobody did. Fixtures get no such report — §3.1's own sentence makes
a committed expectation the adjudication, already made.

### 3.2 Page 1 against page 1 (added 2026-12-29, RE-1436)

What a person does who lays the two documents side by side. Every scoring run writes it as one table,
`page-1.md` for people and `page-1.json` for programs, beside its scores; `--table <dir>` writes a second
copy, which is how `data/benchmarks/` gets its own. It is measured from the two documents and beside
steps 1 to 6, not inside them: those stop where RUBRIC tells them to, and a file whose documents differ in
length would have no number and no reason. It moves no finding, no band and no threshold.

**Alike, 0 to 100** (`PageLikeness`). Of everything that is on the two sheets, how much is the same in the
same place.

- The page's mean SSIM does not answer that. Most of a page is white paper, and white paper is alike
  everywhere: `PUB-0082`, four numbers that stood 28 pt too high until RE-1890, had a mean SSIM of 0.999
  and band B.
- Both first pages are rasterised at 150 dpi, padded to a common extent and halved five times. At each
  of the five sizes, and for each colour channel, SSIM is taken over RUBRIC §2's window. With
  *d(a, b)* the sum of 1 − SSIM over all windows and *w* a white page, the size's likeness is
  1 − *d*(excel, ours) / (*d*(excel, *w*) + *d*(ours, *w*)), not below 0. A window that is white on both
  sides adds nothing to either sum. The number is the mean of the five, in percent, to one decimal.
- 100 is given to equal pictures only; anything else ends at 99.9. An empty sheet gets 0, and so does a
  page whose whole content stands somewhere else. A page that is right but for half a point keeps
  about 95, one two points off about 75, one ten points off about 50.
- Every one of the 332 public exports of fewer than about 5 MB was compared with itself: 100, no word
  missing, no reason.

**Words**: how many words and numbers of Excel's document are missing from ours, and how many are too
many.

- *Over the whole document* they are counted in the text of the two PDFs. Step 5b compares two lists, and
  two things are a difference in a list and none on paper. A line cut into words at other places (`Key Not
  Found`, `KeyNotFound`) is the same text: a run of unpaired words that reads the same without its blanks
  is paired. A word that only changed places in the list, because its cell stands a point or two higher
  than its neighbour's, is there: equal words are paired when the second stands within 12 pt of where the
  nearest paired word went. Both rules pair equal text only.
- *On page 1* a word must also be seen (`WordVisibility`). A PDF's text holds a word whole that a cell's
  border cuts, that a shape covers or that is black on black. So every letter of a paired word is looked
  for on the two rasters. A word that Excel shows whole and we do not is missing: a letter counts as gone
  when a quarter of its width or height has no ink of its own. A word Excel cuts off too is not held
  against us, and a letter under other ink may pass for shown, so the count is a lower bound. Behind page 1
  there is no raster, and only the text is counted.
- **The rubric's scoring uses neither.** RUBRIC §2 defines a matched pair by step 5b's alignment alone,
  and what counts there changes with a new version of that signed document. The two therefore disagree now
  and then: a file can hold every word here and have a text finding there.

**The first reason** is the first difference in reading order, not the worst. A page goes wrong at one
place and stays wrong after it. In this order: no document; nothing in Excel; another paper; then word by
word from the top left, the first that stands more than 4 pt (RUBRIC M1) from its place, is missing,
cannot be seen whole or reads differently; a word too many; the number of pages; and, when none of these applies, the rubric's
worst finding that is not MINOR. A file that is not acceptable always has one.

**A file without a number** says why. Excel does not open it: Excel's reason. Neither side prints
anything: `nothing to print`, no band, no `score.json`, and it counts against nobody, because an empty
workbook is a question both sides answered alike. If only the engine prints something, that is RUBRIC C1
and a likeness of 0.

**Confidential files are in the table as numbers only**, in a second summary, never as a row (§1.6).

---

## 4. CI integration and gating

### 4.1 PR-time gate (every merge to main)

1. All golden-IR fixture tests (xUnit, `spec/fixtures/**`) — hard fail on any mismatch.
2. Smoke corpus: all files with `smoke: true` (target ~30, one per feature area minimum) run through the full pipeline on both profiles, budget < 10 minutes. Any file scoring below its baseline band fails the PR.

**Amended 2026-11-22 (RE-650): rule 1 is `build.yml`, rule 2 is `corpus-smoke.yml`, and the two are
separate workflows because rule 2 needs the corpus and rule 1 must not.** Rule 1 has run since the
first fixture landed and is not duplicated: `build.yml` runs the whole suite and the test gate over
it. Rule 2 is `harness run --smoke`, whose selection is every entry whose sidecar reads
`smoke: true`, whose comparison is §4.2's — the same key, the same regression test, the same waiver
clause, because a PR gate judging bands by a different rule than the nightly would fail what the
nightly passes — and which writes nothing back: the baseline ratchet and the freeze of §4.2 belong to
the nightly, and a pull-request branch that ratcheted the baseline would be a branch raising its own
bar.

**The budget is enforced in the verb, not by a job timeout.** `harness run --smoke` reads a clock at
the point the run starts and takes `HRN018` when the whole invocation — corpus scan and both profile
legs — reaches ten minutes, naming the budget and what the run took. A workflow `timeout-minutes`
would cancel the job instead, which produces no verdict, no artefact and no sentence saying what the
budget was. It is one of exactly two things the `harness` tool's own code reads a clock for; the
other is the waiver expiry of §4.2. (`intake`'s guarded parse meets a third — FS-12 §8's wall-clock
deadline — but that is the *engine's* clock, inside a limit set the screen runs under.)
`tests/Rendlio.Harness.Cli/README.md` §15 carries the whole of the carve-out and its cost.

**Armed only where the corpus is, and visibly skipped where it is not.** The corpus lives in a
private Azure Blob container and PR runners have no access to it by design (§1.1), so
`corpus-smoke.yml` mirrors `corpus-nightly.yml`'s arming exactly: a repository variable
(`SMOKE_ENABLED`) plus the self-hosted `[self-hosted, corpus]` runner, neither of which exists yet.
What the workflow adds is that an unarmed run is **loud rather than absent**: a job that always runs
writes into the pull request's own summary that the smoke gate measured nothing and why. A skipped
job is reported as success to a branch-protection rule, so a gate that were merely `if:`-ed away
would read to every reviewer as a gate that passed.

### 4.2 Nightly full-corpus run

1. Nightly, both profiles, full public corpus on the standard runners; confidential corpus on the confidential runner.
2. Per-file verdict bands are compared against `spec/corpus-baseline.json` (keyed by file id, profile, rubric version).
3. **Regression = any file whose band letter worsens** (A→B, B→C, C→D, or any new CRITICAL). A regression fails the nightly run, auto-files an issue with the `worstFindings`, and freezes merges to main until the regression is fixed, the baseline is legitimately re-approved (oracle re-baseline, §2.4), or a waiver is recorded in `spec/corpus-waivers.yaml` (requires two maintainers, a written rationale, and an expiry date; expired waivers fail the run again).
4. Band improvements update the baseline automatically and are listed in the nightly summary.

Harness process exit codes (distinct from engine exit codes): 0 = pass, 1 = gate failure (regression/coverage/honesty), 2 = infrastructure error.

**Amended 2026-11-22 (RE-650): rules 2–4 are `harness run --nightly`, and five things this section
left to be decided are decided here.** The arithmetic is `NightlyGate` and it measures only — the
bands are RUBRIC §6's, computed from each file's own findings before the gate sees them.

1. **The key is all three fields, and a rubric bump is not a regression.** Rule 2 keys the comparison
   on file id, profile and rubric version. A recorded band whose `rubricVersion` is not this run's is
   therefore not comparable at all, and the run treats it exactly as it treats a file the baseline
   has never seen: the band is recorded afresh, the row is reported in the summary under its own
   count, and nothing about it fails. The alternative readings both fail: comparing across rubric
   versions measures two documents against each other, and refusing to compare while still calling
   the difference a regression would fail the whole corpus on the day a rubric moves.
2. **"or any new CRITICAL" is an independent disjunct, and that is `OPEN-31`.** For every file that
   is not already at band D the clause adds nothing — a first CRITICAL is a move to D and RUBRIC §6's
   letter rule already catches it. It bites only for a file at D whose CRITICAL count rises, and the
   two documents do not agree on their face about that case: RUBRIC §6's own regression sentence is
   about letters, while this rule adds four words that would otherwise be inert. The gate implements
   the stricter reading — a rise in the CRITICAL count is a regression at equal band — which is why
   `spec/corpus-baseline.json` records the count beside the letter. **Rule 4 is read symmetrically
   with it**: a CRITICAL count that *falls* at an equal letter is an improvement and is ratcheted
   through, because a fall the baseline never recorded would leave a later rise back to the old count
   invisible — the strict reading would fire once and never again. `OPEN-31` carries the ruling that
   would settle both halves; they stand or fall together.
3. **A waiver covers one file under one profile, and never moves the baseline.** §2.5's two profiles
   are two measurements, so waiving both is two rows, two rationales and two sets of signatures. A
   live waiver suppresses the failure and nothing else: the row is still reported as a regression in
   the verdict and in `gate.json`, and rule 4's ratchet does not touch it — a waived regression that
   re-baselined itself would convert a dated, signed suspension into a permanent lowering the moment
   the waiver expired. "Two maintainers" is read as at least two DISTINCT names, because a third
   signature is not less authorisation than two. A waiver missing any of §4.2's three requirements is
   a configuration error under exit 2 and not a waiver read one way or the other. An expired waiver
   is `HRN019` whether or not it is still covering anything, so a row that has quietly stopped
   protecting a file is visible rather than dead config nobody re-reads.
4. **The freeze is a committed marker, and what enforces it is written down.** `spec/merge-freeze.json`
   is the state; `build.yml` reads it and fails while it says frozen, which blocks any pull request
   whose checks are required and reddens the next build of `main`. That read is deliberately
   **fail-closed**: a marker that is missing, malformed or carries a non-boolean `frozen` fails the
   build, because a freeze state nobody can parse is not a state anybody may build past. Nothing in
   this repository can block a **local fast-forward push**, which is how `main` is merged today, and
   the marker does not claim to. Per-file rows in the marker, in the auto-filed issue and in
   `gate.json` are public tier only, with the confidential tier carried as a count — §1.6 admits
   aggregates and forbids rows, and all three of those documents are published.

   **A freeze lifts only for the pairs a run measured, and that is stronger than "the run was
   clean".** Rule 3 lifts a freeze when the regression is *fixed*, and a run establishes that for a
   file only by comparing it. A nightly can complete with a file missing from its verdict in four
   ordinary ways — the file's oracle has not been exported yet (`HRN002` is *warn*, so the run stays
   green); its render errored (the run goes red but produces no band); a step of §3 threw over it
   and the scoring loop contained the throw; or it was still inside §3 when §3's per-file budget
   expired and the loop abandoned it (`HRN024`). The last two are the case **amended 2026-12-04
   (RE-1432)** and both take exit 2 — and a marker cleared on any of the four would let the file
   that froze `main`
   last night lift its own freeze by not being looked at. Neither of the last two was on this list
   before RE-1432, for one reason with two halves: a throw ended the whole run, and a file that never
   finished ended it by never letting it get to the end, so in both cases there was no completed
   nightly for a file to be missing from. A run that measured part of a corpus gates that
   part and carries the rest forward; one that measured none of it still returns before the writer,
   which is the all-or-nothing guard in the paragraph above and is unchanged.
   So the marker's `files` is a list of `(fileId, profile)` keys rather than a sentence, and a
   nightly carries forward every pair it did not measure: the freeze stays on, the carried pairs are
   named in the verdict, in `gate.json` and in the job summary, and the reason line says they went
   unmeasured rather than that they regressed. Only a regression files an issue — a freeze held by a
   carried pair was already filed the night it was recorded. The confidential COUNT is carried whole
   and never lifted automatically: §1.6 records no id behind it, so nothing can re-measure it, and
   clearing that freeze is a maintainer editing the file — rule 3's "legitimately re-approved" arm,
   done by hand.
5. **The write-back is the workflow's, and it is a direct commit.** `harness` starts no process, so
   it writes the updated baseline, the marker and the issue body as files; `corpus-nightly.yml`
   commits the first two to `main` and creates the issue with the `gh` CLI. A direct commit and not a
   pull request, because rule 3 freezes merges *now* and rule 4 says the baseline updates
   *automatically* — both become "when somebody merges a bot's PR" under any other arrangement. It
   needs `contents: write` on that workflow and a ruleset that admits the Actions app; if the push is
   refused the step fails loudly and the issue is still filed, so the freeze signals even where it
   could not be recorded.

**One consequence of point 4 that this section did not state, and now does: a confidential file has
no band baseline, and today it has no band at all.** `spec/corpus-baseline.json` is committed and
reviewable, so a row in it names a file by id — which is the per-file row §1.6 forbids in every
document it forbids anything in. The reader therefore refuses a `CNF-` row, and refusing one makes
the whole read fail, so no baseline the gate ever sees can contain one; rule 4's ratchet skips a
confidential row for the same reason.

What that leaves, stated exactly rather than optimistically. **Today** a confidential entry never
reaches the gate: the oracle backlog refuses it under `HRN008` before any candidate is rendered, and
that fails the *leg*, so no band exists to compare. **If one were ever measured** — which needs
§1.6's confidential runner, and M1 onboards no such file (`OPEN-5`) — it would find no comparable
baseline and read as `Introduced`, which is not a regression and does not fail the gate. So the
confidential counts in the freeze marker and in `gate.json` are **0 by construction**: they are
defensive, they are what §1.6 admits an aggregate may carry, and they become load-bearing only when
that runner brings a baseline store of its own. That store is `OPEN-5`'s question, not this
section's. `RunVerbTests` covers both halves — the refusal end to end, and the composition of the
three published documents over a hand-built confidential row, which is a defensive test and not
evidence that a run can produce one.

**Amended 2026-11-28 (RE-1274): a band CAN now be measured on the registered machine, and `run` still
refuses to gate on one.** §1.6's store exists, so `harness score --ids CNF-nnnn` on the machine
`confidentialRunner.machine` names does produce a band, and writes it under that store. What has not
moved is this rule: `run --nightly` and `rebaseline` read no store on any machine, so a confidential
entry still never reaches the gate and the counts above are still 0 by construction. The reason is
the paragraph two above — `spec/corpus-baseline.json` is committed, a row in it names a file by id,
and there is nowhere else for a band baseline to live that §4.2 knows how to read. Where a
confidential band baseline lives, and whether these two verbs may read the store to find one, is
**`OPEN-34`**; until it is decided, both refuse a `CNF-` entry exactly as they did before a store was
registered. The one sentence that has gone stale is the aside "M1 onboards no such file (`OPEN-5`)":
`OPEN-5` is signed off for the workstation, so onboarding is now gated by the intake procedure rather
than by that row.

**Three gates sit in front of all of it, in this order.** `harness score` refuses every corpus file
with exit 2 while RUBRIC §12 is unsigned (§3.1), then again while no oracle build is pinned (§2.3),
and then again while the font profile it would render under is not a verified closed set (§2.5).
§12 was signed on 2026-11-27 (RE-1144) and the oracle build was pinned the same day at the rig's
commissioning (RE-1143), so on this repository today it is the third that answers — `ms-fonts` is
unregistered, its lock records no font, `FNT003` — and `run --nightly` still produces no band, compares nothing, and
touches neither the baseline nor the marker, saying so in one line rather than reporting a clean
corpus. The first population of `spec/corpus-baseline.json` is the first clean run after a rig
exists: every file is `Introduced`, every band is recorded, and no row is a regression, which is what
makes the committed empty baseline the honest starting state rather than a stub.

---

## 5. Scoreboard data flow (URS WEB-05)

1. The nightly run aggregates all `score.json` files into `data/benchmarks/<yyyy-MM-dd>.json` and updates `data/benchmarks/latest.json`.
2. Aggregate schema (sketch): `{schemaVersion, generatedAtUtc, engine{version}, oracle{excelBuild, channel}, rubricVersion, profiles: {"ms-fonts": ProfileAgg, "ofl-only": ProfileAgg}, competitors: [CompetitorAgg]}` where `ProfileAgg = {files, bands{A,B,C,D}, acceptablePct, g1{denominator, acceptable, pct}, honestFlagging{files, pass, pct}, perArea{<AREA>: {files, acceptablePct}}}` (`perArea` derived from `meta.yaml` feature-tag prefixes). `CompetitorAgg` adds `{name, version}`.

   `honestFlagging` is computed per profile by `score` (§3.1's amendment of 2026-11-22), so this row aggregates a number rather than deriving one: `files` is RUBRIC §8's own population — the files with a non-empty *O(f)* that were evaluated — `pass` is how many of them met it, and `pct` is the percentage §8 requires to be 100. An empty population has **no** percentage rather than 100 %: "100 %" over no file asserts that every file passed a test no file took. It is also not the run's verdict on its own, because §8's definition of "*f* passes" puts no *O(f)* restriction on the `ofl-only` substitution clause — a file outside this population can still fail §8, and does so as `HRN012` and exit 1.
3. Per-file rows are published for public-tier files only; confidential files appear solely inside aggregate counts (§1.6).
4. The marketing-site build (M2) reads `data/benchmarks/` at build time and renders the public fidelity scoreboard, always showing BOTH font profiles side by side (URS ENG-22) plus the Excel build the oracle used.

**Amended 2026-11-22 (RE-655): `export-benchmarks` is the ninth implemented verb, and what the
sketch of rule 2 becomes when something has to write it.** Four things follow, and the first two are
fields rule 2 does not name.

*Rule 3's per-file rows are `perFile`, and they are the last member of `ProfileAgg`.* Rule 2's sketch
has no list of files and rule 3 legislates one, so the field is added where the sketch left the gap
rather than left to a site build to invent: one row per PUBLIC-tier file — `{id, band, acceptable,
criticals, majors, minors, g1, honestFlagging}` — ordinal by id, and a confidential file is counted by
every number above it and named by nothing in it. Appended after `perArea` so rule 2's own order is
the order it wrote. The rule is enforced twice over: the composer filters the tier, and §1.6's
isolation guard reads the whole rendered document before a byte of it reaches the disk, so a `CNF-`
id in any row is `HRN008` and the run stops rather than producing a file somebody has to un-publish.

*The aggregate records its own lineage, in a `run{date, previous}` block after `rubricVersion`.* The
evidence pack asks for two consecutive clean nightly runs, and consecutiveness is not otherwise a
property of these files: `date` is the dated file's own stem and `previous` is the stem of the newest
dated aggregate that was already in `data/benchmarks/` when the run started, so the chain is walkable
from the tree with no build log. What the block deliberately does **not** carry is a boolean saying
the run was clean — the predicate that decides that is §4.2's band-regression gate over
`spec/corpus-baseline.json`, which belongs to `run --nightly`; a field filled from a gate that has not
run would be an assertion this verb cannot make, and every number a reader judges cleanliness by is in
the same document anyway.

*`CompetitorAgg` nests its `ProfileAgg` rather than flattening one.* Rule 2 writes that it "adds
`{name, version}`", which a flattened record satisfies by carrying a second copy of all seven
`ProfileAgg` members — two declarations of one shape, and a scoreboard that has to read a set of
measurements twice. The emitted shape is `{name, version, results: ProfileAgg}`: the two added fields
where rule 2 puts them, over one declaration of the thing they are added to. The array is empty on
this repository and by construction, per §6's amendment of the same date.

*The canonical form, and the one value that is not a function of the inputs.* Key order is rule 2's
own, camelCase, both objects keyed in a declared order — `profiles` in the two §2.5 names' order,
`perArea` in FS-00 §7's thirteen areas, each present even where the run tagged no file in it, because
a fixed key set is what lets a scoreboard read one shape and an area with no file says so with a null
percentage rather than by being absent. Percentages are rounded once, in the document, to one
decimal, away from zero — RUBRIC §10 publishes its own that way (89/97 = 91.8 %) and the evidence pack
copies these fields rather than recomputing them, so a number rounded twice by two readers would be
two numbers. A percentage over an empty population is `null` and never 100, the rule the
`honestFlagging` paragraph above already states, applied to `acceptablePct` and `g1.pct` too. LF, no
BOM, one trailing newline. Everything else is a pure function of the run tree: `generatedAtUtc` is the
only reading of a clock anywhere in `tests/Rendlio.Harness.Cli`, it is supplied at the entry point,
and two exports of one tree differ in that field and nowhere else.

*What it refuses, and why an aggregate is never partial.* Its refusals are `score`'s: §3.1's
rubric-signature gate is checked before the corpus root is resolved, before the registry is read and
before a single `score.json` is opened — an aggregate is the scoreboard's own input, so producing one
while RUBRIC §12 is unsigned is precisely what §12 forbids, and a refusal issued after the file had
been written would be a refusal to *publish*. (§12 was signed on 2026-11-27, RE-1144; the gate is
unchanged and re-arms the moment `rubric.signedDate` is null again. It is no longer what this verb
answers. **Nor is the empty tree, since 2026-12-04**: the first confidential batch was scored under
`ofl-only` on the registered store (RE-1275) and this verb aggregated it, so what a reader meets
depends on where they are standing — on the registered machine, a written aggregate; in a checkout,
where `runs/` is git-ignored and absent, still the empty-tree exit 2. Under `ms-fonts` it is neither:
a scoring run stops at §2.5's font-profile lock before a candidate is rendered, so that profile's
half of every aggregate is counts of zero and percentages of null.)
Past the gate, a run whose tree holds one document that fails
its own schema check (`HRN010`), one scored id the corpus has no sidecar for (`HRN005`), one tag no
registry entry declares (`HRN006`) or one score measured against a build that is not the pinned one
(`HRN003`) writes **no** aggregate at all and exits 1: a percentage is a statement about a population,
and one silently short by a file is worse than none. A run tree holding no `score.json` is exit 2 —
nothing was aggregated, and a run that judged nothing never exits 0.

**Amended 2026-12-09 (RE-1444): what "all `score.json` files" in rule 1 is a quantifier over.** Rule
1 says *all*, and until a tree held more than one run that was the whole of the rule. It is a walk
over `runs/<engineVersion>/<profile>/<id>/` under both roots — `paths.runs` and, on the registered
machine, the store's — and those trees accumulate: `score` writes a run under the version the binary
reported, so a machine that has scored twice from two commits holds two run trees and a machine that
has scored the same corpus into both roots holds one file twice. Neither is a fault in the tree.
What rule 1 means is therefore stated rather than left to the walk: **the aggregate is over one
run** — one `<engineVersion>` segment of the engine under test, holding at most one `score.json`
per `(engine, profile, id)`. Anything else is exit 2 under `OPEN-32`, which is the fail-closed
direction for the reason that row gives: the union publishes a figure no single run reproduces, and
the double count moves `files`, a band and every percentage over them while `perFile` names the file
twice. A competitor's runs are not a second run of the engine — §6 rule 3 makes its version its pin
and §1.2 keys `runs/` on the version alone, so §6's leg writes its own segment into a tree that holds
exactly one run of the engine under test.

---

## 6. Competitor benchmark runs

1. Same corpus, same oracle, same rasterise + score pipeline (§3 steps 2–6); only step 1 changes: the competitor adapter produces `candidate.pdf`.
2. Adapter contract: `public interface ICompetitorAdapter { string Name { get; } string Version { get; } Task<AdapterResult> ConvertAsync(string xlsxPath, string pdfOutPath, CancellationToken ct); }`. Adapters run in network-isolated Docker containers where the competitor ships on Linux; Windows-only competitors run on a dedicated benchmark VM.
3. Versions pinned in `tools/competitors.lock.json`: `{name, version, distribution (nuget|docker|msi), artefactSha256 or imageDigest, licenceRef}`. Every competitor `score.json` records the pinned version; a runtime version mismatch is HRN009.
4. Legal pre-clearance (URS COR-30 / GOV-03): before any named competitor result is published, legal review confirms the competitor's licence/EULA does not prohibit benchmark publication (or records the basis on which we proceed). The cleared list plus review record lives in `legal/benchmark-clearance.md`. Uncleared competitors may be run internally but never published. Candidate list and review are OPEN-6.
5. Competitor runs use the `ms-fonts` profile machine configuration and are re-run on every competitor version bump and every oracle re-baseline.

**Amended 2026-11-22 (RE-660): the internal plumbing, and the four things it settles.** Everything in
this section except the adapters themselves is built. What that means, rule by rule:

*Rule 1 is a fact about the code rather than a claim.* `harness competitors` resolves a pin, builds
its adapter and then calls the same entry point `harness score` calls, with that adapter in the place
the Rendlio Sheets CLI adapter would otherwise occupy — so steps 2–6 are not "unchanged", they are
the same code, and nothing below step 1 knows which engine it is measuring.

*Rule 2's `ICompetitorAdapter` is the step-1 seam, refined — not a second seam beside it.* §3 step 1's
`ICandidateAdapter` already declares this section's three members (`Name`, `Version`, `ConvertAsync`),
and the competitor interface derives from it, so there is one seam with two implementers. It adds one
member, `ReportedVersionAsync`, because rule 3's check happens at start-up and §6.2's three members
can supply only the pinned half of a comparison between two versions. `AdapterResult` is reused
verbatim and gains nothing for competitors — in particular no elapsed time: the harness contains no
clock, a duration is not a fidelity measurement, and §3.1's document has no field for one.

*A competitor adapter is constructed per corpus file, and is handed §3 step 1's render decisions.*
Rule 2's `ConvertAsync` carries a workbook and an output path; the culture, the reference date, the
font profile and its materialised directory — step 1's four decisions, of which the culture is per
file, since it comes from that entry's `meta.yaml` — can therefore reach an adapter only through its
construction. `harness competitors` builds one twice over: once from the pin alone at start-up, which
is asked only for its identity and rule 3's reported version because no corpus file is in hand yet,
and then once per file with that file's options, exactly as the engine's own adapter is built. An
adapter handed only its pin would render a whole corpus under whatever locale its container defaults
to while the engine's leg rendered each file under its sidecar's — every date and separator of a
`de-DE` entry would differ from the oracle, §3 step 5 would score real text findings, and §5's
scoreboard would report a gap produced by the harness rather than by either engine. Its raster-cache
key could not be written either: §3 step 1 makes candidate bytes a function of `(input, options,
engine version)`, so a key missing an option is two different renders sharing one entry. What a
competitor product cannot honour is a comparability limit its adapter's own record must state; that
it was told is not optional, and the identity an adapter answers with is re-checked against its pin
on every construction, not only on the probe.

*Rule 3 is split across two places, and deliberately.* `score.json` records the **pinned** version —
the `version` of the competitor's row in `tools/competitors.lock.json` — and the drift is `HRN009` in
the run's log. It cannot be anywhere else: §3.1's key set is closed and `HRN010` refuses a document
carrying anything it does not name. Composed, the pair is what makes a benchmark figure attributable:
the document says which build was asked for, and the log beside it says which one answered. The
manifest's rows are `{name, version, distribution, artefactSha256 or imageDigest, licenceRef}` as rule
3 writes them, with the pairing this amendment states: a `docker` row carries `imageDigest`, a `nuget`
or `msi` row carries `artefactSha256`, never both and never neither — a row naming two artefacts
identifies none of them.

*Rule 4's fence is mechanical rather than remembered.* `tools/competitors.lock.json` is committed
with `competitors: []`, and while it pins nothing, nothing can be run: a name the manifest does not
pin is refused as an infrastructure error (§4.2 exit 2) before any corpus is looked at. So no
competitor figure can exist to be published before `OPEN-6`'s legal review, and the aggregate's
competitor block is empty because there is nothing to put in it. **No adapter for any competitor is
implemented in this repository**, and that is the design: writing one means obtaining a competitor
build, which `docs/DEVELOPMENT.md` §5 makes an operator step and which `OPEN-6` gates besides. A
pinned competitor with no adapter is refused, naming the operator step. The execution context of rule
2 — network-isolated containers where a competitor ships on Linux, the dedicated benchmark machine
where it does not — and rule 5's re-run triggers are documented as the operator runbook in
`tests/Rendlio.Harness.Cli/README.md` §11, and nothing here provisions either.

---

## 7. Harness CLI verbs

| Verb | Effect |
|---|---|
| `harness validate` | Validate all `meta.yaml` sidecars and tier rules (§1.3) |
| `harness intake [--staging <dir>] [--report <path>]` | Run the intake procedure (§1.5) over the corpus tree, or — with `--staging` — sweep an operator staging tree of files awaiting triage |
| `harness coverage [--report <path>]` | Feature-tag coverage matrix + gap report (§1.7) |
| `harness oracle-export [--build <b>]` | Drive the rig runner for files lacking oracles under the pinned build (§2.2) |
| `harness rebaseline --old <b1> --new <b2>` | Oracle-vs-oracle diff + review report (§2.4) |
| `harness score --profile <p> [--ids ...] [--jobs <n>] [--table <dir>]` | Steps 1–6 for the given files (§3), and the page-1 table (§3.2). `--jobs` files are measured side by side, an eighth of the processors unless given; what is written does not depend on it |
| `harness pagecount [--ids ...] [--profile <p>]` | Step 1 and step 3's per-sheet compare for the given files, no rasterisation (§3); `--profile` defaults to `ms-fonts` |
| `harness run (--nightly \| --smoke)` | Full corpus (§4.2) or the `smoke: true` set (§4.1 rule 2), both profiles, gate evaluation |
| `harness competitors [--name <n>]` | Competitor runs (§6) |
| `harness export-benchmarks` | Aggregate to `data/benchmarks/` (§5) |
| `harness battery (--plan \| --score \| --aggregate) [--dir <d>] [--dataset <n>] [--sample <n>] [--seed <s>] [--run <id>] [--profile <p>] [--report <path>]` | Local fidelity battery over a directory of third-party or private workbooks (§1.8) |
| `harness pdfa-sample [--out <dir>] [--profile <p>]` | Render the committed corpus sample (`spec/corpus-sample.json`, `OPEN-20`) under FS-07 §1's `PdfProfile.PdfA2b`, for `tools/verapdf-gate` to validate — FS-07 §7's corpus half. `--out` defaults to `artifacts/pdf-a2b-corpus`; `--profile` defaults to `ofl-only` |

Two options are global rather than verb-specific, so they are not rows of the table above; every verb
accepts both. `--corpus <dir>` overrides the corpus root, which otherwise comes from `paths.corpus`
in `spec/harness-config.yaml`; `--repo-root <dir>` overrides the walk that locates `rendlio.sln`.
`--help` prints the grammar and exits 0. A command line that does not parse is an infrastructure
error (exit 2 per §4.2) and never a gate failure: the corpus has said nothing.

The grammar is settled here, complete, and a verb enters it only by an edit to this table in the
change that implements it. A verb whose work has not landed still parses and routes, and exits 2
naming itself — a dispatcher grown a verb at a time answers `harness rebaseline` with "unknown verb",
which reads exactly like a typo. The implementation lives in `tests/Rendlio.Harness.Cli` (assembly
`harness`); its README records the choices this section delegates.

**Amended 2026-10-27 (RE-612): `intake` is the ninth verb.** §1.5 is a five-step procedure with
checkable halves — permission evidence exists or it does not, a guarded parse passes or it does not,
the bytes moved or they did not — and until this amendment there was no verb to run them, so the one
step that had a gate (`harness validate`, step 4) was the only one anybody could be held to. The
operator staging sweep of the amendment of 2026-10-07 is the same procedure over a different
input shape, so it is `--staging` on this verb rather than a tenth. `--report` is on `intake` and
`coverage` alike because both produce a machine-readable artefact that another gate consumes: the
intake summary carries the step-2 verdicts and the step-5 oracle queue the scoreboard's backlog row
reads, and the coverage gap report is what corpus-growth work is planned from. Neither writes an
artefact by default — a verb that wrote files nobody asked for could not be run to look at something.

**`oracle-export` builds the queue; the export itself is a second binary.** The word "drive" in that
row is split across the two, and deliberately: `harness` is format-agnostic and holds itself to no
`Process.Start`, no clock and no Excel, so that two runs over one corpus write identical bytes and
the whole of it builds and runs on Linux CI. What it does is the half that is a pure function of the
corpus and the pin — which files lack an oracle under the pinned build (HRN002 each), which build was
asked for (HRN003 when it is not the pinned one), and which entries may not be exported at all
(HRN008, §1.6) — and it prints the `oracle-runner export` invocation that does the rest. The runner
is `tests/Rendlio.Harness.OracleRunner` (assembly `oracle-runner`), the only project in the tree that
drives Excel; it recomputes the same queue from the same code and carries §2.2's pinned settings and
its rule-1 retry loop. Its `plan` verb needs no Excel and no Windows, so the assembly is exercised in
CI exactly as `tools/fixture-verdicts check` is (ADR-013's scope limit).

**Amended 2026-11-21 (RE-631): `score` is the fifth implemented verb, and the first that may refuse
on a rule rather than on a fact.** It runs §3 steps 1–6 over the entries `--ids` names, or over
every entry in the tree, writing `runs/<engineVersion>/<profile>/<id>/` per §1.2: the candidate
render, its `score.json`, and — where the file has a chart or CF candidate — the `adjudication.json`
of `OPEN-4`. Every `score.json` is re-read and validated against §3.1 after it is written
(`HRN010`). What it will not do while RUBRIC §12 is unsigned is score a corpus file at all:
§3.1's rubric-signature gate is checked before the oracle pin, before the font profile and before any
candidate is rendered, and its refusal is exit 2 with the gate named. §12 was signed on 2026-11-27
(RE-1144) and §2.3's oracle build was pinned the same day (RE-1143), so today the verb's whole
answer to a corpus is the next refusal down from both — §2.5's font-profile lock, `ms-fonts`
unregistered, same exit 2, two gates later — which is the intended answer and is what its tests
assert, ordering included. The rig is the operator's
own licensed Windows machine with an interactive desktop session (§2.1), which no workflow and no
development worktree has, so `export` is operator-run by construction rather than by policy.

**Amended 2026-11-27 (RE-1145): `pagecount` is the tenth verb, and the cheapest measurement in §3.**
It runs step 1 and step 3's per-sheet half over the entries `--ids` names, or over every entry in the
tree, and prints one row per compared sheet plus a total row per file. It rasterises nothing, so it
does **not** evaluate step 3's document-level rule: that rule is defined over the two rasters, and a
`C-PAGE-COUNT` derived from the engine's own `pages.count` would be a different measurement wearing
step 3's code. The totals it prints are the sums of the two columns it read, labelled as such. It
writes no `score.json` and computes no band — what it emits is the finding list and FS-13 §4.2's
exit ladder: 0 when every compared sheet agreed, 1 when one did not or an error-severity diagnostic
was recorded, 2 for the refusals that leave nothing measured. **Five Warning-codes rows are reachable
from it, and no others**: `HRN002` for a file whose oracle has not been exported (warn — a backlog
item, so it is not counted and does not fail the run), `HRN008` for a confidential id under a public
path, `HRN005` for an entry whose workbook or `meta.yaml` is missing or invalid *and* for a sidecar
that carries no `sheetPages` — a v1, which is legal under §2.2 rule 3 and leaves this verb nothing
to compare — `HRN003` for a sidecar recording a build that is not the pinned one, which this verb
does not raise itself but reaches through the sidecar reader it shares with `score`: the backlog
screen has already compared that sidecar's baseline against the pin, so a disagreement at the read is
the file having moved under the run (§2.3) — and `HRN020` for a candidate render that wrote no
compat report. That last one is why
`HRN020` exists: the scoring path's word for a render that produced nothing is step 1's
`C-RENDER-FAIL` finding, and a verb that emits no `score.json` has nowhere to put a finding.
**It takes §3.1's rubric-signature
gate, for `score`'s reason**: a `C-SHEET-PAGE-COUNT` is a RUBRIC §3.1 CRITICAL about a corpus file,
and that section forbids *producing* one before RUBRIC §12 is signed, not merely publishing it.
`--profile` is optional here and required on `score`, because a page count is not a font-profile
measurement — but a render still has to be given a font directory, so the default is named in the
table above rather than chosen by the parser. **The measurement is step 3's, so `run --smoke` already makes it** — through the scoring legs §4.1
is composed of, which run §3 whole; this verb is not a second copy of the rule but the way to run
that one measurement without the four steps around it. A smoke run that scored a per-sheet divergence
therefore bands the file at D whether or not anybody typed `pagecount`.

**Amended 2026-11-22 (RE-646): `rebaseline` is the sixth implemented verb, and it is the one that
runs the §3 pipeline with no engine behind it.** It reads the two `oracle/<build>-<channelCode>/`
trees `--old` and `--new` name, runs §3 over every id both hold — old as "oracle", new as
"candidate", **step 1 skipped by construction**, because neither side is a render — and writes §2.4
step 3's review report to `runs/rebaseline/<oldBuild>__<newBuild>/`, in a machine-readable and a
human-readable form. `HRN011` carries the count of files worse than band A. The step-4 classification
columns are emitted empty: the harness measures, and this section gives it no rule with which to
decide whether a change is Excel's or the rig's. An id only one tree holds is reported and not
measured — §2.4 step 2 re-exports the *full* corpus, so a short tree is an export that has not
finished — and it does not fail the run, because refusing the whole run would withhold the review of
every file that did export. **Its refusals are `score`'s**: an oracle-vs-oracle diff over corpus
trees is scoring output, so §3.1's rubric-signature gate is checked before a tree is opened, with the
same path-based exemption for a run whose every input is a prepared tree under
`spec/fixtures/HARNESS/`. Exit 1 is reserved for an error-severity HRN — a tree that would not
rasterise, a text layer the reader refused, a page past the alignment bound; a diff that needs review
is exit 0, because a re-baseline is not a gate over the corpus.
**Amended 2026-11-22 (RE-640): `score` also runs RUBRIC §8, and it is the one thing it does that a
band cannot excuse.** After step 6 it evaluates the honest-flagging test over each file it scored,
from the sidecar's tags, the compat report step 1 captured and the `release` pin — §3.1's amendment
of 2026-11-22 states the rule and its five consequences. The verdict on stdout gains one block:
§5.2's `honestFlagging{files, pass, pct}` for the profile, then one line per file that failed,
naming every feature id and every `fonts.substitutions` record the report did not carry. Each of
those is an `HRN012` on stderr as well, with what the report said instead under it, and `HRN012` is
error severity — so one miss anywhere is §4.2's exit 1 on an otherwise clean corpus. A registry that
will not read is exit 2 like every other refusal upstream of the corpus speaking: without the
milestones there is no *O(f)*, and a run that scored on would report a clean corpus because it could
not compute a single obligation.

**Amended 2026-11-22 (RE-650): `run` is the eighth implemented verb, it is the only one with two
mutually exclusive modes, and it is the only one that reads a clock.** Its row now writes
`(--nightly | --smoke)`: exactly one is required, a line giving neither has not said which of §4's
two gates it is, and a line giving both has asked for a full-corpus run under a ten-minute budget,
which is neither. Both modes run every pinned profile of §2.5 and both apply §4.2's comparison; they
differ in which files run, in whether §4.1's budget applies, and in whether the run may write back —
only `--nightly` touches `spec/corpus-baseline.json` and `spec/merge-freeze.json`. The clock is
§4.1's budget and §4.2's waiver expiry, both of which the FS states as functions of wall-clock time;
everything else in the tool remains a pure function of committed inputs, and
`tests/Rendlio.Harness.Cli/README.md` §15 records the carve-out and its cost. What it answers over a
corpus today is `score`'s refusal, with one line naming it — §2.5's font-profile lock since
2026-11-27, with §2.3's oracle pin and §3.1's rubric-signature gate ahead of it and both cleared on
that date, because a gate producing bands under an unsigned rubric would be producing exactly the
results the signature exists to precede.

**Amended 2026-11-22 (RE-660): `competitors` is the seventh implemented verb, and it refuses for a
reason of its own.** It runs §6's benchmark: resolve the competitor `--name` names in
`tools/competitors.lock.json` — or every pinned one — check each build's version against its pin
(`HRN009`), and then run §3 steps 1–6 through `score`'s own entry point with the competitor adapter
in step 1's place. Its options are §7's row and nothing more: there is no `--profile`, because §6
rule 5 fixes competitor runs to the `ms-fonts` profile machine configuration and an option would be
something for that rule to disagree with. It is the one verb that reads its manifest **before** the
corpus root, for the reason `score` checks the rubric gate first: the manifest is committed and a
corpus root is a local checkout, so on a machine without one "no corpus" would be the only thing
this verb ever said — hiding the refusal that is the point. That refusal is its whole answer today,
because the manifest pins nothing (`OPEN-6`) and no competitor adapter is implemented; both halves
are §6's amendment of the same date.

**Amended 2026-11-22 (RE-655): `export-benchmarks` is the ninth implemented verb, and it is the one
that reads a run rather than making one.** It walks `runs/<engineVersion>/<profile>/<id>/` for the
`score.json` and `report.json` §1.2 names there, reads each entry's `meta.yaml` for the feature tags
RUBRIC §7's denominator and §8's obligations are computed from, and writes §5.1's two artefacts. It
renders nothing, scores nothing and re-judges nothing: every band is read off a document the same
`HRN010` self-check `score` applies has just accepted, and every honest-flagging verdict comes from
the pipeline's own evaluator over the same three inputs `score` hands it, so §5's aggregate and
`score`'s own verdict cannot disagree. Its options are §7's row and nothing more — the two global ones
resolve the corpus and the repo, and the run tree comes from `paths.runs` — and **its refusals are
`score`'s**: §3.1's rubric-signature gate is checked before the corpus root is resolved, before the
registry is read and before a single `score.json` is opened, so the verb's whole answer **to a run
tree that holds a score** is that refusal. What precedes the gate is the tree walk alone, and it has
to: the gate is given the list of documents the run would read, and that list is what the walk
produces. So a checkout, where `runs/` is git-ignored and absent, answers with the empty-tree refusal
rather than with the gate's — both are §4.2's exit 2, and the one an operator actually sees on this
repository is the first. The one thing it does that no
other verb in this table does is read a clock: §5.1 names the file by date and §5.2 gives it a
`generatedAtUtc`, and neither is carried by any input. It is taken at the entry point and nowhere
else, and §5's amendment of the same date states the rest of the canonical form.

**Amended 2026-12-02 (RE-1277): `battery` is the eleventh verb, and the only one whose population is
not a corpus.** §1.8 adds a fourth population beside §1.1's three tiers — a local directory of
third-party or private workbooks with no ids, no sidecars and no committed artefact of any kind — and
until this amendment there was no verb able to name one. It is a verb rather than a mode of `score`
because `score` cannot carry it: every step of that verb reads a corpus entry, and this population has
none by construction. Its own `--score` mode runs §3 steps 1–6 through the differential pipeline
directly, under §3.1's rubric-signature gate, §2.3's oracle pin and §2.5's font-profile lock in that
order, so the two verbs share everything below step 1 and nothing above it. Its three modes are one
verb for `run`'s reason: a plan, a score and an aggregate over one run id are one run, and three verbs
would be three places to spell that id. `--dir`, `--dataset`, `--sample`, `--seed`, `--run`,
`--profile` and `--report` are optional on the row and required per mode — `--plan` needs the first
four, `--score` needs `--run` and `--profile`, `--aggregate` needs `--run` — because the table's
option list is per verb and these requirements are per mode. The export half is
`oracle-runner battery-export`, for the reason `oracle-export` names: `harness` starts no process and
drives no Excel.

**Amended 2026-12-09 (RE-980): `pdfa-sample` is the twelfth verb, and the first whose requirement
belongs to another module.** FS-07 §7 closes its PDF/A-2b checklist with "veraPDF (approved, CI only)
runs on every PdfA2b fixture **and on the corpus sample**; **zero** failed rules is the acceptance
bar". RE-690 wired the fixture half and said so rather than claiming the row whole, because at that
time the phrase "the corpus sample" had no definition anywhere — the gap `OPEN-20` held. That row is
ruled, the sample is `spec/corpus-sample.json`, and its own closing sentence said what remained was
"the emission". This verb is that emission: it reads the committed list, refuses anything but the
whole of it, renders each entry through §3 step 1's argument vector with `--format pdfa` instead of
`pdf`, and writes one document per id for `tools/verapdf-gate` to validate. The verdict is not its
own — veraPDF is GPL and Java, `spec/dependency-policy.json` records it as never-a-dependency, and
this binary starts no process but the adapter's — so the split is the one `oracle-export` already
makes: the half that is a pure function of the corpus and the pins is a verb, and the outside
instrument is a workflow step.

It is a verb rather than a mode of `run --smoke`, whose population is the same thirty-one files,
because that verb's exit code is §4.2's **band** verdict against an oracle; one exit code answering
both questions would make a conformance failure read as a fidelity regression, and would put a
PDF/A-2b render behind §3.1's rubric-signature gate, which has nothing to say about ISO 19005-2. For
the same reason this is **the only rendering verb that takes neither §3.1's signature gate nor
§2.3's oracle pin**: it computes no band, writes no `score.json` and compares nothing against Excel.
It does take §2.5's font-profile lock, because a render still has to be given a font directory —
and `--profile` defaults to `ofl-only` rather than to `pagecount`'s `ms-fonts`, because PDF/A-2b
conformance is a property of how a document embeds whatever faces it used and not of which faces
those were, so the free choice is made in favour of the profile a runner can materialise from the
committed lock (ADR-014). `--out` defaults to `artifacts/pdf-a2b-corpus`, a sibling of the fixture
half's directory and never a subdirectory of it: that tree is cleared and asserted exactly by
`Fs07PdfA2bChecklistTests`, and the gate searches it recursively, so a corpus document inside it
would either be deleted or counted as a fixture.

**Where it runs, and where it does not.** `.github/workflows/corpus-nightly.yml`, after the fetch
this section's own `OPEN-20` resolution named as the precondition — never `build.yml`, which has no
corpus checkout. That job remains disabled behind `NIGHTLY_ENABLED` and still names a self-hosted
`corpus` runner and a `CORPUS_STORAGE_ACCOUNT` that do not exist, so the step is **written and
unexecuted**, and FS-07 §7 says so in those words rather than claiming a nightly has taken the bar.

---

## Feature registry entries

FS-13 is test infrastructure: it contributes **no** `F-*` entries to `spec/features.yaml` (that registry enumerates engine-rendered features consumed by the compat report). Harness deliverables are tracked with internal `H-*` IDs in the same table shape. Milestone values here track venture milestones (M2 appears because scoreboard/competitor deliverables are due at funnel launch); this does not extend the `F-*` registry enum.

| id | title | milestone |
|---|---|---|
| H-HARN-corpus-taxonomy | Corpus tiers, `meta.yaml` sidecars, intake + validation | M1 |
| H-HARN-corpus-100 | ≥100 corpus files, every M1 feature ID tagged in ≥3 files | M1 |
| H-HARN-oracle-rig | Licensed interactive Excel rig + pinned `ExportAsFixedFormat` runner | M1 |
| H-HARN-oracle-versioning | Build+channel-keyed baselines, re-baseline diff/review flow | M1 |
| H-HARN-font-profiles | Dual candidate profiles (ms-fonts, ofl-only), locked font sets | M1 |
| H-HARN-diff-pipeline | Rasterise/SSIM/region/text-diff pipeline emitting `score.json` | M1 |
| H-HARN-ci-gates | PR fixture+smoke gate, nightly band-regression gate, waivers | M1 |
| H-HARN-local-battery | §1.8's fourth population: local sampling, handles, aggregate-only output, leak guard | M1 |
| H-HARN-scoreboard-export | `data/benchmarks/` aggregation feeding site build | M2 |
| H-HARN-competitor-adapters | Pinned competitor adapters + legal pre-clearance flow | M2 |
| H-HARN-corpus-300 | ≥300 files, M1S/M4 tag coverage, chart-family counts | M4 |
| H-HARN-chart-cert-runs | Chart family certification measurement (RUBRIC §9) | M4 |
| H-HARN-corpus-1000 | ≥1,000 files incl. ≥100 CJK/RTL-locale files | M5 |

## Warning codes

Harness diagnostics use the `HRN` namespace, deliberately outside the engine `W1xxx–W9xxx` ranges: they never appear in user compat reports.

| Code | Severity | Message template | When |
|---|---|---|---|
| HRN001 | error | "Oracle export failed for {id}: {comError}" | Excel COM export throws or times out twice |
| HRN002 | warn | "Oracle baseline missing for {id} under build {build}; queued" | Scoring requested before oracle exists |
| HRN003 | error | "Excel build {actual} does not match pinned baseline {expected}" | Runner or scorer sees unpinned build |
| HRN004 | error | "Rasterisation failed for {pdf} page {n}" | pdfium returns an error |
| HRN005 | error | "meta.yaml missing or invalid for {path}: {reason}" | Sidecar validation failure |
| HRN006 | error | "Feature tag {featureId} in {id} not present in spec/features.yaml" | Unknown tag |
| HRN007 | warn | "Coverage gap: {featureId} tagged in {n} corpus files (<3)" | Coverage check |
| HRN008 | error | "Confidential file {id} referenced outside confidential runner paths" | Isolation breach attempt |
| HRN009 | warn | "Competitor {name} version drift: pinned {pinned}, found {actual}" | Adapter start-up check |
| HRN010 | error | "score.json schema validation failed for {id}: {reason}" | Post-emit self-check |
| HRN011 | warn | "Re-baseline diff: {n} files changed between {oldBuild} and {newBuild}; review required" | §2.4 step 3 |
| HRN012 | error | "Honest-flagging failure: {featureId} not reported in compat report of {id}" | RUBRIC §8 check |
| HRN013 | warn | "Region source {source} unavailable for {id}: {reason}" | A §3 step 4 region source cannot produce its set |
| HRN014 | warn | "Text order may be unreliable for {id} page {n}: {reason}" | §3 step 5a meets bidirectional controls, right-to-left script or private-use characters (OPEN-3) |
| HRN015 | error | "Text extraction failed for {id}: {reason}" | §3 step 5a's reader refuses a document pdfium opened; the file's text layer is not measured on either side (OPEN-22) |
| HRN016 | error | "Text alignment bound exceeded for {id} page {n}: {oracle} x {candidate} tokens exceed the {limit}-cell bound" | §3 step 5b's guard: the page is not aligned and the run fails |
| HRN017 | error | "Band regression for {id} under {profile}: baseline {baseline}, measured {measured}" | §4.2 rule 3: a file scored below its recorded baseline band, and no live waiver covers it. Both sides carry their CRITICAL count as well as their letter, because rule 3's second disjunct is invisible in the letters alone for a file already at band D |
| HRN018 | error | "Smoke budget exceeded: {elapsed} against the {budget} budget" | §4.1 rule 2: `run --smoke` reached the ten-minute budget. Measured in the verb rather than as a job timeout, so the failure names the budget instead of arriving as a cancelled job |
| HRN019 | warn | "Waiver for {id} under {profile} expired on {date}" | §4.2 rule 3: a recorded waiver is past its expiry. Warn because what fails the run is the regression the waiver has stopped covering — an HRN017 beside it; a lapsed waiver covering nothing fails nothing and is dead config to re-read |
| HRN020 | error | "Candidate render produced no compat report for {id}: exit {exit}" | §7's `pagecount`: the candidate render returned and wrote no FS-09 compat report, so the file has no `sheets[]` to compare and is not counted. A code of its own because the scoring path's word for this is step 1's `C-RENDER-FAIL` finding, which a verb emitting no `score.json` has nowhere to put; error, because the file was selected to be counted and was not |
| HRN021 | warn | "Battery file {handle} not opened by Excel: {reason}" | §1.8: desktop Excel declined a screened battery file. Warn because it is a count rather than a defect — §1.8's population is arbitrary third-party input, so a file Excel will not open is one row of the denominator the aggregate reports. The runner records an `HRN001` beside it for *why*; this one says the handle is not in the scored population |
| HRN022 | error | "Battery artefact {path} would carry a file identity: {what}" | §1.8: an aggregate was about to carry a `BAT-` handle, a ledger path or file name, a run of sixteen or more hexadecimal characters, the `--dir` root, the store root, the machine name or the account name. Error, and stronger than `HRN008`: §1.6 admits a confidential id at a destination inside the store, and this admits a file identity in an aggregate at no destination at all, because an aggregate carrying one would be the per-file record §1.8 forbids |
| HRN023 | error | "Raster budget exceeded for {pdf} page {n}: {w} x {h} px exceed the {limit}-pixel page budget" | §3 step 2's guard: one page is larger than the harness can pack into a raster, so it is not rasterised, the document is **not measured on either side** and no `score.json` is emitted for it (OPEN-36). Distinct from `HRN004`, whose "When" is pdfium returning an error and whose consequence is a band: this is the apparatus declining before pdfium is asked, and a band would publish the harness's own ceiling as a fidelity result — on the oracle side, as one against Excel. No finding, for `HRN015`'s reason |
| HRN024 | error | "Scoring budget exceeded for {id}: FS-13 §3 was still running after the {budget} budget" | §3's per-file budget: the run waited the budget out and the file was still inside steps 1–6, so the loop stopped waiting, left the work where it was and went on to the next id. The document is **not measured on either side**, takes no band and no finding, and no `score.json` is emitted for it (OPEN-37). Distinct from `HRN023`, which refuses a page *before* allocating on a bound this code can compute: this one is the run running out of patience, which is a fact about the machine and the load on it rather than about the document — and it is the only member of the family that can fire on a file that would have scored. The message names the budget and not an elapsed time, because a run abandons a file *at* the budget and an elapsed figure would differ between two runs by a scheduler tick |

## Fixtures

Harness self-test fixtures live under `spec/fixtures/HARNESS/` (directory reserved for pipeline self-tests; inputs are prepared PDF pairs plus an expected `score.json` fragment, not workbooks). Ten rows are not pairs, and each says so in its own README: `harness-meta-invalid` is a corpus tree for `harness validate`, `harness-rebaseline-drift` is two prepared **oracle trees** in the §1.2 shape with an expected `review.json` fragment, because §2.4 step 3 compares baselines rather than a document pair, `harness-baseline-gate` is a prepared baseline, waiver list and score set for §4.2's comparison, the four `harness-honesty-*` rows are the amendment below's, `harness-worked-example` is the second amendment's, `harness-sheet-pagecount` is the third's, and `harness-battery-aggregate` is §1.8's — a prepared ledger, plan, export document and per-profile score set, which is the shape `harness-baseline-gate` already has one document further on.

**Amended 2026-11-22 (RE-640): the inputs are prepared *documents*, and four rows read documents that are not PDFs.** The sentence above is written against §3's diff pipeline, whose two inputs are two PDFs. RUBRIC §8's honest-flagging test — which `score` runs beside step 6, per §3.1's amendment of the same date — reads a corpus file's `meta.yaml` and the compat report its run produced, and neither is a PDF; so the four `harness-honesty-*` rows hold a prepared `meta.yaml`, a prepared `report.json` and an `expected.honesty.json` fragment, with no pair and no `score.json` fragment. `harness-meta-invalid` and `harness-rebaseline-drift` were already rows of that kind, holding a corpus tree and two oracle trees. What is unchanged is the rule the parenthesis exists for and which every row obeys: **the inputs are prepared artefacts and never workbooks** — a workbook here would have to be rendered to become an input, which is the engine, not the harness.

**Amended 2026-11-22 (RE-655): one row's inputs are `score.json` documents.** §5's export measures nothing: its input is what step 6 already wrote, so the prepared artefact for a row about it is a `score.json` — three of them, for one sidecar, because RUBRIC §10 grades one file in three worlds. That the *expectation* of such a row is an aggregate rather than a score is why its fragment is named `expected.benchmarks.json`: a fragment named after the wrong document would be read by the wrong suite, which is the rule `harness-rebaseline-drift`'s `expected.review.json` already states.

**Amended 2026-11-27 (RE-1145): one row's inputs are an oracle sidecar and a compat report.** Step
3's per-sheet comparison (§3) reads neither PDF: its two sides are the `sheetPages` of an
`<id>.oracle.json` and the `sheets[]` of an FS-09 compat report, which is the same shape the four
`harness-honesty-*` rows already have one document further on. So `harness-sheet-pagecount` holds a
prepared `oracle.json`, a prepared `report.json` and an `expected.sheetpages.json`, with no pair and
no `score.json` fragment — the fragment is named after what the row expects, which is the rule
`harness-rebaseline-drift` states.

| Fixture id | Exercises | Key assertions |
|---|---|---|
| harness-identical-pair | Whole pipeline on byte-identical PDFs | ssimPerPage all 1.0; zero findings; band A |
| harness-pagecount-mismatch | Step 3 early exit | Single `C-PAGE-COUNT`; band D; steps 4–5 skipped |
| harness-number-typo | Numeric token rule | "1 234,56" vs "1 234,65" → `C-TEXT-NUM`; band D |
| harness-missing-word | Text diff | One missing token → `C-TEXT-MISSING` |
| harness-garbled-run | Garble detector | U+FFFD-laden run → `C-GARBLED` |
| harness-pagebreak-shift | Cross-page reconciliation | Tail tokens moved to next page → `C-PAGE-BREAK`, not `C-TEXT-MISSING` |
| harness-drift-5pt | Edge drift MAJOR | Column edge median dx = 5.0 pt → `M-EDGE-DRIFT` |
| harness-drift-3pt | Edge drift MINOR | dx = 3.0 pt → `N-DRIFT` only; band A |
| harness-ssim-degraded | SSIM floor | Blurred page, SSIM ≈ 0.95 → `M-SSIM-FLOOR` |
| harness-colour-delta | Region colour metric | CF probe region CIEDE2000 ≈ 8 → `M-CF-VISUAL` candidate flagged |
| harness-meta-invalid | Validation | Broken sidecar → HRN005, run fails |
| harness-rebaseline-drift | §2.4 step 3's oracle-vs-oracle diff | Two prepared oracle trees, three ids in both, one laid out 5.0 pt right in the new build → HRN011 count 1; the review list is that file alone, at band B |
| harness-honesty-pass | RUBRIC §8 met on a tag beyond the release | Sidecar tags one M4 feature; report carries it `unsupported` count 1 → passes, and is counted in `honestFlagging.files` |
| harness-honesty-miss | RUBRIC §8's absent entry | The report carries no `features[]` entry for the M4 tag → HRN012, run fails |
| harness-honesty-rendered | RUBRIC §8's excluded status | The entry is present with `status: rendered` → HRN012; naming the id is not flagging it |
| harness-honesty-substitution | RUBRIC §8's `ofl-only` clause | A family in `fonts.missing` with no `fonts.substitutions` row → HRN012, on a file whose tag arm passes |
| harness-baseline-gate | §4.2's gate arithmetic over a prepared baseline, waiver list and score set | Six measured rows: a multi-letter worsening and a new CRITICAL at band D are regressions, one of them waived and one released by an expired waiver (HRN019); a rubric bump reads as no baseline; the improvement is written through and the regressions are not |
| harness-worked-example | RUBRIC §10's worked example end to end | Three prepared `score.json` documents for one sidecar — §10's verdict row → band B and acceptable at the ≤ 2 MAJOR limit, counterfactual 1's numeric token → band D, counterfactual 2's third MAJOR → band C — each aggregated by §5's export; and §10's own G1 cardinals (120 files, denominator 97, 89 acceptable, 91.8 %, the other 23 all passing §8) |
| harness-sheet-pagecount | Step 3's per-sheet compare | A prepared v2 sidecar and compat report whose totals AGREE at 6 pages and whose sheets do not (2/3 and 4/3) → exactly two `C-SHEET-PAGE-COUNT`, each naming its sheet and both counts; the hidden third sheet (oracle 9, candidate 0) is excluded rather than a third finding |
| harness-battery-aggregate | §1.8's aggregate over a prepared battery run | A prepared ledger, plan and export document plus three prepared `score.json` + `report.json` pairs under one profile — bands A, B and D, the last of them a `C-RENDER-FAIL` stating exit 4 — aggregate to `expected.battery.json` exactly, twice, and the aggregate carries no handle, no path and no digest |

## Traceability

| URS ID | Covered by |
|---|---|
| COR-20 | §3 measures every quantity the signable rubric (docs/RUBRIC.md) classifies; `score.json.Verdict` implements its bands |
| ENG-22 | §2.5 dual font profiles; §5 scoreboard publishes both |
| WEB-05 | §5 benchmarks data flow into site build |
| COR-30 | §6 competitor benchmark legal pre-clearance before publication |
| GOV-03 | §6 legal review record `legal/benchmark-clearance.md`; §1.5–1.6 permission evidence and confidential handling |

## Open decisions

| # | Decision | Discovery task |
|---|---|---|
| OPEN-1 | ~~PDFtoImage/pdfium licence chain (MIT wrapper; bundled native pdfium binaries' exact licence + attribution/redistribution duties)~~ Resolved (RE-606): usable — `docs/adr/012-pdfium-rasteriser-licence-chain.md`. `PDFtoImage` is MIT and is pinned at **5.1.1**, `projects-only` to `tests/Rendlio.Harness.Pipeline` and the six projects that reference it, transitively (widened from the single project by RE-1047, which lifted the §3 pipeline into a library §7's `score` verb can call, and again by RE-1099 for the engine-side `tests/Rendlio.Render.Png.Tests`, which rasterises a PDF page for FS-07's `PNG/pdf-raster-agreement` row); the `bblanchon.PDFium.{Linux,Win32,macOS}` natives it loads are pinned at 139.0.7215. The natives' `Apache-2.0` nuspec expression covers the packaging only — the shipped binaries were enumerated component by component (pdfium core BSD-3-Clause AND Apache-2.0, plus FreeType, libjpeg-turbo, OpenJPEG, zlib, ICU, lcms2, AGG, Abseil, libc++), with no GPL/LGPL/MPL anywhere. Every duty is a duty of *redistribution*, and every project in that graph is `IsPackable=false` with none under `src/`, so none is triggered; moving a pdfium native into a shipped artefact re-opens the table as a bill and needs its own ADR. The version is 5.1.1 rather than the latest because `PDFtoImage`'s SkiaSharp floor is repo-wide under `CentralPackageTransitivePinningEnabled`, and 5.3.0+ would force a SkiaSharp 3.x → 4.x major bump on the engine. Fallback (own pdfium build, shelled out) not taken. | — |
| OPEN-2 | Excel update channel pin (Monthly Enterprise vs Semi-Annual Enterprise) | Run the 100-file corpus across two consecutive updates on each channel; measure oracle churn (files leaving band A in oracle-vs-oracle diff); pick the lower-churn channel; encode in rig config. **Owner: the operator** — the measurement needs their rig across two update cycles on each candidate channel, so it is calendar-bound rather than effort-bound, and it is blocked on `Rendlio.Harness.OracleRunner` (§2.2) plus the differential pipeline (§3), churn being defined as a band movement. **Documented fallback until then:** pin whichever channel the rig is on at registration and record it in the `docs/ops/oracle-rig.md` registration block; a build move still goes through §2.4. No churn figures have been measured on any channel. The one recorded Excel build, 16.0.20228.20190 on Current Channel, is a dev-workstation reading from the RE-33 probe run (the unpublished oracle-probe record FS-01-open-1-6-7-9 §1), not a rig pin. |
| OPEN-3 | Text-diff ordering normalisation for RTL and wrapped/hyphenated text | Build 10 probe fixtures (RTL sheets, wrapped cells, rotated text) in Excel; export; extract with PdfPig; observe token orders; encode comparator normalisation rules. **Owner: the operator** — the observation is of what *desktop Excel's own export* puts in the text layer, so it needs the licensed interactive rig of §2.1 and is blocked on `Rendlio.Harness.OracleRunner` (§2.2), as OPEN-2 and OPEN-12 are. Nothing in this repo can answer it: a synthetic RTL PDF written by the harness would only record what the harness chose to write. **Documented fallback, implemented (RE-627):** §3 step 5a's rule runs exactly as written — baseline grouping at 2.0 pt, lines top-to-bottom, tokens left-to-right within a line — and every page whose extraction carries a bidirectional control character (LRM, RLM, ALM, the LRE/RLE/PDF/LRO/RLO embeddings, the LRI/RLI/FSI/PDI isolates), a character from a strongly right-to-left block, or a private-use character takes **HRN014** naming the page and what was seen. Warn rather than error: the page is measured, and refusing it would put every right-to-left corpus file out of the run on a question nobody has answered. What the fallback rules out is the third option — ordering such a page by a rule this front invented and reporting the result as if the rule were settled. U+FFFD is deliberately not a trigger; a broken `/ToUnicode` is §3 step 5c's `C-GARBLED` and says nothing about order. |
| OPEN-4 | Automation level for chart/CF structural adjudication on non-fixture corpus files. **Documented fallback, implemented (RE-631):** the two-reviewer protocol of §3.1, and the harness adjudicates nothing. Step 6 flags candidates from the region metrics it already has — every `M-CHART-STRUCT` and `M-CF-VISUAL`, and every finding whose `Region` intersects a chart probe box or a CF range — and writes them for a corpus file as `adjudication.json` beside its `score.json`: one row per candidate carrying the code, the attribution, the rectangle and the measured detail, with `reviewerOne`, `reviewerTwo`, `adjudication` and `adjudicatedOn` empty for the two humans. A flagged candidate is a finding in `score.json` at its RUBRIC severity **before** any reviewer sees it, which is the conservative direction and the one §4.2's waiver procedure already fits. **No series-mark counting and no axis-label parsing is built**, here or anywhere: that is this row's discovery task, and building it before the prototype has run is the plan's named risk 5. | Prototype series-mark counting + axis-label parsing on 20 chart corpus files; if precision ≥ 0.9 vs two-reviewer adjudication, automate; else keep two-reviewer protocol. **Owner: the FS-13 front steward** (§7 of `docs/DEVELOPMENT.md`) — the prototype is effort-bound rather than calendar-bound, but it is blocked twice over: on the corpus holding 20 chart files with oracles (§1.7's chart-family counts are M4) and on RUBRIC §12's signatures, because measuring precision against two-reviewer adjudication means producing chart findings over corpus renders, which M1-WORK-PLAN §1.2 forbids until they exist. Not yet run; no precision figure exists on any file. |
| OPEN-5 | Confidential storage hardening detail (key management, audit alerting, runner network policy). **Decided 2026-11-28 (RE-1274), for the workstation and for nothing else.** The operator ruling recorded against RE-1156 signs this off with the registered rig of `docs/ops/oracle-rig.md` §1 as the confidential store: one rooted directory outside every checkout, on a machine over which no cloud-sync client runs (§2.1 rule 6; rule 5's disk encryption has not been confirmed there), with access being the operator's own Windows profile. `spec/harness-config.yaml`'s `confidentialRunner` block pins the machine and the store, §1.1's Confidential row and §1.2's layout are amended to it, and the registration record — the machine readings, dated, and what they were taken with — is `docs/CORPUS-INTAKE.md` §5. **What the sign-off does NOT cover is recorded as outstanding rather than waived**, in §3 of that record: the Azure container `corpus-confidential` and encryption at rest as a property of it, RBAC to a CI runner's managed identity plus at most three named maintainers, access logging and its alerting, a separate runner, and a confidential band baseline (`OPEN-34`). A security design doc for the container is still owed and is still this row's discovery task; what the decision removes is the block on accepting a first confidential file, not the design work. | Security design doc for `corpus-confidential`; steering sign-off before the first file is accepted **on that container** — the workstation store is signed off and recorded in `docs/CORPUS-INTAKE.md`, whose §3 is the list this task still owes |
| OPEN-6 | Competitor list + EULA benchmark-clause clearance (candidates: LibreOffice headless, Aspose.Cells, Syncfusion XlsIO, GemBox.Spreadsheet, SpreadsheetGear). **Owner: legal review**, per COR-30/GOV-03 — nothing in this repository can answer it, and reading a competitor's licence documentation to try is itself forbidden (`docs/DEVELOPMENT.md` §5). **Documented fallback, implemented (RE-660):** `tools/competitors.lock.json` is committed pinning **nothing**, and while it pins nothing `harness competitors` can run nothing — a name it does not pin is refused as an infrastructure error before any corpus is read, so §6.4's "never published" holds by construction rather than by anybody remembering it. **No adapter for any candidate is implemented**, here or anywhere: an adapter drives a competitor product, and obtaining one is an operator step this row gates. The manifest names no candidate either, including in its worked `example` row — a name in that file reads as a decision this review has not made, and `CompetitorLockTests` reddens on all five. What lifts the fallback is a decided list plus `legal/benchmark-clearance.md`, and then a pin whose `licenceRef` points into it. | Legal review per COR-30/GOV-03 of each licence's benchmark-publication terms; record cleared set + basis in `legal/benchmark-clearance.md` |
| OPEN-7 | SSIM parameter sensitivity vs the fixed 0.97 floor (window size, σ). **Documented fallback, implemented:** §3 step 4's parameters ship verbatim — 11×11 Gaussian, σ = 1.5, K1 = 0.01, K2 = 0.03, L = 255, stride 1, no downsampling — as FS-cited constants in `tests/Rendlio.Harness.Pipeline/Ssim.cs`, and they are **not** declared in `spec/harness-config.yaml`. That file is §1.2's pin list, its reader rejects an undeclared key, and putting a movable face on a number before anyone has measured it would invite the one edit this row exists to prevent: moving a parameter until a measurement comes out. The parameters move when the sweep says so, in a pull request against this module; **the RUBRIC floor itself does not move** in either case. | Parameter sweep over 50 seed pairs with known-good and known-bad renders; confirm the fixed 0.9700 floor separates them; then fix the parameters in harness config. **Owner: the FS-13 front steward** (§7 of `docs/DEVELOPMENT.md` — this is arbitration, not measurement on the rig, and it is effort-bound rather than calendar-bound now that the §3 step 4 metric exists). **The seed pairs are synthetic or fixture material and the sweep is not run against corpus files** — a sweep over corpus renders would be a fidelity result. While RUBRIC §12 was unsigned M1-WORK-PLAN §1.2 forbade producing one outright; since the signature of 2026-11-27 the constraint is simply that no corpus file can be scored — `ms-fonts` is unregistered, §2.5 — so there are no corpus renders to sweep. This row is not ruled on by that signature either way. Not yet run; no sensitivity figures exist on any parameter. |
| OPEN-8 | Oracle **rig** interactive-session reliability (auto-logon persistence, lock/screensaver suppression, update reboots). The "VM" this row was written against is superseded by §2.1's RE-493 amendment; the question is unchanged, because §2.1's interactive-session, no-lock, no-sleep and no-focus-steal requirements bind a local machine exactly as they bound a VM. | 72-hour soak test of the runner across forced reboots; document the surviving configuration in `docs/ops/oracle-rig.md`. **The procedure is written** — `docs/ops/oracle-rig.md` §4, including the session-disconnect and idle-timer interventions and the columns to record. **Owner: the operator**; execution needs the commissioned rig and three days of wall-clock, and the result is recorded there. Not yet run — no soak result exists. |
| OPEN-9 | Which code a corpus entry gets when `meta.yaml` is present and `workbook.xlsx` is not. §1.3 states the mirror case (a file without a sidecar) and not this one. **Documented fallback, implemented:** HRN005 against the entry, reason "neither workbook.xlsx / workbook.xlsm is there, so the recorded sha256 cannot be verified" — rule 2 cannot be evaluated without the bytes, so the sidecar is not valid *for that entry*; the entry is excluded and the run fails, matching §1.3's consequence. The reason names both of §1.2's spellings because the case is that neither is present; the mirror case, both present at once, is §1.2's own rule and takes HRN005 under a reason of its own. | Decide at first corpus intake (§1.5), when it is known whether the case arises from a partial blob fetch (infrastructure, arguably exit 2) or from an authoring mistake (a gate failure). If the former, this wants a code of its own in the Warning-codes table rather than HRN005's wording stretched over it. |
| OPEN-10 | Whether `harness validate` enforces that the declared `sizeClass` agrees with the workbook's length. §1.4 defines the four bands; §1.3's rule list does not name a rule for the declaration. **Documented fallback, implemented:** a disagreement is HRN005 with the declared band, the measured length and the band it falls in. Unenforced the field is decoration, and it is the field a run budget is planned from. | Confirm at the first ≥100-file corpus (§1.7): if the field turns out to be derivable rather than declared, the sidecar drops it and this rule with it; if it stays declared, add it to §1.3's numbered rules as rule 6 so it is no longer riding on HRN005 by inference. |
| OPEN-11 | Where `source.permissionRef` resolves, and what a reference outside the repo means. §1.3's example writes it repo-relative (`legal/permissions/2026-03-ACME.pdf`) and §1.5 step 1 scans written permission into that tree, but rule 4 says only that "the referenced document exists" — so a rooted or `../`-climbing reference is unstated. **Documented fallback, implemented:** rule 4 accepts only a reference that resolves *inside* the repo root; one that is rooted (`/…`, `\…`, `C:…`, judged from the characters so both operating systems give one verdict) or climbs out with `..` is HRN005, under a reason distinct from "names no file". Unconstrained, `Path.Combine` returns a rooted operand unchanged and the rule is satisfied by any file on the machine running the gate — the evidence never has to be committed, and "no evidence, no intake" loses its mechanical half. | Decide at first `kind: contributed` intake (§1.5). If a contributor's evidence genuinely cannot live in git, §1.3 needs a stated resolution basis — a configured evidence root in `spec/harness-config.yaml`, or the presence-only treatment `kind: confidential` already gets — rather than this containment rule loosened in place. |
| OPEN-12 | Which of FS-01 §6.7.2's 14 pinned `sysClr` constants actually move when the rig's desktop theme moves, and under which control — the app light/dark switch (`AppsUseLightTheme`) or high contrast. §2.1 pins both because the RE-33 probe run varied neither: the unpublished oracle-probe record FS-01-open-1-6-7-9 §1 records the reading on `AppsUseLightTheme = 1` and §4 lists the system palette it resolved against, so what a re-themed rig resolves is unmeasured in either direction. | Re-read the 14 on the commissioned rig in three states — the pinned light theme, dark theme, and high contrast — through the committed `spec/fixtures/STY/theme-sysclr-no-lastclr/` inputs, and record which values move in which state. Folded into the probe re-run (`docs/ops/oracle-rig.md` §6) so it runs while the rig is already in front of someone. **Owner: the operator**; blocked on `Rendlio.Harness.OracleRunner` (§2.2), as OPEN-2 is. **Documented fallback until then:** §2.1's pin stands as written and is not relaxed on argument — an unmeasured switch stays pinned, and one arm coming back unchanged is a result to record, not a licence to drop the other. |
| OPEN-13 | What §1.5 step 2 does with a candidate whose container is sound and one of whose parts is simply not well-formed XML. The step names the guarded parse and its limits; a part that no parser can read trips no limit and is not structurally hostile either, so it falls between the two outcomes the step describes. **Documented fallback, implemented:** not admitted, reported as a step-2 rejection naming the part and the parse error, and carrying no warning code — the engine's own answer to this input is FS-01 §1.4's malformed-XML rejection under exit 3, so a corpus carrying it would score `C-RENDER-FAIL` on every run for ever: a permanent CRITICAL attributed to the engine rather than to the file. | Decide at the first real intake batch (§1.5), when it is known whether the case arises from genuine corruption (in which case this is right and the row can be folded into step 2's wording) or from a producer this engine does not read yet (in which case the file is evidence about the engine, and belongs in the corpus tagged as such rather than refused). |
| OPEN-14 | The grammar of the operator staging tree's `NOTES.md`. The amendment of 2026-10-07 states what it says about each file — origin and ownership, publishable yes\|no, locale, what matters visually — and not how it says it, and the staging folder did not exist when the sweep was built (verified 2026-10-20). **Documented fallback, implemented:** a `## <file name>` heading opens a block, everything before the first heading is preamble, and inside a block every non-blank line is one `key: value` fact from the closed set `origin, permissionRef, publishable, locale, visual`; `visual` is optional, the rest are required, `publishable` is exactly `yes` or `no`, and file names are matched ordinally so one tree gets one verdict on both operating systems. The whole grammar is `docs/CORPUS-INTAKE.md` §4. | Read the operator's first real `NOTES.md`. If it is written some other way, the reader moves to meet it — this fallback exists so that the sweep could be built and tested before the folder appeared, not to dictate how an operator takes notes. |
| OPEN-15 | Whether an HRN diagnostic naming a confidential entry counts as that entry "appearing in a public CI log" (§1.6). §1.3 requires a failing sidecar to be *named*, which is the only way a broken confidential entry can be fixed at all, and HRN008's own message template names the offending id — so the FS already accepts an id in a diagnostic somewhere. **Documented fallback, implemented:** the isolation guard covers what leaves the run as a *verdict or an artefact* — stdout and the `--report` documents — and not stderr, which carries the diagnostics. Every artefact this build writes is treated as public, because the confidential runner §1.6 describes does not exist yet (OPEN-5) and there is nothing to tell it apart from a public one. **Decided 2026-11-28 (RE-1274): a run CAN be told which it is, so the guard is conditional — and stderr's exemption stays where it was.** The first half of the discovery task is taken: `confidentialRunner.machine` is compared to the machine's own name once at dispatch, and on the registered machine a `CNF-` reference may reach a stdout verdict and may reach an artefact whose path is inside the store, and nothing else — every other machine, and every path outside the store on that one, behave exactly as before. The second half is **declined, deliberately**: the diagnostics stay exempt on the public side too, because §1.3 still requires a failing sidecar to be named and HRN008's own template names the offending id, so a misfiled confidential entry has to be nameable to be fixable and covering stderr would leave the one breach this project is most likely to actually meet undiagnosable. | Decided. What is left of this row is the record of which half was taken: the guard is conditional, and stderr is NOT covered on either side. Re-opening the stderr half needs a route by which a misfiled `CNF-` entry can still be named to whoever must re-file it. |
| OPEN-16 | **Where a confidential file's oracle lives.** §1.2 places the whole `oracle/` tree in blob container `corpus-public`, prefix `oracle/`, and §1.6 says any harness invocation that would copy a `CNF-` file outside the confidential paths aborts with HRN008. Composed, those two settle what a runner must do today and leave the design question open: a confidential corpus file has nowhere to be exported to, so it can never be scored, and §1.7's coverage accounting counts it. **Documented fallback, implemented:** a `CNF-` entry is never queued by `harness oracle-export` or by `oracle-runner`, and takes **HRN008** (error) against the entry — so no confidential export can be produced into the public container by any invocation. The refusal is the only behaviour that cannot cause the incident; it is not a claim that confidential files should go unscored. **Decided 2026-11-28 (RE-1274), with OPEN-5 and at the same layer, as this row predicted.** A confidential file's oracle lives at `<store>/oracle/<build>-<channelCode>/`, keyed **exactly** like the public tree — §1.2's amended layout block states it, and one reader finds either, because the only thing that differs is which root it is rooted at. `paths.oracleConfidential` was **not** chosen: a second pin would be a second thing that can name a different machine from the first, and the store root is already the one pin every confidential tree hangs off — corpus, legal, oracle and runs all resolve under it, so moving the store is one value and one record rather than four. The HRN008 refusal moves with the decision and does not disappear: a `CNF-` entry outside the store is refused on every machine, including the registered one, and a `PUB-` id filed inside the store's confidential tier is refused too. | Decided. The layout is §1.2's amended block; the refusal is what remains of the fallback and is now keyed on the store rather than on the tier alone. |
| OPEN-17 | **Whether a workbook desktop Excel renders and this engine refuses is corpus material.** §1.5 step 2 covers a file that trips a limit and `OPEN-13` covers a part that is not well-formed; neither covers a sound package the engine declines for want of a feature. The first real intake batch (RE-663, Apache POI test-data) produced four: ISO **Strict**-namespace workbooks, whose root relationship is `http://purl.oclc.org/ooxml/officeDocument/relationships/officeDocument`, refused W1003 — and `F-PARSE-strict-ooxml` is milestone M5. **Documented fallback, implemented:** not admitted, **parked** with the refusal code and message recorded in the batch summary, which is what RE-663's intake rails already required of a suspected refuser. Admitted, such a file would score `C-RENDER-FAIL` on every run until its front lands — a standing CRITICAL attributed to the engine — and refused outright it would be lost as evidence, so parking is the only outcome that decides nothing. | Decide when the owning front is planned, or at the rig's first export of the batch, whichever comes first. The choice is between admitting these files behind a per-entry marker that keeps them out of the gate until their milestone (which §1.3's sidecar has no field for, so it is an amendment there), and holding them in the parked list until the front lands. The evidence for the four is the unpublished corpus-intake record poi-batch-1.json under `parkedFiles`. |
| OPEN-18 | **Whether §1.7's M1 coverage rule can mean what it says.** The row asks that every M1 feature ID be tagged in ≥ 3 corpus files and that the public tier alone satisfy it. Measured over 360 public files, 41 of the 142 M1 IDs do not and cannot: 14 are output-side (`F-PDF-*`, `F-PNG-*`), 23 are engine options, CLI surface or licensing (`F-LIC-*`, the `F-SEC-*` runtime guards, `F-TXT-bundled`/`fonts-dir`/`subset`/`system-fonts`, `F-PARSE-cli-convert`/`cli-stdin-stdout`/`diagnose`/`report-emit`), 2 are layout consequences no markup selects (`F-LAY-spill`, `F-NUM-hash-fill`), and 2 are inputs the corpus may not hold (`F-PARSE-xlsb-refusal` — §Scope puts `.xlsb` out — and `F-PARSE-encrypted-detect`, a `spec/fixtures/SEC/` case). The rule is therefore unsatisfiable rather than unsatisfied, and the gate it blocks (§1.7's own "blocks each milestone gate review until clean") can never go green. **Documented fallback, implemented:** `harness coverage` reports every gap as HRN007 and exits 1, unchanged — no exclusion list, no allowance, nothing inferred. A corpus front does not get to narrow a coverage requirement, and an exclusion invented here would be indistinguishable from a corpus that had simply stopped growing. | Decide on this FS. **Filed for arbitration as RFC-0004** (`docs/rfc/0004-fs13-m1-coverage-rule.md`), which states the three shapes, prices each against what is built, recommends one, and writes the replacement text for §1.7's M1 row so that applying a ruling is mechanical; OPEN-item arbitration is the front steward's (`docs/DEVELOPMENT.md` §7), so nothing in that document has been applied. The shapes to weigh: restrict the M1 row to the feature IDs a workbook can select (which needs a stated basis for "can select" — the closest thing to one today is RE-663 §4's three never-tagged classes); point the other 41 at the unit-fixture tier, where §1.1 already requires ≥ 1 fixture per feature ID — but **41 of the 41 have one** (re-measured after RE-686 landed `spec/fixtures/PDF/a2b-verapdf`, RE-677 `spec/fixtures/PARSE/cli-stdin-stdout`, RE-674 `spec/fixtures/PNG/pattern-naming`, RE-687 `spec/fixtures/PDF/size-budget`, RE-685 `spec/fixtures/PDF/alpha-extgstate`, RE-688 `spec/fixtures/PDF/min-text`, RE-943 `spec/fixtures/PDF/metadata-xml-escape`, RE-690 listing `spec/fixtures/PDF/a2b-verapdf` on `F-PDF-a2b` as well, RE-644 `spec/fixtures/LAY/spill`, and RE-810 two fixture directories (since withdrawn) that took the remainder to zero; the count moves as fixtures land, so re-measure before ruling — and it has moved past the figure this row was filed with, by a different route than the one that made it wrong), and the remaining 0 are listed in §1.7, so this shape carries no fixture-authoring rider at all; or keep the rule and record that the gate is advisory at M1. Whichever is chosen amends §1.7's M1 row and must say what the M4 and M5 rows inherit, and the evidence is the unpublished corpus-intake record gap-batch-2 §5 with the per-feature counts in `gap-batch-2-coverage.json`. |
| OPEN-19 | **How the rubric treats a difference from the oracle that this specification requires.** RUBRIC §8 covers tags *beyond* the release under test and §11.3 covers a difference no rule captures; neither covers a committed-M1 feature whose specified behaviour is to differ. `F-REC-missing-cache` is the case: FS-11 renders a formula cell with no cached result **empty**, status `skipped`, and Excel recalculates it on load — measured on `PUB-0338`…`PUB-0340`, where `E2` reads `30` in Excel and will be blank here. RUBRIC §3.1 rules C2 and C4 capture that precisely, so such a file carries a CRITICAL for as long as the rule stands, attributed to the engine, for behaviour this specification asked for. **Four** entries of the 360-file public mirror carry the tag and none of them carries a non-M1 tag, so §7.3 rule 3 excludes none and all four sit in the G1 denominator: `PUB-0254` (Apache POI `bug60858.xlsx`, RE-663) and the three above (RE-668). Only the three were opened in desktop Excel, so `PUB-0254`'s difference follows from the same FS-11 rule and is not measured. **Documented fallback, implemented:** nothing special — they stay in the denominator and score the CRITICAL, which is the outcome that decides nothing and hides nothing. The alternative is not available to this front in any case: RUBRIC v1.0.0 is signed before results exist and amended only by version bump and re-signature. | Decide with the rubric's signatories at the next rubric revision (RUBRIC §11.3). The window this row was written against — before signature, if the batch reached them first — closed on 2026-11-27, when §12 was signed (RE-1144), and the cheap form of the first choice below closed with it. The choice is between a rubric category for a specified deviation (which needs the §3.1 tables to grow a row, so a version bump **and**, now, a re-signature) and a §7.3-style denominator exclusion owned by FS-13 for files carrying such a tag (which needs a per-entry marker §1.3 has no field for, so an amendment there, which the signature does not touch). Evidence: the unpublished corpus-intake record gap-batch-2 §6.2, and the tag counts in `poi-batch-1.json` and `gap-batch-2.json`. |
| ~~OPEN-20~~ **RESOLVED** (RE-1155) | ~~**Which files constitute the "corpus sample".** The term is FS-07's, not this module's: §7's veraPDF CI-gate row runs "on every PdfA2b fixture and on the corpus sample", and §8's acceptance emits "the corpus sample" on linux-x64 and win-x64 (osx-arm64 added M4) and cross-compares it. Neither row names a subset, and nothing in this module defines one~~ — **resolved 2026-12-04, at the trigger this row named**: the first ≥ 100-file intake is the 360-entry public mirror this change exported and scored, and the three things the task asked to settle in one edit are settled in this one. **(1) The selection basis: the `smoke: true` set of §4.1**, RE-668's curation, **committed as an explicit id list** — thirty-one ids — and not as a derivation. The row's own warning is why: FS-07 §8 asserts a cross-OS constant over the sample, and a definition that moved as the corpus grew would not be a constant. Deriving it *once*, from the sidecars, and committing the result keeps both halves — the selection stays the one a curator justified file by file, and the set two FS-07 rows consume stops moving. **(2) Where it is written: `spec/corpus-sample.json`**, beside the pins rather than inside them. §1.2's file was the shape this row proposed, and it is refused for the reason that file's own header gives — "every value below is a pin whose movement is a reviewed procedure" — which a thirty-one-id list a batch moves is not. So §1.2's annotation grows a sentence rather than the file growing a block, and there is exactly **one** declaration: `Fs07DoubleRunGateTests.The_corpus_sample_half_of_the_row_is_not_claimed` now asserts that `spec/` holds that file and no other sample-shaped one, and `.The_harness_config_names_no_corpus_sample` keeps its assertion with its reason re-aimed — a sample key appearing in the pins file later would be a *second* definition of one set, which is this row's ambiguity returning under another name. **(3) Whether a `CNF-` entry may be in it: no, and the row records that it was asked.** §1.6 keeps a confidential file out of public CI logs, artefacts and the scoreboard, and FS-07 §8 publishes a digest derived from every file in the sample — which is §1.6's question at the third layer this row identified, answered the same way `OPEN-16` answered it of an export destination and `OPEN-15` of a diagnostic. The file states `"tier": "public"` and a test asserts every id against it, so the answer is mechanical rather than a convention. The set is 31 of the mirror's 360 and covers the nine feature areas a workbook can select; `PDF`, `PNG`, `LIC` and `SEC` have no member and cannot, which is §4.1's own limit and not this ruling's. | **What was left when this row was ruled was the emission, and it was a fetch rather than a decision.** FS-07 §8 wants every file of the sample rendered on linux-x64 and win-x64 and the bytes cross-compared, and §7's veraPDF row wants each validated; neither ran, because the corpus is git-ignored (§1.1) and a CI job has to fetch the mirror before it can render anything from it — `.github/workflows/corpus-nightly.yml` is where that happens. **Amended 2026-12-09 (RE-980), because half of that is now done and the row's last sentence was wrong twice over.** §7's half is wired: §7 of this module gained a twelfth verb, `harness pdfa-sample`, which renders the thirty-one ids under `PdfProfile.PdfA2b`, and `corpus-nightly.yml` hands the directory to `tools/verapdf-gate` at the zero-failed-rules bar — written and, while that job stays disabled, unexecuted, which FS-07 §7 states in those words. **RE-906** remains FS-07 §8's corpus half and is the whole of what is still owed. And the tripwire this row pointed at was **blind to the landing it was written to announce**: it reddened only when a *workflow* named `spec/corpus-sample.json`, and the consumer turned out to be the verb, so it stayed green across RE-980 and has been re-keyed onto the mechanism §8 actually needs — a committed digest for the sample, which this row's own "ids only" ruling forbids the declaration from growing quietly. `tools/verapdf-gate`'s `summary.json` no longer records "defined and unfetched" either: it counts this run's documents against the declaration and reports which half of §7's sentence the run took. |
| OPEN-21 | **What a table mask actually is.** §3 step 4 names its input — "horizontal/vertical stroked path segments longer than 36 pt" — and not the region a segment becomes, leaving two things unstated: how straight a segment has to be to count as horizontal or vertical, and what extent the mask has perpendicular to it. Both decide what is measured rather than how precisely: a mask with no perpendicular extent encloses no pixel, so every table in the corpus would report no colour error and no region SSIM, and the rule would be inert while looking implemented. **Documented fallback, implemented:** a segment counts as horizontal (vertical) when its endpoints differ perpendicular by less than one raster pixel — 72/150 = 0.48 pt, which is the finest distinction the §3 step 2 rasters carry, so a smaller difference cannot be seen in the only images the metric is computed over. The mask is the segment's bounding box grown by half the stroke's own line width on each side of it — the area the stroke inks and nothing more; a line width of 0 means the thinnest line the device can draw (ISO 32000-1 §8.4.3.2) and takes one raster pixel. No inflation is applied: §3 step 4 gives text regions 1.5 pt and gives table masks none, and stretching one over the other would widen every rule by three pixels a side and pull the cells' contents into a measurement about their border. The consequence is recorded rather than hidden — a rule under 11 px thick admits no SSIM window and one under 3 px loses every pixel to the 1-px erosion, so both come back as an explicit absence with the window and pixel counts beside them, never as a zero. | Decide at the first corpus batch holding bordered tables, from the oracle exports themselves: enumerate the stroked segments of 20 corpus oracles, record the line widths Excel emits for cell borders and the perpendicular extents of the segments it draws them as, and check whether the inked-area reading leaves any mask thick enough to carry a region SSIM at all. If it does not, §3 step 4 has to say what a table mask's thickness is — a stated inflation, or a mask spanning the cells the rules bound — rather than leaving it to be the stroke's own, and this row moves with that edit. |
| OPEN-22 | **What a document whose text layer cannot be read scores.** §3 step 5c says what an *empty* extraction means and this module's `HRN016` says what a page past the alignment bound means; neither covers a document the reader **refuses**. Reaching step 5 proves only that pdfium opened both files, and pdfium is the more lenient of the two parsers — so "rasterises, will not extract" is the case that survives, and for a corpus that will hold competitor renders (OPEN-6) beside Excel's own exports it is not hypothetical. PdfPig 0.1.15 declares `PdfDocumentFormatException`, `PdfDocumentEncryptedException` and `PdfDocumentStackDepthException`, and `string.Normalize` throws on an unpaired surrogate, which is what a broken `/ToUnicode` produces. **Documented fallback, implemented (RE-627):** the file's text layer is **not measured on either side** — no `TextDiffs`, no drift, no text finding — and the run takes **HRN015** (error) naming the side and the reader's own message. No finding, for `HRN016`'s reason: §3.1's closed set has no code for "the harness could not read it", and `C-GARBLED` would attribute the reader's limit to the engine — the more so on the oracle side, where the honest reading is a bad baseline. The refusal is **document**-scoped rather than page-scoped so that a page that threw can never be mistaken for a page with no text, which is §3 step 5c's garble rule and a CRITICAL. `ParsingOptions.SkipMissingFonts` is deliberately left at its default: it trades the loud refusal for a quiet partial extraction, and a partial extraction is indistinguishable from missing content, which §3 step 5c reports as a CRITICAL against the engine. | Decide at the first corpus file that trips it, when it is known which of two cases it is. A document **the engine produced** that this reader cannot follow is a fidelity result and wants `C-GARBLED` on the candidate side — §3.1's set already holds the code, so that shape costs no version bump. An **oracle** or a competitor render this reader cannot follow is the apparatus meeting a document it does not implement, and then HRN015 wants §4.2's exit **2** rather than exit 1. Record the reader's message and which side it was; if the corpus meets this often, the same evidence decides whether step 5a should read leniently instead. |
| OPEN-23 | **Which finding code RUBRIC §11.3's uncaptured difference takes.** §11.3 requires that "any visible difference not captured by rules C1–C6, M1–M7, N1–N4 is recorded as MINOR with a free-text detail … it never silently disappears", which creates a MINOR category; §3.1's finding-code set is closed and has no member for it. Neither half can be fixed from this front: the set is closed in §3.1, and RUBRIC §3 is what gives a code its severity, so a nineteenth code minted here would carry a severity nobody signed. **Documented fallback, implemented (RE-631):** the difference is recorded, at MINOR, under `N-COLOUR` — the only MINOR code in the closed set stated in terms of a measured colour difference over a probed region with a visible pixel diff, which is what the observation is — and its detail opens `RUBRIC §11.3:` and carries the measured colour error, so the one clause of N3 a stretched record does not satisfy (the ≤ 5.0 bound) is legible in the record itself. **A second half of the same row is what "captured" means**, because §11.3 states the consequence and not the test: the fallback reads the backstop once per probed region that visibly differs, after every other rule, and treats a region's difference as captured when a rule of §3 fired over it, when a finding on the page carries a `Region` overlapping it, or when a finding on the page carries no `Region` at all — §3.1's amendment of 2026-11-21 states all three arms and why the last one is the honest reading rather than a convenience. The case it reaches mechanically is ink drawn in a different colour at the same place inside an oracle word box — no token changed, nothing drifted, and the colour rules do not reach a text region (`spec/fixtures/HARNESS/README.md` §3). Dropping it instead is the one outcome §11.3 forbids. | Decide with the rubric's signatories, at the revision §11.3 already schedules ("reviewed at the next rubric revision"). Two questions, one row: whether the category gets a MINOR code of its own — which needs a row in RUBRIC §3.3 and a member in §3.1's set, so a version bump and re-signature — and whether an unlocated finding really accounts for every region on its page, which is the arm that can still drop a difference and the one only a rubric revision can narrow, since narrowing it here would put a MINOR beside every token mismatch in the corpus. Evidence: `RubricClassifier.Uncaptured`, `RubricClassifier.Accounted`, and the `A_page_that_visibly_differs_and_scores_nothing_takes_the_rule_11_3_minor`, `A_region_no_rule_captured_is_recorded_beside_the_region_that_scored` and `Two_regions_no_rule_captured_are_two_records_and_not_one_summary` rows of `tests/Rendlio.Harness/RubricClassifierTests.cs`. Not yet raised with the signatories. |
| OPEN-24 | **What a `score.json` carries for a page step 4 could not measure.** §3.1 types `SsimPerPage` as `IReadOnlyList<double>` and §3 step 4 measures a page SSIM over the 11×11 windows lying wholly inside the raster, so a page under 11 px in either axis — about 5.3 pt at 150 dpi — admits none and has no measurement. §3.1 has no shape for that: not a value, because RUBRIC §4's floor is a comparison and a page with no measurement is on neither side of it; not a short list, because every reader indexes it by page; and not `[]`, because that is what a run that stopped before step 4 carries. It is the page-level twin of `OPEN-21`'s region-level sentence ("an explicit absence with the window and pixel counts beside them, never as a zero"). **Documented fallback, implemented (RE-631):** step 6 composes `[]` — the only legal shape — and `HRN010` refuses that document, because the only §3 stop that reaches step 6 having counted a page is step 3's and it records a `C-PAGE-COUNT`, so an empty list beside a non-zero `pages.candidate` and no `C-PAGE-COUNT` is a document that lost a measurement. The test is the code and not a severity: step 5 runs before step 4, so a step-5 `C-TEXT-NUM` can sit beside step 4's own measurements and "carries no CRITICAL" would pass the file with a numeric typo and an unmeasurable page. The run fails (HRN010 is error), and the page and its window count are named on stderr beside the refusal by `ScoreDocument.UnmeasuredPages`, which is the only place they can go — and every document with a page to name is refused, since a page can only be named when step 4 ran and a run that reached step 4 carries no `C-PAGE-COUNT`. No finding: a page nobody could measure is not a visible difference and §3.1's code set is closed. | Decide at the first corpus file that trips it, or at the next `schemaVersion` bump, whichever comes first — and it wants the same evidence `OPEN-21` collects, because a table mask thinner than a window and a page thinner than a window are the same arithmetic one level apart. The shapes on the table are a nullable entry per page (`IReadOnlyList<double?>`), a companion `pagesUnmeasured` list, and leaving it as a refusal. Owner: **the harness front** — nothing about it needs the licensed oracle rig, only a corpus file or a synthetic pair with a degenerate page. |
| OPEN-25 | **Whether two `conditionalFormatting` blocks whose `@sqref` names the same rectangle are one step-4 CF probe region or two.** §3 step 4 derives its CF probes from `conditionalFormatting/@sqref` and §3.1 attributes a finding by the probe box its region intersects; neither says what a rectangle stated twice is. The two readings measure identically — the metrics over one rectangle do not depend on how many elements named it — and differ in the region *count*, so they differ in `RegionMeasurement` rows and, downstream of step 6, in `totalFindings` and in a §Fixtures row that fixes it. **Documented fallback, implemented:** the literal reading, two. Each `conditionalFormatting` element states its own `@sqref`, so each contributes its rectangles; deduplicating would be a rule about CF that this section does not state, and a fixture whose expected total was written against a deduplicating implementation would encode it silently. | Count it on the corpus: how many committed and corpus workbooks state one rectangle in two blocks (priority-stop and dxf-merge patterns do it by construction — `spec/fixtures/CF/priority-stop` has three blocks over `A1:A6`), and whether the duplicate rows ever change a verdict band rather than only a total. If they only ever inflate a total, dedupe by (page, kind, rectangle) inside the probe source and say so here; if a per-block region turns out to be what a chart/CF rollup needs, keep two and give step 6 the rule for collapsing findings instead. Either way the answer belongs in this section, not in a caller. |
| OPEN-26 | **What §3 step 4's workbook probe does with a part that carries `mc:AlternateContent`.** FS-01 §2.3 requires the wrapper be resolved before a consumer reads it, and `Rendlio.Ooxml.AlternateContent` is that resolver — a reader decorator whose own remarks say why it is a decorator rather than a helper ("a helper is something a reader can forget to call"). The probe could not wrap it while the only overload took a `ReportBuilder`, which `HrnTableTests.The_tool_cannot_reach_a_compat_report` forbids `tests/Rendlio.Harness.Cli` from binding — the HRN namespace's whole guarantee — and reading the part unfiltered was never available either: an `mc:Choice` the engine rejects and the `mc:Fallback` it takes would both be read, so a chart written into both branches yields two frames where the engine resolves to one, and a rejected Choice's `@sqref` yields a probe box over a range the engine discards — `spec/fixtures/PARSE/mc-alternatecontent/README.md` pins that answer as "the Fallback alone". `OPEN-25`'s own argument applies: the region *count* reaches `RegionMeasurement` and, past step 6, `totalFindings`, so either direction moves a verdict. **Resolved as of RE-1093, and the refusal narrowed to what no branch can supply.** RE-1076 landed `AlternateContent.CreateReader(XmlReader, Action)` — same understood set, same first-satisfiable-`mc:Choice`-then-`mc:Fallback` order, same splice depth, same `mc:Ignorable` capture, no `Rendlio.Report` type in the signature — and `WorkbookProbeReader` wraps each of the three SpreadsheetML parts it opens in it, once, where the part is opened. All four walks therefore read through the filter, `Anchor` included, and that walk holds no Markup Compatibility rule of its own any more: a wrap at the part covers a subtree its caller's loop never enters, which is the argument the decorator was written for. The `.rels` parts stay unwrapped, `PartReader`'s own answer for the OPC parts "where Markup Compatibility has no meaning". What is still refused is the §2.3 **drop** — neither an understood Choice nor a Fallback, FS-01's W1029 case, whose content the filter reads past. The probe cannot tell what that content was, and a region set short by a chart frame reads exactly like a workbook that has none, so the `Action` is a counter and never an empty delegate: a non-zero count makes the whole source unavailable with the part and the count in the `HRN013`. A set nobody could measure must not read like a set that was measured and came back empty; a set measured over a document read short is the same sentence. Pinned by `WorkbookProbeReaderTests` — one row per walk for the resolved case, one per walk for the drop, plus the branch-choice pair (a rejected Choice holding the chart is **no** frame, an understood Choice holding it is one), the splice depth on the workbook walk (a `sheet` in the taken branch arrives at depth 1 and is read once, not twice), the position rule (a drop past `</sheets>` is markup that walk never reads and is not refused over) and the two-drop count. | **Narrowed by the measurement this row asked for, not closed by it.** Measured 2026-11-22 over `spec/fixtures/`, re-counted 2026-12-04, and **gated**, not merely recorded — `WorkbookProbeReaderTests.Every_desktop_excel_save_in_the_tree_carries_the_drop_shape_in_its_workbook_part` and `.Exactly_two_drawing_parts_in_the_tree_carry_the_wrapper` walk the whole tree and assert every cardinal below, so a new Excel save or an unexpected wrapped drawing reddens rather than leaving this row quietly false: of 269 workbooks, 261 open as packages and **forty-two** are desktop-Excel saves (`fileVersion/@appName="xl"`) — all three re-counted 2026-12-30, when RE-1857 landed `IMG/grouped-pictures` and RE-1298 `IMG/picture-crop`, one desktop-Excel save each, and the first two alone the same day, when RE-1920 landed the generator-authored `SEC/damaged-part`, before that the same day, when RE-1254 landed `IMG/svg-icons` and `IMG/svg-fallback`, two generator-authored workbooks that move them and not the third, before that the same day, when RE-1921 landed `PARSE/tables` (made in Excel and written again without its traces), before that the same day, when RE-1922 landed the generator-authored `LAY/default-paper`, and before that on 2026-12-29, when RE-1342 landed `LAY/show-zeros`; the first two before that on 2026-12-10, when RE-1163 landed FS-05 §3.2's two generator-authored line render fixtures under `CHT/`, and before that the same day, when RE-1248 landed `IMG/anchored-pictures`, one generator-authored workbook that moves them and not the third; all three before that on 2026-12-04, when RE-1246 landed seven Excel-authored M6 chart-family probes under `CHT/` (the workbooks FS-05's M6 sections were measured from) and RE-1185 landed seven Excel-authored formatting-profile certification fixtures under `REC/format-eval-certify-*` (six family workbooks and one 1904 variant, tied with RE-1246's seven as the largest single move the third cardinal has taken behind RE-1158's eight — FS-11 §6 rule 1 certifies against the value Excel SAVED, so only an Excel save can carry one), and the first two alone the same day, when RE-1244 landed FS-05 §3.1's four generator-authored render fixtures under `CHT/`, and all three again on 2026-12-03, when RE-1240 landed `CHT/chartex` and RE-1368 landed `LAY/hash-hinting-budget`, and the first two alone the same day, when RE-1233 landed `IMG/dangling-blip` and `SEC/image-100mp`, and all three again on 2026-11-29, when RE-1163 landed six Excel-authored chart probes under `CHT/` (the workbooks FS-05's M4 sections were measured from), and the first two alone the same day, when RE-1163 landed `LAY/drawing-frame-pages` and RE-1228 landed FS-19's five shape fixtures under `LAY/`, and all three on 2026-11-28, when RE-1149's three hand-authored TXT fixtures, RE-1148's one authored package under `PARSE/plain-excel-exit-0`, RE-1151's four generator-authored sparkline workbooks under `CF/`, RE-1152's four generator-authored sheet-export workbooks under `LAY/`, RE-1147's one under `LAY/drawing-extent` and RE-1150's two under `TXT/synthetic-bold` and `TXT/synthetic-oblique` moved the first two and left the third alone, and RE-1158's FS-03 OPEN-1 sweep promoted eight desktop-Excel saves into `spec/fixtures/LAY/mdw-probes/` while RE-1153 landed two more, `CF/expression-gantt` and `CF/defined-name-today`, authored by `tools/oracle-probe/fs04-expression-fixtures.ps1` because each carries a helper block of Excel's own computed values that only an Excel save can hold. Between them those ten moved all three and more than doubled the third — the one this argument rests on. Ten more real Excel saves are ten more chances for a counter-example, and not one of them is one, and RE-1180 then added two more from a single directory, `CF/expression-refused` holding an `input.xlsx` and an `excel-refused.xlsx` because the ledger's question is per workbook and four of that fixture's twelve causes are shapes desktop Excel declines, and RE-1157 four more drawing-flagging packages (`IMG/anchored-picture-png-jpeg` and three `LAY/*-flagged`), and RE-1179's three more under `CF/` (`cellis-computed`, `cfvo-formula` and the `open-13-x14-cfvo-twin` probe input — authored from readings taken in desktop Excel but written by this tree's own generators, so none of them is a SAVE), each of those three landings moving the first two again and leaving the doubled third alone, RE-1163's `LAY/drawing-frame-pages` doing the same again on 2026-11-29 and RE-1228's five FS-19 shape fixtures under `LAY/` doing it once more the same day, and RE-1163's six chart probes under `CHT/` moving **all three** on 2026-11-29 because every one of them is an Excel save, and RE-1233's two under `IMG/dangling-blip` and `SEC/image-100mp` moving the first two once more on 2026-12-03 and RE-1240's `CHT/chartex` moving **all three** the same day because it is one too, and RE-1368's `LAY/hash-hinting-budget` moving all three the same day without being an authoring run at all — it is `CHT/date-axis`'s bytes committed a second time, same SHA-256 and one save under two paths, because FS-03 §8.1 needs the `@bestFit` column width Excel itself chose and re-packing the package would replace it, so the third cardinal gains a package and OPEN-26 gains no new chance at a counter-example from it, and RE-1246's seven M6 family probes under `CHT/` and RE-1185's seven certification fixtures under `REC/` moving **all three** once more on 2026-12-04 because every one of them is an Excel save, and RE-1244's four under `CHT/` moving the first two once more the same day; **all forty-two** carry an `mc:AlternateContent` in `xl/workbook.xml` — the `x15ac:absPath` wrapper, one `mc:Choice Requires="x15"` and no `mc:Fallback` — and `x15` (`.../office/spreadsheetml/2010/11/main`) is not in `OoxmlNamespaces.Understood`. So §2.3 drops it, the engine records W1029, and every workbook desktop Excel saves lands on the drop branch at the *first* walk. **Two** of the **forty-six** packages in the tree that hold a drawing part carry the wrapper, and the 2026-11-21 drawing measurement's answer to "how often does a *real producer* wrap a drawing" — "not once here" — no longer holds. The two are not the same kind of evidence. The first is `LAY/shapes-basic`, which RE-1228 wrote it into deliberately — **OPEN-53** records desktop Excel writing a form control's shape inside an `mc:AlternateContent`, and FS-19's fixture carries the shape so `AlternateContent` has one to be asserted against from a *drawing* part rather than only from a worksheet one. It is an authored package like every one before it: the eighth arrived with `LAY/drawing-extent` (RE-1147), the ninth through twelfth with RE-1157's four, the thirteenth with RE-1163's `LAY/drawing-frame-pages` — which holds two drawing parts and still counts once, because the cardinal counts packages holding a drawing rather than drawings — and the fourteenth through eighteenth with RE-1228's five, so they move the cardinal without bearing on what the cardinal is evidence for, and the nineteenth through twenty-fourth with RE-1163's six chart probes — the first drawing parts here desktop Excel itself wrote, and not one of them carries the wrapper. The twenty-fifth and twenty-sixth arrived on 2026-12-03 with RE-1233 — `IMG/dangling-blip`, whose second `a:blip/@r:embed` targets a part the container deliberately omits, and `SEC/image-100mp`, whose one picture carries a PNG header claiming 144 MP — both generator-authored, neither wrapped, and neither a save, so the Excel-save count is unmoved and the claim above is untouched by them. The twenty-seventh is the one that changes the claim rather than the count: RE-1240's `CHT/chartex`, which **is** a producer's save — Excel wraps a chartEx graphic frame in an `mc:Choice Requires="cx1"` with an `mc:Fallback` holding a placeholder `xdr:sp`, one per chart (the unpublished oracle-probe record FS-05-open-1-13 §13). That wrapper has a Fallback, so §2.3 **resolves** it rather than dropping it and the drop census this row rests on is unmoved; what has moved is the claim that no real producer wraps a drawing: of the seventeen *packages* here whose drawing parts a producer wrote, sixteen carry none and the one carries it with a Fallback. The twenty-eighth package is RE-1368's second copy of one of RE-1163's six, which carries no wrapper and adds no answer either way. RE-1246's seven M6 family probes are the twenty-ninth through thirty-fifth, producer saves every one, and not one of their forty-four drawing parts is wrapped — so what separates the single wrapped package is measured rather than assumed: it is the only one of the seventeen holding a *chartEx* frame, and Excel leaves an ordinary chart frame bare. The thirty-sixth through thirty-ninth arrived the same day with RE-1244's four `CHT/` render fixtures — `column-clustered-basic`, `bar-clustered-negative`, `axis-autoscale-matrix` and `no-cache-detect` — generator-authored, none wrapped and none a save, so they move this cardinal and neither the Excel-save count nor the claim. The fortieth is RE-1248's `IMG/anchored-pictures`, generator-authored too, with two unwrapped drawing parts, so it moves the cardinal by one and the claim not at all. The forty-first and forty-second are RE-1163's two FS-05 §3.2 line render fixtures, `CHT/line-markers-gaps` and `CHT/series-color-cycle`, generator-authored as well, four unwrapped drawing parts between them — the cardinal by two, the claim not at all. The forty-third and forty-fourth are RE-1254's `IMG/svg-icons` and `IMG/svg-fallback`, generator-authored as well, one unwrapped drawing part each — the cardinal by two, the claim not at all. The forty-fifth and forty-sixth are RE-1298's `IMG/picture-crop` and RE-1857's `IMG/grouped-pictures`, producer's saves whose one drawing part each is unwrapped — so the claim holds over a sixteenth and a seventeenth package a producer wrote. The question left is therefore not the one this row opened but the one that measurement raises: **is a §2.3 drop a short measurement, or the probe agreeing with the engine?** The content is read by neither, so the probe's set is exactly the engine's reading of the part; what a drop costs is *attribution* — the oracle renders the branch, the engine does not, and no probe box covers the difference, which then lands in the unattributed residue rather than against CHT or CF. Deciding it needs what the callback does not carry: the dropped Choice's `@Requires`, or the part's `mc:Ignorable` (all forty-two name `x15` in it, which is the format's own statement that dropping it costs a consumer nothing). Both are an `Rendlio.Ooxml` change — a widened callback, or a public `IgnorableNamespaces` — filed against that module, and neither is this front's to make. Until then the refusal stands, and it is honest: it reaches every real producer's workbook, and it says which element it reached over. The other shape on the table is to leave the drop uncounted on the ground that agreeing with the engine is the whole point of consuming its filter; that is a decision to stop measuring something, and it wants the evidence above rather than an argument. A committed fixture carrying the wrapper over a **drawing** part used to be deliberately not added, and **RE-1228 and RE-1240 have each added one** — which narrows this clause rather than overturning it. **Its reason does not survive the correction, and its conclusion does.** That reason rested on a workbook under `spec/` owing a `spec/excel-verdicts.json` row observed against desktop Excel (FS-00 §11) and on nothing here being able to observe one, and the second half was false on the day it was written: `tools/fixture-verdicts probe` had driven desktop Excel over COM since RE-140 landed it on 2026-10-07, eighteen days earlier, and FS-00 §11 does not merely permit that observation but requires it — "changing a workbook's bytes fails until the row is refreshed by `tools/fixture-verdicts probe` against a real Excel". Reading "one" as a *refusal* does not rescue it either: with `DisplayAlerts = false` the repair prompt a human would see becomes a failed `Open`, which is the observation, and RE-1180 took it on purpose — twelve packages each differing from a must-open control by one `cfRule`, four of them refused, and `spec/fixtures/CF/expression-refused/excel-refused.xlsx` committed on the strength of that run. **What survives is the part of that reason which was never about observation at all — an authored package asserting a refusal is not a claim about Excel — and it is the half that was doing the work:** `refuses-by-design` is the one verdict a README may carry alone, "because a documented refusal fixture is a claim about the bytes rather than about Excel" (`tools/fixture-verdicts`' `Verdict.NeedsExcelBuild`, which is why the gate demands an `excelBuild` of the other two verdicts and not of that one). So what kept the fixture out was never an impossibility but a cost and a schedule — every observation here needs an operator-run probe against a licensed Excel, which is Windows, a licence and a human, never CI and never a gate — and a row that states a schedule as an impossibility stops the fixture from ever being asked for, which is what this one did until two arrived for other reasons. Both fixtures that have since arrived assert no refusal, and both carry an **observed** `opens` against Excel 16.0.20326: what `LAY/shapes-basic` pins is which branch FS-01 §2.3's resolver takes — the `mc:Fallback`, named in the resolved frame — and what `CHT/chartex` adds is that Excel, not a generator, wrote the wrapper, which is the position the clause above said a committed fixture could not reach. **The ruling that follows, stated here rather than left for a reader to notice: `CHT/chartex` is not the counter-example this row waits for.** The resolve derived above is the whole of the reason — each `cx1` wrapper carries an `mc:Fallback`, so §2.3 resolves it and no drop arises in that *drawing* part — and the save therefore moves cardinals and leaves the question above exactly where it stood. What it does not do is pass the probe: its own `xl/workbook.xml` drops the `x15` wrapper like the other thirty-two, so this source is refused at the first walk with them — the refusal measured above, reached over a workbook part, and not a second one the chartEx frames cause. **The counter-example is narrower than "a drawing part a producer wrote carrying the wrapper"**: it is one whose wrapper holds *neither* an understood `mc:Choice` *nor* an `mc:Fallback`, and a producer that writes a Fallback every time is a producer whose drawings never reach the drop branch at all. `WorkbookProbeReaderTests`' shared failure message asked for the wider thing — a save "whose wrapper FS-01 §2.3 does NOT drop", which `CHT/chartex` is in its drawing part and is not in its workbook one — and **RE-1337 has narrowed it to this row's wording**: a save whose *drawing* part carries a wrapper §2.3 **drops**, one holding neither an understood `mc:Choice` nor an `mc:Fallback`. It was filed apart from RE-1315 rather than folded in here because the message is a `const` in the file RE-1240 had just landed this row's cardinals in, and a correction to this row's prose is not the change that edits a gate. The position no committed workbook here holds — a **drawing** part's wrapper holding neither branch — stays pinned by a package written under `%TEMP%`, the same place `WorkbookProbeReaderTests` writes its anchor-offset and malformed-`@sqref` cases, and now for a stated reason rather than an impossible one: a package this tree authors is a claim about its own bytes, so committing one would buy a second pinning of what the resolver does and never the producer's behaviour the question above turns on. |
| OPEN-27 | **Whether §3 step 4's workbook probe clips a CF range to the grid metrics it was given, or refuses over one it cannot place.** FS-01 §4.6 expands a band `@sqref` (`A:A`, `1:3`) to the sheet's own limits and FS-03 §4.1 clamps to the same limits, so a whole-column range arrives as a box of 1 048 576 rows while no grid a sheet is paginated over holds that many lines. This step says the ranges are "mapped through grid metrics and pagination" and says nothing about a range the metrics do not reach. It is not an exotic shape: `ConditionalFormattingReader` records that Excel's own output spells a whole column `A1:A1048576` and parses it through the rectangle arm, and FS-04's **W2509** exists for a "whole-column CF range". **Documented fallback, implemented: clipped to the extent the metrics describe — the engine's *shape* of answer over an extent that is not the engine's, and this row says which half is which.** Borrowed: that a whole-column CF range is *intersected* rather than refused. FS-04 §4 intersects a rule's ranges with FS-01 §3's used range, `CfDomain` implements it, and W2509 records the deviation in the engine's own words — "whole-column CF range evaluated over rendered cells only". **Not** borrowed: the extent. The seam is handed the grid the sheet was paginated over, and that grid is built per **print area** — FS-03 §4.1's `_xlnm.Print_Area` is "**not trimmed**" ("an explicit area that is mostly empty still produces its full page grid"), §4.2's rectangle runs from `A1` to the last significant row and column, and `SheetGridBuilder.Build` materialises whichever of the two §4 chose ("a `SheetGrid` may describe a print area rather than the whole sheet … choosing it is §4's job"). FS-04 §4 names §4.2's trimmed print range as precisely what its own clip is *not*, "whose clause (d) counts a cell as significant when an evaluated CF rule formats it and would therefore define a rule's domain in terms of its own output". So the metrics need not equal FS-01 §3's used range, and this row does not claim they do. Two consequences, both stated rather than left to be found. **The clip changes no rectangle that is emitted:** every page's own slice lies inside the metrics — a page whose slice does not makes the source unavailable — so the area the clip removes is area no page shows, and clipping rather than refusing differs only in whether one whole-column range voids the sheet's entire region set. **Where the extent is wider than the engine's CF domain, the probe box is wider too:** a §4.1 area reaching past the rows the sheet's cells occupy is the case, and §3.1 then attributes findings in those rows to CF. That residual belongs to this row rather than to the clip — the seam is given one extent and the pages are indexed into it, so demanding FS-01 §3's used range instead would leave a print area reaching past it unplaceable and refuse the sheet outright, which is strictly worse. A range beginning past the extent contributes no region and no diagnostic: it meets no page, so there is nothing to measure and nothing was missed. A **chart frame** outside the metrics of a sheet that **printed** is still refused, and the asymmetry is the point — though the argument for it has been rebuilt twice, at RE-1147 and again at RE-1244. The engine **does** read drawing anchors now: `Rendlio.Ooxml.DrawingReader` takes every anchor of a sheet's drawing part into `Sheet.Drawings`, and FS-03 §14's `AnchorGeometry` resolves each to a rectangle. What it does with one is extend a *used range* — the rectangle joins §4.2's union — and, since RE-1162 phase 4a and RE-1244, draw it: §12's layer 7 now carries FS-19's autoshapes, connectors and groups, and a chart through the painter `WorkbookConversion` composes on every conversion. **The premise this asymmetry used to rest on is therefore gone** — for a frame the metrics *do* reach there is now an op saying where on a page it sits — and the asymmetry stands without it, because the two clips do different things. The CF clip only **removes**: every page's own slice lies inside the metrics, so the area it cuts is area no page shows and the rectangle that survives is where the rule is. A frame outside the metrics is on no page at all — the engine plans it once and paints it nowhere, which `LAY/drawing-frame-pages`' off-area frame is the fixture for — so clipping that to the metrics would not trim a rectangle, it would **move** one, onto the edge of the grid where nothing is drawn. That is the guess, and it is a guess whatever the frame's family renders. The refusal also stays reachable on a sheet that *did* print, for a reason §4 states outright: §4.1's `_xlnm.Print_Area` is **not trimmed** and clause (e) extends §4.2's rectangle only, so a frame anchored outside a declared print area is outside the metrics of a sheet that paginated. **The one case that is not refused is a sheet that printed no page at all** (RE-1077): its grid is empty, so every anchor on it is past the metrics, and refusing would discard every region on every *other* sheet of the workbook over a frame no page of the document shows. That is not a clip — no rectangle is guessed at, none is emitted — and it is ordinary input rather than a hostile shape — though RE-1147 changed which shape it is. FS-03 §4.2's clause (e) ("(M1S) a drawing anchor rectangle (FS-05) intersects it") is implemented, over `Sheet.Drawings`, so a worksheet whose only content is an embedded chart now **has** a significant cell and does paginate. A sheet that printed no page is one §4.3 gave none — FS-10's `--sheets` excluded it, or it is hidden, or nothing on it is significant — and the workbook half still reads its frame off the drawing relationship in every one of those, because it reads the package and not the pages. Pinned by `WorkbookProbeTests.A_chart_frame_on_a_sheet_that_printed_no_page_is_no_region_rather_than_a_refusal` and, over the real adapter, `LayoutProbeGeometryTests.A_chart_frame_on_a_never_printed_sheet_does_not_void_the_workbook`. | Decide now — **as of RE-1086 the layout half runs in a real `score` run** (RE-1077 wrote the implementation, FS-01 §3.1's report-free intake composes it) — on the same corpus pass `OPEN-26` needs, and settle the **extent** as well as the clip. **Which extent the geometry publishes:** today the seam is given one grid per sheet and the pages are indexed into it, so the CF clip and the pagination are forced to share an extent; publishing FS-01 §3's used range *beside* the pagination's grid is what would make the clip the engine's own, and it is the thing to ask the FS-03 front for — `ProbePage` carries one grid per print area and no used range, so asking for it is now a change to a published surface rather than a note on a design. **What the difference costs:** count the CF ranges whose `@sqref` exceeds the sheet's grid, count the sheets whose `_xlnm.Print_Area` reaches past the rows and columns their cells occupy — the only case in which the two extents differ at all — and check whether any clipped region's metrics differ from the unclipped rectangle's by more than RUBRIC §3.3's noise floor. If the print-area case is empty on the corpus and no metric moves, this row closes as implemented. The one thing the implementation does *not* do is record the clip per region: the HRN table is closed, W2509 is the engine's code and not this project's, and a `clipped` flag on `ProbeRegion` would widen a seam three sources share for one producer's benefit. If step 6's per-area rollup turns out to need the distinction, that flag is the remedy and this row is where it is decided. |
| OPEN-28 | **Which directory a second engine's run writes into.** §1.2 keys `runs/` on `<engineVersion>/<profile>/<id>/`, which was written when one engine could produce a candidate; §6 introduces a second, and a competitor pinned at a version string the engine under test also carries would write its `candidate.pdf` and its `score.json` over the engine's. Nothing in §1.2 or §6 says the engine's name is part of the path, and nothing says it is not. **Documented fallback, implemented (RE-660):** §1.2's layout is used exactly as written, and no run directory is invented for competitors — the engine each document belongs to is `score.json`'s own `engine.name`, and `harness competitors` names the competitor and its pin on stdout before that leg's verdict lines, so a sweep's output says which run wrote which directory even where two of them share one. Refusing a collision was not taken: the refusal would be behaviour this specification does not ask for, and it would fire on the one case a benchmark most wants measured. | Decide at the first sweep that pins a competitor, which is `OPEN-6`'s to unblock — the version strings that will actually collide are unknown until a real pin exists, and a layout chosen against imagined ones would be a guess with a directory in it. The shapes to weigh: a segment per engine (`runs/<engineName>/<engineVersion>/…`, which moves every existing path and so is a §1.2 amendment with a migration in it), a segment only competitors carry (which makes the layout depend on which engine ran, and asks §1.2 to state a rule about that), and leaving it as is with the collision recorded. Whichever is chosen amends §1.2's layout block and this row moves with it. |
| OPEN-29 | **What "the scope of the release under test" is, for any release other than M1.** RUBRIC §8 selects *O(f)* by "the tags in *T(f)* whose milestone is beyond the scope of the release under test, or OUT", and the rubric defines that scope exactly once: §7.1's "committed M1 scope (every tag's milestone in `spec/features.yaml` is M1)". So at M1 the set is decided and at every later release it is not — and the value is a pin (`release` in `spec/harness-config.yaml`, §1.2), so the day it moves the whole corpus's obligations move with it. **Documented fallback, implemented:** FS-00 §7's token order (`M1 | M1S | M2 | M4 | M5 | M6 | OUT`) is read as the progression it is written as — a release's scope is every milestone at or before it, and `OUT` is in no release's scope ever. That reproduces §7.1 word for word at M1 (scope = {M1}, so *O(f)* = M1S, M2, M4, M5, M6, OUT) and is corroborated at M4 by §1.7's own row, which extends the coverage rule "to all M1S + M4 feature IDs" — ids a milestone can only be asked to cover once it commits to them. `release: OUT` is refused by the config reader rather than interpreted: OUT names content that is out of scope forever, and RUBRIC §8 puts it beyond every release, which a release equal to it could not be. | Decide with the rubric's signatories, at the revision §11.3 already schedules, or at the first gate that is not G1 — whichever comes first, and the second is the one with a deadline: the pin cannot move to M4 on this front's reading of a sentence RUBRIC did not write. Two questions in one row. Whether a release's scope really is every earlier milestone — M2 is the awkward one, because §1.7's M4 row names M1S and M4 and not M2, and M2's ids are launch-surface features (FS-00 §7) rather than rendering ones, so a corpus file tagged only M2 is a case nobody has met yet. And whether "beyond" should be read off an order at all, rather than off an explicit per-release scope list the rubric states — which is the shape that cannot go wrong by re-ordering a vocabulary, at the cost of a rubric edit per release. Evidence to bring: the tag histogram of the corpus at the time (`harness coverage --report`), which says how many files each reading would move. |
| OPEN-30 | **How a reader of a compat report establishes that a font was substituted** — RUBRIC §8's `ofl-only` clause, and the slot FS-13's `HRN012` gives it. §8 says "every substituted font must additionally appear in `fonts.substitutions`" and §2.5 says "absence is an honest-flagging failure"; neither says what the *presence* is measured against, and the harness has no independent list of the families a workbook requested. Nor does the Warning-codes table have a place to put the answer: `HRN012`'s template is "Honest-flagging failure: {featureId} not reported in compat report of {id}", and an undeclared substitution has no feature id. **Documented fallback, implemented:** every family in `fonts.missing` must appear as a `requested` in `fonts.substitutions`, compared ordinally, and a family on one list and not the other takes `HRN012` with the slot carrying `fonts.substitutions[requested=<family>]` — the record that is absent, named rather than paraphrased. The basis is FS-06 §1's own reporting contract: a family reaches `fonts.missing` only when the conversion "resolved it only by step 5/6", which is a resolution whose `UsedFamily != Requested.Family`, and that same sentence requires such a resolution to append a `fonts.substitutions` row. Ordinal rather than FS-06 §3's case-insensitive family match, because both lists come out of one engine's one resolution record: a case difference between them is the engine disagreeing with itself, not a lookup this side may smooth over. **What the fallback cannot see is the point of the row:** a substitution that left no trace in the report at all is invisible to every reader of that report, so the clause is enforced against what the report admits and not against what the workbook asked for. | Decide with the rubric's signatories and the FS-06 front together, at the first `ofl-only` corpus run that produces a substitution — which needs the rig, the profile materialised against its lock (§2.5) and at least one corpus file requesting a Microsoft family. Two shapes to weigh. Give the harness the requested-family list independently, by loading the workbook through `Rendlio.Ooxml` in the probe mode §3 step 4 already uses, and compare that against `fonts.substitutions` — which makes the clause enforceable against the file rather than against the report, at the cost of a second font-resolution rule living in the harness. Or state in RUBRIC §8 that the clause is a consistency check on the report, which is what the fallback implements, and say so plainly. Whichever is chosen, this table needs a template `HRN012` can carry an undeclared substitution in, or a code of its own — the current slot is named `{featureId}` and is being handed a record path. |
| OPEN-31 | **Whether §4.2 rule 3's "or any new CRITICAL" is an independent disjunct or an example of a band letter worsening.** The two readings differ for exactly one shape: a file already at band D whose CRITICAL count rises while its letter does not. For every other file a first CRITICAL *is* a move to D, so RUBRIC §6's letter rule already catches it and the clause adds nothing. The documents do not agree on their face. RUBRIC §6's own regression sentence is about letters and letters only — "any file whose band letter worsens (A→B, B→C, C→D, or any step spanning more than one letter)" — while §4.2 rule 3 quotes that sentence and substitutes four words for the last clause, which under the letters-only reading are inert. RUBRIC fixes the bands and §4.2 fixes the gating procedure (§6 says so), so the four words are procedure and ought not to be inert. **Documented fallback, implemented:** the independent-disjunct reading — a rise in the CRITICAL count is a regression at equal band — which is why `spec/corpus-baseline.json` records `criticals` beside `band` and why `HRN017` prints both on both sides. **Rule 4's ratchet is read symmetrically with it**, which §4.2 does not state either and which this row therefore also carries: a CRITICAL count that *falls* at an equal letter is an improvement and is written through. It has to be, or the fall is never recorded and a later rise back to the old count is invisible — the strict reading would fire once and never again. The two halves stand or fall together, so a ruling that drops the disjunct drops this clause with it. Chosen in that direction because the failure modes are not symmetric: a gate that reports a regression nobody meant costs a conversation, and one that misses a second CRITICAL on a file already known to be broken hides a real fidelity loss behind a letter that could not get worse. Pinned by `NightlyGateTests` and by §Fixtures' `harness-baseline-gate`, so a ruling the other way is one assertion and one fixture row rather than an excavation. | Put it to the rubric's signatories with §4.2, at or before the first signed nightly — it needs no rig, no corpus and no measurement, only a ruling, and until a band-D file exists the two readings agree on every row a run can produce. Two settlements are available and each is one edit. Amend RUBRIC §6's regression sentence to name the CRITICAL count, which makes the disjunct the rubric's and this row's fallback its implementation; or amend §4.2 rule 3 to drop the four words, which makes the letters the whole test and takes `criticals` out of the baseline schema. Whichever is chosen, the other document moves in the same change. |
| OPEN-32 | **Which engine version's runs §5 aggregates, when the run tree holds more than one.** §1.2 keys `runs/` on `<engineVersion>/<profile>/<id>/`, so two runs of two builds coexist in one tree by design — a developer re-scoring after a change has exactly that tree — while §5.2 gives the aggregate one `engine{version}` and §5.1 says only "all `score.json` files". Nothing in §5 chooses, and every candidate choice is wrong in a way somebody would not notice: taking the newest publishes a partial run whenever the newer build scored fewer files than the older, taking the union attributes one build's bands to another under a single version string, and taking the one with the most files makes the published figure depend on which run happened to finish. **Documented fallback, implemented (RE-655), corrected (RE-1444):** a tree holding two builds of the engine under test is refused with §4.2's exit 2, naming both, and the operator aggregates a tree holding one run — the fail-closed direction, since the failure the other three share is a published benchmark figure that cannot be reproduced from any single run, which is the one property RUBRIC §1.3 asks of a cited result. A tree holding **no** score for the engine under test is refused the same way: §5.2's `engine.version` would have nothing to name. Competitor rows are exempt from the count by construction — §6 rule 3 makes a competitor's version its *pin*, so every row of one benchmark carries one value and a drift from the build that answered is `HRN009`. **A build is the `runs/<engineVersion>` DIRECTORY and not the document's field, and the first implementation compared the field — so this row's refusal could not see the case it was written for.** The harness files a run under the version the binary reported — its informational version, `1.0.0+<sha>`, build metadata and all — while `score.json`'s `engine.version` is the one FS-09 §2's report carries, that version with its build metadata removed, `1.0.0`, which every build of one release shares. A guard comparing the field therefore saw one version where the walk saw two directories, and on 2026-12-04 it published 385 rows drawn from three commits under a single `engine.version`, with one file counted twice — the exact union arm this row names as wrong, measured in the unpublished fidelity note first-score §9. The comparison is over the pair, segment and field, and the refusal names the segments, because a directory is what an operator moves. **And the population is de-duplicated by `(engine, profile, id)`, refused the same way:** §5.1's "all `score.json` files" is a walk over two roots, so one file scored into both under one build is two documents the build guard cannot separate, and `ProfileAgg.files` counts documents — it moves `files`, a band count and every percentage over them, and a public id would appear twice in `perFile`, which §5's amendment gives a scoreboard no reading for. Keyed on the engine so §6's rows are not caught by it: a competitor benchmarked over the same file under the same profile is one score in each of two populations, not two in one. Keyed on the profile for the same reason: §4.2 rule 1 scores every file under both §2.5 profiles, so one build files each id once under each, and those are the two populations URS ENG-22 publishes side by side. | Decide with the nightly front, when `run --nightly` lands: that job produces exactly one tree per run, so the shape of the answer is probably a workflow rule ("aggregate the tree this run wrote") rather than a selection rule inside the verb — in which case this row closes by stating that in §5.1 and the refusal becomes the guard for a tree assembled by hand. If instead the verb is expected to choose, the choice needs a `--version` on §7's row for `export-benchmarks`, which is an edit to that table, and §5.2 needs a sentence about what a partial run publishes. Evidence: `ExportBenchmarksRun.Pins`, `ExportBenchmarksVerbTests.A_run_tree_holding_two_engine_versions_is_refused` and its build-metadata twin `…A_run_tree_holding_two_builds_of_one_engine_version_is_refused`, `ConfidentialStoreTests.Export_benchmarks_refuses_one_files_score_held_by_both_run_trees` for the two-root half, and the two arrangements the de-duplication key must not refuse: `…A_competitors_scores_make_a_competitor_row_and_never_a_profile_one` for its engine and `…A_file_scored_under_both_font_profiles_is_one_score_in_each_and_never_a_duplicate` for its profile. |
| OPEN-33 | **Measured on 2026-12-04 (RE-1433), and the exclusion stands: `Pages.Count` answers `0` for a hidden sheet and for a very hidden one, and does not throw.** The question was: **What Excel's `PageSetup.Pages.Count` answers for a worksheet it did not export.** §2.2 rule 3's `sheetPages` reads that property for every worksheet in `Worksheets` order, hidden ones included, and §3 step 3 excludes the hidden rows from the comparison. The exclusion is decided by the `visible` flag the same reading carries, so no comparison depends on the number — but the number is written into every sidecar, and the first reader of one will ask what it is. Nothing here measures it: no rig is commissioned (`docs/ops/oracle-rig.md`, "Status: not commissioned") and no export exists, so any sentence stating what Excel answers there would be an inference about Excel, which CONTRIBUTING.md's first hard rule sends to this table instead. **Documented fallback, implemented (RE-1145):** the hidden row is carried on the sidecar verbatim and never compared, and `spec/fixtures/HARNESS/harness-sheet-pagecount/` gives its hidden sheet a count far from the candidate's `0`, so a rule that compared the row anyway could not pass by coincidence. | One line of the first rig session, alongside §7.2 step 4's read of the sidecar: export a workbook holding one visible sheet and one hidden sheet whose print area would paginate to a different number, and record what `Worksheets(i).PageSetup.Pages.Count` answered for the hidden one — and whether it answers at all — in the unpublished oracle-probe records. The exclusion stands either way and closes with a sentence in §3 step 3 naming the measured behaviour. What the answer decides is the failure shape: if the property **throws** on a hidden sheet, today's `sheetPages` read degrades the *whole* sidecar to a v1 (rule 3's amendment), which is a large price to pay for one hidden sheet and would want a per-sheet fallback in rule 3 rather than an all-or-nothing one. |
| OPEN-34 | **Where a confidential band baseline lives, and whether `run --nightly` and `rebaseline` may read the registered store to find one.** §4.2's gate compares each measured `(file, profile)` against a row of `spec/corpus-baseline.json`, which is committed and reviewable — so a row naming a `CNF-` file is the per-file record §1.6 forbids, `BandBaseline` refuses one, and a refused row fails the whole read. Since RE-1274 a confidential file **can** be scored, on the registered machine and into the store, so for the first time there is a band with nowhere to be recorded; before that the question could not arise, because the oracle backlog refused the entry before any candidate was rendered. **Documented fallback, implemented:** `run --nightly`, `rebaseline` and `competitors` read the public tier only, on every machine including the registered one, so a confidential entry is refused exactly as it was before a store existed and `spec/merge-freeze.json`'s confidential count stays 0 by construction. The shapes to weigh when it is decided: a baseline file inside the store keyed the way the committed one is (which makes the gate's inputs depend on the machine, and needs §4.2 to say what a run that could read only one of them reports), or leaving the confidential tier permanently outside the gate and saying so in §4.2 rather than leaving it to follow from a reader's refusal. | Decide when the first confidential regression question is asked — which is the first time two scored runs over one store entry exist, and not before: until then every candidate answer is a guess about a comparison nobody has needed. Evidence to bring: how many store entries have been scored twice, and whether any band moved. |
| OPEN-35 | **How large the locale bias of a §1.8 battery score is, and whether a battery file's own locale can be read off the workbook at all.** §3 step 1 takes `--culture` from the entry's sidecar `locale`; §1.8's population has no sidecar, so every file is rendered under `en-US` against an oracle desktop Excel exported under the rig's own regional settings. A file Excel formatted under another locale therefore compares two regional shapes, the difference carries digits, and §3 step 5c scores it `C-TEXT-NUM` — a CRITICAL, taking the file to band D under RUBRIC C2. That is the same shape §3 step 1 already states for built-in ids 15–17, and it is stated there as a known bias rather than a fault. What is unknown here is its SIZE: with no ids and no tags there is no way to say how much of a battery's band-D count is the engine and how much is the culture. **Documented fallback, implemented (RE-1277):** `en-US` for the whole population, named in §1.8 rule 8 and in the verb's own summary, and a band D reached solely through it is to be read against that sentence. | Score one battery run twice under one seed — once under `en-US` and once under a culture read off each workbook's own `xl/workbook.xml`/`docProps` where it states one — and report the band movement and the `C-TEXT-NUM` delta as counts. If the movement is small the bias is small and the row closes with `en-US` recorded as sufficient; if it is large, §1.8 needs a per-file culture and the question of where one comes from. **Owner: the operator** — it needs the rig and a battery population, neither of which is in this repository. |
| OPEN-36 | **What a page the harness cannot rasterise for its size scores.** §3 step 2 states one failure — "Rasterisation failure → HRN004, band D, stop" — and `HRN004`'s row reads that as pdfium *returning an error*. A page pdfium never gets to refuse, because the raster it would have to allocate does not fit, is the third member of the family `OPEN-22` opened with a document the text reader refuses and `OPEN-24` continued with a page too small to measure, and §3.1's closed set has no code for it: `C-RENDER-FAIL` would attribute this front's own ceiling to the engine, and on the oracle side to Excel. Measured 2026-12-04 over the 360-entry public mirror, where one entry took `PDFtoImage` 5.1.1 through a bare `System.Exception("Unable to allocate pixels for the bitmap.")` out of `PdfDocument.RenderSubset` and ended the whole run at exit 2 with every later id unscored. **Documented fallback, implemented (RE-1432):** step 2 reads the media boxes before it rasterises anything and refuses a document any of whose pages is past `RasterConstants.MaxPagePixels` — `Array.MaxLength / 4`, the largest plane `PdfRaster.Read` can address, since the read buffer is four bytes per pixel in one `byte[]` whose length is a 32-bit `SKImageInfo.BytesSize`. The document is **not measured on either side** — no raster, no page count, no finding, no band and no `score.json` — and the run takes **HRN023** (error) naming the file, the page and the extent. No finding, for `HRN015`'s reason. The ceiling is arithmetic and is deliberately not a memory budget: it is the one bound on a page that is a property of this code rather than of the box, so the same corpus file is refused on every machine, which a budget measured in available memory would not be. It is therefore **not** a promise the machine can honour — a page well under it can still be more memory than the box has, and that case is not this rule's but the scoring loop's, which records the document, scores every id after it and takes §4.2's exit 2. | Decide at the first corpus file whose page dimensions are known. **Which ceiling the mirror crossed is now partly measured, and it is not this one.** The three ids the 2026-12-04 run could not get through were `PUB-0059`, `PUB-0255` and `PUB-0289`; a later run on a quieter machine scored `PUB-0059` and `PUB-0255` cleanly — same bytes, same build, same box — and a page that rasterised is by construction under `Array.MaxLength / 4`, so this guard refuses neither of them and what handled them was the memory ceiling and the loop, not the arithmetic one. `PUB-0289` never scored, so its dimensions are still unknown and it is the one id that could yet land here; it is also the id `OPEN-37`'s budget is about. So this guard forecloses a real class deterministically and is **not** what answers the repro that prompted it. The **number** is the question the evidence settles — an arithmetic ceiling admits a page costing several gigabytes on one box and none on another, so the shapes on the table are a memory budget per page with the pixel count derived from it, a budget read from configuration beside a `paths.rasters`, and leaving it where it is. Whether the refusal is exit 1 or §4.2's exit **2** wants the same evidence `OPEN-22` collects and for the same reason: a page this front cannot hold is the apparatus meeting a document, while a candidate that emitted one is a fidelity result. Owner: **the harness front** — a synthetic PDF with an oversized media box settles the rule; only the corpus settles the number. |
| OPEN-37 | **How long a scoring run gives one corpus file, and what it does with the work it abandons.** §2.2 rule 1 budgets one Excel export at 300 s; §4.2 and §3 budgeted the scoring side at nothing, and the omission was measured on 2026-12-04 over the 360-entry public mirror: a `run --nightly` reached `PUB-0289` and was still on that one document twenty-five minutes later when it was killed, so the §4.2 gate did not terminate over that corpus at all. The same run had already scored `PUB-0059` and `PUB-0255`, which an earlier capped pass had cut off at 420 s — same bytes, same build, same box — so the quantity is a property of the machine and its load and not of the document, which is what makes it unanswerable in advance and different in kind from `OPEN-36`'s arithmetic ceiling. **Documented fallback, implemented (RE-1432):** §3's amendment of the same date — `RunBudget.PerFile` = **15 minutes** per file for every verb that scores a corpus file against an oracle (**`OPEN-38`** records the two callers of §3 that are outside it), **`HRN024`** (error) naming the file and the budget, the document not measured on either side, and §4.2's exit 2. Fifteen minutes is an apparatus decision and not a measurement: it is three times §2.2's per-file figure over strictly more work, and comfortably above the 420 s at which two files that were genuinely scoreable were cut off. **Two costs are accepted rather than solved**, and neither is hidden: the bound is on the run's patience and not on the work, because the §3 step 2 rasteriser takes no cancellation — so an abandoned file keeps its thread and its memory until the process exits, contending for no path because every artefact is under that file's own id — and a budget measured in wall-clock is the one place a scoring run is not a pure function of its inputs, so a file close to the budget can be measured on a quiet machine and abandoned on a busy one. **And the budget alone does not make the nightly job finish**, only the nightly *run*: `corpus-nightly.yml` caps the job at 180 minutes, so a corpus in which more than about a dozen files timed out would still be killed by the job before the verb returned — a termination guarantee of `corpus × profiles × budget` is not a schedule. That is the intended shape rather than a residual gap: a budget tight enough to bound the job would be tight enough to cost a healthy file its verdict, and the number that resolves the tension is this row's task. | Measure the per-file wall-clock distribution of a full public-mirror score on the registered rig — one run, per-id elapsed recorded — and set the budget from it: a figure at, say, ten times the 99th percentile is a bound that cannot cost a healthy file its verdict, which fifteen minutes is only assumed to be. The same run answers `PUB-0289`, the one id that has never scored: if its pages turn out to be over `OPEN-36`'s arithmetic ceiling it is refused before it is allocated and this row never sees it, and if they do not, it is this row's subject and the first file to prove the budget necessary. **Owner: the harness front** for the rule, **the operator** for the run, since the mirror is not on every checkout. Also open, and deliberately not decided here: whether an abandoned file should be re-attempted once at the end of a run, as §2.2 rule 1 retries an export once — a retry is worth its cost only if timeouts turn out to be load-driven rather than document-driven, which is the same measurement. |
| OPEN-38 | **Whether §1.8's `battery` and §2.4's `rebaseline` carry §3's per-file budget, and what each does with a file it did not measure.** §3's amendment of 2026-12-04 (RE-1432) budgets one corpus file and every verb that scores one against an oracle, but the §3 pipeline has exactly three callers in this tree and only one of them is `score`: `BatteryRun` and `RebaselineRun` drive `DiffPipeline.RunAsync` directly and neither is budgeted, so the unbounded page that amendment exists to end is still reachable through both. `battery` is the worse of the two on exposure — §1.8's population is arbitrary third-party input, which is where a page nobody can rasterise comes from in the first place. **What is blocked is not the budget but the outcome**, and that is why this is a row rather than an omission: §3's answer for a file it gave up on is §4.2's exit 2, and neither verb has a place to put one. `battery` scores pass-or-fail (`errored ? ExitGateFailure : ExitPass`) with no infrastructure arm for a scored run, so a timed-out handle would have to be reported as a gate failure — the corpus speaking — which is the exact misattribution `HRN023` and `HRN024` were minted to avoid; and `RebaselineRun.CompareAsync` returns a per-file result that is an input to §2.4's report counts, so "not measured" is a shape §2.4's report does not have. **Documented fallback, implemented:** both stay unbudgeted, §3 rule 2 names them as outside it and says so in the normative text rather than asserting a universal that is false of the tree, and no verb claims a bound it does not have. | Decide per section, and they are two decisions rather than one. For §1.8: whether a battery run gains an infrastructure code, or whether a timed-out handle is simply one more unopened file beside `HRN021`'s — the second is cheap and may be right, since §1.8's output is a histogram and a handle missing from it is already a counted outcome. For §2.4: whether the re-baseline report gains an "unmeasured" row class, which is a change to §2.4 step 3's published shape and wants the same evidence `OPEN-37` collects — a per-file wall-clock distribution, taken once on the registered rig, tells both sections whether any of this is reachable in practice or only in principle. **Owner: the harness front** for both. Until then the exposure is real and stated; the one thing this row forbids is a sentence anywhere claiming those two verbs are bounded. |
| OPEN-39 | **Which COM failures out of an Excel export mean the instance is gone, and which mean Excel declined the workbook.** §2.2 rule 1's amendment of 2026-12-09 turns on that distinction — a death is retried against a rebuilt rig and a refusal is `HRN001` — and the rule that decides it is a list of HRESULTs in `tests/Rendlio.Harness.OracleRunner/RigLoss.cs`. **Two of its members are measured and the rest are read off `winerror.h`**: run `e25e523124ad` produced `RPC_S_CALL_FAILED` (`0x800706BE`) as the instance died and `RPC_S_SERVER_UNAVAILABLE` (`0x800706BA`) on all 607 calls after it; `CO_E_OBJNOTCONNECTED`, `CO_E_SERVER_EXEC_FAILURE`, `RPC_E_CONNECTION_TERMINATED`, `RPC_E_SERVER_DIED`, `RPC_E_SERVER_DIED_DNE`, `RPC_E_DISCONNECTED` and `RPC_S_CALL_FAILED_DNE` are on the list because they say the same thing in the same two ranges, not because this rig has produced one. **The costs are asymmetric and that is why the list errs where it does**: a refusal misread as a death spends one restart and one more attempt on one file when the misreading does not recur, and stops the run at that file when it does — §2.2's amendment ends a run on a fresh instance's death, so a listed code that a live Excel raised for one workbook on every attempt would stop every run of that queue there, loudly, with exit 2 and the handle named — while a death misread as a refusal is recorded silently as a fact about a file, and a missing code that recurs on every call after a death spends the rest of the queue that way. So a member that should not be there fails loud, and a missing one is the defect this row's amendment exists to end. **Documented fallback, implemented:** an HRESULT not on the list is read as Excel refusing the workbook, which is what every failure was read as before. | Keep the runner's stderr from the next full battery run and read the HRESULTs behind its `HRN001` lines. A death on a listed code is rebuilt and retried and leaves no line on stderr and no trace in `export.json`; only a run that stopped leaves a `not-attempted` tail and an `abandoned` member. So what a run can show is a death on a code the list lacks: an `HRN001` carrying an RPC- or CO-range HRESULT on one handle, and the handle after it answering normally, because its own first call met the listed `RPC_S_SERVER_UNAVAILABLE` and was retried. Two runs of §1.8's population at 2,000 handles each is roughly three expected deaths; saying whether `0x800706BA`/`0x800706BE` are the whole of what this rig does also needs the deaths that recovered counted, which needs the runner to report a rebuild it recovered from — it does not yet. **Owner: the harness front**; the evidence is the operator's, and it is a by-product of runs §1.8 wants anyway rather than a session of its own. |
