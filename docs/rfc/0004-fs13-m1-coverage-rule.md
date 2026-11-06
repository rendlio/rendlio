# RFC-0004 — FS-13 §1.7's M1 coverage rule is unsatisfiable as written (`OPEN-18`), and the gate it names runs nowhere

**Status:** proposed. No ruling yet, and **nothing in this document has been applied** — not in
FS-13's M1 row, not in `Rendlio.Harness.Cli`, not in `spec/features.yaml`, not in any workflow.

**Filed by:** the harness / corpus front, work item RE-802, 2026-11-06, out of RE-668's second
corpus batch.

**Decision owner:** the **harness front's steward**. `docs/DEVELOPMENT.md` §7 gives each front one
human steward and puts `OPEN`-item arbitration with them by name. `OPEN-18`'s discovery column says
"decide on this FS", which is where the decision belongs but not who may take it: this row narrows a
milestone quality bar, and the module's own fallback text says in so many words that "a corpus front
does not get to narrow a coverage requirement". So the front files and waits.

**Open row answered:** FS-13 `OPEN-18`. §4 additionally asks a wiring question that has no `OPEN`
row of its own.

**Two asks, related but separable:**

| § | Ask | Kind | What is asked |
| --- | --- | --- | --- |
| §3 | `OPEN-18` | a normative rule that cannot hold | Rule A1, A2 or A3 |
| §4 | — | a documented CI job that does not exist | Confirm where the check runs, and the cadence word |

## 0. Scope — what this document does and does not do

It states a rule, shows by measurement that no corpus can satisfy it, prices the three resolutions
`OPEN-18` already names against what is built, corrects one number those shapes are being weighed
on, recommends one, and writes out the replacement text so that the day a ruling lands the edit is
mechanical.

It changes no requirement and no behaviour. `harness coverage` keeps reporting every gap as HRN007
and exiting 1, which is what it does today and what `OPEN-18`'s documented fallback says it should
keep doing until this is ruled. The edits made alongside this document are bookkeeping only: this
RFC's pointer in `OPEN-18`'s discovery column, and three corrections in §1.7 that state measured
fact (§2.4, §2.5, §4).

## 1. The rule

FS-13 §1.7, M1 row, verbatim:

> Every feature ID with milestone M1 in `spec/features.yaml` appears in the `features` tags of ≥ 3
> corpus files. The public tier alone must satisfy this, so the scoreboard is reproducible from
> public data.

And the sentence under the table, as it stood when this was filed:

> `harness coverage` computes the tag matrix and emits HRN007 for every gap; it runs weekly in CI
> and blocks each milestone gate review until clean.

Two claims. The first is a requirement; §3 is about whether it can be met. The second is a statement
of fact about CI; §4 is about the fact that it is not one.

## 2. The measurement

### 2.1 What was run

RE-668 built a 360-file public mirror — RE-663's 328 real-world entries from the Apache POI test
data, plus 32 workbooks authored to close gaps — validated it, and ran the verb. From
`docs/internal/corpus-intake/gap-batch-2.md` §5:

```
$ harness coverage --report …/gap-batch-2-coverage.json
corpus: 101 features of 142 at milestone M1 tagged in ≥ 3 public-tier files,
over 360 public and 0 confidential (FS-13 §1.7).                              exit 1
```

`HRN005` = 0 and `HRN006` = 0 over the whole mirror, and the report records `unknownTags: []` — so
the 41 are a property of the corpus and the registry, not of a sidecar that failed to parse. The
per-feature counts are `gap-batch-2-coverage.json`; the console verdict is
`gap-batch-2-coverage.txt`.

### 2.2 The 41, classified

| Class | Gaps | Can any corpus close it? |
| --- | ---: | --- |
| Output-side — `F-PDF-*` 10, `F-PNG-*` 4 | 14 | **No** — a property of the render, not of any input |
| Engine option / CLI — `F-LIC-*` 8 (since withdrawn), the `F-SEC-*` runtime guards 7, `F-TXT-bundled`/`fonts-dir`/`subset`/`system-fonts`, `F-PARSE-cli-convert`/`cli-stdin-stdout`/`diagnose`/`report-emit` | 23 | **No** |
| Layout consequence with no markup of its own — `F-LAY-spill`, `F-NUM-hash-fill` | 2 | **No** — nothing in the bytes selects one |
| Input the corpus may not hold — `F-PARSE-encrypted-detect`, `F-PARSE-xlsb-refusal` | 2 | **No** — §Scope puts `.xlsb` out, and an encrypted container is a `spec/fixtures/SEC/` case |

39 of the 41 are the first three classes: behaviour that no workbook can select. The remaining two
are out of reach for a narrower reason that the module's own §Scope table already states.

**The classification is not this batch's invention, and it was reached twice independently.**
RE-663 predicted the same 39, feature for feature, from 328 real-world files before any of RE-668's
32 were authored (`poi-batch-1.md` §6.1). RE-668 then closed 22 of the 63 gaps RE-663 left and none
of these 41 — which is the behaviour a real floor has and a stalled corpus does not.

### 2.3 Every one of the 41 sits at **zero** files, not one or two

`gap-batch-2-coverage.txt` reports all 41 as `tagged in 0 corpus files (<3)`. Not one of them is a
near miss that a few more workbooks would carry over the line. That is the sharpest single fact in
this document: the rule is not being missed by a margin, it is being missed categorically, and the
41 are exactly the ids that the intake tagger has no rule that could ever fire for.

That last part is stated, not inferred. `poi-batch-1.md` §4 writes the tagging rule as one sentence
— **"a tag is written when the workbook contains the construct the feature names"** — and then names
the three classes that are therefore never tagged. Those three classes are §2.2's first three rows.

### 2.4 One correction: **29** of the 41 have a fixture, not 39

`OPEN-18`'s discovery column, as filed, prices its second shape on the claim that "39 of the 41
already have one". **That number is wrong, and the shape it is recommending rests on it.** Measured
on this tree by `gen-features validate --gate G1`, whose REG002 rows are §1.1's ≥ 1-fixture-per-id
requirement mechanised:

**12 of the 41 have no fixture at all:**

`F-LAY-spill`, `F-LIC-watermark`, `F-PARSE-cli-stdin-stdout`, `F-PDF-17`, `F-PDF-a2b`,
`F-PDF-alpha`, `F-PDF-embed-subset`, `F-PDF-metadata`, `F-PDF-outputintent`, `F-PDF-size-budget`,
`F-PDF-tounicode`, `F-PNG-naming`.

Two instruments agree: the REG002 output above, and a direct read of the `fixtures:` field in
`spec/features.yaml`, which is the binding REG002 checks and the one
`docs/FEATURE-REGISTRY-TOOLING.md` §9 tells an author to extend. There is no `spec/fixtures/PDF/`
directory in the tree at all; the two `F-PDF-*` ids that do carry fixtures borrow them from other
areas (`F-PDF-deterministic` → `NUM/cache-determinism`; `F-PDF-ir-emit` → `IR/roundtrip-minimal`,
`IR/zorder-standard`, `PARSE/cli-deterministic`).

Note the shape of the 12: **9 of them are from the 14-strong output-side class** — the class that is
least able to be corpus-covered is also the class least held by a fixture. The tier that Option A2
wants to hand the work to is thinnest exactly where A2 leans on it hardest.

**This is latent, not red.** `spec/gate.current` reads `none`, so REG002 is off and
`gen-features check` exits 0 on this tree. Nothing is failing today. That is the point: under any of
the three shapes, those 12 M1 ids are held by no oracle at either tier, and only a gate that is
switched on would say so.

### 2.5 What the M4 and M5 rows inherit

M4 extends the M1 rule to "all M1S + M4 feature IDs"; M5 extends it to the M5 ids. Neither
extension removes an id, so all 41 are still in the M4 population and still in the M5 one — an id
that no workbook can select at M1 is not selectable at a later milestone either. Whatever amends the
M1 row must therefore say what the other two rows inherit, or they re-acquire the identical defect
by wording alone at the next milestone gate. The verb does not yet reach this: `CoverageMatrix`
holds `Milestone = "M1"` as a constant, deliberately, and §1.7's M4/M5 rows are that milestone's
change.

## 3. Ask A — what the M1 row becomes

### 3.1 Option A1 — restrict the row to the feature IDs a workbook can select

The row's population becomes the selectable ids; the other 41 are outside it.

- **For.** It is the smallest edit to the sentence, and it makes the gate reachable.
- **Against.** It needs a *stated* basis for "can select", and §2.3 shows the closest thing to one
  today is a batch record's sentence rather than a spec rule. More seriously, A1 deletes an
  obligation without naming a destination: the 41 would be required by nothing anywhere. §2.4 shows
  12 of them are in fact covered by nothing already, so A1 would ratify that silently.
- **Cost.** `CoverageMatrix` must learn the classification, and the classification must live
  somewhere reviewable.

### 3.2 Option A2 — split the tiers: corpus for what a workbook selects, fixtures for the rest

The M1 row keeps its ≥ 3-files requirement for the selectable ids and states explicitly that the
remainder are discharged by §1.1's fixture requirement.

- **For.** §1.1 already draws exactly this line, in the module's own words: *"Fixtures are the
  unit-level oracle (golden IR JSON comparison). The corpus is the system-level oracle (Excel visual
  diff)."* A CLI flag, a licence check or a PDF/A output intent has no system-oracle reading — there
  is no Excel render of `--emit-ir` to diff against. On this reading the 41 are not an exemption
  being carved out; they are ids that were in the wrong tier's requirement from the start, and A2 is
  the division of labour §1.1 already describes being made to bind.
- **Against.** It needs A1's stated basis too — something must decide which id goes to which tier —
  so A2 is A1 plus a destination, not an alternative to it. And §2.4's correction lands here: for 12
  ids the destination is currently empty.
- **Cost.** A1's cost, plus authoring or explicitly deferring 12 fixtures.

### 3.3 Option A3 — keep the rule, record that the gate is advisory at M1

- **For.** No code change, no classification to state, no fixture backlog.
- **Against.** It contradicts the rest of the same sentence, which has the check "blocking each
  milestone gate review until clean" — a gate that can never be clean cannot block anything, so
  "advisory" is the sentence conceding that the requirement is not one. It also leaves §4 permanently
  unresolvable: a permanently-red advisory job is one nobody reads, and scheduling it teaches every
  reader to ignore a red corpus check.

### 3.4 Recommendation — **A2, with two riders**

A2 for the reason in §3.2: it is the only shape that moves the obligation instead of deleting it,
and it is the shape §1.1 already wrote down. A1 is contained in it; A3 abandons the requirement while
appearing to keep it.

**Rider 1 — the basis for "selectable" is stated in `spec/features.yaml`, not in the harness.**
A per-entry field (`corpusSelectable: false`, defaulting to true) puts the classification in the
registry where every other per-feature fact lives, where REG001 already polices it, and where adding
one is a reviewable diff. A list inside `Rendlio.Harness.Cli` would be an exclusion list that grows
in the dark — which is precisely the outcome `OPEN-18`'s own fallback text refuses, and it would be
indistinguishable from a corpus that had simply stopped growing.

**Rider 2 — `harness coverage` still reports the reassigned ids, and never omits them.** The verb's
output should name all 142: the selectable ones against the ≥ 3 rule, the rest shown as discharged
at the fixture tier, with an id that is reassigned *and* has no fixture reported as a gap. Without
this, A2 turns 41 rows into silence and the verb prints a green line saying the corpus is covered —
the one outcome the module says is worse than a failing gate. With it, §2.4's 12 stay visible until
they are closed.

Riders 1 and 2 are what make A2 different from A1 in practice. A ruling for A2 without them is a
ruling for A1.

### 3.5 Exact proposed text, if A2 is ruled

Replace §1.7's M1 row coverage cell with:

> Every feature ID with milestone M1 in `spec/features.yaml` that a workbook can select — that is,
> every entry not marked `corpusSelectable: false` — appears in the `features` tags of ≥ 3 corpus
> files. The public tier alone must satisfy this, so the scoreboard is reproducible from public
> data. The remaining M1 IDs are discharged at the unit-fixture tier by §1.1's ≥ 1-fixture
> requirement, which is the same division of labour §1.1 states: fixtures are the unit-level oracle,
> the corpus is the system-level oracle, and an engine option, a CLI surface or a
> property of the output has no system-oracle reading. `corpusSelectable: false` is set only where
> no workbook contains a construct the feature names; it is a claim about the input format, never
> about the state of the corpus, and it is reviewed as a registry diff.

And append to the paragraph beneath the table:

> `harness coverage` reports all M1 IDs in both populations — the selectable ones against the ≥ 3
> rule, the reassigned ones against §1.1 — and emits HRN007 for a selectable ID under three files
> and for a reassigned ID with no fixture. It never omits a row: a coverage report that fell silent
> about an ID would read as coverage.

Then delete §1.7's `OPEN-18` note and the two paragraphs added with it, mark the row resolved in the
Open-decisions table citing this RFC and the ruling date, and set `corpusSelectable: false` on the 41
IDs listed in §2.2.

### 3.6 What M4 and M5 inherit, if A2 is ruled

Both rows extend "the M1 rule". Under A2 that phrase now carries the split, so the extension is
automatic and correct: an M4 or M5 ID marked `corpusSelectable: false` goes to the fixture tier the
same way. **No further text is needed in those two rows** — but the ruling should say so explicitly,
because §2.5's defect returns the moment someone reads "the M1 rule" as the pre-ruling sentence. One
clause in the ruling closes it: *the M4 and M5 rows extend the amended rule, including its split.*

## 4. Ask B — the weekly CI job does not exist

§1.7 said, before the correction filed alongside this document, that `harness coverage` "runs weekly
in CI". **No workflow in the tree invokes the verb.** `corpus-nightly.yml` runs `validate` and
`run --nightly`; `build.yml` runs the fixture and gen-features gates; a search of
`.github/workflows/` for the verb returns nothing. So the one check §1.7 names as the enforcement of
its own rule has never run in CI — which is also why §3's finding surfaced from a corpus batch
rather than from a red build.

The wiring was not an oversight and should not be done first. Three things stand in the way:

1. **The gate cannot pass** (§3). A schedule that goes red on its first run and every run after
   trains everyone to ignore it.
2. **The verb needs a corpus tree**, which is git-ignored (§1.1) and arrives only through the blob
   fetch `corpus-nightly` performs.
3. **That fetch does not work yet.** `corpus-nightly` is disabled by default behind the
   `NIGHTLY_ENABLED` repository variable, requires the self-hosted `corpus` runner that the ops
   `MANAGER-TODO` M1 row still tracks, and reads a `CORPUS_STORAGE_ACCOUNT` its own header comment
   records as "not yet known".

**Recommendation.** When the ruling lands, add the check as a step in `corpus-nightly.yml` after
`validate`, rather than building a second scheduled workflow. A separate weekly job would have to
duplicate the whole OIDC login and two-container fetch to obtain the same corpus, and would inherit
the same three preconditions. Running on the nightly workflow satisfies a weekly cadence a fortiori,
so **§1.7's cadence word should become the nightly corpus workflow rather than "weekly"** — which is
also the only phrasing that will still be true once the step exists.

`.github/workflows/` is a maintainer-write path, so the front does not edit it here. `NightlyWorkflowTests`
replays that workflow's command lines through `CommandLine.Parse`, so the step arrives with its
assertion already waiting for it.

## 5. What the steward is asked to return

1. **A1, A2 or A3** for `OPEN-18`. If A2: confirm or reject rider 1 (`corpusSelectable` in the
   registry) and rider 2 (the verb reports both populations) — a ruling for A2 without them is a
   ruling for A1 (§3.4).
2. **The M4/M5 clause** (§3.6) — one sentence confirming the two rows extend the amended rule
   including its split.
3. **The 12 IDs of §2.4** — authored as fixtures in the change that applies the ruling, or deferred
   to a named milestone. They are covered by nothing at either tier today, under every shape, so
   this answer is owed whichever way ask A is ruled.
4. **Ask B** (§4) — confirm the check rides `corpus-nightly.yml` and that §1.7's cadence word moves
   accordingly.

Asks 3 and 4 do not depend on ask 1 and can be answered separately.

## 6. Filing note

The edits landing with this document are the ones that state measured fact and nothing else: §1.7
now says that no workflow runs the verb and why (§4), that the M4 and M5 rows inherit the problem
(§2.5), and that 12 of the 41 have no fixture (§2.4, with the list); `OPEN-18`'s discovery column
carries this RFC's path, the corrected 29-not-39, and the arbitration owner. No requirement moved,
no row was resolved, and `harness coverage` is untouched — it reports every gap as HRN007 and exits
1, as `OPEN-18`'s documented fallback requires until this is ruled.
