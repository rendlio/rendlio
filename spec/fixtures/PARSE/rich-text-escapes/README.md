# PARSE/rich-text-escapes

**Exercises:** FS-01 §5 in full — the shared/inline string reader (`si` and `is`), the
`_xHHHH_` escape grammar, `xml:space="preserve"`, the `rPr` → `RunProperties` mapping, the
legacy run properties (**W2009**) and an unknown `u/@val` (**W2010**). Also §3's "`@count` /
`@uniqueCount` ignored, actual count used".

**Registered under:** `F-PARSE-shared-strings` (FS-01 — "shared strings incl. rich runs and
`_xHHHH_` escapes"), `F-PARSE-inline-strings` ("inline strings (`is`) incl. rich runs") and
`F-PARSE-rich-text` ("rich-run rendering properties on cells").

## Intent

One workbook whose `sharedStrings.xml` holds sixteen `si` entries, each carrying exactly one
thing §5 states, plus one worksheet cell carrying an `is` so the *same* reader is exercised
through the inline path as well.

`sst` declares `count="3" uniqueCount="2"` — **deliberately wrong**. §3 says both attributes are
ignored and the actual count is used, so a fixture that declared them correctly could not tell a
reader which trusts them from one which does not.

### The escape grammar (`si` 0–7)

| # | case | markup between the `t` tags | decoded |
|---|---|---|---|
| 0 | `plain` | `plain` | `plain` |
| 1 | `upper-hex` | `_x0041_lpha` | `Alpha` |
| 2 | `lower-hex` | `_x004a__x00e9_` | `Jé` |
| 3 | `literal-escape` | `_x005F_x0041_` | `_x0041_` |
| 4 | `literal-then-escape` | `_x005F__x0041_` | `_A` |
| 5 | `not-an-escape` | `_xZZZZ_ _x12_ _X0041_ _x00` | *unchanged* |
| 6 | `space-preserve` | `··padded··` with `xml:space="preserve"` | `··padded··` |
| 7 | `space-default` | three spaces, no `xml:space` | *empty* |

(`·` marks a space.) Rows 3 and 4 are the reason §5 spells the algorithm out. The literal form of
an underscore is `_x005F_`, so a **single left-to-right pass** must consume `_x005F_`, emit `_`,
and resume at the `x` — which cannot start an escape. Row 3 therefore yields the seven characters
`_x0041_` and **not** `A`. A second pass over the output, or a backtracking regex, would decode
the residue again and produce `A`; that is the failure this fixture exists to catch.

Row 5 holds four near-misses in one string: non-hex digits, two digits instead of four, an
upper-case `X` (`ST_Xstring`'s escape is written with a lower-case `x`), and a tail that runs out
before the closing underscore. All four stay literal, character for character.

Row 7 is the case §5 does **not** state and FS-01 **OPEN-24** records: an all-whitespace `t`
outside an `xml:space="preserve"` scope. `XmlReader` reports it as `Whitespace` rather than
`SignificantWhitespace`, and Rendlio keeps the second and drops the first — which is exactly what
"`xml:space="preserve"` is honoured" means, read as a rule about the reader rather than a check at
each call site. Text that is not entirely whitespace is unaffected either way, which row 6's
`padded` and row 5's interior spaces both show.

### Run properties (`si` 8–13)

| # | case | what it carries | expected |
|---|---|---|---|
| 8 | `runs` | `rFont`, `sz val="14.5"`, `b`, `i val="1"`, `u val="double"`, `strike`, `vertAlign val="superscript"`, `color rgb="FFCC0000"`, then a second run with no `rPr` | run 0 = every member set, `Color` = `CC0000FF`; run 1 = `Props` **null** |
| 9 | `scheme` | `rFont val="ShouldBeReplaced"` + `scheme val="minor"` + `color theme="4"` | `FontName` = `Calibri` (the theme's minor latin face **replaces** the `rFont`, §6.4); `Scheme` = `Minor`; `Color` = `4472C4FF` (`@theme="4"` → `accent1`, §6.7.2's swap table) |
| 10 | `legacy-on` | `b` plus all four of `outline`, `shadow val="1"`, `condense val="true"`, `extend` | `Bold` = true, nothing else set; the occurrence is `approximated`; **one** W2009 for the workbook |
| 11 | `legacy-off` | `i` plus all four legacy properties switched **off** | `Italic` = true; the occurrence is `rendered`, **not** approximated |
| 12 | `unknown-underline` | `u val="wavy"` | `Underline` = `Single` + **W2010** (§5, verbatim) |
| 13 | `phonetic` | one run, then `rPh` holding a `t` of its own, then `phoneticPr` | one run, `漢字` — the furigana is **not** spliced in |

Row 11 is the second reading **OPEN-24** records: a legacy property the file explicitly switches
*off* is not one Rendlio is ignoring, so it neither reports W2009 nor demotes the occurrence to
`approximated`. Saying otherwise would put a false sentence in the compat report, which FS-09
makes a product defect rather than a cosmetic one.

Row 13 is the reader's sharpest tripwire. A `si` may carry `rPh` phonetic runs, and an `rPh`
holds a `t`; a reader matching `t` by name at any depth would splice `furigana` into the middle of
the cell's text. The **W1025** these elements owe is *not* asserted here — its severity turns on
whether the sheet *displays* the guide text, which is a `phoneticPr` the worksheet reader owns
(tracked on the follow-up work item filed with this one).

### Empty strings (`si` 14–15)

`<si></si>` and `<si/>` are the same string by two syntaxes — the open form reaches the walk and
finds nothing, the self-closing form never enters it. Both yield one empty run, and both yield the
**same** `RichText.Empty` instance, which is the sharing property §3 asks for made visible.

### The inline string

`B2` carries `t="inlineStr"` with an `is` holding: a run with `b`, a bare `u` (no `@val` → `Single`,
§5's "present without `@val`"), `color rgb="FF0000FF"`, and text `in _x006C_ine ` with
`xml:space="preserve"` → `in line ` **with the trailing space**; then a second run `_x005F_x0042_`
→ `_x0042_`; then an `rPh` tripwire. Same reader, same rules, different element name — which is
the point of §5 describing one reader for both. The element name is also the one place the two
part company: an `is` records an `F-PARSE-inline-strings` occurrence, because the text lives in the
cell rather than in the table, and the reader is what knows one was read.

`A1`–`C1` carry `t="s"` cells pointing at `si` 0, 3 and 8. Nothing asserts them yet: §4.3's value
reader is a later work item, and these are here so it has consumers to find.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by
`ParseFixtures.Build("PARSE/rich-text-escapes")` in `tests/Rendlio.Ooxml.Tests/ParseFixtures.cs`.
Seven parts: `[Content_Types].xml`, `_rels/.rels`, `xl/workbook.xml`,
`xl/_rels/workbook.xml.rels`, `xl/worksheets/sheet1.xml`, `xl/sharedStrings.xml` and
`xl/theme/theme1.xml`. Zip entries are written in a fixed order with every entry timestamped
1980-01-01, so repacking twice yields identical bytes;
`ParseFixtureTests.The_committed_fixture_still_matches_its_generator` compares the committed bytes
against the generator on every run.

**The escape grammar is ECMA-376's, not an observation.** Part 1 §22.9.2.19 defines `ST_Xstring`
as a string in which a character may be written `_xHHHH_` with four hex digits, and defines the
literal underscore as `_x005F_`; FS-01 §5 restates it and pins the single-pass reading. Nothing in
the escape table above is a claim about Excel's behaviour, and **no expectation in this fixture is
measured from Excel** — every one is derived from that grammar, from FS-01 §5's own sentences, or
from the package's own markup. The decoded column was computed by hand from the grammar and is
restated in the assertions, so the two are double entry rather than a tautology. The one thing
Excel is consulted about is whether these bytes load at all, which is §"Ground truth" below.

The theme part declares twelve `a:clrScheme` slots with twelve **distinct** values, so a reader
that resolved `@theme="4"` to the wrong slot cannot pass by coincidence, and one
`a:fontScheme` with `Cambria` / `Calibri` as the major / minor latin faces (§6.4). Beside those
two faces it carries an empty `a:ea` and `a:cs` in each font collection and a placeholder
`a:fmtScheme`, none of which anything here reads — they are the rest of what `CT_FontCollection`
and `CT_BaseStyles` require, and without them desktop Excel will not load the workbook at all
(see §"Ground truth").

No `styles.xml`: nothing in §5 resolves through the style table, and the run colours resolve
through the theme and the default legacy palette instead.

## Ground truth

**Desktop Excel opens this file** (`opens` in [`spec/excel-verdicts.json`](../../../excel-verdicts.json),
observed on 16.0.20326). Nothing about the *expectations* is measured from Excel — see the
paragraph above: the escape grammar is ECMA-376's and the readings are FS-01 §5's. Excel is here
only as the check that these bytes are a workbook and not an accident, which is the whole job of
that ledger (`spec/fixtures/README.md` §1).

It did not always. The first cut of this fixture was **refused** — the ledger caught it the day
the fixture landed and carried it as `refuses-undeclared` until RE-155. The cause was entirely in
`xl/theme/theme1.xml`, and it was two independent omissions rather than one:

| omission | schema | Excel 16.0.20326, that omission alone |
|---|---|---|
| no `a:ea` / `a:cs` beside `a:latin` | `CT_FontCollection` requires all three | refuses |
| no `a:fmtScheme` after the two schemes | `CT_BaseStyles` requires it | refuses |
| both supplied | — | **opens** |

Each row was probed on its own, so neither is inferred from the other. The shared-strings table
still declares `count="3" uniqueCount="2"` over sixteen entries — deliberately wrong, per §3, and
**not** part of the refusal: a build with honest counts and the old theme is still refused.

## Assertions

`tests/Rendlio.Ooxml.Tests/RichTextFixtureTests.cs`:

1. Every `si` decodes to the runs in the tables above, **byte-exact** — asserted as a whole table
   so a new case cannot be added without an expectation.
2. The table has 16 entries, not the 3 the `sst` attributes declare.
3. `si` 8's first run carries all nine `RunProperties` members; its second run carries `null`.
4. `si` 9's `FontName` is the theme's minor latin face and its `Color` is `accent1`.
5. Exactly **one** W2009 for the workbook, though two `si` entries mention legacy properties and
   one of them mentions four; `F-PARSE-rich-text` has both an `approximated` and a `rendered`
   occurrence, and the `approximated` count is 1.
6. `si` 12's underline is `Single` and exactly one W2010 names `rPr/u/@val`.
7. `si` 13 has one run and its text holds no part of the `rPh`.
8. The `is` in `B2` decodes identically through the same reader.
9. Enumerating the table twice yields reference-equal entries (§3's shared references).

`tests/Rendlio.Ooxml.Tests/SharedStringReaderTests.cs` covers the W8101 cap with a lowered limit
and the FS-12 §6 checkpoint cadence; `tests/Rendlio.Ooxml.Tests/XStringEscapesTests.cs` covers the
decoder as a unit, including the shapes it would be uneconomical to put in a workbook.

`tests/Rendlio.Ooxml.Tests/ExcelVerdictFixturePackageTests.cs` pins §"Ground truth" instead: that
the committed `xl/theme/theme1.xml` still carries the two constructs whose absence was measured to
make Excel refuse this package — `a:ea`/`a:cs` beside `a:latin` in both font collections, and an
`a:fmtScheme` after the two schemes with its four style lists filled — and that the ledger still
records `opens`. Nothing in Rendlio reads any of it, so no other test in this tree goes red if it
disappears.

## Expectation at this milestone

No `expected.ir.json`. §5 produces a `RichText`, and nothing puts one into a cell yet — §4.3's
value reader is a later work item, and the IR that would carry these strings is FS-08's. The
assertions are therefore at the model level, which is where FS-01 §5's contract lives. Add the
golden IR when the values child and the layout front land.
