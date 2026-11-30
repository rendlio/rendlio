# LAY/mdw-probes — Excel's Maximum Digit Width, read out of files Excel wrote

Eight workbooks authored **by desktop Excel**, one per (family, size, slope) FS-03 OPEN-1's
discovery task names — Arial 10, Times New Roman 12, Aptos 11 and Calibri 11, each regular and bold
— so that §2.1's calibration table has Excel's own bytes behind it rather than an inference from
font files. They are the input *and* the reading: what is being measured is the
`cols/col/@width` Excel computes and writes when it saves a column whose character width was typed.

Driver: [`tools/oracle-probe/fs03-open-1-mdw.ps1`](../../../../tools/oracle-probe/fs03-open-1-mdw.ps1)
(`-Verb author` produced these bytes; `-Verb read` re-derives the table below from them, with no
Excel involved). Full working, the qualification of the instrument the 96-dpi numbers actually come
from, and the two findings that came out of the run:
[`docs/internal/oracle-probes/FS-03-open-1-mdw.md`](../../../../docs/internal/oracle-probes/FS-03-open-1-mdw.md).

## The files

`input.xlsx` is the **Calibri 11 regular** member, and it carries the golden. It has the better claim
to the canonical name on the same grounds `TXT/default-row-height-excel-sweep`'s 11 pt member has it:
it is the one cell either FS module states an expectation for on its own — FS-03 §2.1 step 2 has
printed `Calibri, 11, regular → 7 px` since RE-609, and §2.2's and §2.3's worked examples are built
on it — and it is therefore the control the whole sweep had to reproduce before any of the other 125
readings could be believed. The other seven are `input-<family>-<size>[-bold].xlsx`, on the
`input-<variant>.xlsx` convention of `REC/stale-calcchain` and `STY/theme-sysclr-no-lastclr`.

Every one of the eight states, in its own bytes:

- `xl/styles.xml`: the **Normal cell style's** font is the family, size and slope in the file name.
  The Normal *style* and not a cell's font — FS-03 §2.1 step 1 keys MDW to
  `cellStyles/cellStyle[@builtinId="0"]`, and a cell-level override moves no column at all. The
  slope is read back out of these bytes by the driver after every authoring run: without that, a
  bold file would be indistinguishable from a bold flag Excel had silently dropped, and the four
  bold readings would be second copies of the regular ones.
- `xl/worksheets/sheet1.xml`: seven `cols/col` entries, for columns A–G, whose widths were **typed**
  as the exact character counts `1, 2, 5, 8, 10, 20, 50` rather than dragged. Typing is what makes
  the input known; a dragged width states a pixel count and says nothing about what Excel measured.

## What they read

Excel stores `width = Truncate((chars × MDW + pad) / MDW × 256) / 256`. Since
`chars × MDW / MDW × 256` is exactly `chars × 256`, the difference `width − chars` is
`Truncate(256 × pad / MDW) / 256` — **independent of `chars`**. So the seven columns of one file
must all give the same difference, and the spread across them is the self-check that the widths were
typed. It is `0.000000` on all eight files.

| file | Normal font | `(width − chars) × 256` | Excel's MDW, device px |
|---|---|---|---|
| `input-arial-10.xlsx` | Arial 10 | 177 | 13 |
| `input-arial-10-bold.xlsx` | Arial 10 bold | 177 | 13 |
| `input-times-new-roman-12.xlsx` | Times New Roman 12 | 164 | 14 |
| `input-times-new-roman-12-bold.xlsx` | Times New Roman 12 bold | 164 | 14 |
| `input-aptos-11.xlsx` | Aptos 11 | 164 | 14 |
| `input-aptos-11-bold.xlsx` | Aptos 11 bold | 164 | 14 |
| `input.xlsx` | Calibri 11 | 177 | 13 |
| `input-calibri-11-bold.xlsx` | Calibri 11 bold | 177 | 13 |

**"device px" is the load-bearing word, and it is why these files are evidence for the calibration
leg rather than for the table itself.** Excel measures the Normal font at the *display's* dpi, not at
the 96 dpi FS-03 §2.1 defines MDW in; the rig's panel is 168 dpi, so Calibri 11 reads 13 here where
§2.1's table says 7. 13 is not 7 scaled and no arithmetic makes it so — GDI hints per ppem. What
these eight bytes prove is what **Excel** answered, on a machine whose dpi is recorded; §3 of the
record is how that was turned into a 96-dpi table, and it is not by dividing.

## Excel verdict

`opens` — Excel wrote them. `spec/excel-verdicts.json` carries a row per file, and the evidence
field points here and at the record. Nothing in this directory is meant to be refused and nothing in
it is out of contract.

## Do not re-pack these

They are a desktop save, `docProps/` and deflate and all, and that is the discriminator that says a
generator did not produce them (`CommittedWorkbookCompressionTests` lists them for exactly that
reason, beside the FS-06 OPEN-2 sweep's eight). Re-packing one changes its `sha256` in the ledger
and destroys the only thing it is for. The one legitimate way to change them is
`-Verb author` on a rig, followed by re-promoting and re-pinning — and **re-authoring is not
idempotent**: a run on a display at another dpi legitimately changes both the bytes and the readings
in the table above, and the 96-dpi table those readings qualify would have to be re-derived with
them.

**Author them somewhere neutral, which is what `-OutputDirectory` is for.** Excel writes the saving
directory into `xl/workbook.xml` as an `x15ac:absPath`, so a workbook authored into the repo's own
`oracle-output/` ships whatever the checkout's path happens to be named — and a checkout path can
name something that has no business inside a committed fixture. These eight were authored into
`C:\rendlio-oracle\FS-03-open-1\` for that reason and carry only that.

## What the golden asserts, and what asserts the widths

`expected.ir.json` is the layout of `input.xlsx` — the Calibri 11 member — and it is the only golden
in this directory. **It is empty**: `"pages": []`, `"fonts": []`, `"images": []`. That is the
document rather than an omission. The sheet Excel saved carries seven column widths and no cells, so
FS-03 §4.2 trims the printed range to nothing and there is no page for the serializer to write — a
width with nothing standing on it is invisible to a serialized comparison. So the golden states two
things, and neither of them is a width: that these bytes parse and paginate to nothing rather than
to something, and — through `meta.sourceSha256` — exactly which bytes did.

**The seven widths are asserted by a test, not by the golden.**
`LayFixtureGridTests.MdwProbes_reaches_the_seven_widths_from_bytes_desktop_Excel_wrote` runs them
through the real reader and the real grid builder and lands column 5 on **56.25 pt** — §2.2's worked
example at §2.1's MDW 7, reached from a width **Excel** chose rather than from one this repository
wrote down. That provenance is the whole reason these bytes are committed: `LAY/col-width-mdw` pins
the same arithmetic on a hand-authored workbook, where the chain is checked against its own input.

The other seven carry no golden at all, and that is not an omission either. What they are evidence
*of* is what **Excel stored**, which is a property of their own bytes and is checked by `-Verb read`
rather than by this engine; running the layout over them would assert what Rendlio does with a
width, which is already asserted, against an expectation that would have to be written by hand.
Three of the seven would also assert it under a Normal font FS-06 §3 substitutes loudly, which is a
different fixture's question.

Neither the golden nor `-Verb read` can say the **96-dpi** table is right — the readings in these
bytes are 168-dpi device pixels, and §3 of the record is the step that bridges the two. That step is
held by `MdwCalibrationTests.The_table_is_exactly_the_rows_FS03_prints` against FS-03 §2.1 itself.
