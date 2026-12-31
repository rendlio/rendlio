# How much a page looks like Excel's

**Start with [`real-files.md`](real-files.md). It is the number that counts.** Whole workbooks as people have
them (invoices, budgets, reports with charts and pivot tables, a price list of many pages), every page of them
held beside the page Excel prints: how alike it is, whether there are as many pages, whether every number and
word is there, and what a person sees first. A change that moves pages names this number before and after
([how](../../tools/real-workbooks/README.md)). Beside it stands a second one, over workbooks of ours that were made to
be hard. It is in no other number, so that the first can be compared with every earlier one.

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

The JSON files, `real-files.md` and `page-1.md` are written by the programs that measure, never by hand, and the
numbers stand there and nowhere else. This page explains them.

## Who writes the tables

They are written from `main`, once a day, and at once after a change that makes a page worse on purpose. Each names
the [state of the source](schema.md#the-state) it was measured on. **A change writes none of them.** It is
measured before and after, and names the average and every workbook that falls in its description and in its commit's
message. So two changes never meet in a table. Where what makes the numbers is not main's, the programs refuse to write one.

## Where the 360 stand

The head of [`page-1.md`](page-1.md) says it: how many files Excel prints, how alike page 1 is on average, how many
have as many pages as Excel and every word, and how many the rubric accepts. The table under it counts what goes wrong first.

Until the evening of 30 December 2026 two causes stood behind most of it, and both were ours. Columns came out
narrower than Excel's, so that every later word on the page stood too far left. And long text that runs past the last
column was cut at the column's edge, where Excel prints it to its end.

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
reads the PDF's text and not the page. So a file can be acceptable and hardly alike, or acceptable with a word
of page 1 cut off. Read the two together.

**These numbers do not continue the ones of [17 September 2026](2026-09-17.md)**, version 1.0.0. After that day
the engine lost an evaluation mark it printed across every page, Excel became a newer build on another
computer, and the measuring itself was corrected. From 29 December 2026 on they are comparable.

## What is measured

- **The files.** 360 workbooks: 328 of the Apache POI project's test files (Apache-2.0) and 32 of our own.
  Many were made to be difficult for a program that reads them, not to look like something. The list with
  every address and checksum is in [`tools/corpus-mirror/records`](../../tools/corpus-mirror/records), and
  [`tools/corpus-mirror`](../../tools/corpus-mirror/README.md) puts them back.
- **Excel's side.** Microsoft Excel, exported on 29 December 2026. Each table names the version.
- **Our side.** The command line of this repository with a fixed set of open fonts (`ofl-only`), as on a
  server without Microsoft's. Part of every difference is therefore the shape of the letters. The other
  profile, with Microsoft's fonts, has not been measured yet: which fonts it is made of is recorded only since
  30 December 2026 ([`spec/font-profiles/ms-fonts`](../../spec/font-profiles/ms-fonts/README.md)).
- **The conditions are the same on both sides.** Excel's numbers and dates are in the format of the United
  States, and so are ours. Both print 29 December 2026 where a page asks for the date. A cell that
  calculates today's date keeps the value it was saved with. A sheet that names no paper is on Letter.
- **What Excel prints nothing of** is no page to compare and counts against nobody.

Known to be unfair, and left as it is: where a header asks for the file name, Excel leaves out `.xlsx`
because Windows hides it on that computer, and where one asks for the time, the two times differ.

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
byte. A document compared with itself comes out at 100.

Excel's PDFs can be made anew on Windows with a licensed Excel
(`dotnet run --project tests/Rendlio.Harness.OracleRunner -- export`), and the workbooks from where they come from
([`tools/corpus-mirror`](../../tools/corpus-mirror/README.md)).

A page too large to rasterise is refused by name (`HRN023`), and a file that takes longer than a quarter of an hour
is given up by name (`HRN024`). The table counts such files as not measured.

## On every change, and every night

GitHub's own machines hold every change against [`real-files.md`](real-files.md), over our own workbooks and the hard ones
(`.github/workflows/build.yml`, the job `likeness`), and every night over all real workbooks and page 1 of the 360
(`corpus-nightly.yml`). A run is red when a page is worse than the table says, and names it. A change that is meant to
make a page worse says so, and the tables are written anew right after it.

The comparison under Microsoft's fonts does not run there: those fonts are on no machine of GitHub's (`FNT001`).

## Confidential files

A confidential workbook appears in these files as a number and never as a row, a name or a word. Every
document is searched for a confidential id before a byte of it is written, and one hit ends the run
(`HRN008`). Where a run counted some, `page-1.md` says how many.
