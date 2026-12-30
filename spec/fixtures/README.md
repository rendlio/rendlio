# `spec/fixtures/` — what a fixture input is, and what Excel does with it

> **Opening a `SEC/` fixture in Excel WILL show the "We found a problem with some content in
> 'input.xlsx'" repair prompt. That is the fixture working as designed.** Most of them are hostile
> containers whose whole purpose is to be refused. Before concluding that a fixture is broken, look
> it up in [`spec/excel-verdicts.json`](../excel-verdicts.json) — every committed workbook has a row
> there saying what Excel is expected to do with it and where that expectation is written down.

Layout, required files and the registry cross-checks are
[`docs/FEATURE-REGISTRY-TOOLING.md` §6.5](../../docs/FEATURE-REGISTRY-TOOLING.md) and
[FS-00 §11](../../docs/FS/FS-00-architecture.md). This file covers one thing those do not: whether a
fixture input is supposed to be a workbook desktop Excel can open.

---

## 1. Excel-openability is not a requirement — it is a declaration

A fixture input is **input**, not a specimen of good practice. Three kinds of fixture exist and only
the first is a valid workbook:

- **Excel-valid.** Ordinary well-formed workbooks. Most `PARSE/` and `STY/` fixtures.
- **Excel-refused by design.** The bytes are out of contract *on purpose*, because the thing being
  pinned is how a reader behaves when handed input Excel itself will not accept. `FS-01 OPEN-9`'s
  unordered `sheetData` is the clean example: the probe run in
  the unpublished oracle-probe record FS-01-open-1-6-7-9
  §6 established that Excel refuses those files outright, and Rendlio's decision to tolerate-and-warn
  (W1030) is only meaningful *because* it does.
- **Hostile.** Deliberate attack payloads implementing FS-12 §2's threat table.

Every one of them keeps the `input.xlsx` filename even when the content is deliberately malformed —
the filename is the input contract, not a validity claim (`FEATURE-REGISTRY-TOOLING.md` §6.5).

**So the rule is not "fixtures must open in Excel". The rule is:**

> Every committed workbook's expected Excel verdict is **declared**, **pinned to its bytes**, and
> **checked**, so an accidentally-invalid workbook cannot hide among the deliberately-invalid ones.

That is what the ledger and its gate are for. The failure mode they exist to prevent is not a repair
prompt — it is weeks of work built on a fixture nobody meant to author.

---

## 2. Hostile does **not** mean Excel refuses it

This is the counter-intuitive part, and getting it wrong is what makes people distrust the tree.

An FS-12 threat is aimed at a **reader's resource limits**, and a reader's limits are not a parser's
rules. A decompression bomb and a deeply-nested part are both perfectly well-formed OOXML. Desktop
Excel has no `RENDLIO_MAX_*` budget to breach, so it simply loads them:

| fixture | threat | desktop Excel |
|---|---|---|
| `SEC/deep-xml` | T6 — 200 nested elements past the 128 depth cap | **opens** |
| `SEC/cancel` | none; the host cancels the run mid-layout | **opens** |
| `SEC/sandbox-options` | T12, but in the *options*, not the bytes | **opens** |
| `SEC/duplicate-part` | T3 — a duplicated part name | **refuses** |
| `SEC/not-a-zip` | not a ZIP archive at all | **refuses** |
| `SEC/ratio-bomb` | T2 — `sharedStrings.xml` at 1027:1, past the 1000:1 cap | **refuses** — see below |

Three of the thirteen `SEC/` fixtures open cleanly, and two of them say so in their own READMEs
("The input carries no hostility at all, and that is the point"; "The other SEC fixtures are hostile
files. This one is not"). The ledger therefore does **not** carry a rule that a hostile fixture must
be refused, because that rule would reject the truth.

**And it does not carry the converse either.** `SEC/ratio-bomb` read `opens` until 2026-10-07 and
now reads `refuses-by-design`, which looks like the rule reasserting itself and is not. The move had
nothing to do with the threat: RE-194 found the bomb sitting in a part the package referenced
nowhere, so Rendlio never inflated it either (FS-12 §3.1, "'On demand' means reachable") and the
fixture had to declare it. Declared, Excel reads it — and the part is 4 MiB of one repeating byte,
which is not XML, so Excel refuses the package. It cannot be made XML and stay hostile: the
SpreadsheetML wrapper costs ~160 bytes of deflate and drops the part to 988:1, under the cap. The
lesson is the section's, stated the other way round: a payload aimed at a reader's *inflater* is
under no obligation to be a workbook, and `SEC/deep-xml` — well-formed, valid, hostile, `opens` —
is still the clearer example of the rule this section is named for.

What the ledger does carry is `unsafeToProbe`, which is a different question: *is handing these bytes
to Office automation a hazard to the machine doing the probing?* Today exactly one workbook earns it
— `SEC/billion-laughs`, whose nine nested entity declarations expand to ~3 GB. That row's verdict is
declared from its README and it is never opened. Everything else in the tree, hostile or not, is
handed to Excel on every probe run.

The flag protects a **row**, so it cannot protect a workbook that does not have one yet. Authoring a
new fixture of that class is the one case where the row comes before the probe run — see §4.

---

## 3. The ledger — `spec/excel-verdicts.json`

One row per committed workbook under `spec/` — fixtures **and** `spec/fuzz-seeds/`. It lives at the
`spec/` root rather than under `spec/fixtures/` because it covers both trees, beside
`spec/fuzz-crashes.json` and `spec/dependency-policy.json`.

**A fixture whose input is not a workbook owes no row, and that is not an exemption.** The ledger
answers one question — what desktop Excel does with these bytes — and for an `IR/` display list there
is no such question to ask: no version of Excel has an opinion about it. `FEATURE-REGISTRY-TOOLING.md` §6.5 is where a fixture's kind, and therefore whether it
carries an `input.xlsx` at all, is decided.

```json
{
  "path": "spec/fixtures/SEC/duplicate-part/input.xlsx",
  "sha256": "bfc63e7fecdab4fff93a99aa00fcca2ac87fdd96931a6f7e9c7d5e62d90cddac",
  "verdict": "refuses-by-design",
  "unsafeToProbe": false,
  "evidence": "spec/fixtures/SEC/duplicate-part/README.md §Intent — threat T3, expected W8006 / exit 3. ...",
  "excelBuild": "16.0.20326"
}
```

| field | meaning |
|---|---|
| `path` | Repo-relative, forward-slashed. The row's identity. Rows are in ordinal path order so a refresh is a one-line diff. |
| `sha256` | Of the committed bytes. **This is what pins the verdict to a file rather than to a filename.** |
| `verdict` | `opens`, `refuses-by-design`, or `refuses-undeclared`. |
| `unsafeToProbe` | Opening it risks the probing machine, so the probe skips it. §2. |
| `evidence` | The file *and section* a reviewer can read to see why this verdict is expected. Must contain a path; `"see README"` is rejected. |
| `excelBuild` | The Excel that produced the verdict. Required for `opens` and `refuses-undeclared` — both are observations, and no README can make a file loadable. Absent on a `refuses-by-design` row declared from its README alone. |
| `remediation` | Required on, and only on, `refuses-undeclared`: the **id** of the open work item that owns the fix (a title alone stops resolving the moment somebody edits it), and the title after it for a human. |

**`refuses-undeclared` is a defect, not a category.** It means Excel refuses the file and nothing in
the tree says it should. **Eight** rows have carried it; **all eight are now closed and none still
does.** Any row that carries it must name the work item that owns the fix, by id:

| row | how it was found | outcome |
|---|---|---|
| `PARSE/defined-names-print` | the operator's 2026-10-07 report | **fixed** by RE-141 → `opens` |
| `PARSE/workbook-sheets` | the same report | **declared** by RE-141 → `refuses-by-design` |
| `STY/theme-tints` | the same report | **fixed** by RE-141 → `opens` |
| `PARSE/cf-blocks-parse` | **this gate**, within hours of the fixture landing | closed by RE-168 → `opens` |
| `PARSE/detect-only-parts` | **this gate**, the day the fixture landed | closed by RE-155 → `refuses-by-design` |
| `PARSE/rich-text-escapes` | **this gate**, the day the fixture landed | closed by RE-155 → `opens` |
| `STY/fonts-theme-scheme` | **this gate**, the day the fixture landed | closed by RE-173 → `refuses-by-design` |
| `STY/borders-all-styles` | **this gate**, the day the fixture landed | closed by RE-173 → `opens` |

**A closed pointer is the failure mode `XLV017` cannot see.** The two `STY/` rows spent their whole
life on `refuses-undeclared` naming RE-155 in `remediation` — a work item that was closed — because
the gate only checks that the field is non-empty. So CI stayed green while the contract stated in
the `remediation` row above, *the id of the **open** work item that owns the fix*, was false. Both
rows left the verdict rather than being repointed, and RE-141's three left it too, so no row carries
the field today. What survives is the hole itself: `XLV017` has no access to the work-item store and
cannot check liveness at all. That is tracked in `b065614826b44d89be2f55e28537a5bb`, which proposes
the one thing the gate *can* check — that `remediation` starts with a 32-hex-digit id, catching the
title-only pointer the table above warns about.

Treat the table as a record of how each row was found, not as a running total: `dotnet run
--project tools/fixture-verdicts -- check` prints the live count, and that is the number to trust
if the two disagree.

**The count reaches zero here, later than planned.** RE-168 was filed as the work item that
would clear the last `refuses-undeclared` row, and against the tree it was filed on it would have:
the three `8dea97f7…` rows were expected to have merged first, and the two RE-30 rows were not yet
on `main`. Both assumptions moved — RE-30's ledger rows landed in `dc58b96` and `8dea97f7…` did not
merge before RE-173 — so clearing `cf-blocks-parse` left **five**: RE-173 then closed the two `STY/`
rows, and this work item closes the remaining three. The two assertions that would have reddened on
a zero count were retired anyway: `Every_undeclared_refusal_names_an_owner_and_is_probed` no longer
requires the set to be non-empty, and `Every_verdict_the_committed_ledger_records_is_still_reachable`
no longer requires this verdict to be reachable. Whoever does clear the last row should not have to
debug a red they did not cause, and the loader branch stays covered against a synthetic ledger in
`LedgerTests`, `ProbeResolutionTests` and `GateFailureTests`. **The count above is a hand-maintained
census** — nothing in CI asserts it, so a row cleared without editing this table leaves the paragraph
lying.

A row can only leave that verdict by the fixture being fixed, or by its README being amended to
declare the refusal on purpose — the probe driver cannot promote one on its own. RE-155 took one of
each: `rich-text-escapes`' theme part was schema-incomplete by accident and its bytes were fixed;
`detect-only-parts` turned out to be refused by five constructs it deliberately carries, so its
README now declares the refusal and the row was promoted by hand.

**Two rows have now left it, one by each exit.** `STY/fonts-theme-scheme` and
`STY/borders-all-styles` landed together, were caught by this gate the same day, and are worth
reading as a pair because the same diagnosis sent them opposite ways:

| row | exit | what it turned on |
|---|---|---|
| `STY/borders-all-styles` | **fixed** → `opens` | two accidents — an empty `a:fmtScheme` in the theme its generator writes, and one `border` stating its children out of `CT_Border`'s sequence. Neither was anything §6.6 asserts, so both could simply go. |
| `STY/fonts-theme-scheme` | **declared** → `refuses-by-design` | four `fonts/font` constructs Excel will not load that FS-01 §6.4 (OPEN-32) is precisely about. Correcting them would have deleted the fixture's own subject matter, so the refusal is declared in its README instead. |

So the question a `refuses-undeclared` row asks is not "is this workbook valid" but **"is the
invalid thing the point?"** — and it has to be asked construct by construct, because one package
answered it both ways. RE-141's three, reported by the operator rather than caught by the gate,
split the same way: `theme-tints` and `defined-names-print` fixed, `workbook-sheets` declared. Its
root causes are in
the unpublished oracle-probe record RE-141-fixture-refusals.

The five rows the gate found itself — `cf-blocks-parse`, `detect-only-parts`, `rich-text-escapes`
and the two `STY/` rows — were the mechanism paying for itself: each was a hand-authored package
whose own README called it an ordinary workbook and claimed no refusal, each landed on `main` while
this ledger was being built, and each reddened the gate the same day. Without it the next worker
would have built on them for weeks — which is the failure this whole file exists to prevent.

**What they had in common, and what they did not.** Every one is a generator-produced package, none
written by Excel — so a shared-scaffolding bug is the obvious first suspicion. As a blanket
explanation it does not survive a look at the tree: `PARSE/mc-alternatecontent` and
`PARSE/strict-namespace` come out of the same `tests/Rendlio.Ooxml.Tests/ParseFixtures.cs` over the
same `ZipBuilder.cs`, and desktop Excel opens both. But the suspicion is not wrong either — it is
aimed one layer too high, at the packaging rather than at the parts, and two *shared parts* each put
two rows on this ledger. The first is **the theme helpers**: `ParseFixtures.RichTextTheme`,
`StyleFixtures.Theme`, `StyleFixtures.RecordsTheme` and `ParseFixtures.ConditionalFormattingThemeXml`
each emitted a theme part Excel will not load, and `RecordsTheme`'s output is shared byte-for-byte by
two fixtures, so a single helper put two rows on the ledger — four helpers, five packages. The second
is **`ParseFixtures`' stub sheet**, invalid twice over and shared by `defined-names-print` and
`workbook-sheets`. Hand-written DrawingML and the shared part helpers are where to look first;
`ZipBuilder` is not.

**What RE-155 measured, for whoever takes the remaining rows.** Excel refuses a theme part that is
not schema-complete, and it refuses it for each omission independently: no `a:ea`/`a:cs` beside
`a:latin` in a font collection, and an `a:fmtScheme` that is either absent or present with its four
style lists under `CT_StyleMatrix`'s minimum of three entries each. The first two were the whole of
`rich-text-escapes`; the arity is the whole of `STY/theme-tints`, whose helper already writes
`a:ea`/`a:cs`. RE-168 met **both** omissions again in a fourth hand-written theme
(`ParseFixtures.ConditionalFormattingThemeXml`) and measured them one at a time, with the same
answer — so `RichTextTheme` and `ConditionalFormattingThemeXml` are two of two on the pair.

**Four of the tree's five hand-written themes were schema-incomplete, and the fifth corroborates
rather than contradicts.** `STY/theme-sysclr-no-lastclr`'s theme is hand-authored too, and it was
written complete on purpose — its README says the part "carries a full `a:clrScheme` +
`a:fontScheme` + `a:fmtScheme` so it is schema-plausible and Excel has no reason to repair it". It
has `a:ea`, `a:cs` and filled style lists, its baseline package opens, and that is precisely why
RE-155 could use it as the known-good control to graft against. So the pattern is not "hand-written
DrawingML is unlucky": it is that four helpers skipped the parts of the schema Rendlio never reads,
and the one that did not, did not refuse.

Two cautions, both of them mistakes this work item made before it stopped making them. **A package
can hold several independent refusals at once** — `detect-only-parts` holds five,
`STY/fonts-theme-scheme` held five and now declares the four that were its subject matter, and
`STY/borders-all-styles` held two and opens — so correcting one suspect and seeing the
workbook still refuse says nothing about that suspect, and reading it as a disproof is how the
arity above spent a while recorded as "ruled out". Bisect one construct at a time, against a package
where every other known cause is already neutralised, and confirm each fix in both directions. And
**the theme part is not the discriminator it looks like**: grafting a known-good theme wholesale into
`STY/fonts-theme-scheme` still refuses. It correlates with the refusals because the newest fixtures
happen to carry one.

`PARSE/cf-blocks-parse` was the row without a cause, and it turned out to be the worst case for the
first caution: **four** independent ones. Its theme carried both omissions above — which is why
supplying both and still being refused was, correctly, no evidence that the theme was innocent. The
other three were `cfRule/@dxfId` naming `dxf`s no part supplied (the package had no `xl/styles.xml`
at all), a `cellIs` rule stating no `@operator`, and an empty `x14:sparklineGroups`. Regenerated to
open, with no assertion of the fixture moved.

Full per-construct tables, the constructs that turned out **not** to be causes — the expensive half —
and the probe driver, retained this time:
the unpublished oracle-probe record excel-refusals-style-fixtures
for the four style-fixture rows, and
the unpublished oracle-probe record cf-blocks-parse-refusal
for `PARSE/cf-blocks-parse`, whose §5 also carries the leave-one-out that closes its count at four.
The style-fixtures record's §7 owner table is a snapshot of the run, like §2's verdicts: the two
RE-173 rows in it are resolved.

---

## 4. Working with it

```bash
# The gate. Pure file checks, no Excel, any OS. CI runs this through `dotnet test rendlio.sln`.
dotnet run --project tools/fixture-verdicts -- check

# Refresh the ledger from local desktop Excel. Windows + a licensed Excel, dev/operator-run only.
dotnet run --project tools/fixture-verdicts -- probe
```

Full contract: [`tools/fixture-verdicts/README.md`](../../tools/fixture-verdicts/README.md).

### A generated fixture is packed **stored**, never deflated

`ZipBuilder.BuildStored` — reached through `TestPackage.Of` and used by every generator that writes
into this tree — writes each entry with compression method 0. That is not a style preference; it is
what makes a committed fixture's bytes a function of its content.

`TestPackage.Of` takes **text parts only**, so a package that carries a binary part — a media entry
— calls `ZipBuilder.BuildStored` itself rather than `ZipBuilder.Build`, which deflates. That is the
one route by which a new fixture lands deflated without anyone deciding to deflate it, and it has
happened: `LAY/background-image` arrived that way with nine deflated entries and was caught by the
guard below, not by review.

Deflate output is a property of the runtime that produced it. Measured on this repository: the same
byte-identical 5 782-byte `xl/worksheets/sheet1.xml` compresses to 1 004 bytes under net10.0 and
1 003 under net8.0 at `CompressionLevel.SmallestSize`. A deflated fixture therefore has different
bytes depending on which target framework the developer happened to regenerate under — so the
`sha256` in the ledger, in the fixture's README and in any oracle-probe record goes stale on a
regeneration that changed nothing (`XLV032`), and the developer who "fixes" that by refreshing the
hashes reds the gate for everybody on the other runtime. Worse, a "the committed bytes still match
the generator" assertion in a multi-targeting test project becomes *unsatisfiable* rather than
merely failing.

`tools/fixture-verdicts.Tests/CommittedWorkbookCompressionTests` holds every committed workbook to
this, and names the exceptions: the forty-two workbooks **desktop Excel wrote** — the FS-06
OPEN-2 sweep's eight, FS-03 OPEN-1's eight under `LAY/mdw-probes/`, FS-04 §5.11's
`CF/expression-gantt` and `CF/defined-name-today`, FS-05's six M4 chart probes under `CHT/`, FS-05
Open 13's `CHT/chartex`, FS-05's seven M6 family probes under `CHT/`, FS-03 §8.1's
`LAY/hash-hinting-budget` (one of the six M4 probes committed a second time — same bytes, second
path), FS-11 §6's seven under `REC/format-eval-certify-*` and FS-03 §14.1's `IMG/picture-crop` and
`IMG/grouped-pictures` — the
eleven older packages no generator writes, and two entries whose compressed stream is the subject
of their fixture (`SEC/ratio-bomb`'s shared-string table and
`SEC/undecodable-deflate`'s worksheet). Storing costs file size — a stored package is its parts'
bytes plus the zip's own headers, several times what the same parts deflate to, in the ratio the
5 782-byte sheet above was measured at — and buys a hash that means something.

**An Excel save is not an exception to the rule; it is outside the defect the rule prevents.** The
rule exists because a *generator* that deflates makes its fixture's bytes a function of the .NET
runtime it ran on. No generator in this repository re-packs a workbook Excel wrote, so there is no
regeneration to disagree with. (A driver may take the user name and the folder out of a save before it
is committed, as the two `IMG/` ones do; every other part stays as Excel wrote it.) What such a workbook buys in exchange for the deflate is the only
thing it can: its own cached values. `CF/expression-gantt`'s helper block holds Excel's computed
`TRUE`/`FALSE` for every (rule, cell) pair its conditional-formatting rules cover, and that block is
the fixture's whole expectation — see its README under "Ground truth". A generated package cannot
carry one without this repository computing the values, which is the guess the whole mechanism exists
to forbid. The price is that re-authoring is **not idempotent**: an Excel save embeds the build, the
timestamp and the authoring identity, so the bytes move even when the workbook does not, and
`XLV032` is the correct answer to that rather than a nuisance.

### Landing a new workbook fixture

**A new workbook lands with its ledger row in the same PR.** Without one, `check` fails `XLV030` and
the build is red. The sequence:

1. Author the fixture as usual (`FS-00 §11`, `FEATURE-REGISTRY-TOOLING.md` §6.5), packed stored —
   see above.
2. Run `probe` on a Windows machine with Excel. It adds the row, records what Excel did, and writes a
   `TODO` evidence placeholder.

   > **If the fixture is a resource-exhaustion payload — a `SEC/` bomb of the `billion-laughs`
   > class — do not start with a plain sweep.** `unsafeToProbe` can only protect a row that already
   > exists, so a brand-new hazardous workbook is the one case the flag cannot guard: the sweep finds
   > it, has no row to consult, and hands it to Excel. Either write its row by hand with
   > `unsafeToProbe: true` before the first sweep, or probe it alone with
   > `--path spec/fixtures/SEC/…` and watch it.

3. Replace that placeholder with a real pointer, and say in the fixture's own README what Excel is
   expected to do with it and why. The gate rejects the placeholder (`XLV023`), so this step cannot
   be skipped.

   A workbook with a chart has one more thing to say. `ChartReferenceTests` in
   `tests/Rendlio.Ooxml.Tests` is red when a chart refers to a sheet that is not in the file, because
   Excel then shows `#REF!` or draws the cached values alone. Where that is the point of the fixture,
   its README says so in a line that begins with ``**Not in the file: `<the sheet>`.**`` and goes on
   with the reason.
4. If the verdict came out `refuses-undeclared` and that is *not* what you intended, the fixture is
   broken — fix the bytes. If it is what you intended, declare it in the README and change the row to
   `refuses-by-design`. Until one of those happens the gate also fails `XLV017`, because an
   undeclared refusal has to name the work item that owns fixing it — so if the fixture is staying
   broken for now, file that work item and put its id in `remediation`.

### Regenerating an existing fixture

Changing a workbook's bytes fails the gate with `XLV032`, naming both the recorded and the observed
hash. Re-run `probe` and commit the refreshed row. Do not hand-edit the hash: the point of the failure
is that a human confirms the verdict still holds, and on a `refuses-by-design` row only a human can.

### If you have no Windows machine with Excel

Say so in the PR and leave the row to the reviewer or the operator. `check` runs everywhere and will
keep the branch honest in the meantime. What must not happen is a hand-written verdict: a row nobody
observed is exactly the thing this mechanism exists to make impossible.
