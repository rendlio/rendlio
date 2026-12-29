# Real workbooks against Excel

One number: how alike the pages of real, full workbooks are to the pages Excel prints of them. It is
published in [`data/benchmarks/real-files.md`](../../data/benchmarks/real-files.md), and it is the number a
change that is meant to move pages names, before and after.

```
pwsh tools/real-workbooks/run.ps1 -Store <folder outside the repository>
```

That builds the program, has Excel print what it has not printed yet, converts every workbook, compares
every page, says what moved since the published table, and writes `artifacts/real-workbooks/index.html`:
Excel's page on the left, ours on the right, the worst workbook first (`-Out` for another folder).
`-Only invoice,PUB-0011` takes a few of them. `-Publish` writes the table.

Only the first run needs Excel, and with it Windows. Excel's PDFs of our own workbooks are in the
repository; those of the others stay in the store.

## Which workbooks

| Group | Where from | In the table |
|---|---|---|
| Our own | [`spec/fixtures/REAL`](../../spec/fixtures/REAL/README.md) | by name |
| Public test workbooks | those of the 360 with 1,000 filled cells, or with 50 and a chart, a pivot table, a picture or conditional formatting | by name |
| Templates that come with Excel | the seven on the computer; a new workbook is opened from each | counts |
| Templates from Excel's own gallery | a folder where somebody saved them | counts |
| Private ones | a folder of yours | counts |

The first two make the number, so that anybody can repeat it. The others stand beside it, each group by itself.

`groups.json` in the store says where they lie; each may be left out:

```json
{ "corpus": "<the folder with PUB-0001, PUB-0002, ...>", "gallery": "<a folder>", "private": "<a folder>" }
```

Excel's templates belong to Microsoft. Neither they nor private workbooks, nor a PDF, a picture, a name or a
word of them, leave the store and the page to look at.

## What the numbers mean

- **Likeness** of a page, 0 to 100: of everything that is on the two sheets, how much is the same in the same
  place. White paper has no weight. The same picture is 100, an empty sheet is 0.
- A page is **alike** from 90 on, if every word and number is on it. It is **close** from 70 on, otherwise
  **different**. A page that only one side prints is **missing** or **too many**, and counts as 0.
- Pages are compared sheet by sheet, so a page too few on the first sheet does not spoil the next one.
- The number of a **workbook** is the mean over all of its pages; the number of a **group** is the mean over
  its workbooks. A price list of thirty pages weighs as much as an invoice.

## Both sides under the same conditions

Excel opens a workbook without macros and without updating links. If one of its formulas reads the clock or
draws a random number, it keeps the stored value, because ours prints that one. A sheet that names no paper
gets Letter, the default of the file format, and not whatever the printer at hand holds. The day and the
regional settings of Excel's PDF are written down beside it, and our program is given the same. It runs with
the fonts it brings along, so the number is the same on every computer.

## What a person sees first

`reasons.json` says for each workbook that is not alike what a person named first who looked at both pages,
the part of the engine it belongs to, and the likeness at that moment. Once a workbook has moved by more than
three points the table says "look again": look, and write down what is first now. For workbooks that may not
be named the same file lies in the store.

## A new workbook of our own

A script under `books/` makes one workbook in Excel. Add yours, then:

```
pwsh tools/real-workbooks/make.ps1 -Only <its name>
pwsh tools/real-workbooks/run.ps1 -Store <folder>
```

Add a row to `spec/fixtures/REAL/README.md` and to `spec/excel-verdicts.json`
(`dotnet run --project tools/fixture-verdicts -- probe --path spec/fixtures/REAL/<its name>/input.xlsx`).
Making a workbook again changes its bytes, so Excel has to print it again; `run.ps1` notices.

The comparison itself is `tests/Rendlio.Harness.RealWorkbooks`.
