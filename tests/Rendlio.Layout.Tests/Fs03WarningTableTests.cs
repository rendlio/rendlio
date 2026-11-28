using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="LayoutWarnings"/> against the document it transcribes: FS-03's own "Warning codes"
/// table.
/// </summary>
/// <remarks>
/// <para>
/// A table registered in code is a hand copy, and a hand copy of a document that keeps moving is
/// exactly as trustworthy as the last time somebody re-read it. So these tests read
/// <c>docs/FS/FS-03-layout-print.md</c> — the only copy that is normative — and pin both columns to
/// it: the wording every code carries, and the severity every code this module <em>raises</em> is
/// recorded with. Same shape, and the same reason, as
/// <c>Rendlio.Ooxml.Tests.ParseWarningsTests.FsTable</c>, which was written after two FS edits rode
/// past a green suite.
/// </para>
/// <para>
/// The severity half only reaches the codes §4 emits. The other nineteen rows are registered and
/// not yet raised; the child that raises one brings its drive here.
/// </para>
/// </remarks>
public sealed partial class Fs03WarningTableTests
{
    private const string Fs03 = "docs/FS/FS-03-layout-print.md";
    private const string WarningCodesHeading = "## Warning codes";

    /// <summary>Every row of FS-03's table: code and message template, as the FS writes them.</summary>
    public static TheoryData<string, string> FsRows
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach ((string code, string _, string message) in WarningTable())
            {
                data.Add(code, message);
            }

            return data;
        }
    }

    /// <summary>The codes FS-03 §4, §6 and §11 raise, each with a drive that reaches its emit site.</summary>
    public static TheoryData<string> EmittedCodes =>
    [
        LayoutWarnings.InvalidPrintArea,
        LayoutWarnings.SheetHasNoPrintableContent,
        LayoutWarnings.ColumnExceedsPrintableWidth,
        LayoutWarnings.RowExceedsPrintableHeight,
        LayoutWarnings.InvalidPrintTitles,
        LayoutWarnings.HeaderFooterPictureNotRendered,
        LayoutWarnings.AlignWithMarginsTreatedAsTrue,
        LayoutWarnings.UnparseableHeaderFooterSequence,
        LayoutWarnings.PathFieldEmpty,
    ];

    [Fact]
    public void The_FS_document_still_holds_the_table_this_class_transcribes()
    {
        // Read before anything is compared to it: a row parser that matched nothing would make
        // every theory below vacuous and all of them would pass. The loose count is every line in
        // the section that opens a code cell at all, so a reformatted table fails here rather than
        // silently shrinking the set under test.
        string section = WarningCodesSection();
        (string Code, string Severity, string Message)[] rows = WarningTable();

        rows.Length.ShouldBe(CodeRowStart().Count(section));
        rows.Length.ShouldBeGreaterThan(20);

        // In FS order, not as a set, so a row inserted in the middle of the FS table is visible as
        // one. Both directions: a code the FS drops has to leave the registration, and a code
        // registered here that the FS never states is a code no document owns.
        rows.Select(static row => row.Code).ShouldBe(RegisteredCodes());
    }

    [Fact]
    public void Every_registered_code_is_inside_the_range_FS_00_gives_this_module()
    {
        // FS-00 §8 partitions the W-code space; W3xxx is FS-03's. A code from another module's
        // range registered here would make WarningMessageTable.Combine throw at composition, in
        // whichever run happened to compose both tables first.
        foreach (string code in RegisteredCodes())
        {
            code.ShouldStartWith("W3");
            int.Parse(code[1..], CultureInfo.InvariantCulture).ShouldBeInRange(3001, 3099);
        }
    }

    [Theory]
    [MemberData(nameof(FsRows))]
    public void Every_row_the_FS_writes_is_registered_with_the_FS_wording(string code, string message)
    {
        LayoutWarnings.Messages.Contains(code).ShouldBeTrue(code);

        // The one rewrite LayoutWarnings is allowed to make, applied here rather than assumed:
        // FS-03 writes named holes and WarningMessageTable.Format is string.Format, so the holes
        // become positional in order of appearance. Everything else must be the FS text.
        Template(code).ShouldBe(Positional(message), code);
    }

    [Fact]
    public void Every_code_this_module_declares_has_a_template_that_formats()
    {
        // The direction the FS-driven theories cannot take: a constant with no row in the table is
        // a code that throws ArgumentException the first time a call site names it, and a row with
        // an unescaped brace is one that throws FormatException there instead — both on an
        // operator's machine, in the middle of a conversion.
        foreach (string code in RegisteredCodes())
        {
            LayoutWarnings.Messages.Contains(code).ShouldBeTrue(code);
            Should.NotThrow(() => Template(code), code);
        }
    }

    [Theory]
    [MemberData(nameof(EmittedCodes))]
    public void Every_code_the_module_raises_carries_the_FS_severity(string code)
    {
        WarningSeverity expected = Severity(Column(code));

        Emit(code).Severity.ShouldBe(expected, code);
    }

    [Fact]
    public void The_severity_column_uses_only_the_names_FS_09_defines()
    {
        foreach ((string code, string severity, string _) in WarningTable())
        {
            severity.ShouldBeOneOf(["error", "warn", "info"], code);
        }
    }

    /// <summary>
    /// Runs the shortest input that reaches <paramref name="code"/>'s emit site and returns the
    /// warning it recorded. What each code means has its own test in
    /// <c>PrintRegionsTests</c>; what is under test here is only the severity it carries.
    /// </summary>
    private static ReportWarning Emit(string code)
    {
        // Over every table a layout run can reach rather than FS-03's alone: the §11 drives shape a
        // header through FS-06, whose Calibri → Carlito substitution writes a W5xxx into the same
        // builder, and a table without that code would throw before the W3xxx under test was read.
        var builder = new ReportBuilder(LayoutEngineRun.Messages);

        // §11.1's tokenizer is where three of the four §11 codes are decided, once per string a
        // sheet uses — so the drive is the string itself.
        string? headerFooter = code switch
        {
            LayoutWarnings.HeaderFooterPictureNotRendered => "&G",
            LayoutWarnings.UnparseableHeaderFooterSequence => "&K01+000",
            LayoutWarnings.PathFieldEmpty => "&Z",
            _ => null,
        };

        if (headerFooter is not null)
        {
            HeaderFooterTokenizer.Tokenize(headerFooter, builder, ReportLocation.ForSheet("Sheet1"));
            return Recorded(builder, code);
        }

        // §11.4's W3009 is a decision about a sheet that drew a header, made when the sheet's pages
        // are done — which is the engine's second pass, so the drive is a whole layout.
        if (code is LayoutWarnings.AlignWithMarginsTreatedAsTrue)
        {
            Sheet aligned = Of([PlainRow(1, TestSheets.Text("A1", "x"))]) with
            {
                Print = PageSetupRun.Print() with
                {
                    HeaderFooter = PageSetupRun.EmptyHeaderFooter with { AlignWithMargins = false, OddHeader = "x" },
                },
            };

            using var text = TextStage.Create(builder);
            new LayoutEngine(new LayoutInputs(
                    Styles([Xf()]),
                    MdwCalibrationTests.Font(requested: "Calibri", used: "Carlito"),
                    11.0,
                    text.Fonts,
                    text.Shaper,
                    ResourceLimits.Defaults,
                    CfReferenceDate.DeterministicReferenceDate,
                    "0.0.0",
                    new string('0', 64)))
                .Layout(
                    new WorkbookModel(DateSystem.Date1900, [aligned], [], null, WorkbookDetections.None),
                    LayoutEngineRun.Options,
                    builder);
            return Recorded(builder, code);
        }

        Sheet sheet = code switch
        {
            // A sheet with one cell of text, so the fallback has a used range to fall back to.
            LayoutWarnings.InvalidPrintArea => Of([PlainRow(3, TestSheets.Text("C3", "x"))]),

            // A sheet whose only cell states a style that paints nothing.
            LayoutWarnings.SheetHasNoPrintableContent => Of([PlainRow(3, Blank("C3", 0))]),

            // §6.3 step 4 for a column: 152.4 stored characters is 800.25 pt at MDW 7, past Letter
            // portrait's 511.2 pt of printable width.
            LayoutWarnings.ColumnExceedsPrintableWidth => Of(
                [PlainRow(1, TestSheets.Text("A1", "x"))],
                columns: [new ColumnSpan(1, 1, WidthChars: 152.4, Hidden: false, CustomWidth: true, StyleXf: null, OutlineLevel: 0)]),

            // §6.3 step 4 for a row: a 400 pt row against a 400 % scale, whose budget is Letter
            // portrait's 684 pt of printable height divided by four.
            LayoutWarnings.RowExceedsPrintableHeight => Of(
                [new Row(1, HeightPt: 400.0, Hidden: false, CustomHeight: true, StyleXf: 0, CustomFormat: false, OutlineLevel: 0, [TestSheets.Text("A1", "x")])])
                with
            {
                Print = PageSetupRun.Print(PageSetupRun.EmptyPageSetup with { Scale = 400 }),
            },

            // §6.1: a Print_Titles name that parses as a rectangle, which is not a row or column range.
            LayoutWarnings.InvalidPrintTitles => Of([PlainRow(1, TestSheets.Text("A1", "x"))]),

            _ => throw new InvalidOperationException(
                $"'{code}' is in EmittedCodes with no drive: add one rather than dropping the row."),
        };

        IReadOnlyList<DefinedName> names = code switch
        {
            LayoutWarnings.InvalidPrintArea =>
                [new DefinedName(DefinedName.PrintArea, LocalSheetId: 0, "Sheet1!#REF!", Areas: [])],
            LayoutWarnings.InvalidPrintTitles =>
            [
                new DefinedName(
                    DefinedName.PrintTitles,
                    LocalSheetId: 0,
                    "Sheet1!$A$1:$B$2",
                    [new NameArea("Sheet1", NameAreaKind.Rectangle, Range("A1", "B2"))]),
            ],
            _ => [],
        };

        if (code is LayoutWarnings.InvalidPrintArea or LayoutWarnings.SheetHasNoPrintableContent)
        {
            PrintRegions.For(sheet, names, Styles([Xf()]), NoConditionalFormatFacets.Instance, NoDrawingFacets.Instance, builder);
        }
        else
        {
            // The three §6 codes are raised by the pagination pass, which runs §4 and §5 on its way.
            SheetPaginator.Paginate(
                sheet,
                names,
                Styles([Xf()]),
                NoConditionalFormatFacets.Instance,
                MdwCalibrationTests.Font(requested: "Calibri", used: "Carlito"),
                normalSizePt: 11.0,
                builder,
                LayoutReport.Budget(),
                LayoutReport.Grids(),
                NoAutoHeightCells.Instance);
        }

        return Recorded(builder, code);
    }

    /// <summary>The one warning of a code a drive recorded.</summary>
    private static ReportWarning Recorded(ReportBuilder builder, string code) =>
        LayoutReport.Seal(builder).Warnings
            .Single(warning => string.Equals(warning.Code, code, StringComparison.Ordinal));

    /// <summary>
    /// FS-03's "Warning codes" section, sliced out by heading so no other table in the module can
    /// contribute rows.
    /// </summary>
    private static string WarningCodesSection()
    {
        string document = RepoPaths.Text(Fs03);

        int start = document.IndexOf(WarningCodesHeading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"'{WarningCodesHeading}' is gone from {Fs03}");

        int end = document.IndexOf("\n## ", start + WarningCodesHeading.Length, StringComparison.Ordinal);

        return end < 0 ? document[start..] : document[start..end];
    }

    private static (string Code, string Severity, string Message)[] WarningTable() =>
    [
        .. CodeRow().Matches(WarningCodesSection()).Select(static row => (
            row.Groups["code"].Value,
            row.Groups["severity"].Value,

            // The message cell is a markdown code span in this module's table. The backticks are
            // formatting, not wording.
            row.Groups["message"].Value.Trim('`'))),
    ];

    /// <summary>Every code <see cref="LayoutWarnings"/> declares, in declaration order.</summary>
    private static string[] RegisteredCodes() =>
    [
        .. typeof(LayoutWarnings)
            .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(static field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(static field => (string)field.GetRawConstantValue()!),
    ];

    private static string Column(string code) =>
        WarningTable().Single(row => string.Equals(row.Code, code, StringComparison.Ordinal)).Severity;

    private static WarningSeverity Severity(string spelling) => spelling switch
    {
        "error" => WarningSeverity.Error,
        "warn" => WarningSeverity.Warn,
        "info" => WarningSeverity.Info,
        _ => throw new InvalidOperationException($"FS-03 spells this severity '{spelling}'."),
    };

    /// <summary>The template <see cref="LayoutWarnings.Messages"/> registered for a code.</summary>
    /// <remarks>
    /// <see cref="WarningMessageTable"/> publishes no reader for a template, so the one route to it
    /// is to format it with markers and read them back. The markers are what make the comparison in
    /// <see cref="Every_row_the_FS_writes_is_registered_with_the_FS_wording"/> exact rather than
    /// approximate.
    /// </remarks>
    private static string Template(string code)
    {
        object?[] markers = [.. Enumerable.Range(0, 8).Select(static index => (object?)Marker(index))];
        string formatted = LayoutWarnings.Messages.Format(code, markers);

        for (int index = 0; index < markers.Length; index++)
        {
            formatted = formatted.Replace(
                Marker(index),
                "{" + index.ToString(CultureInfo.InvariantCulture) + "}",
                StringComparison.Ordinal);
        }

        return formatted;
    }

    /// <summary>A stand-in for one template argument, chosen so no FS wording can contain it.</summary>
    private static string Marker(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"☃{index}☃");

    /// <summary>Rewrites the FS's named holes as positional ones, in order of appearance.</summary>
    private static string Positional(string message)
    {
        int next = 0;
        return Placeholder().Replace(
            message,
            _ => "{" + next++.ToString(CultureInfo.InvariantCulture) + "}");
    }

    /// <summary>One row of the FS's markdown table: <c>| code | severity | message | when |</c>.</summary>
    [GeneratedRegex(
        @"^\|\s*(?<code>W[0-9]{4})\s*\|\s*(?<severity>[a-z/]+)\s*\|\s*(?<message>[^|]*?)\s*\|",
        RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex CodeRow();

    /// <summary>Anything that opens a code cell, however the rest of the row is shaped.</summary>
    [GeneratedRegex(@"^\|\s*W[0-9]{4}\b", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex CodeRowStart();

    /// <summary>A named or positional <c>string.Format</c> hole.</summary>
    [GeneratedRegex(@"\{[A-Za-z0-9][A-Za-z0-9]*\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();
}
