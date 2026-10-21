# RFC-0002 — Addendum A2's product display name vs pinned strings: compat-report `engine.name` (schema `const`, FS-09 §2, FS-00 §2)

**Status: accepted 2026-10-18, and applied.** Ruled **A0** for §2, **B2** for §3, **skip** for §4.
**§6 records the ruling**, the fact §2.4 said this document could not supply, and which change
applied each edit. Every edit §2.7 and §3.4 write out is now in the tree.

**Read §2.1 and §3.1 as history.** They quote the two sites **as they stood when this was filed**,
which is what makes the conflict readable at all — so they no longer describe the tree. §6 states
what those sites say now. Nothing else in §§1–5 has been rewritten to match the ruling: the argument
is the record of how the question was priced, and re-pointing its quotations would leave a document
that argues against a schema it also quotes as already renamed.

**Filed by:** RE-537, 2026-10-18. Both sites were found by the `apps/` sample-gallery lane (RE-254)
while reading the artefacts its pipeline produces. Neither was that lane's to fix and neither was red
when this was filed.

**Decision owner:** §2 asks about an **envelope-core** field, so it belongs to the FS-09 owner:
FS-00 §14 makes the compat-report envelope core a family-shared contract and states that changing
one "requires a written RFC with cross-product impact review". §3 is withdrawn. §4 has
no owner, because it is not a contract. The FS-09 Owner cell reads `governed collectively per ops
IR-CHANGE-CONTROL.md` — they read `TBD (operator)` when this was filed and were filled by the same
change that applied the ruling (§6); FS-00 §14 closes by saying a collectively-owned row "does not
waive the RFC requirement" either, so the requirement stood throughout.

**That requirement is why this document is retained rather than withdrawn.** FS-00 §14 asks for a
*written RFC* before the compat-report envelope core moves, and `engine.name` has now moved. This is
that RFC: withdrawn, the applied change would stand on nothing, and an accepted decision recorded
only in a commit message is the thing §14 exists to prevent. It stays in `docs/rfc/` rather than
becoming an ADR for the reason §1 already gives, plus one the ruling added — see §6.4.

**Two asks and one question, independent of each other — all three answered on 2026-10-18:**

| § | Open row | Kind | What was asked | Ruled |
| --- | --- | --- | --- | --- |
| §2 | FS-09 OPEN-5 (resolved) | contract conflict — two committed texts disagree | Rule A0, A1, A2 or A3 | **A0** — rename the `const`, pre-freeze |
| §3 | FS-15 OPEN-7 (resolved) | contract conflict — the same shape, on a rendered string | Rule B1 or B2 | **B2** — §9 takes the rename |
| §4 | — | not a contract change | The stub's placeholder banner: sweep it, or skip it | **Skip** — the banner stays |

## 0. Scope — what this document does and does not do

It states one conflict that has two instances, quotes the texts on both sides, lists every
committed site that would have to move, prices the options against what is already built,
recommends one per instance, and writes out the replacement text so that the day a ruling lands the
edit is mechanical.

**As filed** it changed no contract and no behaviour: no schema edit, no engine code, no fixture, no
`spec/` entry, no normative FS sentence, no stub change. Three files moved with it, all bookkeeping:

- `docs/FS/FS-09-compat-report.md` — one row in §Open decisions (OPEN-5), citing this RFC.
- `tests/Rendlio.Report.Tests/Rfc0002ProductNamePinTests.cs` — new. It asserts that the sites
  quoted below still say what this document quotes them as saying, and that both Open rows still
  point here.

That is still the whole of *this document's* footprint — the contract itself was moved by the change
§6.2 names, not here. What §6 changed in these same three files is their tense: both Open rows are
struck and marked resolved, and the test now pins the ruled values instead of the pre-ruling ones.
**The ruling did change a contract**, and a reader who takes the paragraph above as "so nothing
moved" has read it as of the wrong date.

That test is the part worth arguing for, because a filed-and-parked note is exactly the kind of
thing that rots. It was a tripwire in two directions. Applying the rename to any of these sites
without a ruling reds it, and the failure message names this file rather than leaving the next
reader to reconstruct why a one-word edit broke a test. Applying the ruling *with* the ruling also
reds it — deliberately: §5 lists retiring this document among the day-of edits, and a test that had
to be touched anyway is a cheaper reminder than a document nobody re-reads.

**Both directions fired, in that order, and the second is why §6 exists.** The ruling landed in a
sibling change that moved every site correctly and touched neither this document nor the two Open
rows, so four of the seven facts reddened on the merge — not a defect, the reminder working as
designed. §6.3 says what the class pins now and why it was re-pointed rather than deleted.

## 1. Where this file lives

`docs/rfc/` and this file's shape are RFC-0001's. Its §1 argues the placement and the argument is
unchanged: `docs/FS/` is normative text and off-limits to a document that is asking rather than
deciding, and `docs/adr/` holds **decisions** — accepted, past tense, with a Consequences section —
policed by `AdrNumberingTests` for a `NNN-kebab-slug.md` numbering this would break. This is the
second file in the directory and keeps the first's four-digit numbering.

## 2. `engine.name` — Addendum A2 against the schema's `const`

### 2.1 The texts, quoted

> **Quoted as committed on 2026-10-18, before the ruling.** A0 was ruled and applied, so the schema,
> the constant, FS-09 §2's example and FS-00 §2's row now all read `Rendlio Sheets`. The values below
> are the conflicting pair as it stood — kept verbatim because the argument in §§2.2–2.6 is priced
> against them, and a quotation silently updated to the outcome would make that argument unreadable.
> §6.2 lists every site with its current value.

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

**The operator supplied it on 2026-10-18 and it is recorded in §6.1**, with the measurement it rests
on. Both facts came back the way A0 needs: still pre-freeze, and no consumer. Read §6.1 before
treating the applied rename as free — the answer is the load-bearing part of this whole document, and
it is the one line of it that was not knowable from the repo.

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

> **A0 was ruled, and all six edits below are in the tree** — including item 6, which §6.2 confirms
> by name because the paragraph after the list says a green engine-side run cannot. The list is kept
> in the future tense it was written in; §6.2 is the applied-state record.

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

§3 is withdrawn: the string it was about is not part of the product.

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

**Ruled 2026-10-18: skip.** The banner stays exactly as quoted above, and it is now a decision on the
record rather than a file nobody looked at. It is the one site in this document that did *not* move,
so the quotation above still matches `apps/stub-cli/Program.cs` — and the draft item that noticed the
same string is answered by this section rather than needing work of its own.

## 5. What was asked, and what happened on ruling day

> Ruling day was 2026-10-18, the day of filing. The table and the paragraph after it are kept as
> written — they are the specification §6 was measured against, and every row of them was carried
> out. §6 is what actually happened.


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

The paragraph that stood here said "until then nothing moves", and listed the schema's `const`,
FS-15 §9's string and the stub's banner as the things that would keep their values. Two of the three
moved on ruling day and the third was ruled to stay. What it also said is still exactly right and is
the reason this document existed: a lane that "fixed" either side in code would have made a normative
ruling by commit, on a published contract, in a one-word diff — which is the thing FS-00 §14 exists
to prevent. The ruling came from the operator, under §14, with the fact it turns on measured first.
That is the difference between what happened and what §2.2 warned against, and it is the whole of the
difference.

## 6. Resolution — ruled and applied, 2026-10-18

### 6.1 The fact the ruling turned on, and the risk that was taken with it

§2.6 makes A0 available **only while no consumer holds a `compat-report/v1` document**, and §2.4
calls that the one fact this document cannot supply. The operator supplied it on 2026-10-18, with the
measurement rather than an assurance:

- **`rendlio.com` has no `A` record.** Two independent resolvers (`1.1.1.1` and `8.8.8.8`), queried
  on 2026-10-18, returned SOA-only. So `https://rendlio.com/schemas/compat-report/v1.json` — the
  publication URL FS-09 §2 names, and the reason §2.2 calls this a validator constraint on a
  published document — **has never served the schema to anyone.**
- **Every validator that reads the file is in this repo**: `tests/Rendlio.Report.Tests`,
  `apps/cli-conformance`, and `apps/playground-samples`. There is no out-of-tree reader to break.
- **The one publishing lane ships no schema and no report.** `apps-publish.yml` builds and pushes the
  FS-16 worker image; nothing in it emits a `compat-report/v1` document to anywhere a third party
  could have stored one.

Together: **no consumer holds a `compat-report/v1` document.** And §2.4's first fact still held on the
day — M1 has not shipped, so FS-09 §2's "v1.0 frozen at M1" had not taken effect. A0 was therefore
applied inside the window §2.5 says it is available in, on both of the two counts that define it.

**What was taken, and taken knowingly.** §2.2's mechanism is unchanged by any of the above: the
`const` was rewritten **in place, at the same `$id`, with no version bump**, so a report emitted
before the edit does not validate against the schema it was emitted under. That break is real; what
makes it free is the absence of a holder, not the absence of the break. In-tree emissions are
regenerated from the tree and move with it. If a stored pre-rename report ever surfaces, this
paragraph is why it fails validation, and **A3 — the schema v2 §2.5 prices — is the remedy**; it is
reached by a new RFC citing this one, not by editing this document. Recording the assumption as
*taken* is the point of this subsection: a question that stops being asked because it was answered
looks identical, six months on, to one that stopped being asked because everyone forgot it.

### 6.2 The applied state — every site, with its value now

Applied by **RE-484**, the flagship rename (`5aabb98f` and `4c62ca47` on `main`), which moved all six
A0 sites and FS-15 §9 together in one change — the "one change, one day" §2.7 asks for. This document
and the two Open rows were not in that change, which is why they are settled here.

| Site | Value now | §2.7 item |
| --- | --- | --- |
| `schemas/compat-report.v1.schema.json` | `"name": { "const": "Rendlio Sheets" }` | 1 |
| `docs/FS/FS-09-compat-report.md` §2 example | `"engine": { "name": "Rendlio Sheets", …` | 2 |
| `docs/FS/FS-00-architecture.md` §2 naming table | **split in two** — `\| Brand / family umbrella \| **Rendlio** — never a product name on its own \|` and `\| Product (this engine) \| **Rendlio Sheets** \|` | 3 |
| `src/Rendlio.Report/CompatibilityReport.cs` | `EngineInfo.Name = "Rendlio Sheets"` | 4 |
| `apps/stub-cli/Program.cs` report literal | `name = "Rendlio Sheets"` | 5 |
| `apps/cli-conformance/…/SchemaValidatorSelfTests.cs` | needle `"\"name\": \"Rendlio Sheets\""` | 6 |
| `apps/stub-cli/Program.cs` banner | `RENDLIO EVALUATION … - STUB OUTPUT`, unchanged | §4 (skip) |

Two of those are worth more than a table row.

**Item 3 was not renamed but split**, which is more than §2.7 asked for and better than it: the row
that used to read `| Product / brand |` conflated the umbrella with the product, which is the
conflation this whole document is downstream of. `EngineInfo.Name`'s doc comment cites "FS-00 §2 and
the schema's `const`" as its two authorities, so the address of the first authority changed — the
lockstep now runs to the `| Product (this engine) |` row, and §6.3's pin follows it there.

**Item 6 went in, and it is the one that had to be checked by reading rather than by running.** The
paragraph under §2.7 says a green `rendlio.sln` and a clean `test-gate` prove nothing about it,
because `apps/cli-conformance` is in `apps/apps.sln` and is not among the assemblies
`spec/test-assemblies.json` floors. Confirmed by reading the file: the needle carries `Rendlio Sheets`
and RE-484 moved the row's label with it, so the case still describes what it does. Its own verdict
comes from a lane no engine-side gate runs — and it has since been taken, **before** the merge
rather than after: RE-484 ran `tools/linux-gate/linux-gate.ps1 apps` on Ubuntu and
`Rendlio.CliConformance.Tests` came back **83 passed, 0 failed** (with the Azurite-dependent rows of
other assemblies filtered out — they need an emulator the container has none of). So §2.7's warning
was answered by the local Linux leg, which is what that leg exists for; the `apps-ci` lane's verdict
after the merge is a confirmation rather than the first news.

### 6.3 What the pin class watches now

`tests/Rendlio.Report.Tests/Rfc0002ProductNamePinTests.cs` is **re-pointed, not deleted** — §5 allows
either. Deleted, it would have retired the only thing in the repo joining the schema `const` to
FS-00 §2's row and FS-09 §2's example; the ruling moved those sites but did not make them agree by
construction, and four of the six oracles this class reads are prose — FS-00, FS-09, FS-15 and this
document, the other two being the schema's JSON and the compiled constant. That is a **different six
from §2.7's**, where the split runs the other way: of the six A0 edits, two are prose (FS-09 §2's
example, FS-00 §2's row) and four are not. `Fs00PackagingIdentityTests` pins the same FS-00 row
against `Directory.Build.props` and the stamped assembly — a different oracle, and not this one.

It now pins the ruled values: the `const` as a literal, so a revert reds; `EngineInfo.Name`, FS-09 §2's
example and FS-00 §2's `| Product (this engine) |` row each against the `const`, so the sites can only
move together; and the FS-09 Open row still citing this file, now as a resolved row. It also pins
this document in two tenses — §2.1 must keep the **at-filing** values, because §§2.2–2.6 price the whole argument against them, and §6.2's
table must keep the **current** ones.

### 6.4 Why this stays here, and what would reopen it

It stays in `docs/rfc/`. §1's argument holds unchanged — `docs/adr/` is policed by
`AdrNumberingTests` for an `NNN-kebab-slug.md` numbering this filename would break — and the ruling
added a second reason: **FS-00 §14 requires "a written RFC" for this contract class, by that word.**
The artefact authorising an applied envelope-core change should be findable under the name the rule
uses, and both FS Open rows cite this path. Converting it would dangle two citations and rename a
decision record to satisfy a numbering test.

**Nothing reopens this document.** All three asks are answered, both Open rows are struck, and the
sites agree. A future change to `engine.name` — including A3, if §6.1's assumption turns out to have
been wrong — is a new RFC that cites this one for the history and for the fact the first ruling
rested on.
