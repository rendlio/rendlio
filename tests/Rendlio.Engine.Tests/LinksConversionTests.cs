using System.Text;
using System.Text.RegularExpressions;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-03 §15 over <c>spec/fixtures/LAY/links</c>, converted whole: the links in the finished PDF, and what
/// becomes of them when a run writes some of the pages, one document per sheet, or pictures.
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

    private static DocumentIr EmittedIr(ConversionRunResult run) =>
        IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));
}
