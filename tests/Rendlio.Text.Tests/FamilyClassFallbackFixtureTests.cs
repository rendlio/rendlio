using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// <c>spec/fixtures/TXT/family-class-fallback</c> — FS-06 §1 step 5b: a family with no §3 row and no
/// face is sorted into serif, monospace or sans and answered with the bundled family of that class.
/// </summary>
/// <remarks>
/// <para>
/// The workbook names three families §3 has never heard of and one style. Before step 5b existed
/// all four came back as Carlito Regular — the sans face, whatever the family was, and the
/// requested weight dropped — because step 6 was the only thing left below step 4. What 5b changes
/// is the KIND of face, and what it deliberately does not change is a single line of the report:
/// reason <c>fallback</c>, W5003, and the family in <c>fonts.missing[]</c>, exactly as step 6 said
/// them. A better face is not a resolved request.
/// </para>
/// <para>
/// <b>Tw Cen MT is the cell that keeps the table honest.</b> Twentieth Century is a geometric sans
/// whose name reads like a serif's, and §1 step 5b's name table deliberately has no row for it — so
/// it takes the sans default and lands on Carlito. A table built from a token heuristic ("Garamond,
/// Bookman, … anything old-sounding is a serif") would get it wrong, and this cell is where that
/// would show.
/// </para>
/// <para>
/// No <c>fonts/</c> directory beside the workbook, deliberately. Step 5b reads a face's own
/// <c>OS/2</c> when the conversion's own sources offered one and the fsType gate refused it; a face
/// here would put the fixture on that branch instead of on the name table's, which is the one it is
/// about. <see cref="FamilyClassTableTests"/> carries the <c>OS/2</c> branch over faces written for
/// it.
/// </para>
/// </remarks>
public sealed class FamilyClassFallbackFixtureTests
{
    /// <summary>The requests the fixture's four cells make.</summary>
    private static IReadOnlyList<FixtureRun> Runs =>
        TextFixtures.Runs(TextFixtures.FamilyClassFallback);

    /// <summary>Each cell's family against the bundled family step 5b's class resolves it to.</summary>
    private static readonly (string Requested, string Used, FontFamilyClass Class)[] Rows =
    [
        (TextFixtures.GaramondFamily, "Liberation Serif", FontFamilyClass.Serif),
        (TextFixtures.ConsolasFamily, "Liberation Mono", FontFamilyClass.Monospace),
        (TextFixtures.TwCenMtFamily, "Carlito", FontFamilyClass.Sans),
    ];

    [Fact]
    public void The_workbook_names_three_families_step_4_has_no_row_for()
    {
        // The fixture's premise, and it is the premise: a family §3 DID have a row for would never
        // reach step 5b at all, and every assertion below would be about step 4.
        Runs.Count.ShouldBe(4);
        Runs.Select(static run => run.Family).Distinct(StringComparer.Ordinal)
            .ShouldBe([TextFixtures.GaramondFamily, TextFixtures.ConsolasFamily, TextFixtures.TwCenMtFamily]);

        foreach (FixtureRun requested in Runs)
        {
            MetricSubstitutionTable.Instance.Map(requested.Family).ShouldBeNull(requested.Family);
        }
    }

    [Fact]
    public void Each_family_lands_on_the_bundled_face_of_its_own_class()
    {
        var run = new ResolverRun(TestOptions.Default);

        foreach (FixtureRun requested in Runs)
        {
            (string _, string used, FontFamilyClass expected) = Rows.Single(row =>
                string.Equals(row.Requested, requested.Family, StringComparison.Ordinal));

            ResolvedFont resolved = run.Resolve(requested.Family, requested.Bold, requested.Italic);

            resolved.Source.ShouldBe(FontSource.FamilyClass, requested.Family);
            resolved.UsedFamily.ShouldBe(used, requested.Family);

            // The class the name table assigned, asserted beside the family it produced — so a
            // change that repointed a class and a change that reclassified a family fail
            // differently rather than both reading as "wrong face".
            FamilyClassTable.Instance.Classify(requested.Family)
                .ShouldBe(expected == FontFamilyClass.Sans ? null : expected, requested.Family);
            FamilyClassTable.TargetFamily(expected).ShouldBe(used);

            resolved.SourceSha256.ShouldBe(
                ResolveMetricSubstFixtureTests.BundledSha256(used, requested.Bold, requested.Italic),
                $"{requested.Family} {requested.Bold}/{requested.Italic}");
        }
    }

    [Fact]
    public void The_bold_Garamond_cell_keeps_its_weight_which_step_6_could_not()
    {
        // The difference step 5b makes that is visible on the page rather than only in the report.
        // Step 6 resolves to Carlito REGULAR by definition — it is a face, not a family — so a bold
        // cell in a family nobody carries used to lose its weight as well as its shape. 5b matches
        // the class's family through §1's ordinary style rule, so the bold survives.
        var run = new ResolverRun(TestOptions.Default);

        ResolvedFont regular = run.Resolve(TextFixtures.GaramondFamily);
        ResolvedFont bold = run.Resolve(TextFixtures.GaramondFamily, bold: true);

        regular.UsedBold.ShouldBeFalse();
        bold.UsedBold.ShouldBeTrue();
        bold.UsedItalic.ShouldBeFalse();
        bold.IrFontId.ShouldNotBe(regular.IrFontId, "two faces, two fonts[] rows, two subsets");
        run.Warnings(TextWarnings.StyleFaceMissing).ShouldBeEmpty("Liberation Serif ships all four");
    }

    [Fact]
    public void Every_cell_is_still_reported_as_the_fallback_it_is()
    {
        var run = new ResolverRun(TestOptions.Default);

        foreach (FixtureRun requested in Runs)
        {
            run.Resolve(requested.Family, requested.Bold, requested.Italic);
        }

        // Three rows for four cells — the two Garamond cells are one requested family — with the
        // step-6 vocabulary unchanged, which is the honesty half of step 5b. Ordinal by requested
        // family, the report's own rule.
        run.Report.Fonts.Substitutions.ShouldBe(
        [
            new FontSubstitution(
                TextFixtures.ConsolasFamily, "Liberation Mono", FontSubstitutionReason.Fallback),
            new FontSubstitution(
                TextFixtures.GaramondFamily, "Liberation Serif", FontSubstitutionReason.Fallback),
            new FontSubstitution(
                TextFixtures.TwCenMtFamily, "Carlito", FontSubstitutionReason.Fallback),
        ]);

        run.Warnings(TextWarnings.FontNotAvailable)
            .Select(static warning => warning.Message)
            .ShouldBe(
            [
                "Font 'Garamond' not available; fell back to 'Liberation Serif'.",
                "Font 'Consolas' not available; fell back to 'Liberation Mono'.",
                "Font 'Tw Cen MT' not available; fell back to 'Carlito'.",
            ]);
        run.Warnings(TextWarnings.FontNotAvailable)
            .ShouldAllBe(warning => warning.Severity == WarningSeverity.Warn);

        // The list a user acts on: all three families really are absent, and `--fonts-dir` really is
        // the remedy. A step-5b answer must never read as a metric substitution.
        run.Report.Fonts.Missing.ShouldBe(
            [TextFixtures.ConsolasFamily, TextFixtures.GaramondFamily, TextFixtures.TwCenMtFamily]);
        run.Warnings(TextWarnings.MetricCompatibleSubstitution).ShouldBeEmpty();
        run.Feature(Features.F_TXT_MetricSubst, FeatureStatus.Approximated).ShouldBeNull();

        // §1's own id, once per cell, and nothing else in features[].
        run.FeatureEntries.ShouldBe([(Features.F_TXT_Resolution, FeatureStatus.Approximated)]);
        run.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated)
            .ShouldNotBeNull().Count.ShouldBe(Runs.Count);
    }

    [Fact]
    public void Without_the_name_table_all_four_cells_would_be_sans()
    {
        // The control, and the only thing that shows the class table is what produced the faces
        // above rather than something else in the step. With the name table emptied, step 5b still
        // answers — its default is sans — so Garamond and Consolas land on Carlito beside Tw Cen MT,
        // and the report says exactly what it said before: same reason, same code, same missing
        // list. Three families, one face, and no way to tell from the compat report that anything
        // was lost. That is the state FS-06 §1 step 5b exists to improve on.
        var run = new ResolverRun(
            TestOptions.Default with { FamilyClasses = NoFamilyClassNames.Instance });

        foreach (FixtureRun requested in Runs)
        {
            ResolvedFont resolved = run.Resolve(requested.Family, requested.Bold, requested.Italic);

            resolved.Source.ShouldBe(FontSource.FamilyClass, requested.Family);
            resolved.UsedFamily.ShouldBe(FontResolver.LastResortFamily, requested.Family);
        }

        run.Report.Fonts.Missing.ShouldBe(
            [TextFixtures.ConsolasFamily, TextFixtures.GaramondFamily, TextFixtures.TwCenMtFamily]);
        run.Warnings(TextWarnings.FontNotAvailable).Count.ShouldBe(3);
    }
}
