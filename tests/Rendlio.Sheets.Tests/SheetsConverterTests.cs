using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Rendlio.Sheets.Tests;

/// <summary>What FS-14 §3 to §6 promise of <see cref="SheetsConverter"/>.</summary>
public sealed class SheetsConverterTests
{
    private static readonly string ProfileFile = Path.Combine(Programs.Root, "spec", "regional-profiles", "fr-CH.json");

    private static readonly SheetsConversionOptions Repeatable =
        new() { Deterministic = true, ReferenceDate = new DateOnly(2026, 12, 29), Title = "Same" };

    [Fact]
    public void Paths_and_streams_in_any_pair_give_the_same_document()
    {
        using var folder = new Folder();
        string workbook = folder.Workbook();
        byte[] bytes = File.ReadAllBytes(workbook);
        using var fromPath = new MemoryStream();
        using var fromStream = new MemoryStream();
        using var input = new ForwardOnly(bytes);

        // A page with the name of the file in its header would differ: a stream has no name.
        SheetsConversionOptions options = Repeatable with { PrintAreas = [], Sheets = ["First"] };
        SheetsConversionResult result = SheetsConverter.Convert(workbook, folder.At("path.pdf"), options);
        SheetsConverter.Convert(workbook, fromPath, options).Files.ShouldBeEmpty();
        SheetsConverter.Convert(input, fromStream, options).PageCount.ShouldBe(TestWorkbook.PagesPerSheet);
        using (var again = new MemoryStream(bytes))
        {
            SheetsConverter.Convert(again, folder.At("stream.pdf"), options).Files.ShouldBe([folder.At("stream.pdf")]);
        }

        result.Files.ShouldBe([folder.At("path.pdf")]);
        fromPath.ToArray().ShouldBe(File.ReadAllBytes(folder.At("path.pdf")));
        fromStream.ToArray().ShouldBe(File.ReadAllBytes(folder.At("stream.pdf")));
        Encoding.ASCII.GetString(fromStream.ToArray(), 0, 5).ShouldBe("%PDF-");

        input.IsDisposed.ShouldBeFalse();
        fromStream.CanWrite.ShouldBeTrue();
    }

    [Fact]
    public void A_stream_is_read_and_written_from_where_it_stands()
    {
        using var input = new MemoryStream([1, 2, 3, .. TestWorkbook.Bytes()]);
        using var output = new MemoryStream();
        input.Position = 3;
        output.Write("before"u8);

        SheetsConverter.Convert(input, output);

        Encoding.ASCII.GetString(output.ToArray(), 0, 11).ShouldBe("before%PDF-");
        input.Position.ShouldBe(input.Length);
        output.Position.ShouldBe(output.Length);
    }

    /// <summary>A library saved the workbook into the stream, and nobody went back to its beginning.</summary>
    [Fact]
    public void A_stream_that_stands_at_its_end_is_not_called_a_damaged_workbook()
    {
        using var input = new MemoryStream();
        input.Write(TestWorkbook.Bytes());

        ArgumentException refused = Should.Throw<ArgumentException>(() => SheetsConverter.Convert(input, new MemoryStream()));
        refused.ParamName.ShouldBe("input");
        refused.Message.ShouldStartWith("The stream stands at its end, so there is nothing to read. Set its Position to 0 first.");

        input.Position = 0;
        SheetsConverter.Convert(input, new MemoryStream()).PageCount.ShouldBePositive();
    }

    [Fact]
    public void A_relative_path_counts_from_the_current_folder_and_the_files_are_named_in_full()
    {
        using var folder = new Folder();
        string workbook = Path.GetRelativePath(Environment.CurrentDirectory, folder.Workbook());

        SheetsConverter.Convert(workbook, Path.GetRelativePath(Environment.CurrentDirectory, folder.At("out.pdf")))
            .Files.ShouldBe([folder.At("out.pdf")]);
        SheetsConverter.Convert(
                workbook,
                Path.GetRelativePath(Environment.CurrentDirectory, folder.Path),
                new() { Format = SheetsOutputFormat.Png, Dpi = 96, Pages = "1" })
            .Files.ShouldBe([folder.At("book-1.png")]);

        folder.FileNames.ShouldBe(["book-1.png", "book.xlsx", "out.pdf"]);
    }

    [Fact]
    public void An_older_and_longer_document_is_replaced_and_nothing_of_it_stays()
    {
        using var folder = new Folder();
        using var fresh = new MemoryStream();
        File.WriteAllBytes(folder.At("out.pdf"), new byte[2_000_000]);

        SheetsConverter.Convert(folder.Workbook(), folder.At("out.pdf"), Repeatable);
        SheetsConverter.Convert(folder.At("book.xlsx"), fresh, Repeatable);

        File.ReadAllBytes(folder.At("out.pdf")).AsSpan().SequenceEqual(fresh.ToArray()).ShouldBeTrue();
    }

    [Fact]
    public void A_list_the_caller_changes_later_does_not_change_a_conversion_that_runs()
    {
        List<string> sheets = ["First"];
        using var input = new ForwardOnly(TestWorkbook.Bytes()) { OnRead = sheets.Clear };

        SheetsConverter.Convert(input, new MemoryStream(), new() { Sheets = sheets }).PageCount.ShouldBe(TestWorkbook.PagesPerSheet);

        sheets.ShouldBeEmpty();
    }

    [Fact]
    public void The_report_says_what_a_program_acts_on()
    {
        using var folder = new Folder();

        SheetsConversionResult result = SheetsConverter.Convert(folder.Workbook(), folder.At("out.pdf"));

        result.PageCount.ShouldBe(3 * TestWorkbook.PagesPerSheet);
        result.Status.ShouldBe(result.Report.Status);
        ((int)result.Status).ShouldBeLessThanOrEqualTo(2);
        result.Report.Sheets.Select(static sheet => (sheet.Name, sheet.Index, sheet.Printed, sheet.Hidden, sheet.PageCount))
            .ShouldBe([("First", 0, true, false, 2), ("Second", 1, true, false, 2), ("Hidden", 2, false, true, null), ("Third", 3, true, false, 2)]);
        result.Report.FontSubstitutions.ShouldHaveSingleItem().Requested.ShouldBe("Calibri");
        result.Report.Warnings.ShouldContain(static warning =>
            warning.Code == "W5002" && warning.Severity == SheetsWarningSeverity.Info && warning.Location!.ObjectId == "xl/styles.xml");
        result.Report.ToJson().ShouldContain($"\"version\": \"{result.Report.EngineVersion}\"");
    }

    [Fact]
    public void Content_that_is_not_drawn_is_in_the_report_and_no_exception()
    {
        using var output = new MemoryStream();

        SheetsConversionResult result = SheetsConverter.Convert(
            Path.Combine(Programs.Root, "spec", "fixtures", "PARSE", "detect-only-parts", "input.xlsx"), output);

        result.Report.Features.ShouldNotBeEmpty();
        result.Report.Features.ShouldAllBe(static feature => feature.Count > 0 && feature.Id.StartsWith("F-"));
        output.Length.ShouldBePositive();
    }

    /// <summary>A program has properties to set, and no flags. The JSON is the command's, letter for letter.</summary>
    [Fact]
    public void The_report_names_the_property_and_not_the_flag_of_the_command()
    {
        SheetsCompatibilityReport report = SheetsConverter.Convert(
            Path.Combine(Programs.Root, "spec", "fixtures", "TXT", "cjk-detect", "input.xlsx"), new MemoryStream()).Report;

        string message = report.Warnings.First(static warning => warning.Code == "W5006").Message;
        message.ShouldContain("supply one via FontDirectories");
        message.ShouldContain("with UseSystemFonts.");
        report.Warnings.ShouldAllBe(static warning => !warning.Message.Contains("--"));
        report.Features.Count(static feature => feature.Detail?.Contains("FontDirectories", StringComparison.Ordinal) == true).ShouldBe(2);
        report.Features.ShouldAllBe(static feature => feature.Detail == null || !feature.Detail.Contains("--"));
        report.ToJson().ShouldContain("supply one via --fonts-dir");
        report.ToJson().ShouldContain("Supply a covering font with --fonts-dir");
    }

    /// <summary>A program reads the properties and a person reads the JSON. Both are told the same.</summary>
    [Fact]
    public void Every_property_of_the_report_is_what_its_JSON_says()
    {
        // Between them: a feature and a warning of each kind, a font without a stand-in, a list of places that is cut, a limit,
        // and a file that is no workbook.
        string[] fixtures =
        [
            "IMG/embedded-objects/input.xlsx", "REC/format-eval-rules/input.xlsx", "CF/cellis-cellref/row-wrap.xlsx", "PARSE/encrypted-cfb/input.xlsx",
        ];
        SheetsCompatibilityReport[] reports =
            [.. fixtures.Select(static fixture => ReportOf(Path.Combine(Programs.Root, "spec", "fixtures", fixture)))];

        foreach (SheetsCompatibilityReport report in reports)
        {
            using var json = JsonDocument.Parse(report.ToJson());
            // The JSON is the command's, and names an option by its flag.
            string[] written =
            [
                .. InWords(json.RootElement).Select(static line => line
                    .Replace("--fonts-dir", "FontDirectories", StringComparison.Ordinal)
                    .Replace("--use-system-fonts", "UseSystemFonts", StringComparison.Ordinal)),
            ];
            InWords(report).Except(written).ShouldBeEmpty();
            InWords(report).ShouldBe(written);
            report.Warnings.Select(static warning => warning.Severity).ShouldBeInOrder(SortDirection.Descending);
        }

        reports.Select(static report => (report.Status, report.PageCount > 0)).ShouldBe(
        [
            (SheetsConversionStatus.UnsupportedContent, true), (SheetsConversionStatus.UnsupportedContent, true),
            (SheetsConversionStatus.ResourceLimit, false), (SheetsConversionStatus.InvalidInput, false),
        ]);
        SheetsReportFeature[] features = [.. reports.SelectMany(static report => report.Features)];
        features.Select(static feature => feature.Status).Distinct().Count().ShouldBe(3);
        features.ShouldContain(static feature => feature.LocationsTruncated && feature.Count > feature.Locations.Count);
        features.SelectMany(static feature => feature.Locations).ShouldContain(static place => place.Reference != null);
        features.SelectMany(static feature => feature.Locations).ShouldContain(static place => place.ObjectId != null);
        reports.SelectMany(static report => report.Warnings).Select(static warning => warning.Severity).Distinct().Count().ShouldBe(3);
        reports[0].MissingFonts.ShouldNotBeEmpty();
        reports[0].FontSubstitutions.ShouldNotBeEmpty();
    }

    [Fact]
    public void A_set_of_files_goes_into_a_folder()
    {
        using var folder = new Folder();
        string workbook = folder.Workbook("Report.xlsx");
        string into = folder.Inner("out");

        SheetsConversionResult pages = SheetsConverter.Convert(workbook, into, new() { Format = SheetsOutputFormat.Png, Dpi = 96, Sheets = ["First"] });
        SheetsConversionResult documents = SheetsConverter.Convert(workbook, into, new() { SplitSheets = true });

        pages.Files.ShouldBe([Path.Combine(into, "Report-1.png"), Path.Combine(into, "Report-2.png")]);
        documents.Files.Count.ShouldBe(3);
        documents.Files.ShouldAllBe(static file => File.Exists(file));
        documents.Report.Sheets.Select(static sheet => sheet.FileName)
            .ShouldBe([Path.GetFileName(documents.Files[0]), Path.GetFileName(documents.Files[1]), null, Path.GetFileName(documents.Files[2])]);
    }

    [Fact]
    public void Many_conversions_at_once_give_what_one_gives()
    {
        byte[] workbook = TestWorkbook.Bytes();
        byte[] One()
        {
            using var output = new MemoryStream();
            SheetsConverter.Convert(new MemoryStream(workbook), output, Repeatable);
            return output.ToArray();
        }

        byte[] alone = One();
        byte[][] together = new byte[24][];
        Parallel.For(0, together.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, at => together[at] = One());

        together.Count(one => one.AsSpan().SequenceEqual(alone)).ShouldBe(together.Length);
    }

    /// <summary>What one conversion was asked for never shows in another beside it, as in a server with many users.</summary>
    [Fact]
    public void Conversions_with_other_options_at_once_do_not_touch_each_other()
    {
        byte[] workbook = TestWorkbook.Bytes();
        SheetsConversionOptions[] asked =
        [
            Repeatable,
            Repeatable with { Title = "Other", DefaultPaper = SheetsPaperSize.A4 },
            Repeatable with { Format = SheetsOutputFormat.PdfA2b },
            Repeatable with { RegionalProfile = "de-CH" },
            Repeatable with { Sheets = ["Hidden"], Recalculate = SheetsRecalculation.Strict },
            Repeatable with { PrintAreas = ["First!A1:B5"], Pages = "1" },
        ];
        string One(SheetsConversionOptions options)
        {
            using var output = new MemoryStream();
            SheetsConversionResult result = SheetsConverter.Convert(new MemoryStream(workbook), output, options);
            return $"{result.PageCount} {result.Status} {Convert.ToBase64String(output.ToArray())}";
        }

        string[] alone = [.. asked.Select(One)];
        string[] together = new string[6 * asked.Length];
        Parallel.For(0, together.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, at => together[at] = One(asked[at % asked.Length]));

        alone.Distinct(StringComparer.Ordinal).Count().ShouldBe(asked.Length);
        together.Select((one, at) => one == alone[at % asked.Length]).ShouldAllBe(static same => same);
    }

    /// <summary>
    /// The tests here run under Turkish settings, whose calendar is the usual one. These count other years, or write a minus sign
    /// that is not the one on the keyboard.
    /// </summary>
    [Theory]
    [InlineData("th-TH")]
    [InlineData("ar-SA")]
    [InlineData("fa-IR")]
    [InlineData("sv-SE")]
    public void The_settings_of_the_computer_do_not_reach_the_document(string name)
    {
        using var folder = new Folder();
        string workbook = folder.Workbook();
        var page = new SheetsConversionOptions { Format = SheetsOutputFormat.Png, Dpi = 96, Pages = "1", ReferenceDate = new DateOnly(2026, 12, 29) };
        (byte[] Pdf, byte[] Png) Both()
        {
            using var output = new MemoryStream();
            SheetsConverter.Convert(workbook, output, Repeatable);
            return (output.ToArray(), File.ReadAllBytes(SheetsConverter.Convert(workbook, folder.Path, page).Files[0]));
        }

        (byte[] pdf, byte[] png) = Both();
        CultureInfo usual = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
            $"{DateTime.UtcNow:yyyy} {-1}".ShouldNotBe(FormattableString.Invariant($"{DateTime.UtcNow:yyyy} {-1}"));

            (byte[] Pdf, byte[] Png) here = Both();
            here.Pdf.AsSpan().SequenceEqual(pdf).ShouldBeTrue();
            here.Png.AsSpan().SequenceEqual(png).ShouldBeTrue();

            // The two places a document has for the time it was made, which Repeatable leaves out of it.
            using var output = new MemoryStream();
            DateTime from = DateTime.UtcNow;
            SheetsConverter.Convert(workbook, output, new() { Format = SheetsOutputFormat.PdfA2b });
            DateTime[] days = [from, DateTime.UtcNow];
            string text = Encoding.Latin1.GetString(output.ToArray());
            days.ShouldContain(day => text.Contains(FormattableString.Invariant($"/CreationDate(D:{day:yyyyMMdd}"), StringComparison.Ordinal));
            days.ShouldContain(day => text.Contains(FormattableString.Invariant($"<xmp:CreateDate>{day:yyyy-MM-dd}T"), StringComparison.Ordinal));
        }
        finally
        {
            CultureInfo.CurrentCulture = usual;
        }
    }

    [Theory]
    [InlineData("PARSE/encrypted-cfb/input.xlsx", "W1002", "password")]
    [InlineData("PARSE/legacy-xls-cfb/input.xlsx", "W1002", ".xls")]
    [InlineData("not a workbook", "W1001", "ZIP")]
    public void A_file_that_is_no_workbook_is_refused_with_its_reason(string fixture, string code, string word)
    {
        using var folder = new Folder();
        string path = Path.Combine(Programs.Root, "spec", "fixtures", fixture);
        if (!File.Exists(path))
        {
            path = folder.At("text.xlsx");
            File.WriteAllText(path, fixture);
        }

        SheetsInvalidInputException refused =
            Should.Throw<SheetsInvalidInputException>(() => SheetsConverter.Convert(path, folder.At("out.pdf")));

        refused.Code.ShouldBe(code);
        refused.Message.ShouldContain(word);
        refused.Report.Status.ShouldBe(SheetsConversionStatus.InvalidInput);
        folder.FileNames.ShouldNotContain("out.pdf");
    }

    [Fact]
    public void An_upload_that_is_empty_or_cut_short_is_refused_like_any_other_file()
    {
        // What a web server gets from a form without a file, and from a connection that broke.
        byte[] workbook = TestWorkbook.Bytes();
        foreach (byte[] received in new[] { [], workbook[..1], workbook[..(workbook.Length / 2)], workbook[..^1] })
        {
            using var output = new MemoryStream();

            SheetsInvalidInputException refused =
                Should.Throw<SheetsInvalidInputException>(() => SheetsConverter.Convert(new ForwardOnly(received), output));

            refused.Code.ShouldNotBeNull();
            refused.Report.Warnings.Select(static warning => warning.Code).ShouldContain(refused.Code);
            output.Length.ShouldBe(0);
        }
    }

    [Fact]
    public void An_empty_stream_and_an_empty_file_are_called_empty()
    {
        using var folder = new Folder();
        File.WriteAllBytes(folder.At("empty.xlsx"), []);

        SheetsInvalidInputException[] refused =
        [
            Should.Throw<SheetsInvalidInputException>(() => SheetsConverter.Convert(new MemoryStream(), new MemoryStream())),
            Should.Throw<SheetsInvalidInputException>(() => SheetsConverter.Convert(new ForwardOnly([]), new MemoryStream())),
            Should.Throw<SheetsInvalidInputException>(() => SheetsConverter.Convert(folder.At("empty.xlsx"), new MemoryStream())),
        ];

        refused.Select(static exception => exception.Message)
            .ShouldBe(["The stream is empty.", "The stream is empty.", "The file is empty."]);
        refused.ShouldAllBe(static exception => exception.Code == "W1001");
    }

    [Fact]
    public void What_the_workbook_has_not_got_is_named_by_the_option()
    {
        byte[] workbook = TestWorkbook.Bytes();
        SheetsInvalidInputException Refused(SheetsConversionOptions options) => Should.Throw<SheetsInvalidInputException>(
            () => SheetsConverter.Convert(new MemoryStream(workbook), new MemoryStream(), options));

        Refused(new() { Sheets = ["first"] }).Message
            .ShouldBe("'first' (from Sheets) names no sheet in this workbook. It has one called 'First', and sheet names are matched exactly and are case-sensitive.");
        Refused(new() { Pages = "9" }).Message.ShouldBe("Pages '9' selects page 9, and this workbook paginates to 6 pages.");
        Refused(new() { PrintAreas = ["Nope!A1"] }).Message
            .ShouldBe("'Nope' (from PrintAreas 'Nope!A1') names no sheet in this workbook. Sheet names are matched exactly and are case-sensitive.");
        Refused(new() { PrintAreas = ["Nope!A1"] }).Code.ShouldBeNull();
        Should.Throw<SheetsInvalidInputException>(() => SheetsConverter.Convert(
                new MemoryStream(TestWorkbook.Bytes(activeTab: 7)), new MemoryStream(), new() { ActiveSheetOnly = true }))
            .Message.ShouldStartWith("ActiveSheetOnly prints the sheet");
        Should.Throw<SheetsInvalidInputException>(() => SheetsConverter.Convert(
                new MemoryStream(TestWorkbook.Bytes(rows: 0)), new MemoryStream()))
            .Message.ShouldStartWith("No sheet has printable content");
    }

    public static TheoryData<string, SheetsConversionOptions> NotAllowed => new()
    {
        { "Format", new() { Format = (SheetsOutputFormat)9 } },
        { "Pages 'x'", new() { Pages = "x" } },
        { "Pages ''", new() { Pages = "" } },
        { "Sheets is an empty list", new() { Sheets = [] } },
        { "Sheets has an empty entry", new() { Sheets = ["First", ""] } },
        { "Sheets and ActiveSheetOnly", new() { Sheets = ["First"], ActiveSheetOnly = true } },
        { "PrintAreas 'A1:B2'", new() { PrintAreas = ["A1:B2"] } },
        { "PrintAreas is null", new() { PrintAreas = null! } },
        { "SplitSheets writes several documents, and Pages", new() { SplitSheets = true, Pages = "1" } },
        { "Dpi: the range is 96 to 600", new() { Dpi = 95 } },
        { "Dpi: the range is 96 to 600", new() { Dpi = 601 } },
        { "PngFileNamePattern: a file name cannot be empty", new() { PngFileNamePattern = "" } },
        { "PngFileNamePattern '{pag}.png'", new() { PngFileNamePattern = "{pag}.png" } },
        { "PngFileNamePattern '../{page}.png': it is a file name and not a path", new() { Format = SheetsOutputFormat.Png, PngFileNamePattern = "../{page}.png" } },
        { "PngFileNamePattern '..\\{page}.png': it is a file name and not a path", new() { Format = SheetsOutputFormat.Png, PngFileNamePattern = "..\\{page}.png" } },
        { "PngFileNamePattern 'C:{page}.png': it is a file name and not a path", new() { PngFileNamePattern = "C:{page}.png" } },
        { "PngFileNamePattern 'a\n{page}.png': it is a file name and not a path", new() { PngFileNamePattern = "a\n{page}.png" } },
        {
            "PngFileNamePattern '{page}.png' names the same files for every sheet, and SplitSheets writes those of each. Write {stem} into it.",
            new() { Format = SheetsOutputFormat.Png, SplitSheets = true, PngFileNamePattern = "{page}.png" }
        },
        { "Culture 'de-ch'", new() { Culture = "de-ch" } },
        { "DefaultPaper", new() { DefaultPaper = (SheetsPaperSize)9 } },
        { "RegionalProfile 'nowhere': the built-in profiles are de-CH, ", new() { RegionalProfile = "nowhere" } },

        // A name that reaches this from a form is never the path of a file.
        { $"RegionalProfile '{ProfileFile}': the built-in profiles are ", new() { RegionalProfile = ProfileFile } },
        { "RegionalProfilePath: 'nowhere.json' could not be read", new() { RegionalProfilePath = "nowhere.json" } },
        { "RegionalProfilePath: 'de-CH' could not be read", new() { RegionalProfilePath = "de-CH" } },
        { "RegionalProfile and RegionalProfilePath", new() { RegionalProfile = "fr-CH", RegionalProfilePath = ProfileFile } },

        // It would take the settings of the computer, which this project has and the command line has not.
        { "RegionalProfile 'windows-default:da-DK': the built-in profiles are ", new() { RegionalProfile = "windows-default:da-DK" } },
        { "Recalculate: there is no such value", new() { Recalculate = (SheetsRecalculation)9 } },
        { "FontDirectories has an empty entry", new() { FontDirectories = [""] } },
        { "FontDirectories 'nowhere': there is no such folder", new() { FontDirectories = ["nowhere"] } },
        { "Timeout: it has to be more than zero and at most 4294967 seconds", new() { Timeout = TimeSpan.Zero } },
        { "Timeout", new() { Timeout = Timeout.InfiniteTimeSpan } },
        { "Timeout", new() { Timeout = TimeSpan.FromSeconds(4294967.5) } },
        { "Timeout", new() { Timeout = TimeSpan.MaxValue } },
        { "MaxMemoryMegabytes", new() { MaxMemoryMegabytes = 0 } },
    };

    [Theory]
    [MemberData(nameof(NotAllowed), DisableDiscoveryEnumeration = true)]
    public void A_value_that_is_not_allowed_is_refused_before_the_workbook_is_read(string message, SheetsConversionOptions options)
    {
        using var input = new ForwardOnly([]);

        ArgumentException refused =
            Should.Throw<ArgumentException>(() => SheetsConverter.Convert(input, new MemoryStream(), options));

        refused.ParamName.ShouldBe("options");
        refused.Message.ShouldStartWith(message);
        input.WasRead.ShouldBeFalse();
    }

    [Fact]
    public void Several_files_need_a_folder_and_a_workbook_with_a_name()
    {
        using var folder = new Folder();
        string workbook = folder.Workbook();
        var png = new SheetsConversionOptions { Format = SheetsOutputFormat.Png };
        var split = new SheetsConversionOptions { SplitSheets = true };
        using var input = new MemoryStream(File.ReadAllBytes(workbook));

        Should.Throw<ArgumentException>(() => SheetsConverter.Convert(workbook, new MemoryStream(), png)).ParamName.ShouldBe("options");
        Should.Throw<ArgumentException>(() => SheetsConverter.Convert(workbook, new MemoryStream(), split)).ParamName.ShouldBe("options");
        Should.Throw<ArgumentException>(() => SheetsConverter.Convert(input, folder.Path, split)).ParamName.ShouldBe("options");
        Should.Throw<ArgumentException>(() => SheetsConverter.Convert(input, folder.Path, png)).Message.ShouldContain("{stem}");
        Should.Throw<DirectoryNotFoundException>(() => SheetsConverter.Convert(workbook, folder.At("missing"), png));
        SheetsConverter.Convert(input, folder.Path, png with { PngFileNamePattern = "p{page}.png", Pages = "2" }).Files.ShouldBe([folder.At("p2.png")]);
    }

    [Fact]
    public void Paths_that_lead_nowhere_are_the_exceptions_of_the_file_system()
    {
        using var folder = new Folder();
        string workbook = folder.Workbook();

        Should.Throw<FileNotFoundException>(() => SheetsConverter.Convert(folder.At("missing.xlsx"), folder.At("out.pdf")));
        Should.Throw<FileNotFoundException>(() => SheetsConverter.Convert(folder.Path, folder.At("out.pdf"))).Message.ShouldContain("is a folder");
        Should.Throw<DirectoryNotFoundException>(() => SheetsConverter.Convert(workbook, folder.At("missing/out.pdf")));
        Should.Throw<ArgumentException>(() => SheetsConverter.Convert(workbook, folder.Path)).ParamName.ShouldBe("outputPath");
        Should.Throw<ArgumentException>(() => SheetsConverter.Convert(" ", folder.At("out.pdf"))).ParamName.ShouldBe("inputPath");
        Should.Throw<ArgumentNullException>(() => SheetsConverter.Convert((Stream)null!, folder.At("out.pdf"))).ParamName.ShouldBe("input");
        folder.FileNames.ShouldBe(["book.xlsx"]);
    }

    [Fact]
    public void A_workbook_another_program_holds_is_an_exception_of_the_file_system()
    {
        using var folder = new Folder();
        using FileStream held = new(folder.Workbook(), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Should.Throw<IOException>(() => SheetsConverter.Convert(folder.At("book.xlsx"), folder.At("out.pdf")));

        folder.FileNames.ShouldBe(["book.xlsx"]);
    }

    [Fact]
    public void The_workbook_is_never_the_output()
    {
        using var folder = new Folder();
        string workbook = folder.Workbook();
        byte[] before = File.ReadAllBytes(workbook);

        Should.Throw<ArgumentException>(() => SheetsConverter.Convert(workbook, workbook)).ParamName.ShouldBe("outputPath");
        using (FileStream input = File.OpenRead(workbook))
        {
            Should.Throw<ArgumentException>(() => SheetsConverter.Convert(input, workbook)).ParamName.ShouldBe("outputPath");
        }

        string page = folder.Workbook("page1.png");
        var pages = new SheetsConversionOptions { Format = SheetsOutputFormat.Png, Dpi = 96, PngFileNamePattern = "page{page}.png" };
        Should.Throw<IOException>(() => SheetsConverter.Convert(page, folder.Path, pages)).Message.ShouldContain("the input workbook itself");
        using (FileStream input = File.OpenRead(page))
        {
            Should.Throw<IOException>(() => SheetsConverter.Convert(input, folder.Path, pages)).Message.ShouldContain("the input workbook itself");
        }

        File.ReadAllBytes(workbook).ShouldBe(before);
        File.ReadAllBytes(page).ShouldBe(before);
        folder.FileNames.ShouldBe(["book.xlsx", "page1.png"]);
    }

    [Fact]
    public void A_stream_that_fails_says_so_itself()
    {
        // The second is what a web server says to a stream that is written to synchronously.
        foreach (Exception failure in new Exception[] { new IOException("closed"), new InvalidOperationException("synchronous") })
        {
            Should.Throw<Exception>(() => SheetsConverter.Convert(new MemoryStream(TestWorkbook.Bytes()), new Refusing(failure)))
                .ShouldBeSameAs(failure);
            Should.Throw<Exception>(() => SheetsConverter.Convert(new Refusing(failure), new MemoryStream()))
                .ShouldBeSameAs(failure);
        }
    }

    [Fact]
    public void A_stream_that_is_closed_or_goes_the_other_way_is_named()
    {
        byte[] workbook = TestWorkbook.Bytes();
        var closed = new MemoryStream(workbook);
        closed.Dispose();

        Should.Throw<ArgumentException>(() => SheetsConverter.Convert(closed, new MemoryStream())).ParamName.ShouldBe("input");
        Should.Throw<ArgumentException>(() => SheetsConverter.Convert(new MemoryStream(workbook), closed)).ParamName.ShouldBe("output");
        Should.Throw<ArgumentException>(
                () => SheetsConverter.Convert(new MemoryStream(workbook), new MemoryStream(new byte[9], writable: false)))
            .ParamName.ShouldBe("output");
    }

    /// <summary>
    /// The one time that a workbook which can be read gives no document: every formula was to be calculated, and this one has
    /// two that are not (FS-11 §3.3). It is no fault of the library and no fault of the file.
    /// </summary>
    [Fact]
    public void A_workbook_that_cannot_be_calculated_is_converted_unless_Strict_is_asked_for()
    {
        using var folder = new Folder();
        string workbook = Path.Combine(Programs.Root, "spec", "fixtures", "PARSE", "formula-cached", "input.xlsx");

        SheetsConverter.Convert(workbook, folder.At("auto.pdf")).Report.Warnings.ShouldContain(static warning => warning.Code == "W6103");
        SheetsConverter.Convert(workbook, folder.At("off.pdf"), new() { Recalculate = SheetsRecalculation.Off }).Report.Warnings
            .ShouldNotContain(static warning => warning.Code.StartsWith("W61"));
        SheetsConversionException refused = Should.Throw<SheetsConversionException>(() => SheetsConverter.Convert(
            workbook, folder.At("strict.pdf"), new() { Recalculate = SheetsRecalculation.Strict }));

        refused.ShouldBeOfType<SheetsConversionException>();
        refused.Message.ShouldBe(
            "Not every formula of this workbook can be calculated as Excel does it, so no document was written.");
        refused.Report.Status.ShouldBe(SheetsConversionStatus.UnsupportedContent);
        refused.Report.Warnings.ShouldContain(static warning =>
            warning.Code == "W6103" && warning.Severity == SheetsWarningSeverity.Warning && warning.Location!.Reference != null);
        folder.FileNames.ShouldBe(["auto.pdf", "off.pdf"]);
    }

    [Fact]
    public void A_file_in_the_way_stays_when_the_conversion_fails()
    {
        using var folder = new Folder();
        File.WriteAllText(folder.At("out.pdf"), "older");

        Should.Throw<SheetsInvalidInputException>(
            () => SheetsConverter.Convert(folder.Workbook(), folder.At("out.pdf"), new() { Sheets = ["Nope"] }));

        File.ReadAllText(folder.At("out.pdf")).ShouldBe("older");
        folder.FileNames.ShouldBe(["book.xlsx", "out.pdf"]);
    }

    [Fact]
    public void A_long_conversion_ends_at_its_limit_and_leaves_the_program_running()
    {
        using var folder = new Folder();
        var clock = Stopwatch.StartNew();

        SheetsResourceLimitException ended = Should.Throw<SheetsResourceLimitException>(() => SheetsConverter.Convert(
            new MemoryStream(TestWorkbook.Bytes("Long", rows: 60_000)),
            folder.At("out.pdf"),
            new() { Timeout = TimeSpan.FromMilliseconds(10) }));

        ended.Code.ShouldBe("W8109");
        ended.Message.ShouldContain("1-second");
        ended.Report.Status.ShouldBe(SheetsConversionStatus.ResourceLimit);
        clock.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(20));
        folder.FileNames.ShouldBeEmpty();
    }

    [Fact]
    public void The_memory_limit_is_an_exception_and_leaves_the_program_running()
    {
        using var folder = new Folder();

        // The process of these tests has more than that before it begins.
        SheetsResourceLimitException ended = Should.Throw<SheetsResourceLimitException>(
            () => SheetsConverter.Convert(folder.Workbook(), folder.At("out.pdf"), new() { MaxMemoryMegabytes = 1 }));

        ended.Code.ShouldBe("W8110");
        ended.Report.Status.ShouldBe(SheetsConversionStatus.ResourceLimit);
        folder.FileNames.ShouldBe(["book.xlsx"]);
    }

    [Fact]
    public void A_cancelled_conversion_writes_nothing()
    {
        using var folder = new Folder();
        using var output = new MemoryStream();
        byte[] workbook = TestWorkbook.Bytes("Long", rows: 60_000);
        CancellationToken used = default;

        OperationCanceledException cancelled = CancelledAfter(300, token =>
        {
            used = token;
            SheetsConverter.Convert(new MemoryStream(workbook), output, null, token);
        });

        cancelled.CancellationToken.ShouldBe(used);
        output.Length.ShouldBe(0);
        Should.Throw<OperationCanceledException>(
            () => SheetsConverter.Convert(folder.At("never opened.xlsx"), output, null, new CancellationToken(canceled: true)));
    }

    [Fact]
    public void A_token_that_was_cancelled_before_ends_each_call_before_the_workbook_is_read()
    {
        using var folder = new Folder();
        using var output = new MemoryStream();
        using var input = new ForwardOnly(TestWorkbook.Bytes());
        string workbook = folder.Workbook();
        var token = new CancellationToken(canceled: true);
        Action[] calls =
        [
            () => SheetsConverter.Convert(workbook, folder.At("out.pdf"), null, token),
            () => SheetsConverter.Convert(workbook, output, null, token),
            () => SheetsConverter.Convert(input, folder.At("out.pdf"), null, token),
            () => SheetsConverter.Convert(input, output, null, token),
        ];

        foreach (Action call in calls)
        {
            Should.Throw<OperationCanceledException>(call).CancellationToken.ShouldBe(token);
        }

        input.WasRead.ShouldBeFalse();
        output.Length.ShouldBe(0);
        folder.FileNames.ShouldBe(["book.xlsx"]);
    }

    [Fact]
    public void A_large_file_is_left_when_the_token_says_so_and_not_when_it_has_been_read()
    {
        // As large as a workbook may be, and nothing but zeros.
        using var folder = new Folder();
        using (FileStream large = File.Create(folder.At("large.xlsx")))
        {
            large.SetLength(500L * 1024 * 1024);
        }

        // Once before, so that the first call's start-up is over and the token comes while the file is read.
        SheetsConverter.Convert(folder.Workbook(), folder.At("out.pdf"));

        // A conversion that was cancelled has the engine's exception inside. This one never began.
        CancelledAfter(50, token => SheetsConverter.Convert(folder.At("large.xlsx"), folder.At("out.pdf"), null, token))
            .InnerException.ShouldBeNull();
    }

    private static SheetsCompatibilityReport ReportOf(string workbook)
    {
        try
        {
            return SheetsConverter.Convert(workbook, new MemoryStream()).Report;
        }
        catch (SheetsConversionException refused)
        {
            return refused.Report;
        }
    }

    private static string[] InWords(SheetsCompatibilityReport report) =>
    [
        $"{report.EngineVersion} {(int)report.Status} {report.PageCount}",
        .. report.Sheets.Select(static sheet => $"{sheet.Name} {sheet.Index} {sheet.Printed} {sheet.Hidden} {sheet.PageCount} {sheet.FileName}"),
        .. report.Features.Select(static feature =>
            $"{feature.Id} {feature.Status} {feature.Count} {feature.LocationsTruncated} {string.Concat(feature.Locations.Select(Place))} {feature.Detail}"),
        .. report.FontSubstitutions.Select(static font => $"{font.Requested} {font.Used}"),
        .. report.MissingFonts,
        .. report.Warnings.Select(static warning => $"{warning.Code} {warning.Severity} {Place(warning.Location)} {warning.Message}"),
    ];

    private static string[] InWords(JsonElement report) =>
    [
        $"{report.GetProperty("engine").GetProperty("version")} {report.GetProperty("result").GetProperty("exitCode")} "
            + $"{report.GetProperty("pages").GetProperty("count")}",
        .. report.GetProperty("sheets").EnumerateArray().Select(static sheet =>
            $"{Text(sheet, "name")} {Text(sheet, "index")} {Text(sheet, "printed")} {Text(sheet, "hidden")} {Text(sheet, "pages")} {Text(sheet, "output")}"),
        .. report.GetProperty("features").EnumerateArray().Select(static feature =>
            $"{Text(feature, "id")} {Named(Text(feature, "status"))} {Text(feature, "count")} {Text(feature, "locationsTruncated")} "
            + $"{string.Concat(feature.GetProperty("locations").EnumerateArray().Select(Place))} {Text(feature, "detail")}"),
        .. report.GetProperty("fonts").GetProperty("substitutions").EnumerateArray().Select(static font => $"{Text(font, "requested")} {Text(font, "used")}"),
        .. report.GetProperty("fonts").GetProperty("missing").EnumerateArray().Select(static font => font.GetString()!),
        .. report.GetProperty("warnings").EnumerateArray().Select(static warning =>
            $"{Text(warning, "code")} {Named(Text(warning, "severity"))} "
            + $"{(warning.TryGetProperty("location", out JsonElement place) ? Place(place) : "[||]")} {Text(warning, "message")}"),
    ];

    private static string Place(SheetsReportLocation? place) => $"[{place?.Sheet}|{place?.Reference}|{place?.ObjectId}]";

    private static string Place(JsonElement place) => $"[{Text(place, "sheet")}|{Text(place, "ref")}|{Text(place, "objectId")}]";

    // True and False as .NET writes them, and nothing for what is null or not there.
    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) ? value.ToString() : string.Empty;

    // A word of the JSON as the value of the enumeration is called.
    private static string Named(string word) => word == "warn" ? "Warning" : char.ToUpperInvariant(word[0]) + word[1..];

    // From a thread of its own. CancelAfter waits for one of the pool, and the tests that run beside these hold them while
    // they wait for the command line: the token then came after the work it was to end.
    private static OperationCanceledException CancelledAfter(int milliseconds, Action<CancellationToken> convert)
    {
        using var cancellation = new CancellationTokenSource();
        var canceller = new Thread(() =>
        {
            Thread.Sleep(milliseconds);
            cancellation.Cancel();
        });
        canceller.Start();
        try
        {
            return Should.Throw<OperationCanceledException>(() => convert(cancellation.Token));
        }
        finally
        {
            canceller.Join();
        }
    }

    /// <summary>A stream as a network gives it: no length, no position, a few bytes at a time.</summary>
    private sealed class ForwardOnly(byte[] bytes) : MemoryStream(bytes)
    {
        internal bool WasRead { get; private set; }

        internal bool IsDisposed { get; private set; }

        internal Action? OnRead { get; init; }

        public override bool CanSeek => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            WasRead = true;
            OnRead?.Invoke();
            return base.Read(buffer, offset, Math.Min(count, 1000));
        }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class Refusing(Exception failure) : MemoryStream
    {
        public override int Read(byte[] buffer, int offset, int count) => throw failure;

        public override void Write(byte[] buffer, int offset, int count) => throw failure;

        public override void Write(ReadOnlySpan<byte> buffer) => throw failure;
    }
}
