# Real workbooks against Excel

Two numbers: how alike the pages of real, full workbooks are to the pages Excel prints of them, and the same for
[the hard ones](#the-hard-workbooks), which were made to be difficult. Both are published in
[`data/benchmarks/real-files.md`](../../data/benchmarks/real-files.md), and a change that moves pages names both,
before and after. The first is the one that counts.

```
pwsh tools/real-workbooks/run.ps1 -Store <folder outside the repository>
```

That builds the program, has Excel print what it has not printed yet, converts every workbook, compares
every page, says what moved since the published table, and writes `artifacts/real-workbooks/index.html`:
Excel's page on the left, ours on the right, the worst workbook first (`-Out` for another folder).
`-Only invoice,PUB-0011` takes a few of them and gives no total.

Only the first run needs Excel, and with it Windows. Excel's PDFs of our own workbooks are in the
repository; those of the others stay in the store.

The largest workbook, `PUB-0207` with 4,156 pages, takes up to 12 GB of memory to compare on a computer with 64
processors, and 5 GB on one with four. Where there is less, it is named as not measured, and then there is no total.

`-NoWorse` ends with exit code 1 when a page is worse than the published table says: less alike by more than 0.5, or
missing, or one too many, or when a word more is missing or too many. It goes by the page, since one spoiled page of a
long workbook does not move the workbook's number. `summary.md` beside `index.html` says what is worse and what moved.

`-Floor` is for main, where the published table is one landing behind: it is measured anew after a landing that moved pages.
Whatever is worse is said, as a warning beside the run on GitHub too, and exit code 1 is for a loss alone: a workbook that
gives no document any more; a page that is gone, and at least half a page of its words with it (rows that stand closer, so
that a page fewer holds the same words, are no loss); a number that fell by more than one point; a workbook that was not
measured.

## A change that moves pages

Measure it, and put the last lines of the run into the change's description and into its commit's message: the average
before and after, that of the hard ones too, and every workbook that falls. Commit nothing in `data/benchmarks`.

"Before" is the published table. When main has moved pages since the table was written, that is not what the change
started from: it could make a workbook worse and still show a gain. Then measure the start once, before anything is
changed, and compare with that:

```
pwsh tools/real-workbooks/run.ps1 -Store <folder> -Out <a folder for it>
pwsh tools/real-workbooks/run.ps1 -Store <folder> -Against <the same folder>
```

What a person saw first goes into `reasons.json` with the change (below). That file holds somebody's words and is no table.

**The tables are written from main**, once a day, and at once after a change that makes a page worse on purpose. `-Publish`
does it, and on a branch it refuses, before it builds: where the engine, its packages, its fonts, the programs that measure
or our own workbooks differ from the commit `main`, committed or not (`from-main.ps1` has the list). Documents and tests do
not matter. It also refuses when the table that is there has workbooks that were not measured now; `-Fewer` says that they
are meant to be gone.

## Without Excel, and on GitHub

```
pwsh tools/real-workbooks/fetch.ps1 -Store <a new folder outside the repository>
pwsh tools/real-workbooks/run.ps1 -Store <the same folder>
```

`fetch.ps1` takes the public test workbooks, the hard ones and the PDFs Excel printed of them, one file of 170 MB, from
the address in `stored.json`, and refuses another file than the one named there. That is enough on Windows and on Linux.
With `-Hard` it puts only the hard ones into the store. For our own fifteen alone nothing has to be fetched: a folder with
a `groups.json` that holds `{}` will do.

Fifteen of the 360 are not in that file, because of the rights of others or because they are about private people. Four of
those are in the table. A run over the file names them as not compared, and gives the number before and after over the
others; `-Publish` refuses it, because the table keeps every row. They are measured on the project's own computer. A
workbook that is missing and that the file does not name (`left-out.json`) makes `-NoWorse` red.

GitHub takes our own and the hard ones on every change (`.github/workflows/build.yml`, the job `likeness`) and all of them
every night (`corpus-nightly.yml`), both with `-NoWorse`, but for a push to main, which takes `-Floor`. The page of the run says
what is worse, and `index.html` with the pages side by side is in its artefact.

## Which workbooks

| Group | Where from | In the table |
|---|---|---|
| Our own | [`spec/fixtures/REAL`](../../spec/fixtures/REAL/README.md) | by name |
| The hard ones | made by us, [below](#the-hard-workbooks) | by name, with a number of their own |
| Public test workbooks | those of the 360 with 1,000 filled cells, or with 50 and a chart, a pivot table, a picture or conditional formatting | by name |
| Templates that come with Excel | the seven on the computer; a new workbook is opened from each | counts |
| Templates from Excel's own gallery | a folder where somebody saved them | counts |
| Private ones | a folder of yours | counts |

Our own and the public ones make the first number, and the hard ones the second. Anybody can repeat both. The others
stand beside them, each group by itself.

`groups.json` in the store says where they lie, and has to be there; each folder may be left out, and `{}` means:
only our own. A folder that is no whole path is one inside the store. A folder it names has to be there too. Otherwise
the number would be one over fewer workbooks.

```json
{
  "corpus": "<the folder with PUB-0001, PUB-0002, ...>",
  "hard": "<the folder with edge-tender, edge-dashboard, ...>",
  "gallery": "<a folder>",
  "private": "<a folder>"
}
```

The workbooks that are only counted have numbers (`T-01`, `G-01`, `P-01`). `numbers.json` in the store keeps
them, so that a number stays with its workbook when another one comes into the folder.

Excel's templates belong to Microsoft. Neither they nor private workbooks, nor a PDF, a picture, a name or a
word of them, leave the store and the page to look at.

## The hard workbooks

Twenty-one more of our own, whose names begin with `edge-`. Each brings many of Excel's rarer sides together in one
document: seven pivot tables on one list, a chart sheet in a report of twenty sheets, seventeen languages, a sheet
that a small program wrote. [What each of them is](../../spec/fixtures/REAL/README.md#the-hard-ones) stands with the others.

They are in no other number. One more of them would pull the first number down although no page has changed, and it could
not be compared with last week's. A page of theirs that gets worse makes `-NoWorse` red like any other.

They take 31 MB with Excel's PDFs, so they are not in the repository. `hard.json` says by name and SHA-256 which ones there
are, and a store with others is refused. They are in the file that `fetch.ps1` fetches. In a store each has a folder with
`input.xlsx`, `excel.pdf` and `excel.json`, like those in `spec/fixtures/REAL`.

## What the numbers mean

- **Likeness** of a page, 0 to 100: of everything that is on the two sheets, how much is the same in the same
  place. White paper has no weight. The same picture is 100, an empty sheet is 0. Half a point off costs about
  5, two points about 25. It is the measure of `data/benchmarks/page-1.md` (FS-13 §3.2), taken of every page.
- A page is **alike** from 90 on, if every word and number is on it. It is **close** from 70 on, otherwise
  **different**. A page that only one side prints is **missing** or **too many**, and counts as 0.
- **As many pages as Excel** is meant for every sheet: a page too few here and one too many there do not make up
  for each other.
- **A word is there** when the text of the PDF holds it. One that is cut off or covered is there too: that is
  seen by the likeness, and for page 1 of the public workbooks `page-1.md` counts it.
- **Turned text** is in no count of words, on either side. Excel's PDF holds it letter by letter, and ours as
  outlines and not as text. Whether it is drawn right is seen by the likeness.
- Pages are compared sheet by sheet, so a page too few on the first sheet does not spoil the next one.
- The number of a **workbook** is the mean over all of its pages; the number of a **group** is the mean over
  its workbooks. A price list of thirty pages weighs as much as an invoice.

## Both sides under the same conditions

Excel opens a workbook without macros and without updating links. If one of its formulas reads the clock or
draws a random number, it keeps the stored value, because ours prints that one. A sheet that names no paper
gets Letter, the default of the file format, and not whatever the printer at hand holds. The day and the
regional settings of Excel's PDF are written down beside it, and our program is given the same. It runs with
the fonts it brings along, so the number is the same on every computer.

**The formula library is not in this measure.** It is built apart from the rest (`native/`), and a checkout is without
it. What a rule with a formula paints is therefore missing on the pages measured here; a program built for release has
the library and paints it. `-Publish` refuses a program built with the library from `artifacts/native`, and so does
`harness score --table data/benchmarks`: every other run would find the pages of such a table worse.

Known to be unfair, and left as it is: a header that asks for the time says when Excel printed it, and ours says
00:00:00; and one that asks for the name of the file has it without `.xlsx` where Windows hides the endings.

**Every workbook has an Excel of its own.** What an Excel has opened before can change how it divides the lines of the next
workbook: printed after another one, two rows of `edge-meter-round` had a line more than in an Excel that was new
(measured 2027-01-01, Excel 16.0.20625). Since 2 January 2027 all of Excel's PDFs are of this
kind: every one was printed anew that day. Our own fifteen came out page for page as before, but for the day in three headers.

What Excel says about a workbook is asked once and written into its `excel.json`, also that it does not open it.
To have it asked again, delete that file. That Excel itself ended is no answer: then nothing is written, and the
next run asks again. A workbook without Excel's PDF is named and keeps none of the others from being measured;
there is no total then if it is one of those the number is made of. One with a password is refused.

## What a person sees first

`reasons.json` says for each workbook that is not alike what a person named first who looked at both pages,
the part of the engine it belongs to, and the likeness, our pages and the words of that moment. Once a page or a
word is another one, or the likeness has moved by more than three points, the table says "look again": look, and
write down what is first now. For workbooks that may not be named the same file lies in the store.

## A new workbook of our own

A script under `books/` makes one workbook in Excel. Add yours, then:

```
pwsh tools/real-workbooks/make.ps1 -Only <its name>
pwsh tools/real-workbooks/run.ps1 -Store <folder>
```

Add a row to `spec/fixtures/REAL/README.md` and to `spec/excel-verdicts.json`
(`dotnet run --project tools/fixture-verdicts -- probe --path spec/fixtures/REAL/<its name>/input.xlsx`).
Making a workbook again changes its bytes, so Excel has to print it again; `run.ps1` notices.

A hard one is called `edge-` and something, and is made into the store:

```
pwsh tools/real-workbooks/make.ps1 -Only <its name> -To <the folder that hard in groups.json names>
```

What this says at the end is its line for `hard.json`; without that `run.ps1` refuses the folder. Three are written or
finished by a program in `raw/`, because Excel would not write them so. Its row goes into the second table of
`spec/fixtures/REAL/README.md`. Then the file that `stored.json` names has to be packed anew and put where it is fetched
from, before the change lands: GitHub measures what is in that file.

The comparison itself is `tests/Rendlio.Harness.RealWorkbooks`.
