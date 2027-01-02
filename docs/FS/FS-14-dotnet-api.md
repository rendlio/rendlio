# FS-14 — .NET library (`Rendlio.Sheets`)

This module specifies the .NET library: the same engine as the command line (FS-10), called from a program instead of
started as one. It adds no rendering behaviour.

```csharp
using Rendlio.Sheets;

SheetsConversionResult result = SheetsConverter.Convert("invoice.xlsx", "invoice.pdf");
int pages = result.PageCount;
```

State on 30 December 2026: built and tested from `src/Rendlio.Sheets`, published nowhere (§9 item 6).

## 1. What it promises

1. **The command line's result.** The same workbook with the same options gives the same files, byte for byte, and the
   same report but for its `timings`. Measured on 30 December 2026 with `--deterministic`, in a program with a Turkish
   culture: the 277 fixture workbooks as PDF, PDF/A and PNG and 360 public ones as PDF, each on .NET 8 and on .NET 10,
   all equal.
2. **Synchronous.** A conversion is computing and not waiting, so there are no `*Async` methods. A caller who wants a
   task writes `Task.Run`.
3. **Safe on many threads.** `SheetsConverter` has no state. The options are immutable and the lists in them are copied.
4. **Content never throws.** What is not drawn, or drawn with a difference, is in the report (FS-09). Exceptions are for
   a file that cannot be read, a limit, a cancellation, a wrong argument and a fault (§6).
5. **No framework.** No dependency injection, no logging, no configuration: a static class, a record and a result.

## 2. One assembly, one namespace

1. The package holds **one assembly for each framework**, `Rendlio.Sheets.dll`, with the whole engine inside. The
   engine's own assemblies are never in it: their types would become an API nobody meant to promise.
2. **No type of the engine is public** in it.
3. Every public type is in the namespace **`Rendlio.Sheets`**. The namespace `Rendlio` stays empty (FS-00 §2).
4. The name of every public type begins with **`Sheets`**, so that it reads alone and clashes with nothing.
5. What other programs may build on is the JSON of the report (FS-09 §2), not a type of the engine.
6. The name of the command, `rendlio`, is FS-10's. This module decides nothing about it.

**How it is made.** `Rendlio.Sheets.csproj` compiles the sources of all engine projects a second time, from copies in
`obj/` with three changes: a type that is `public` becomes `internal`, the documentation comments go, and a `#line`
leads messages, stack traces and the debugger back to the file in the repository. A tool that merges finished
assemblies would do the first of these too. It would be one more dependency, and it would rewrite the program that
ships after the compiler has checked it. Two rules follow for the engine's code:

- A top-level type stands at the beginning of its line, in a file-scoped namespace. `dotnet format` holds this already.
- Where one file uses two namespaces of the engine that both have a type of the same name, it writes the full name. In
  the engine's own projects one of the two is invisible; here both are there, and the build of `Rendlio.Sheets` says so.

**What guards it.** `tests/Rendlio.Sheets.Tests/PackageTests` packs the library and reads the package: the one assembly,
its public types, their namespace and names, its documentation and what it embeds. The same check, given an engine
assembly, finds its public types.

## 3. Public surface

```csharp
public static class SheetsConverter
{
    // Four overloads: the workbook from a path or a stream, the document to a path or a stream.
    public static SheetsConversionResult Convert(
        string inputPath,   // or Stream input
        string outputPath,  // or Stream output
        SheetsConversionOptions? options = null,
        CancellationToken cancellationToken = default);
}

public sealed class SheetsConversionResult
{
    public SheetsCompatibilityReport Report { get; }
    public IReadOnlyList<string> Files { get; }     // full paths, in page order; empty for a stream
    public int PageCount { get; }
    public SheetsConversionStatus Status { get; }   // Success, Warnings or UnsupportedContent
}
```

`SheetsCompatibilityReport` has what a program acts on: the verdict, the pages, the sheets, the features, the warnings
and the fonts, as `SheetsReport…` types with the field names of FS-09 §2 written out. `ToJson()` gives the whole report,
the bytes the command line writes with `--report`.

`SheetsFeatureStatus` has no value for a feature that is drawn as it should be: the report of a conversion lists none.
Its numbers begin at 1, so that 0 is free for it. `SheetsConversionStatus` is the verdict of every report. A result has
one of the first three of its values; the other three stand in the report of an exception, and the documentation of each
says of which.

`src/Rendlio.Sheets/PublicAPI.Unshipped.txt` lists every public member that is written in the source, and the build fails
on one that is not in it. The members the compiler writes for the record `SheetsConversionOptions` are not listed: its
constructor, `with`, `==` and `Equals`.

## 4. Options

`SheetsConversionOptions` is a record with `init` properties only. Each property is a row of FS-10 §2 with the same values
and default, checked by the same code. A value that is not allowed throws before the workbook is opened.

| Property | Type | Default | Command line |
|---|---|---|---|
| `Format` | `SheetsOutputFormat` | `Pdf` | `--format`. A file name never decides the format. |
| `Pages` | `string?` | `null`, all | `--pages` |
| `Sheets` | `IReadOnlyList<string>?` | `null`, all visible | `--sheets` |
| `ActiveSheetOnly` | `bool` | `false` | `--active-sheet` |
| `PrintAreas` | `IReadOnlyList<string>` | empty | `--range`, once for each entry |
| `SplitSheets` | `bool` | `false` | `--split-sheets` |
| `DefaultPaper` | `SheetsPaperSize` | `Letter` | `--default-paper` |
| `Dpi` | `int` | 150 | `--dpi` |
| `PngFileNamePattern` | `string` | `{stem}-{page}.png` | `--png-pattern` |
| `Title` | `string?` | `null` | `--title` |
| `Culture` | `string?` | `null`: the profile's, else `en-US` | `--culture` |
| `RegionalProfile` | `string?` | `null` | `--regional-profile` with a shipped name |
| `RegionalProfilePath` | `string?` | `null` | `--regional-profile` with a path |
| `FontDirectories` | `IReadOnlyList<string>` | empty | `--fonts-dir`, once for each entry. A folder that does not exist is refused here. |
| `UseSystemFonts` | `bool` | `false` | `--use-system-fonts` |
| `Recalculate` | `SheetsRecalculation`: `Auto`, `Off`, `Strict` | `Auto` | `--recalculate` |
| `ReferenceDate` | `DateOnly?` | `null`: today in UTC | `--reference-date` |
| `Deterministic` | `bool` | `false` | `--deterministic` |
| `Timeout` | `TimeSpan?`, rounded up to whole seconds | `null`: 300 s or `RENDLIO_TIMEOUT` | `--timeout` |
| `MaxMemoryMegabytes` | `int?` | `null`: none or `RENDLIO_MAX_MEMORY` | `--max-memory` |

Not here: `--emit-ir`, a tool for work on the engine; and
`--report`, `--quiet`, `--verbose` and `--log-json`, which are about a console. A test holds the table and this list to
the options `convert` has, so that a new one is taken in or named here.

**What the chosen format does not use** is checked all the same: a `Dpi` or a `PngFileNamePattern` that is not allowed is
refused for a PDF too, and one that is allowed changes nothing in it. Several files need a folder, so PNG and
`SplitSheets` with an output stream are refused.

**A `PngFileNamePattern` is a name and not a path.** One with `/`, `\`, `:` or a control character is refused, on
every system: the folder is the output path, and what somebody typed into a form cannot lead out of it. The command line
takes such a pattern (FS-07 OPEN-11). With `SplitSheets`, a pattern for PNG without `{stem}` names the same files for every
sheet and is refused before the workbook is read.

**Regional profile.** A name and a path are two options, and both together are refused. A program that hands on what
somebody chose in a form hands on a name, and no name opens a file. The form `windows-default:<culture>` is no name of a
profile and is refused like any other: it takes the settings of the computer.

**Environment.** The limits of FS-12 §5 (`RENDLIO_MAX_*`, `RENDLIO_TIMEOUT`) and `RENDLIO_SANDBOX` (FS-12 §16) hold here
as on the command line: they protect a server whatever program runs on it, and the message of a limit names the variable
that raises it. A variable that cannot be read, or an option the sandbox refuses, throws `InvalidOperationException`.
What decides how a document looks comes from the options alone: `RENDLIO_CULTURE`, `RENDLIO_FONTS_DIR` and
`RENDLIO_RECALCULATE` are not read.

## 5. Behaviour

1. **An input stream** is read from its position to its end into memory, up to one byte past the file size limit, before
   anything else. It does not have to seek, it stays open, and it stands at its end afterwards. It has no name, so
   `Title` has no fallback, and `SplitSheets` and a `{stem}` are refused. One that can seek, holds something and stands at
   its end is an `ArgumentException`: a library has just saved the workbook into it, and nobody went back to the
   beginning. One with nothing in it is an invalid workbook, as an empty file is, and the message says that it is empty.
2. **An output stream** receives the finished document in one piece, from its position on. It does not have to seek, it
   is neither flushed nor closed, and it stands behind the document afterwards. An exception it throws reaches the caller
   as it is.
3. **An output path** names the document; its folder has to exist. For PNG and `SplitSheets` it names an existing
   folder. Files get their names when all are finished (FS-12 §10). The workbook is never written over, also when the
   input is a `FileStream` on it.
4. **The process is the caller's.** The library never ends it. FS-12 §8 item 4, the end of a process whose conversion is
   stuck in a native call, is for the command alone. A conversion that is stuck there outlives its limit here.
5. **Limit and cancellation.** The bytes of the workbook are read once before the conversion begins, a file for its
   digest and a stream into memory. That reading asks the token at every 80 KB and ends one byte past the size limit;
   the time counts from there. From then on both are looked at between the stages, before every page that is laid out or
   written, and at every thousandth cell that is read or measured. Nothing is written then. Measured on 2 January 2027
   over 687 workbooks, each cancelled at three chance moments: of 1,353 conversions that were still running, half came
   back within a millisecond, 99 of 100 within 0.04 seconds and the last after 0.7. The eight that take longer than 1.5
   seconds came back at most 0.3 seconds after their time limit.
6. **An older document** stays as it is when a conversion ends before its files get their names (FS-12 §10).
7. **Memory** is measured for the process (FS-12 §7), so `MaxMemoryMegabytes` counts the rest of the program too.
8. **Determinism.** Two calls with the same bytes and the same options give the same PNG pages, the same PDF when
   `Deterministic` is set, and the same report but for its `timings`. `ReferenceDate` is an option like the others, and
   without it the day of the call is one.

## 6. Exceptions

| Exception | When | FS-10 §4 |
|---|---|---|
| `ArgumentException` and its kinds | a path, a stream or an option that is not allowed; the output is the workbook | 3 |
| `FileNotFoundException`, `DirectoryNotFoundException`, `UnauthorizedAccessException`, `IOException` | the workbook cannot be opened, or the output cannot be written | 3 |
| `SheetsInvalidInputException` | the file is not a workbook that can be read, or has not got the sheet, page or range the options name, or has nothing to print; `Code` is the W-code of the first kind and `null` for the other two. | 3 |
| `SheetsResourceLimitException` | a limit of FS-12 §5; `Code` is its W-code | 4 |
| `OperationCanceledException` | the caller's token | 4 |
| `SheetsConversionException` | with `Recalculate` `Strict` alone: a formula that cannot be calculated as Excel does it (FS-11 §3.3). `Report.Status` is `UnsupportedContent`, and the report names the formula | 2 |
| `SheetsConversionException` | with `Recalculate` `Strict` alone: a workbook with formulas, on a system without the formula library (§9 item 5). `Report.Status` is `Error` | 5 |
| `SheetsConversionException` | a fault in the engine; `InnerException` is the fault | 5 |
| `InvalidOperationException` | an environment variable that cannot be read, or an option the sandbox refuses (§4) | 3 |

The two `Sheets…` kinds derive from `SheetsConversionException`, and all three carry the report as far as it got.
Messages name the property of the options, never the flag, and so do the `Message` of a warning and the `Detail` of a
feature. The JSON of the report is the command line's and keeps the flag.

## 7. Versions

1. SemVer 2.0. A break of the public surface only with a new major version.
2. `PublicAPI.Unshipped.txt` moves into `PublicAPI.Shipped.txt` with the first release. A line that leaves the second
   file is a break.
3. A new option is a new `init` property of `SheetsConversionOptions`, never a new parameter; a new fact is a new property
   of the result or the report. Neither breaks a program that is compiled already. No public type is a positional
   record, where a new member replaces the constructor, and the classes have no public constructor at all. The engine's
   own records take new members the same way.
4. An `enum` may gain values. A program that switches over one needs a default.

## 8. Frameworks

1. `net8.0` and `net10.0`, with the same public surface: `EnablePackageValidation` compares the two.
2. Nothing is promised about trimming or compilation ahead of time. With `IsAotCompatible` the compiler's analyzers
   found nothing on 29 December 2026, but no program was compiled that way (OPEN-6). The switch is not left on: it adds
   a package at the version of whichever SDK runs, and the lock file would differ from one computer to the next.

## 9. The packages

1. **Documentation.** The XML holds the public types alone, and CS1591 is an error in this project. The page on nuget.org
   is `src/Rendlio.Sheets/README.md`, packed as the package's readme. Every piece of code on it is a whole program, and a
   test takes it from the package, builds it against the package and runs it.
2. **What it needs:** SkiaSharp, HarfBuzzSharp, their Linux binaries, PDFsharp, and
   `System.Security.Cryptography.Pkcs` 8.0.2, because with PDFsharp's own minimum a program gets 8.0.1, which has two
   published advisories. The other versions this repository pins are not handed on: with them the package asked for
   `Microsoft.Extensions.Logging` 10 on .NET 8 too, and a program with version 8 of it could not be restored (NU1605).
3. **Licence:** the Purpose Source License 1.0. Its identifier is not on the SPDX list, so both packages declare it by
   file (`PackageLicenseFile`), with `LICENSE.txt` and `NOTICE` at the root and the licences of what is inside in
   a folder `licenses`. Accepting it is not made a condition of installing.
4. **The tool** `Rendlio.Sheets.Tool` is a package of its own, from `src/Rendlio.Cli`: `PackAsTool`, with the bare
   command name `rendlio`; the product stands in the grammar (`rendlio sheets <verb>`, FS-10 §1).
5. **Formula library:** `runtimes/<rid>/native/`, for each system that `artifacts/native/` holds when the library is
   packed (FS-11 §5.3). Without it, rules that need it are refused and reported, as on the command line. Checked on
   29 December 2026 with the libraries of release 1.0.2 on Windows, in a plain and in a published program.
6. **The library is not published.** `release.yml` neither packs nor pushes it. The first publication needs the owner's
   word, an icon in the package, a pack and a push step, and its name in the publishing policy on
   nuget.org.

## 10. Feature registry entries

| id | title | milestone |
|---|---|---|
| F-PARSE-api-load | .NET library: a workbook from a path or a stream | M4 |
| F-PDF-api-render | .NET library: PDF and PDF/A to a path or a stream | M4 |
| F-PNG-api-render | .NET library: PNG pages into a folder | M4 |
| F-REC-api-recalc-option | .NET library: recalculation as an option (FS-11 §3) | M4 |
| F-SEC-api-limits-options | .NET library: time and memory limits as options | M4 |

This module defines no warning codes.

## 11. Tests

`tests/Rendlio.Sheets.Tests` runs on both frameworks and holds §1 to §9: every option and every twelfth fixture workbook
against the command line, started as a program; the contracts of §5 and §6; and, once, the package: with a new program
that references nothing else, and with every program on its page, the web server among them, which is asked for a
download. Which other tests run on .NET 8 is FS-00 §5's.

Traceability: **PKG-03**, the .NET library: this module. **ENG-13**, exit codes: §6 and `SheetsConversionStatus`.
**ENG-33**, deterministic output: §1 and `Deterministic`. **ENG-34**, no network: nothing here adds any.

## 12. Open decisions

| # | Decision | What it needs |
|---|---|---|
| ~~OPEN-1~~ | ~~Licence text in the package~~ | Resolved: by file (§9 item 3). |
| ~~OPEN-2~~ | ~~A page range~~ | Resolved: `Pages`, as `--pages`. |
| ~~OPEN-3~~ | ~~`Dpi` 150 or 96~~ | Resolved 2026-10-01: 150, as FS-10. |
| OPEN-4 | `win-arm64` | A run of the fixtures on such a machine. The packages bring its binaries; the formula library does not. |
| ~~OPEN-5~~ | ~~Format from the file name~~ | Resolved 2026-10-01: never. |
| OPEN-6 | A program compiled ahead of time with the library | Publish one for `linux-x64` and `win-x64` and run the fixtures through it before the package claims it. |
| OPEN-7 | `diagnose`, and several documents from one reading of a workbook | A caller who needs one. Both can be added without a break; `SheetsFeatureStatus` then gets its value 0, for a feature that is drawn. |
| OPEN-8 | A name for a workbook that comes from a stream, for the title, `&F` and `{stem}` | A caller who needs it; one more property. |
