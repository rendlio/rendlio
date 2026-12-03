# LAY/shrink-to-fit

**Exercises:** FS-03 §8.7 — the shrink-to-fit search, its 1 % quantization, its provisional 1 pt
floor and the `W3011` that floor raises — and the half of §8.1's hash trigger that only §8.7 can
answer, "no shrink-that-fits". This is also the discovery fixture for **FS-03 OPEN-4**.

**Registered under:** `F-LAY-shrink` (FS-03 — "shrink-to-fit").

## Intent

Two A4 portrait sheets, one row each.

### Sheet `Widths` — OPEN-4's own geometry

One twenty-character string (`shrink to fit please`) in three columns, every cell stating
`shrinkToFit="1"` and nothing else. The widths are the ones OPEN-4's discovery task names:

| cell | stated width | px | pt | inner width `wIn` | size §8.7 chose | outcome |
|---|---|---|---|---|---|---|
| `A1` | `4.25` | 30 | 22.5 | 19.5 pt | **2.53 pt** (23 %) | shrank and fits |
| `B1` | `2.875` | 20 | 15 | 12 pt | **1.54 pt** (14 %) | shrank and fits |
| `C1` | `1.375` | 10 | 7.5 | 4.5 pt | **1 pt** (the floor) | floor reached, still too wide → clipped, `W3011` |

The stored widths are not round character counts, and could not be: §2.2's forward formula is
`Truncate((256·w + Truncate(128/MDW)) / 256 · MDW)`, so at MDW 7 an integer character count lands on
`7n + 5` px — 12, 19, 26, 33 — and misses all three of 30/20/10. They are the formula solved for the
pixel value instead, and `The_shrink_columns_are_the_pixel_widths_OPEN_4s_task_names` checks each one
back through the real `GridMath` rather than trusting that sentence.

**The three sizes are outcomes, not inputs.** Nothing in the generator states 2.53, 1.54 or 1 — the
workbook states three widths and one string, and §8.7's twenty-iteration search chooses. They are
therefore a joint statement about this release's Carlito advances *and* this release's OPEN-4
constants, and they move when either does — as they did on **2026-11-28**, when OPEN-4's rig run
replaced step 3's 0.25 pt quantum with 1 % of the cell's own size and the first two sizes moved from
2.5 and 1.5 pt onto the percent grid. The two that shrank are whole percents of 11 pt (23 % and 14 %);
the third is the floor, which is a different kind of number and is still provisional.

### Sheet `Cases` — the rules around the search

| cell | states | text | what it pins |
|---|---|---|---|
| `A1` | `shrinkToFit` | `ok` | §8.7 step 1's early exit: already fits at 11 pt, nothing searched, size unchanged |
| `B1` | `shrinkToFit` | two lines split by U+000A | "shrinks so the **widest** line fits" — one size for the cell, chosen by the longer line |
| `C1` | `shrinkToFit` **and** `wrapText` | one long line | §8.7's precondition `wrapText=0`, failed: not shrunk and not reported. It is §8.5's fill that makes it fit — the pieces are still 11 pt, which is what "§8.7 left this cell alone" looks like now the other section is implemented |
| `D1` | `shrinkToFit` | the number `123456789012345` in the 30 px column | §8.1's "no shrink-that-fits": the number is **sized down instead of hashed** |

`D1` is the one cell whose behaviour changed when §8.7 landed. Before it, §8.1's clause was read as
"no shrink *asked for*" and such a cell rendered its number unshrunk; the clause as FS-03 writes it
asks whether a shrink *fits*, which is a question only §8.7 can answer. The other arm of that clause
— a number no size carries, which hashes after all — is not in this workbook: it needs a format code
sixty digits wide, which would make the fixture about FS-02 rather than about §8.7, so it is asserted
over a hand-built model in `CellContentLayoutTests` instead.

## Open decision

**FS-03 OPEN-4** — "Shrink-to-fit minimum size and step quantization". Discovery task, verbatim:
*"Fixture LAY/shrink-to-fit: very long strings in 30/20/10 px cells; measure rendered glyph sizes in
Excel PDF output"*. This workbook is that fixture, at those three widths.

**The rig ran on 2026-11-28** — driver `tools/oracle-probe/fs03-open-2-3-4-5.ps1`, readings in
[`docs/internal/oracle-probes/FS-03-open-2-3-4-5.md`](../../../../docs/internal/oracle-probes/FS-03-open-2-3-4-5.md)
§4 — and settled one of this row's two halves. The three questions it was run against, and what came
back:

1. **What is Excel's floor?** **Not 1 pt, and not yet known.** At a 72 pt base Excel rendered 1.2 and
   0.24 pt, an order of magnitude below `LayoutConstants.ShrinkToFitFloorPt` — so it does not stop
   where this release does. But those cells are the only non-monotonic ones in either sweep (a
   *wider* column produced a *smaller* size) and the only ones that are not whole percents of their
   base, so they refute 1 pt without measuring a replacement. The constant **stays at 1 pt** and
   **OPEN-4 is narrowed to this question alone**. A number fitted to those three cells would be
   invented, not read.
2. **What is Excel's quantum?** **1 % of the cell's own font size** — `LayoutConstants` now holds
   `ShrinkToFitQuantumFraction = 0.01` where it held `ShrinkToFitQuantumPt = 0.25`. Thirteen distinct
   sizes off an 11 pt sweep are each a whole percent of 11; two of them sit 0.09 and 0.10 pt from the
   nearest quarter-point, which is outside the export's own ±0.06, so **0.25 pt is refuted rather
   than merely unconfirmed**. The confirmation is a second sweep at a **72 pt** base, where 1 % is
   0.72 pt — six times the export's quantum — and nine monotonic cells come out at exactly 2, 4, 5,
   7, 8, 10, 13, 16 and 19 %.
3. **Does Excel clip or overflow at the floor?** Not separable from (1) while the floor is unknown;
   §8.7 step 4's "render at floor, clip" stands and `C1` is still where it is visible.

The floor may not be tuned for any reason other than a further reading — moving it to make a golden
or a rendered page look better would replace a documented provisional number with an undocumented
invented one, and this golden would then encode the guess. The quantum moved in the change that
measured it, and this fixture's golden and the size table above were regenerated in that same commit.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `WrapShrinkFixtures.Workbook` in
`tests/Rendlio.Layout.Tests/WrapShrinkFixtures.cs` from the `Rendlio.Model` records the fixture is
declared as. Seven parts (two worksheets), no theme part (`spec/fixtures/README.md` §3), Normal font
Calibri 11, packed **stored** (§4); the committed bytes are compared against the generator on every
run. Regenerate with

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --no-build -f net10.0 --filter FullyQualifiedName~WrapShrinkFixtureRegeneration
```

**`-f net10.0` is not optional** — the project multi-targets and two test hosts would otherwise write
this `input.xlsx` concurrently with two runtimes' deflate tables. Re-probe
`spec/excel-verdicts.json` afterwards.

## Excel verdict

**Desktop Excel opens it** — build 16.0.20326, recorded in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) and obtained by handing the committed
bytes to `tools/fixture-verdicts -- probe`. `shrinkToFit` is an ordinary `CT_CellAlignment`
attribute, the `col/@width`s are ordinary doubles, and nothing in the package is out of contract.

## Assertions

`tests/Rendlio.Layout.Tests/WrapShrinkFixtureTests.cs`:

1. The three columns are the pixel widths OPEN-4's task names, checked through `GridMath`.
2. One string in three columns takes three sizes, each a whole percent of the cell's own 11 pt
   except the floor cell, none below the floor, all below the stated 11 pt.
3. `A1` and `B1`'s advances are inside their inner boxes; `C1`'s is not, and `C1` is the only cell on
   the page carrying §8.10's clip wrapper.
4. Exactly one `W3011`, `info`, naming `C1` — not one per shrunk cell — with `F-LAY-shrink` carrying
   a `rendered` row for the cells that shrank cleanly and an `approximated` row for that one.
5. `Cases` cell by cell: `A1` unchanged at 11 pt, `B1` two lines at one size chosen by the longer,
   `C1` excluded by §8.7's preconditions — several ops, every one of them still 11 pt, concatenating
   back to the stored string.
6. `D1` draws digits rather than `#` repeats, at a size whose advance fits the inner box.

## Expectation at this milestone

`expected.ir.json` is the canonical IR (FS-08 §6) of the workbook as laid out today: two pages, each
holding §12's layer 1, its body clip frame, and layer 6 — three `text` ops on `Widths` and seven on
`Cases`, `C1` being three of them since §8.5 step 2 divides it. Layers 2 (§7's gridlines) and 5
(§9's borders) are implemented; this workbook declares neither printed gridlines nor a border, so
they contribute nothing here. Layer 3 (§12's cell fills) is implemented as well, and this workbook
declares no filled cell, so it contributes nothing here. Layer 4 — FS-04's CF geometry — is still
its own child's, and it will regenerate this golden when it lands. Layer 7 — §14's drawing frames —
is wired, and draws nothing here: no painter is composed at this milestone, and this workbook
anchors no frame. It was regenerated on 2026-11-28 when OPEN-4's quantization reported, which is the
point of the fixture, and it will be regenerated again if the floor half of that row ever does.
