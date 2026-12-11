# `TXT/linebreak-uax14`

**Exercises** — FS-06 §12's line-break opportunities: UAX #14 at Unicode 15.1.0, with the number
tailoring of the annex's §8.2 Example 7, over the shapes a spreadsheet actually holds.

**Feature ids** — `F-TXT-linebreak`.

**Warning codes** — none. FS-00 §8 closes the W5xxx set and §12 adds no code to it; the one deviation
§12 owns — the dictionary languages — is a compat-report entry made by the consumer at the point of
use, and none of the seven cells here carries such a script.

**Open items** — FS-06 OPEN-16, which is about neither half of this fixture directly: §12 is
conformant to UAX #14, this directory proves that, and whether Excel agrees is a separate question
for the oracle rig. No constant here is provisional.

## What is in here

| file | what it is |
|---|---|
| `input.xlsx` | one sheet, seven inline-string cells `A1`–`A7`, one line-breaking question each |
| `LineBreakTest.txt` | **Unicode's own conformance data**, 15.1.0, whole and unedited — 10,274 cases |
| `LineBreakTest.LICENSE.txt` | the licence the file above is published under (ADR-017) |
| `manifest.json` | the vendored file's provenance, in the shape `spec/dependency-policy.json` reads |

There is no golden IR. The unit of this fixture is a `(start, length)` into a string, which is not an
IR op and has no place in one: FS-06 §12 hands break units to FS-03 §8.5, which decides where the
lines fall and then asks §6 to shape each one. Assertions instead, in
`tests/Rendlio.Text.Tests/LineBreakFixtureTests.cs` and `LineBreakConformanceTests.cs`.

## The two halves, and why both

**`LineBreakTest.txt` is the oracle for the algorithm.** UAX #14 has no other executable one, and a
subset of it could not tell a reader whether the rows were chosen before or after the implementation
failed them — so it is here whole, its SHA-256 pinned by the suite, and every one of its 10,274 cases
is asserted. It is also what pins the tailoring: the file's own header says the cases use the number
tailoring of §8.2 Example 7, which is the tailoring FS-06 §12 takes and gives its reasons for. If
that choice were ever reversed, several hundred rows would go red at once rather than row heights
drifting quietly.

**The workbook is the oracle for the *question*.** Conformance says the rules are right; it says
nothing about whether the units a spreadsheet's text comes out in are the ones a reader wants. Each
cell below is written out as its units rather than as a count, so a rule that fused two or split one
names itself.

| cell | text | units | the rule that decides it |
|---|---|---|---|
| `A1` | `Rendlio Sheets renders` | `Rendlio ` · `Sheets ` · `renders` | LB18 breaks **after** a space, so the space stays with the unit it follows — which is what makes a greedy fill measure the right prefix |
| `A2` | `$1,234.56` | `$1,234.56` | Example 7's number pattern, whole. Under the annex's default LB25 this offers interior opportunities and a narrow column could put `.56` on its own line |
| `A3` | `2026-09-05` | `2026-09-05` | LB21 holds the break before each `-`; Example 7's `( OP \| HY ) × NU` holds it after. A date is the single commonest thing in a spreadsheet column |
| `A4` | `person(s) welcome` | `person(s) ` · `welcome` | LB30 — the annex's own example. `(` may not start a line after a letter, and LB13 keeps `)` off one |
| `A5` | `state-of-the-art` | `state-` · `of-` · `the-` · `art` | LB21 again, and the case that shows it is not a blanket "never break at a hyphen": nothing prohibits the break **after** one, so this is where a line may fall |
| `A6` | `no<U+00A0>break` | `no<U+00A0>break` | U+00A0 is `GL`, not `SP`. LB12/LB12a make the whole thing one unit — the difference between this cell and `A1` is one invisible character |
| `A7` | `中文` | `中` · `文` | `ID` falls through to LB31, so every pair of ideographs is an opportunity. FS-06 §10 does not bundle a CJK font; where the *breaks* are is a separate question from whether a glyph exists |

`A6`'s text is declared in `tests/Rendlio.Text.Tests/TextFixtures.cs` with the no-break space as a
`\u00A0` escape, for the reason `TXT/vertical-255`'s is declared with escapes: what the fixture means
has to be a property of the declaration rather than of what a font drew in someone's terminal. The
committed workbook is read back and its seven cells held to those declarations, so the character
cannot be lost in the round trip with every other assertion still green.

## Excel

**Desktop Excel opens this workbook.** Observed, not assumed: probed over COM with
`dotnet run --project tools/fixture-verdicts -- probe --path spec/fixtures/TXT/linebreak-uax14/input.xlsx`
against Excel 16.0.20326, and recorded in `spec/excel-verdicts.json` pinned to these bytes. Nothing
in the package is meant to be refused; it is the same shape this fixture's `TXT/` siblings carry,
from the same generator.

That is the only claim about Excel this directory makes, and it is deliberately a narrow one. FS-06
§12 is a classification, not a rendering: the units in the table above say where a line **may** fall,
and where Excel actually puts one is a different question that needs a column narrow enough to force
a wrap and a printed page to read the answer off. That is FS-06 OPEN-16 and the oracle rig's job, not
this fixture's — so `input.xlsx` states no column width, and nothing here is evidence about Excel's
wrapping.

## Ordering with FS-03

FS-06 §12 classifies; FS-03 §8.5 step 2 decides. The greedy fill that consumes these units needs the
column width, the indent and a shaped advance, none of which appear anywhere in this directory —
so `input.xlsx` states no column width and the assertions make no claim about where a line falls.
When §8.5's soft-wrap half lands, this workbook is the input its end-to-end assertion can use.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 0** where `rendlio sheets convert` answers
**exit 2**, and that difference is stated rather than accidental (FS-09 §5, FS-09 **OPEN-6**).
`F-TXT-cjk` is this workbook's only `unsupported` id, and FS-09 §5 rules it outside a diagnose: its
refusal is "no face in this run's resolved stack covers these characters" (FS-06 §10) — a fact about
the **host's fonts** rather than about the file, so the same bytes would diagnose one way on a box
carrying a CJK face and another without it.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the difference cannot quietly stop being true.
