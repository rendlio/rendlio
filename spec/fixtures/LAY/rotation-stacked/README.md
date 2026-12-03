# LAY/rotation-stacked

**Exercises:** FS-03 **§8.6's stacked paragraph** — `@textRotation="255"` split into UAX #29 grapheme
clusters, each cluster shaped in isolation and centred in a column as wide as the widest of them,
stacked top to bottom at a pitch of one `lineHeight`, and emitted as ordinary upright `text` ops; the
column placed by §8.2, §8.3 and §8.4; and `clusters × lineHeight` published to §3.2 auto row height.
Also **FS-06 §8** through the cell geometry FS-03 computes for it: underline and strikethrough as
`fillRect` ops after the run they cross, and the accounting kinds' span, which is FS-03's `wIn` less
§8.4's indent.

**Registered under:** `F-LAY-stacked` (FS-03 — "vertical stacked text (255)"). The decorations here
are occurrences of FS-06's own `F-TXT-underline`, `F-TXT-strike` and `F-TXT-vertical`, which
`TextDecorator` and `TextShaper` record; this section records neither of them a second time.

## Intent

Two A4 portrait sheets, one page each. Every row is 60 pt with `customHeight="1"` — four default
rows — so a four-cluster stack at 11 pt is 53.7 pt inside a 58.5 pt `hIn` and §8.10's wrapper is owed
by nothing here. Four `font` records that differ only in `u` and `strike`; one family, Calibri 11,
because §8.6 is about a column of clusters and FS-06 §8 about a rectangle beside a run, and a second
family would add a W5003 to the report without moving either.

### Sheet `Stacked` — §8.6's own paragraph

**No `cols` span at all**, so every column is §2.3's absence-path default: 64 px, 48 pt, `wIn` = 45 pt.
A narrow column is what makes §8.2's three edges visibly different for a block one cluster wide.

| cell | alignment | text | what it pins |
|---|---|---|---|
| `A1` | 255, `general`, top | `Text` | four clusters, one op each, pitch = `lineHeight`; the column at the left inner edge |
| `B1` | 255, `center`, top | `Text` | the column centred in `wIn` — §8.2 placing a block, not a line |
| `C1` | 255, `right`, top | `Text` | the column against the right inner edge |
| `D1` | 255, `general`, top | `e` + U+0301 + `x` | **three code units, two clusters** — the segmentation itself |
| `A2` | 255, `general`, center | `Text` | §8.3 halving the slack for a block of `clusters × lineHeight` |
| `B2` | 255, `general`, bottom | `Text` | §8.3 spending all of it |
| `C2` | 255, `left`, top, `indent="2"` | `Text` | §8.4 moving the column inside its own inner edge |

**Why `D1` is the cell that matters.** Every other cell here would be divided identically by a split
on code units, on code points or on characters — `Text` is four of each. `e` + U+0301 is one grapheme
cluster and two code units, so a stack of three ops would mean the combining acute took a pitch of
its own and was drawn on a baseline one line height below the letter it belongs to. It is the only
cell in the workbook whose op count is a claim about *which* segmentation ran, and the segmentation
is FS-06's (`GraphemeSegmenter`), never derived in the layout stage.

**Why four clusters and not two.** FS-06 §9 places cluster *k* at `stackTop + Ascent × sizePt +
k × pitch` — a multiplication, deliberately, because binary64 addition is not associative and a loop
carrying `previous + pitch` forward lands somewhere else the further down it goes. The two agree at
`k = 0` and `k = 1` and part company after, so a two-cluster subject would pin nothing about which of
them a change had left behind.

### Sheet `Decorated` — FS-06 §8 through §8.1–§8.5

Four 20-character columns (145 px, 108.75 pt, `wIn` = 105.75 pt): `A2` has to divide into more than
one line, and `B1`'s accounting span has to be visibly wider than the run it is *not* measured from.

| cell | font | alignment | what it pins |
|---|---|---|---|
| `A1` | `u` (single) | top | one `fillRect` **after** the `text` op, spanning `wRun` at the run's own origin |
| `B1` | `u="singleAccounting"` | `left`, `indent="2"` | the span is `wIn − indent`, starting one indent inside the inset — FS-03's number, not `wRun` |
| `C1` | `strike` | top | the one rule *above* the baseline, and at a height §8 gives no floor |
| `D1` | `u` (single), 255 | top | §8 over §9: one rule per cluster, each after its own cluster |
| `A2` | `u` (single), `wrapText="1"` | top | one rule per line §8.5 divided, each spanning that line's own advance |

**`B1` is the DoD's case.** FS-06 §8's span table gives the two accounting kinds "full cell content
width (cell inner rect minus FS-03 text insets and indent)" and says outright that the span arrives
from the caller — every term of it is FS-03's §2 cell rect, §8.1 insets and §8.4 indent, and FS-06
owns no notion of a cell at all. So the number under test is one this front computes and hands over,
and the assertion reads it against the indent measured on the *other* sheet, off the stacked column
`C2` moved. Two consumers of one indent, rather than a re-run of the expression that produced it.

## What this fixture does *not* exercise, and why

**Decorations on an angled run.** Neither FS-03 §8.6 nor FS-06 §8 states a rule for one — that is
FS-03 **OPEN-45**, and §8.6 step 5 has now landed, so the question is live: the implemented reading
turns the rule's rect with the block and emits it as a fourth `fillPath`. Nothing here states an
angle, so nothing here reaches it. The *stacked* arm is not open at all — §8 draws "after the
corresponding `TextRun`" and §9 emits one per cluster, which is what this fixture's own `B1`
measures — and `LAY/rotation-45` is where the angled arm lives.

**A stacked cell whose rich runs differ.** FS-06 §9 places a stack from a single size and a single
ascent, so a stack of differently styled runs has no baseline the FS states; such a cell is drawn in
the cell font and records `F-LAY-stacked` `approximated`. Every cell here is a single plain run, so
the entries below are all `rendered`; `CellContentLayoutTests` pins the demotion over a model built
by hand, which is where a rich-text cell can be stated without a second workbook.

**§8.2's `fill` and `centerContinuous` over a stacked cell, and §8.8's spill.** All three are FS-03
**OPEN-44** — rules written about repeating, joining or overflowing a horizontal *string*, which a
column of clusters is not. The implemented readings are recorded in that row.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `StackedFixtures.Workbook` in
`tests/Rendlio.Layout.Tests/StackedFixtures.cs` from the `Rendlio.Model` records the fixture is
declared as. Seven parts (two worksheets), no theme part (`spec/fixtures/README.md` §3), Normal font
Calibri 11, packed **stored** (§4); the committed bytes are compared against the generator on every
run. Regenerate with

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --no-build -f net10.0 --filter FullyQualifiedName~StackedFixtureRegeneration
```

**`-f net10.0` is not optional** — the project multi-targets and two test hosts would otherwise write
this `input.xlsx` concurrently with two runtimes' deflate tables. Re-probe
`spec/excel-verdicts.json` afterwards.

A generator of its own rather than more arms in `RotationFixtures`: the two §8.6 angled fixtures
share one `styles.xml` written from one positional array, and appending four `font` records to it
would move both their committed workbooks, both their goldens and both their verdict rows for a
change neither has anything to do with.

## Excel verdict

**Desktop Excel opens it** — build 16.0.20326, recorded in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) and obtained by handing the committed
bytes to `tools/fixture-verdicts -- probe`. `255` is `ST_CellAlignment`'s own token for vertically
stacked text, `u` and `strike` are ordinary `CT_Font` children, and Excel writes all three whenever a
person stacks a cell or underlines one. The `e` + U+0301 cell is an inline string carrying
well-formed XML text. Nothing in the package is out of contract.

## Assertions

`tests/Rendlio.Layout.Tests/StackedFixtureTests.cs`:

1. `A1` draws one upright op per cluster at the cell font's own size, consecutive baselines exactly
   one line height apart, and every baseline equal to `first + k × pitch` — the formula rather than
   an accumulation.
2. Every cluster's *centre* is the same x and its advances differ, so the column lines up the middles
   and not the left edges; the column's left is where §8.2's `left` rule put it.
3. `D1` draws two ops for three code units, the first carrying `e` + U+0301, and the run raises
   nothing beyond FS-06 §3's one metric substitution — so the claim rests on a mark that was drawn.
4. §8.2's three edges, each against the box it measures from; §8.4's indent moves `C2`'s column
   inside its own inner edge and leaves `A1`'s on it.
5. §8.3's three placements: `centre − top` is half the slack and `bottom − top` is all of it, over a
   block of `clusters × lineHeight`.
6. `CellContent.StackedHeightPt` — §3.2's seam, which the IR does not carry — is
   `clusters × lineHeight`, and `LineCount` is the cluster count, so a consumer multiplying either by
   the cell's line height gets one answer. `D1`'s is two pitches and not three.
7. FS-06 §8 on the `Decorated` page, by op index: rule after run for all five cells; `A1` spans
   `wRun`; `B1` spans `wIn − indent` from one indent inside the inset and is more than twice the
   run's own advance; `C1` sits above the baseline at a height that differs from the underline's,
   which is §8's stated floor asymmetry; `D1` is text/rule per cluster with each rule under its own
   cluster's baseline; `A2` is text/rule per line with each rule spanning its own line.
8. The report: `F-LAY-stacked` `rendered` count 8 beside `F-TXT-vertical` count 8, `F-TXT-underline`
   count 4, `F-TXT-strike` count 1, nothing this front decides at any other status, no
   `F-LAY-rotation` entry at all, and no `W3xxx`.

`StackedFixtureRegeneration` holds the committed bytes against the generator, the golden against the
engine, the two runs against each other (FS-03 §1's determinism), and every declared `cellXfs` and
`fonts` index against what the real FS-01 style read resolves for it.

`VerticalStackTests`, `GraphemeSegmenterTests` and `DecorationTests` in `Rendlio.Text.Tests` hold the
arithmetic itself — the segmentation, §9's three placements and §8's geometry table.

## Expectation at this milestone

`expected.ir.json` is the canonical IR (FS-08 §6) of the workbook as laid out today: two pages, each
holding §12's layer 1 and its body clip frame, and layer 6 — 26 `text` ops on the `Stacked` page,
and on the `Decorated` page 9 `text` ops with 9 `fillRect` rules interleaved after the runs they
cross. Those 9 are what the cell table above adds up to: `A1`, `B1` and `C1` one each, `D1` four (a
cluster apiece) and `A2` two (a line apiece). **A census of the file reports 10 `fillRect`s on that
page and 1 on the other**, because §12's layer 1 draws each page's background with one; subtract it
before comparing. Layers 2 (§7's gridlines) and 5 (§9's borders) are implemented; this workbook
declares neither printed gridlines nor a border, so they contribute nothing here. Layer 3 (§12's
cell fills) is implemented as well, and this workbook declares no filled cell, so it contributes
nothing here. Layer 4 — FS-04's CF geometry — is still its own child's, and it will regenerate this
golden when it lands. Layer 7 — §14's drawing frames — is wired, and draws nothing here: no painter
is composed at this milestone, and this workbook anchors no frame.

**One number in it is provisional and is named where it lives.** The accounting rules' vertical
offset and edge gap are FS-06 **OPEN-5** — named constants in one place, and the run that measures
them regenerates this golden. It is not approximated in the report: a conversion that followed an FS
whose own number is still to be measured is not a conversion that deviated from the FS.

**§8.4's indent unit was the second such number and is one no longer.** FS-03 **OPEN-2** was resolved
on the rig on **2026-11-28** — one indent unit is **3 ×** the space advance of the workbook's `Normal`
font, where the provisional rule said 2 × the *cell* font's — and that run regenerated this golden.
Seven numbers moved, every one of them by the same 4.9736 pt: `C2` carries `indent="2"`, so the rule
gains one Normal space advance per unit, and Carlito's space at 11 pt is 2.4868 pt. Six moved right —
the four cluster `xPt`s of `C2`'s column and the `x`/`xPt` of its `singleAccounting` rule — and the
seventh, that rule's `w`, moved the other way, because §8 spans it `wIn − indent` and a wider indent
narrows it. That opposed pair is the whole of the change: no other coordinate on either page moved.
Record: [`docs/internal/oracle-probes/FS-03-open-2-3-4-5.md`](../../../../docs/internal/oracle-probes/FS-03-open-2-3-4-5.md) §2.
