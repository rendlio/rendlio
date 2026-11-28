using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// <c>spec/fixtures/TXT/resolve-liberation</c> — the three FS-06 §3 rows ADR-018 pointed at the
/// Liberation families, in four styles apiece.
/// </summary>
/// <remarks>
/// <para>
/// Two of the three rows existed before and said something weaker: Arial/Helvetica resolved to
/// Carlito and Times New Roman to Caladea, both with reason <c>fallback</c> and W5003, because §2
/// bundled no metric clone of either. FS-06 OPEN-1 is what that state was recorded as, and this
/// fixture is the shape of its resolution — the same requests, the same styles, a face that carries
/// the requested family's own advance widths, and the softer W5002. Courier New had no row at all
/// and fell to the last resort, which for a table of figures is the most visible substitution a
/// spreadsheet renderer can make.
/// </para>
/// <para>
/// Four styles per family because §3 writes "(matching style)" on all three rows and that is half of
/// what they say: a table that mapped the family and dropped the style would resolve all twelve
/// cells onto three Regular faces and still look right in <c>fonts.substitutions[]</c>. Helvetica is
/// the thirteenth cell and is there because §3's first row names two spellings — one decision, two
/// names, and the fixture shows the second reaching the same face as the first.
/// </para>
/// <para>
/// The assertions drive <see cref="FontResolver"/> rather than converting the workbook, for the
/// reason every other <c>TXT/resolve-*</c> suite gives: FS-01 §6 and FS-03 are unmerged, so no
/// golden <c>expected.ir.json</c> is producible yet.
/// </para>
/// </remarks>
public sealed class ResolveLiberationFixtureTests
{
    /// <summary>The requests the fixture's thirteen cells make.</summary>
    private static IReadOnlyList<FixtureRun> Runs => TextFixtures.Runs(TextFixtures.ResolveLiberation);

    /// <summary>Each requested family in the fixture, against the §3 row's substitute.</summary>
    private static readonly (string Requested, string Used)[] Rows =
    [
        (TextFixtures.ArialFamily, "Liberation Sans"),
        (TextFixtures.HelveticaFamily, "Liberation Sans"),
        (TextFixtures.TimesNewRomanFamily, "Liberation Serif"),
        (TextFixtures.CourierNewFamily, "Liberation Mono"),
    ];

    [Fact]
    public void The_workbook_asks_for_the_three_families_in_several_styles()
    {
        // The fixture's own premise, so the assertions below are about a workbook that really does
        // exercise the style rule rather than about a list this file wrote.
        Runs.Count.ShouldBe(13);
        Runs.Select(static run => run.Family).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .ShouldBe(
            [
                TextFixtures.ArialFamily,
                TextFixtures.CourierNewFamily,
                TextFixtures.HelveticaFamily,
                TextFixtures.TimesNewRomanFamily,
            ]);
        Runs.Count(static run => run.Bold || run.Italic).ShouldBe(9);
    }

    [Fact]
    public void Every_cell_resolves_to_its_metric_clone_at_the_style_it_asked_for()
    {
        var run = new ResolverRun(TestOptions.Default);

        foreach (FixtureRun requested in Runs)
        {
            string used = Rows.Single(row =>
                string.Equals(row.Requested, requested.Family, StringComparison.Ordinal)).Used;

            ResolvedFont resolved = run.Resolve(requested.Family, requested.Bold, requested.Italic);

            resolved.Source.ShouldBe(FontSource.MetricSubstitute, requested.Family);
            resolved.UsedFamily.ShouldBe(used, requested.Family);
            resolved.SubstitutionReason.ShouldBe("metric-substitute", requested.Family);
            resolved.UsedBold.ShouldBe(requested.Bold);
            resolved.UsedItalic.ShouldBe(requested.Italic);

            // The bytes, not just the name: the digest that reaches IR fonts[].sourceSha256 is the
            // vendored file's own, so a substitution cannot quietly hand back some other face of a
            // family with the right name.
            resolved.SourceSha256.ShouldBe(
                ResolveMetricSubstFixtureTests.BundledSha256(used, requested.Bold, requested.Italic),
                $"{requested.Family} {requested.Bold}/{requested.Italic}");
        }
    }

    [Fact]
    public void Four_families_are_four_rows_four_W5002s_and_no_W5003()
    {
        var run = new ResolverRun(TestOptions.Default);

        foreach (FixtureRun requested in Runs)
        {
            run.Resolve(requested.Family, requested.Bold, requested.Italic);
        }

        // One row per requested spelling — Helvetica does not fold into Arial, because §1's
        // reporting contract names the family the workbook asked for. Ordinal by requested family,
        // the report's own rule.
        run.Report.Fonts.Substitutions.ShouldBe(
        [
            new FontSubstitution(
                TextFixtures.ArialFamily, "Liberation Sans", FontSubstitutionReason.MetricSubstitute),
            new FontSubstitution(
                TextFixtures.CourierNewFamily, "Liberation Mono", FontSubstitutionReason.MetricSubstitute),
            new FontSubstitution(
                TextFixtures.HelveticaFamily, "Liberation Sans", FontSubstitutionReason.MetricSubstitute),
            new FontSubstitution(
                TextFixtures.TimesNewRomanFamily, "Liberation Serif", FontSubstitutionReason.MetricSubstitute),
        ]);

        // The whole point of the change, as an assertion a reader can check against FS-06 OPEN-1's
        // own discovery task ("move Arial/Times rows in §3 to metric-substitute and retire their
        // W5003"): four info-level W5002s, and no W5003 anywhere.
        run.Warnings(TextWarnings.MetricCompatibleSubstitution)
            .Select(static warning => warning.Message)
            .ShouldBe(
            [
                "Font 'Arial' substituted by metric-compatible 'Liberation Sans'.",
                "Font 'Helvetica' substituted by metric-compatible 'Liberation Sans'.",
                "Font 'Times New Roman' substituted by metric-compatible 'Liberation Serif'.",
                "Font 'Courier New' substituted by metric-compatible 'Liberation Mono'.",
            ]);
        run.Report.Warnings.ShouldAllBe(warning => warning.Severity == WarningSeverity.Info);
        run.Warnings(TextWarnings.FontNotAvailable).ShouldBeEmpty();

        // A step-4 hit is not a step-5/5b/6 one, so nothing is reported missing.
        run.Report.Fonts.Missing.ShouldBeEmpty();

        // §3's own id, once per cell, and §1's beside it — both `rendered`, and that is the other
        // half of what OPEN-1's resolution bought. FS-06 §3.1 grades a substitution by what it
        // changed and reads the answer off the `Reason` column, so moving these four rows from
        // `fallback` to `metric-substitute` moved their compat status with them: the four families
        // used to be drawn with Carlito's and Caladea's advances and reported a deviation, and are
        // now drawn with their own family's advances and report none. No `approximated` entry at
        // all, asserted as the whole features[] block rather than as an absence.
        run.Feature(Features.F_TXT_MetricSubst, FeatureStatus.Rendered)
            .ShouldNotBeNull().Count.ShouldBe(Runs.Count);
        run.Feature(Features.F_TXT_MetricSubst, FeatureStatus.Approximated).ShouldBeNull();
        run.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_MetricSubst, FeatureStatus.Rendered),
            (Features.F_TXT_Resolution, FeatureStatus.Rendered),
        ]);
    }

    [Fact]
    public void Twelve_styled_cells_embed_twelve_faces_and_the_thirteenth_shares_one()
    {
        // FS-08 §3's fonts[] is a face, so three families in four styles are twelve embedded faces
        // — and Helvetica, which asks for a family already resolved at the same style, adds none.
        // §11 subsets per font id, so this is bytes in the PDF rather than bookkeeping.
        var run = new ResolverRun(TestOptions.Default);

        int[] ids = [.. Runs.Select(requested =>
            run.Resolve(requested.Family, requested.Bold, requested.Italic).IrFontId)];

        ids.Distinct().Count().ShouldBe(12);
        ids[4].ShouldBe(ids[0], "Helvetica and Arial Regular are one face");
    }

    [Fact]
    public void Without_step_4_the_same_workbook_would_report_every_family_missing()
    {
        // The control, and the one that says what §3's three rows are worth: with the table removed
        // the same thirteen requests reach step 5b, which classifies by name and by nothing else —
        // and step 5b's name table deliberately carries none of these four families, because §3
        // already answers them and a second list of the same names would be a quieter statement of
        // a mapping §3 owns. So all thirteen become sans, and Courier New in particular — a
        // fixed-pitch family — comes back in a proportional face.
        //
        // Both halves of the loss are worth seeing together. The FACE is wrong, which no compat
        // report can convey; and the REPORT changes too, from `metric-substitute` and W5002 with an
        // empty fonts.missing[] to `fallback` and W5003 with all four families listed.
        var run = new ResolverRun(
            TestOptions.Default with { MetricSubstitutions = NoMetricSubstitutions.Instance });

        foreach (FixtureRun requested in Runs)
        {
            ResolvedFont resolved = run.Resolve(requested.Family, requested.Bold, requested.Italic);

            resolved.Source.ShouldBe(FontSource.FamilyClass, requested.Family);
            resolved.SubstitutionReason.ShouldBe("fallback", requested.Family);
        }

        run.Report.Fonts.Missing.ShouldBe(
        [
            TextFixtures.ArialFamily,
            TextFixtures.CourierNewFamily,
            TextFixtures.HelveticaFamily,
            TextFixtures.TimesNewRomanFamily,
        ]);
        run.Warnings(TextWarnings.FontNotAvailable).Count.ShouldBe(4);
        run.Warnings(TextWarnings.MetricCompatibleSubstitution).ShouldBeEmpty();
        run.Feature(Features.F_TXT_MetricSubst, FeatureStatus.Approximated).ShouldBeNull();

        // The sharp cell, stated as its own assertion rather than left inside the loop: without §3
        // a column of figures set in Courier New is laid out in Carlito. FS-06 §1 step 5b's name
        // table could have been widened to catch it, and deliberately is not — the boundary between
        // the two tables is that §3 names families it has a metric CLONE for and 5b names families
        // it only has a SHAPE for, and a family on both lists would have two answers.
        run.Resolve(TextFixtures.CourierNewFamily).UsedFamily.ShouldBe(FontResolver.LastResortFamily);
        FamilyClassTable.Instance.Classify(TextFixtures.CourierNewFamily).ShouldBeNull();
    }
}
