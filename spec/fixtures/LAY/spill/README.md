# LAY/spill

**Exercises:** FS-03 §8.8 — overflow into neighbours. Its four-row direction table, each clause of
its cell-by-cell admission walk, the two edges that stop that walk, and the classes of cell the
section never reaches.

**Registered under:** `F-LAY-spill` (FS-03 — "text overflow into neighbours").

## Intent

§8.8 verbatim: "Applies only to: FS-02-classified **text** (never numbers/dates — §8.1 hash rule),
`wrapText=0`, no shrink, rotation = 0, not merged, cell's own value non-empty, text wider than
`wIn`. 1. Spill direction(s): left-aligned → right; right-aligned → left; center → both, half the
overhang each side; `fill`/`centerContinuous` → never. 2. A neighbour admits spill iff it has **no
cached value/inline string** (style-only cells admit spill) and is not part of a merged range and is
not hidden (width 0 blocks nothing — skip over it, it contributes 0 width). Extend cell by cell
until the first non-admitting cell or the edge of the page strip. 3. Allowed paint rect = the union
of the own inner box and the admitted neighbours' full widths, then clipped to the page body."

Three A4 portrait sheets of 10-character columns (56.25 pt each), which makes eight of them 450 pt
against 494.4756 pt of printable body and nine of them 506.25 pt — so a sheet whose used range is
nine columns of extent is exactly two strips. That is what makes the strip-edge probe on `Edges` a
**page** boundary and not the used range's end.

| sheet | row | what it probes | allowed rect |
|---|---|---|---|
| `Directions` | 1 | `left-aligned → right`; B and C admit, D holds a value | A's inner left → D's left edge |
| `Directions` | 3 | `right-aligned → left`; D and C admit, B holds a value | C's left edge → E's inner right |
| `Directions` | 5 | `center → both`; D and F admit, C and G hold values | D's left edge → F's right edge |
| `Directions` | 7 | a number: §8.8's first precondition excludes it, so it takes no neighbour however it is drawn (§8.1's hinting budget hashes it — see below) | A's own inner box, and the hash fits it |
| `Admission` | 1 | "style-only cells admit spill": B has a style and no value, C has one | one column |
| `Admission` | 3 | "is not part of a merged range": D3:E3 stops it although it holds nothing | two columns |
| `Admission` | 5 | step 5's mutual stop: A and D both spill right and meet exactly | two columns each |
| `Edges` | 1 | "width 0 blocks nothing": C is hidden, so B and D are both admitted | two columns |
| `Edges` | 3 | "or the edge of the page strip": I is admitted, J is on the next strip | one column |
| `Edges` | 5 | the last column of the second strip **and** of the used range — nowhere to spill at all, at an edge §4.2 derived (OPEN-46) | J's own inner box |
| `Edges` | 7 | §8.5 step 4's control: the same text wrapped, which never spills | A's own inner box |

**Every row but the first carries text wider than any set its clause admits**, so each of them owes
§8.10's wrapper and the wrapper's rect names exactly the columns that clause admitted — a clause
that stopped one column early or late shows as a rect of a different width rather than as nothing at
all. `Directions` row 1 is the deliberate exception: its text fits the widened rect, so §8.10's
"cells whose content provably fits skip the clip" applies, and the evidence that the cell spilled is
the **absence** of a wrapper that would otherwise be its own 53.25 pt box.

`Admission` row 3's merged range is `D3:E3` rather than `C3:D3` so that the merge clause admits two
columns where the value clause of row 1 admits one: no two clauses of the walk are satisfied by the
same number. The range holds no value of its own, so it is not the "no cached value" clause in
disguise either.

## Open decisions

**FS-03 OPEN-46** — §4.2's five significance clauses ask only about the cell itself, so a cell whose
text overflows into columns nothing else touches is trimmed to its own column and §8.10 clips it at
an edge this engine derived rather than one the workbook drew. Whether Excel widens the automatic
print range for overflow text is unmeasured in both directions. `Edges` row 5's J is that shape
exactly — J is the last column §4.2 kept, and `J5`'s own text is more than four times its width — so
the row earns one `F-LAY-spill` **`approximated`** occurrence naming OPEN-46, and it is the only cell
in this workbook that does. **Row 3 is the control that makes the distinction observable**: `H3` also
runs out of columns rather than meeting a value, but it runs out at the I|J page break *inside* the
range, which Excel prints against too — so it takes the ordinary `rendered` occurrence and nothing
more. The nine rows that stop at a value or a merged range are the other control. A third silent
case this workbook does not hold is the grid's own bound — a leftward overflow from a range that
begins at column `A` reaches no cell, so OPEN-46's question has no subject there and the record
requires a column to exist past the edge; `CellSpillTests` and `CellContentLayoutTests` carry that
pair, because it takes a sheet whose range starts somewhere other than `A` to state the contrast and
this one's starts at `A`. No golden moves for any of it: a report entry is not an op.

**FS-03 OPEN-42** — §8.8 step 2 lists "is not hidden" among the admission conditions and then says a
width-0 column "blocks nothing — skip over it", and the two read opposite ways for a hidden column
that holds a value. The implementation is the parenthesis as written: a column of no width is neither
admitted nor the first non-admitting cell, whatever it holds. `Edges` row 1's hidden column holds
nothing, so this workbook does not encode an answer to that row; the case is pinned by
`tests/Rendlio.Layout.Tests/CellSpillTests.cs` instead, and the measurement that closes the row is
the oracle rig's.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `MergeSpillFixtures.Workbook` in
`tests/Rendlio.Layout.Tests/MergeSpillFixtures.cs` from the `Rendlio.Model` records the fixture is
declared as. Eight parts (three worksheets), no theme part (`spec/fixtures/README.md` §3), Normal
font Calibri 11, packed **stored** (§4); the committed bytes are compared against the generator on
every run. Regenerate with

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --no-build -f net10.0 --filter FullyQualifiedName~MergeSpillFixtureRegeneration
```

**`-f net10.0` is not optional** (the project multi-targets and two hosts would race one file), and
re-probe `spec/excel-verdicts.json` afterwards.

## Excel verdict

**Desktop Excel opens it** — build 16.0.20326, recorded in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) and obtained by handing the committed
bytes to `tools/fixture-verdicts -- probe`. `mergeCells` sits in `CT_Worksheet`'s sequence after
`sheetData` and before `pageMargins`, and `cols` carries `customWidth` beside every `width` and
`hidden="1"` on the one column that states it — an out-of-order group or a bare `width` would be a
repair prompt rather than an open.

## Assertions

`tests/Rendlio.Layout.Tests/SpillFixtureTests.cs` — one per row of the table above, plus:

1. Every cell §8.8 let out of its own box is one `F-LAY-spill` `rendered` occurrence, and nine of
   them are, named sheet by sheet: the cells that overflow with **nothing** admitted (`Edges` row
   5's J, and the wrapped A7) earn none, because no neighbour took their text.
2. `Edges` row 5's J is instead the one `F-LAY-spill` **`approximated`** occurrence — the walk ran
   out of print range rather than being refused (OPEN-46 above) — and the id carries those two
   statuses and no third. The wrapped A7 earns neither: §8.8's wrap precondition excludes it before
   any walk runs.
3. §8.8 raises no `W3xxx` at all — it has no warning row in FS-03's table and none may be
   invented (FS-00 §15 rule 2), and `Admission`'s range does not cross a page break. That holds
   **with** the entry above: FS-00 §15 rule 2 owes a feature occurrence and not a code. The workbook
   raises **no W3xxx of any section's** — it carried exactly one, §8.1's, between 2026-12-03 and
   2026-12-04; see the note below.

**`Directions!A7` hashes, stopped hashing on 2026-12-03 (RE-1368), and hashes again since 2026-12-04
(RE-1435).** Its General display is 58.228 pt in a 53.25 pt inner box — over by 4.978 pt across
eleven advances. RE-1368's hinting budget was `11 × 0.75 = 8.25 pt`, which admitted that overhang, so
§8.1 declined FS-02 §17 rule 4, the digits were drawn, §8.10 clipped them at A's own inner edge, and
one `F-NUM-hash-fill` `approximated` occurrence and one **W3022** recorded the deviation. RE-1435
bounded the budget by **one whole advance of the compared line** — FS-03 **OPEN-57**'s own "second
bound", 2.7769 pt here (the `.`) — because 4.978 pt of leading clip removed very nearly the whole of
the leading `1` and the page read `.23457E+14`: a *wrong number*, where the hash it replaced at least
announced itself. So rule 4 applies again, the box holds nine `#`, §8.10 needs no wrapper (a hash
display fits by construction), and rule 4's own sentence keeps the report silent. OPEN-57 still owns
the rig measurement that would replace both bounds.

What this row exists to pin is §8.8's first precondition, which is a statement about the FS-02
**class** and not about the width: a numeric cell takes no neighbour however it is drawn. Between the
two dates above the row could make a *stronger* claim as well — a number genuinely wider than its
box, with two empty neighbours beside it, taking neither — and a hashed display cannot, because
hashes fit their box and so are never asking to spill. That stronger witness now lives in
`tests/Rendlio.Layout.Tests/HashHintingBudgetFixtureTests.cs`
(`A_rescued_number_is_drawn_wider_than_its_box_and_still_takes_no_neighbour`), over a synthetic sheet
whose cell the bound still rescues. The golden moved for this one cell and for nothing else, both
times.

`tests/Rendlio.Layout.Tests/CellSpillTests.cs` carries the clauses no workbook here declares: the
shrink, rotation and stacked preconditions, `justify`/`distributed` (which state no `wrapText` and
still never spill, §8.5 step 4), and step 1's two "never" rows.

## Expectation at this milestone

`expected.ir.json` is the canonical IR (FS-08 §6) of the workbook as laid out today: four pages
(`Directions`, `Admission`, and `Edges`'s two strips), each holding §12's layer 1, its body clip
frame, and layer 6 with §8.10's per-cell wrappers. Layers 2 (§7's gridlines) and 5 (§9's borders)
are implemented; this workbook declares neither printed gridlines nor a border, so they contribute
nothing here. Layer 3 (§12's cell fills) is implemented as well, and this workbook declares no
filled cell, so it contributes nothing here. Layer 4 — FS-04's CF geometry — is still its own
child's, and it will regenerate this golden when it lands. Layer 7 — §14's drawing frames — is
wired, and draws nothing here: this workbook anchors no frame.
