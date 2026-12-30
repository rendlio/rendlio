# How much a page looks like Excel's

**Start with [`real-files.md`](real-files.md). It is the number that counts.** Whole workbooks as people have
them (invoices, budgets, reports with charts and pivot tables, a price list of many pages), every page of them
held beside the page Excel prints: how alike it is, whether there are as many pages, whether every number and
word is there, and what a person sees first. A change that is meant to move pages names this number before and
after ([how](../../tools/real-workbooks/README.md)).

**Second comes [`page-1.md`](page-1.md):** all 360 public test files, page 1 only. 279 of them have fewer than
50 filled cells and hold one question each. They are good for finding one fault at a time and do not say
whether a real file comes out right. The rest of this page is about them.

| File | What it is |
|---|---|
| [`real-files.md`](real-files.md) | real workbooks, every page: the table, for people |
| `real-files.json` | the same table, for programs |
| [`page-1.md`](page-1.md) | the 360, page 1: the table, for people |
| `page-1.json` | the same table, for programs |
| `<yyyy-MM-dd>.json` | the scoreboard of one day: the verdicts of [the rubric](../../docs/RUBRIC.md), counted (FS-13 §5) |
| `latest.json` | the newest of those, byte for byte |
| [`2026-09-17.md`](2026-09-17.md) | what the first run was, and what it was not |
| [`schema.md`](schema.md) | every field of the JSON files |

The JSON files, `real-files.md` and `page-1.md` are written by the programs that measure, never by hand.

## Where the 360 stand: 30 December 2026, version 1.0.2

Of 360 public files Excel prints 336. Over those:

| | |
|---|---:|
| Page 1 alike, on average (0 to 100) | **56.9** |
| As many pages as Excel | 278 |
| Every word and number there, and no other | 214 |
| Acceptable by the rubric | 176 |

Of the other 24, Excel prints nothing of 15 and neither do we, and Excel does not open 9.

Two causes stand behind most of it, and both are ours:

- **Columns come out too narrow.** In 227 files the first difference is a word that stands too far left or
  right. Over the 127 files with enough words to tell, the median page of ours is 0.93 times as wide as Excel's.
- **Words are cut off.** In 28 files, 107 words that Excel shows whole on page 1 are cut or cannot be seen on
  ours. In most of these files it is long text that runs past the last column: Excel prints it to its end,
  and we stop at the column's edge.

## What the numbers mean

**Alike** is 100 when page 1 is the same picture as Excel's and 0 when it is no better than an empty sheet:
of everything that is on the two sheets, how much is the same in the same place. White paper does not
count. Half a point off costs about 5, two points about 25, ten points about 50. The exact rule is
FS-13 §3.2.

**Every word** means every word a reader has. On page 1 a word that is cut off or covered counts as missing
when Excel shows the whole of it. On the pages behind it the words are only counted in the text of the PDF,
which holds a cut word whole.

**Acceptable** is a different question, and the rubric that answers it was signed before the first
measurement and is not adjusted to results. It asks for the right pages, the right words and no large drift
of shared edges. It does not notice a nearly empty page whose few words stand in the wrong place, and it
reads the PDF's text and not the page: 7 of the 176 acceptable files are less than 25 alike, and in 13 a
word of page 1 is cut off or cannot be seen. Read the two together.

**These numbers do not continue the ones of 17 September** ([153 of 349 acceptable](2026-09-17.md), version
1.0.0). Since then the engine lost an evaluation mark it printed across every page, Excel is a newer build
on another computer, and the measuring itself was corrected. From here on they are comparable.

## What is measured

- **The files.** 360 workbooks: 328 of the Apache POI project's test files (Apache-2.0) and 32 of our own.
  Many were made to be difficult for a program that reads them, not to look like something. The list with
  every address and checksum is in [`tools/corpus-mirror/records`](../../tools/corpus-mirror/records), and
  [`tools/corpus-mirror`](../../tools/corpus-mirror/README.md) puts them back.
- **Excel's side.** Microsoft Excel 16.0.20625.20254, exported on 29 December 2026.
- **Our side.** The command line of this repository with a fixed set of open fonts (`ofl-only`), as on a
  server without Microsoft's. Part of every difference is therefore the shape of the letters. The other
  profile, with Microsoft's fonts, has not been measured yet: which fonts it is made of is recorded only since
  30 December 2026 ([`spec/font-profiles/ms-fonts`](../../spec/font-profiles/ms-fonts/README.md)).
- **The conditions are the same on both sides.** Excel's numbers and dates are in the format of the United
  States, and so are ours. Both print 29 December 2026 where a page asks for the date. A cell that
  calculates today's date keeps the value it was saved with. A sheet that names no paper is on Letter.
- **What Excel prints nothing of** is no page to compare and counts against nobody.

Known to be unfair, and left as it is: where a header asks for the file name, Excel leaves out `.xlsx`
because Windows hides it on that computer, and where one asks for the time, the two times differ. Seven
files are affected.

Not in this table: templates of Microsoft's and others'. Their licences do not let us publish them. They are
measured beside the real workbooks and only counted there.

## Measuring it yourself

No Excel is needed: the workbooks and the PDFs Excel printed of them are one file, which `fetch.ps1` puts into a
folder outside the repository.

```bash
export RENDLIO_HARNESS_DATA=<a new folder>
pwsh tools/real-workbooks/fetch.ps1 -Store "$RENDLIO_HARNESS_DATA"
pwsh tools/font-profiles/fetch.ps1 -Destination "$RENDLIO_HARNESS_DATA/fonts/ofl-only"

dotnet build src/Rendlio.Cli
dotnet run --project tests/Rendlio.Harness.Cli -- score --profile ofl-only
```

The last command ends with one line of numbers and one line "before -> after" against the table here, and with
`--no-worse` it fails when a file is worse than in it. Two runs over the same files give the same table, byte for
byte. Each of the 332 Excel documents we compared with itself came out at 100.

Excel's PDFs can be made anew on Windows with a licensed Excel
(`dotnet run --project tests/Rendlio.Harness.OracleRunner -- export`), and the workbooks from where they come from
([`tools/corpus-mirror`](../../tools/corpus-mirror/README.md)).

The scoring survives the whole set. A page too large to rasterise is refused by name (`HRN023`), and a file that takes
longer than a quarter of an hour is given up by name (`HRN024`); in this run neither happened. Of the one file with
more than 2,000 pages, as many as Excel prints, page 1 alone is compared (`HRN025`), so it has no band.

## On every change, and every night

GitHub's own machines hold every change against [`real-files.md`](real-files.md), over our own fifteen workbooks
(`.github/workflows/build.yml`, the job `likeness`), and every night over all 56 real workbooks and page 1 of the 360
(`corpus-nightly.yml`). A run is red when a page is worse than the table says, and names it. So a change that is meant
to make a page worse publishes the table with it.

The comparison under Microsoft's fonts does not run there: those fonts are on no machine of GitHub's (`FNT001`).

## Confidential files

A confidential workbook appears in these files as a number and never as a row, a name or a word. Every
document is searched for a confidential id before a byte of it is written, and one hit ends the run
(`HRN008`). There is none in the numbers above.
