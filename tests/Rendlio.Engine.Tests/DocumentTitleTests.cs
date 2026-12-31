using System.Text.Json.Nodes;
using Rendlio.Render.Pdf;
using Rendlio.Render.Pdf.Tests;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-07 §9's Title, for the names and <c>--title</c> texts that the metadata of a PDF cannot hold. Such a
/// run ended in an exception that called itself a bug, although the pages were ready.
/// </summary>
public sealed class DocumentTitleTests
{
    /// <summary>Half of a surrogate pair, the first and the second.</summary>
    private const string High = "\uD83D";
    private const string Low = "\uDE00";

    [Theory]
    [InlineData("Q3 figures", "Q3 figures")]
    [InlineData("A\tB\nC", "A\tB\nC")]
    [InlineData("Größe & <mehr>", "Größe & <mehr>")]
    [InlineData(High + Low + "�", High + Low + "�")]
    public void A_title_that_can_be_written_is_written_as_it_is(string title, string expected)
    {
        var report = new ReportBuilder(PdfWarnings.Messages);

        DocumentTitle.Of(title, "input.xlsx", report).ShouldBe(expected);

        Entries(report).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Q3\rreport", "Q3 report")]
    [InlineData("\u0000\u0001\u0008\u000B\u001F", "     ")]
    [InlineData("a￾b￿", "a b ")]
    public void A_character_that_cannot_be_written_becomes_a_space_and_is_reported(string title, string expected)
    {
        var report = new ReportBuilder(PdfWarnings.Messages);

        DocumentTitle.Of(title, "input.xlsx", report).ShouldBe(expected);

        FeatureEntry entry = Entries(report).ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_PDF_Metadata);
        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("Title");
    }

    /// <summary>In a loop of its own: a test runner does not carry half a pair from the attribute to the test.</summary>
    [Fact]
    public void Half_of_a_surrogate_pair_becomes_a_space_and_a_whole_one_stays()
    {
        foreach ((string title, string expected) in ((string, string)[])
            [(High, " "), ("a" + High + "b" + Low + High, "a b  "), (Low + High + Low, " " + High + Low)])
        {
            var report = new ReportBuilder(PdfWarnings.Messages);

            DocumentTitle.Of(title, "input.xlsx", report).ShouldBe(expected);

            Entries(report).ShouldHaveSingleItem().Id.ShouldBe(Features.F_PDF_Metadata);
        }
    }

    [Fact]
    public void The_name_of_the_file_is_the_title_of_a_run_that_states_none_and_a_piped_run_has_none()
    {
        var report = new ReportBuilder(PdfWarnings.Messages);

        DocumentTitle.Of(null, "Q3\u0001report.xlsx", report).ShouldBe("Q3 report");
        DocumentTitle.Of(null, null, report).ShouldBeNull();

        Entries(report).ShouldHaveSingleItem().Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(OutputFormat.Pdf)]
    [InlineData(OutputFormat.PdfA)]
    public void A_workbook_whose_name_holds_a_control_character_is_converted(OutputFormat format)
    {
        // Every byte but the slash and zero is a character of a file name outside Windows.
        using ConversionRunResult run = ConversionRun.Run(
            ConversionRun.Options(format: format), fileName: "Q3\u0001report.xlsx");

        run.Outcome.Failure.ShouldBeNull();
        PdfMetadata.DocInfoText(new PdfFile(run.Pdf).Info.Body, "/Title").ShouldBe("Q3 report");
        run.Report.Result.ExitCode.ShouldBe(1);
        run.Report.Features.ShouldContain(static one =>
            one.Id == Features.F_PDF_Metadata && one.Status == FeatureStatus.Approximated);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_title_option_with_half_a_pair_is_converted(bool emitIr)
    {
        using ConversionRunResult run = ConversionRun.Run(ConversionRun.Options(title: "a" + High + "b"), emitIr);

        run.Outcome.Failure.ShouldBeNull();
        PdfMetadata.DocInfoText(new PdfFile(run.Pdf).Info.Body, "/Title").ShouldBe("a b");
        run.Report.Result.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void Every_document_of_a_split_run_has_the_title_and_the_report_says_it_once()
    {
        using var output = new OutputDirectory();
        ConversionOutcome outcome = ConversionEngine.Convert(
            ConversionRun.Request(ConversionRun.InputPath, ConversionRun.Options(title: "Q3\rreport") with { SplitSheets = true }),
            WorkbookConversion.ForFile(ConversionRun.InputPath, ConversionDestination.ToDirectory(output.FullPath)),
            static _ => { });

        outcome.Failure.ShouldBeNull();
        output.FileNames().ShouldNotBeEmpty();
        foreach (string document in output.FileNames())
        {
            var file = new PdfFile(File.ReadAllBytes(output.PathTo(document)));
            PdfMetadata.DocInfoText(file.Info.Body, "/Title").ShouldBe("Q3 report");
        }

        outcome.Report.Features.Where(static one => one.Id == Features.F_PDF_Metadata && one.Status == FeatureStatus.Approximated)
            .ShouldHaveSingleItem()
            .Count.ShouldBe(1);
    }

    private static IReadOnlyList<FeatureEntry> Entries(ReportBuilder report) =>
        report.Build(new ReportEnvelope(
            new EngineInfo("0.0.0", "1970-01-01"),
            new InputInfo(new string('0', 64), 0, "input.xlsx"),
            new JsonObject(),
            ReportMode.Convert,
            PageCount: 1,
            FormulaReport.None,
            Timings.Zero)).Features;
}
