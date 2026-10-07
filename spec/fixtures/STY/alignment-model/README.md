# STY/alignment-model

**Exercises:** FS-01 §6.8 — the `alignment` child of an `xf` as a **model contract**: every value
of both enums, the three flags and the indent, `@readingOrder`, and `@textRotation`'s two-part
domain including the negative-angle mapping and the vertically-stacked value.

**Registered under:** `F-STY-alignment` (FS-01 — "alignment/rotation/wrap/shrink/indent/
readingOrder model").

## Intent

§6.8 is a model contract and says so in its own heading: "semantics in layout". What it fixes is
which values are admissible, what an inadmissible one becomes, and how `@textRotation`'s single
integer encodes two different things. What it deliberately does **not** fix — how a rotated,
wrapped, shrink-to-fit or distributed cell actually paints — is FS-03 §8's, and this fixture makes
no claim about any of it.

One workbook writes 39 `cellXfs` entries and one cell per entry. Thirty-eight carry an `alignment`
child; the thirty-ninth carries none, which is what pins §6.2's schema default ("no `alignment`
(horizontal general, vertical bottom, no wrap, indent 0)"). The case table lives in
`StyleFixtures.AlignmentCases`, which is also what the generator writes the `cellXfs` table from,
and the expected `CellAlignment` beside each case is hand-authored from §6.8.

### The enums

All eight `@horizontal` values — `general`, `left`, `center`, `right`, `fill`, `justify`,
`centerContinuous`, `distributed` — and all five `@vertical` values — `top`, `center`, `bottom`,
`justify`, `distributed` — each in its own `xf`. `@readingOrder` gets its three: `0` context,
`1` LTR, `2` RTL.

### The rotation model

`@textRotation` is one attribute encoding an angle *and* a mode, and the mapping is the case this
fixture exists for:

| `@textRotation` | angle | note |
|---|---|---|
| 0 | 0° | |
| 45 | 45° | |
| 90 | 90° | the last value that is its own angle |
| 91 | **−1°** | `angle = 90 − v` starts here |
| 135 | **−45°** | |
| 180 | **−90°** | |
| 255 | — | vertically stacked; no angle at all |

The angle column is hand-computed from §6.8's own rule and lives in
`StyleFixtures.RotationAngles`; the test compares it against `CellAlignment.AngleDegrees`, which is
the engine's implementation of the same sentence. 91 and 180 are the two ends of the negative half,
and 135 is the one a reader that forgot the mapping returns 135 for instead of −45.

### What warns

Seven `xf`s state a value outside its declared set. §6.8's rule is "unknown enum values → attribute
dropped + **W2010**", and "dropped" means the record keeps the schema default for that attribute
and everything else in the element still reads:

| markup | reading | W2010 names |
|---|---|---|
| `horizontal="middling"` | `general` | `alignment/@horizontal` |
| `vertical="middling"` | `bottom` | `alignment/@vertical` |
| `wrapText="TRUE"` | `false` | `alignment/@wrapText` |
| `indent="-1"` | `0` | `alignment/@indent` |
| `readingOrder="3"` | context | `alignment/@readingOrder` |
| `textRotation="181"` | `0` | `alignment/@textRotation` |
| `textRotation="254"` | `0` | `alignment/@textRotation` |

`181` is one past §6.8's 0–180, and `254` is one below the stacked value — together they show the
domain is two ranges and not one. `TRUE` is outside `xsd:boolean`'s case-sensitive lexical space
(XML Schema Part 2 §3.2.2) and `-1` is outside an unsigned integer's, both of which take the same
W2010 by FS-01 **OPEN-19**'s reading. Nothing else in the workbook warns, so the exit code is **1**
and the W2010 count is exactly seven.

The last case writes every attribute at once — `centerContinuous` / `distributed` / wrap / shrink /
indent 3 / RTL / rotation 135 — so the members are shown not to interfere with one another.

The `F-STY-alignment` occurrences are all `rendered`, one per `xf` that *states* an alignment: the
schema default an `xf` without one takes is not an occurrence of anything, and §6.8 approximates
nothing because it renders nothing.

## Ground truth

**FS-01 §6.8's own text, which is normative.** No oracle reading is involved and none is claimed.
What Excel *does* with a rotated or distributed cell is FS-03 §8's subject and is not litigated
here; what §6.8 leaves unstated — `readingOrder` values outside 0–2, a malformed `@indent`, a
`@textRotation` in neither range — is FS-01 **OPEN-19** and **OPEN-32**, and this fixture records
the implemented reading rather than a measurement.

## Assertions

`tests/Rendlio.Ooxml.Tests/StyleRecordFixtureTests.cs`:

1. `Every_alignment_case_parses_to_the_record_section_6_8_states` — one case per `xf`, the whole
   `CellAlignment` compared against the hand-authored expectation, including the `xf` that writes
   no `alignment` at all.
2. `The_rotation_model_maps_91_to_180_onto_negative_angles_and_255_onto_stacked` — the angle table
   above, read off the parsed records rather than off a constructed `CellAlignment`.
3. `An_out_of_set_value_is_W2010_naming_the_attribute_and_nothing_else` — exactly seven W2010s,
   each naming its schema path, and no other warning code.
4. `Each_record_the_part_declares_is_one_feature_occurrence` — 38 `rendered` `F-STY-alignment`
   occurrences (39 `xf`s less the one that states none) and no `approximated` one.
5. `Each_record_fixture_reads_the_same_twice` — FS-00 §3 R4 over the committed bytes.

## Provenance

Hand-authored OPC package (not produced by Excel), generated by `StyleFixtures` in
`tests/Rendlio.Ooxml.Tests`. Six parts: `[Content_Types].xml`, `_rels/.rels`, `xl/workbook.xml`,
`xl/_rels/workbook.xml.rels`, `xl/worksheets/sheet1.xml` and `xl/styles.xml` — no theme, because
nothing in an `alignment` element resolves against one. ZIP entries are written in a fixed order
with every entry timestamped 1980-01-01, so the bytes are reproducible; `StyleFixtureTests`
compares the committed parts against what the generator produces, part by part. ~3 KB.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FixtureRegeneration
```

**Desktop Excel opens this workbook** (`spec/excel-verdicts.json`, verdict `opens`, observed by
`fixture-verdicts probe`), which is what a valid hand-authored package should do. It is also the
control for its two siblings: `STY/fonts-theme-scheme` and `STY/borders-all-styles` come off the
same `StyleFixtures` scaffolding and are *refused*, and the only structural difference is that they
carry a theme part and this one does not.

## Expectation at this milestone

Every assertion runs today. There is no `expected.ir.json`: §6.8 is explicitly a model contract and
every semantic it feeds belongs to FS-03 §8, so a golden IR would pin the layout module's output
rather than this section's parse.
