# STY/fonts-theme-scheme

**Exercises:** FS-01 §6.4 — the `fonts/font` record: every child the section parses, and the rule
that a `scheme` value *replaces* the typeface with the theme `fontScheme` major/minor **latin**
face at model build.

**Registered under:** `F-STY-fonts` (FS-01 — "font records incl. theme major/minor scheme").

## Intent

§6.4 is one paragraph and it carries two different kinds of claim. The first is a member list —
`sz`, `name`, `b`, `i`, `u`, `strike`, `vertAlign`, `color`, `family`, `charset`, `scheme` — with a
reading for each. The second is a *transformation*: a `scheme` value does not sit beside the
typeface, it replaces it, and the face it replaces it with is the **latin** one.

One workbook writes 28 `font` records, one `cellXfs` entry naming each, and one cell per entry.
The case table lives in `StyleFixtures.FontCases`, which is also what the generator writes the
`fonts` table from — so a case cannot be asserted that the workbook does not contain, and the
expected record beside each case is hand-authored from §6.4 rather than read back from Rendlio.

### The scheme half

| font | markup | expected typeface |
|---|---|---|
| 1 | `<name val="RendlioStatedFace"/><scheme val="major"/>` | **`RendlioMajorLatin`** |
| 2 | `<name val="RendlioStatedFace"/><scheme val="minor"/>` | **`RendlioMinorLatin`** |
| 3 | `<scheme val="major"/>`, no `name` of its own | **`RendlioMajorLatin`** |
| 4 | `<name val="RendlioStatedFace"/><scheme val="none"/>` | `RendlioStatedFace` |
| 5 | `<name val="RendlioStatedFace"/><scheme val="middling"/>` | `RendlioStatedFace` + **W2010** |

Rows 1–3 are the replacement. Row 1 is the one that matters: the font writes a competing typeface
of its own, so a reader that merely *recorded* the scheme and kept `name` comes back holding
`RendlioStatedFace`. Row 4 is `ST_FontScheme`'s third value, which selects no face, and row 5 is a
value outside the type.

**The tripwire.** The theme's `a:majorFont` and `a:minorFont` each declare `a:ea` and `a:cs` as
`RendlioScriptDecoy`. §6.4 selects the latin face and leaves the east-asian and complex-script
faces to the text module at M5, so that string must never reach a `FontRecord`. A reader that took
the last `typeface` attribute in the slot, or the first, or the wrong child, comes back with it.

A second one sits in the same part: every `a:fmtScheme` style list is filled with `123456`, so a
reader that matched `a:srgbClr` by name across the theme rather than by position picks up a colour
from the format scheme. `STY/theme-tints` carries the identical tripwire.

### The member list

The remaining cases walk §6.4's children one at a time: the three toggles present with no `@val`
(`CT_BooleanProperty` defaults `@val` to true, so a bare `<b/>` is bold) and switched off; all five
`ST_UnderlineValues` plus `u` present with no `@val`, which §6.4 states is `single`; all three
`ST_VerticalAlignRun` values; `family` and `charset`, which §6.4 keeps as fallback hints and reads
nothing into; a font that states nothing at all; and an empty `name/@val`, which states no face.

Colours cover four of §6.7's five ladder rungs from the font path — `@auto` (rule 1), `@rgb`
(rule 2), `@theme` with and without a `@tint` (rule 3), and `@indexed` (rule 4). The tinted case is
`@theme="4"` at `tint="0.5"`: `accent1` `4472C4` → **`A2B9E2`**, the same value
`STY/theme-tints` computes independently from §6.7.2's four steps.

### What warns

Five records state a value outside its declared set, and each takes **W2010** naming the schema
path: `font/scheme/@val`, `font/b/@val` (`TRUE`, outside `xsd:boolean`'s case-sensitive lexical
space), `font/u/@val`, `font/vertAlign/@val` and `font/sz/@val` (`0`, not a positive size). Nothing
else in the workbook warns, so the fixture's exit code is **1** and the W2010 count is exactly five.

The `F-STY-fonts` occurrences are all `rendered`. §6.4 is a model contract — physical font
resolution is `Rendlio.Text`'s under its own W5xxx codes — so nothing is approximated by parsing a
record, and a value outside its set is carried by its own W2010 rather than by a demoted
occurrence. That is the reading §5's `F-PARSE-rich-text` already takes for the identical unknown
`u/@val`.

## Ground truth

**FS-01 §6.4's own text, which is normative**, plus §6.7's ladder for the colours and §6.7.2's tint
algorithm for the one tinted case. No oracle reading is involved and none is claimed: this fixture
pins what the FS *says*. The readings §6.4 does not state — an unknown `scheme`/`vertAlign` value,
a `scheme` whose theme declares no face for the slot, a non-positive `sz`, a repeated child — are
**OPEN-32**, and the fixture records the implemented answer rather than an Excel measurement.

## Assertions

`tests/Rendlio.Ooxml.Tests/StyleRecordFixtureTests.cs`:

1. `Every_font_case_parses_to_the_record_section_6_4_states` — one case per `font`, the whole
   record compared field by field against the hand-authored expectation.
2. `The_scheme_replaces_the_typeface_and_never_with_a_script_face` — the committed theme still
   carries the `a:ea`/`a:cs` tripwire; no parsed record holds it; every record that recorded a
   scheme holds that scheme's latin face; and the styles part really does write the competing
   typeface the replacement has to beat.
3. `An_out_of_set_value_is_W2010_naming_the_attribute_and_nothing_else` — exactly five W2010s, each
   naming its schema path, and no other warning code at all.
4. `Each_record_the_part_declares_is_one_feature_occurrence` — 28 `rendered` `F-STY-fonts`
   occurrences and no `approximated` one.
5. `Each_record_fixture_reads_the_same_twice` — FS-00 §3 R4 over the committed bytes. It matters
   here because the colours resolve in a second pass over buffered attributes.

## Provenance

Hand-authored OPC package (not produced by Excel), generated by `StyleFixtures` in
`tests/Rendlio.Ooxml.Tests`. Seven parts: `[Content_Types].xml`, `_rels/.rels`, `xl/workbook.xml`,
`xl/_rels/workbook.xml.rels`, `xl/worksheets/sheet1.xml`, `xl/styles.xml` and
`xl/theme/theme1.xml`. ZIP entries are written in a fixed order with every entry timestamped
1980-01-01, so the bytes are reproducible; `StyleFixtureTests` compares the committed parts against
what the generator produces, part by part. ~3 KB.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FixtureRegeneration
```

## Excel ground truth — the refusal is declared

**Desktop Excel refuses these bytes on purpose.** The ledger row in `spec/excel-verdicts.json`
records `refuses-by-design`, and this section is the declaration `spec/fixtures/README.md` §3
requires. It is the second kind of fixture §1 of that file names: bytes out of contract *because*
what is being pinned is how a reader behaves when handed input Excel itself will not accept.

Exactly four `fonts/font` constructs cause it, each isolated on a known-good control package by
keeping that one record live and neutralising the other 27, on Excel 16.0.20326. The per-construct
tables, the driver, and the expensive half — every construct that turned out **not** to be a cause —
are in the unpublished oracle-probe record excel-refusals-style-fixtures §4.2 and §4.5:

| # | the record | what §6.4 makes of it | why it stays |
|---|---|---|---|
| 5 | `<scheme val="middling"/>` | typeface unchanged + **W2010** `font/scheme/@val` | the out-of-`ST_FontScheme` row of the scheme table above |
| 18 | `<vertAlign val="middling"/>` | `baseline` + **W2010** `font/vertAlign/@val` | the out-of-`ST_VerticalAlignRun` reading |
| 26 | `<name val=""/>` | states no face | §6.4's empty-`@val` reading |
| 27 | `<sz val="0"/>` | size dropped + **W2010** `font/sz/@val` | the non-positive-size reading |

Three of the four carry three of this fixture's **five W2010s**, and all four are readings
§6.4 does not state and **OPEN-32** therefore owns. Correcting them would not "fix" the fixture; it
would delete four of the things it exists to pin, and leave OPEN-32 with no fixture recording the
implemented answer. Rendlio's tolerate-and-warn on each is only meaningful *because* Excel will not
load them — the same argument `FS-01 OPEN-9`'s unordered `sheetData` makes, which §1 of
`spec/fixtures/README.md` uses as its clean example.

**What is bounded, and how.** On the committed bytes, correcting those four and nothing else opens
the package. So the declaration is exhaustive rather than a guess: there is no fifth cause hiding
behind them. There was one — the shared theme part's `a:fmtScheme` carried four **empty** style
lists where `CT_StyleMatrix` (ECMA-376 Part 1 §20.1.4.1.14) gives each a `minOccurs` of three —
and that one was accidental, not subject matter, so it is fixed rather than declared. It is now
pinned by `The_shared_theme_fills_every_style_matrix_list_to_its_schema_minimum`.

**What is *not* a cause, and must not be tidied away.** Excel is selective here, and the rest of
this fixture's deliberately out-of-contract markup it simply accepts: `<b val="TRUE"/>`,
`<u val="wavy"/>`, `<i val="false"/>`, `<scheme val="none"/>`, a bare `<font/>`, `family`/`charset`,
and all four colour forms. Each was probed as the only live record and the workbook opened. None of
that generalises into a rule about Excel and none of it should be removed.

None of this weakens the assertions above: they run against **Rendlio's** parse of these bytes, and
the markup they read is SpreadsheetML that FS-01 §6.4 is normative about. What the refusal does
cost is the oracle route — this workbook cannot be handed to Excel to corroborate a reading — which
is why nothing here claims an Excel measurement.

## Expectation at this milestone

Every assertion runs today. There is no `expected.ir.json`: nothing downstream of the model
consumes a font record yet — `Rendlio.Text` resolves the request to a physical font at M1S/M4 —
and a golden IR would pin that module's output rather than §6.4's parse.
