# LAY/wrap-greedy

**Exercises:** FS-03 §8.5 **step 2** — "compute UAX #14 line-break opportunities over the logical
string; greedy fill: place the longest prefix of break-units whose shaped width ≤ `wIn − indentPt +
EPS`; a single break-unit wider than the line is placed alone and overflows (clipped by §8.10)" —
together with step 1 running before it, §8.4's indent narrowing the width the fill fills to, and
§8.2's two M4 rows reaching the section without stating `wrapText`. This is also the fixture
**FS-03 OPEN-40** will land in once its two questions are measured.

**Registered under:** `F-LAY-wrap` (FS-03 — "wrap text"), with `F-LAY-halign-justify` on the two M4
cells.

## Intent

One A4 portrait sheet, four twenty-character columns (108.75 pt, `wIn` = 105.75 pt) and two 90 pt
rows — six default rows each, so a filled block of up to six lines sits inside its cell and only the
cell the fill cannot narrow carries §8.10's wrapper.

| cell | states | text | what it pins |
|---|---|---|---|
| `A1` | `wrapText="1"`, `vertical="top"` | prose, no hard break | the fill itself: three lines, each the longest prefix of units that fits |
| `B1` | the same | prose + U+000A + prose | step 1 **then** step 2: the LF ends line 1 with room to spare, and each half is filled on its own |
| `C1` | the same | one unbreakable token | step 2's last clause: placed alone, overflows, clipped — and still `rendered` |
| `D1` | `horizontal="justify"`, `vertical="top"` | `A1`'s text | §8.2's "implies wrap even if wrapText=0": filled identically to `A1`, and still `approximated` + `W3010` for the justification it does not do |
| `A2` | `wrapText="1"`, `horizontal="left"`, `indent="4"` | `A1`'s text | §8.4's "indent reduces `wIn` for wrapping": the same text in the same column, divided in **different** places |
| `D2` | `horizontal="distributed"`, `vertical="top"` | `A1`'s text | §8.2's "like justify": the same fill and the same fallback as `D1` |

Four columns and not six because six of these widths is 652.5 pt against a body of 494.48 pt, and
the sheet would paginate; the three cells that are variations on `A1` sit under it or under `D1`
instead, in the column they are compared with, so the golden shows one text filled to three widths
at one x origin.

`vertical="top"` on every cell so a divided block grows downwards from a fixed edge: under §8.3's
default `bottom` the block's *last* line would be pinned and adding a line would move the first one,
which makes "the second line is one line height below the first" a harder sentence to read off the
golden than it needs to be. Same reason as `wrap-hard-lf`.

## What the fill produced, and why these strings

`A1`'s three lines are `wrap this line of text `, `over as many lines as it ` and `takes`. The
trailing space on the first two is not a slip: UAX #14's LB7 does not break *before* a space, so a
space is glued to the end of the unit it follows, and step 2 measures "the longest prefix of
break-units" — units, whole. Whether Excel measures the same prefix is **OPEN-40 (b)**, and this
fixture pins the FS's own words until the rig answers.

`B1`'s first line is `first half of the text` with **no** trailing space. That break is step 1's: the
LF is dropped rather than shaped, and the fill adds nothing to a line step 1 had already closed.

`A2` is the same prose as `A1` under a four-unit indent, and it takes **four** lines —
`wrap this line of `, `text over as `, `many lines as it `, `takes` — where `A1` takes three, and
the difference that matters is still where each one ends (`wrap this line of `, not
`wrap this line of text `). The line *count* is deliberately not the evidence: a count can move for
a reason that has nothing to do with the indent, and where the breaks fall cannot. Here it moved for
one that does — FS-03 **OPEN-2** was measured on the rig on **2026-11-28** and one indent unit went
from 2 × to 3 × a space advance
([`docs/internal/oracle-probes/FS-03-open-2-3-4-5.md`](../../../../docs/internal/oracle-probes/FS-03-open-2-3-4-5.md) §2),
which takes four further spaces off this cell's filled width (9.9473 pt on Carlito 11) and pushes
`many lines as it ` onto a line of its own.

## Open decision

**FS-03 OPEN-40** — the two things §8.5 step 2 does not say. Both are questions about Excel, not
about the FS, and both move a line count, so they move a row height (§3.2 step 3) and a page count.

1. **Mandatory opportunities.** UAX #14's LB4/LB5 *require* a break at U+000B, U+000C, U+0085,
   U+2028, U+2029 and CR, and `Rendlio.Text`'s API reports which opportunities are mandatory. This
   release does **not** read that flag: step 2 is a fill that chooses among opportunities by width,
   and step 1 is where §8.5 names what ends a line unconditionally — "literal LF (U+000A)", exactly
   one character. So those characters reach the shaper exactly as they do in a cell that does not
   wrap. Nothing is approximated on that reading, so no entry and no `W3xxx` is owed for it.
2. **Trailing spaces** are inside the measured prefix, per LB7, as described above.

**The rig task, for whoever runs it.** Two cells in one Excel print:

- A wrapped cell whose text is `before` + U+2028 + `after` in a column wide enough for both, beside
  the same text with U+0085 and with a lone CR. If Excel starts a new line at any of them, the
  characters join §8.5's unconditional set and this module reads `LineBreakUnit.Mandatory`.
- A wrapped cell in a column exactly wide enough for `word word` and not for `word word ` — the
  trailing space of the second unit is the only thing between the two readings, so whether Excel puts
  the third word on line 1 settles it.

**Only the discovery PR amends FS-03's OPEN-40 row.** This fixture is the probe and the documented
reading; nothing here encodes a measured answer.

## What this fixture does *not* exercise, and why

**Step 1 under `wrapText=0`.** That is FS-03 OPEN-7 and it has its own workbook, `wrap-hard-lf`,
whose whole sheet is the pair of cells the rig task compares. The two are separate files rather than
two sheets of one because OPEN-7's task is stated over a whole file ("observe Excel print"), and
because a step-1 golden that moved every time the fill changed would stop being evidence about
step 1.

**§8.7's shrink.** `shrinkToFit="1"` with `wrapText="0"` under one of these M4 alignments is the one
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

**Desktop Excel opens it** — build 16.0.20326, recorded in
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
3. `C1` is one op wider than `wIn`, is the page's only cell clip, and that clip is `wIn` wide by the
   row's own height — with `F-LAY-wrap` still `rendered`, no detail, and no `W3xxx`.
4. `D1` and `D2` are divided identically to `A1`, every line of both starts on their column's left
   inner edge, and `F-LAY-halign-justify` is `approximated` with `W3010`.
5. `A2` is divided in different places than `A1`, every line fits the narrowed width, and the offset
   between them is §8.4's own **measured** unit — `indent × 3 × adv(U+0020)` in the workbook's
   `Normal` font (OPEN-2, resolved 2026-11-28), with the space advance read off `A1`'s own first
   line rather than restated. Reading it at the cell is still sound because this workbook states
   Normal = Calibri 11 and both cells are in it, so the advance measured there *is* the Normal one;
   on a workbook whose cells departed from Normal the two would part, and the assertion would have
   to say which it meant.

## Expectation at this milestone

`expected.ir.json` is the canonical IR (FS-08 §6) of the workbook as laid out today: one page
holding §12's layer 1, its body clip frame, layer 6 — **seventeen** `text` ops, being `3 + 3 + 1 +
3 + 4 + 3` (`A1`, `B1`, `C1`, `D1`, `A2`, `D2`, in emission order, and the four are `A2`'s under
OPEN-2's wider indent) — and one `save`/`clipRect`/`restore` around `C1`. Layers 2 (§7's gridlines) and 5 (§9's borders)
are implemented; this workbook declares neither printed gridlines nor a border, so they contribute
nothing here. Layer 3 (§12's cell fills) is implemented as well, and this workbook declares no
filled cell, so it contributes nothing here. Layer 4 — FS-04's CF geometry — is still its own
child's, and it will regenerate this golden when it lands. Layer 7 — §14's drawing frames — is
wired, and draws nothing here: no painter is composed at this milestone, and this workbook anchors
no frame.

**It will also be regenerated when OPEN-40 is measured**, and by anything that moves Carlito's
advances: every break position here is the outcome of a shaped width, not a number this fixture
states.
