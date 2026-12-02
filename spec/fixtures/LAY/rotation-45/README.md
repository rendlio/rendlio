# LAY/rotation-45

**Exercises:** FS-03 **§8.6 steps 1–5** — the signed-angle mapping `@textRotation` → θ, step 1's
division into unrotated lines, step 2's rotated bounding box `w′`/`h′`, step 3's transform, step 4's
handoff of `h′` to §3.2 auto row height, and step 5's emission: every angled cell's runs are
`fillPath` ops of their glyph outlines through that transform. Also the entries that go with it —
`F-LAY-rotation` **`rendered`** on each of the five angled cells, and one **`W3017`** for the sheet
with count **6** (six runs over five cells; `A2`'s hard break makes it two).

**Registered under:** `F-LAY-rotation` (FS-03 — "text rotation 1–180").

## Intent

One A4 portrait sheet. **No `cols` span at all**, so every column is §2.3's absence-path default —
64 px, 48 pt, `wIn` = 45 pt. That is not decoration: the sheet needs five columns on one page, and
five 20-character columns are 543.75 pt against an A4 portrait body of 494.48 pt, so the fifth angle
would land on page 2 and the row would stop being a comparison. Five default columns are 240 pt.
Both rows are 60 pt with `customHeight="1"`, four default rows, so an upright two-line block at 11 pt
sits inside its cell with room to spare and §8.10's wrapper is owed by nothing here.

| cell | `@textRotation` | θ | text | what it pins |
|---|---|---|---|---|
| `A1` | absent (0) | — | `rotated` | the unrotated control: no `F-LAY-rotation` entry at all |
| `B1` | 45 | **+45** | `rotated` | the middle of §8.6's first half |
| `C1` | 90 | **+90** | `rotated` | the first half's end — cos θ is exactly 0, so `h′` is exactly `wB` |
| `D1` | 91 | **−1** | `rotated` | the value one past it, and a whole quarter turn away in angle |
| `E1` | 180 | **−90** | `rotated` | the second half's end — the mirror of `C1`, not a continuation past it |
| `A2` | 45 | **+45** | `one` + U+000A + `two` | step 1's division: `hB` is two line heights, so both terms of step 2 move |

**Why 45, 90, 91 and 180.** They are not four points on one arc. §8.6 maps 1–90 to `θ = +v` and
91–180 to `θ = −(v − 90)`, so 90 and 91 are *adjacent attribute values* a whole quarter turn apart in
angle, and 180 is `−90` — the mirror of 90 rather than a continuation past it. Every plausible
mis-reading of that table (one sign; one half applied to the wrong range; the two halves meeting at
180 instead of at 0) agrees with the FS at 45 and disagrees at one of the other three.

Every cell states `vertical="top"`, so a divided block grows downwards from a fixed edge: under
§8.3's default `bottom` the block's *last* line would be pinned and adding a line would move the
first, which makes "the second line is one line height below the first" — the sentence these tests
read `hB` off — harder to state than it needs to be.

The hard break in `A2` is written as the numeric character reference `&#10;` rather than as a literal
newline byte, for the reason `LAY/wrap-hard-lf`'s README gives: a literal U+000A inside an element is
subject to XML's own line-ending normalization, and `&#10;` is U+000A after normalization has already
run, on every conforming parser.

`rotated` rather than a shorter word so that its advance is several times the line height. `wB` and
`hB` being far apart is what makes a `w′`/`h′` that confused the two visible; with a three-letter
word the two are within a third of a point of each other and the `C1` identity says nothing.

## What this fixture does *not* exercise, and why

**A face with no outlines.** FS-06 §13 reads TrueType `glyf` records and not CFF charstrings, so an
`OTTO` face gives step 5 nothing to flatten and the cell falls back to an upright drawing recorded
`F-LAY-rotation` `unsupported` with `CellContentLayout.RotationNoOutlinesDetail`. This workbook
cannot reach that arm and neither can any other in `spec/fixtures/`: every one states Calibri 11, no
face FS-06 §2 bundles is CFF-flavoured, and §1 admits one only through `--fonts-dir` or the opt-in
system scan. Pinning it would mean shipping a font, which `spec/fixtures/README.md` does not do, so
the arm is **stated rather than measured** — FS-03 §8.6's own paragraph says so in the same words,
and only `RotationReportDetailTests` holds it, by its wording.

**The decoration arm of OPEN-45.** No cell here is underlined or struck, so the fourth `fillPath` the
row describes is never emitted from this workbook. That is deliberate rather than an oversight:
OPEN-45 is open, and a golden of the reading it *currently* implements would have to be regenerated
by the discovery PR that closes it — a measured fixture moved by a change of mind rather than by a
change of behaviour. The row names `RotatedRuns.Quadrilateral` as the one expression a ruling moves,
and `RotationCellPassTests.An_underlined_angled_cell_turns_its_rule_with_the_block_rather_than_across_it`
is what holds it meanwhile, at the pass's own boundary where no golden is owed.

**The stacked value 255.** §8.6's stacked paragraph splits on grapheme clusters and emits upright
`text` ops; FS-03's own `rotation-stacked` row is that work's to commit. Nothing here states 255.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `RotationFixtures.Workbook` in
`tests/Rendlio.Layout.Tests/RotationFixtures.cs` from the `Rendlio.Model` records the fixture is
declared as. Six parts (one worksheet), no theme part (`spec/fixtures/README.md` §3), Normal font
Calibri 11, packed **stored** (§4); the committed bytes are compared against the generator on every
run. Regenerate with

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --no-build -f net10.0 --filter FullyQualifiedName~RotationFixtureRegeneration
```

**`-f net10.0` is not optional** — the project multi-targets and two test hosts would otherwise write
this `input.xlsx` concurrently with two runtimes' deflate tables. Re-probe
`spec/excel-verdicts.json` afterwards.

## Excel verdict

**Desktop Excel opens it** — build 16.0.20326, recorded in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) and obtained by handing the committed
bytes to `tools/fixture-verdicts -- probe`. `textRotation` is an ordinary `CT_CellAlignment`
attribute and every value here is inside its own `0–180` domain; a sheet with no `cols` element is
what Excel itself writes for a sheet whose columns were never resized. Nothing in the package is out
of contract.

## Assertions

`tests/Rendlio.Layout.Tests/RotationFixtureTests.cs`:

1. Row 1 draws five upright ops of one word, at one size, on one baseline, with one advance — so the
   only thing that differs between the five cells is the angle, and the page carries no `fillPath`,
   no cell clip, and exactly one page.
2. §8.6 step 2's two formulas hold at each of the four angles, evaluated over the `wB` and `hB` this
   workbook really produced: `wB` is the drawn advance read off the IR and `hB` is the gap between
   `A2`'s two baselines. Both quarter turns swap the sides **exactly** — `cos 90°` is 0 in
   `DegreeTrig`'s table rather than 6e-17 — which matters because `h′` is what §3.2 step 4 will
   round **up** to a whole 96-dpi pixel, and a ceiling has no tolerance to absorb a representation
   step with.
3. `A2` draws two ops one line height apart, and its two-line block's box is strictly larger than the
   one-line block's on both axes.
4. Exactly one `F-LAY-rotation` aggregate, `unsupported`, count 5, its locations `A2 B1 C1 D1 E1`
   (FS-09 §6 orders them) — `A1` is not among them — and the run raises no `W3xxx` at all.
5. `CellContent.RotatedHeightPt` is the number §3.2's seam will read: laid out directly through
   `CellContentLayout`, `C1` publishes exactly `wB` and `A1` publishes nothing. `C1` rather than `B1`
   because at 45° sin and cos are equal, so `h′` of `(wB, hB)` and of `(hB, wB)` are the same number
   and a pass holding its two arguments the wrong way round would pass.

`RotatedBlockTests` and `DegreeTrigTests` hold the arithmetic itself — every angle in `[−90, 90]`,
the corner extrema against the formulas, rigidity, the sign of the turn on a y-down page, and the
table of sines the whole section rests on.

## Expectation at this milestone

`expected.ir.json` is the canonical IR (FS-08 §6) of the workbook as laid out today: one page
holding §12's layer 1, its body clip frame, and layer 6 — **one `text` op and six `fillPath` ops**.
The `text` op is `A1`, the unrotated control; the six paths are the five angled cells' runs, `A2`
contributing two because its hard break divides it (§8.6 step 1 divides at U+000A whatever
`wrapText` says). No `clipRect` beyond the body frame: every turned box fits the cell it is anchored
in, so §8.10 owes no wrapper on this page. Layers 2 (§7's gridlines) and 5 (§9's borders) are
implemented; this workbook declares neither printed gridlines nor a border, so they contribute
nothing here. Layer 3 (§12's cell fills) is implemented as well, and this workbook declares no
filled cell, so it contributes nothing here. Layer 4 — FS-04's CF geometry — is still its own
child's, and it will regenerate this golden when it lands. Layer 7 — §14's drawing frames — is
wired, and draws nothing here: no painter is composed at this milestone, and this workbook anchors
no frame.

**Reading a golden of coordinates.** Before §8.6 step 5 this file was seven `text` ops and could be
read for the words drawn and the baselines they sat on; it is now 253 kB of path coordinates and
cannot. That is the cost the flattening imposes and it is the size half of FS-03's **OPEN-12**,
measured rather than argued. Two things follow for anyone changing this fixture. The golden now
moves under any change to `Rendlio.Text.GlyphOutlineSource`, to a bundled face's bytes, or to the
shaper's placement — none of which is §8.6 — so a diff here is not by itself a rotation defect. And
the claims that used to be legible in it are held by assertions instead: `RotationFixtureTests` reads
the ink's bounds back out of the paths and checks them against `w′`/`h′` for each angle, which is
what the coordinates would have to be read for.
