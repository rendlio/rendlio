# STY/dxf-records

**Exercises:** FS-01 §6.2's tail — a `dxfs/dxf` record parsed into `DxfRecord` with **per-property
nullable overrides** for font, numFmt, fill, border and alignment, the colours resolved through
§6.7, and the range check §6.2 gives **W2006**.

**Registered under:** `F-STY-dxf` (FS-01 — "differential formats for CF/table styles").

## Intent

§6.2's dxf tail is two sentences, and the load-bearing word in them is *per-property*: "`dxf`
records … parse into `DxfRecord` with **per-property** nullable overrides for font, numFmt, fill,
border, alignment; the CF module overlays them property-by-property on the effective xf."

A differential format is not a format. It inherits from the cell it is applied to, so
`<dxf><font><b/></font></dxf>` claims bold and says *nothing whatever* about italic, about the
cell's fill, or about its number format. That is the claim this fixture exists to make falsifiable,
and it is the one a reader gets wrong by reusing §6.4's `FontRecord` — whose `Italic` is a `bool`
that would come back `false` and clear an italic the cell's own `xf` set. The same distinction runs
one level deeper in two places FS-04 §6 spends: the font facets (`bold`, `italic`, `strike`,
`underline`, `color`) are claimed one at a time, and so are the four border edges.

So every case below is a `dxf` that claims a little and leaves the rest alone, and the expectation
beside it names both halves: what it claimed, and what stayed `null`.

### The main workbook

`input.xlsx` writes **22** `dxf` records, one per row of `StyleFixtures.DxfCases`, plus the tables a
workbook needs around them. Grouped:

| what it pins | cases |
|---|---|
| nothing claimed | `<dxf/>`, `<dxf><font/></dxf>` — a child present and claiming nothing is not an absent child |
| the five font facets | `<b/>` alone; `<b val="0"/>` beside `<i val="1"/>` (false is a claim, `null` is not); `<i/><strike/><u val="double"/>` with a literal colour |
| §6.7's ladder from a dxf | `@rgb`, `@indexed`, `@auto` on a font colour; `@indexed` on a border side |
| the font content FS-04 §6 ignores (W2510) | `name`, `sz`, `family`, `charset`, `vertAlign`, `scheme` — carried, because a warning about content the model discards cannot be raised |
| the numFmt pair | `numFmtId` + `formatCode`, carried verbatim; semantics are FS-02's |
| fills | a `solid`; the shape a CF highlight is written as (a `patternFill` stating only a `bgColor`), which is `solid` in a dxf (FS-01 §6.2); a `darkGrid`, which reports **no** M1 paint claim from here |
| borders, per edge | one edge claimed and the other four left alone; an edge present stating no `@style` (claims "no edge"); the diagonal and its flag; `<border/>` |
| the two properties §6.2 lists as one | `alignment`, and the `protection` child FS-04 §6 also ignores with W2510 |
| composition | one dxf claiming all six properties at once |
| markup this module does not read | a `font` buried inside `extLst`, which is consumed whole |
| the two warnings | `u val="wavy"` → **W2010**; `rgb="not-a-colour"` → **W2002** naming `dxfs/dxf[22]/font/color` |

The `numFmts` table is a **tripwire**. `numFmt` is a child of `numFmts` *and* of every `dxf`, and
the two mean different things — one maps an id for every cell that names it (§6.3), the other is one
differential format's own claim (§6.2). The workbook table declares id **170** and one dxf claims id
**164**, so a reader that confused them comes back with two ids in a table §6.3 says holds one. The
`font`, `fill` and `border` names are the same trap one table over, and the assertions check each.

### The second workbook

`input-schema-invalid.xlsx` writes **3** `dxf` records that `CT_Dxf` and `CT_NumFmt` forbid, and for
which FS-01 states no rule (**OPEN-33**):

| markup | why the schema forbids it | reading |
|---|---|---|
| `<numFmt formatCode="[Red]0.0"/>` | `@numFmtId` is required | the code is kept, the id is `null` |
| `<numFmt numFmtId="14"/>` | `@formatCode` is required | the id is kept, the code is `null` |
| `<font><b/></font><font><i/></font>` | `CT_Dxf` declares `font` once | the first wins |

They are a workbook of their own because **desktop Excel refuses each of the three**, and putting
them beside the twenty-two would make the main input unopenable too. The split is the one
`STY/theme-sysclr-no-lastclr` already makes for the same reason.

Every reading here is *verbatim* — the record states what the element stated and nothing is invented
— so none of the three warns and the run exits **0**.

## What warns

The main workbook warns exactly **twice** and no more:

- **W2010** on `font/u/@val`, for `<u val="wavy"/>`. The path is the one §6.4's own reader reports,
  because a dxf's `font` *is* read by that reader — the point being that there is no second grammar
  to drift from the first.
- **W2002** on `dxfs/dxf[22]/font/color`, for `rgb="not-a-colour"`. That path is the fixture's second
  claim about reporting: a dxf is a different place in the file from the `fonts` table, and FS-09 §5
  asks a message to name the place.

Nothing else warns, so the exit code is **1**. In particular the `darkGrid` dxf takes **no W2003**:
§6.5's pattern-blend warning is a claim about a fill a *cell format* selects, and no `xf` can select
a dxf. What a differential fill paints — down to its own **W2511** for a gradient — is FS-04 §6's.

The `F-STY-dxf` occurrences are all `rendered`, one per slot including the slot that claims nothing:
§6.2's tail is a model contract, and `<dxf/>` is a differential format the file declared.

## Ground truth

**FS-01 §6.2's own text, which is normative**, plus §6.4, §6.5, §6.6, §6.7 and §6.8 for the child
grammars, and FS-04 §6's facet list for which content a consumer may claim. No oracle reading is
involved in any expected record: what a differential format *does* to a cell — the facet-by-facet
composition, W2510 for the content outside the facet list, W2511 for a gradient — is FS-04's, and
this fixture asserts none of it.

The readings §6.2 does not state — what "per-property" means for a font and for a border, whether
`protection` is carried, whether §6.4's `scheme` substitution applies to a differential font, which
code an out-of-range index takes, and the three schema-invalid shapes above — are **OPEN-33**.

### Excel ground truth

`input.xlsx` **opens** in desktop Excel 16.0.20326. `input-schema-invalid.xlsx` **is refused, by
design**, and each of its three records was isolated by probing a variant workbook that keeps that
one `dxf` and nothing else:

| variant | Excel |
|---|---|
| the scaffolding with `<dxfs count="0"/>` | opens |
| each of the 22 main-workbook records alone | opens |
| `<dxf><numFmt formatCode="[Red]0.0"/></dxf>` alone | **refuses** |
| `<dxf><numFmt numFmtId="14"/></dxf>` alone | **refuses** |
| `<dxf><font><b/></font><font><i/></font></dxf>` alone | **refuses** |

Two results in that table are worth keeping: the out-of-set enum (`u val="wavy"`) and the malformed
colour (`rgb="not-a-colour"`) each open cleanly, so neither is a refusal cause and both stay in the
main workbook. All 25 variants were probed with the committed driver
(`dotnet run --project tools/fixture-verdicts -- probe --repo-root <scratch>`), which is the same
COM session `spec/excel-verdicts.json` is refreshed by.

Neither verdict weakens an assertion: they run against **Rendlio's** parse of these bytes, and the
markup they read is what FS-01 §6.2 is normative about.

## Assertions

`tests/Rendlio.Ooxml.Tests/StyleRecordFixtureTests.cs`:

1. `Every_dxf_case_parses_to_the_record_section_6_2_states` — one case per `dxf`, the whole record
   compared against the hand-authored expectation.
2. `Every_schema_invalid_dxf_case_parses_to_the_record_section_6_2_states` — the same, for the second
   workbook.
3. `A_dxf_claims_the_properties_its_markup_states_and_no_others` — the per-property claim itself:
   what `<b/>` claims, what it leaves `null`, that `<b val="0"/>` is a claim, that a border edge
   present and styleless is a claim, and that `<dxf><font/></dxf>` is not `<dxf/>`.
4. `A_dxfs_children_are_not_records_of_the_tables_that_share_their_names` — the `numFmt`/`font`/
   `fill`/`border` tripwire, both directions.
5. `A_dxf_colour_resolves_through_the_same_section_6_7_ladder` — `@rgb`, `@indexed`, `@auto`, and a
   border side inside a dxf.
6. `A_dxfs_fill_makes_no_claim_about_how_M1_paints_it` — no W2003/W2004 despite a `darkGrid`.
7. `A_malformed_colour_in_a_dxf_names_the_dxf_and_not_a_table_record` — the W2002 path.
8. `An_out_of_set_enum_in_a_dxf_takes_the_readers_own_W2010` — the W2010 path, and the whole-workbook
   warning count.
9. `The_schema_invalid_dxfs_are_carried_verbatim_and_report_nothing` — exit 0, no warnings.
10. `Each_record_the_part_declares_is_one_feature_occurrence` — 22 `rendered` `F-STY-dxf` occurrences
    and no `approximated` one.
11. `Each_record_fixture_reads_the_same_twice` — FS-00 §3 R4 over the committed bytes.

`tests/Rendlio.Ooxml.Tests/DifferentialFormatTests.cs` carries what a committed workbook cannot
reach: the **W2006** out-of-range path and its message, the `scheme` reading (which needs a theme),
the placement rules, that FS-12 §5's style cap counts `cellXfs` and not `dxfs`, and the other two
colour paths a dxf reports under — `dxfs/dxf[n]/fill/patternFill/…`, `…/fill/gradientFill/stop/color`
and `dxfs/dxf[n]/border/<side>/color`. Those need a *malformed* colour to be emitted into a message
at all, and every colour this fixture states is well-formed on purpose: a malformed one here would
change `input.xlsx`'s bytes and oblige a fresh desktop-Excel probe for a verdict already recorded.

## Provenance

Hand-authored OPC package (not produced by Excel), generated by `StyleFixtures` in
`tests/Rendlio.Ooxml.Tests`. Six parts each: `[Content_Types].xml`, `_rels/.rels`,
`xl/workbook.xml`, `xl/_rels/workbook.xml.rels`, `xl/worksheets/sheet1.xml` and `xl/styles.xml` —
no theme part, because the `@theme` rung of §6.7 is already reachable from a font and a border side
in `STY/fonts-theme-scheme` and `STY/borders-all-styles`, and it is the theme part those two carry
that Excel refuses. ZIP entries are written in a fixed order with every entry timestamped
1980-01-01, so the bytes are reproducible; `StyleFixtureTests` compares the committed parts against
what the generator produces, part by part. ~5 KB for the pair.

The two workbooks differ **only** in their `dxfs` table, so anything a reading turns on is the dxfs
and not the workbook around them.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FixtureRegeneration
```

## Expectation at this milestone

Every assertion runs today. There is no `expected.ir.json`: a differential format reaches the IR
only through FS-04 §6's composition, which is not implemented, so a golden IR would pin an answer
this repo has not written yet.
