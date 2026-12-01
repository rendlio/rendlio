# column-fit — does the leftmost printed column still fit the page, and in how many pages?

FS-03 §2.1's MDW decides every column width in a sheet, and §2.1 says why that is delicate: hinting
can move it by a pixel, and "one pixel of MDW moves every column". So the acceptance question for
any change to §2.1's calibration table is the same two-part measurement on a real workbook — **does
the column still fit the printable width at 100 %, and does the sheet still paginate to the same
number of pages?**

Neither part is a field of any shipped output, and that is the whole reason this script exists.

| wanted | where it is | how |
|---|---|---|
| the workbook's total page count | compat report, `pages.count` | one conversion |
| a **per-sheet** page count | nowhere | one conversion per sheet, `--sheets <name>`, then `pages.count` |
| whether content overflows the printable width | nowhere | `--emit-ir`, then the ink's right edge against the body clip |
| a column's printed width | nowhere | `--emit-ir`, and only where FS-03 clipped a cell |

`schemas/compat-report.v1.schema.json` closes the first gap off deliberately: `sheets[]` is
`name` / `index` / `printed` with `additionalProperties: false`, so no per-sheet page count can
appear in a v1 report even if one were computed. `--sheets` is the documented way to scope a run,
and the report echoes it back in `options.sheets`.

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
`Bands 0` rather than pretending the column is absent.

## The control — run this first, it needs nothing but a build

```powershell
dotnet build src/Rendlio.Cli
pwsh -File tools/column-fit/column-fit.ps1 -SelfTest
```

`spec/fixtures/LAY/col-width-mdw` is the fixture whose README works FS-03 §2.2's own example
through by hand — stored `width="10.7109375"` at MDW 7 → 75 px → **56.25 pt** — and takes §2.3's
derivation for its second, defaulted column — `8×7+5 = 61 → 64 px` → **48 pt**. Both of its cells
overflow their columns, so both carry a clip, and the self-test compares the two boxes with those
two numbers. Measured 2026-11-28 on `5a2bb3b87`, SDK 10.0.400, Debug:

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

With no `-Sheet` it converts once to learn the printed sheet names from the report, then converts
each of them on its own so every row's `Pages` is that sheet's own count. `-FailOnOverflow` exits 1
when any page's ink passes its body edge; `-LimitPt` exits 1 when a stated band 1 is wider than the
limit; with neither it only reports. `-KeepArtifacts` (or `-OutDir`) leaves the per-sheet PDF, IR
and report behind — by default they go to a process-stamped directory under `TEMP` and are deleted.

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
