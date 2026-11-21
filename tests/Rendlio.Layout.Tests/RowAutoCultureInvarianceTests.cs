using System.Globalization;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §3.2 under a hostile ambient culture — the one input a library never gets to choose.
/// </summary>
/// <remarks>
/// <para>
/// <b>§3.2 is the first thing in this module to put FS-02 on the path to a page <em>count</em>.</b>
/// Until it landed, the culture reached the document through §8's characters alone and a group
/// separator that moved changed what was drawn. Now a display string decides a line count, a line
/// count decides a row height, and a row height decides where §6.3 splits — so a run that read
/// <see cref="CultureInfo.CurrentCulture"/> anywhere on that path could paginate one workbook two
/// ways on two machines, which is the failure FS-00 §3 R4 is written against.
/// </para>
/// <para>
/// The culture that reaches FS-02 is <c>RenderOptions.Culture</c>, taken from the run's options and
/// snapshotted by <c>CellDisplayFormatter</c>; the ambient one is supposed to reach nothing. This is
/// the assertion that it does not.
/// </para>
/// <para>
/// Real cultures rather than a hand-built <see cref="NumberFormatInfo"/>, for the reason
/// <see cref="MergeSpillCultureInvarianceTests"/> gives: the ICU build on the Linux runner is not
/// this box's. Each run asserts that setting the culture did something, so a tree that opted back in
/// to <c>InvariantGlobalization</c> could not pass these vacuously.
/// </para>
/// </remarks>
public sealed class RowAutoCultureInvarianceTests
{
    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void The_row_heights_and_the_page_counts_are_the_same_under_a_real_foreign_culture(string culture)
    {
        // The grids §3.2 produced for all three sheets, compared as records — index, height, hidden
        // and AutoGrown together — plus the page count of the sheet whose second page exists only
        // because §3.2 grew its rows.
        foreach (string sheet in RowAutoFixtures.SheetNames)
        {
            SheetPages invariant = Paginate(sheet);
            SheetPages foreign = InCulture(culture, () => Paginate(sheet));

            foreign.Areas.Single().Grid.Rows.ShouldBe(invariant.Areas.Single().Grid.Rows, $"{sheet} under {culture}");
            foreign.PageCount.ShouldBe(invariant.PageCount, $"{sheet} under {culture}");
        }
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void The_whole_document_serializes_alike_under_a_real_foreign_culture(string culture)
    {
        // The whole path in one comparison — FS-01's parse of the committed bytes, FS-02's display
        // strings, §3.2's measurement, §4–§6, §8's cell pass, FS-06's shaping, §12's layers and
        // FS-08 §6's canonical serializer. A fixture with no golden still has this: two runs of one
        // workbook, one of them under a culture that separates fractions with a comma.
        byte[] invariant = LayoutEngineRun.Layout(RowAutoFixtures.RowAutoMetrics).Canonical;
        byte[] foreign = InCulture(culture, () => LayoutEngineRun.Layout(RowAutoFixtures.RowAutoMetrics).Canonical);

        foreign.ShouldBe(invariant, culture);
    }

    private static SheetPages Paginate(string sheet) =>
        LayoutEngineRun.Paginate(LayoutFixtureRun.Read(RowAutoFixtures.RowAutoMetrics), sheet);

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
