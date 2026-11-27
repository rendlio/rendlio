# Oracle re-baseline log

Every move of the oracle build pin, and the review that authorised it (FS-13 §2.4). The pin lives in
`spec/harness-config.yaml` as `oracle.build` + `oracle.channel`; it names the tree
`oracle/<build>-<channelCode>/` that every published Rendlio Sheets score is measured against, and
moving it changes what every one of those numbers means.

This file is both halves of that: the **record** reviewers write at each re-baseline, and the
**register** the harness resolves `oracle.reviewRef` against. It is not a diary — an entry here is a
load-bearing artefact, and a pin citing an entry that is not below stops every `harness` verb.

**Status: commissioned, no re-baseline yet.** The rig of FS-13 §2.1 was registered on 2026-11-25
(RE-1143) and its first pin is [RB-0001](#entries) below — the commissioning row, not a re-baseline.
No build has moved since, so no §2.4 review has been carried out. A blank is still a blank: nothing
here may be inferred, and no row may be written for a build nobody exported.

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
| RB-0001 | 2026-11-25 | — | 16.0.20326.20132-CC | 1 | accepted | Dimitrie Vatra | RE-1143 |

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
