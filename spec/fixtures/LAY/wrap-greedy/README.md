# LAY/wrap-greedy

**Exercises:** FS-03 §8.5 **step 2** — the greedy fill at the places where Excel ends a line, and the word
wider than its line, which is cut where the line is full — together with step 1 running before it, §8.4's indent narrowing the width the fill fills to, and
§8.2's `justify` and `distributed` reaching the section without stating `wrapText`.

**Registered under:** `F-LAY-wrap` (FS-03 — "wrap text"), with `F-LAY-halign-justify` on two
cells.

## Intent

One A4 portrait sheet, four twenty-character columns (116.76 pt, `wIn` = 113.76 pt) and two 90 pt
rows — six default rows each, so a filled block of up to six lines sits inside its cell.

| cell | states | text | what it pins |
|---|---|---|---|
| `A1` | `wrapText="1"`, `vertical="top"` | prose, no hard break | the fill itself: three lines, each the longest prefix of units that fits |
| `B1` | the same | prose + U+000A + prose | step 1 **then** step 2: the LF ends line 1 with room to spare, and each half is filled on its own |
| `C1` | the same | one unbreakable token | step 2's last clause: cut between two characters where the line is full, in two lines, as Excel prints it |
| `D1` | `horizontal="justify"`, `vertical="top"` | `A1`'s text | it wraps without stating it: filled identically to `A1`, and each line but the last goes from margin to margin |
| `A2` | `wrapText="1"`, `horizontal="left"`, `indent="4"` | `A1`'s text | §8.4's "indent reduces `wIn` for wrapping": the same text in the same column, divided in **different** places |
| `B2` | `wrapText="1"`, `vertical="top"` | two numbers with hyphens | a line ends behind a hyphen, between two digits as well, where UAX #14 keeps the number whole |
| `C2` | the same | two years with an en dash | a line does not end behind an en dash, where UAX #14 lets it: the first year would still fit the line |
| `D2` | `horizontal="distributed"`, `vertical="top"` | `A1`'s text | the same fill as `D1`; the last line is one word, which has no blank to stretch, and stands in the middle |

Four columns and not six because six of these widths is 700.56 pt against a body of 494.48 pt, and
the sheet would paginate; the cells that are variations on `A1` sit under it or under `D1`
instead, in the column they are compared with, so the golden shows one text filled to three widths
at one x origin.

`vertical="top"` on every cell so a divided block grows downwards from a fixed edge: under §8.3's
default `bottom` the block's *last* line would be pinned and adding a line would move the first one,
which makes "the second line is one line height below the first" a harder sentence to read off the
golden than it needs to be. Same reason as `wrap-hard-lf`.

## What the fill produced, and why these strings

`A1`'s three lines are `wrap this line of text `, `over as many lines as it ` and `takes`. The
trailing space on the first two is not a slip: a space ends the word it follows, and it weighs nothing
when the fill asks whether the word still fits (§8.5 step 2, measured).

`B1`'s first line is `first half of the text` with **no** trailing space. That break is step 1's: the
LF is dropped rather than shaped, and the fill adds nothing to a line step 1 had already closed.

`A2` is the same prose as `A1` under a four-unit indent. It takes three lines too, and each ends elsewhere:
`wrap this line of `, `text over as many `, `lines as it takes`. The line *count* is deliberately not the
evidence: a count can move for a reason that has nothing to do with the indent, and where the breaks fall cannot.

## What does not start a line

UAX #14 requires a break at U+000B, U+000C, U+0085, U+2028, U+2029 and a lone CR. Excel starts no line at any
of them (FS-03 OPEN-40, printed on 31 December 2026), and neither does this engine: a line feed is the only
character that ends a line whatever room is left.

## What this fixture does *not* exercise, and why

**Step 1 under `wrapText=0`.** That is `wrap-hard-lf`'s.

**§8.7's shrink.** `shrinkToFit="1"` with `wrapText="0"` under one of these alignments is the one
cell where §8.5 and §8.7 both apply, and `shrink-to-fit`'s `Cases!C1` is where that pair is pinned.

**A display of more than one piece.** Every cell here is an `inlineStr` under `numFmtId 0`, so its
display is a single stretch of text and the fill is asked about one string. A number-format code that
puts a skip (`_x`) between two stretches gives the same cell several, each beginning where the last
one left the line — FS-03 OPEN-41's question. It is not put in a workbook because it needs no file:
the shape is a number format and an alignment, so `CellContentLayoutTests` builds it as a model and
reads the drawn lines back, and a golden here would only pin Carlito's advances to a rule that is
about widths in general.

**Everything the other layers draw.** No borders, no fills, no gridlines, no header/footer and no
theme part (`spec/fixtures/README.md` §3) — the golden here is of §12's layer 6 and its clip alone,
so the layers §7 and §9 own contribute nothing to it.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `WrapShrinkFixtures.Workbook` in
`tests/Rendlio.Layout.Tests/WrapShrinkFixtures.cs` from the `Rendlio.Model` records the fixture is
declared as. Six parts (one worksheet), no theme part, Normal font Calibri 11, packed **stored**
(§4); the committed bytes are compared against the generator on every run. Regenerate with

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --no-build -f net10.0 --filter FullyQualifiedName~WrapShrinkFixtureRegeneration
```

**`-f net10.0` is not optional** — the project multi-targets and two test hosts would otherwise write
this `input.xlsx` concurrently with two runtimes' deflate tables. Re-probe
`spec/excel-verdicts.json` afterwards.

## Excel verdict

**Desktop Excel opens it**, and prints the lines this golden has (31 December 2026) — build 16.0.20625, recorded in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) and obtained by handing the committed
bytes to `tools/fixture-verdicts -- probe`. Everything in the package is an ordinary
`CT_CellAlignment` value — `wrapText`, `horizontal="justify"`, `horizontal="distributed"`,
`indent="4"` — and `&#10;` inside an `inlineStr` is exactly what Excel itself writes for Alt+Enter
text; nothing in it is out of contract.

## Assertions

`tests/Rendlio.Layout.Tests/WrapShrinkFixtureTests.cs`:

1. `A1` draws exactly the three lines above, each inside `wIn`, all at one x, one line height apart —
   and their concatenation is still the stored string, so the fill chose break positions and edited
   nothing.
2. `B1`'s first line ends at the LF with room to spare and carries no trailing space; both of its
   filled lines are inside `wIn`.
3. `C1` is cut into two lines that each fit `wIn`, and no cell of the page is clipped — with `F-LAY-wrap`
   `rendered`, no detail, and no `W3xxx`. `B2` and `C2` draw exactly Excel's lines:
   `you can call us at 010-`, `1234-5678 or at 010-`, `9876-5432`, and `for all the years `, `1990–2020 or so`.
4. `D1` and `D2` are divided identically to `A1`, every line of both but the last goes from the left margin of the column
   to the right one, `D1`'s last begins at the left and `D2`'s stands in the middle, and `F-LAY-halign-justify` is
   `rendered`.
5. `A2` is divided in different places than `A1`, every line fits the narrowed width, and the offset
   between them is §8.4's own **measured** unit — `indent × 3 × adv(U+0020)` in the workbook's
   `Normal` font (OPEN-2, resolved 2026-11-28), with the space advance read off `A1`'s own first
   line rather than restated. Reading it at the cell is still sound because this workbook states
   Normal = Calibri 11 and both cells are in it, so the advance measured there *is* the Normal one;
   on a workbook whose cells departed from Normal the two would part, and the assertion would have
   to say which it meant.

## Expectation at this milestone

`expected.ir.json` is the canonical IR (FS-08 §6) of the workbook as laid out today: one page
holding §12's layer 1, its body clip frame and layer 6 — **twenty-one** `text` ops, being
`3 + 2 + 2 + 3 + 3 + 3 + 2 + 3` (`A1` to `D1`, then `A2` to `D2`, in emission order). Layers 2 (§7's gridlines)
and 5 (§9's borders) are implemented; this workbook declares neither printed gridlines nor a border,
so they contribute nothing here. Layer 3 (§12's cell fills) is implemented as well, and this
workbook declares no filled cell, so it contributes nothing here. Layer 4 holds data bars and
sparklines, and this workbook states none. Layer 7 — §14's drawing frames — is wired, and draws
nothing here: this workbook anchors no frame.

**It is regenerated by anything that moves Carlito's advances**: every break position here is the outcome of a shaped width, not a number this fixture
states.
