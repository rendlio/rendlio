using Rendlio.Ir;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §14's flags across FS-06 §1's <c>IrFontId</c> assignment: the seam both FS-07 back-ends
/// read them through, and the one place a per-font flag can be lost.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this suite exists.</b> Ids are assigned per <em>used face</em> — one id for one
/// <c>(family, bold, italic, sha256)</c>, which is what lets two families that both fall back to
/// Carlito Regular be embedded once. A style downgrade sends <em>two different requests</em> to one
/// face: <c>Rendlio Fixture Sans</c> regular and <c>Rendlio Fixture Sans</c> bold both resolve to
/// the family's only face. Those two need different ink and would have shared an id, so the id has
/// to separate them — and §14's flags are what separates them.
/// </para>
/// <para>
/// Every other assertion in this project hands a back-end the flags directly and measures what it
/// draws with them. This one measures whether the engine ever produces a non-<c>None</c> flag at
/// the id a back-end will ask about, which is a different question and the one a whole page turns
/// on.
/// </para>
/// </remarks>
public sealed class SyntheticStyleFontIdentityTests
{
    private static string FontsDirectory =>
        TextRepoPaths.FixtureFile(TextFixtures.SyntheticBold, TextFixtures.FontsDirectory);

    [Fact]
    public void The_flags_survive_the_lookup_both_back_ends_reach_the_face_through()
    {
        // The end-to-end shape of a §14 page: the regular cell resolves first and takes an id, then
        // the bold cell resolves over the SAME face. Both back-ends then ask the resolver by id —
        // the raster front through IFontFaceSource.SyntheticStyleOf, the PDF front through the
        // subset FS-06 §11.6 builds off the same record — so a flag that is right on the returned
        // object and wrong at the id is a flag neither back-end will ever see.
        var run = new ResolverRun(TestOptions.WithFontsDirectory(FontsDirectory));

        ResolvedFont regular = run.Resolve(TextFixtures.SansFamily);
        ResolvedFont bold = run.Resolve(TextFixtures.SansFamily, bold: true);

        regular.Synthetic.ShouldBe(SyntheticStyle.None);
        bold.Synthetic.ShouldBe(SyntheticStyle.Bold);

        // The two draw differently, so they are two fonts as far as FS-07 is concerned, however
        // identical the bytes behind them are.
        bold.IrFontId.ShouldNotBe(
            regular.IrFontId,
            "a bold request over a Regular-only face is emboldened and the regular request is not, "
            + "so one id cannot carry both — FS-06 §14's flags are part of what makes a face id.");

        run.Resolver.GetFace(regular.IrFontId).Synthetic.ShouldBe(SyntheticStyle.None);
        run.Resolver.GetFace(bold.IrFontId).Synthetic.ShouldBe(SyntheticStyle.Bold);
    }

    [Fact]
    public void Two_families_that_land_on_one_face_and_synthesise_nothing_still_share_an_id()
    {
        // The other direction, and the reason the flags JOIN the identity rather than replace it:
        // a face is still embedded once per way it is drawn, so the sharing FS-06 §1's comment
        // promises — "two families that both fall back to Carlito Regular share an id and are
        // embedded once" — has to survive §14. Two families no source has both land on Carlito
        // Regular, neither synthesises anything, and they are one id exactly as before.
        //
        // They land there through step 5b rather than step 6 — neither family is in §3's table and
        // neither classifies, so both take the sans class, whose target is the same Carlito step 6
        // would have ended at (FS-06 §1). The face and the claim are unchanged; the step that hands
        // it over is not.
        var run = new ResolverRun(TestOptions.Default);

        ResolvedFont first = run.Resolve("Rendlio Absent Alpha");
        ResolvedFont second = run.Resolve("Rendlio Absent Beta");

        first.Source.ShouldBe(FontSource.FamilyClass);
        second.Source.ShouldBe(FontSource.FamilyClass);
        first.UsedFamily.ShouldBe(FontResolver.LastResortFamily);
        first.Synthetic.ShouldBe(SyntheticStyle.None);
        second.Synthetic.ShouldBe(SyntheticStyle.None);

        second.IrFontId.ShouldBe(
            first.IrFontId,
            "adding FS-06 §14's flags to the face identity must not split an id that nothing is "
            + "synthesised over — that would embed one face twice for no difference in ink.");
    }

    [Fact]
    public void All_three_of_the_oblique_fixtures_requests_are_told_apart()
    {
        // `spec/fixtures/TXT/synthetic-oblique`'s three cells over one face: upright, sheared, and
        // sheared-and-emboldened. Three ways of drawing one face is three ids, because the page has
        // to show three different things.
        string fonts = TextRepoPaths.FixtureFile(TextFixtures.SyntheticOblique, TextFixtures.FontsDirectory);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(fonts));

        ResolvedFont upright = run.Resolve(TextFixtures.SansFamily);
        ResolvedFont italic = run.Resolve(TextFixtures.SansFamily, italic: true);
        ResolvedFont boldItalic = run.Resolve(TextFixtures.SansFamily, bold: true, italic: true);

        new[] { upright.IrFontId, italic.IrFontId, boldItalic.IrFontId }.Distinct().Count().ShouldBe(3);

        run.Resolver.GetFace(upright.IrFontId).Synthetic.ShouldBe(SyntheticStyle.None);
        run.Resolver.GetFace(italic.IrFontId).Synthetic.ShouldBe(SyntheticStyle.Oblique);
        run.Resolver.GetFace(boldItalic.IrFontId).Synthetic
            .ShouldBe(SyntheticStyle.Bold | SyntheticStyle.Oblique);

        // And all three are the same face underneath — same bytes, same digest — which is what
        // makes "three ids" a statement about how they are drawn rather than about what was found.
        run.Report.Fonts.Substitutions.ShouldBeEmpty();
        italic.SourceSha256.ShouldBe(upright.SourceSha256);
        boldItalic.SourceSha256.ShouldBe(upright.SourceSha256);
    }
}
