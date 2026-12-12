# PARSE/print-settings

**Exercises:** FS-01 §3's six print elements — `printOptions`, `pageMargins`, `pageSetup`,
`headerFooter`, `rowBreaks`, `colBreaks` — parsed into `PrintSettings` (§4.10), plus
`sheetPr/pageSetUpPr/@fitToPage`. §3's words: "parsed into `PrintSettings`, semantics owned by the
layout/print module".

**Registered under:** `F-PARSE-worksheet` (FS-01 — "streamed worksheet parse: rows, cells, cols,
sheetFormatPr"). The carrier has no feature id of its own: it is part of reading a worksheet part,
and inventing one would invent scope.

## Intent

**Three sheets, three states of the same carrier.** The FS-01 side of the print model is a handover,
so what has to be pinned is not a rendering but a *shape*: every attribute FS-03 §5.1–§5.5, §6.2 and
§11.1 consumes has to arrive, verbatim, and every attribute the file omits has to arrive as `null`
so FS-03 can apply its own default.

| sheet | markup | what it pins |
|---|---|---|
| `Full` | all six elements, every carried attribute stated | the round-trip: nothing dropped, nothing converted |
| `Sparse` | the elements present, almost every attribute absent | §4.10 rule 2 — absent is `null`, never a fabricated `false` or `0` |
| `Bare` | `<sheetData/>` only | `Sheet.Print` is **null** — a sheet that says nothing about printing |

### Why `Sparse` is a whole sheet of its own

FS-03's defaults are not the schema's zeros. `@scale` is 100 (§5.3), `@fitToWidth`/`@fitToHeight`
are 1 (§5.3), absent margins take the Normal preset (§5.4), and `@scaleWithDoc` and
`@alignWithMargins` default to **true** (§11.4). A carrier whose members were non-nullable would
hand FS-03 a `0` or a `false` it could not tell from a stated one, and two of those five defaults
would come out inverted. So `Sparse` writes `<pageSetup/>` with no attributes at all, a
`pageMargins` with only `@left`, a `headerFooter` with an *empty* `oddHeader`, and an empty
`rowBreaks` — the four shapes that separate "absent", "present and empty", and "present and stated".

Three of those four are in contract; the `pageMargins` is not, and cannot be. All six of its
attributes are required, so the sheet that pins rule 2 is the sheet desktop Excel refuses — see
§"Ground truth" below, which is where this workbook's ledger verdict is declared.

`Sparse` also carries a `<pageSetUpPr/>` with no `@fitToPage`, which reads **false**: the element's
presence is the fact §3 records, and null is reserved for a sheet that declares no `pageSetUpPr` at
all — which is what `Bare` is.

### What `Full` states that must NOT be carried

Six attributes, each with the FS-03 row that drops it:

| attribute | why not carried |
|---|---|
| `pageSetup/@r:id` → `printerSettings*.bin` | FS-03 §5 opening: "ignored (device-specific binary; everything print-semantic is in the XML)" |
| `pageSetup/@horizontalDpi`, `@verticalDpi` | FS-03 §5.5: "no PDF semantics; PNG dpi comes from FS-10 options; ignored silently" |
| `pageSetup/@copies`, `@usePrinterDefaults` | same §5.5 row |
| `printOptions/@gridLinesSet` | FS-03 §5.5: "`gridLinesSet` is legacy and ignored" |

They are in the markup rather than merely absent from it, because "not carried" is only testable as
silence: `The_attributes_FS_03_ignores_silently_produce_no_warning_and_no_occurrence` asserts that
the whole run has **no** warning and **no** feature entry other than the `rendered` ones. A reader
that reported them, or one that treated the `r:id` as a relationship to resolve, fails there.

**No relationship backs that `r:id`, deliberately.** A real `printerSettings` part would make the
package take `W1009` for its relationship type (FS-01 **OPEN-14**), which would change this
fixture's exit code and is not what it is about.

### What `Full` states so a downstream filter stays implementable

`rowBreaks` carries a manual break **and** a cached auto-break (`@man` absent), and both carry
`@min`/`@max` spans. FS-03 §6.2 honours only `@man="1"` and ignores the spans — a rule it can only
apply if the carrier hands it both kinds. A carrier that filtered here would make §6.2 unobservable
and its own rule unimplementable.

The six `headerFooter` strings are carried **untokenised**, with the XML entity decoded, so `&amp;L`
arrives as `&L`. FS-03 §11.1 owns the tokenizer and §11.2's field codes expand per page, which the
model stage cannot know — `oddFooter` is `&CPage &P of &N` precisely so that is visible.

The four enumerated attributes — `@orientation`, `@pageOrder`, `@errors`, `@cellComments` — are
carried as **strings**. FS-03 §5.2/§5.5/§6.4 state their value sets *and* what each member means, so
a mapping onto enums here would have to invent an answer for a value outside the set, which is
FS-03's report to make (W3001-style) and not FS-01's.

## Ground truth

**Not an oracle fixture, and it cannot be one.** Nothing here is a rendering: the assertions are
"this attribute reached this member with this value", which is FS-01 §3's own sentence plus the FS-03
sections that name each attribute. The cross-check that matters is against the **FS-03 tables**, and
it is written out as the mapping table in FS-01 §4.10 — one row per attribute, each naming the FS-03
section that consumes it. An attribute missing from the carrier costs a re-plumb in another module,
so the table is the artefact, not the fixture.

Every value in `Full` is schema-valid and distinct from its neighbours (six different margins, two
different dpi values), so an attribute read into the wrong slot cannot pass by coincidence.

### Desktop Excel refuses this workbook, and that is declared

Ledger row: `refuses-by-design` (`spec/excel-verdicts.json`; the taxonomy is
`spec/fixtures/README.md` §1, second category). Excel 16.0.20326 will not open these bytes, and the
bisect that says why is
the unpublished oracle-probe record FS-01-merged-overlap-and-print-settings-refusals §3. There is
exactly **one** cause and it is not on the sheet the markup above would make you suspect:

> the `Sparse` sheet's **`<pageMargins left="0.7"/>`**.

The `Full` sheet — the whole of it, including the dangling `@r:id="rId9"` that no relationship
backs, the six attributes FS-03 §5.5 ignores, and both break lists — **opens** when probed on its
own. `Bare` opens. Complete `Sparse`'s margins to six attributes and the committed package opens.

The probe also measured *why*: **each** of `pageMargins`' six attributes is individually required —
omitting any single one is refused, while omitting the element entirely opens. So there is **no
in-contract way** to write a `pageMargins` that is present with an attribute absent, which is
precisely the distinction §4.10 rule 2 exists to draw. Out-of-contract bytes are the only way to
pin it, exactly as ECMA-376's ban on overlapping merges makes `PARSE/merged-overlap` unopenable —
and the precedent for declaring it is `PARSE/sheetdata-unordered`, whose refusal is likewise the
finding rather than a defect (the unpublished oracle-probe record FS-01-open-1-6-7-9 §6). There is
nothing here to fix.

## Assertions

`tests/Rendlio.Ooxml.Tests/PrintSettingsFixtureTests.cs`, one per row above, plus:

- `The_page_setup_carries_every_attribute_FS_03_consumes` and the three sibling records — each
  compared as a **whole record** in one assertion, so a slot swap is a diff.
- `Every_attribute_the_sparse_sheet_omits_comes_back_null` — the `Sparse` sheet's three records in
  full, including `OddHeader: ""` for the present-and-empty case.
- `A_pageSetUpPr_without_the_attribute_is_false_and_not_null` /
  `A_sheet_with_no_print_markup_carries_no_settings_at_all` — the three-way distinction.
- `Reading_the_fixture_twice_yields_the_same_carriers_and_the_same_report` and
  `Reading_the_fixture_under_any_current_culture_changes_nothing` (de-DE, tr-TR, ar-SA) — FS-01 §7.
  The margins are the real target: under de-DE, `@left="0.25"` read through the ambient culture
  becomes 25 inches.

The carrier's edges — a value outside its schema type (W2010, FS-01 OPEN-19), an element written
twice, a `brk` inside foreign markup — are in
`tests/Rendlio.Ooxml.Tests/PrintSettingsReaderTests.cs`, because each needs schema-invalid markup a
workbook fixture should not be built out of.

## Provenance

Hand-authored OPC package, generated by `tests/Rendlio.Ooxml.Tests/ParseFixtures.cs`
(`FullPrintSettingsSheetXml`, `SparsePrintSettingsSheetXml`) over
`tests/Rendlio.Harness/ZipBuilder.cs`. Seven parts — `[Content_Types].xml`, `_rels/.rels`,
`xl/workbook.xml`, `xl/_rels/workbook.xml.rels` and the three worksheets. 2.8 KB, well inside
CONTRIBUTING.md's 200 KB limit.

Zip entries are written in a fixed order with every entry timestamped 1980-01-01, so repacking twice
yields identical bytes. `ParseFixtureTests.The_committed_fixture_still_matches_its_generator`
compares the committed bytes against a fresh build, so the two cannot drift apart silently.

Rebuild the bytes to look at them:

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 \
  --filter FullyQualifiedName~FixtureRegeneration
```

then review the diff and commit.

## Expectation at this milestone

Exit **0** — and that is the assertion, not an aside. A fully populated print carrier is ordinary,
in-contract input: nothing about it is approximated, skipped or unsupported, so the run's only
report entries are the `rendered` ones the workbook and worksheet readers record for a faithful
parse. Every deviation this fixture could produce would be a defect.

`expected.ir.json` is deliberately absent: these settings produce no IR until FS-03 resolves them
into a `ResolvedPageSetup` and paginates.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** with the same two `unsupported`
entries the conversion reports — `F-LAY-comments-print` and `F-LAY-headings`, count 1 each, with
`W3016` and `W3007` beside them. Both are `pageSetup` / `printOptions` attributes, so FS-09 §5's
print-settings classification resolves them with no geometry and no page: the classification runs
FS-03 §5's resolution and §7's headings flag and stops there — no print region, no pagination, no
titles — because everything past that is a statement about pages.

`F-LAY-comments-print` here is not the same fact as FS-01 §4.9's `skipped` occurrence on that id for
a comments *part*; the two readings are FS-01 OPEN-25's, and only the `unsupported` one is FS-03
§5.5's. Before RE-1458 this workbook diagnosed **exit 0** and converted **exit 2**;
`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` drives both verbs over it now.
