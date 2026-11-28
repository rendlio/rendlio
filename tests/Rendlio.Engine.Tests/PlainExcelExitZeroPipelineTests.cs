using Rendlio.Licensing;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Engine.Tests;

/// <summary>
/// <c>spec/fixtures/PARSE/plain-excel-exit-0</c> through the whole pipeline, rather than through the
/// parse stage its own suite reads it at: an ordinary Excel package converts with **no
/// <c>approximated</c> and no <c>unsupported</c> occurrence at all**, and exits 0.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the claim moved here.</b> <c>PlainExcelExitZeroFixtureTests</c> reads this workbook in
/// <c>Rendlio.Ooxml.Tests</c>, which is upstream of font resolution — so it could say the parse
/// stage was silent and could not say what a conversion does. That gap was load-bearing until
/// RE-1169: the normal font is Calibri, FS-06 §3 answers it with Carlito, and the two occurrences
/// that substitution recorded were `approximated`, so a full convert was exit 1 on them. FS-06 §3.1 grades a `metric-substitute` row `rendered`, and this suite is where
/// that becomes a statement about the whole pipeline instead of about one resolver.
/// </para>
/// </remarks>
public sealed class PlainExcelExitZeroPipelineTests
{
    /// <summary>The fixture, converted end to end rather than read at the parse stage.</summary>
    private const string Fixture = "PARSE/plain-excel-exit-0";

    /// <summary>The committed input.</summary>
    private static string InputPath => Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx");

    [Fact]
    public void An_ordinary_package_converts_with_no_approximated_and_no_unsupported_occurrence()
    {
        using ConversionRunResult run = ConversionRun.Run(path: InputPath);

        // The claim scope (d) widens. Asserted as "every entry is `skipped`" rather than as two
        // absences, because `skipped` is FS-09 §3's "outside conversion semantics, not a fidelity
        // gap" and is the only grade this file should be able to earn — an entry arriving at any
        // other status is the regression, whether or not it is one of the two this change retired.
        run.Report.Features.Select(static entry => $"{entry.Id}/{entry.Status}/{entry.Count}").ShouldBe(
            [
                "F-PARSE-data-validation/Skipped/2",
                "F-PARSE-defined-names/Skipped/1",
                "F-PARSE-mc-compat/Skipped/1",
                "F-PARSE-pivot-refresh/Skipped/2",
            ],
            "an ordinary Excel save should reach the end of the pipeline with nothing but FS-09 §3 "
            + "`skipped` housekeeping. Before RE-1169 this list also carried F-TXT-metric-subst and "
            + "F-TXT-resolution at `approximated`, for the Calibri the workbook names.");

        // The substitution did happen and is still reported — the re-grade moved the grade, not the
        // report. Without this, the assertion above would also pass for a build that had quietly
        // stopped substituting, or stopped saying so.
        run.Report.Fonts.Substitutions
            .Select(static row => $"{row.Requested}->{row.Used}/{row.Reason}")
            .ShouldBe(
                ["Calibri->Carlito/MetricSubstitute"],
                "FS-06 §1's reporting contract is untouched by §3.1: the pair is in both modes and "
                + "under no filter, and it is where a reader learns the outlines are not Calibri's.");
    }

    [Fact]
    public void The_only_thing_left_holding_it_at_exit_1_is_the_unlicensed_run()
    {
        using ConversionRunResult run = ConversionRun.Run(path: InputPath);

        run.Outcome.Report.Result.ExitCode.ShouldBe(1);

        // Exactly one warning reaches FS-09 §4's floor, and it is FS-15 §12's. The `info` ones are
        // listed too, so this reads as a census of the array rather than as a search in it.
        run.Report.Warnings.Select(static warning => $"{warning.Code}/{warning.Severity}").ShouldBe(
            [LicenseWarnings.NoLicenceFound + "/Warn", TextWarningCode + "/Info"]);

        run.Report.Warnings
            .Where(static warning => warning.Severity >= WarningSeverity.Warn)
            .Select(static warning => warning.Code)
            .ShouldBe([LicenseWarnings.NoLicenceFound]);

        // The acceptance criterion, on FS-09 §4's own ladder with the booleans read off the report
        // this run produced.
        bool hasUnsupported = run.Report.Features.Any(static entry => entry.Status == FeatureStatus.Unsupported);
        bool hasApproximated = run.Report.Features.Any(static entry => entry.Status == FeatureStatus.Approximated);

        hasUnsupported.ShouldBeFalse();
        hasApproximated.ShouldBeFalse();

        ReportStatusLadder
            .Resolve(TerminalCondition.None, hasUnsupported, hasApproximated, hasBlockingWarnings: false)
            .ToExitCode()
            .ShouldBe(
                0,
                "a plain dated Calibri workbook, licensed, exits 0 end to end — RE-1148's acceptance "
                + "criterion, unmet until RE-1169 for the font substitution's two occurrences and "
                + "now unmet for W9001 alone.");

        // The control for the line above: the same ladder with the licence warning back is the 1
        // the run really returned, so the `false` above is the only thing doing the work.
        ReportStatusLadder
            .Resolve(TerminalCondition.None, hasUnsupported, hasApproximated, hasBlockingWarnings: true)
            .ToExitCode()
            .ShouldBe(1);
    }

    /// <summary>FS-06's metric-substitution warning, which the floor leaves out of the verdict.</summary>
    private const string TextWarningCode = TextWarnings.MetricCompatibleSubstitution;
}
