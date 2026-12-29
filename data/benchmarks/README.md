# How much a page looks like Excel's

**Start with [`page-1.md`](page-1.md).** It is one table: every public test file, how alike page 1 is to
page 1 of Excel's own PDF, the number of pages on both sides, whether every word and number is there, and
the first thing on the page that differs.

| File | What it is |
|---|---|
| [`page-1.md`](page-1.md) | the table, for people |
| `page-1.json` | the same table, for programs |
| `<yyyy-MM-dd>.json` | the scoreboard of one day: the verdicts of [the rubric](../../docs/RUBRIC.md), counted (FS-13 §5) |
| `latest.json` | the newest of those, byte for byte |
| [`schema.md`](schema.md) | every field of the JSON files |

Nothing here is written by hand.

## Where it stands: 29 December 2026, version 1.0.2

Of 360 public files Excel prints 336. Over those:

| | |
|---|---:|
| Page 1 alike, on average (0 to 100) | **51.2** |
| As many pages as Excel | 272 |
| Every word and number there, and no other | 223 |
| Acceptable by the rubric | 176 |

Of the other 24, Excel prints nothing of 15 and neither do we, and Excel does not open 9.

Two causes stand behind most of it, and both are ours:

- **Columns come out too narrow.** In 196 files the first difference is a word that stands too far left or
  right. Over the 127 files with enough words to tell, the median page of ours is 0.93 times as wide as Excel's.
- **Pages begin in the wrong place.** Excel prints from cell A1. We leave out empty rows and columns before
  the first content, so everything on those pages stands too high or too far left. That is 44 files, and
  their page 1 is only 21 alike.

## What the numbers mean

**Alike** is 100 when page 1 is the same picture as Excel's and 0 when it is no better than an empty sheet:
of everything that is on the two sheets, how much is the same in the same place. White paper does not
count. Half a point off costs about 5, two points about 25, ten points about 50. The exact rule is
FS-13 §3.2.

**Acceptable** is a different question, and the rubric that answers it was signed before the first
measurement and is not adjusted to results. It asks for the right pages, the right words and no large drift
of shared edges. It does not notice a nearly empty page whose few words stand in the wrong place: 31 of the
176 acceptable files are less than 25 alike. Read the two together.

**These numbers do not continue the ones of 17 September** (`2026-09-17.json`: 153 of 349 acceptable, version
1.0.0). Since then the engine lost an evaluation mark it printed across every page, Excel is a newer build
on another computer, and the measuring itself was corrected. From here on they are comparable.

## What is measured

- **The files.** 360 workbooks: 328 of the Apache POI project's test files (Apache-2.0) and 32 of our own.
  Many were made to be difficult for a program that reads them, not to look like something. The list with
  every address and checksum is in [`tools/corpus-mirror/records`](../../tools/corpus-mirror/records), and
  [`tools/corpus-mirror`](../../tools/corpus-mirror/README.md) puts them back.
- **Excel's side.** Microsoft Excel 16.0.20625.20254, exported once, on 29 December 2026.
- **Our side.** The command line of this repository with a fixed set of open fonts (`ofl-only`), as on a
  server without Microsoft's. Part of every difference is therefore the shape of the letters. The other
  profile, with Microsoft's fonts, has never been measured: Aptos is missing on the computer.
- **The conditions are the same on both sides.** Excel's numbers and dates are in the format of the United
  States, and so are ours. Both print 29 December 2026 where a page asks for the date. A cell that
  calculates today's date keeps the value it was saved with. A sheet that names no paper is on Letter.
- **What Excel prints nothing of** is no page to compare and counts against nobody.

Known to be unfair, and left as it is: where a header asks for the file name, Excel leaves out `.xlsx`
because Windows hides it on that computer, and where one asks for the time, the two times differ. Seven
files are affected.

Not in the table: five real templates from Microsoft and Vertex42, looked at once by hand in September. Two
of the five had as many pages as Excel and none looked right. Their licences do not let us publish them,
and they are not in this measurement.

## Measuring it yourself

The scores can be repeated from what is published, except for Excel's own PDFs, which need an Excel:

```bash
pwsh -File tools/corpus-mirror/rebuild-poi-batch-1.ps1 -PoiPath <poi>/test-data/spreadsheet
RENDLIO_WRITE_CORPUS=1 dotnet test tests/Rendlio.Harness --filter FullyQualifiedName~CorpusBatchRegeneration
pwsh -File tools/font-profiles/fetch.ps1 -ProfileName ofl-only

# Windows with a licensed Excel; into oracle/<build>/
dotnet run --project tests/Rendlio.Harness.OracleRunner -- export

dotnet build src/Rendlio.Cli
dotnet run --project tests/Rendlio.Harness.Cli -- score --profile ofl-only
```

The last command takes about a minute and a half and ends with one line of numbers and one line "before ->
after" against the table here. Two runs over the same files give the same table, byte for byte. Each of the
332 Excel documents we compared with itself came out at 100.

The scoring survives the whole set. Two sentences that stood here said otherwise; a page too large to
rasterise is refused by name (`HRN023`), and a file that takes longer than a quarter of an hour is given up
by name (`HRN024`). In this run neither happened.

It is not run every night yet: GitHub's machines have no Excel, and the comparison under Microsoft's fonts
stops at the missing Aptos (`FNT003`).

## Confidential files

A confidential workbook appears in these files as a number and never as a row, a name or a word. Every
document is searched for a confidential id before a byte of it is written, and one hit ends the run
(`HRN008`). There is none in the numbers above.
