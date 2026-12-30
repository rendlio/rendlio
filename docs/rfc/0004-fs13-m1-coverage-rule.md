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
the unpublished corpus-intake record gap-batch-2 §5:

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

The eight `F-LIC-*` IDs were later withdrawn from the registry. The table above is the run
as measured; Appendix A lists the 33 IDs that remain.

**The four wildcards above are abbreviations for the counts beside them, not selectors, and they must
not be applied as ones.** At the run the registry held 14 `F-PDF-*`, 5 `F-PNG-*`, 11 `F-LIC-*` (since withdrawn) and 11 `F-SEC-*`,
so expanding them literally selects 41 ids of which 12 are not gaps at all — `F-PDF-annotations`,
`F-PDF-api-render`, `F-PDF-encryption`, `F-PDF-images`, `F-PNG-api-render`,
three `F-LIC-*` ids since withdrawn,
`F-SEC-api-limits-options`, `F-SEC-encrypted`, `F-SEC-hyperlink-scheme`, `F-SEC-image-guard`. The
only ids this table names outright are the 12 it writes in full. **Appendix A enumerates all 41**, and
it, not this table, is what an application of this RFC selects on.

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

### 2.4 One correction, since overtaken: **33** of the 41 have a fixture, and the other eight were withdrawn

`OPEN-18`'s discovery column, as filed, prices its second shape on the claim that "39 of the 41
already have one". **That number was wrong when this section was written — it was 37 — and the shape
it recommends rested on it.** Fixtures landing since have carried it past 39, so the claim is true
again by a different route than the one that made it wrong, and truer than when it was filed, and what survives is the method rather
than the correction: the figure is a function of the registry on the day and this section's own
instruction is to re-measure rather than to quote. Measured on this tree by
`gen-features validate --gate G1`, whose REG002 rows are §1.1's ≥ 1-fixture-per-id requirement
mechanised:

**0 of the 41 have no fixture at all.** The whole run emits many more REG002 rows than this one — they
span every milestone G1 requires a fixture from (M1, M1S and OUT) and several of the registry's
areas, not all of them. **No total is written here, deliberately:** that figure counts the whole
registry, so any front that lands any fixture for any id moves it, and it has already gone stale
more than once while this document was in review. Re-measure it with the command above rather than
quoting one. These are the 0 rows that fall inside the 41 — the list is empty, and RE-810 is
what emptied it, by landing two fixtures on a feature id since withdrawn, fixtures and all:

```
(no rows: every ID Appendix A lists now carries a fixture)
```

Two instruments agree: those rows, and a direct read of the `fixtures:` field in
`spec/features.yaml` — the binding REG002 actually checks (`docs/FEATURE-REGISTRY-TOOLING.md` §6.3:
an entry satisfies REG002 when its `fixtures` list is non-empty, and only the yaml list counts) and
the one that document's §9 tells an author to extend. Nine of the 14 `F-PDF-*` entries carry a
fixture, and two of the nine borrow one from another area — `F-PDF-ir-emit` borrows all three of its
(`IR/roundtrip-minimal`, `IR/zorder-standard`, `PARSE/cli-deterministic`), while
`F-PDF-deterministic` carries `NUM/cache-determinism` alongside a fixture of its own,
`PDF/deterministic-double-run`, which RE-689 added with FS-07 §8's determinism gate.
`spec/fixtures/PDF/` holds eight directories: `a2b-verapdf`, `alpha-extgstate`, `clip-nesting`,
`dash-strokes`, `deterministic-double-run`, `metadata-xml-escape`, `min-text` and `size-budget`.
**The REG002 count is unmoved by `deterministic-double-run`** — the entry that lists it already
satisfied REG002 through the borrowed row, which is the same point §2's "only the yaml list counts"
makes from the other side.

**This count is a function of the registry on the day, and it has now moved eleven times — four of
them while the document was in review.** It read 12 when this section was first written, 11 at
`83c880a2d`, 10 once RE-686 landed, 9 once RE-677 landed, 8 once RE-674 landed, 7 once RE-687
landed, 6 once RE-685 landed, 4 once RE-688 landed, 3 once RE-943 landed, 2 once RE-690 landed, 1 once RE-644 landed, and 0 now. RE-676 is the whole of the first difference: `ba0557f37` added
`spec/fixtures/PDF/clip-nesting` and listed it on `F-PDF-17`, which left the list. RE-686 is the
whole of the second: `spec/fixtures/PDF/a2b-verapdf`, listed on `F-PDF-outputintent`. RE-677 is the
whole of the third: `spec/fixtures/PARSE/cli-stdin-stdout`, listed on `F-PARSE-cli-stdin-stdout`.
RE-674 is the whole of the fourth: `spec/fixtures/PNG/pattern-naming`, listed on `F-PNG-naming`.
RE-687 is the whole of the fifth: `spec/fixtures/PDF/size-budget`, listed on `F-PDF-size-budget`.
RE-685 is the whole of the sixth: it added `spec/fixtures/PDF/alpha-extgstate` and listed it on
`F-PDF-alpha`, which left the list in turn, and it landed after this document rather than during
its review. RE-688 is the whole of the seventh: it added `spec/fixtures/PDF/min-text` and listed it
on `F-PDF-embed-subset` and on `F-PDF-tounicode` both — one directory that moved the count by two —
and it landed after this document too. RE-943 is the whole of the eighth: it added
`spec/fixtures/PDF/metadata-xml-escape` — FS-07 §7 rows 1–2 over a title carrying the three
characters XML text content has to escape — and listed it on `F-PDF-metadata`. RE-690 is the whole
of the ninth: it listed the already-existing `spec/fixtures/PDF/a2b-verapdf` on `F-PDF-a2b`, and on
`F-PDF-metadata` beside RE-943's, when veraPDF started running over it — the only move of the ten
that created no directory at all, which is the clearest illustration of §2's
`only the yaml list counts`. RE-644 is the whole of the tenth: it added `spec/fixtures/LAY/spill` —
FS-03 §8.8's direction table and admission walk — and listed it on `F-LAY-spill`, which is the first
move to leave the layout-consequence class rather than the output-side one. Nothing else among the 41
changed on any of the eleven and the M1
population is still 142, so §2.1's coverage figures are unaffected by any of them. The consequence for §5's ask 3 is that
the steward should be given a re-measurement taken on the day of the ruling — the command above — rather
than the number printed here.

The moves were not caught the same way. The first was caught by proof-reading; the later ones by
`Rfc0004M1CoverageRuleTests` reddening once a fixture landed for one of the 41 — but only in the
three surfaces that suite read: Appendix A's table, FS-13 §1.7's list and `OPEN-18`'s sentence. When
the fourth move corrected those three, every prose copy of the count in this section, §3.2, §3.4, §5
and §6 kept the third move's number, and proof-reading caught that too. Those prose copies are read
by the suite from this change on, so a later move reds it rather than splitting the document against
itself.

Note the shape of the 0: **0 of them are from the 14-strong output-side class** — and none from any
other class either, which is what makes the split uninformative now in a way it was not when this
section was written. The output-side class, the one least able to be corpus-covered, held nine of
the twelve gaps this section opened with and is empty like the rest; the eighth and ninth moves
together are what emptied it. The tier that Option A2 wants to hand the work to is therefore no
longer thinnest where A2 leans on it hardest, and there is nothing left to hand it: the last gap
anywhere was a feature id closed by the eleventh move and since withdrawn.

**These rows are reported today, and they block nothing.** `spec/gate.current` reads `none`, and
`--gate none` skips REG002 entirely (`docs/FEATURE-REGISTRY-TOOLING.md` §6.3), so the *blocking*
`gen-features validate` step at `.github/workflows/build.yml:137` is silent about them. The verb that
`gate.current` silences is `validate`; it is not `check`, which only compares the committed
`Features.g.cs` against the yaml (GEN100/GEN101, `Program.cs:81-95`) and whose exit code has no
relation to the gate file at all. What does run is `build.yml:143-145` — `validate --gate G1` under
`continue-on-error: true`, added expressly so that "REG002's output IS the M1 fixture-writing
backlog" (the step's own comment, `build.yml:139-140`) — so the 0 rows above are printed in every CI
log today, non-blocking rather than unseen.
Under any of the three shapes those 0 M1 ids are held by no oracle at either tier; flipping
`gate.current` to `G1` is what turns a printed backlog into a red build.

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
  0 of them are in fact covered by nothing already, so A1 would ratify that silently.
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
  so A2 is A1 plus a destination, not an alternative to it. And §2.4's correction lands here: for 0
  ids the destination is currently empty.
- **Cost.** A1's cost, plus a new modelled field in the feature registry — `corpusSelectable` is
  rejected by `tools/gen-features` today, and accepting it, reading it, policing its value and
  carrying it as far as `CoverageMatrix` is a nine-site edit across both tools, priced in §3.4's
  rider 1 — plus authoring or explicitly deferring 0 fixtures.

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
registry where every other per-feature fact lives, and where adding one is a reviewable diff. A list
inside `Rendlio.Harness.Cli` would be an exclusion list that grows in the dark — which is precisely
the outcome `OPEN-18`'s own fallback text refuses, and it would be indistinguishable from a corpus
that had simply stopped growing.

**Rider 1 is not free, and its enabling edit has to land before the 41 registry edits, not with
them.** `corpusSelectable` is a **new** key, and the registry schema is a closed set: `AllowedFields`
in `tools/gen-features/RegistryLoader.cs` is exactly `id, area, title, milestone, fs, fixtures,
scope`, and any other key on an entry emits **GEN005** (`RegistryLoader.cs:131-138`). One finding
nulls the whole `Registry` (`RegistryLoader.cs:73`), which `Program.cs:61-66` turns into a non-zero
exit *before* the verb switch — so a single unknown key fails `generate`, `check` and `validate`
alike, and writing the field on 41 entries ahead of the schema would red both blocking gen-features
steps at `.github/workflows/build.yml:136-137`.

**And it takes the harness down with it, including the verb this RFC exists to fix.**
`tests/Rendlio.Harness.Cli` project-references `gen-features` and reads the registry through the same
loader — `FeatureRegistry.Load` calls `RegistryLoader.Load` and returns `Ids: null` on any finding
(`FeatureRegistry.cs:52-59`), which `Program.cs:209-230` turns into `ExitInfrastructure` for the
three verbs that route through it: **`harness validate`** (`:246`), **`harness intake`** (`:354`) and
**`harness coverage`** (`:417`). A premature `corpusSelectable` therefore reds the
`Validate corpus sidecars` step of `corpus-nightly.yml` (`:149-153`) as well — the workflow §4
proposes to host the coverage step on — and makes `harness coverage` itself unrunnable. Six verbs
across two tools and two workflows, not three verbs and one.

**Tolerated is not read, and the obvious four places buy only tolerance.** Those four are
`AllowedFields`; `Message.Gen005`, which spells the allowed set into the message text; that message's
expectation in `tools/gen-features.Tests/StructuralTests.cs`; and
`docs/FEATURE-REGISTRY-TOOLING.md` — §2's entry-field table, its invariant **I2** ("no unknown keys
(GEN005)") and §7's GEN005 row. Between them they only stop GEN005 firing. Nothing then *parses* the
key: `RegistryEntry`
(`tools/gen-features/RegistryEntry.cs:4-12`) has no member for it, and `ReadEntry` builds
`new RegistryEntry(id!, area!, title!, milestone!, fs!, fixtures, scope, line)`
(`RegistryLoader.cs:197`), so an accepted-but-unmodelled key is read and dropped on the floor. The
predicate §3.5 writes into §1.7 — "every entry not marked `corpusSelectable: false`" — would then be
evaluated by nothing.

**The precedent to price against is `scope`,** the one existing optional per-entry field with a
default. It costs, beyond the four above: a `RegistryEntry` member; a read-with-default in `ReadEntry`
(`RegistryLoader.cs:188`); and **a GEN code for the value** — `scope` has GEN014
(`Message.cs:62-63`), which rejects anything outside its vocabulary. Without that last one nothing
would police the value at all: **GEN005 polices the key's *name*, and GEN004 is "missing required
field"** (`Message.cs:28-29`), which an optional-with-a-default field never trips — so
`corpusSelectable: flase` would load clean and silently mean `true`. Reaching `CoverageMatrix` costs
two more: `FeatureRegistry.Result.Milestones` is `IReadOnlyList<(string Id, string Milestone)>`
(`FeatureRegistry.cs:42`, built at `:61-64`) and `CoverageMatrix.Compute` takes that same tuple list
(`CoverageMatrix.cs:101`), so both signatures widen. That is nine sites, not four, and §3.5's step
list carries them.

REG001 is **not** among them and was cited in error in an earlier draft: it is the reference scan
(§6.4), which checks that every `F-…` id *mentioned* in src/tests/docs/spec exists in the registry,
and says nothing about any field's presence or value.

**Rider 2 — `harness coverage` still reports the reassigned ids, and never omits them.** The verb's
output should name all 142: the selectable ones against the ≥ 3 rule, the rest shown as discharged
at the fixture tier, with an id that is reassigned *and* has no fixture reported as a gap. Without
this, A2 turns 41 rows into silence and the verb prints a green line saying the corpus is covered —
the one outcome the module says is worse than a failing gate. With it, §2.4's 0 stay visible until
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

Then apply the rest **in this order** — taking step 2 before step 1 is a red build, for the reason in
§3.4:

1. **Make `corpusSelectable` a modelled registry field, on `scope`'s pattern.** Tolerating the key is
   not enough: an accepted-but-unmodelled key is dropped at `RegistryLoader.cs:197` and step 4's
   predicate would be evaluated by nothing (§3.4). The nine sites are —
   - *Accept it:* `AllowedFields` in `tools/gen-features/RegistryLoader.cs`; the allowed-key list
     inside `Message.Gen005`; that message's expectation in
     `tools/gen-features.Tests/StructuralTests.cs`; §2's entry-field table, invariant I2 and §7's
     GEN005 row in `docs/FEATURE-REGISTRY-TOOLING.md`.
   - *Read it:* a `corpusSelectable` member on `RegistryEntry`; a read-with-default in `ReadEntry`
     beside `scope`'s at `RegistryLoader.cs:188`.
   - *Police its value:* a new GEN code rejecting anything but `true`/`false`, as GEN014 does for
     `scope`. Without it `corpusSelectable: flase` loads clean and silently means `true` — GEN005
     polices the key's name, and GEN004 ("missing required field") never fires on an optional field
     with a default.
   - *Carry it downstream:* `FeatureRegistry.Result.Milestones` and `CoverageMatrix.Compute` both
     widen from `(string Id, string Milestone)`.

   Until this lands, GEN005 rejects the key and nulls the registry for **every** verb of both tools —
   `gen-features generate`/`check`/`validate` and `harness validate`/`intake`/`coverage`.
2. **Set `corpusSelectable: false` on the 41 IDs enumerated in Appendix A** — on those, and on no
   others. Not on §2.2's four wildcards: expanded literally they take in 12 IDs that are not gaps.
3. **Teach `CoverageMatrix` the split** (rider 2): report both populations, and emit HRN007 for a
   selectable ID under three files and for a reassigned ID with no fixture. The two signature
   widenings this needs are priced in step 1, not here.
4. **Amend §1.7** — the replacement cell and appended paragraph above; delete its `OPEN-18` paragraph
   and the two that follow it (the M4/M5 inheritance and the fixture shortfall), leaving the "No
   workflow runs it" paragraph, which belongs to ask B; and mark `OPEN-18` resolved in the
   Open-decisions table, citing this RFC and the ruling date.

### 3.6 What M4 and M5 inherit, if A2 is ruled

Both rows extend "the M1 rule". Under A2 that phrase now carries the split, so the extension is
automatic and correct: an M4 or M5 ID marked `corpusSelectable: false` goes to the fixture tier the
same way. **No further text is needed in those two rows** — but the ruling should say so explicitly,
because §2.5's defect returns the moment someone reads "the M1 rule" as the pre-ruling sentence. One
clause in the ruling closes it: *the M4 and M5 rows extend the amended rule, including its split.*

## 4. Ask B — the weekly CI job does not exist

§1.7 said, before the correction filed alongside this document, that `harness coverage` "runs weekly
in CI". **At filing, no workflow in the tree invoked the verb** — `corpus-nightly.yml` ran `validate`
and `run --nightly`, `build.yml` ran the fixture and gen-features gates, and a search of
`.github/workflows/` for the verb returned nothing. So the one check §1.7 names as the enforcement of
its own rule had never run in CI — which is also why §3's finding surfaced from a corpus batch rather
than from a red build. **The step landed with RE-650; the update at the end of this section records
what that did and did not change, and Ask B below is what it answered.**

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

**Update 2026-11-22 (RE-650): the step exists, and only the first of the three preconditions is
gone.** `corpus-nightly.yml` now runs `harness coverage --corpus corpus --report
artifacts/coverage.json` after `validate` and before the scoring step, exactly where the
recommendation above puts it, and the sentence "no workflow in the tree invokes the verb" is no
longer true of this repository. Preconditions 2 and 3 are satisfied *by placement* rather than by
having been fixed: the step sits after the fetch that produces the corpus tree, inside a job that is
still disabled behind `NIGHTLY_ENABLED`, still wants the self-hosted `corpus` runner and still reads
a `CORPUS_STORAGE_ACCOUNT` that does not exist — so nothing described here has executed.

**Precondition 1 has NOT moved, and it decides one line of YAML.** The gate still cannot pass while
§3's ruling is outstanding, so the step carries `continue-on-error: true` and prints its gaps into
the job summary — the arrangement `build.yml` already gives the REG002 fixture backlog, and for this
paragraph's own reason: a schedule that goes red on its first run and every run after trains everyone
to ignore it. **Flipping it to blocking is the ruling's change and nothing else's.** The verb's exit
code is already the blocking one; what that change moves is the flag.

**Update 2026-12-30 (RE-1910): preconditions 2 and 3 are gone, and so is the step.** The nightly runs
on GitHub's machines now and fetches the corpus without a runner or an account of ours. Precondition 1
has not moved, and a step that says the same every night and can turn nothing red tests nothing, so it
is out of `corpus-nightly.yml` until §3 is ruled. With the ruling it is one step after `validate`, and a
blocking one.

## 5. What the steward is asked to return

1. **A1, A2 or A3** for `OPEN-18`. If A2: confirm or reject rider 1 (`corpusSelectable` as a modelled
   registry field — a nine-site change across `gen-features` and the harness, including a new GEN
   code for its value, priced in §3.4) and rider 2 (the verb reports both populations) — a ruling for
   A2 without them is a ruling for A1 (§3.4).
2. **The M4/M5 clause** (§3.6) — one sentence confirming the two rows extend the amended rule
   including its split.
3. **The 0 IDs of §2.4** — authored as a fixture in the change that applies the ruling, or deferred
   to a named milestone. They are covered by nothing at either tier today, under every shape, so
   this answer is owed whichever way ask A is ruled. Re-measure the list before ruling on it: it is
   a function of the registry on the day and it has already moved eleven times (§2.4).
4. **Ask B** (§4) — confirm the check rides `corpus-nightly.yml` and that §1.7's cadence word moves
   accordingly.

Asks 3 and 4 do not depend on ask 1 and can be answered separately.

## 6. Filing note

The edits landing with this document are the ones that state measured fact and nothing else: §1.7
now says that no workflow runs the verb and why (§4), that the M4 and M5 rows inherit the problem
(§2.5), and that 0 of the 41 have no fixture (§2.4, with the list); `OPEN-18`'s discovery column
carries this RFC's path, §2.4's corrected count of 33, and the arbitration owner. No requirement
moved,
no row was resolved, and `harness coverage` is untouched — it reports every gap as HRN007 and exits
1, as `OPEN-18`'s documented fallback requires until this is ruled.

## Appendix A — the M1 IDs that reach no corpus file

Verbatim from the 41 `HRN007` rows of the unpublished corpus-intake record gap-batch-2-coverage.txt, grouped
by §2.2's classes, less the eight `F-LIC-*` IDs since withdrawn. Every one is reported `tagged in 0 corpus files (<3)`. This is the list §3.5 step 2
applies to, and the class column is the basis a `corpusSelectable: false` diff would be reviewed
against; a **·** in the fixture column marks an ID §2.4 also finds with no fixture at all.

**The Class column names an area, never a selector, and no row here may be expanded to one.** Every
one of these areas holds more registry entries than it has gaps — 14 PDF, 5 PNG, 11 SEC, 15
TXT and 31 PARSE entries, against 10 / 4 / 7 / 4 / 6 gaps (PARSE's six span two rows: the four
CLI IDs and the two in the last). Only the IDs written out below are gaps. This is §2.2's warning
restated for the two areas that caveat does not reach, and where the ratio is worst.

| Class | Feature IDs | No fixture |
| --- | --- | --- |
| Output-side, PDF area (10) | `F-PDF-17`, `F-PDF-a2b`, `F-PDF-alpha`, `F-PDF-deterministic`, `F-PDF-embed-subset`, `F-PDF-ir-emit`, `F-PDF-metadata`, `F-PDF-outputintent`, `F-PDF-size-budget`, `F-PDF-tounicode` | 0 |
| Output-side, PNG area (4) | `F-PNG-cli-pages`, `F-PNG-dpi`, `F-PNG-naming`, `F-PNG-raster` | 0 |
| Runtime guards, SEC area (7) | `F-SEC-cancellation`, `F-SEC-limits`, `F-SEC-memory-cap`, `F-SEC-sandbox`, `F-SEC-timeout`, `F-SEC-xml-guard`, `F-SEC-zip-guard` | 0 |
| Font pipeline, TXT area (4) | `F-TXT-bundled`, `F-TXT-fonts-dir`, `F-TXT-subset`, `F-TXT-system-fonts` | 0 |
| CLI surface, PARSE area (4) | `F-PARSE-cli-convert`, `F-PARSE-cli-stdin-stdout`, `F-PARSE-diagnose`, `F-PARSE-report-emit` | 0 |
| Layout consequence, no markup (2) | `F-LAY-spill`, `F-NUM-hash-fill` | 0 |
| Input the corpus may not hold (2) | `F-PARSE-encrypted-detect`, `F-PARSE-xlsb-refusal` | 0 |

33 IDs, 0 of them with no fixture. The first six rows are §2.2's first three classes (31); the last
row is its fourth. PDF and PNG are one class in §2.2 and two rows here, split only by area; SEC,
TXT and PARSE are one class there (23 at the run, 15 without the withdrawn LIC IDs) and three rows
here for the same reason.
