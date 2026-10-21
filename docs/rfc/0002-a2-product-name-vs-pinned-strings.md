# RFC-0002 — Addendum A2's product display name vs pinned strings: compat-report `engine.name` (schema `const`, FS-09 §2, FS-00 §2)

**Status:** proposed. No ruling yet, and **nothing in this document has been applied** — not in the
schema, not in the engine, not in a normative FS sentence, not in the stub.

**Filed by:** RE-537, 2026-10-18. Both sites were found by the `apps/` sample-gallery lane (RE-254)
while reading the artefacts its pipeline produces. Neither is that lane's to fix and neither is red
today.

**Decision owner:** §2 asks about an **envelope-core** field, so it belongs to the FS-09 owner:
FS-00 §14 makes the compat-report envelope core a family-shared contract and states that changing
one "requires a written RFC with cross-product impact review". §3 belongs to the FS-15 owner. Both
Owner cells still read `TBD (operator)`; RFC-0001 records the same situation and records that an
unfilled cell does not waive the requirement. §4 has no owner, because it is not a contract.

**Two asks and one question, independent of each other:**

| § | Open row | Kind | What is asked |
| --- | --- | --- | --- |
| §2 | FS-09 OPEN-5 | contract conflict — two committed texts disagree | Rule A0, A1, A2 or A3 |
| §3 | FS-15 OPEN-7 | contract conflict — the same shape, on a rendered string | Rule B1 or B2 |
| §4 | — | not a contract change | The stub's placeholder banner: sweep it, or skip it |

## 0. Scope — what this document does and does not do

It states one conflict that has two instances, quotes the texts on both sides, lists every
committed site that would have to move, prices the options against what is already built,
recommends one per instance, and writes out the replacement text so that the day a ruling lands the
edit is mechanical.

It changes no contract and no behaviour: no schema edit, no engine code, no fixture, no `spec/`
entry, no normative FS sentence, no stub change. Three files move with it, all bookkeeping:

- `docs/FS/FS-09-compat-report.md` — one row in §Open decisions (OPEN-5), citing this RFC.
- `tests/Rendlio.Report.Tests/Rfc0002ProductNamePinTests.cs` — new. It asserts that the sites
  quoted below still say what this document quotes them as saying, and that both Open rows still
  point here.

That test is the part worth arguing for, because a filed-and-parked note is exactly the kind of
thing that rots. It is a tripwire in two directions. Applying the rename to any of these sites
without a ruling reds it, and the failure message names this file rather than leaving the next
reader to reconstruct why a one-word edit broke a test. Applying the ruling *with* the ruling also
reds it — deliberately: §5 lists retiring this document among the day-of edits, and a test that had
to be touched anyway is a cheaper reminder than a document nobody re-reads.

## 1. Where this file lives

`docs/rfc/` and this file's shape are RFC-0001's. Its §1 argues the placement and the argument is
unchanged: `docs/FS/` is normative text and off-limits to a document that is asking rather than
deciding, and `docs/adr/` holds **decisions** — accepted, past tense, with a Consequences section —
policed by `AdrNumberingTests` for a `NNN-kebab-slug.md` numbering this would break. This is the
second file in the directory and keeps the first's four-digit numbering.

## 2. `engine.name` — Addendum A2 against the schema's `const`

### 2.1 The texts, quoted

URS Addendum A2 lives in the ops repo, so it is reproduced verbatim rather than linked — this
document has to be readable by someone holding only the engine repo. Its renamed-surfaces list
reads:

> Product display name: **Rendlio Sheets** (README, user emails, engine warning prose,
> compat-report `engine.name`, PDF Producer/Creator metadata, release titles).

Against it, `schemas/compat-report.v1.schema.json`:

```json
"engine": {
  "type": "object",
  "required": ["name", "version", "releaseDate"],
  "additionalProperties": false,
  "properties": {
    "name": { "const": "Rendlio" },
```

FS-09 §2's example, which is the same value in prose:

```jsonc
"engine": { "name": "Rendlio", "version": "0.3.1", "releaseDate": "2026-10-01" },
```

FS-00 §2's naming table, `| Product / brand | **Rendlio** |`, which is what the constant cites as
its authority — `src/Rendlio.Report/CompatibilityReport.cs`:

```csharp
/// <summary>The product name. Fixed by FS-00 §2 and by the schema's <c>const</c>.</summary>
public const string Name = "Rendlio";
```

A2 renames the field. The schema forbids the renamed value. Both documents are committed, neither
is marked provisional, and the engine cannot satisfy both.

### 2.2 Why this row is not the rename sweep's to do

The project instructions say a dedicated change sweeps the repo and that no other lane should start
its own rename. That is right for every other row of FS-00 §2. The NuGet ids, the Docker image and
are **strings**, and a sweep can rewrite a string.

This row is not a string. It is a **validator constraint on a published document**, at a `$id` URL
the site serves verbatim, and it is what third parties check their stored reports against. Rewriting
`const: "Rendlio"` in place changes what `compat-report/v1` *means* without changing its version:
every report emitted before the edit stops validating against the schema it was emitted under. A
sweep that treated this row like the others would ship a silent v1 break in a one-word diff.

Such a row takes an operator ruling rather than a sweeper's judgement. This asks for one.

### 2.3 What is built on the current value

| Site | What it does with the value |
| --- | --- |
| `src/Rendlio.Report/CompatibilityReport.cs` | `EngineInfo.Name` — the one constant |
| `src/Rendlio.Report/CompatibilityReportSerializer.cs` | `writer.WriteString("name", EngineInfo.Name)` — the one emission site |
| `tests/Rendlio.Report.Tests` | `SchemaConformanceTests`, `ValidatorSelfTests` — built reports validated against the committed schema |
| `apps/cli-conformance` | validates the stub's `report.json`, and at swap day the real CLI's, against the same file — **and holds its own copy of the literal**: `SchemaValidatorSelfTests`' `const on engine.name` row mutates the needle `"name": "Rendlio"` out of the real report to prove the validator rejects a wrong name (§2.7 item 6) |
| `apps/stub-cli/Program.cs` | writes `["engine"] = new { name = "Rendlio", … }` so its report validates |

Nothing reads the value and branches on it, and no fixture golden contains it. In code the rename is
one constant. The whole cost is contractual, and §2.4 is where it sits.

### 2.4 The fact each option turns on, and the one this document cannot supply

Two facts decide this, and only the first is in the repo.

**The freeze has not happened.** FS-09 §2 closes: "v1.0 frozen at M1." M1 is the milestone that
builds the engine — `F-PARSE-report-emit` and `F-PARSE-diagnose` are both M1 in §Feature registry
entries, and `apps/stub-cli` exists, in its own first line, as a "stand-in for the Rendlio CLI while
M1 builds the real engine". So the sentence that makes a `const` edit a major-version event is
written in the future tense, and it is still in the future.

**Whether anything has consumed v1 is an ops fact, not a repo fact.** FS-09 §2 says the schema is
published at `https://rendlio.com/schemas/compat-report/v1.json`; whether that URL serves today, and
whether any consumer has stored a report against it, is knowable only to the operator. A pre-freeze
schema with no consumers can be corrected for free. A published one cannot, freeze or no freeze.
That single question is why this is an RFC and not an edit.

A third consideration bears on A1 specifically and is worth stating before the options, because it
is the argument against the status quo rather than for a particular replacement. **`engine.name` is
the report's only product discriminator.** FS-09 §2.1 promises that a future engine publishes a
sibling schema reusing the envelope core, and says of this field: "The `engine` field identifies the
product and version emitting the report." A report instance carries thirteen top-level members and
none of the other twelve names a product — `schemaVersion` matches `^1\.[0-9]+$`, and the instance
carries no `$schema` pointer back to the schema that validated it, because `additionalProperties` is
`false` and `$schema` is not among the properties. If both this engine's and a sibling's reports
carry `"Rendlio"`, the field identifies the family and nothing else, and §2.1's sentence stops being
true on the day it is supposed to start mattering.

### 2.5 The options

**A0 — rename the `const` to `"Rendlio Sheets"` now, before the freeze.** Follows A2 literally.
Costs one constant, one `const` in the schema, FS-09 §2's example line, FS-00 §2's table row, the
stub's report literal and the conformance suite's own copy of it — six edits, no fixture regold, no
version bump, because v1.0 has not frozen. Keeps §2.1's identification promise true when a sibling ships. **Only available while no
consumer holds a v1 report**, which is the fact this document cannot check.

**A1 — v1 keeps `const: "Rendlio"`; A2's `engine.name` entry is the stale line.** Costs nothing
today and is defensible on its own terms: A2 is consistent elsewhere in keeping *machine* tokens off
the display name — the machine product id is `sheets`, the namespaces stay
`Rendlio.*`, the env prefix stays `RENDLIO_`, and the CLI binary stays `rendlio`. On that reading
`engine.name` is a machine token that A2's display-name list should not have collected. The price is
§2.4's last paragraph: a sibling engine then needs a value that is not `"Rendlio"` anyway, so the
question returns at M-whenever with a frozen schema in the way. If A1 is ruled, rule it explicitly
and strike `engine.name` from A2's list, so the next reader does not re-file this.

**A2 — `enum: ["Rendlio", "Rendlio Sheets"]` for the transition.** Weakest of the four. There is no
transition to bridge: nothing has emitted `"Rendlio Sheets"` and nothing can until a ruling lets it,
so the enum would be admitting a value no build produces. It also costs consumers the thing a
`const` gives them — a report's producer is no longer readable as one comparison — and it sits
against the strict-schema style the rest of the file keeps (`additionalProperties: false`
throughout, closed `enum`s for `mode` and `result.status`).

**A3 — a schema v2.** The correct answer if and only if v1 is already in a consumer's hands. Costs a
new `$id` URL, `schemas/compat-report.v2.schema.json`, the `schemaVersion` pattern, both validator
suites, the conformance suite, and a published-deprecation story — a major version spent on one
string. Worth it to avoid breaking a real consumer, not worth it otherwise.

### 2.6 Recommendation — A0 if v1 has no consumer, A1 if it has

Not a hedge: it is one question with a fact-dependent answer, and the fact is one the operator can
check in a minute and this document cannot check at all.

If no consumer holds a `compat-report/v1` document, A0 — apply A2 as written, before the freeze
makes it expensive. It costs six edits and closes the question permanently.

If one does, A1 — keep `const: "Rendlio"`, strike `engine.name` from A2's renamed list, and record
in FS-09 §2.1 that the field carries the family brand deliberately, so that the sibling-schema
question is answered ahead of time rather than rediscovered. A3 is reserved for the case where a
consumer exists *and* the operator judges the identification problem in §2.4 worth a major bump; it
should not be chosen to be tidy.

### 2.7 Exact proposed text

**If A0 is ruled** — six edits, in one change, on one day:

1. `schemas/compat-report.v1.schema.json`: `"name": { "const": "Rendlio" }` → `"name": { "const": "Rendlio Sheets" }`.
2. `docs/FS/FS-09-compat-report.md` §2 example: `"engine": { "name": "Rendlio", …` → `"engine": { "name": "Rendlio Sheets", …`.
3. `docs/FS/FS-00-architecture.md` §2: the `| Product / brand |` row, which is the rename sweep's row and should move with the sweep rather than here — this RFC only records that the constant's doc comment cites it.
4. `src/Rendlio.Report/CompatibilityReport.cs`: `public const string Name = "Rendlio";` → `"Rendlio Sheets"`.
5. `apps/stub-cli/Program.cs`: `new { name = "Rendlio", …` → `new { name = "Rendlio Sheets", …`, so the stub's own report still validates.
6. `apps/cli-conformance/Rendlio.CliConformance.Tests/SchemaValidatorSelfTests.cs`: the `const on engine.name` row's needle, `"name": "Rendlio"` → `"name": "Rendlio Sheets"`.

**Item 6 is the one no engine-side gate will catch, so apply it in the same commit and do not
trust a green run to tell you whether you did.** `apps/cli-conformance` is in `apps/apps.sln`, not
in `rendlio.sln`, and it is not among the twenty-six assemblies `spec/test-assemblies.json` floors —
so `dotnet test rendlio.sln` and `test-gate check` both come back clean with item 6 undone. What it
does when undone is fail *during theory-data enumeration* rather than inside a test body: the row
mutates its needle out of the real report to prove the validator rejects a wrong name, and `Replace`
asserts the needle was found first ("so this mutation would be a no-op and the case would prove
nothing"). After item 5 the needle `"name": "Rendlio"` — closing quote included — no longer occurs.
The break then surfaces only in the Linux-only `apps-ci` lane, after the merge. That is the class of
failure the platform-sensitivity rule exists for, arriving by a different route: not an API that
behaves differently per OS, but a lane no local gate runs at all.

Item 6 is named in prose rather than pinned by a test for the same reason §4's stub banner is: it is
the apps lane's file and this repo's suites scan no lane tree. The mechanism is spelled out above so
that a reader who finds the row restructured can still tell what the edit was for.

**If A1 is ruled**, the schema and the code do not move, and A2's list loses four words:

> Product display name: **Rendlio Sheets** (README, user emails, engine warning prose, PDF
> text, PDF Producer/Creator metadata, release titles).

and FS-09 §2.1's identification sentence gains its reason:

> The `engine` field identifies the product and version emitting the report. Its `name` is the
> family brand `Rendlio`, not a product display name: a sibling engine's report is told apart by the
> schema it validates against, and the value is a machine token in the same sense as the `sheets`
> product id and the `RENDLIO_` variable prefix.

That second sentence is the part A1 must not skip. Without it the row is a decision nobody wrote
down, and the next reader of A2's list re-files this RFC.

## 3. Withdrawn

### 3.1 The texts

A2's list, quoted in §2.1, names **watermark text**. FS-15 §9 item 1 pins it:

> 1. Text: exactly `Rendlio Evaluation — rendlio.com` (em dash U+2014). Never localized.

`Rendlio Evaluation — rendlio.com` occurs exactly once as a *normative pin*, in that line. The other
copies in the tree are this document's quotation above, FS-15 §17 OPEN-7's, and
`Rfc0002ProductNamePinTests.PinnedWatermarkText` — all three are §5's day-of edits, none of them
states the rule. Nothing implements
it: no `src/` file mentions the string, §9's `FillPath` step is unbuilt, and the `LIC/` fixture area
does not exist under `spec/fixtures/`. The whole of this instance is one line of an FS module.

### 3.2 The options

**B1 — §9's text stays as pinned.** Reading: the watermark names the brand and the domain, and
`rendlio.com` beside `Rendlio` is a matched pair that `Rendlio Sheets Evaluation — rendlio.com` un-matches.

**B2 — §9's text becomes `Rendlio Sheets Evaluation — rendlio.com`.** Reading: A2 names watermark
text without qualification, and this is the plainest case on its list — a human-readable string
rendered onto the customer's own output, which is exactly the audience a display name is for.

### 3.3 Recommendation — B2, and there is a deadline on it

B2, for three reasons and one date.

A2 names watermark text explicitly; §2.1's reading that A2's list over-collects *machine* tokens
does not reach this one, because nothing about a 48pt magenta-red diagonal is machine-facing.

It is free today. One line of FS-15, no code, no fixture, no schema.

It stops being free at a knowable moment. FS-15 §17 OPEN-5 defers "Exact Carlito watermark golden
geometry" with the discovery task "Build `LIC/watermark-evaluation` fixture, render, verify visually
at 45°, freeze expected.ir.json as golden". The watermark is shaped text converted to a single
outline path, and §9's scale factor `s` divides by the shaped advance width `W` — so the golden's
every coordinate is a function of the string. Freeze the golden on `Rendlio Evaluation` and B2 costs
a regold; rule it before, and it costs a line. **This ruling is due before `LIC/watermark-evaluation`
is authored**, and that is what OPEN-7's discovery-task cell records.

The `rendlio.com` objection under B1 is real but small, and it points at a different edit if it is
felt: the domain is family-scoped and stays either way (FS-00 §2), so a matched pair would be
`Rendlio Sheets Evaluation — rendlio.com/sheets` — worth naming, not worth blocking on.

### 3.4 Exact proposed text

**If B2 is ruled**, FS-15 §9 item 1 becomes:

> 1. Text: exactly `Rendlio Sheets Evaluation — rendlio.com` (em dash U+2014). Never localized.

and nothing else in §9 moves: the shaping, the scale factor and the transform are all stated in
terms of the shaped path, so a longer string changes `W`, which `s` already divides by.

**If B1 is ruled**, FS-15 §9 does not move and A2's list loses two words, exactly as A1 does in
§2.7 — with the reason recorded in §9 rather than left implicit.

## 4. The stub's placeholder banner (a question, not a contract change)

`apps/stub-cli/Program.cs`, in `BuildPdf`, writes one banner into every placeholder PDF it emits:

```csharp
string text = $"BT /F1 18 Tf 72 780 Td (RENDLIO EVALUATION{(pdfa ? " PDF/A-REQUESTED" : "")} - STUB OUTPUT) Tj ET";
```

It is not a product watermark and does not claim to be — the stub's own comment calls it "a fixed
watermark-style banner", and the one beside it says the output is "a placeholder document, honest to
the byte about being one". No test asserts the string. The stub dies at swap day and nothing ships
it. It is on this list only because it is currently the visible text of every artefact the
sample-gallery pipeline produces, which is how it was noticed at all.

**Recommendation: skip it.** A2's list does not reach it as a product string, because it is not
it reaches it, if at all, as ordinary product prose, and the rename sweep can decide that on its own
terms. There is also a small argument against sweeping it: rewriting it to
`RENDLIO SHEETS EVALUATION` dresses a placeholder up as product output, which is a nudge in the
wrong direction for a binary whose stated virtue is being honest about being a stub. If it is swept anyway, `RENDLIO SHEETS - STUB OUTPUT`
drops the misleading word rather than adding to it.

Either way it is a deliberate call rather than an oversight, which is all this section asks for.

## 5. What is asked, and what happens on ruling day

| Ask | Answer needed | If ruled, who applies what |
| --- | --- | --- |
| **§2 / FS-09 OPEN-5** | A0, A1, A2 or A3 — and the fact it turns on: does any consumer hold a `compat-report/v1` document? | A0: §2.7's six edits, one change, one day — item 6 sits in a lane no engine-side gate runs, so a green `rendlio.sln` run does not mean it is done. A1: the operator strikes `engine.name` from A2's list in the ops repo and a follow-up applies §2.7's FS-09 §2.1 sentence. A3: its own change, with a deprecation story |
| **§3** | withdrawn — see §3 | — |
| **§4** | Sweep or skip | The rename change, in `apps/stub-cli/Program.cs`, or nobody |

Whichever way each is ruled, §0's three files move back and this document goes with them: FS-09's
OPEN-5 row and FS-15's OPEN-7
row are struck through and marked resolved in the style FS-15 §17 already uses for its OPEN-1 and
OPEN-2, this document's Status line becomes the ruling, and
`tests/Rendlio.Report.Tests/Rfc0002ProductNamePinTests.cs` is deleted or re-pointed at the new
values in the same change. It reds if it is not, which is the point of it.

Until then nothing moves. The schema keeps `const: "Rendlio"`, FS-15 §9 keeps its pinned string, the
stub keeps its banner, and A2's list keeps both entries. A lane that "fixed" either side in code
would have made a normative ruling by commit, on a published contract, in a one-word diff — which is
the thing FS-00 §14 exists to prevent.
