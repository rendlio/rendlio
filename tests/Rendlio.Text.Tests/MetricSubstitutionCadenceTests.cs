using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §3's table as one conversion meets it: all twelve spellings through one resolver, the
/// cadence FS-06 §1's reporting contract asks of them, and the faces they end at.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="MetricSubstitutionTableTests"/> drives every row against the FS's own cells with a
/// fresh conversion per spelling, which is what makes a per-row mismatch readable. This suite is
/// the other half, and a workbook does not get a resolver per cell: the questions that exist only
/// once the seven spellings share one warning ledger, one memo and one font-id table are asked
/// here — whether a row shadows another's warning, whether the substitution list stays one row per
/// requested spelling, and how many faces a conversion naming all twelve actually embeds.
/// </para>
/// <para>
/// Nothing here is a second reading of §3. Every expectation is the FS's own — §3's eleven rows
/// and §1's "once per (requested family, reason) pair per conversion" — composed.
/// </para>
/// </remarks>
public sealed class MetricSubstitutionCadenceTests
{
    /// <summary>FS-06 §2's Calibri metric substitute; three of §3's spellings point at it.</summary>
    private const string Carlito = "Carlito";

    /// <summary>FS-06 §2's Cambria metric substitute; one spelling points at it.</summary>
    private const string Caladea = "Caladea";

    /// <summary>FS-06 §2's Arial metric substitute; three spellings point at it.</summary>
    private const string LiberationSans = "Liberation Sans";

    /// <summary>FS-06 §2's Times metric substitute.</summary>
    private const string LiberationSerif = "Liberation Serif";

    /// <summary>FS-06 §2's Courier New metric substitute.</summary>
    private const string LiberationMono = "Liberation Mono";

    /// <summary>FS-06 §2's Segoe UI metric substitute; two spellings point at it.</summary>
    private const string Selawik = "Selawik";

    /// <summary>FS-06 §2's Georgia metric substitute.</summary>
    private const string Gelasio = "Gelasio";

    /// <summary>
    /// FS-06 §3's twelve spellings, in the order the FS prints their rows.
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
        "Arial Black",
        "Times New Roman",
        "Courier New",
        "Segoe UI",
        "Segoe UI Semibold",
        "Georgia",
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

        // Twelve requested families, twelve substitution rows: FS-06 §1 owes one per resolution
        // whose used family differs, and these twelve do not fold into each other because their
        // requested spellings differ. Ordered by requested family, ordinal — the report's own rule.
        run.Report.Fonts.Substitutions.ShouldBe(
        [
            new FontSubstitution("Aptos", Carlito, FontSubstitutionReason.MissingDefault),
            new FontSubstitution("Aptos Narrow", Carlito, FontSubstitutionReason.MissingDefault),
            new FontSubstitution("Arial", LiberationSans, FontSubstitutionReason.MetricSubstitute),
            new FontSubstitution("Arial Black", LiberationSans, FontSubstitutionReason.MissingDefault),
            new FontSubstitution("Calibri", Carlito, FontSubstitutionReason.MetricSubstitute),
            new FontSubstitution("Cambria", Caladea, FontSubstitutionReason.MetricSubstitute),
            new FontSubstitution("Courier New", LiberationMono, FontSubstitutionReason.MetricSubstitute),
            new FontSubstitution("Georgia", Gelasio, FontSubstitutionReason.MetricSubstitute),
            new FontSubstitution("Helvetica", LiberationSans, FontSubstitutionReason.MetricSubstitute),
            new FontSubstitution("Segoe UI", Selawik, FontSubstitutionReason.MetricSubstitute),
            new FontSubstitution("Segoe UI Semibold", Selawik, FontSubstitutionReason.MissingDefault),
            new FontSubstitution("Times New Roman", LiberationSerif, FontSubstitutionReason.MetricSubstitute),
        ]);

        // Twelve warnings, and no row shadowing another's: the eight spellings that share W5002 all
        // speak, and so do the four that share W5001. The dedup is per (requested family, reason),
        // so a code is not a subject — which this case now makes far harder to pass by accident
        // than it was when three codes split the rows between them. Severity descending then code
        // is FS-09 §6's ordering, which is why the info-level W5002s come last; W5003 appears
        // nowhere at all, because ADR-018 retired the two rows that used to raise it.
        //
        // The two nearest-weight rows are in the W5001 block and that is the point of this list:
        // Arial Black and Segoe UI Semibold take a face from a family that clones Arial and Segoe
        // UI, not the named weight, so the sentence a consumer reads about them is the drift one at
        // `warn` and not the metric-compatible one at `info` (FS-06 §3).
        run.Report.Warnings
            .Select(static warning => (warning.Code, warning.Severity, warning.Message))
            .ShouldBe(
            [
                (
                    TextWarnings.NoMetricCompatibleSubstitute,
                    WarningSeverity.Warn,
                    "Font 'Aptos' has no metric-compatible substitute; used 'Carlito'. Glyph "
                    + "shapes differ from Excel and line breaks may drift; column widths follow "
                    + "Excel's own metrics for 'Aptos' where they have been measured."),
                (
                    TextWarnings.NoMetricCompatibleSubstitute,
                    WarningSeverity.Warn,
                    "Font 'Aptos Narrow' has no metric-compatible substitute; used 'Carlito'. "
                    + "Glyph shapes differ from Excel and line breaks may drift; column widths "
                    + "follow Excel's own metrics for 'Aptos Narrow' where they have been measured."),
                (
                    TextWarnings.NoMetricCompatibleSubstitute,
                    WarningSeverity.Warn,
                    "Font 'Arial Black' has no metric-compatible substitute; used 'Liberation "
                    + "Sans'. Glyph shapes differ from Excel and line breaks may drift; column "
                    + "widths follow Excel's own metrics for 'Arial Black' where they have been "
                    + "measured."),
                (
                    TextWarnings.NoMetricCompatibleSubstitute,
                    WarningSeverity.Warn,
                    "Font 'Segoe UI Semibold' has no metric-compatible substitute; used 'Selawik'. "
                    + "Glyph shapes differ from Excel and line breaks may drift; column widths "
                    + "follow Excel's own metrics for 'Segoe UI Semibold' where they have been "
                    + "measured."),
                (
                    TextWarnings.MetricCompatibleSubstitution,
                    WarningSeverity.Info,
                    "Font 'Calibri' substituted by metric-compatible 'Carlito'."),
                (
                    TextWarnings.MetricCompatibleSubstitution,
                    WarningSeverity.Info,
                    "Font 'Cambria' substituted by metric-compatible 'Caladea'."),
                (
                    TextWarnings.MetricCompatibleSubstitution,
                    WarningSeverity.Info,
                    "Font 'Arial' substituted by metric-compatible 'Liberation Sans'."),
                (
                    TextWarnings.MetricCompatibleSubstitution,
                    WarningSeverity.Info,
                    "Font 'Helvetica' substituted by metric-compatible 'Liberation Sans'."),
                (
                    TextWarnings.MetricCompatibleSubstitution,
                    WarningSeverity.Info,
                    "Font 'Times New Roman' substituted by metric-compatible 'Liberation Serif'."),
                (
                    TextWarnings.MetricCompatibleSubstitution,
                    WarningSeverity.Info,
                    "Font 'Courier New' substituted by metric-compatible 'Liberation Mono'."),
                (
                    TextWarnings.MetricCompatibleSubstitution,
                    WarningSeverity.Info,
                    "Font 'Segoe UI' substituted by metric-compatible 'Selawik'."),
                (
                    TextWarnings.MetricCompatibleSubstitution,
                    WarningSeverity.Info,
                    "Font 'Georgia' substituted by metric-compatible 'Gelasio'."),
            ]);

        // W5003 is not merely absent from the list above — it is absent as a claim: FS-06 OPEN-1's
        // "retire their W5003" is what this asserts, and an assertion on an ordered list would let
        // a stray one hide behind a mis-ordered comparison message.
        run.Warnings(TextWarnings.FontNotAvailable).ShouldBeEmpty();

        // A step-4 hit is not a step-5/5b/6 one, and that holds for all twelve at once rather than
        // one at a time — including the four missing-default rows (FS-06 §1's reporting contract).
        run.Report.Fonts.Missing.ShouldBeEmpty();

        // §3's id and §1's, each once per request, and nothing else in features[] — but each id
        // twice, because FS-06 §3.1 splits the table by what the substitution changed and this one
        // conversion takes both sides of the split. Eight of these requests are `metric-substitute`
        // and are `rendered`; the four `missing-default` ones move the advances and are
        // `approximated`. This is the only place in the suite where one report carries both grades
        // of both ids, which is what makes it the assertion that the rule is over the reason and
        // not over the section.
        run.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_MetricSubst, FeatureStatus.Rendered),
            (Features.F_TXT_MetricSubst, FeatureStatus.Approximated),
            (Features.F_TXT_Resolution, FeatureStatus.Rendered),
            (Features.F_TXT_Resolution, FeatureStatus.Approximated),
        ]);

        // Eight, stated rather than derived: §3's seven metric-substitute rows, with Arial and
        // Helvetica both requested and each owed its own occurrence. A number the next edit to §3
        // has to come here and change is the point — a count computed from the table under test
        // would move with it in silence, which is this class's own stated rule (see the remarks).
        const int Compatible = 8;
        foreach (string id in new[] { Features.F_TXT_MetricSubst, Features.F_TXT_Resolution })
        {
            run.Feature(id, FeatureStatus.Rendered).ShouldNotBeNull(id).Count.ShouldBe(Compatible, id);
            run.Feature(id, FeatureStatus.Approximated)
                .ShouldNotBeNull(id).Count.ShouldBe(EverySpelling.Length - Compatible, id);
        }

        // And the eight that are `rendered` are exactly the eight the report calls
        // `metric-substitute` — the tie between §3.1's rule and its input, which is what would break
        // first if the grade were ever read off something other than the reason.
        run.Report.Fonts.Substitutions
            .Count(static row => row.Reason == FontSubstitutionReason.MetricSubstitute)
            .ShouldBe(Compatible);
        run.Report.Fonts.Substitutions
            .Count(static row => row.Reason == FontSubstitutionReason.MissingDefault)
            .ShouldBe(EverySpelling.Length - Compatible);
    }

    [Fact]
    public void Twelve_requested_families_are_embedded_as_seven_faces()
    {
        // The packaging consequence of §3, which no per-row conversion can show: FS-08 §3 makes
        // fonts[] describe what will be DRAWN, so spellings that share a substitute share a font id
        // — and §11 subsets and embeds per font id, so this is bytes in the PDF and not bookkeeping.
        //
        // Seven ids for twelve families, and the interesting two are the nearest-weight rows: Arial
        // and Helvetica take Liberation Sans REGULAR while Arial Black takes its BOLD, so they do
        // not share an id although they share a family — FS-08 §3's fonts[] row is a face, not a
        // family. Segoe UI and Segoe UI Semibold split the same way over Selawik.
        var run = new ResolverRun(TestOptions.Default);

        int[] ids = [.. EverySpelling.Select(requested => run.Resolve(requested).IrFontId)];

        ids.ShouldBe([0, 1, 0, 0, 2, 2, 3, 4, 5, 6, 7, 8]);
        run.Resolver.ToIrFonts().Select(static font => (font.Family, font.Weight)).ShouldBe(
        [
            (Carlito, 400),
            (Caladea, 400),
            (LiberationSans, 400),
            (LiberationSans, 700),
            (LiberationSerif, 400),
            (LiberationMono, 400),
            (Selawik, 400),
            (Selawik, 700),
            (Gelasio, 400),
        ]);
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
