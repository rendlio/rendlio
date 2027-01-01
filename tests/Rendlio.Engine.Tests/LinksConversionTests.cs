using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-03 §15 over <c>spec/fixtures/LAY/links</c>, converted whole: the links in the finished PDF, and what
/// becomes of them when a run writes some of the sheets or pages, one document per sheet, or pictures.
/// </summary>
public sealed class LinksConversionTests
{
    private const string Fixture = "LAY/links";

    private static string InputPath => Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx");

    [Theory]
    [InlineData(OutputFormat.Pdf)]
    [InlineData(OutputFormat.PdfA)]
    public void The_PDF_has_every_link_of_the_document_and_no_address_but_web_and_mail(OutputFormat format)
    {
        using ConversionRunResult run = ConversionRun.Run(ConversionRun.Options(format: format), emitIr: true, InputPath);
        IrLink[] links = [.. EmittedIr(run).Pages.SelectMany(static page => page.Links ?? [])];
        string pdf = Encoding.Latin1.GetString(run.Pdf);

        links.Count(static link => link.Uri is not null).ShouldBeGreaterThan(20);
        links.Count(static link => link.Target is not null).ShouldBeGreaterThan(8);
        Regex.Count(pdf, @"/Subtype\s*/Link").ShouldBe(links.Length);
        Regex.Count(pdf, @"/Dest\s*\[").ShouldBe(links.Count(static link => link.Target is not null));

        string[] addresses = [.. Regex.Matches(pdf, @"/S\s*/URI\s*/URI\s*\(([^\r\n]*)\)>>").Select(static match => match.Groups[1].Value)];
        addresses.Length.ShouldBe(links.Count(static link => link.Uri is not null));
        addresses.ShouldAllBe(static address => IrLinkUri.IsValid(address));
        pdf.ShouldNotContain("javascript", Case.Insensitive);
        pdf.ShouldNotContain("prices.xlsx");
    }

    [Theory]
    [InlineData(OutputFormat.Pdf)]
    [InlineData(OutputFormat.PdfA)]
    public void A_second_run_on_a_German_computer_writes_the_same_bytes(OutputFormat format)
    {
        using ConversionRunResult first = ConversionRun.Run(ConversionRun.Options(format: format), emitIr: true, InputPath);

        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            0.5.ToString(CultureInfo.CurrentCulture).ShouldBe("0,5", "the culture has to be one that writes numbers differently");

            using ConversionRunResult second = ConversionRun.Run(ConversionRun.Options(format: format), emitIr: true, InputPath);

            second.Pdf.ShouldBe(first.Pdf);
            File.ReadAllBytes(second.Output.PathTo(ConversionRun.IrName))
                .ShouldBe(File.ReadAllBytes(first.Output.PathTo(ConversionRun.IrName)));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void A_diagnose_names_the_cells_whose_link_a_conversion_leaves_out()
    {
        using ConversionRunResult converted = ConversionRun.Run(ConversionRun.Options(), path: InputPath);
        CompatibilityReport diagnosed = ConversionEngine.Convert(
            ConversionRun.Request(InputPath, ConversionRun.Options()) with { Mode = ReportMode.Diagnose },
            WorkbookInspection.ForFile(InputPath, RecalcEngineSources.None),
            static _ => { }).Report;

        string[] refused = Cells(diagnosed, Features.F_SEC_HyperlinkScheme, FeatureStatus.Skipped);
        refused.ShouldContain("Addresses!A21", "the javascript: address");
        refused.ShouldBe(Cells(converted.Report, Features.F_SEC_HyperlinkScheme, FeatureStatus.Skipped));

        Cells(diagnosed, Features.F_PARSE_Hyperlinks, FeatureStatus.Approximated)
            .ShouldBe(Cells(converted.Report, Features.F_PARSE_Hyperlinks, FeatureStatus.Approximated));

        // Places!A9 leads to the hidden sheet, which is not printed.
        string[] nowhere = Cells(diagnosed, Features.F_PARSE_Hyperlinks, FeatureStatus.Skipped);
        nowhere.ShouldContain("Places!A9");
        nowhere.ShouldBe(Cells(converted.Report, Features.F_PARSE_Hyperlinks, FeatureStatus.Skipped));
    }

    [Fact]
    public void A_jump_to_a_sheet_that_is_not_selected_is_left_out_and_reported()
    {
        using ConversionRunResult run = ConversionRun.Run(ConversionRun.Options(sheets: ["Places", "Long"]), emitIr: true, InputPath);
        DocumentIr document = EmittedIr(run);

        // Places is one page here and Long two, so page 1 and 2 are Long's, whatever they are in the whole workbook.
        document.Pages.Count.ShouldBe(3);
        document.Pages[0].Links.ShouldNotBeNull().Select(static link => link.Target!.Page).ShouldBe([1, 2, 2, 2, 1, 0]);
        Regex.Count(Encoding.Latin1.GetString(run.Pdf), @"/Dest\s*\[").ShouldBe(6);

        // A7 and A8 lead to Anna's list, and A9 to A12 nowhere in the whole workbook either.
        Cells(run.Report, Features.F_PARSE_Hyperlinks, FeatureStatus.Skipped)
            .ShouldBe(["Places!A7", "Places!A8", "Places!A9", "Places!A10", "Places!A11", "Places!A12"], ignoreOrder: true);
    }

    [Fact]
    public void A_jump_whose_page_is_not_selected_is_taken_away_and_reported()
    {
        using ConversionRunResult whole = ConversionRun.Run(ConversionRun.Options(), emitIr: true, InputPath);
        DocumentIr all = EmittedIr(whole);
        (int from, IrLink[] jumps) = Places(all);
        int to = jumps.Max(static link => link.Target!.Page == 0 ? 0 : link.Target.Page);

        using ConversionRunResult some = ConversionRun.Run(
            ConversionRun.Options(pages: FormattableString.Invariant($"{from + 1},{to + 1}")),
            emitIr: true,
            InputPath);
        DocumentIr two = EmittedIr(some);

        IrLink[] kept = [.. jumps.Where(link => link.Target!.Page == from || link.Target.Page == to)];
        two.Pages.Count.ShouldBe(2);
        two.Pages[0].Links.ShouldNotBeNull().Select(static link => link.Target!.Page)
            .ShouldBe(kept.Select(link => link.Target!.Page == from ? 0 : 1));
        Skipped(some).ShouldBe(Skipped(whole) + jumps.Length - kept.Length);
    }

    [Fact]
    public void One_document_per_sheet_has_no_jump_into_another()
    {
        using ConversionRunResult whole = ConversionRun.Run(ConversionRun.Options(), emitIr: true, InputPath);
        (int places, IrLink[] jumps) = Places(EmittedIr(whole));

        using var output = new OutputDirectory();
        ConversionOutcome outcome = ConversionEngine.Convert(
            ConversionRun.Request(InputPath, ConversionRun.Options() with { SplitSheets = true }),
            WorkbookConversion.ForFile(InputPath, ConversionDestination.ToDirectory(output.FullPath)),
            static _ => { });

        string document = output.FileNames().Single(static name => name.Contains("Places", StringComparison.Ordinal));
        string pdf = Encoding.Latin1.GetString(File.ReadAllBytes(output.PathTo(document)));
        Regex.Count(pdf, @"/Dest\s*\[").ShouldBe(jumps.Count(link => link.Target!.Page == places));

        // Those of Places, and the two of Formulas that lead to the sheet Long.
        Skipped(outcome.Report).ShouldBe(
            Skipped(whole.Report) + jumps.Count(link => link.Target!.Page != places) + 2);
    }

    [Fact]
    public void A_picture_has_no_links_and_the_report_says_nothing_about_them()
    {
        using var output = new OutputDirectory();
        ConversionOutcome outcome = ConversionEngine.Convert(
            ConversionRun.Request(InputPath, ConversionRun.Options(format: OutputFormat.Png)),
            WorkbookConversion.ForFile(InputPath, ConversionDestination.ToDirectory(output.FullPath)),
            static _ => { });

        output.FileNames().ShouldNotBeEmpty();
        outcome.Report.Features.ShouldNotContain(static entry =>
            entry.Id == Features.F_PARSE_Hyperlinks || entry.Id == Features.F_SEC_HyperlinkScheme);
    }

    /// <summary>The page of the sheet <c>Places</c>, which has jumps and nothing else.</summary>
    private static (int Page, IrLink[] Jumps) Places(DocumentIr document)
    {
        int page = document.Pages.ToList().FindIndex(static page =>
            page.Links is { } links && links.All(static link => link.Target is not null));
        return (page, [.. document.Pages[page].Links!]);
    }

    private static int Skipped(ConversionRunResult run) => Skipped(run.Report);

    private static int Skipped(CompatibilityReport report) => report.Features.Single(static entry =>
        entry.Id == Features.F_PARSE_Hyperlinks && entry.Status == FeatureStatus.Skipped).Count;

    /// <summary>The cells an entry of the report names, as <c>Sheet!A1</c>.</summary>
    private static string[] Cells(CompatibilityReport report, string id, FeatureStatus status)
    {
        FeatureEntry entry = report.Features.Single(entry => entry.Id == id && entry.Status == status);
        entry.LocationsTruncated.ShouldBeFalse();
        return [.. entry.Locations.Select(static location => location.Sheet + "!" + location.Ref)];
    }

    private static DocumentIr EmittedIr(ConversionRunResult run) =>
        IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));
}
