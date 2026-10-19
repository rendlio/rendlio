using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §3's table as one conversion meets it: all seven spellings through one resolver, the
/// cadence FS-06 §1's reporting contract asks of them, and the faces they end at.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="MetricSubstitutionTableTests"/> drives every row against the FS's own cells with a
/// fresh conversion per spelling, which is what makes a per-row mismatch readable. This suite is
/// the other half, and a workbook does not get a resolver per cell: the questions that exist only
/// once the seven spellings share one warning ledger, one memo and one font-id table are asked
/// here — whether a row shadows another's warning, whether the substitution list stays one row per
/// requested spelling, and how many faces a conversion naming all seven actually embeds.
/// </para>
/// <para>
/// Nothing here is a second reading of §3. Every expectation is the FS's own — §3's six rows and
/// §1's "once per (requested family, reason) pair per conversion" — composed.
/// </para>
/// </remarks>
public sealed class MetricSubstitutionCadenceTests
{
    /// <summary>FS-06 §2's sans-serif bundled family; five of §3's seven spellings point at it.</summary>
    private const string Carlito = "Carlito";

    /// <summary>FS-06 §2's serif bundled family; the other two point at it.</summary>
    private const string Caladea = "Caladea";

    /// <summary>
    /// FS-06 §3's seven spellings, in the order the FS prints their rows.
    /// </summary>
    /// <remarks>
    /// Written out rather than flattened from <see cref="MetricSubstitutionTable.Rows"/>: the
    /// assertions below name the report this request order produces cell by cell, and a list
    /// derived from the table under test could not contradict it.
    /// </remarks>
    private static readonly string[] EverySpelling =
    [
        "Calibri",
        "Cambria",
        "Aptos",
        "Aptos Narrow",
        "Arial",
        "Helvetica",
        "Times New Roman",
    ];

    /// <summary>Three spellings of one §3 family, in the order the cadence case requests them.</summary>
    private static readonly string[] CalibriSpellings = ["Calibri", "CALIBRI", "calibri"];

    [Fact]
    public void The_whole_table_in_one_conversion_warns_once_per_family()
    {
        var run = new ResolverRun(TestOptions.Default);

        foreach (string requested in EverySpelling)
        {
            run.Resolve(requested).Source.ShouldBe(FontSource.MetricSubstitute, requested);
        }

        // Seven requested families, seven substitution rows: FS-06 §1 owes one per resolution whose
        // used family differs, and these seven do not fold into each other because their requested
        // spellings differ. Ordered by requested family, ordinal — the report's own rule.
        run.Report.Fonts.Substitutions.ShouldBe(
        [
            new FontSubstitution("Aptos", Carlito, FontSubstitutionReason.MissingDefault),
            new FontSubstitution("Aptos Narrow", Carlito, FontSubstitutionReason.MissingDefault),
            new FontSubstitution("Arial", Carlito, FontSubstitutionReason.Fallback),
            new FontSubstitution("Calibri", Carlito, FontSubstitutionReason.MetricSubstitute),
            new FontSubstitution("Cambria", Caladea, FontSubstitutionReason.MetricSubstitute),
            new FontSubstitution("Helvetica", Carlito, FontSubstitutionReason.Fallback),
            new FontSubstitution("Times New Roman", Caladea, FontSubstitutionReason.Fallback),
        ]);

        // Seven warnings, and no row shadowing another's: the three spellings that share W5003 all
        // speak, and so do the two that share W5001 and the two that share W5002. The dedup is per
        // (requested family, reason), so a code is not a subject. Severity descending then code is
        // FS-09 §6's ordering, which is why the info-level W5002s come last.
        run.Report.Warnings
            .Select(static warning => (warning.Code, warning.Severity, warning.Message))
            .ShouldBe(
            [
                (
                    TextWarnings.NoMetricCompatibleSubstitute,
                    WarningSeverity.Warn,
                    "Font 'Aptos' has no metric-compatible substitute; used 'Carlito'. Column "
                    + "widths and line breaks may drift from Excel."),
                (
                    TextWarnings.NoMetricCompatibleSubstitute,
                    WarningSeverity.Warn,
                    "Font 'Aptos Narrow' has no metric-compatible substitute; used 'Carlito'. "
                    + "Column widths and line breaks may drift from Excel."),
                (
                    TextWarnings.FontNotAvailable,
                    WarningSeverity.Warn,
                    "Font 'Arial' not available; fell back to 'Carlito'."),
                (
                    TextWarnings.FontNotAvailable,
                    WarningSeverity.Warn,
                    "Font 'Helvetica' not available; fell back to 'Carlito'."),
                (
                    TextWarnings.FontNotAvailable,
                    WarningSeverity.Warn,
                    "Font 'Times New Roman' not available; fell back to 'Caladea'."),
                (
                    TextWarnings.MetricCompatibleSubstitution,
                    WarningSeverity.Info,
                    "Font 'Calibri' substituted by metric-compatible 'Carlito'."),
                (
                    TextWarnings.MetricCompatibleSubstitution,
                    WarningSeverity.Info,
                    "Font 'Cambria' substituted by metric-compatible 'Caladea'."),
            ]);

        // A step-4 hit is not a step-5/6 one, and that holds for all seven at once rather than one
        // at a time — including the two missing-default rows (FS-06 §1's reporting contract).
        run.Report.Fonts.Missing.ShouldBeEmpty();

        // §3's id and §1's, each once per request, and nothing else in features[].
        run.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_MetricSubst, FeatureStatus.Approximated),
            (Features.F_TXT_Resolution, FeatureStatus.Approximated),
        ]);
        run.Feature(Features.F_TXT_MetricSubst, FeatureStatus.Approximated)
            .ShouldNotBeNull().Count.ShouldBe(EverySpelling.Length);
        run.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated)
            .ShouldNotBeNull().Count.ShouldBe(EverySpelling.Length);
    }

    [Fact]
    public void Seven_requested_families_are_embedded_as_two_faces()
    {
        // The packaging consequence of §3, which no per-row conversion can show: FS-08 §3 makes
        // fonts[] describe what will be DRAWN, so the five rows pointing at Carlito share one font
        // id and the two pointing at Caladea share the other. Seven families, two embedded faces —
        // and §11 subsets and embeds per font id, so this is bytes in the PDF and not bookkeeping.
        var run = new ResolverRun(TestOptions.Default);

        int[] ids = [.. EverySpelling.Select(requested => run.Resolve(requested).IrFontId)];

        ids.ShouldBe([0, 1, 0, 0, 0, 0, 1]);
        run.Resolver.ToIrFonts().Select(static font => font.Family).ShouldBe([Carlito, Caladea]);
    }

    [Fact]
    public void Two_case_spellings_of_one_family_are_reported_as_the_workbook_spelled_them()
    {
        // §3 folds case to FIND the row, and §1's reporting contract then names the family the
        // workbook asked for — so three spellings of Calibri are three substitution rows and three
        // W5002s, not one. §1's "once per (requested family, reason) pair" is not stated to fold
        // case, and the ledger keys on the verbatim spelling; that is the same reading FS-06
        // OPEN-11 records for the honoured-family case, reached here through §3.
        //
        // Pinned, not blessed: OPEN-11 is open, and if it settles the other way the FS moves first
        // and this is the test that then has to be edited — deliberately, which is the point.
        var run = new ResolverRun(TestOptions.Default);

        foreach (string spelling in CalibriSpellings)
        {
            run.Resolve(spelling).UsedFamily.ShouldBe(Carlito, spelling);
        }

        run.Report.Fonts.Substitutions.Select(static row => row.Requested)
            .ShouldBe(["CALIBRI", "Calibri", "calibri"]);
        run.Warnings(TextWarnings.MetricCompatibleSubstitution)
            .Select(static warning => warning.Message)
            .ShouldBe(
            [
                "Font 'Calibri' substituted by metric-compatible 'Carlito'.",
                "Font 'CALIBRI' substituted by metric-compatible 'Carlito'.",
                "Font 'calibri' substituted by metric-compatible 'Carlito'.",
            ]);

        // And the consequence that reaches the produced file: because fonts[] records the family
        // that will be drawn, the three spellings still share one font id and Carlito is embedded
        // once. OPEN-11's second-row problem does not reach a family §3 substituted.
        run.Resolver.ToIrFonts().ShouldHaveSingleItem().Family.ShouldBe(Carlito);
    }

    [Fact]
    public void The_table_is_a_singleton_and_carries_nothing_between_conversions()
    {
        // MetricSubstitutionTable.Instance and its lookup are static, and the warning ledger that
        // decides the cadence above is per-resolver — so the risk this pins is a table that
        // accumulated something, or a ledger that did not: FS-00 §3 R4 makes the output a function
        // of the input and the options, and a second conversion in the same process is the cheapest
        // place that stops being true. Through the canonical writer, which is the one thing that
        // reads every warning, substitution, missing family and feature entry in one go.
        string first = Describe();

        Describe().ShouldBe(first);
    }

    /// <summary>One conversion over §3's seven spellings, as canonical report JSON.</summary>
    /// <returns>The report, serialized.</returns>
    private static string Describe()
    {
        var run = new ResolverRun(TestOptions.Default);

        foreach (string requested in EverySpelling)
        {
            run.Resolve(requested);
        }

        return CompatibilityReportSerializer.ToJson(run.Report);
    }
}
