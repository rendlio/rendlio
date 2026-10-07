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
  [`docs/internal/oracle-probes/FS-01-open-1-6-7-9.md`](../../docs/internal/oracle-probes/FS-01-open-1-6-7-9.md)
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
| `SEC/ratio-bomb` | T2 — `sharedStrings.xml` at 1027:1, past the 1000:1 cap | **opens** |
| `SEC/cancel` | none; the host cancels the run mid-layout | **opens** |
| `SEC/sandbox-options` | T12, but in the *options*, not the bytes | **opens** |
| `SEC/duplicate-part` | T3 — a duplicated part name | **refuses** |
| `SEC/not-a-zip` | not a ZIP archive at all | **refuses** |

Four of the thirteen `SEC/` fixtures open cleanly, and two of them say so in their own READMEs
("The input carries no hostility at all, and that is the point"; "The other SEC fixtures are hostile
files. This one is not"). The ledger therefore does **not** carry a rule that a hostile fixture must
be refused, because that rule would reject the truth.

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

```json
{
  "path": "spec/fixtures/SEC/duplicate-part/input.xlsx",
  "sha256": "a9231c3f78952203893d9445de27a27ba2623e4fb16f0204144c1370e7235437",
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
the tree says it should. Six rows have carried it on this branch and **four still do**; two further
rows are in flight elsewhere and are dealt with below the table. Each names the work item that owns
the fix, by id:

| row | how it was found | now |
|---|---|---|
| `PARSE/defined-names-print` | the operator's 2026-10-07 report | open, `8dea97f7…` |
| `PARSE/workbook-sheets` | the same report | open, `8dea97f7…` |
| `STY/theme-tints` | the same report | open, `8dea97f7…` |
| `PARSE/cf-blocks-parse` | **this gate**, within hours of the fixture landing | open, `8dea97f7…` |
| `PARSE/detect-only-parts` | **this gate**, the day the fixture landed | closed by RE-155 → `refuses-by-design` |
| `PARSE/rich-text-escapes` | **this gate**, the day the fixture landed | closed by RE-155 → `opens` |

**Two more arrive with RE-30, and they name a work item that is closed.**
`STY/fonts-theme-scheme` and `STY/borders-all-styles` are not on this branch — they are new paths on
`wi/RE-30-cb54bcb6`, so they graft onto `main` with no conflict in the ledger and none in this file,
and nothing makes anybody look at them. Both rows carry
`remediation: 1d630c8208c840d7a20906b6c48da931`, which is RE-155 — **closed**. `XLV017` only checks
that the field is non-empty, so CI stays green while the contract stated in §2's `remediation` row —
*the id of the **open** work item that owns the fix* — is false.
`41a9d2edb7754ab792c4ad302c85fc06` was filed to own them and depends on RE-30. Whichever of the two
branches lands second repoints those rows at it and adds them to the table above; their causes are
already measured, so it is a mechanical job, not another bisect.

A row can only leave that verdict by the fixture being fixed, or by its README being amended to
declare the refusal on purpose — the probe driver cannot promote one on its own. RE-155 took one of
each: `rich-text-escapes`' theme part was schema-incomplete by accident and its bytes were fixed;
`detect-only-parts` turned out to be refused by five constructs it deliberately carries, so its
README now declares the refusal and the row was promoted by hand.

The bottom three rows were the mechanism paying for itself: each was a hand-authored package whose
own README called it an ordinary workbook and claimed no refusal, each landed on `main` while this
ledger was being built, and each reddened the gate the same day. Without it the next worker would
have built on them for weeks — which is the failure this whole file exists to prevent.

**What they had in common, and what they did not.** Every one is a generator-produced package, none
written by Excel — so a shared-scaffolding bug is the obvious first suspicion. As a blanket
explanation it does not survive a look at the tree: `PARSE/mc-alternatecontent` and
`PARSE/strict-namespace` come out of the same `tests/Rendlio.Ooxml.Tests/ParseFixtures.cs` over the
same `ZipBuilder.cs`, and desktop Excel opens both; the two RE-155 closed had causes with nothing in
common with each other. But the suspicion is not wrong either — it is aimed one layer too high. The
shared defect is **the theme helpers**, not the packaging: `ParseFixtures.RichTextTheme`,
`StyleFixtures.Theme` and `StyleFixtures.RecordsTheme` each emitted a theme part Excel will not
load, and `RecordsTheme`'s output is shared byte-for-byte by two fixtures, so a single helper put
two rows on the ledger. Hand-written DrawingML is where to look first; `ZipBuilder` is not.

**What RE-155 measured, for whoever takes the remaining rows.** Excel refuses a theme part that is
not schema-complete, and it refuses it for each omission independently: no `a:ea`/`a:cs` beside
`a:latin` in a font collection, and an `a:fmtScheme` that is either absent or present with its four
style lists under `CT_StyleMatrix`'s minimum of three entries each. The first two were the whole of
`rich-text-escapes`; the arity is the whole of `STY/theme-tints`.

Two cautions, both of them mistakes this work item made before it stopped making them. **A package
can hold several independent refusals at once** — `detect-only-parts` holds five,
`STY/fonts-theme-scheme` five, `STY/borders-all-styles` two — so correcting one suspect and seeing
the workbook still refuse says nothing about that suspect, and reading it as a disproof is how the
arity above spent a while recorded as "ruled out". Bisect one construct at a time, against a package
where every other known cause is already neutralised, and confirm each fix in both directions. And
**the theme part is not the discriminator it looks like**: grafting a known-good theme wholesale into
`STY/fonts-theme-scheme` still refuses. It correlates with the refusals because the newest fixtures
happen to carry one.

`PARSE/cf-blocks-parse` is the row still without a cause. Its theme has both omissions — but
supplying both, arity included, is **not** sufficient, measured on 16.0.20326, so it is refused by
something outside the theme part.

Full per-construct tables, the constructs that turned out **not** to be causes — the expensive half —
and the probe driver, retained this time:
[`docs/internal/oracle-probes/excel-refusals-style-fixtures.md`](../../docs/internal/oracle-probes/excel-refusals-style-fixtures.md).

---

## 4. Working with it

```bash
# The gate. Pure file checks, no Excel, any OS. CI runs this through `dotnet test rendlio.sln`.
dotnet run --project tools/fixture-verdicts -- check

# Refresh the ledger from local desktop Excel. Windows + a licensed Excel, dev/operator-run only.
dotnet run --project tools/fixture-verdicts -- probe
```

Full contract: [`tools/fixture-verdicts/README.md`](../../tools/fixture-verdicts/README.md).

### Landing a new workbook fixture

**A new workbook lands with its ledger row in the same PR.** Without one, `check` fails `XLV030` and
the build is red. The sequence:

1. Author the fixture as usual (`FS-00 §11`, `FEATURE-REGISTRY-TOOLING.md` §6.5).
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
