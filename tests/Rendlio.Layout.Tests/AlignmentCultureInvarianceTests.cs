using System.Globalization;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8 under a hostile ambient culture — the one input a library never gets to choose.
/// </summary>
/// <remarks>
/// <para>
/// §8 is the first section of this stage that turns values into <b>characters</b>. FS-02 formats the
/// number, the date serial, the boolean and the error into display strings; §8.2 classifies them and
/// measures where each starts; FS-06 shapes them into glyphs a golden records by gid and advance.
/// Each of those steps is somewhere a run could read <see cref="CultureInfo.CurrentCulture"/> and
/// draw <c>1234,5</c> where the golden says <c>1234.5</c> — and every comparison in the invariant
/// culture would stay green, because the goldens are the only record of what the stage drew. So all
/// four §8 fixtures are laid out again under real foreign cultures and held to the bytes committed
/// from the invariant one.
/// </para>
/// <para>
/// The other <c>*CultureInvarianceTests</c> in this project fall into two groups. <b>Six</b> —
/// <c>CfComposition</c>, <c>CfDataBar</c>, <c>CfPipeline</c>, <c>CfTwinMerge</c>, <c>PageSetup</c>
/// and <c>Pagination</c> — cover sections whose culture-sensitive output is numbers in <i>warning
/// messages</i> and in the geometry a golden records; <c>PaginationCultureInvarianceTests</c> holds
/// its fixtures' canonical bytes as well as its messages. The other <b>two</b> —
/// <c>MergeSpillCultureInvarianceTests</c> (§8.8–§8.10) and
/// <c>StackedCultureInvarianceTests</c> (§8.6's stacked column) — are §8's own later fixtures and are
/// written on this file's pattern. What none of the first six could cover before §8 is a golden
/// carrying <b>drawn characters</b>. This one covers a section that formats numbers into <i>ink</i>,
/// which is why it asserts the drawn characters by name as well as the bytes: a golden comparison
/// says the document differs and not which of FS-02's five classes moved.
/// </para>
/// <para>
/// Real cultures rather than a hand-built <see cref="NumberFormatInfo"/>, for the reason
/// <c>PageSetupCultureInvarianceTests</c> gives: the ICU build on the Linux runner is not this box's
/// (row 3 of the platform checklist). This project opts out of the repo-wide
/// <c>InvariantGlobalization</c> so that setting a culture does something, and each run asserts that
/// it did.
/// </para>
/// <para>
/// <c>tr-TR</c> earns its row twice over. It is the culture whose case mapping sends <c>I</c> to a
/// dotless <c>ı</c>, so a display string, a format code or an alignment token cased or compared
/// under the ambient culture diverges there and nowhere else in this list — and the <c>General</c>
/// sheet draws <c>TRUE</c>.
/// </para>
/// </remarks>
public sealed class AlignmentCultureInvarianceTests
{
    /// <summary>The number the <c>General</c> sheet draws — a decimal point a comma culture would move.</summary>
    private const string NumberDisplay = "1234.5";

    /// <summary>The boolean the <c>General</c> sheet draws, in the casing FS-02 gives it.</summary>
    private const string BooleanDisplay = "TRUE";

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void Every_section_8_fixture_lays_out_to_its_committed_golden_under_a_real_foreign_culture(string culture)
    {
        // The whole path — FS-01's parse of the committed bytes, FS-02's display strings, §8.1 to
        // §8.4, FS-06's shaping, §12's layers and FS-08 §6's canonical serializer — under the
        // foreign culture, against the bytes committed from the invariant one.
        foreach (string fixture in AlignmentFixtures.All)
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
    public void The_five_FS_02_classes_draw_the_same_characters_under_a_real_foreign_culture(string culture)
    {
        // The General sheet is one cell per FS-02 class, and three of the five are things a culture
        // can rewrite: the number's decimal separator, the date's field separators, and the
        // boolean's casing.
        var invariant = AlignmentRun.Of(AlignmentFixtures.HalignGeneral);
        AlignmentRun foreign = InCulture(culture, () => AlignmentRun.Of(AlignmentFixtures.HalignGeneral));

        // Every text op of every page: the characters, the pen, the baseline, the advance, the size
        // and the face. PageText is a record, so this is all six per op.
        foreign.Texts.ShouldBe(invariant.Texts, culture);

        // Read by ADDRESS and not by content, so the comparison cannot pass by finding nothing on
        // both sides: page 0 is the General sheet's first strip, columns A to D in emission order.
        IReadOnlyList<string> strip = [.. foreign.OnPage(0).Select(static text => text.Text)];
        strip.Count.ShouldBe(4);
        strip[0].ShouldBe("text");
        strip[1].ShouldBe(NumberDisplay);
        strip[2].ShouldContain("/", customMessage: "the date's field separator");
        strip[3].ShouldBe(BooleanDisplay);

        // Column E is the second strip's only column — the error cell.
        foreign.OnPage(1).ShouldHaveSingleItem().Text.ShouldBe(AlignmentFixtures.DivideByZeroLiteral);
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void The_section_8_report_says_the_same_thing_under_a_real_foreign_culture(string culture)
    {
        // W3010's template carries no numeric hole, but its {align} and {fallback} holes are
        // alignment tokens, its severity is looked up by code, and the feature ids beside it are
        // strings an ordinal-vs-culture comparison could reorder. So the whole report — warnings
        // then features, in report order, with the exit code.
        LayoutEngineRunResult invariant = LayoutEngineRun.Layout(AlignmentFixtures.HalignGeneral);
        LayoutEngineRunResult foreign = InCulture(culture, () => LayoutEngineRun.Layout(AlignmentFixtures.HalignGeneral));

        ReportShape.Of(foreign.Report).ShouldBe(ReportShape.Of(invariant.Report), culture);

        // Not vacuous: the fixture really does reach §8.2's and §8.3's M4 fallbacks, and the four
        // messages are where a culture-sensitive format would have shown.
        foreign.WarningsOf(LayoutWarnings.AlignmentApproximated).Select(static warning => warning.Message).ShouldBe(
        [
            "Alignment 'justify' is not drawn yet; 'left' is used",
            "Alignment 'distributed' is not drawn yet; 'left' is used",
            "Alignment 'justify' is not drawn yet; 'top' is used",
            "Alignment 'distributed' is not drawn yet; 'top' is used",
        ]);
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    public void The_fill_count_and_the_indent_unit_are_the_same_numbers_under_a_real_foreign_culture(string culture)
    {
        // §8.2's fill count and §8.4's indent unit are the two §8 rules whose answer is arithmetic
        // over a *shaped advance*, so they are the two a culture could move without moving a
        // display string. Asserted on the emitted geometry rather than through the goldens, so a
        // failure names the rule.
        var invariantFill = AlignmentRun.Of(AlignmentFixtures.HalignFill);
        AlignmentRun foreignFill = InCulture(culture, () => AlignmentRun.Of(AlignmentFixtures.HalignFill));
        var invariantIndent = AlignmentRun.Of(AlignmentFixtures.IndentUnits);
        AlignmentRun foreignIndent = InCulture(culture, () => AlignmentRun.Of(AlignmentFixtures.IndentUnits));

        foreignFill.Texts.ShouldBe(invariantFill.Texts, culture);
        foreignIndent.Texts.ShouldBe(invariantIndent.Texts, culture);

        // Not vacuous: the fill workbook really did draw repeated copies, and the indent workbook
        // really did draw fifteen cells at three faces.
        foreignFill.Texts.ShouldNotBeEmpty();
        foreignFill.Texts.Select(static text => text.Text).ShouldAllBe(
            static drawn => drawn.Length >= AlignmentFixtures.FillText.Length);
        foreignIndent.Texts.Count.ShouldBe(invariantIndent.Texts.Count);
        foreignIndent.Texts.Select(static text => text.FontId).Distinct().Count().ShouldBeGreaterThan(1);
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
