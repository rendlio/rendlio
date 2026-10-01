namespace Rendlio.Report.Tests;

/// <summary>FS-09 §6 — the accumulator's aggregation, ordering, guards and thread-safety.</summary>
public sealed class ReportBuilderTests
{
    [Fact]
    public void Occurrences_of_the_same_id_and_status_aggregate()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForObject("S", "chart1"));
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForObject("S", "chart2"));

        FeatureEntry entry = builder.Build(ReportFactory.Envelope()).Features.ShouldHaveSingleItem();

        entry.Count.ShouldBe(2);
        entry.Locations.Count.ShouldBe(2);
        entry.LocationsTruncated.ShouldBeFalse();
    }

    [Fact]
    public void The_same_id_under_two_statuses_stays_two_entries()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForObject("S", "chart1"));
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Approximated, ReportLocation.ForObject("S", "chart2"));

        IReadOnlyList<FeatureEntry> features = builder.Build(ReportFactory.Envelope()).Features;

        features.Count.ShouldBe(2);
        // Ties on id break by status in FS-09 §3 declaration order: approximated before unsupported.
        features[0].Status.ShouldBe(FeatureStatus.Approximated);
        features[1].Status.ShouldBe(FeatureStatus.Unsupported);
    }

    [Fact]
    public void Locations_stop_at_the_cap_and_the_count_keeps_rising()
    {
        ReportBuilder builder = ReportFactory.Builder();
        for (int row = 1; row <= 25; row++)
        {
            builder.Add(
                Features.F_CHT_Stacked,
                FeatureStatus.Unsupported,
                ReportLocation.ForCell("Data", "A" + row.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        FeatureEntry entry = builder.Build(ReportFactory.Envelope()).Features.ShouldHaveSingleItem();

        entry.Count.ShouldBe(25);
        entry.Locations.Count.ShouldBe(20);
        entry.LocationsTruncated.ShouldBeTrue();
    }

    [Fact]
    public void Exactly_the_cap_is_not_truncated()
    {
        ReportBuilder builder = ReportFactory.Builder();
        for (int row = 1; row <= ReportBuilder.MaxLocations; row++)
        {
            builder.Add(
                Features.F_CHT_Stacked,
                FeatureStatus.Unsupported,
                ReportLocation.ForCell("Data", "A" + row.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        FeatureEntry entry = builder.Build(ReportFactory.Envelope()).Features.ShouldHaveSingleItem();

        entry.Count.ShouldBe(20);
        entry.Locations.Count.ShouldBe(20);
        entry.LocationsTruncated.ShouldBeFalse();
    }

    [Fact]
    public void Features_are_ordered_by_id_regardless_of_recording_order()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.Add(Features.F_TXT_Shaping, FeatureStatus.Unsupported, ReportLocation.ForSheet("S"));
        builder.Add(Features.F_CF_Blanks, FeatureStatus.Unsupported, ReportLocation.ForSheet("S"));
        builder.Add(Features.F_NUM_Percent, FeatureStatus.Unsupported, ReportLocation.ForSheet("S"));

        IReadOnlyList<FeatureEntry> features = builder.Build(ReportFactory.Envelope()).Features;

        features.Select(static f => f.Id).ShouldBe([.. features.Select(static f => f.Id).Order(StringComparer.Ordinal)]);
    }

    [Fact]
    public void Locations_within_an_entry_are_ordered_deterministically()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForCell("Z", "A1"));
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForCell("A", "B2"));
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForObject(null, "chart1"));

        FeatureEntry entry = builder.Build(ReportFactory.Envelope()).Features.ShouldHaveSingleItem();

        entry.Locations.Select(static l => l.Sheet).ShouldBe([null, "A", "Z"]);
    }

    [Fact]
    public void Warnings_are_ordered_by_severity_then_code_then_location()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.Warn("W1011", WarningSeverity.Info, []);
        builder.Warn("W3001", WarningSeverity.Error, ["Data"], ReportLocation.ForSheet("Z"));
        builder.Warn("W5001", WarningSeverity.Warn, ["a", "b"]);
        builder.Warn("W3001", WarningSeverity.Error, ["Data"], ReportLocation.ForSheet("A"));

        IReadOnlyList<ReportWarning> warnings = builder.Build(ReportFactory.Envelope()).Warnings;

        warnings.Select(static w => (w.Code, w.Location?.Sheet))
            .ShouldBe([("W3001", "A"), ("W3001", "Z"), ("W5001", null), ("W1011", null)]);
    }

    [Fact]
    public void The_first_non_null_detail_wins()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForSheet("S"));
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForSheet("T"), "first");
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForSheet("U"), "second");

        builder.Build(ReportFactory.Envelope()).Features.ShouldHaveSingleItem().Detail.ShouldBe("first");
    }

    [Fact]
    public void An_unregistered_feature_id_is_rejected_at_runtime()
    {
        ReportBuilder builder = ReportFactory.Builder();

        ArgumentException exception = Should.Throw<ArgumentException>(() =>
            builder.Add("F-CHT-not-a-feature", FeatureStatus.Unsupported, ReportLocation.ForSheet("S"))); // registry:ignore

        exception.Message.ShouldContain("spec/features.yaml");
        exception.ParamName.ShouldBe("featureId");
    }

    [Fact]
    public void An_unknown_warning_code_is_rejected()
    {
        ReportBuilder builder = ReportFactory.Builder();

        Should.Throw<ArgumentException>(() => builder.Warn("W9999", WarningSeverity.Warn, []))
            .Message.ShouldContain("no message template");
    }

    [Fact]
    public void A_location_needs_at_least_one_component() =>
        Should.Throw<ArgumentException>(() => new ReportLocation(null, null, null));

    [Fact]
    public void Sheets_are_ordered_by_index()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.AddSheet(new SheetEntry("Data", 1, Printed: false));
        builder.AddSheet(new SheetEntry("Summary", 0, Printed: true));

        builder.Build(ReportFactory.Envelope()).Sheets.Select(static s => s.Index).ShouldBe([0, 1]);
    }

    [Fact]
    public void Font_substitutions_are_deduplicated_and_ordered_and_missing_fonts_are_a_set()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.AddFontSubstitution(new FontSubstitution("Calibri", "Carlito", FontSubstitutionReason.MetricSubstitute));
        builder.AddFontSubstitution(new FontSubstitution("Calibri", "Carlito", FontSubstitutionReason.MetricSubstitute));
        builder.AddFontSubstitution(new FontSubstitution("Aptos", "Carlito", FontSubstitutionReason.MissingDefault));
        builder.AddMissingFont("Aptos");
        builder.AddMissingFont("Aptos");

        FontReport fonts = builder.Build(ReportFactory.Envelope()).Fonts;

        fonts.Substitutions.Select(static s => s.Requested).ShouldBe(["Aptos", "Calibri"]);
        fonts.Missing.ShouldBe(["Aptos"]);
    }

    [Fact]
    public void Building_twice_yields_equal_reports()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForSheet("S"));
        builder.Warn("W1011", WarningSeverity.Info, []);

        string first = CompatibilityReportSerializer.ToJson(builder.Build(ReportFactory.Envelope()));
        string second = CompatibilityReportSerializer.ToJson(builder.Build(ReportFactory.Envelope()));

        second.ShouldBe(first);
    }

    [Fact]
    public void Concurrent_stages_lose_nothing_and_still_produce_deterministic_output()
    {
        ReportBuilder builder = ReportFactory.Builder();
        string[] ids = [Features.F_CHT_Stacked, Features.F_CF_Blanks, Features.F_NUM_Percent, Features.F_TXT_Shaping];

        Parallel.For(0, 400, i =>
        {
            string sheet = "S" + (i % 4).ToString(System.Globalization.CultureInfo.InvariantCulture);
            builder.Add(ids[i % ids.Length], FeatureStatus.Unsupported, ReportLocation.ForSheet(sheet));
            builder.Warn("W1011", WarningSeverity.Info, [], ReportLocation.ForSheet(sheet));
            builder.AddSheet(new SheetEntry(sheet, i % 4, Printed: true));
            builder.AddMissingFont("Font" + (i % 3).ToString(System.Globalization.CultureInfo.InvariantCulture));
        });

        CompatibilityReport report = builder.Build(ReportFactory.Envelope());

        report.Features.Sum(static f => f.Count).ShouldBe(400);
        report.Warnings.Count.ShouldBe(400);
        report.Fonts.Missing.ShouldBe(["Font0", "Font1", "Font2"]);
        report.Features.Select(static f => f.Id)
            .ShouldBe([.. report.Features.Select(static f => f.Id).Order(StringComparer.Ordinal)]);
        CompatibilityReportSerializer.ToJson(builder.Build(ReportFactory.Envelope()))
            .ShouldBe(CompatibilityReportSerializer.ToJson(report));
    }

    [Fact]
    public void Null_arguments_are_rejected()
    {
        ReportBuilder builder = ReportFactory.Builder();

        Should.Throw<ArgumentNullException>(() => new ReportBuilder(null!));
        Should.Throw<ArgumentNullException>(() =>
            builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, null!));
        Should.Throw<ArgumentNullException>(() => builder.Warn("W1011", WarningSeverity.Info, null!));
        Should.Throw<ArgumentNullException>(() => builder.AddSheet(null!));
        Should.Throw<ArgumentNullException>(() => builder.AddFontSubstitution(null!));
        Should.Throw<ArgumentException>(() => builder.AddMissingFont(string.Empty));
        Should.Throw<ArgumentNullException>(() => builder.Build(null!));
    }
}
