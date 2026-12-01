# column-fit — does the leftmost printed column still fit the page, and in how many pages?

FS-03 §2.1's MDW decides every column width in a sheet, and §2.1 says why that is delicate: hinting
can move it by a pixel, and "one pixel of MDW moves every column". So the acceptance question for
any change to §2.1's calibration table is the same two-part measurement on a real workbook — **does
the column still fit the printable width at 100 %, and does the sheet still paginate to the same
number of pages?**

One half of that is a field of a shipped report; the other half is in no output at all, and that is
the reason this script exists.

| wanted | where it is | how |
|---|---|---|
| the workbook's total page count | compat report, `pages.count` | one conversion |
| a **per-sheet** page count | compat report, `sheets[].pages` | the same conversion — an optional field, absent wherever nothing paginated |
| whether content overflows the printable width | nowhere | `--emit-ir`, then the ink's right edge against the body clip |
| a column's printed width | nowhere | `--emit-ir`, and only where FS-03 clipped a cell |

`sheets[].pages` is FS-09 §2's amendment of 2026-11-27 (RE-1145): stated for every sheet a run
paginated, omitted where none did — a `diagnose` run, or a sheet layout never considered. So the
page-count half costs one whole-workbook conversion, and this script reads it there; where the
field is absent it falls back to `pages.count` from a `--sheets`-scoped run, which is the route it
used before the field existed. `--sheets` is still the documented way to scope a run, and the
report echoes it back in `options.sheets`.

The geometry half has no field anywhere, and an IR page states `widthPt`, `heightPt` and `ops`
without saying which sheet produced it, so it is read from one scoped conversion per sheet.

## The two readings, and which sheets give which

**Reading 1 — the ink's right edge. Works on any sheet that paints text.** Every page opens with
FS-03's body clip, whose `x + w` is the right edge of the printable area. Each `text` op states its
`x` and its glyphs' advances, so the rightmost point any glyph reaches is a sum. Ink past the body
edge is content the page cuts off — which is what "the column overflows the page" looks like from
here, and it is the reading that answers a wrapped, spilling text column.

**Reading 2 — a clipped cell's box. Works only where the IR carries one.** When FS-03 §8.8 / §8.10
clip a cell's content to the cell, the IR carries the `clipRect` they clipped with, and §8.1's
horizontal inset is `LayoutConstants.HorizontalTextInsetPt` = **1.5 pt** on each side:

```
columnWidthPt = clipRect.w + 2 × 1.5
columnLeftPt  = clipRect.x − 1.5
```

A cell whose content fits, or spills into empty neighbours, is **not** clipped and leaves no rect
behind. A sheet can therefore paint a full page of text and offer no band at all — the table prints
`Bands 0` rather than pretending the column is absent. That is the shape `-LimitPt` cannot answer,
and it is not hypothetical: the About sheet this tool was built to measure reads `Bands 0` on both
its pages, because its text spills into an empty column B. Reading 1 is what answers that sheet,
and `-LimitPt` says so per sheet rather than passing on somebody else's clipped cell — see below.

## The control — run this first, it needs nothing but a build

```powershell
dotnet build src/Rendlio.Cli
pwsh -File tools/column-fit/column-fit.ps1 -SelfTest
```

`spec/fixtures/LAY/col-width-mdw` is the fixture whose README works FS-03 §2.2's own example
through by hand — stored `width="10.7109375"` at MDW 7 → 75 px → **56.25 pt** — and takes §2.3's
derivation for its second, defaulted column — `8×7+5 = 61 → 64 px` → **48 pt**. Both of its cells
overflow their columns, so both carry a clip, and the self-test compares the two boxes with those
two numbers. The control is not tied to a tree — the fixture's README derives both numbers from
FS-03 §2.2 and §2.3 by hand — and this transcript was taken on 2026-11-28, SDK 10.0.400, Debug:

```
Sheet  Pages Page BodyRightPt InkRightPt OverflowPt Bands Band1WidthPt
Widths     1    1      561.60     214.20                2        56.25

PASS: LAY/col-width-mdw reads 56.25 pt and 48.00 pt, which is FS-03 §2.2 and §2.3.
```

Band 2 sits at band 1's left plus band 1's width (50.40 + 56.25 = 106.65), which is the second,
independent way the same IR states the first column's width.

## Measuring a workbook

```powershell
pwsh -File tools/column-fit/column-fit.ps1 -Workbook <path> [-Sheet <name>…] [-FailOnOverflow] [-LimitPt 540] [-UseSystemFonts]
```

With no `-Sheet` it converts once to learn the printed sheet names and their `sheets[].pages`
counts, then converts each sheet on its own for the geometry; `Pages` is the discovery run's
per-sheet field, or the scoped run's `pages.count` where the field is absent, and a disagreement
between the two is printed rather than resolved. `-FailOnOverflow` exits 1 when any page's ink
passes its body edge. `-LimitPt` exits 1 when a stated band 1 is wider than the limit — **and also
when a sheet states no band on any of its pages**, because on that sheet it has compared nothing.
That second verdict is taken per **sheet**, not per run: a clipped cell on some other sheet is not
an answer about this one, so a whole-workbook run fails on a `Bands 0` sheet exactly as a run
scoped to that sheet does, and names it. With neither flag it only reports. `-KeepArtifacts` (or
`-OutDir`) leaves the per-sheet PDF, IR and report behind — by default they go to a process-stamped
directory under `TEMP` and are deleted.

Taken 2026-11-28 on the workbook whose `About` sheet is described above. Its other printed sheet,
`Project schedule`, does state a band — 54.67 pt, inside the limit — and under the older, per-run
rule that one band made the whole run exit 0 with `About` unmeasured:

```
column-fit.ps1 -Workbook <workbook> -LimitPt 540 -UseSystemFonts

Sheet            Pages Page BodyRightPt InkRightPt OverflowPt Bands Band1WidthPt
Project schedule     1    1      766.80     760.73                1        54.67
About                2    1      576.00     555.37                0
About                2    2      576.00     552.34                0

About: every page reads Bands 0 — no page states a first column width, so -LimitPt 540 measured nothing on this sheet.
1 of 2 sheet(s) in this run state no first column width anywhere and were not measured against the limit. -FailOnOverflow is the reading a sheet whose text spills instead of being clipped does answer.
1 of 3 page(s) state a first column, and every one is within 540 pt.        # exit 1
```

The last line is still printed, because it is a reading that was taken; the exit code is the
verdict, and it belongs to the sheet that was not read. `-FailOnOverflow` on the same workbook
exits 0.

## Four things it cannot see, which the output does not hide

1. **The IR carries no column indices.** A *band* is one distinct left edge among a page's cell
   clips, numbered left to right. Band 1 is the first column inside the print range — column A only
   when the print range starts at A.
2. **The rect belongs to the cell, not the column.** A merged cell spans its whole merge, and
   FS-03 §8.4 lets an indent reduce the width available to content. `w + 3` is the column's width
   for an unmerged, unindented cell.
3. **Scale is not undone.** A sheet printed at `pageSetup/@scale` other than 100, or under
   fit-to-width, states scaled geometry, and every point in the table is in the printed page's
   units. Read the sheet's `pageSetup` before comparing a band with a width in character units.
4. **It is not an oracle.** Excel's side of any comparison comes from Excel's own export, never
   from here. This measures Rendlio.

`convert` exits 1 on warnings and 2 on unsupported content, and both still write an IR; only a run
that wrote no IR at all is treated as a failure.

## Why it is committed

The standing rule from the operator's ruling on question `3365ebdd`, quoted in
`tools/corpus-mirror/README.md` §4: keep-worthy tooling is committed in the same turn it is built,
because git-ignored areas do not survive the pipeline. The same README records what happens
otherwise — the first corpus batch's mirror was gone by the time the second batch needed it.

Not a member of `rendlio.sln`, referenced from no `src/` project, and no gate depends on it.
