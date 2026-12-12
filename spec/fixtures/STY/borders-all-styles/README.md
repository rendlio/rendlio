# STY/borders-all-styles

**Exercises:** FS-01 §6.6 — the `borders/border` record: all fourteen `ST_BorderStyle` values, the
five sides, the two diagonal flags, and the rule that the model stores `(style, rgba)` per side
**verbatim**.

**Registered under:** `F-STY-borders` (FS-01 — "border records: 14 styles + diagonals").

## Intent

§6.6 makes one positive claim and one negative one. The positive claim is that all fourteen style
tokens are parsed and that each side carries its own style and colour. The negative claim is the
scope: "stroke widths in points, dash arrays, edge-conflict resolution between adjacent cells, and
merge-range edge composition are owned by the layout module". So the model is not allowed to
normalise, compose, or resolve a side against a neighbour — it stores what the element said.

One workbook writes 25 `border` records, one `cellXfs` entry naming each, and one cell per entry.
The case table lives in `StyleFixtures.BorderCases`, which is also what the generator writes the
`borders` table from.

### The fourteen styles

Records 0–13 are one per `ST_BorderStyle` value, in the order §6.6 lists them: `none`, `hair`,
`thin`, `medium`, `thick`, `double`, `dotted`, `dashed`, `dashDot`, `dashDotDot`, `mediumDashed`,
`mediumDashDot`, `mediumDashDotDot`, `slantDashDot`. Each record sets **all five sides** to that
style, and each side carries a colour of its own: `FF` + `RR` = the style index, `GG` = the side
index, `BB` = `80`. So record 5 (`double`) writes `FF050080` on `left`, `FF050180` on `right`, and
so on.

That per-(style, side) colour is what makes the record falsifiable. A reader that read `right`
into `left`, or that shared one colour across a record, or that copied the first side to the rest,
comes back with the wrong bytes rather than with the right ones by luck. Note that record 0 is
`none` **with** a colour on every side: §6.6 says the pair is stored verbatim, so a side that draws
nothing still carries the colour it declared.

### The diagonals and the sides §6.6 does not name

| record | markup | reading |
|---|---|---|
| 16 | `diagonalUp="1"` + `<diagonal style="thin">` with a colour | up set, down clear |
| 17 | `diagonalDown="1"` + `<diagonal style="thick"/>`, no colour | down set, colour `null` |
| 18 | both flags + `<diagonal style="medium"/>` | both set |
| 19 | `diagonalUp="TRUE"` | flag **clear** + **W2010** on `border/@diagonalUp` |
| 20 | `<left style="squiggly">` with a colour | style `none` + **W2010**, colour kept |
| 24 | `<vertical style="thick"/><horizontal style="thick"/><left style="thin"/>` | only `left` is read |

Record 24 is the second tripwire. `CT_Border` also declares `vertical` and `horizontal` (they style
the inner edges of a `dxf`'s range); §6.6 names five sides and the model carries five, so a reader
that took any child with a `@style` would come back holding one of them.

Records 14 and 15 are the two shapes of "no border": `<border/>` and five sides present that state
no `@style`. Both are `BorderRecord.None`, because `none` is `CT_BorderPr/@style`'s own schema
default. Records 21–23 reach §6.7's `@theme`, `@indexed` and `@auto` rungs from a border side, so
the ladder is demonstrably the same one the font path runs.

### What warns

Two records state a value outside its declared set — `border/@diagonalUp` (`TRUE`, outside
`xsd:boolean`'s case-sensitive lexical space) and `border/left/@style` — and each takes **W2010**
naming that schema path. Nothing else in the workbook warns, so the exit code is **1** and the
W2010 count is exactly two.

The `F-STY-borders` occurrences are all `rendered`: §6.6 is a model contract and the widths and
dash arrays a style prints as are the layout module's, so nothing is approximated here.

## Ground truth

**FS-01 §6.6's own text, which is normative**, plus §6.7's ladder for the three colour cases. No
oracle reading is involved. In particular this fixture makes **no claim about how any of the
fourteen styles prints** — the stroke widths and dash arrays are **OPEN-11**, owned by the layout
FS and measured by a fixture shared with it. The readings §6.6 does not state — an unknown style
token, a repeated side, a colour on a `none` side — are **OPEN-32**.

## Assertions

`tests/Rendlio.Ooxml.Tests/StyleRecordFixtureTests.cs`:

1. `Every_border_case_parses_to_the_record_section_6_6_states` — one case per `border`, the whole
   record compared against the hand-authored expectation.
2. `The_border_fixture_declares_all_fourteen_styles_and_parses_each` — the token table has fourteen
   rows and covers every `BorderStyle` member; the committed styles part writes every token; and
   every member is reached by a parsed edge.
3. `Each_border_side_keeps_its_own_style_and_colour` — the per-(style, side) colours, asserted
   against `StyleFixtures.BorderSideColor` rather than through the case table, so the two encodings
   of the same fact have to agree.
4. `An_out_of_set_value_is_W2010_naming_the_attribute_and_nothing_else` — exactly two W2010s and no
   other warning code.
5. `Each_record_the_part_declares_is_one_feature_occurrence` — 25 `rendered` `F-STY-borders`
   occurrences and no `approximated` one.
6. `Each_record_fixture_reads_the_same_twice` — FS-00 §3 R4 over the committed bytes.

## Provenance

Hand-authored OPC package (not produced by Excel), generated by `StyleFixtures` in
`tests/Rendlio.Ooxml.Tests`. Seven parts: `[Content_Types].xml`, `_rels/.rels`, `xl/workbook.xml`,
`xl/_rels/workbook.xml.rels`, `xl/worksheets/sheet1.xml`, `xl/styles.xml` and
`xl/theme/theme1.xml` — the theme is the same one `STY/fonts-theme-scheme` carries, and it is here
because one side states a `@theme` colour. ZIP entries are written in a fixed order with every
entry timestamped 1980-01-01, so the bytes are reproducible; `StyleFixtureTests` compares the
committed parts against what the generator produces, part by part. ~4 KB.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FixtureRegeneration
```

**Desktop Excel opens these bytes**, and the ledger row in `spec/excel-verdicts.json` records
`opens`, observed on 16.0.20326. It did not always: the package landed refused, and the two causes
were measured one variable at a time and are worth recording, because both are invisible to every
assertion above and a future edit could reintroduce either.

| cause | what it was | the fix |
|---|---|---|
| the shared theme part | `a:fmtScheme`'s four style lists were **empty**, where `CT_StyleMatrix` (ECMA-376 Part 1 §20.1.4.1.14) gives each a `minOccurs` of three | `StyleFixtures.AppendStyleMatrix` fills all four |
| one `border` record | `vertical, horizontal, left` — three children out of `CT_Border`'s sequence (`left, right, top, bottom, diagonal, vertical, horizontal`), nothing else wrong | reordered to `left, vertical, horizontal`; **no element or attribute was removed** |

Each was confirmed in both directions — the construct alone refuses the workbook, and correcting it
alone opens it; the per-construct tables are in
the unpublished oracle-probe record excel-refusals-style-fixtures §4.3 and §4.4. The second cause is
the one worth being careful about: the record it sits in is the
"sides §6.6 does not name are not read" case, and what that case pins is *which* children a reader
takes, not what order they arrive in. Reordering therefore cost the fixture nothing, and the
deliberately out-of-contract constructs §6.6 is about — all fourteen `ST_BorderStyle` tokens
including `squiggly`, `diagonalUp="TRUE"`, the flag combinations — are all still here and are all
tolerated by Excel. Nothing was "cleaned up" to buy the verdict.

Two guards keep it that way without needing an Excel:
`The_shared_theme_fills_every_style_matrix_list_to_its_schema_minimum` and
`Every_border_states_its_children_in_CT_Border_s_sequence`, both in `StyleRecordFixtureTests`.

The assertions above run against **Rendlio's** parse of these bytes either way. What the verdict
adds is the oracle route: this workbook *can* now be handed to Excel, though nothing here claims an
Excel measurement — §6.6's readings come from the FS text.

## Expectation at this milestone

Every assertion runs today. There is no `expected.ir.json`: what a border *prints* as is the layout
module's and is not settled (OPEN-11), so a golden IR would pin an answer this repo has not
measured.
