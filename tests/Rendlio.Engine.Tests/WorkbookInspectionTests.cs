using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// The FS-09 §5 diagnose pipeline as the orchestrator runs it: what is its own, beside the conversion it is.
/// That it says what a conversion says is <see cref="DiagnoseConvertRungTests"/>' to hold.
/// </summary>
/// <remarks>
/// Through <see cref="ConversionEngine.Convert"/> rather than by calling the pipeline directly,
/// because half of what makes a diagnose a diagnose belongs to the protocol around it — the report
/// emitted exactly once (FS-12 §10.4), the governor, the empty commit — and a test that skipped it
/// would assert the parse and call it the command.
/// </remarks>
public sealed class WorkbookInspectionTests
{
    /// <summary>A workbook of two sheets whose manual breaks make more than one page.</summary>
    private const string Fixture = "LAY/manual-breaks";

    /// <summary>A workbook with all sheet kinds and visibilities and no cells, so nothing of it prints; see its README.</summary>
    private const string NothingPrints = "PARSE/cli-diagnose";

    [Fact]
    public void A_diagnose_run_writes_no_document_and_reports_no_pages()
    {
        ConversionOutcome outcome = Inspect(FixtureInput(Fixture));

        outcome.Outputs.ShouldBeEmpty();
        outcome.Failure.ShouldBeNull();
        outcome.Report.Mode.ShouldBe(ReportMode.Diagnose);
        outcome.Report.PageCount.ShouldBe(0, "FS-09 §2 counts the pages that were written.");
        outcome.Report.Sheets.ShouldNotBeEmpty();
        outcome.Report.Sheets.ShouldAllBe(static sheet => sheet.Pages == null);
        outcome.Report.Sheets.ShouldContain(static sheet => sheet.Printed);
    }

    /// <summary>A library host may hand over the options of its conversion: a set of files is still one run without files.</summary>
    [Theory]
    [InlineData(OutputFormat.Png, false)]
    [InlineData(OutputFormat.PdfA, false)]
    [InlineData(OutputFormat.Pdf, true)]
    public void A_diagnose_runs_under_the_options_of_any_conversion(OutputFormat format, bool splitSheets)
    {
        ConversionOutcome outcome = Inspect(
            FixtureInput(Fixture),
            new ConvertOptions { ReferenceDate = ConversionRun.ReferenceDate, Format = format, SplitSheets = splitSheets });

        outcome.Failure.ShouldBeNull();
        outcome.Outputs.ShouldBeEmpty();
        outcome.ExitCode.ShouldBe(Inspect(FixtureInput(Fixture)).ExitCode);
    }

    [Fact]
    public void Rendered_entries_survive_because_the_envelope_says_diagnose()
    {
        IReadOnlyList<FeatureEntry> features = Inspect(FixtureInput(Fixture)).Report.Features;

        features.Single(static entry => entry.Id == Features.F_PARSE_Diagnose).Status.ShouldBe(FeatureStatus.Rendered);
        features.ShouldContain(static entry =>
            entry.Id == Features.F_PARSE_Worksheet && entry.Status == FeatureStatus.Rendered);
    }

    [Fact]
    public void A_workbook_that_prints_nothing_is_refused_as_its_conversion_is_and_its_sheets_are_listed()
    {
        ConversionOutcome outcome = Inspect(FixtureInput(NothingPrints));

        outcome.ExitCode.ShouldBe(ReportStatus.InvalidInput.ToExitCode());
        outcome.Failure.ShouldBeOfType<NoPrintableContentException>();

        IReadOnlyList<SheetEntry> sheets = outcome.Report.Sheets;
        sheets.Select(static sheet => sheet.Index).ShouldBe([0, 1, 2, 3, 4, 5]);
        sheets.Select(static sheet => sheet.Name).ShouldBe(["Alpha", "Beta", "Gamma", "Chart", "Dialog", "Macro4"]);
        sheets.Select(static sheet => sheet.Hidden).ShouldBe([false, true, true, false, false, false]);
        sheets.ShouldAllBe(static sheet => !sheet.Printed);
    }

    [Fact]
    public void The_timings_are_the_governors()
    {
        Timings timings = Inspect(FixtureInput(Fixture)).Report.Timings;

        timings.LayoutMs.ShouldBeGreaterThan(0);
        timings.RenderMs.ShouldBeGreaterThan(0);
        timings.TotalMs.ShouldBeGreaterThanOrEqualTo(timings.ParseMs + timings.LayoutMs + timings.RenderMs);
    }

    [Fact]
    public void An_input_that_is_not_a_container_is_invalid_input_rather_than_a_crash()
    {
        // The FS-12 guards are in force because the pipeline runs inside the §10 protocol: the
        // refusal becomes a terminal condition, the report is still emitted, and the run exits 3.
        string path = Path.Combine(
            Path.GetTempPath(),
            "rendlio-inspect-" + Guid.NewGuid().ToString("N") + ".xlsx");
        File.WriteAllText(path, "not a workbook");

        try
        {
            ConversionOutcome outcome = Inspect(path);

            outcome.Status.ShouldBe(ReportStatus.InvalidInput);
            outcome.ExitCode.ShouldBe(ReportStatus.InvalidInput.ToExitCode());
            outcome.Report.Mode.ShouldBe(ReportMode.Diagnose);
            outcome.Report.Warnings.ShouldNotBeEmpty("a refusal names its cause (FS-12 §10.4).");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_report_is_emitted_exactly_once_whatever_the_outcome()
    {
        foreach (string fixture in new[] { Fixture, NothingPrints })
        {
            int emitted = 0;
            ConversionEngine.Convert(
                Request(FixtureInput(fixture)),
                WorkbookInspection.ForFile(FixtureInput(fixture), RecalcEngineSources.None),
                _ => emitted++);

            emitted.ShouldBe(1, fixture);
        }
    }

    [Fact]
    public void A_host_that_resolved_no_reference_date_is_refused_rather_than_given_a_default()
    {
        string input = FixtureInput(Fixture);

        ConversionOutcome outcome = ConversionEngine.Convert(
            Request(input) with { Options = new ConvertOptions() },
            WorkbookInspection.ForFile(input, RecalcEngineSources.None),
            static _ => { });

        outcome.Failure.ShouldBeOfType<InvalidOperationException>()
            .Message.ShouldContain(nameof(ConvertOptions.ReferenceDate));
    }

    [Fact]
    public void A_culture_outside_the_snapshot_is_refused_before_the_container_is_opened()
    {
        // Refused before a byte is read: the path names no file, so a run that opened it first would fail on that.
        string nowhere = Path.Combine(Path.GetTempPath(), $"rendlio-{Guid.NewGuid():N}.xlsx");
        File.Exists(nowhere).ShouldBeFalse();

        ConversionOutcome outcome = ConversionEngine.Convert(
            Request(FixtureInput(Fixture)) with
            {
                Options = new ConvertOptions { ReferenceDate = ConversionRun.ReferenceDate, Culture = "xx-XX" },
            },
            WorkbookInspection.ForFile(nowhere, RecalcEngineSources.None),
            static _ => { });

        outcome.Failure.ShouldBeOfType<ArgumentException>()
            .Message.ShouldContain("'xx-XX' is not an engine culture");
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(static () => WorkbookInspection.For(null!));
        Should.Throw<ArgumentException>(static () => WorkbookInspection.ForFile(string.Empty));
    }

    private static string FixtureInput(string fixture) => Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");

    private static ConversionOutcome Inspect(string path, ConvertOptions? options = null)
    {
        ConversionRequest request = Request(path);
        return ConversionEngine.Convert(
            options is null ? request : request with { Options = options },
            WorkbookInspection.ForFile(path, RecalcEngineSources.None),
            static _ => { });
    }

    private static ConversionRequest Request(string path) => new()
    {
        Input = new InputInfo(new string('0', 64), new FileInfo(path).Length, Path.GetFileName(path)),
        Mode = ReportMode.Diagnose,
        Options = new ConvertOptions { ReferenceDate = ConversionRun.ReferenceDate },
    };
}
