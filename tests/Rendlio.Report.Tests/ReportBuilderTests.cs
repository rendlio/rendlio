namespace Rendlio.Report.Tests;

/// <summary>FS-09 §6 — the accumulator's aggregation, ordering, guards and thread-safety.</summary>
public sealed class ReportBuilderTests
{
    [Fact]
    public void The_message_table_is_readable_so_a_second_accumulator_can_be_built_over_it()
    {
        // `Messages` is public for one caller and one shape of caller: a stage that measures cells
        // another stage will lay out again hands the duplicate occurrences to a SECOND accumulator
        // and keeps only what it alone decides (FS-03 §3.2's auto-row-height pass, RE-652).
        //
        // What is asserted is the reason, not just the getter. A table assembled at the second call
        // site is free to omit a code, and `Warn` refuses one the table does not carry — so a
        // warning that only the measuring pass ever raised would end the conversion in an
        // ArgumentException instead of being dropped. Building the second accumulator over the
        // FIRST one's table is what forecloses that, and this is the pin on it.
        ReportBuilder run = ReportFactory.Builder();

        run.Messages.ShouldBeSameAs(ReportFactory.Messages);

        var measured = new ReportBuilder(run.Messages);
        Should.NotThrow(() => measured.Warn("W3001", WarningSeverity.Error, ["Data"]));

        // And the duplicate stays out of the run's own report, which is the whole point of the
        // second accumulator: the entry exists, on the builder that is thrown away.
        run.Build(ReportFactory.Envelope()).Warnings.ShouldBeEmpty();
        measured.Build(ReportFactory.Envelope()).Warnings.ShouldHaveSingleItem().Code.ShouldBe("W3001");
    }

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
    public void A_warning_raised_a_million_times_is_listed_a_thousand_times_and_counted()
    {
        ReportBuilder builder = ReportFactory.Builder();
        for (int row = 1; row <= 1_048_576; row++)
        {
            builder.Warn("W3001", WarningSeverity.Warn, ["Data"], Cell(row));
        }

        CompatibilityReport report = builder.Build(ReportFactory.Envelope());

        report.Warnings.Count.ShouldBe(ReportBuilder.MaxWarningsPerCode + 1);
        report.Warnings.ShouldAllBe(static warning =>
            warning.Code == "W3001" && warning.Severity == WarningSeverity.Warn);

        // It states no place, so it is read before the ones it is about.
        report.Warnings[0].Location.ShouldBeNull();
        report.Warnings[0].Message.ShouldBe("This warning was raised 1048576 times; the first 1000 are listed.");
        report.Warnings.Skip(1).Select(static warning => warning.Location)
            .ShouldBe(Enumerable.Range(1, ReportBuilder.MaxWarningsPerCode).Select(Cell).OrderBy(
                static location => location.Ref, StringComparer.Ordinal));
        report.Result.Status.ShouldBe(ReportStatus.Warnings);

        static ReportLocation Cell(int row) =>
            ReportLocation.ForCell("Data", "A" + row.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Exactly_as_many_warnings_as_are_listed_need_no_count()
    {
        ReportBuilder builder = ReportFactory.Builder();
        for (int raised = 0; raised < ReportBuilder.MaxWarningsPerCode; raised++)
        {
            builder.Warn("W3001", WarningSeverity.Warn, ["Data"]);
        }

        builder.Build(ReportFactory.Envelope()).Warnings.Count.ShouldBe(ReportBuilder.MaxWarningsPerCode);
    }

    [Fact]
    public void A_flood_of_harmless_warnings_does_not_push_the_serious_one_out()
    {
        // One code, two severities, and a second code: none of them takes another's room.
        ReportBuilder builder = ReportFactory.Builder();
        for (int raised = 0; raised < 5 * ReportBuilder.MaxWarningsPerCode; raised++)
        {
            builder.Warn("W3001", WarningSeverity.Info, ["Data"]);
        }

        builder.Warn("W3001", WarningSeverity.Error, ["Data"]);

        CompatibilityReport report = builder.Build(ReportFactory.Envelope());

        report.Warnings[0].Severity.ShouldBe(WarningSeverity.Error);
        report.Warnings.Count.ShouldBe(1 + ReportBuilder.MaxWarningsPerCode + 1);
        report.Result.Status.ShouldBe(ReportStatus.Warnings);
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
    public void A_warning_with_no_location_precedes_a_located_one_when_severity_and_code_tie()
    {
        // FS-09 §6's null-location rule on its own. It decides nothing except inside a
        // (severity, code) tie, so it takes two warnings that share both to reach it — and the
        // test above never does: its two W3001s are both located, and its two unlocated warnings
        // differ in severity, so the rule is settled before location is consulted either time.
        // Recorded located-first, so green means the comparer moved it rather than the recording
        // order happening to be the answer.
        ReportBuilder builder = ReportFactory.Builder();
        builder.Warn("W3001", WarningSeverity.Error, ["Data"], ReportLocation.ForSheet("A"));
        builder.Warn("W3001", WarningSeverity.Error, ["Data"]);

        IReadOnlyList<ReportWarning> warnings = builder.Build(ReportFactory.Envelope()).Warnings;

        warnings.Select(static w => w.Location?.Sheet).ShouldBe([null, "A"]);
    }

    [Fact]
    public void Locations_that_tie_on_sheet_and_ref_break_on_object_id()
    {
        // The third component of FS-09 §6's (sheet, ref, objectId), which no other test reaches:
        // the rest vary the sheet or the ref, so a comparer that stopped after `ref` would leave
        // every one of them green. The null objectId also puts §6's "an absent component first"
        // on a component other than `sheet`, where it is the only assertion of it.
        ReportBuilder builder = ReportFactory.Builder();
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, new ReportLocation("S", "A1", "chart2"));
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, new ReportLocation("S", "A1", "chart1"));
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, new ReportLocation("S", "A1", null));

        FeatureEntry entry = builder.Build(ReportFactory.Envelope()).Features.ShouldHaveSingleItem();

        entry.Locations.Select(static l => l.ObjectId).ShouldBe([null, "chart1", "chart2"]);
    }

    [Fact]
    public void Sheet_names_compare_ordinal_so_an_upper_case_name_precedes_a_lower_case_one()
    {
        // "Ordinal" in FS-09 §6 is meant as the whole word: 'Z' (U+005A) precedes 'a' (U+0061),
        // which every case-insensitive and every linguistic comparison reverses. Every other
        // location test names its sheets in one case, so nothing else in the suite tells the two
        // apart. Asserted on both lists, because they are two call sites of the one rule.
        ReportBuilder builder = ReportFactory.Builder();
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForSheet("a"));
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForSheet("Z"));
        builder.Warn("W3001", WarningSeverity.Error, ["a"], ReportLocation.ForSheet("a"));
        builder.Warn("W3001", WarningSeverity.Error, ["Z"], ReportLocation.ForSheet("Z"));

        CompatibilityReport report = builder.Build(ReportFactory.Envelope());

        report.Features.ShouldHaveSingleItem().Locations.Select(static l => l.Sheet).ShouldBe(["Z", "a"]);
        report.Warnings.Select(static w => w.Location?.Sheet).ShouldBe(["Z", "a"]);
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
