# NUM/bool-error

**Exercises:** FS-02 §13 — `TRUE`/`FALSE`, the canonical error literals and the blank cell: the three
value kinds §2's table marks "bypasses format". §18 rows 45 and 46 verbatim, then FS-01 §4.3's whole
15-kind list and both blank shapes.

**Registered under:** `F-NUM-bool-error` (FS-02).

## Intent

**Two subjects, and the second is why the codes vary.** The first is the literal each kind renders.
The second is §13's word *entirely* — "ignoring the format code entirely" — which an expectation
stated only under `0.00` could not observe: it could not tell "the format is ignored" from "the format
happened not to matter". So some cells carry a code that would render something else if it were
consulted: a coloured text section, `General`, a coloured literal-only section. Their expectations are
the same literal and `colorOverride: null`, which is what makes the ignoring visible.

Twenty-two cells, one per row from `A1` down:

| cell | value | format code | expected | what it reaches |
|---|---|---|---|---|
| `A1` | `TRUE` | `0.00` | `TRUE`, class Boolean | §18 row 45 |
| `A2` | `#DIV/0!` | `0.00` | `#DIV/0!`, class Error | §18 row 46 |
| `A3` | `FALSE` | `0.00` | `FALSE` | the other boolean |
| `A4` | `TRUE` | `[Red]"x"@` | `TRUE`, no colour | "entirely" reaching the colour modifier and a text section |
| `A5` | `FALSE` | `General` | `FALSE` | "entirely" reaching §11 |
| `A6`–`A18` | `#NULL!` … `#PYTHON!` | `0.00` | the literal | FS-01 §4.3's remaining thirteen, in that table's order |
| `A19` | error `Unknown`, text `#WHAT!` | `0.00` | `#WHAT!` | §13's Unknown row — the source text FS-01 preserved (§4.3, W1018) |
| `A20` | error `Unknown`, text `#WHAT!` | `[Blue]@` | `#WHAT!`, no colour | the same, with a code that would have rendered otherwise |
| `A21` | (no `<v>`) | `0.00` | nothing, class Blank | §2's Blank row |
| `A22` | (no `<v>`) | `[Red]"n/a"` | nothing, class Blank | the case worth stating: a literal-only section renders `n/a` for a *number* (§7 step 11) and nothing at all here |

`A2` plus `A6`–`A18` are §4.3's fourteen spelled literals with no repeats and no omissions; `A19`
is the fifteenth kind. Every case asserts `numericHashEligible: false` — §17 rule 1 for booleans, and
OPEN-5's M1 default for errors (see Ground truth).

The driver's value encoding for the Unknown rows is the convention §13's carrier needs:
`{"kind":"error","error":"Unknown","text":"#WHAT!"}`. The fourteen spelled kinds carry no `text`,
because their literal is not data — it is what §13 says they render.

**Where the `text` comes from in a real conversion.** This driver states it, because a
`spec/fixtures/NUM/*` case is an engine-tier expectation and the engine is a leaf (FS-00 §4) — so
these cases cannot show that a *parse* supplies it, and for a while nothing did: FS-01 §4.1 had no
member for an unrecognised literal, and the composition §13 describes was unbuildable (FS-01
**OPEN-30 (e)**). It is settled: `CellValue.Error.Literal` is the model half, and
`Fs01Fs02ErrorLiteralCompositionTests` parses **this workbook** and formats `A19`/`A20` through the
real engine with nothing but what the reader produced. Whichever tier you are reading, that suite is
the one that ties the `text` field here to a file on disk.

## Ground truth

**FS-02 §13 and §2's table, which are normative, plus §18 rows 45 and 46, which are Excel-verified.**
`A1` and `A2` are those two rows. The error literals are FS-01 §4.3's own table, quoted by §13 as
"the full FS-01 §4.3 list"; the booleans are §13's "invariant, never localised"; the blanks are §2's
"absent `<v>` → empty output, class Blank" and §13's "empty segment list, class Blank".

**Narrow columns: §13 answers OPEN-5 for M1, and this fixture ships that answer.** FS-02 **OPEN-5**
is *"Error values in too-narrow columns: hash, clip, or shrink"*, and §13's own words are
*"Narrow-column behaviour is OPEN-5 (**M1 default: clip, never hash**)"* — §17 rule 1 states it from
the other side ("Booleans are never hashed; errors per OPEN-5 (M1: clip)"). All this module can decide
is the permission, so every case here asserts `numericHashEligible: false`; the measuring and the
clipping are FS-03's. No case asserts a clipped string, because producing one would be a scope
violation rather than a missing assertion, and the *measurement* OPEN-5 asks for (a `#DIV/0!` in a
one-character column, printed from Excel) is not in this fixture and is not claimed by it.

**Alignment is asserted as the class, not as a position.** §13 says the two kinds are centred and
§17's alignment paragraph is where that becomes a layout rule — "Boolean and Error → centre" under
general alignment. The engine tier has no cell geometry, so these cases assert `class: Boolean` /
`class: Error`; the FS Fixtures table's "centred alignment class in the IR" assertion is the FS-03
call-site tier and is **deferred to it**, which this paragraph records rather than leaves implied.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs` — six OPC parts, one `numFmt` and
one `cellXfs` entry per distinct code (five entries over twenty-two cells), and one cell per case
naming its entry. Booleans are `t="b"` with `<v>1</v>`/`<v>0</v>`, errors are `t="e"` with the literal
in `<v>`, and a blank is an empty `<c>` element with a style and no value — the shapes FS-01 §4.3
reads each kind from. ZIP entries are written in a fixed order with every entry timestamped
1980-01-01, so the bytes are reproducible; `NumFixtureRegeneration` compares the committed bytes
against what the generator produces, and `spec/excel-verdicts.json` pins them by SHA-256.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: refuses-by-design

**Desktop Excel refuses this workbook, and the reason is the fixture's own subject: seven of the
fifteen error kinds §13 requires are literals Excel itself will not load from a `t="e"` cell.**
Measured and bisected, not assumed — the unpublished oracle-probe record FS-02-num-fixture-load §9
records the run at **Excel 16.0.20326** with FS-13 §2.2's settings, one fresh Excel instance per
candidate. Each construct was probed **alone**, in an otherwise ordinary one-cell package:

| construct probed alone | Excel |
|---|---|
| a `t="b"` cell under `0.00` | opens |
| an empty `<c>` cell under `0.00` | opens |
| a custom `numFmt` whose code is `General` | opens |
| `[Red]"x"@`, `[Red]"n/a"`, `[Blue]@` | opens |
| `#NULL!` `#DIV/0!` `#VALUE!` `#REF!` `#NAME?` `#NUM!` `#N/A` `#GETTING_DATA` | opens |
| **`#SPILL!` `#CALC!` `#FIELD!` `#CONNECT!` `#BLOCKED!` `#PYTHON!`** | **refuses** |
| **`#WHAT!`** (a literal outside the fourteen — §4.3's `Unknown`) | **refuses** |

So the refusal is caused by **seven literals across eight cells** — `A13`–`A18`, one per modern
literal, plus `A19` and `A20`, which both carry `#WHAT!` under different codes — and by nothing else
in the package. Every other construct opens on its own. (Seven is the count of *literals*, which is
what `spec/excel-verdicts.json` and the probe record state; eight is the count of *cells*, because
`#WHAT!` appears twice. The two numbers are not in conflict and neither is checked mechanically, so
they are spelled out here rather than left to be re-derived.)

**Why the fixture keeps them.** FS-01 §4.3's fifteen kinds and FS-02 §13's "full list" are the
requirement, and `Unknown` exists precisely for a literal the table does not name. A fixture that
dropped the seven Excel refuses would assert §13 for the half of its list that predates dynamic
arrays and say nothing about the half that does not — and `Unknown`, whose whole reason to exist is
an unrecognised literal, could not be exercised at all. This is the same shape as
`PARSE/cell-types-all`, whose refusal is likewise caused by cells that are FS-01's own branches, and
the same reasoning `spec/fixtures/README.md` gives for the verdict being a *declaration* rather than a
requirement.

**What the refusal is not evidence of.** It says nothing about whether Excel *renders* `#SPILL!` in a
cell — it plainly does, from a formula — only that this build will not load one as a cached `t="e"`
value with no formula behind it. And it says nothing about what Excel prints for the eight literals it
does load: no case here claims an Excel-rendered oracle, and §13's normative text is the ground truth.

## Expectation at this milestone

All twenty-two cases are **render tier**: each asserts the exact segment list, the value class, the
colour override (none, on every one — that is §13's "entirely") and hash eligibility (false, on every
one), plus that the case is silent: §13 bypasses the format code, and every code here is valid
anyway, so no W21xx fires. They run through `ExpectedStringsFixtureTests`, the shared driver for
every `spec/fixtures/NUM/*/expected-strings.json`, and through
`NumberFormatCultureInvarianceTests.Every_fixture_case_produces_the_same_result_under_a_hostile_ambient_culture`,
which re-runs the same theory data under a comma-decimal host and under tr-TR — the second of which
is what §13's "never localised" needs, since `TRUE` carries the `I` a Turkish fold would move.

What a fixture case cannot say lives in
`tests/Rendlio.NumberFormats.Tests/BooleanErrorBlankTests.cs`: that the canonical list is every
`ExcelError` member but `Unknown` (so a fifteenth spelled kind cannot be added untested), that each
literal survives five differently-shaped codes rather than the one its cell carries, and the argument
contract for an `Unknown` error that arrives without its source text.
