using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// <c>spec/fixtures/TXT/synthetic-bold</c> — FS-06 §14.1 over §1's style downgrade, on the committed
/// workbook's own family and the committed face beside it.
/// </summary>
/// <remarks>
/// The general rule is exhausted by <see cref="FontResolverSyntheticStyleTests"/> over synthesised
/// faces; what this class adds is that the rule holds for the bytes that ship — the fixture's
/// Regular-only family, its three cells, and the `fonts/` directory a run points `--fonts-dir` at.
/// The two FS-07 back-ends' half of the fixture is pinned in their own suites, because neither may
/// reference the other (FS-00 §3 R1); `README.md` names them.
/// </remarks>
public sealed class SyntheticBoldFixtureTests
{
    private static string FontsDirectory =>
        TextRepoPaths.FixtureFile(TextFixtures.SyntheticBold, TextFixtures.FontsDirectory);

    [Fact]
    public void The_regular_cell_asks_for_the_face_the_family_ships_and_nothing_is_synthesised()
    {
        // The control. It is what makes the rows below about the ABSENT bold face rather than about
        // this family, this face or this generator — all three of which the two bold cells share
        // with it.
        var run = new ResolverRun(TestOptions.WithFontsDirectory(FontsDirectory));

        ResolvedFont resolved = run.Resolve(TextFixtures.SansFamily);

        resolved.Source.ShouldBe(FontSource.UserDir);
        resolved.Synthetic.ShouldBe(SyntheticStyle.None);
        run.Warnings(TextWarnings.StyleFaceMissing).ShouldBeEmpty();
        run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated).ShouldBeNull();
    }

    [Fact]
    public void The_bold_cells_resolve_the_regular_face_with_the_family_honoured()
    {
        var run = new ResolverRun(TestOptions.WithFontsDirectory(FontsDirectory));

        ResolvedFont resolved = run.Resolve(TextFixtures.SansFamily, bold: true);

        resolved.Source.ShouldBe(FontSource.UserDir);
        resolved.UsedFamily.ShouldBe(TextFixtures.SansFamily);
        resolved.UsedBold.ShouldBeFalse();

        // The family was honoured, so FS-06 §1 keeps the reason null and writes no substitution row:
        // this is a style downgrade, not a substitution, and the compat report says so.
        resolved.SubstitutionReason.ShouldBeNull();
        run.Report.Fonts.Substitutions.ShouldBeEmpty();
        run.Report.Fonts.Missing.ShouldBeEmpty();

        resolved.Synthetic.ShouldBe(SyntheticStyle.Bold);
    }

    [Fact]
    public void The_downgrade_is_W5009_info_and_an_approximated_occurrence_naming_the_emboldening()
    {
        var run = new ResolverRun(TestOptions.WithFontsDirectory(FontsDirectory));

        run.Resolve(TextFixtures.SansFamily, bold: true);

        IReadOnlyList<ReportWarning> warnings = run.Warnings(TextWarnings.StyleFaceMissing);
        warnings.Count.ShouldBe(1);
        warnings[0].Severity.ShouldBe(WarningSeverity.Info);

        // `approximated` rather than `rendered`: the text IS drawn, and it is drawn with a
        // documented deviation, because a stroked outline is not the weight a type designer drew
        // (FS-09 §3). `unsupported` is for content that is present and not rendered, which this is
        // not.
        FeatureEntry? entry = run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated);
        entry.ShouldNotBeNull();
        entry.Detail.ShouldNotBeNull();
        entry.Detail.ShouldContain("emboldening its outlines (FS-06 §14.1)");

        // And no other status for the same id — a second entry would mean the engine had recorded
        // the same decision twice with two answers.
        run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Rendered).ShouldBeNull();
        run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Unsupported).ShouldBeNull();
    }

    [Fact]
    public void The_two_sizes_are_one_font_and_the_stroke_width_is_what_separates_them()
    {
        // The fixture's second bold cell is 24 pt beside the first's 11. FS-06 §1's key carries no
        // size, so both cells memoise to ONE resolution and FS-08 §3 gives them one fonts[] row and
        // one set of flags — which is what lets both FS-07 handoffs carry the flags per font. What
        // separates the two cells is the per-run stroke width, and that is FS-06 §14.1's
        // `sizePt / 32` applied by each back-end to the run's own size.
        var run = new ResolverRun(TestOptions.WithFontsDirectory(FontsDirectory));

        ResolvedFont eleven = run.Resolve(TextFixtures.SansFamily, bold: true);
        ResolvedFont twentyFour = run.Resolve(TextFixtures.SansFamily, bold: true);

        twentyFour.ShouldBeSameAs(eleven);
        twentyFour.IrFontId.ShouldBe(eleven.IrFontId);

        SyntheticStyleGeometry.BoldStrokeWidthPt(11.0).ShouldBe(0.34375);
        SyntheticStyleGeometry.BoldStrokeWidthPt(TextFixtures.SyntheticStyleSecondSizePt).ShouldBe(0.75);
    }
}

/// <summary>
/// <c>spec/fixtures/TXT/synthetic-oblique</c> — FS-06 §14.2 over §1's style downgrade, and the one
/// request that asks for both syntheses at once.
/// </summary>
public sealed class SyntheticObliqueFixtureTests
{
    private static string FontsDirectory =>
        TextRepoPaths.FixtureFile(TextFixtures.SyntheticOblique, TextFixtures.FontsDirectory);

    [Fact]
    public void The_regular_cell_is_the_control_here_too()
    {
        var run = new ResolverRun(TestOptions.WithFontsDirectory(FontsDirectory));

        ResolvedFont resolved = run.Resolve(TextFixtures.SansFamily);

        resolved.Synthetic.ShouldBe(SyntheticStyle.None);
        run.Warnings(TextWarnings.StyleFaceMissing).ShouldBeEmpty();
    }

    [Fact]
    public void The_italic_cell_resolves_the_upright_face_and_the_slant_is_synthesised()
    {
        var run = new ResolverRun(TestOptions.WithFontsDirectory(FontsDirectory));

        ResolvedFont resolved = run.Resolve(TextFixtures.SansFamily, italic: true);

        resolved.Source.ShouldBe(FontSource.UserDir);
        resolved.UsedFamily.ShouldBe(TextFixtures.SansFamily);
        resolved.UsedItalic.ShouldBeFalse();
        resolved.SubstitutionReason.ShouldBeNull();
        resolved.Synthetic.ShouldBe(SyntheticStyle.Oblique);

        FeatureEntry? entry = run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated);
        entry.ShouldNotBeNull();
        entry.Detail.ShouldNotBeNull();
        entry.Detail.ShouldContain("shearing its outlines (FS-06 §14.2)");
    }

    [Fact]
    public void The_bold_italic_cell_carries_both_flags_from_one_request()
    {
        // The case no single-attribute cell reaches, and the reason this fixture has a third one:
        // both back-ends apply the two syntheses in DIFFERENT places — the PDF front puts the shear
        // in the `Tm` and the weight in the text render mode, the raster front puts the shear in the
        // cached outline and the weight in the paint — so a front that applied one and dropped the
        // other would be invisible to a fixture that never asked for both.
        var run = new ResolverRun(TestOptions.WithFontsDirectory(FontsDirectory));

        ResolvedFont resolved = run.Resolve(TextFixtures.SansFamily, bold: true, italic: true);

        resolved.UsedBold.ShouldBeFalse();
        resolved.UsedItalic.ShouldBeFalse();
        resolved.Synthetic.ShouldBe(SyntheticStyle.Bold | SyntheticStyle.Oblique);

        FeatureEntry? entry = run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated);
        entry.ShouldNotBeNull();
        entry.Detail.ShouldNotBeNull();
        entry.Detail.ShouldContain("emboldening and shearing its outlines");
    }

    [Fact]
    public void The_fixture_pair_produces_three_distinguishable_details()
    {
        // What the two workbooks are worth together: a user reading the report can tell which of
        // the three syntheses happened. One detail for all three would satisfy every other
        // assertion here and tell them nothing.
        var run = new ResolverRun(TestOptions.WithFontsDirectory(FontsDirectory));

        run.Resolve(TextFixtures.SansFamily, bold: true);
        string bold = Detail(run);

        var second = new ResolverRun(TestOptions.WithFontsDirectory(FontsDirectory));
        second.Resolve(TextFixtures.SansFamily, italic: true);
        string oblique = Detail(second);

        var third = new ResolverRun(TestOptions.WithFontsDirectory(FontsDirectory));
        third.Resolve(TextFixtures.SansFamily, bold: true, italic: true);
        string both = Detail(third);

        new[] { bold, oblique, both }.Distinct(StringComparer.Ordinal).Count().ShouldBe(3);
    }

    private static string Detail(ResolverRun run)
    {
        FeatureEntry? entry = run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated);
        entry.ShouldNotBeNull();
        entry.Detail.ShouldNotBeNull();
        return entry.Detail;
    }
}
