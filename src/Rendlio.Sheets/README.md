# Rendlio Sheets for .NET

Converts Excel workbooks (`.xlsx`, `.xlsm`) to PDF, PDF/A-2b and PNG inside your own program on .NET 8 and .NET 10,
without Excel or LibreOffice, and reports every difference from Excel's own pages that it knows of.

```shell
dotnet add package Rendlio.Sheets
```

## A file to a PDF

```csharp
using Rendlio.Sheets;

SheetsConverter.Convert("invoice.xlsx", "invoice.pdf");
```

A third argument, `SheetsConversionOptions`, chooses sheets and pages, PDF/A or PNG, and the paper of a workbook that
names none: `DefaultPaper` is Letter unless you set A4.

## A stream to a PDF

```csharp
using Rendlio.Sheets;

using var workbook = File.OpenRead("invoice.xlsx");
using var pdf = new MemoryStream();
SheetsConverter.Convert(workbook, pdf);
```

The workbook can just as well be an upload, or what another library has saved into a `MemoryStream`. A stream is read
and written from where it stands, so set the `Position` of a `MemoryStream` back to 0 between writing it and reading
it: of the workbook before this call, and of the PDF after it. Both streams stay open.

## A download in an ASP.NET Core app

```csharp
using Rendlio.Sheets;

var app = WebApplication.CreateBuilder(args).Build();

app.MapGet("/invoice", () =>
{
    var pdf = new MemoryStream();
    SheetsConverter.Convert("invoice.xlsx", pdf);
    pdf.Position = 0;
    return Results.File(pdf, "application/pdf", "invoice.pdf");
});

app.Run();
```

Any number of conversions can run at the same time. Each takes one thread while it works.

## What comes back

```csharp
using Rendlio.Sheets;

SheetsConversionResult result = SheetsConverter.Convert("invoice.xlsx", "invoice.pdf");

Console.WriteLine($"{result.PageCount} pages, {result.Status}");
foreach (SheetsReportFeature feature in result.Report.Features)
{
    Console.WriteLine($"{feature.Status}: {feature.Detail}");
}
```

`Status` is `Success`, `Warnings` or `UnsupportedContent`, and the PDF was written in all three. `Features` names what is
drawn with a known difference (`Approximated`), what is missing (`Unsupported`) and what was left aside (`Skipped`), such
as a macro, or a formula that has no result and prints empty, each with the places in the workbook. `Warnings` adds
single remarks, and `ToJson()` gives the whole report. It does not name everything yet, so look at a few of your own
workbooks beside Excel's pages first.

When nothing could be written, there is an exception: `SheetsInvalidInputException` for a file that is not a workbook,
has a password or has nothing to print, `SheetsResourceLimitException` for a limit of time, memory or size,
`OperationCanceledException` for your own `CancellationToken`.

## Where it runs

On .NET 8 and .NET 10, tested on Windows x64 and Linux x64. The package also brings its native libraries for Linux Arm64
and for macOS on Apple silicon. It needs no Office, no network and no installed fonts. Letters that its own fonts do not
have, such as Chinese ones, need a font of yours: name its folder in `FontDirectories`.

- **Formulas** print with the results that Excel saved. In a workbook that a program wrote they are calculated, if every
  one of them can be calculated as Excel does it: a single one that cannot leaves them all with the result the file has,
  or empty, and the report names it. Calculating needs Windows x64, macOS on Apple silicon, or a Linux with glibc 2.34
  or newer. Elsewhere, on Alpine Linux for one, no formula is calculated, and conditional formats with a formula are not
  applied. The report says so.
- **The first conversion** of a process takes a second or two longer than the next ones, because .NET compiles the code
  then.
- **`dotnet publish`** without a system takes the native libraries of every system along, more than 200 MB. With
  `-r linux-x64` or `-r win-x64` it is less than 50 MB.

## Licence

Rendlio Sheets is published under the [Purpose Source License 1.0](https://rendlio.com/license): free for personal use,
smaller organizations, non-profits, public schools, universities and public bodies. Only large commercial organizations
(at least 100 people, or at least USD 1 million in revenue in their last completed year) pay a yearly licence fee that
supports charities: for this project alone, or one annual Pass for every project under this licence, through the
[Purpose Source Association](https://purposesource.org).

## More

- [Known limits](https://rendlio.com/docs/install#known-limits): what is not drawn yet
- [rendlio.com](https://rendlio.com): the documentation, and how close the pages are to Excel's
- [github.com/rendlio/rendlio](https://github.com/rendlio/rendlio): the source, and where to report a page that is wrong
