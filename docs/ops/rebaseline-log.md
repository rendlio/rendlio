# Oracle re-baseline log

Every move of the oracle build pin, and the review that authorised it (FS-13 §2.4). The pin lives in
`spec/harness-config.yaml` as `oracle.build` + `oracle.channel`; it names the tree
`oracle/<build>-<channelCode>/` that every published Rendlio Sheets score is measured against, and
moving it changes what every one of those numbers means.

This file is both halves of that: the **record** reviewers write at each re-baseline, and the
**register** the harness resolves `oracle.reviewRef` against. It is not a diary — an entry here is a
load-bearing artefact, and a pin citing an entry that is not below stops every `harness` verb.

**Status: two re-baselines carried out, 2026-12-03 and 2026-12-29.** The rig of FS-13 §2.1 was registered on
2026-11-27 (RE-1143) and its first pin is [RB-0001](#entries) below — the commissioning row, not a
re-baseline. Current Channel then published `16.0.20326.20144` and the rig took it, because neither
of the update-suppression mechanisms FS-13 §2.1 names is in force on it
([`oracle-rig.md`](oracle-rig.md) §3 item 2). [RB-0002](#entries) is the §2.4 move onto that build,
and it is **degenerate**: no `oracle/` tree exists on this machine under either build, so steps 2
and 3 had nothing to re-export and nothing to diff. It is recorded as that and not as a comparison —
a blank is still a blank: nothing here may be inferred, and no row may be written for a build nobody
exported. [RB-0003](#entries) of 2026-12-29 is the second move, onto another build on another computer, and
degenerate for the same reason.

## 0. Precedence

| Document | Role |
|---|---|
| **FS-13 §2.4** | The **requirement**. Normative. |
| `docs/ops/oracle-rig.md` | The rig's registration record and runbook — where the update of step 1 is applied. |
| This file | The **record** of each review, and the register the pin cites. |

Where this file and FS-13 §2.4 disagree, §2.4 wins. The five steps below are quoted from it rather
than paraphrased, for that reason.

## 1. The procedure (FS-13 §2.4, verbatim)

> 1. Updates are applied manually on the rig (never silently) when the pinned channel publishes a new build.
> 2. The full corpus is re-exported under the new build into a new `oracle/<newBuild>-.../` tree. The old tree is retained (keep the last 2 builds).
> 3. The differential pipeline (§3) is run oracle-vs-oracle: old baseline as "oracle", new baseline as "candidate". Every file whose verdict is worse than band A (RUBRIC §6) goes to human review.
> 4. Reviewers classify each change as (a) Excel rendering change — accept new baseline, note in `docs/ops/rebaseline-log.md`; or (b) rig fault — fix and re-export. HRN011 summarises the diff count.
> 5. **Only after review does the harness config pin move to the new build. The scoreboard records which Excel build each published score used.**

Steps 1 and 2 happen on the rig and are the operator's; step 4's classification is a person's
judgement. Step 3 is a command, and step 5 is an edit this file gates.

## 2. Running step 3

```bash
dotnet run --project tests/Rendlio.Harness.Cli -- rebaseline \
  --old 16.0.19029.20144-MEC --new 16.0.20228.20190-MEC
```

It reads the two `oracle/<build>-<channelCode>/` trees, runs the FS-13 §3 pipeline over every id
both of them hold — old as "oracle", new as "candidate", with step 1 skipped because neither side is
a render — and writes the review report to
`runs/rebaseline/<oldBuild>__<newBuild>/review.md` (and `review.json` beside it). `HRN011` on stderr
carries the diff count. Exit `0` means the diff was measured, whether or not it found changes; `1`
means something error-severity stopped a file being measured; `2` means nothing was measured at all.

`review.md` is the document step 4 is carried out on. It has a row per file worse than band A and an
empty column for each of step 4's two outcomes — `excel-change` and `rig-fault`. Fill those in as
you review; the harness classifies nothing, because §2.4 step 4 gives it no rule to classify with.

## 3. Writing an entry

One row per review, appended to [§Entries](#entries) when step 4 is complete. The columns:

| Column | What it holds |
|---|---|
| `Entry` | `RB-nnnn`, allocated in sequence. This is what `oracle.reviewRef` cites. |
| `Date` | ISO `yyyy-MM-dd`, the day the review concluded. |
| `From build` | The pin's previous value, `<build>-<channelCode>`. `—` on the commissioning row (see below). |
| `To build` | The build reviewed. The pin may move to this and to no other. |
| `Files reviewed` | How many files the review looked at — the `{n}` of the run's `HRN011`. |
| `Outcome` | `accepted` (step 4 (a): the new baseline stands) or `rejected` (step 4 (b): a rig fault; re-export, the pin stays). |
| `Reviewers` | Who reviewed it. Names. |
| `Tracker` | The `RE-nnn` key the re-baseline was carried out under. |

Then, under [§Reviews](#reviews), a short section per entry: the per-file classifications the
reviewers made, and anything about the run a later reader would need. That prose is not parsed —
the table is. Keep the run's `review.md` with it: the table is the conclusion, and `review.md` is
the evidence.

**The commissioning row.** The first pin a rig ever has is not a §2.4 re-baseline; it is FS-13
§2.1's registration, and nothing precedes it. It still gets an entry, with `—` in `From build`,
because the harness resolves *every* pinned build to a row here — which is what makes a silent pin
move impossible rather than merely forbidden. That requirement is this register's, not §2.4's
sentence: §2.4 governs the move, and a rule that only governs moves cannot see the first one.

**A degenerate re-baseline: no tree on either side.** Decided 2026-12-03 (RE-1341), on the entry it
governs. A rig that has never exported a baseline can still be moved off its build — the channel
moves it — and when that happens §2.4 steps 2 and 3 have nothing to act on: no old tree to
re-export against, no oracle-vs-oracle diff, no `review.md`, and no file for step 4 to classify. The
entry is still written, and it is written as **that**: `Files reviewed` counts the export the pin
rests on rather than a diff, the review section says in terms that no comparison was made and that
what the two builds render is unmeasured in both directions, and **no comparison is invented to fill
the column**. `From build` still carries the pin's previous value — the degeneracy is about steps 2
and 3, not about what preceded the pin, and writing `—` would make the register claim the row was a
commissioning. `RB-0002` is the worked example.

**An entry is written once and not edited.** A review that was wrong is superseded by a later entry,
never overwritten — the pin that cited it existed, and the scoreboard rows published under it say
which build they used (§2.4 step 5).

## 4. What the harness enforces

`spec/harness-config.yaml` is refused, and with it every `harness` verb, when:

- a build is pinned and `oracle.reviewRef` is absent;
- `oracle.reviewRef` names an entry this file does not declare;
- the cited entry's `To build` is not the pinned build — the commonest silent move, where the build
  is edited and the citation is left pointing at the review before it;
- the cited entry's outcome is `rejected` — step 4 (b) re-exports and leaves the pin where it was;
- `oracle.reviewRef` is set with no build pinned, which records a move that did not happen.

So the pin and its authorisation move in one commit or not at all. What the harness does **not**
check is whether the review was any good; that is what the names in the `Reviewers` column are for.

## 5. Retention (FS-13 §2.4 step 2)

The last **2** builds are kept. `harness rebaseline` reports which trees are inside that window and
which may be pruned, and it never proposes pruning the pinned build or either side of the diff being
reviewed — an oracle tree costs a full corpus export to produce, and a pinned build outside the
window is a rig fault to resolve rather than a tree to delete.

Deleting a tree is a manual act. Nothing in the harness removes one.

## Entries

| Entry | Date | From build | To build | Files reviewed | Outcome | Reviewers | Tracker |
|---|---|---|---|---|---|---|---|
| RB-0001 | 2026-11-27 | — | 16.0.20326.20132-CC | 1 | accepted | Dimitrie Vatra | RE-1143 |
| RB-0002 | 2026-12-03 | 16.0.20326.20132-CC | 16.0.20326.20144-CC | 1 | accepted | Dimitrie Vatra | RE-1341 |
| RB-0003 | 2026-12-29 | 16.0.20326.20144-CC | 16.0.20625.20254-CC | 346 | accepted | Dimitrie Vatra | RE-1436 |

## Reviews

### RB-0001 — commissioning

The rig's first pin. There is no diff to classify and no `review.md`: §3's commissioning row is
FS-13 §2.1's registration, and nothing precedes it. What was reviewed instead is the export the
registration rests on — `docs/ops/oracle-rig.md` §7.3, the first-export smoke — which is the one file
in the `Files reviewed` column.

- **Build.** `16.0.20326.20132`, the registry's `VersionToReport` under
  `HKLM\SOFTWARE\Microsoft\Office\ClickToRun\Configuration` for `O365BusinessRetail`, agreeing
  component-for-component with Excel's own `Application.Version` + `Application.Build` (`16.0.20326`)
  read over COM by the runner before it exported anything (FS-13 §2.2 rule 3).
- **Channel.** `CC` — Current Channel. FS-13 OPEN-2 is unmeasured, so `docs/ops/oracle-rig.md` §5.1's
  documented fallback applies: the pin is the channel the rig was on at registration. This is a
  fallback, not a resolution; no churn has been measured on any channel.
- **Outcome `accepted`.** The smoke exported, the PDF was read against its workbook, and the
  sidecar's `machine`, `fontListHash` and `resolvedPaletteHash` agreed with §1 — which is what
  §7.2 step 4 asks of a first export. §6's nine-input probe re-run reproduced every recorded
  verdict on the same build; it is recorded in `docs/ops/oracle-rig.md` §6.1, not counted here,
  because those nine inputs are probe inputs rather than corpus files and no oracle was written for
  them.
- **What this row does NOT certify.** The rig is *registered, not qualified* in §3's own words:
  the 72-hour soak (FS-13 OPEN-8, §4.4) has not been run, and in-app update suppression (§2 rule 7)
  is an operator act still owed. Current Channel publishes new builds; when one lands, the runner
  refuses it as HRN003 rather than scoring under it, and the move is a §2.4 re-baseline with an
  entry of its own.

  **That last sentence came true on 2026-12-02.** `RB-0002` below is the entry it predicted.

### RB-0002 — the first re-baseline, and a degenerate one

The pin moved from `16.0.20326.20132-CC` to `16.0.20326.20144-CC`. Everything in this section is a
reading taken on the rig on 2026-12-03 or a fact read off the committed tree; nothing is inferred
from `RB-0001`.

- **Step 1 — the update.** Not applied manually, which is the first thing this entry has to say
  plainly. §2.4 step 1 requires updates to be applied on the rig deliberately and never silently;
  this one arrived on its own, because neither of the two update-suppression mechanisms FS-13 §2.1
  names is in force on the machine ([`oracle-rig.md`](oracle-rig.md) §3 item 2, unticked since
  commissioning and unticked still — applying one is an operator act on physical hardware and not
  something a repository change can do). Current Channel moved the install between 2026-11-27 and
  2026-12-02. **So this is a re-baseline onto a build nobody chose**, and the honest reading of it
  is that the rig will drift again on Microsoft's schedule until item 2 is ticked.
- **The build, three readings.** Click-to-Run `VersionToReport` `16.0.20326.20144`; `EXCEL.EXE`'s
  own file version `16.0.20326.20144`; and the COM `Application.Version` + `Application.Build` pair
  the runner cross-checks against the registry before every export, agreeing as far as its three
  components reach. `ProductReleaseIds` `O365BusinessRetail,VisioProRetail`. **The channel has not
  moved** — `AudienceData` is still `Production::CC`, so this is a build move inside `CC` and not a
  channel change, and FS-13 OPEN-2's fallback pin is untouched.
- **Steps 2 and 3 — nothing to re-export, nothing to diff. This is the degenerate part, and it is
  recorded rather than worked around.** §2.4 step 2 re-exports the full corpus under the new build
  and step 3 runs the pipeline oracle-vs-oracle. Neither was run, because **no `oracle/` tree exists
  on this machine under either build**: checked on 2026-12-03 in the checkout, in the worktree the
  move was made from, and in the registered confidential store `C:/rendlio-store` — none of the
  three holds one. The commissioning smoke's artefacts were deliberately retired
  ([`oracle-rig.md`](oracle-rig.md) §7.3, last paragraph) and the store's single `CNF-` entry has
  never been exported. So there is no old baseline to compare a new one against, `harness rebaseline`
  had no two trees to be given, and no `review.md` exists for this entry. `Files reviewed` is
  therefore **not** a diff count. **No comparison was invented to fill the gap**, and none may be
  read into this entry by a later reader: what a `…20132` → `…20144` diff would have shown is
  unmeasured in both directions.
- **What `Files reviewed: 1` counts.** The same thing `RB-0001`'s did — the export the pin rests on,
  read against the machine's registration by eye. Here that is
  [`oracle-rig.md`](oracle-rig.md) §7.4: the §7.2 smoke re-taken under `16.0.20326.20144` on a
  throwaway corpus-shaped tree outside every checkout, exporting one curated fixture workbook. Excel
  started, printed a one-page US Letter PDF, and was reaped; the re-run reported nothing to export;
  and the sidecar agreed with §1 on all five of step 4's rows. That export is the evidence behind
  this row, and §7.4 is its `review.md`.
- **Step 4 — the classification, and what it can honestly be.** §2.4 step 4 asks reviewers to call
  each changed file (a) an Excel rendering change or (b) a rig fault. **There is no changed file to
  classify**, so neither label is applied to anything. What was classified is the *event*: the build
  moved because the channel published, on a machine with no suppression, and the machine is
  otherwise the one §1 registers — the palette hash and all ten `rig-state` regional values were
  re-read on 2026-12-03 and every one of them agrees with what was registered at `…20132`. That is
  an Excel-side change and not a rig fault, so the outcome is `accepted` and the pin moves; a `rejected`
  outcome would mean re-exporting a tree that does not exist.
- **One thing that IS a machine change, and it is not this build.** §1's font-list hash moved in the
  same window, from `5051…e1ad` to `0dc1…c1b9`. It is re-read in §1 in the same pass as the build
  and cross-checked by §7.4's sidecar, and **what changed in `C:\WINDOWS\Fonts` is not established**
  — the note under §1's table records the four things ruled out and names a removal as the shape not
  excluded. It is recorded in this entry because a font change is a re-baseline event in its own
  right under §2 rule 9, and a reader comparing a future baseline against one taken before
  2026-12-03 has to know that two inputs moved between them and not one.
- **`From build` is `16.0.20326.20132-CC`, not `—`.** This is a §2.4 re-baseline and the pin's
  previous value is known, which is what that column holds; `—` is the commissioning row's cell and
  means nothing precedes. The degeneracy of this move lives in `Files reviewed` and in the two
  paragraphs above, not in a cell that would make the register claim `RB-0002` was a commissioning.
- **What this row does NOT certify.** The same list `RB-0001` carries, unchanged: the 72-hour soak
  (FS-13 OPEN-8) has not been run, `ms-fonts` is still unregistered, ja-JP is still not installed,
  and update suppression is still owed. It additionally does not certify that `…20132` and `…20144`
  render alike — see steps 2 and 3 above. Every reading in
  [`oracle-rig.md`](oracle-rig.md) §6.1, and every build-stability caveat in FS-01 that cites it,
  was taken under `…20132` and is not re-taken by this entry.

### RB-0003 — a new baseline, on another computer

The pin moved from `16.0.20326.20144-CC` to `16.0.20625.20254-CC` on 2026-12-29 (RE-1436), with the rig
itself: [`oracle-rig.md`](oracle-rig.md) §1 has the second computer's readings.

- **Nothing to compare.** The PDFs of the older build are gone, on every computer. Steps 2 and 3 of
  FS-13 §2.4 therefore had no old side, exactly as in `RB-0002`, and no comparison is claimed.
  `Files reviewed` counts the exports the pin rests on: 346, all of them made that day
  ([`oracle-rig.md`](oracle-rig.md) §7.7).
- **Decided beforehand.** The operator ruled in the task itself that the newer Excel is a new baseline
  and not an error. The bands of the older build (`data/benchmarks/2026-09-17.json`) stay on record for
  what they were measured with, and are no baseline for the new ones: Excel, computer, engine and
  measurement all changed between the two.
- **What it does not certify.** That the two builds print alike. The other open items of `RB-0001`
  stand unchanged: no soak, no `ms-fonts` profile, no Japanese language pack, updates not held off.
