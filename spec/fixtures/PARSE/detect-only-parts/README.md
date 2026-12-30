# PARSE/detect-only-parts

**Exercises:** FS-01 §2.2 (the detect-only part table), §4.8 (hyperlinks) and §4.9 (the
detect-only content rules) — every construct in those three sections whose compat status is
`skipped`.

**Registered under:** `F-PARSE-macros`, `F-PARSE-external-links-detect`,
`F-PARSE-external-links-refresh`, `F-PARSE-pivot-refresh`, `F-PARSE-data-validation`,
`F-PARSE-hyperlinks`, `F-PARSE-phonetic` (all FS-01). The run also records
`F-LAY-comments-print` `skipped` — FS-03 owns that id, and FS-01 §4.9 names it as *the* comments
feature, so the detection rides on it rather than on a second id minted for the same construct
(FS-01 **OPEN-25**). That entry is asserted here but the id is not re-listed against this
fixture, because comment *printing* is FS-03's front to cover.

## Intent

One macro-enabled workbook (`.xlsm` main part content type) carrying every §2.2 part family and
every §4.9 content rule that FS-01 reports as `skipped`, so a reader cannot pass this fixture by
implementing four of the five warning families.

**Deliberately absent:** anything that reports `unsupported`. No table part, no embedded object,
no `c/@ph`, no chartsheet. That is what lets the fixture's headline assertion be the FS-09 §4
ladder's **exit 1** — one `unsupported` occurrence anywhere would make it exit 2 and the claim
would say nothing. The `unsupported` rows of the same tables are covered by targeted tests
(`DetectOnlyPartsTests`, `DetectOnlyContentTests`, `UnrenderedSheetsTests`), each of which can
hold one construct without disturbing this one.

### Parts (§2.2)

| part | relationship type | warning | status |
|---|---|---|---|
| `xl/vbaProject.bin` | `…microsoft.com/office/2006/relationships/vbaProject` | W1010 warn | `F-PARSE-macros` skipped |
| `xl/externalLinks/externalLink1.xml` | `externalLink` | W1011 warn | `F-PARSE-external-links-detect` + `F-PARSE-external-links-refresh` skipped |
| `xl/connections.xml` | `connections` | **none** | `F-PARSE-pivot-refresh` skipped |
| `xl/pivotCache/pivotCacheDefinition1.xml` | `pivotCacheDefinition` | **none** | `F-PARSE-pivot-refresh` skipped |
| `customXml/item1.xml` | `customXml` (package rels) | **none** | `F-PARSE-pivot-refresh` skipped |
| `xl/comments1.xml` | `comments` | W1013 info | `F-LAY-comments-print` skipped |
| `xl/threadedComments/threadedComment1.xml` | `…microsoft.com/office/2017/10/relationships/threadedComment` | W1013 info | `F-LAY-comments-print` skipped |
| `xl/drawings/vmlDrawing1.vml` | `vmlDrawing` | W1013 info | `F-LAY-comments-print` skipped |
| `xl/calcChain.xml` | `calcChain` | **none** | **none** |

W1010, W1011 and W1013 each fire **once** however many parts provoke them: their FS-01 templates
carry no placeholder, so a second emission would be the same sentence twice, and the feature
entry's `count` and `locations` carry the multiplicity instead.

**W1012 fired three times here until 2026-11-27 (RE-1148) and now fires none.** §2.2 makes the
three parts an occurrence and nothing else: "{kind} present; ignored." named a part that is on no
path to a printed page, so the sentence charged an exit 1 the file had not earned, and the
`F-PARSE-pivot-refresh` entry already carried the same three part names in its `locations`. The
code stays allocated and its `{kind}` vocabulary stays defined (FS-01 **OPEN-26** (b)); nothing
composes it. `The_three_ignored_parts_name_themselves_in_one_occurrence_and_say_nothing` is where
that is pinned, and it asserts the three part names so the record cannot shrink with the
sentence.

Every one of these parts is a stub — a root element and nothing else. §2.2 says they are never
followed, so a fixture whose assertions depended on their content would be asserting against a
reader that must not exist. `vbaProject.bin` is the eight-byte `[MS-CFB]` signature and nothing
more: FS-01 §1.2 rule 3 keeps its bytes out of memory entirely.

### Content (§4.8, §4.9)

The sheet `Detect` carries, in schema order:

- `cols/col/@phonetic="1"` — phonetic markup **present**. §4.9 escalates on "a flag set on a
  rendered cell", and a column default is not a cell, so this stays **W1025 info** +
  `F-PARSE-phonetic` skipped. No `c/@ph` appears anywhere, deliberately: one would take the file
  to exit 2.
- `sheetProtection` — **W1027 info**, and no feature occurrence. FS-01 registers no protection
  feature id, and §7's list of `skipped` detections is a status policy rather than a list of
  things owed an occurrence (`calcChain` is in that same list and §2.2 makes it silent outright).
  FS-01 **OPEN-25**.
- `autoFilter` with a `filterColumn`/`filters`/`filter` subtree — §4.9's "ignored silently".
  The subtree is there so the silence is testable: a pass that walked into the element instead of
  consuming it would have children to misread.
- Three `dataValidation` rules — one `F-PARSE-data-validation` `skipped` occurrence per rule and
  **no warning**. The third omits `@sqref` (which the schema requires), so its report location
  falls back to the sheet. W1015 quoted the count here until 2026-11-27 (RE-1148); §4.9 now makes
  each rule an occurrence and nothing else, because a validated cell prints exactly as an
  unvalidated one and the count is the occurrence's `count`.
- Three `hyperlink` elements — one external (through the sheet's rels, `TargetMode="External"`),
  one internal (`@location`), and one whose `@ref` is `1:3`, a row range rather than an
  `ST_Ref`. The third is **dropped from the model with W1016** — quoted and located exactly
  as `WorksheetReader.ReadCell` raises that code — and is an `F-PARSE-hyperlinks` occurrence: it is in
  the file and is no link anywhere (FS-01 **OPEN-27 (a)**). The other two are in the model and not in
  this report, because the layout says what becomes of them (FS-03 §15, fixture `LAY/links`). The neighbouring shapes OPEN-27 covers — a `hyperlink` with no `@ref`
  at all, and one whose `@r:id` is dangling or non-external — are not in this fixture: each is
  schema-invalid or broken markup that belongs in a targeted test rather than in a workbook whose
  job is to look like a real one. `DetectOnlyContentTests` holds them.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by
`ParseFixtures.Build("PARSE/detect-only-parts")` in `tests/Rendlio.Ooxml.Tests/ParseFixtures.cs`.
Fifteen entries — `[Content_Types].xml`, `_rels/.rels`, `customXml/item1.xml`,
`xl/workbook.xml`, `xl/_rels/workbook.xml.rels`, `xl/worksheets/sheet1.xml`,
`xl/worksheets/_rels/sheet1.xml.rels`, `xl/vbaProject.bin`, `xl/comments1.xml`,
`xl/threadedComments/threadedComment1.xml`, `xl/externalLinks/externalLink1.xml`,
`xl/connections.xml`, `xl/pivotCache/pivotCacheDefinition1.xml`, `xl/calcChain.xml`,
`xl/drawings/vmlDrawing1.vml` — written in a fixed order with every entry timestamped
1980-01-01, so repacking twice yields identical bytes;
`ParseFixtureTests.The_committed_fixture_still_matches_its_generator` compares the committed
bytes against the generator on every run. 4.5 KB — well inside the 200 KB limit.

The external hyperlink points at `https://example.invalid/handbook`. A `.invalid` host
(RFC 2606 §2) is guaranteed never to resolve, so the fixture cannot become a network dependency
even by accident; FS-01 §7 forbids the engine from dereferencing it in any case.

**No expectation here is measured from Excel.** Every value asserted below is stated by FS-01 or
by the package's own markup. The three readings FS-01 does not state are recorded as **OPEN-25**
(which feature id carries the comments row's status, and whether protection owes an occurrence),
**OPEN-26** (the `{name}` and `{kind}` vocabularies) and **OPEN-27** (a `hyperlink/@ref` that
names no rectangle). What Excel *is* consulted about — whether these bytes load at all — is
§"Ground truth" below.

## Ground truth

**Desktop Excel refuses this file, and that is by design.** `refuses-by-design` in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json), observed on 16.0.20326: *"Excel cannot
open the file 'input.xlsx' because the file format or file extension is not valid."* Opening it by
hand shows the repair prompt; that is the fixture working, not a broken package
(`spec/fixtures/README.md` §1).

**Five things independently make Excel refuse it, and every one of them is something this fixture
is for.** Each was bisected on 16.0.20326 against a minimal `.xlsm` package that opens without it:

| what | Excel, with that one alone | why it stays |
|---|---|---|
| an `input.xlsx` name over the `.xlsm` main content type | *"the file format or file extension is not valid"* | §Intent is a **macro-enabled** workbook, and `input.xlsx` is the fixture-tree input contract (`spec/fixtures/README.md` §1, `FEATURE-REGISTRY-TOOLING.md` §6.5, enforced as REG004). Excel keys that check on the extension, so inside the contract the two cannot both hold. Dropping the macro content instead would drop W1010 and `F-PARSE-macros`, which is the table's first row. |
| `xl/vbaProject.bin` is the eight-byte CFB signature | refuses | §Parts: FS-01 §1.2 rule 3 keeps those bytes out of memory, so the part is present and empty on purpose. A project Excel would load is an opaque binary this tree's hand-authored generators cannot produce reproducibly. |
| `xl/connections.xml` is `<connections/>` | refuses — `CT_Connections` requires a `connection` | §Parts: every detect-only part is a root element and nothing else, because §2.2 says they are never followed. A fixture asserting on their content would be asserting against a reader that must not exist. |
| `xl/calcChain.xml` is `<calcChain/>` | refuses — `CT_CalcChain` requires a `c` | The same, and this is the part whose entire assertion is that it produces nothing at all. |
| the third `dataValidation` omits `@sqref` | refuses — the schema requires it | §Content says so outright: the omission is what makes that rule's report location fall back to the sheet. |

The extension row is pinned **both ways** on that minimal package: identical bytes open when the
file is named `.xlsm` and produce the message above when it is named `.xlsx`.

The rest of the package is **not** part of the refusal, which is worth recording so nobody re-opens
it: `<comments/>`, `<ThreadedComments/>`, `<externalLink/>`, `<pivotCacheDefinition/>`, the VML
shape and the package-level `customXml` item were each added back to that minimal package on their
own and it still opened, schema-invalid stubs and all; so did `cols/@phonetic`, `sheetProtection`,
the whole `autoFilter` subtree and each of the two well-formed `dataValidation` rules, and so did
all three `hyperlink` elements together — including the one whose `@ref` is `1:3`.

**If this fixture should ever open**, the route is a `.xlsm` carve-out in the fixture-input
contract — one constant in `tools/gen-features` plus the two documents that state the rule — and
then four package changes, each of which deletes a construct FS-01 §2.2 or §4.9 is being tested
against here. That is a decision about the fixture tree's naming rule rather than about this
fixture, and it is not taken here.

## Assertions

`tests/Rendlio.Ooxml.Tests/DetectOnlyFixtureTests.cs`:

1. Each of W1010, W1011, W1013 fires with the severity and count the table above states.
2. Each of the eight `skipped` feature ids is present with `count ≥ 1`, a non-empty `detail` and
   at least one location — G1 criterion 2 in one assertion.
3. No occurrence is `unsupported` or `approximated`; the run is `warnings` / **exit 1** — which
   since RE-1148 is W1010/W1011/W1016's doing, the three `warn` codes left. W1025 and W1027 are
   `info` and no longer reach the verdict (FS-09 §4's floor), and the detections that lost their
   warnings contribute nothing to it at all.
4. The three parts W1012 used to name are one `F-PARSE-pivot-refresh` occurrence of count 3, and
   its locations still name all three — so retiring the warning did not shrink the record.
5. `calcChain.xml` and `autoFilter` produce nothing at all.
6. `WorkbookDetections` records all five part families; `SheetDetections` records comments,
   three validations and phonetic markup, and neither tables nor embedded objects.
7. The `F-PARSE-data-validation` occurrence counts `3` and every location is on this sheet,
   W1025 stays at `info`, W1027 is located on the sheet.
8. The hyperlink model round-trips external, internal and tooltip; the unplaceable `@ref` is
   dropped with W1016.

`tests/Rendlio.Ooxml.Tests/ExcelVerdictFixturePackageTests.cs` pins §"Ground truth" instead: that
the package still carries each of the five constructs the `refuses-by-design` verdict was bisected
to — the macro-enabled main content type, the eight-byte `vbaProject.bin`, the childless
`connections`/`calcChain` stubs and the `@sqref`-less third `dataValidation` — and that the ledger
still records that verdict. The assertions above are about warnings and features, so all eight
stay green if a construct is repaired and the workbook silently stops refusing.

## Expectation at this milestone

No `expected.ir.json`: what this fixture is for never reaches the IR. The two hyperlinks do, and
`LAY/links` holds that; comment printing is FS-03's `F-LAY-comments-print` at M6, and phonetic layout is
M5 — at which point this fixture gains an IR expectation or a sibling that has one.
