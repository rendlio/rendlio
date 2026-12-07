using System.Globalization;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.8–§8.10's two fixtures under a hostile ambient culture — the one input a library never
/// gets to choose.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="AlignmentCultureInvarianceTests"/> covers §8.1–§8.4's four workbooks and says why the
/// section needs the cover at all: §8 is where values become <b>characters</b>, and a run that read
/// <see cref="CultureInfo.CurrentCulture"/> anywhere on that path would draw <c>1234,5</c> where the
/// golden says <c>1234.5</c> while every comparison in the invariant culture stayed green. §8.8 and
/// §8.9 add two workbooks to that path and neither was under it: <c>LAY/spill</c>'s
/// <c>Directions</c> row 7 is a fifteen-digit <b>number</b> that §8.8's first precondition excludes,
/// and whose formatted width then decides which arm of §8.1 it takes — since RE-1368 the hinting
/// budget's rather than FS-02 §17 rule 4's, which is a threshold a moved separator could cross — and
/// <c>LAY/merged-layout</c> stores a number in a non-anchor member §8.9 must ignore. A group
/// separator that moved would move the first decision and nothing would say so.
/// </para>
/// <para>
/// The two sections' own new outputs are on the same hook. <b>W3013</b>'s message carries a range
/// reference, its severity is looked up by code, and <c>F-LAY-spill</c>/<c>F-LAY-merge</c> sit in a
/// report beside entries an ordinal-versus-culture comparison could reorder — so the report is
/// compared as a whole and not only the goldens.
/// </para>
/// <para>
/// Real cultures rather than a hand-built <see cref="NumberFormatInfo"/>, for the reason
/// <c>PageSetupCultureInvarianceTests</c> gives: the ICU build on the Linux runner is not this box's.
/// Each run asserts that setting the culture did something, so a tree that opted back in to
/// <c>InvariantGlobalization</c> could not pass these vacuously.
/// </para>
/// </remarks>
public sealed class MergeSpillCultureInvarianceTests
{
    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void Both_fixtures_lay_out_to_their_committed_goldens_under_a_real_foreign_culture(string culture)
    {
        // The whole path — FS-01's parse of the committed bytes, FS-02's display strings, §8.1 to
        // §8.10, FS-06's shaping, §12's layers and FS-08 §6's canonical serializer — under the
        // foreign culture, against the bytes committed from the invariant one.
        foreach (string fixture in MergeSpillFixtures.All)
        {
            byte[] golden = File.ReadAllBytes(LayoutEngineRun.GoldenPath(fixture));
            byte[] foreign = InCulture(culture, () => LayoutEngineRun.Layout(fixture).Canonical);

            foreign.ShouldBe(golden, $"{fixture} under {culture}");
        }
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void The_drawn_characters_and_the_wrappers_are_the_same_under_a_real_foreign_culture(string culture)
    {
        // A golden comparison says the document differs and not which rule moved. These two say it
        // in §8.8's own terms: the characters and pens of every text op, and every §8.10 wrapper —
        // which is the rect §8.8 step 3 and §8.9's slice clip decide between them.
        foreach (string fixture in MergeSpillFixtures.All)
        {
            var invariant = MergeSpillRun.Of(fixture);
            MergeSpillRun foreign = InCulture(culture, () => MergeSpillRun.Of(fixture));

            foreign.Texts.ShouldBe(invariant.Texts, $"{fixture} under {culture}");
            foreign.Clips.ShouldBe(invariant.Clips, $"{fixture} under {culture}");
        }
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void The_number_section_8_8_refuses_is_drawn_the_same_way_in_every_culture(string culture)
    {
        // Not vacuous, and the reason this file exists: `Directions` row 7 holds a fifteen-digit
        // number whose FORMATTED width is what §8.8's first precondition is decided against — "never
        // numbers/dates — §8.1 hash rule". A group separator that a culture moved would change that
        // width, and with it which arm of §8.1 the cell takes.
        //
        // Since RE-1368 that arm is §8.1's hinting budget rather than FS-02 §17 rule 4: the display
        // is 4.978 pt over a 53.25 pt box across eleven advances, inside a budget of 8.25 pt, so the
        // digits are drawn and W3022 is raised. Which makes the culture question sharper rather than
        // softer — the budget is a *threshold*, and a separator that widened the display would push
        // it past one, so this asserts the characters and the warning together.
        MergeSpillRun foreign = InCulture(culture, () => MergeSpillRun.Of(MergeSpillFixtures.Spill));

        PageText drawn = foreign.Texts
            .Where(static text => text.Text.Contains("E+", StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
        drawn.Page.ShouldBe(0);
        drawn.Text.ShouldBe("1.23457E+14");
        foreign.Texts.ShouldAllBe(static text => !text.Text.Contains('#'));

        foreign.Run.LayoutWarnings.ShouldHaveSingleItem()
            .Code.ShouldBe(LayoutWarnings.NumericDrawnInsideHintingBudget);

        // And no cell of either workbook drew a decimal comma where the invariant run drew a point:
        // the merged-layout workbook's ignored non-anchor number is the one digit sequence in it.
        InCulture(culture, () => MergeSpillRun.Of(MergeSpillFixtures.MergedLayout))
            .Texts.ShouldAllBe(text => !text.Text.Contains("42", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void The_two_sections_report_the_same_thing_under_a_real_foreign_culture(string culture)
    {
        // W3013's template carries a range reference rather than a number, its severity is looked up
        // by code, and the two feature ids beside it are strings an ordinal-versus-culture comparison
        // could reorder. So the whole report — warnings then features, in report order, with the exit
        // code — for the workbook that raises the warning.
        LayoutEngineRunResult invariant = LayoutEngineRun.Layout(MergeSpillFixtures.MergedLayout);
        LayoutEngineRunResult foreign = InCulture(culture, () => LayoutEngineRun.Layout(MergeSpillFixtures.MergedLayout));

        ReportShape.Of(foreign.Report).ShouldBe(ReportShape.Of(invariant.Report), culture);

        // Not vacuous: the run really did raise W3013 and record both of the sections' feature ids.
        foreign.Warning(LayoutWarnings.MergeCrossesPageBreak).Message
            .ShouldBe("Merged range G1:I1 crosses a page break; drawn clipped per page");
        foreign.Feature(Features.F_LAY_Merge, FeatureStatus.Rendered).Count.ShouldBe(5);
        InCulture(culture, () => LayoutEngineRun.Layout(MergeSpillFixtures.Spill))
            .Feature(Features.F_LAY_Spill, FeatureStatus.Rendered).Count.ShouldBe(9);
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void Section_8_1s_rescue_spells_both_its_widths_with_a_point_under_a_real_foreign_culture(string culture)
    {
        // `Directions!A7` is the one cell in either workbook that §8.1's hinting budget rescues, and
        // W3022 is the only warning this module raises whose message holes are **numbers** rather
        // than a reference or a name. `CellContentLayout.Points` is the single expression standing
        // between them and the ambient culture, and its own remarks cite "this module's
        // culture-invariance suites" as what forbids a comma there — so this is the assertion that
        // sentence rests on, and until RE-1368 nothing read the message at all. Every other
        // assertion on this record, here and in `SpillFixtureTests`, stops at the code, the severity
        // and the location, and a de-DE run reproduces all three exactly while reporting
        // "58,228 pt in a 53,25 pt inner box" — measured, by flipping `Points` to the ambient
        // culture: this theory reddens on all three locales and nothing else in the file moves.
        //
        // The whole report rather than the message alone, for the reason the test above gives: the
        // feature id beside it and the entry order are equally culture-comparable.
        LayoutEngineRunResult invariant = LayoutEngineRun.Layout(MergeSpillFixtures.Spill);
        LayoutEngineRunResult foreign = InCulture(culture, () => LayoutEngineRun.Layout(MergeSpillFixtures.Spill));

        ReportShape.Of(foreign.Report).ShouldBe(ReportShape.Of(invariant.Report), culture);

        // Not vacuous: the run really did take the budget arm rather than FS-02 §17 rule 4, and both
        // widths are spelled with a point in all three locales — every one of which writes the
        // decimal separator `InCulture` above has just proved is a comma.
        ReportWarning rescue = foreign.Warning(LayoutWarnings.NumericDrawnInsideHintingBudget);
        rescue.Message.ShouldBe(
            "Numeric cell A7 measures 58.228 pt in a 53.25 pt inner box; drawn clipped inside the "
            + "hinting budget rather than hashed (OPEN-57)",
            customMessage: culture);
        rescue.Location!.Sheet.ShouldBe(MergeSpillFixtures.SheetNames(MergeSpillFixtures.Spill)[0]);
        foreign.Feature(Features.F_NUM_HashFill, FeatureStatus.Approximated).Count.ShouldBe(1);
    }

    /// <summary>Runs <paramref name="body"/> under a real named culture, then restores the previous one.</summary>
    /// <typeparam name="T">What the body produces.</typeparam>
    /// <param name="culture">The culture name.</param>
    /// <param name="body">The work to do under it.</param>
    /// <returns>What the body produced.</returns>
    private static T InCulture<T>(string culture, Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // Under InvariantGlobalization setting the culture does nothing at all, and a test that
            // then compares two identical runs passes forever. All three locales separate fractions
            // with a comma.
            1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5", customMessage: culture);

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
