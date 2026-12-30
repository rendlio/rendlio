# RFC-0003 — A conditional-formatting rule a cap drops: `skipped` / exit 1 (FS-04 §8's report side, as built) vs `unsupported` / exit 2 (FS-04 §8's own exit clause, FS-01 §7's status policy)

**Status:** proposed. No ruling yet, and **nothing in this document has been applied** — not in the
engine, not in `spec/`, not in a test.

**Filed by:** the engine, RE-797, off the caps RE-651 landed, 2026-11-06.

**Decision owner:** the **FS-09 owner**. FS-00 §14 makes the compat-report envelope core a
family-shared contract and states: "Changing one requires a written RFC with cross-product impact
review", closing with "A row naming a collective owner does not waive the RFC requirement above."
`result.status` and `result.exitCode` are envelope-core fields (FS-09 §2.1), and every resolution
below moves one of them for a class of runs. A **second** family-shared row is in play and should
countersign: the **hardening-layer limits registry** (FS-12 §5), because FS-04 §8's three caps are
rows of that registry, so what a breach of a registry row costs the verdict is that contract's
question as much as this module's. §2.5 also touches **FS-01**, whose §7 states the status policy
the recommendation rests on.

**One ask:** rule Option A, Option B or Option C on **FS-04 Open 29(c)**.

## 0. Scope — what this document does and does not do

It states a conflict, quotes the texts on both sides, prices all three resolutions against what is
already built, recommends one, and writes out the exact replacement text so that the day a ruling
lands the edit is mechanical. The form is RFC-0001's, and for the same reason: a lane that "fixed"
this in code on either side would have made a normative ruling by commit, which is the thing FS-00
§14 exists to prevent.

It changes no contract and no behaviour: no engine logic, no test assertion, no fixture bytes, no
`spec/` entry, no normative FS sentence. The edits it makes outside itself are bookkeeping — this
RFC's key beside the row it answers (FS-04 Open 29), in `spec/fixtures/CF/cap-rules/README.md`'s
exit-code section, and in the two doc comments that already cite that row (`CfCaps.Trip`'s
`<remarks>` and `CapFixtureTests`' class `<remarks>`). Not one assertion moves. The three cap
fixtures keep claiming exit 1, which is what the engine does, until the ruling arrives.

## 1. Where this file lives

`docs/rfc/NNNN-slug.md`, four digits, sequential, no gate — RFC-0001 §1 settled the venue and its
reasoning is unchanged: `docs/FS/` is normative text and off-limits to a document that is asking
rather than deciding, and the decision-record tree holds accepted decisions, past tense, policed by
a numbering suite. One constraint carries over: that suite scans every `.md` outside the private
trees for bare-number and path-shaped citations of the decision records and fails on one that
resolves to no committed document, so this file cites that tree by directory only.

---

## 2. The conflict

> **Note of 2026-11-27 (RE-1148) — FS-09 §4 has moved under this document, and the conflict has
> not.** §4 gained a **severity floor**: its second disjunct now reads "any `warn`/`error` warning
> OR any approximated → `warnings` / 1", and an `info` entry no longer reaches the verdict. The
> two quotations below are §4 **as it read when this RFC was written**, and the paragraph they
> quote ("Severity is not an input to this ladder") has been replaced. **Nothing in §2's arithmetic
> or in §§3–4's options changes**: W2512 is `error`, which is exactly the severity the floor
> admits, so a capped run still resolves at `warnings` / 1 and exit 2 still requires an
> `unsupported` occurrence. The sentence in §2's arithmetic that reads "severity is not an input to
> it" should now be read as "the floor admits `error`". The one clause of §4 this RFC leans on that
> is *unchanged* is the load-bearing one — **no module exempts its own code from the ladder** —
> which FS-11 OPEN-8 re-tested in the same change and which still holds.


### 2.1 The texts, quoted

**FS-04 §8 (normative), first bullet, last sentence** — "Exceeding any cap: remaining rules are
skipped, W2512 (error), affected features reported status=skipped, exit code ≥ 2."

**FS-09 §4 (normative)** — the ladder, in full:

```
if internal bug                          → error / 5
elif resource limit hit                  → resource-limit / 4   (outputs deleted)
elif input invalid (not xlsx, encrypted) → invalid-input / 3
elif any feature status == unsupported   → unsupported-content / 2
elif any warning OR any approximated     → warnings / 1
else                                     → success / 0
```

and the paragraph under it: "**Severity is not an input to this ladder.** 'Any warning' means any
entry in the `warnings` array, whatever its `severity` — an `info` warning alone is `warnings` / 1
… **No module exempts its own code from this** — FS-11 **OPEN-8** is the one that tried, and was
resolved here."

**FS-09 §3 (normative)** — the two status rows that matter, verbatim:

| Status | Meaning | Example |
|---|---|---|
| `unsupported` | Present in the file, not rendered; space it would occupy follows the FS rule for that feature (usually rendered empty) | stacked chart at M1 |
| `skipped` | Present but intentionally outside conversion semantics (not a fidelity gap) | VBA project (never executed), data validation rules |

**FS-01 §7 (normative), the status policy** — the engine's stated boundary between those two words,
written as a principle rather than as a per-part rule: "detections with **no visual impact**
(macros, connections, pivot caches, customXml, validations, protection, calcChain, external-link
refresh) → `skipped` and never escalate the exit code beyond 1; anything that **would change printed
output** and is not rendered → `unsupported` (exit 2); anything rendered inexactly (pattern blends,
gradient midpoint, legacy run properties) → `approximated` (exit 1)."

**FS-10 §4 (normative, = URS ENG-13)** — the exit-code contract, rows 1 and 2: `1` is "rendered with
warnings — Output written; report has warnings/approximated"; `2` is "unsupported content — Output
written …; report lists `unsupported` entries". Its scripting contract: "CI users typically treat
`<=1` as pass, `2` as review." FS-10 §9 freezes the meanings — "**From first public release**: …
exit-code meanings never change".

**FS-00** — its status line: "Where another FS module and FS-00 conflict, FS-00 governs; file an
issue to reconcile." §8 fixes the exit-code meanings; §14 owns the RFC gate.

**The arithmetic.** A capped run records W2512 at `error` and *N* `skipped` occurrences. `skipped`
is not a rung of §4's ladder and severity is not an input to it, so the run resolves at
`elif any warning` → `warnings` / **1**. Exit 2 requires an `unsupported` occurrence, which §8 does
not ask for. The two halves of §8's own sentence cannot both be honoured, and §4 has already settled
the general form of the question against the owning module, so FS-04 cannot raise its own exit.

### 2.2 What is already built, and what pins it

This is not a conflict between two unimplemented texts. The report side of §8 ships today, and its
exit is measured rather than argued:

| Artefact | What it says |
| --- | --- |
| `src/Rendlio.Layout/CfCaps.cs` — `Trip` | W2512 once per cap passed, then `CfFeatures.Report(…, FeatureStatus.Skipped, …, SkippedDetail)` once per rule the breach takes out |
| `src/Rendlio.Report/ReportStatusLadder.Resolve` | takes the terminal condition, `hasUnsupported`, `hasApproximated`, `hasWarnings` — no severity, and no input for `skipped`. FS-09 §4 implemented exactly as written |
| `src/Rendlio.Report/ReportBuilder.Build` | `hasUnsupported` is `_features.Keys.Any(key => key.Status == FeatureStatus.Unsupported)` — the only status the verdict reads |
| `tests/Rendlio.Report.Tests/ReportStatusLadderTests` — `A_skipped_feature_alone_is_not_a_deviation` | a lone `skipped` feature gives `ReportStatus.Success`, exit **0** |
| `tests/Rendlio.Layout.Tests/CapFixtureTests` — `A_capped_run_gets_the_verdict_FS_09s_ladder_gives_it` | all three cap fixtures, swept: a CF entry at `Skipped`, W2512 present, **no** `Unsupported` entry anywhere, `ReportStatus.Warnings`, exit **1** |
| `spec/fixtures/CF/cap-rules/README.md` | expected outcome `status: skipped`; the only one of the three carrying a `## Exit code — FS-04 Open 29` section, which states the conflict and the number this run returns |
| `spec/fixtures/CF/cap-stats-domain/README.md`, `CF/cap-evaluations/README.md` | expected outcome `status: skipped`; neither states an exit code |
| `tests/Rendlio.Layout.Tests/Fs04FixtureWiringTests` — `FS_04s_open_decision_for_section_8s_cadences_and_the_FS_09_conflict_records_them`, `The_cap_rows_number_is_the_one_every_document_citing_it_prints` | the row exists, names `CfCaps.Trip`, says `skipped`, cites FS-09 §4 and all three fixtures; and every document citing the row prints the same number |
| `tests/Rendlio.Layout.Tests/Rfc0003PointerTests` | §5's four pointers, which had no assertion among them when this was filed: this document exists at the path all four print, no second RFC has taken its number, both `<remarks>` claim the §2.7 letter the list actually gives them, and §2.6's call-sites-against-one still counts what the front holds. Every number and letter read out of the file that prints it. §2.7(f) says what the ruling does to it |

*The backticked symbol on each row is the durable half of the citation; nothing here is addressed by
line number, and the row above that pins the open row is addressed by the marker its own text
carries rather than by its number — this row has been renumbered once already, 26 → 28 → 29, by
sibling branches each picking "the next number" off one base and git merging both with no conflict.
A reader arriving from a document that still says "Open 26" wants §5.5's rank-less-`top10` question,
which is a different row.*

**The finding this RFC would not have without reading the code.** `skipped` carries no exit code of
its own — the ladder never reads it, and `A_skipped_feature_alone_is_not_a_deviation` pins that a
lone one is exit **0**. What lifts a capped run to exit 1 is **W2512, by itself**; the `skipped`
side contributes nothing to the verdict. And that side is smaller than the cap sizes make it sound.
`CfCaps.Trip` records one occurrence per rule the breach took out, but `ReportBuilder` accumulates
by `(feature id, status)`, so occurrences of one rule type collapse into a **single** `features[]`
entry carrying their count — which is the number the three fixtures measure: **1** on
`CF/cap-rules`, whose 65,537 rules are one past the 65,536 cap, so the rules *inside* it record
nothing at all; **1** on `CF/cap-stats-domain`; and **501** on `CF/cap-evaluations`, where the
sheet's evaluation budget ran out and took every rule of the sheet with it. All three counts are
asserted, by the per-fixture tests of `CapFixtureTests` rather than by this document.
So the clause "affected features reported status=skipped" has, as things stand, **no effect on the
exit code at all**, and any resolution that changes a status without carrying a warning would change
the exit code by accident. Whatever is ruled, that is the fact to rule on: Option A does not merely
lower §8's stated exit from 2 to 1, it ratifies a report side whose entire feature half is invisible
to the verdict — one entry against the 65,536 rules the cap admitted.

### 2.3 Option A — strike §8's "exit code ≥ 2"; `skipped` and the ladder stand

**Cost.** One clause in FS-04 §8; Open 29(c) struck through; `CF/cap-rules`' exit-code section
rewritten from "recorded conflict" to "ruled"; the two doc comments that state the conflict. No
engine code, no fixture bytes, no `spec/` entry, and — uniquely among the three — the tripwire
`A_capped_run_gets_the_verdict_FS_09s_ladder_gives_it` keeps passing untouched.

**What Option A is right about.** It is the smallest change by a wide margin, and it leaves the
family-shared ladder exactly as FS-09 wrote it. There is a real reading under which `skipped` is the
honest word: all three caps are rows of the FS-12 §5 registry, resolved by that section's one
precedence (CLI flag > environment variable > default), so a breach is the *operator's configured
resource policy* taking content out of the run, and W2512's `{what}` names the variable that raises
the cap (FS-12 §10.4). On that reading the rule really was "intentionally outside conversion
semantics" — the intent being the run's own limits — and the report already tells the user exactly
how to get the formatting back.

**What Option A costs.**

- **§8's intent is discarded, not reconciled.** The author of §8 wrote "≥ 2" beside "remaining rules
  are skipped" in one sentence; under Option A a run that dropped 65,536 formatting rules returns
  the same number as a run whose only deviation is one `info` W2503 ("timePeriod rule evaluated
  against reference date …"). FS-10 §4's scripting contract makes that concrete: "CI users typically
  treat `<=1` as pass".
- **It moves the conflict rather than closing it.** FS-01 §7's status policy is not a per-part table
  — it is the rule the engine states for choosing between these two words, and it says "anything
  that **would change printed output** and is not rendered → `unsupported` (exit 2)". A capped
  `dataBar` rule would have printed a bar. Option A leaves FS-04 §8 disagreeing with FS-01 §7 in
  place of disagreeing with FS-09 §4, and the new disagreement has no row.
- **It is the only option under which the tripwire stays green**, which is worth saying out loud:
  `CapFixtureTests`' verdict theory was written so that settling this row in *either documented
  direction* reddens it. Ruling Option A closes the row with no test moving, so the ruling would
  live only in prose.

### 2.4 Option B — §8's status becomes `unsupported`, and its exit clause is deleted as redundant

The ladder is untouched. FS-09 §4's "no module exempts its own code from this" is honoured to the
letter, because FS-04 stops stating an exit code at all: §8's "≥ 2" becomes something the run
*reaches* through the ladder rather than something the module *states*, which is the only thing a
module is allowed to do with a verdict.

**Cost — documents.** FS-04 §8's first bullet (one word, and the exit clause deleted); Open 29(c)
struck through with the ruling; the expected-outcome line of all three fixture READMEs; and
`CF/cap-rules`' exit-code section, which becomes a two-line statement of the ruled behaviour.

**Cost — code and tests.** `CfCaps.Trip`'s `FeatureStatus.Skipped` → `FeatureStatus.Unsupported`,
with `SkippedDetail`'s name and wording following it; `CapFixtureTests` — the three per-fixture
tests that look the entry up by `FeatureStatus.Skipped`, and the verdict theory, which flips from
"no `Unsupported` entry, `Warnings`, 1" to "an `Unsupported` entry, `UnsupportedContent`, 2"; and
`CfCapTests` where it names the cadence. **No fixture bytes change** — the three generated inputs
are untouched; only the report they produce moves. No schema change:
`schemas/compat-report.v1.schema.json` already admits both words in the `features[].status` enum, so
`schemaVersion` does not bump.

**Cost — the exit code.** FS-10 §9's freeze is not engaged. No code's *meaning* changes — 2 still
means "unsupported content", 1 still means "rendered with warnings"; what changes is which bucket a
capped run falls into. And the freeze is explicitly dated "**From first public release**", which has
not happened. Under Option B a capped run also satisfies FS-10 §4's exit-2 contract literally
("report lists `unsupported` entries"), which today's exit-1 run does not satisfy either way: exit
1's contract reads "report has warnings/approximated", and a capped run's features are neither.

**What Option B costs that Option A does not — stated rather than hidden.** FS-12 §11.2 is the
sibling case: an image over `RENDLIO_MAX_IMAGE_PIXELS` is not decoded, "nothing is drawn in its
rectangle", and an `F-SEC-image-guard` occurrence is recorded at status **`skipped`**, "exit ≥ 1".
That fails FS-01 §7's test the same way FS-04 §8 does — an undrawn image would change printed
output. **This RFC does not propose changing it**, and flags it instead: if Option B is ruled as a
*principle* rather than for CF alone, FS-12 §11.2 and its OPEN-3 (skip-vs-abort) should be re-read
in the same sitting, and the two rulings should land together. Scoped to CF alone, Option B leaves
that inconsistency exactly where it already sits. The distinction available to the owner, if one is
wanted: `F-SEC-image-guard` is a feature whose *subject is the guard*, so a `skipped` occurrence on
it reads "the guard fired", whereas a `skipped` occurrence on `F-CF-data-bar` reads "data bars: not
converted", which is untrue of this engine.

### 2.5 Option C — FS-09 §4 gains a rung for `skipped`

**Cost — the blast radius, enumerated.** `skipped` is recorded across the engine, all of it at
exit 1 or below today, and every site outside `CfCaps` is here — the word "enumerated" is meant
literally, because the cost of this option is the length of this list:

| Where | Feature | What it records |
| --- | --- | --- |
| `DetectOnlyParts` | `F-PARSE-macros` | a VBA project, never executed |
| `DetectOnlyParts` | `F-PARSE-external-links-detect`, `F-PARSE-external-links-refresh` | link parts present; refresh not a capability |
| `DetectOnlyParts` | `F-LAY-comments-print` | comments detected, nothing printed |
| `DetectOnlyParts` | `F-PARSE-pivot-refresh` | the ignored-part funnel — connections, pivot caches, customXml |
| `DetectOnlyContent` | `F-PARSE-data-validation` | validation rules, FS-09 §3's own example of the word |
| `DetectOnlyContent` | `F-PARSE-hyperlinks` | every hyperlink, in the model or not |
| `DetectOnlyContent` | `F-PARSE-phonetic` | phonetic runs — the `skipped` arm; displayed goes `unsupported` |
| `MergedCellsReader` | `F-PARSE-merged-cells` | a `mergeCell/@ref` naming no rectangle |
| `CachedValues` (FS-11) | `F-REC-missing-cache` | a formula cell the file carries no cached value for |
| `AlternateContent` | `F-PARSE-mc-compat` | an element with no understood `mc:Choice` and no `mc:Fallback` |
| `PageSetupResolver` | `F-LAY-background` | the sheet background image, which FS-03 §10 states is never printed |
| `UnrenderedSheets` ×2 | `F-LAY-chartsheet`, `F-PARSE-workbook` | a non-worksheet the user's own `--sheets` selection excluded (a *selected* one goes `unsupported`) |
| `WorksheetReader` ×4 | `F-PARSE-worksheet` | rows, cells and ranges outside the addressable grid |
| `ConditionalFormattingReader` | `F-PARSE-worksheet` | a CF `sqref` token outside the grid |
| `CellValues` | `F-PARSE-cell-values` | a shared-string index out of range |
| `WorkbookReader` | `F-PARSE-defined-names` | a non-print defined name (the print arm goes `unsupported`) |

A rung for `skipped` moves every one of them, collapses `PARSE/detect-only-parts`, whose whole
claim is "every status `skipped` with count ≥ 1 and exit 1", and contradicts
`ReportStatusLadderTests.A_skipped_feature_alone_is_not_a_deviation` directly. And four of the rows
are worth the owner's eye whichever way this goes — `MergedCellsReader`, `WorksheetReader`,
`ConditionalFormattingReader` and `CellValues` record not content the engine declines by design but
*markup the reader could not use*, which is the one place in this list where FS-09 §3's "not a
fidelity gap" is arguable on the same grounds as §8's.

**Cost — the definition.** FS-09 §3 defines `skipped` as "**not a fidelity gap**". A ladder rung for
it would say a non-gap is a deviation, which is the definition run backwards. If capped CF rules
belong above the line, the honest edit is to their *status*, not to the ladder — which is
Option B.

**Cost — it pre-empts an open RFC.** RFC-0001 OPEN-A is still `proposed`: it asks whether a VBA
project is `skipped` / exit 1 or `unsupported` / exit 2, and its recommendation (Option A there)
rests on `skipped` never escalating past 1. Ruling Option C here decides that one by side effect,
in the opposite direction, without its cross-product review. **Recommended against on that ground
alone**, and noted here so the two are read together whichever way this one goes.

### 2.6 Recommendation — Option B

Four reasons, in decreasing order of weight.

1. **The status vocabulary already decides this, and not in FS-04.** FS-01 §7's status policy is the
   engine's stated boundary between the two words and it is written as a principle: no visual impact
   → `skipped` and never past exit 1; "anything that **would change printed output** and is not
   rendered → `unsupported` (exit 2)". A `cfRule` the file states, that this engine renders for every
   file inside the caps, and that this run did not paint, is unambiguously on the second side of that
   sentence. FS-09 §3's own two definitions say the same thing more briefly — `unsupported` is
   "present in the file, not rendered", and `skipped` is "not a fidelity gap", which a missing fill
   is. FS-01 applies the same test to itself elsewhere: a dropped overlapping merge is recorded
   `approximated` rather than `skipped` precisely because "§7's status policy reserves `skipped` for
   'no visual impact'".
2. **FS-04's own convention, at seventeen call sites against one.** Every other way a CF rule fails to
   run is reported `unsupported`: an expression rule FS-11 §2.7's preflight refused, one stating no
   single condition, a computed `cellIs` operand the same preflight refused, an expression rule or a
   computed operand FS-11 §2.7 (g) case 2's engine fault refused *after* that preflight passed
   (FS-04 §5.11's "refusal after collection" — two of the sites, one per construct), an expression
   rule or a computed operand with no usable `@sqref` range to anchor at, pivot CF, an
   x14 twin with content nobody reads, a colour scale with a stop count FS-04 §5.8 does not define, a
   data bar whose ends are too far apart for a number, a malformed cfvo, a `formula` cfvo refused or
   answered with something that is not a number, an absent `@rank`, an unpaired operator count —
   sixteen in `CfRuleCollection` and one in `CfTwinMerge`. `CfCaps.Trip` is the
   **only** `FeatureStatus.Skipped` in the whole of the CF front.
   And one stage earlier the FS-01 reader already reports a CF rule it drops as `unsupported`
   (`ConditionalFormattingReader.Dropped` → `F-PARSE-worksheet`, `RuleDroppedDetail`, "Formatting the
   file states is therefore not applied") — the same event, the same consequence, the other word.
3. **It closes the conflict instead of relocating it.** Option B is the only resolution under which
   FS-04 §8 states no exit code whatsoever, and stating one is exactly the defect FS-09 §4 already
   ruled against in the general case ("no module exempts its own code from this", resolving FS-11
   OPEN-8). §8's "≥ 2" is then *derived*, and nothing needs to be true of FS-04 for the ladder to
   keep working. Option A leaves §8 in a fresh, unrecorded disagreement with FS-01 §7; Option C
   rewrites a rung of a family-shared ladder to accommodate one module's sentence.
4. **What the exit code is for.** FS-10 §4: "CI users typically treat `<=1` as pass, `2` as review."
   A workbook whose formatting was truncated by a hostile-file cap is a review case; one carrying a
   single `info` note is not. Under Option A they return the same number. FS-09 §1's rule —
   "nothing is ever silently approximated" — is satisfied either way in the *report*, which still
   carries W2512 at `error`; but the exit code is the only part of the report a pipeline reads
   without parsing it, and Option A spends it.

**In fairness to Option A**, and the owner should weigh it: it is one clause and no code, the caps
genuinely are operator-tunable, and W2512 at `error` is a loud and well-targeted channel — RFC-0001
§2.4's own reply to a status-escalation argument was that "an exit code is a two-bit channel; a
warning is the right one". The reply here is that RFC-0001 was arguing about content the engine
*will never render in any release* (`F-PARSE-macros` is milestone OUT), where escalation is
permanent and unclearable. A cap breach is the opposite: it is clearable by the run's own
configuration, it is a fidelity gap while it lasts, and it is the case FS-01 §7 wrote its second
clause for.

### 2.7 Exact proposed text

**If Option A is ruled**, three edits.

(a) FS-04 §8, first bullet — replace the last sentence:

> Exceeding any cap: remaining rules are skipped, W2512 (error), affected features reported
> status=skipped. The verdict is FS-09 §4's ladder's and this section states none: a W2512 at
> `error` beside `skipped` occurrences is `warnings` / 1.

(b) FS-04 Open 29 — strike the row through and append the ruling: 29(c) resolved in favour of the
ladder; §8's exit clause struck as a sentence FS-04 was not entitled to write; `skipped` retained on
the reading that a cap is the run's own configured policy.

(c) `spec/fixtures/CF/cap-rules/README.md` §"Exit code" — replace the "recorded conflict" paragraph
with the ruled behaviour, and drop the sentence promising that settling the row reddens
`A_capped_run_gets_the_verdict_FS_09s_ladder_gives_it`, which under this option it does not.

**If Option B is ruled**, the same three plus the code list.

(a) FS-04 §8, first bullet — replace the last sentence:

> Exceeding any cap: remaining rules are skipped, W2512 (error), affected features reported
> status=unsupported — FS-01 §7's status policy, the rule not having been applied to cells that
> would have printed differently. This section states no exit code; FS-09 §4's ladder reaches 2 from
> the `unsupported` occurrence.

(b) FS-04 Open 29 — strike the row through and append the ruling, its two grounds (FS-01 §7's
policy; FS-04's own call-sites-against-one convention) and its evidence, keeping the row's existing
citation of `CfCaps`, `skipped`, FS-09 §4 and the three fixtures so the pins above it stay readable.

(c) `spec/fixtures/CF/cap-rules/README.md` §"Exit code" → the ruled behaviour, exit 2; and the
expected-outcome line of all three READMEs → `status: unsupported`.

(d) `src/Rendlio.Layout/CfCaps.cs` — `Trip`'s `FeatureStatus.Skipped` → `Unsupported`,
`SkippedDetail` renamed and reworded to say the rule was not applied, and the `<remarks>` paragraph
that reasons from "§8 says 'affected features reported status=skipped'" rewritten to the ruled text.

(e) `tests/Rendlio.Layout.Tests/CapFixtureTests` — the three per-fixture lookups and the verdict
theory; `CfCapTests` where it names the cadence. The verdict theory is the day-of gate: it was
written to fail on exactly this change and is the assertion that proves the ruling landed.

(f) `tests/Rendlio.Layout.Tests/Rfc0003PointerTests` — its census theory,
`The_convention_the_recommendation_rests_on_still_counts_what_it_says`, is **retired in this same
commit**. It asserts that the two files §2.6 names hold the whole of the front's `unsupported`
sites and that `CfCaps` holds the one `skipped` site, and edit (d) falsifies both — before that
theory has read a byte of this document, so no rewording of §2.6 clears it. That is not a defect in
the theory. §2.6's call-sites-against-one is an argument about the tree as it stood when this was
filed; once (d) lands it is a record of that tree rather than a live count, and the question the
census exists to ask has been answered by the ruling. The class's other three theories are
**re-pointed, not deleted**: they hold under every option, and what they ask of (b)–(e) is that
this document's key survives each rewrite rather than being dropped with the paragraph around it.

The theory does not leave alone: the paragraph of the class's `<remarks>` that explains why it is
not neutral goes with it, along with the two status constants, `NumberWords` and `CodeSites`, which
nothing else uses. The first of those is enforced rather than remembered — the paragraph `cref`s
the theory by name, so deleting the method and leaving the prose is `error CS1574`, measured. The
build says so; the edit list does not have to be trusted.

All of (a)–(f) belong in **one commit**, because between any two of them the tree states two
different answers.

**Under Option A and under Option C, `Rfc0003PointerTests` needs no edit**, and that is why it
appears in the Option B list alone. Neither option moves a status site — §2.5's sweep is explicitly
"every site outside `CfCaps`" — so the census still counts what §2.6 says; neither renumbers §2.7's
list, so both `<remarks>` still claim the letter they are given. Both do have to keep this
document's key in the pointers they rewrite, exactly as Option B does, and under all three options
that is the thing the class is there to enforce.

---

## 3. Cross-product impact review

FS-00 §14 asks for one. Both family-shared rows in play:

**Compat-report envelope core (FS-09 §2).** No field is added, removed or renamed; `schemaVersion`
does not move; `schemas/compat-report.v1.schema.json` already admits all four status words and both
result statuses, so no published schema changes under any option. What moves is the *value* of
`result.status` / `result.exitCode` for one class of run. Under Option C the core's own derivation
rule changes, which is the strongest reason to prefer A or B: A and B are module-level rulings that
the envelope merely reports; C is an edit to the envelope's contract.

**Hardening-layer limits registry (FS-12 §5).** No row changes; the three `RENDLIO_MAX_CF_*` rows
keep their defaults, precedence and overrides. What is decided is what a *breach* of a
degrade-and-continue registry row costs the verdict, and that generalises: FS-12 §5 carries rows for
FS-11 and FS-02 as well, and §11.2's image guard is a fourth degrade-and-continue breach already
built. A sibling engine adopting the registry inherits, under Option B, "a registry-row breach that
drops content that would have printed reports `unsupported`", and under Option A, "a registry-row
breach reports whatever the owning module says, and never escalates past 1". Both generalise
cleanly; the first is the one FS-01 §7 already states for this engine.

**Coupling to RFC-0001.** Its OPEN-A is unruled and asks the adjacent question — whether a VBA
project is `skipped` / 1 or `unsupported` / 2 — and recommends `skipped`. Options A and B here are
both compatible with that recommendation, because neither touches what `skipped` *means*: B moves
one module's classification into `unsupported` on the "would have printed" test, which is precisely
the test RFC-0001 §2.5 reason 2 uses to argue a macro should **not** be `unsupported` ("a `.xlsm`
whose only exotic content is a macro renders faithfully"). The two recommendations are the same
principle applied to two facts. **Option C is not compatible** and would decide RFC-0001 by side
effect — §2.5 above.

**Consumers.** None outside this repo. The `$id` URL has never served (RFC-0002 §6.1 measured it),
no package has been published, and FS-10 §9's exit-code freeze is dated from first public release.
Whatever is ruled costs no migration today; after first release, Option B specifically becomes
unavailable, because it moves runs across the 1/2 boundary that §9 freezes.

## 4. What the M1 team is asked to return

One answer. The edits are already written.

| Ask | Answer needed | If ruled, who applies what |
| --- | --- | --- |
| **FS-04 Open 29(c)** | Option A, Option B or Option C | A: §2.7(a)–(c), documents only, in one change. B: §2.7(a)–(f) in one commit — FS-04 §8 and its Open 29 row, the three fixture READMEs, `CfCaps`, and three test classes (`CapFixtureTests`, `CfCapTests`, `Rfc0003PointerTests`). C: an engine change to `ReportStatusLadder` plus a sweep of every `skipped` site in §2.5, and RFC-0001 OPEN-A ruled with it |

Until it lands, the engine, the three fixtures and every assertion stay exactly as they are. That is
not indecision: FS-04 Open 29 records the documented fallback (§8's report side verbatim, the exit
left to the ladder), `CapFixtureTests`' verdict theory measures what that fallback returns for all
three fixtures, and the row cannot be closed with that test still green — so the day of the ruling,
the tree fails rather than drifts.

## 5. Filing note — the pointers in this change

Four bookkeeping edits, none of which is itself an assertion: this RFC's key beside FS-04 Open 29's
discovery task, in `spec/fixtures/CF/cap-rules/README.md`'s exit-code section, and in the
`<remarks>` of `CfCaps.Trip` and of `CapFixtureTests` — the two places a reader lands when the
tripwire reds. The row's own number is left byte-identical in every one of them, because two
assertions in `Fs04FixtureWiringTests` read it out of those documents and compare them to each
other, and because §2.7 proposes replacement text for that row and for that README section.

**As first filed those four had nothing holding them, and now they do.** They are the whole
mechanism — nothing in the tree behaves differently for this document existing, and its entire
value is that the day the verdict theory reddens, the reader who lands in one of the four is told
where the ruling was priced. A pointer that has rotted sends them nowhere at exactly the moment it
is load-bearing, and the rot has a known shape here: an RFC's number is picked by appending "the
next number" to `docs/rfc`, the identical procedure that moved FS-04's cap row 26 → 28 → 29. Two of
the four pointers are C# comments and a third is a fixture README, so none of them is reached by
the assertions that guard that row's *number*. `tests/Rendlio.Layout.Tests/Rfc0003PointerTests`
closes that gap — §2.2's last row says what it holds, and it is **deleted or re-pointed in the same
change as the ruling**, in the shape RFC-0002 §5 set for its own pin class. §2.7(f) writes out
which of the two, per option: retired under Option B, untouched under A and C.
