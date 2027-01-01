# RFC-0001 — VBA status: `unsupported` / exit 2 (FS-16 §13, CLI-conformance T7/T12) vs `skipped` / exit 1 (FS-09 §3, FS-01 §2.2)

**Status:** proposed. No ruling yet, and **nothing in this document has been applied** — not in the
engine, not in the ops repo, not in the stub.

Since 1 January 2027 W1010 is `info` (FS-01 §2.2), so a workbook with macros whose pages are right ends with exit 0.
Its entry stays `skipped`. Where this document says "exit 1", it gives the state of 8 October 2026.

**Filed by:** the apps lane (`apps/`), work item RE-236, 2026-10-08.

**Decision owner:** the M1 team, in the person of the **FS-09 owner**. FS-00 §14 makes the
compat-report envelope core a family-shared contract, gives it a named owner, and states: "Changing
one requires a written RFC with cross-product impact review." The Owner cell for that row still
reads `TBD (operator)`, and §14 closes by saying so explicitly — "an unfilled cell does not waive
the RFC requirement above". This document is that RFC. §2 and §4 also touch **FS-01**, whose owner
should countersign; §3 touches FS-09 §2 and FS-12 §16.

**Three asks, independent of each other:**

| § | Open row | Kind | What is asked |
| --- | --- | --- | --- |
| §2 | OPEN-A | contract conflict — two normative texts disagree | Rule Option A or Option B |
| §3 | OPEN-C | envelope field with no normative sentence | Pin the emission rule for `input.fileName` |
| §4 | OPEN-B | not a contract change | Answer a fixture-reuse question, and a correction |

## 0. Scope — what this document does and does not do

It states a conflict, quotes the texts on both sides, prices both resolutions against what is
already built, recommends one, and writes out the exact replacement text so that the day a ruling
lands the edit is mechanical.

It changes no contract and no behaviour. Per the change-control rule it invokes, this lane files
and waits: no engine code, no test, no fixture, no `spec/` entry, no FS edit, and no stub change.
The one edit it makes outside itself is bookkeeping — this RFC's tracker key beside the three open
rows it answers, in the conformance suite's §4 (see §6). No §2 row moves. The CLI-conformance suite
and the stub keep following FS-16's fixture expectation until the ruling arrives; whichever text is
amended, the conformance rows and the stub change on the same day, in one commit, by a follow-up
work item in this lane.

FS-16 is private (ops repo), so every quotation from it below is reproduced verbatim rather than
linked — this document has to be readable by someone holding only the engine repo.

## 1. Where this file lives

`docs/rfc/` did not exist before this document. The two candidates that did are both wrong for a
proposal: `docs/FS/` is normative text and off-limits to a lane that is asking rather than deciding,
and `docs/adr/` holds **decisions** — accepted, past tense, with a Consequences section — policed by
`AdrNumberingTests`, which requires `NNN-kebab-slug.md`, a matching numbered H1, and a gap-free
number line. A proposal filed there would either have to claim a decision number before a decision
exists, or fail that suite.

So: `docs/rfc/NNNN-slug.md`, four digits, sequential, no gate. The M1 lead is free to relocate this
file; if it moves, note that nothing cites it by path yet except the work item that filed it and
(pending §6) the conformance suite's open-rows table. If a ruling here is later worth recording as
an architecture decision, that is a separate document in `docs/adr/` and this one becomes its input.

One constraint on anything written in this directory: `AdrNumberingTests` scans **every** `.md` in
the repo outside the unpublished maintainer notes for bare-number and path-shaped citations of the decision records,
and fails on one that resolves to no committed document. Cite that tree by directory only, or by a
number that exists.

---

## 2. OPEN-A — the VBA status conflict

### 2.1 The texts, quoted

**FS-16 §13 (private, ops repo)** — fixture `play-xlsm-with-vba`, ".xlsm containing vbaProject.bin",
key assertions: "accepted; report lists VBA feature as `unsupported`; exit 2 path → `done`". FS-16
§5 step 4: "Exit-code mapping: 0/1/2 → proceed as `done` (report carries the status detail)".

**`apps/cli-conformance/CONFORMANCE.md` §2** — row T7, `vba.xlsm` through invocation C1, expected
exit **2**, report assertions "output written; `features[]` has a VBA entry, `count` ≥ 1; status
`unsupported-content` — per FS-16 §13 `play-xlsm-with-vba`", real-CLI trigger "same file — **but see
OPEN-A**". Row T12 is the same file through `diagnose` (C4), also exit **2**.

**FS-09 §3 (normative)** — the `skipped` row of the status table, in full: "Present but
intentionally outside conversion semantics (not a fidelity gap)", example "VBA project (never
executed), data validation rules". §4's ladder reaches exit 2 only at
`elif any feature status == unsupported`.

**FS-01 §2.2 (normative)** — the part table's first row: `xl/vbaProject.bin`, relationship type
`…/2006/relationships/vbaProject`, warning **W1010**, compat status **skipped**. §7's status policy
states the principle: "detections with **no visual impact** (macros, connections, pivot caches,
customXml, validations, protection, calcChain, external-link refresh) → `skipped` and never escalate
the exit code beyond 1; anything that **would change printed output** and is not rendered →
`unsupported` (exit 2)". W1010's row in the FS-01 code table: severity `warn`, template "VBA project
present; macros are never executed."

**FS-00** — its status line: "Where another FS module and FS-00 conflict, FS-00 governs; file an
issue to reconcile." §8 fixes the exit-code meanings and hands W1xxx to FS-01. §14 owns the RFC
gate.

So the real CLI, given `vba.xlsm`, will report the VBA project as `skipped` with W1010 (warn) and
exit **1** — in both `convert` and `diagnose` — where the conformance suite expects **2**.

### 2.2 What is already built, and what pins it

This is not a conflict between two unimplemented texts. One side ships today:

| Artefact | What it says |
| --- | --- |
| `src/Rendlio.Ooxml/DetectOnlyParts.cs:119-120` | `Once(report, said, ParseWarnings.VbaProjectPresent, WarningSeverity.Warn)` then `report.Add(Features.F_PARSE_Macros, FeatureStatus.Skipped, where, MacrosDetail)` |
| `src/Rendlio.Ooxml/ParseWarnings.cs:45,184` | `W1010` → "VBA project present; macros are never executed." |
| `spec/features.yaml:34` | `F-PARSE-macros … milestone: OUT, fs: FS-01, fixtures: [PARSE/detect-only-parts]` |
| `spec/fixtures/PARSE/detect-only-parts/README.md` | the fixture's whole claim is "every status `skipped` with count ≥ 1 and **exit 1**"; its README says a single `unsupported` occurrence would take it "to exit 2" and break the claim |
| `tests/Rendlio.Ooxml.Tests/DetectOnlyPartsTests.cs:28-31` | the §2.2 row asserted cell for cell: `VbaProjectPresent`, `Warn`, `F_PARSE_Macros`, `FeatureStatus.Skipped` |
| `tests/Rendlio.Ooxml.Tests/DetectOnlyFixtureTests.cs:27,43,91-98` | the fixture run: W1010 warn ×1, macros entry ×1, `ReportStatus.Warnings`, exit **1** |
| `tests/Rendlio.Ooxml.Tests/Fs01OrderingContractTests.cs` — `The_detect_only_fixture_comes_out_in_the_order_both_modules_now_state` | W1010's place in the one engine-wide ordering (the FS-01 OPEN-36 resolution): `ParseWarnings.VbaProjectPresent` heads the `warnings.Select(…).ShouldBe([…])` list |
| `tests/Rendlio.Report.Tests/DiagnoseAndPrivacyTests.cs:174`, `SchemaConformanceTests.cs:24`, `SerializerTests.cs:95` | `F_PARSE_Macros` + `Skipped` used as **the** canonical `skipped` sample across the report suite |
| `tests/Rendlio.Report.Tests/ReportStatusLadderTests.cs:69-80` | `A_skipped_feature_alone_is_not_a_deviation` — a lone `skipped` gives `ReportStatus.Success`, exit **0** |

That last row matters twice over and is the finding this RFC would not have without reading the
code: **a `skipped` feature carries no exit code of its own.** What lifts a real-CLI run on
`vba.xlsm` to exit 1 is W1010, not the feature entry. Any change that flips a status without
carrying the warning changes the exit code by accident — see §2.6(c).

*Line numbers in the table above are as-resolved when each row was written; the backticked
symbol on each row is the durable half of the citation. `Fs01OrderingContractTests` is cited by
test name and no line because the RE-35 series moved that assertion twelve lines mid-review — if
a number here has since drifted, search the symbol rather than trusting the number.*

The ops side, by contrast, is one fixture expectation and one stub branch
(`apps/stub-cli/Program.cs`, the `if (hasVba)` block, which its author already flagged in a trailing
comment as following FS-16 "vs FS-09 §3").

### 2.3 Option A — the ops-side texts move to `skipped` / W1010 / exit 1

Amend FS-16 §13's `play-xlsm-with-vba` row, conformance rows T7 and T12, and the stub. The engine,
`spec/`, and the test suite are untouched.

**Cost.** Three documents and two lines of stub code (§2.6).

**Impact on the playground, in full.** None that a visitor sees, and none in the worker:

- FS-16 §5 step 4 maps **0/1/2 alike** to `done`. Exit 1 and exit 2 are on the same side of the only
  boundary the worker draws, so no worker code, queue state, or alert path changes.
- The report still names the VBA project — `features[]` keeps its `F-PARSE-macros` entry, and
  `warnings[]` gains W1010, whose text is "VBA project present; macros are never executed." The
  playground reports VBA honestly and more specifically than it does today: a status becomes a
  sentence.
- API and site copy are unaffected.
- What changes is a claim the report makes about **fidelity**. `unsupported` in FS-09 §3 means
  "present in the file, not rendered"; a macro was never going to be rendered, so today's report
  tells a visitor whose `.xlsm` converted perfectly that some of their content did not render. That
  is the one substantive defect Option A fixes.

**Conformance suite.** T7 goes 2 → 1, T12 goes 2 → 1, and T7's real-trigger cell loses its "but see
OPEN-A" — which promotes T7 to what §2 of that document calls "the strongest contract rows … same
bytes in, same code out". The standing assertions are unaffected: assertion 2 ("`result.status`
matches the FS-09 §4 ladder for that code") holds by construction.

### 2.4 Option B — the engine texts move to `unsupported` / exit 2

Amend FS-09 §3 and FS-01 §2.2/§7 so that a VBA project is `unsupported`. The ops texts and the stub
stay as they are.

**Cost — documents.** FS-01 §2.2's row (status cell); FS-01 §7's status-policy sentence, which names
macros first in its list of no-visual-impact detections; FS-09 §3's `skipped` row, whose only other
example is data-validation rules, so the *definition* — "intentionally outside conversion semantics"
— needs a new boundary that excludes macros while still including validations, and none is obvious:
both are present, neither ever prints. FS-01's W1010 row keeps severity `warn` while driving exit 2,
which contradicts §7 in a second place ("never escalate the exit code beyond 1").

**Cost — code, spec and tests.** Every artefact in §2.2's table, plus `spec/features.yaml:34`'s
`fixtures:` link, which cannot keep pointing at a fixture whose claim is exit 1.

**Cost — the principle, and the other six rows.** FS-01 §2.2 has **seven** `skipped` rows built on
one rule: `vbaProject.bin`, `externalLinks/*`, `connections.xml`, `pivotCache/*`, `customXml/*`,
comments/threadedComments, and `vmlDrawing*.vml`. Option B taken as a principle
("present-but-not-honoured ⇒ unsupported") drags all seven to exit 2 and collapses
`PARSE/detect-only-parts` entirely. Option B scoped to VBA alone leaves FS-01 §7 reading "no visual
impact → `skipped`, except macros" — a rule with an exception and no reason.

**Cost — the exit code, permanently.** FS-10 §4's scripting contract: "CI users typically treat
`<=1` as pass, `2` as review." `F-PARSE-macros` is milestone **OUT** (`spec/features.yaml:34`,
`src/Rendlio.Report/Features.g.cs:1023`): macros will never be executed, in any release. So Option B
puts every macro-enabled workbook in every user's pipeline permanently in the "review" bucket,
with nothing any future version can do to clear it. FS-10 §9 states "exit-code meanings never
change", which makes that irreversible once shipped.

**What Option B is right about.** The playground's purpose is to show what the engine cannot do, and
a visitor uploading a macro-driven workbook deserves to be told loudly. The reply is that the
loudness is already available and better targeted: W1010 is a `warn` in `warnings[]` in both modes,
and it says what happened in words. An exit code is a two-bit channel; a warning is the right one.

### 2.5 Recommendation — Option A

Four reasons, in decreasing order of weight.

1. **Ownership.** FS-09 §3 defines the status vocabulary, FS-01 §2.2 assigns the status for this
   part, and FS-00 §14 makes the compat-report envelope core FS-09's contract. FS-16 §13 is a
   fixture expectation held by a *consumer* of that report. When a consumer's expectation and the
   producer's contract disagree, the consumer is wrong by construction — and the team ruled exactly
   this way one day before this RFC was filed: FS-01 **OPEN-36** (resolved 2026-10-07) settled a
   two-document ordering conflict on the same ground, "FS-09 §6's key wins", because FS-00 §14 makes
   the report FS-09's to state and FS-01's restatement had drifted. Same shape, same answer.
2. **Truthfulness of the report.** `unsupported` is a fidelity claim. A `.xlsm` whose only exotic
   content is a macro renders faithfully, and saying otherwise is the no-silent-approximation rule
   run backwards — a deviation reported where none occurred.
3. **Cost.** Option A: two documents plus two lines in a stub that is scheduled for deletion at swap
   day. Option B: eleven engine artefacts, a fixture's entire claim, a `spec/` link, a principle
   that then needs an exception, and an exit-code meaning that FS-10 §9 freezes forever.
4. **The family.** FS-09 §2.1 makes the envelope core family-shared: a future sibling engine
   publishes its own schema over the same core and will meet this exact question (a `.docm` with a
   VBA project). Option A sets the family precedent "present but never executed ⇒ `skipped`", which
   generalises. Option B sets "present but not honoured ⇒ `unsupported`", which puts every
   macro-enabled document of every future format at exit 2.

### 2.6 Exact proposed text, if Option A is ruled

Three artefacts change, on one day: the operator applies (a) in the ops repo while a follow-up work
item in this lane applies (b) and (c).

**(a) FS-16 §13, fixture `play-xlsm-with-vba` — ops repo, applied by the operator.** Replace the
key-assertions cell:

> accepted; report lists VBA feature as `unsupported`; exit 2 path → `done`

with:

> accepted; report lists the VBA feature as `skipped` and carries `W1010` ("VBA project present;
> macros are never executed.") in `warnings[]`; exit 1 path → `done`. `skipped` is FS-09 §3's status
> for content intentionally outside conversion semantics, and FS-01 §2.2 assigns it to
> `xl/vbaProject.bin`; the exit code is 1 rather than 2 because a macro is not a fidelity gap. §5
> step 4 maps 0/1/2 alike, so the worker path is unchanged.

**(b) `apps/cli-conformance/CONFORMANCE.md` §2 — rows T7 and T12.** Replace T7:

```text
| T7 | xlsm with VBA | `vba.xlsm` (contains `xl/vbaProject.bin`) | C1 | **2** | output written; `features[]` has a VBA entry, `count` ≥ 1; status `unsupported-content` — per FS-16 §13 `play-xlsm-with-vba` | same file (entry detection) | same file — **but see OPEN-A** |
```

with:

```text
| T7 | xlsm with VBA | `vba.xlsm` (contains `xl/vbaProject.bin`) | C1 | **1** | output written; `features[]` has a VBA entry with status `skipped`, `count` ≥ 1; `warnings[]` carries `W1010` "VBA project present; macros are never executed."; status `warnings` — per FS-01 §2.2 and the FS-09 §4 ladder (RFC-0001) | same file (entry detection) | same file |
```

and replace T12:

```text
| T12 | diagnose, VBA file | `vba.xlsm` | C4 | **2** | as T11 plus the VBA `unsupported` entry; still no document | same file | same file |
```

with:

```text
| T12 | diagnose, VBA file | `vba.xlsm` | C4 | **1** | as T11 plus the VBA `skipped` entry and `W1010`; exit is 1 rather than T11's 0 because of that warning — a `skipped` entry alone carries no exit code (FS-09 §4); still no document | same file | same file |
```

Then replace the §4 OPEN-A row with its resolved form:

```text
| OPEN-A — RE-236 | ~~Cross-FS conflict on the VBA status.~~ **Resolved** by RFC-0001 (`docs/rfc/0001-vba-status-fs16-vs-fs09.md`, Option A): a VBA project is `skipped` with `W1010`, exit 1, per FS-09 §3 and FS-01 §2.2; FS-16 §13's row, T7, T12 and the stub were amended together. |
```

**(c) `apps/stub-cli/Program.cs` — two lines, not one.** Replace:

```csharp
if (hasVba) // FS-16 §13 play-xlsm-with-vba expects unsupported/exit 2 — see CONFORMANCE.md open row vs FS-09 §3
{
    features.Add(Feature("F-PARSE-macros", "unsupported", 1, "VBA project present; macros are never executed or rendered"));
}
```

with:

```csharp
if (hasVba) // FS-01 §2.2: vbaProject.bin → W1010 warn + skipped; the FS-09 §4 ladder puts that at exit 1 (RFC-0001)
{
    features.Add(Feature("F-PARSE-macros", "skipped", 1, "VBA project present; macros are never executed or rendered"));
    warnings.Add(Warn("W1010", "warn", "VBA project present; macros are never executed."));
}
```

The second line is load-bearing, and it is why this is not a one-word status flip. The stub's ladder
mirrors FS-09 §4 (`anyUnsupported ? 2 : warnings.Count > 0 ? 1 : 0`), and
`ReportStatusLadderTests.A_skipped_feature_alone_is_not_a_deviation` pins what that means: a lone
`skipped` entry is `success` / exit **0**. Without the warning, T7 and T12 would fall to exit
**0** and the report would announce a VBA project with an empty `warnings[]` — which is not the
pairing FS-01 §2.2 states. W1010's message must be FS-01's template **verbatim**, including the full
stop and with no placeholders.

### 2.7 Cross-product impact note

- **Finding-code namespace (FS-09 §2.1).** Option A introduces no code and no range. W1010 is
  FS-01's, inside the W1xxx range FS-00 §8 allocates to FS-01; the worker and the playground surface
  it and never redefine it. The family-shared `W9xxx` range is untouched. Option B would leave a `warn`-severity
  W1010 driving exit 2, i.e. a code whose severity and whose effect disagree, in a range whose
  severities FS-01 owns.
- **Envelope core (FS-09 §2/§2.1).** Neither option changes a field, a type, or the schema. The
  conflict is over the *value* of `features[].status`, whose enumeration
  (`rendered | approximated | unsupported | skipped`) is unchanged either way, so
  `schemas/compat-report.v1.schema.json` and `schemaVersion` do not move. Option A is therefore not
  a schema change and needs no version bump — it is a change to which value the engine assigns, and
  the engine already assigns the one Option A asks for.
- **Exit-code stability (FS-10 §9, FS-00 §8).** Option A changes no exit-code *meaning*: exit 2
  still means "unsupported content present". It changes which inputs produce it — and does so before
  first public release, which is the only window FS-10 §9 leaves open. Option B changes no meaning
  either, but it commits the product to a permanent exit 2 on a whole file class for a feature that
  is milestone OUT.
- **Sibling engines.** See §2.5 reason 4. Whichever way this is ruled, record it as the family rule
  for "present but never executed", not as a fact about `.xlsm`.

---

## 3. OPEN-C — `input.fileName` on the real CLI

### 3.1 The row, and one correction to its premise

The conformance suite's §4 OPEN-C reads, verbatim:

> **`input.fileName` on the real CLI (standing assertion 6):** FS-16 §3.1 step 10 requires the field
> absent in playground reports, but FS-09 leaves the CLI's own emission behaviour for file inputs
> unpinned. If the real CLI emits it, assertion 6 fails at swap day by design — the resolution is a
> spine RFC to the M1 team (pin FS-09/FS-10 behaviour, or amend FS-16 §5 with a worker-side strip),
> never a local workaround.

The premise needs one correction, and it makes the row more urgent rather than less. FS-09 does not
leave the behaviour unpinned — it pins it the other way, in a comment:

- FS-09 §2's shape block reads
  `"input":  { "sha256": "…64 hex…", "sizeBytes": 183422, "fileName": "invoice.xlsx" }, // fileName? omitted for stdin`.
  "Omitted for stdin" singles out stdin as *the* exemption, so a file input carries the field.
  (Contraposition alone would give only "present ⇒ not stdin"; what settles the file direction is
  the implementation below.)
- `src/Rendlio.Report/CompatibilityReport.cs:17-18` implements that reading:
  `InputInfo(string Sha256, long SizeBytes, string? FileName)`, documented "File name, or `null` when
  the input came from stdin."
- `src/Rendlio.Report/CompatibilityReportSerializer.cs:86-89` emits the property whenever it is
  non-null.
- `schemas/compat-report.v1.schema.json` leaves `fileName` optional (absent from `required`), so the
  schema permits either behaviour and settles nothing.
- And a third text already depends on the field: **FS-03 §11.2** gives the header/footer field code
  `&F` as "file name (FS-09 `input.fileName`; empty if withheld)", milestone M1.

So assertion 6 failing at swap day is not a risk to watch — it is the near-certain outcome of the
current texts, and the CLI is the one binary that will populate the field. The lane cannot resolve
it, because `input` is in the family-shared envelope core (FS-09 §2), which is what FS-00 §14 gates.

There is one piece of good news in the same paragraph: FS-03 §11.2 already says "**empty if
withheld**". The spine has already contemplated a withholding mechanism; what is missing is the
sentence saying when it fires.

### 3.2 Options

| # | Option | Cost | Verdict |
| --- | --- | --- | --- |
| C1 | **Sandbox mode withholds it.** FS-09 §2 states `fileName` is present only for a named-file input on a non-sandboxed run; FS-12 §16 gains one item; FS-03 needs no edit (`&F` already handles "withheld") | one FS-09 sentence, one FS-12 §16 item, one engine behaviour | **recommended** |
| C2 | **A dedicated flag** (`--no-filename`, or `RENDLIO_REPORT_FILENAME=0`) | a new flag in FS-10 §2, a `cli-spec.json` snapshot change (FS-10 §8), a `report.options` echo, an FS-14 option, and a flag added to all four worker invocation shapes — which *is* the FS-16 §5 amendment OPEN-C asks to avoid | rejected |
| C3 | **Never emit it** | cheapest sentence; strands FS-03 §11.2's `&F`, makes `InputInfo.FileName` vestigial, and takes useful provenance away from CLI users who are not a playground | rejected |

C1's case is that it makes FS-16 §3.1's privacy rule **true by construction on both binaries**. Every
one of the four worker invocation shapes (C1–C4 in the conformance matrix) already sets
`RENDLIO_SANDBOX=1`; the suite's own T14 exists to assert that the engine accepts it. So the field is
withheld on exactly the runs FS-16 §3.1 step 10 talks about, with no worker-side strip, no FS-16 §5
amendment, and no local workaround — the three things OPEN-C rules out.

The objection to C1 is that it couples a privacy rule to a hardening flag. FS-12 §16's own framing
answers it: "the sandbox flag is engine-level, so the same protection is available to any user
embedding Rendlio in an untrusted-upload path." An untrusted-upload path is precisely where echoing
the uploader's filename into a machine-readable artefact that gets stored, logged and shipped around
is a leak. Withholding it there is the same kind of obligation as the four already listed.

C1 also leaves the CLI's own users unaffected: a developer running `rendlio convert invoice.xlsx`
still gets `"fileName": "invoice.xlsx"` next to the sha256, and `&F` still prints in headers.

### 3.3 Exact proposed text, if C1 is ruled

**FS-09 §2**, shape block — replace the trailing comment on the `input` line:

```text
  "input":  { "sha256": "…64 hex…", "sizeBytes": 183422, "fileName": "invoice.xlsx" }, // fileName? withheld for stdin and in sandbox mode
```

and add, immediately after the shape block:

> `input.fileName` is present only when the input was a **named file** and the run is **not
> sandboxed**. A stdin input has no name; `RENDLIO_SANDBOX=1` withholds the name it does have
> (FS-12 §16) — in an untrusted-upload path the filename is the uploader's data, not the engine's.
> Withheld means the property is **absent**, never an empty string or a placeholder. Consumers must
> tolerate its absence; FS-03 §11.2's `&F` field expands to empty when it is withheld.

**FS-12 §16** — append a sixth item. Append rather than insert: items 1–4 are cited by number as
`§16.1`–`§16.4` throughout `src/Rendlio.Ooxml/SandboxPolicy.cs`, so renumbering them would silently
repoint a dozen doc comments. Item 5 ("and tightens defaults: …") loses its leading "and" and the new
item 6 takes it:

> 6. and withholds `input.fileName` from the compat report (FS-09 §2) — the report is a durable,
>    machine-readable artefact, and in an untrusted-upload path the uploaded file's name is the
>    uploader's data. `&F` in a header/footer expands to empty (FS-03 §11.2). This is a report
>    obligation, not a refused option: no W8112, no exit 3.

Nothing in the FS-12 §16 prose that `SandboxPolicyContractTests` reads is touched — that suite
asserts option spellings against FS-06/FS-10/FS-11/FS-12, not item 5's wording — and the new item is
deliberately *not* a deny-list row, so `SandboxPolicy`'s W8112 table is unchanged.

**Conformance suite**, standing assertion 6 — after the ruling, its "If the real CLI turns out to
emit it, that is a cross-FS conflict …" sentence is replaced by: "The field is withheld under
`RENDLIO_SANDBOX=1` (FS-09 §2 / FS-12 §16, RFC-0001), which every C1–C4 invocation sets, so this
assertion holds on both binaries by construction rather than by the stub's choice."

**Alternative worth ruling on explicitly.** If the M1 team prefers `fileName` withheld in `diagnose`
mode as well — FS-09 §5 already makes diagnose the privacy mode, and a filename is the one string in
the report that is unarguably the caller's content — say so, and the FS-09 sentence gains "or the
mode is `diagnose`". That is a strictly stronger rule with the same mechanism; this lane has no stake
in it, but it is the natural neighbouring question and cheaper to settle now than after M1.

---

## 4. OPEN-B — T9/T10 real-CLI triggers (a question, not a contract change)

Two conformance rows have no real-CLI trigger. Quoting the suite's own cells:

- **T9 (timeout, exit 4):** "the real CLI has no test hook; candidate: reuse the engine's generated
  `SEC-timeout-1m-rows` fixture (FS-12) with `--timeout 2`. Needs M1-team confirmation that the apps
  lane may consume generated SEC fixtures — file the issue before swap day."
- **T10 (internal error, exit 5):** "no defined way to force exit 5 on the real binary; acceptable to
  leave real-CLI T10 untested and rely on the worker-side poison/hard-kill integration tests
  (`play-poison-message`)."

**T9 — what "consume the fixture" actually costs.** Checked against the tree, the ask is bigger than
reading a file:

- `spec/fixtures/SEC/timeout-1m-rows/` holds `README.md` and `gen.json` and **no `input.xlsx`** —
  FS-12's Fixtures section makes hostile inputs "generated at test run by
  `Rendlio.Harness.HostileFileFactory`". Its `gen.json` already specifies exactly what T9 wants:
  `shape: dense-rows`, 1,000,000 rows × 10 columns, `options.timeoutSeconds: 2`, expecting W8109 /
  `resource-limit` / exit 4.
- `HostileFileFactory` is **`internal static`** in `tests/Rendlio.Harness`, with no
  `InternalsVisibleTo`. So `apps/cli-conformance` cannot call it today at all.

Which makes the question a menu, and the lane would rather be told which item than guess:

1. Make the generator reachable — a small public generator surface, or `InternalsVisibleTo` for the
   conformance project. Cheapest for the apps lane; widens an engine test-infrastructure surface.
2. Let the apps lane read `gen.json` and implement `shape: dense-rows` itself. No engine change; a
   second implementation of a generator, which will drift.
3. Have the harness publish generated hostile inputs as a build artefact the conformance suite
   consumes. No shared code, no drift; costs a CI wiring step.
4. Rule the reuse out and leave real-CLI T9 untested, on the same grounds as T10.

**T10 — the ask is simply to ratify the row.** The lane's reading is that leaving real-CLI T10
untested is correct: exit 5 is by definition an unplanned code path, and a hook that forces one is a
production hook for a state that only exists when the engine is wrong. The worker-side
poison/hard-kill integration tests cover the consequence, which is the part that matters. Ratifying
this is a one-word answer, and having it written down stops it being re-litigated at swap day.

**A correction the lane owes, in the same column.** T8's real-CLI trigger cites "FS-12
`SEC-zip-bomb` fixture, once available from the engine repo's `spec/fixtures/SEC/`". There is no such
fixture: FS-12's table and `spec/fixtures/SEC/` carry **`ratio-bomb`** (W8004, exit 4),
**`entry-bomb`** (W8013, exit 4) and **`total-bomb`** (W8003, exit 4 — and per that table's note, the
one fixture whose claim the M1 part graph cannot reach). `ratio-bomb` is the closest match to T8's
"oversize / hostile (resource limit)" row. This is the apps lane's own file, so no ruling is needed —
but the correction should land with whatever answer T9 gets, and if the M1 team would rather T8 point
at `entry-bomb`, or at all three, say which.

---

## 5. What the M1 team is asked to return

Three answers. Each is a sentence; the edits are already written.

| Ask | Answer needed | If ruled, who applies what |
| --- | --- | --- |
| **§2 / OPEN-A** | Option A or Option B | Option A: the operator applies §2.6(a) in the ops repo; a follow-up work item in this lane applies §2.6(b) and (c) on the same day. Option B: an engine work item applies §2.4's list, and the lane changes nothing |
| **§3 / OPEN-C** | C1, C2, C3, or C1-plus-diagnose | An engine work item applies §3.3's FS-09 and FS-12 §16 text plus the behaviour; the lane then relaxes standing assertion 6's caveat |
| **§4 / OPEN-B** | One of the four T9 options; ratify or reject T10's exemption; optionally pick T8's fixture | The lane, in its own files, plus whatever the chosen T9 option needs from the engine repo |

Until all three land, the suite and the stub stay exactly as they are: the playground is the stub's
only consumer today, following FS-16's fixture keeps that consumer correct, and a lane that "fixed"
the conflict in code on either side would have made a normative ruling by commit. That is the thing
FS-00 §14 exists to prevent.

## 6. Filing note — the conformance suite's §4 keys

The work item that produced this RFC also asked for a one-line edit to
`apps/cli-conformance/CONFORMANCE.md` §4, adding this RFC's tracker key beside OPEN-A, OPEN-B and
OPEN-C. **That edit is in this commit.** The apps-lane scaffold (RE-235) has merged, so the file is
on `main` and in this tree, and the key could be applied directly instead of deferred. An earlier
draft of this section deferred it to a follow-up work item on the grounds that the file did not yet
exist; that reason expired when the scaffold landed, and the follow-up is retired.

The key sits in the table's `#` column rather than inside the issue cells, and that is deliberate:
§3.1 of this document quotes OPEN-C's issue text verbatim and §2.6 proposes replacement text for
OPEN-A's, so leaving those cells byte-identical is what keeps both this RFC's quotations and its
day-of edit exact. §2.6's resolved OPEN-A row carries the key forward for the same reason.

This branch changes nothing else under `apps/` — no stub, no suite expectation, no §2 row. T7 and
T12 still assert exit 2, which is FS-16's behaviour and stays until the M1 team rules.
