using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.6's angled arm under a hostile ambient culture — the one input a library never gets to
/// choose.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="AlignmentCultureInvarianceTests"/> says why §8 needs the cover at all, and
/// <see cref="StackedCultureInvarianceTests"/> already carries §8.6's <em>stacked</em> column. What
/// neither reaches is the angled one, and step 5 changed what a miss there would cost. Before it,
/// these two goldens were <c>text</c> ops — a word, a pen and an advance each. They are now
/// <b>hundreds of thousands of bytes of path coordinates</b>: every glyph of every angled run,
/// through step 3's transform, serialized as decimal literals. That is the largest surface in
/// <c>LAY/</c> on which a <see cref="CultureInfo.CurrentCulture"/> read could write <c>12,34</c>
/// where the committed bytes say <c>12.34</c>, and no test in this project looked at it.
/// </para>
/// <para>
/// <b>Two hooks, and only one of them is the serializer's.</b> The turn itself is arithmetic —
/// <c>DegreeTrig</c>, <c>RotatedPlacement.Map</c> and the outline scale — so a culture cannot move a
/// coordinate; what it can move is how that coordinate is <em>written</em>, and the golden is the
/// only record of that. The second hook is <b>W3017</b>, whose message carries a <c>{count}</c>
/// hole: a number formatted into warning prose is the shape the six report-side culture tests in this
/// project were written for, and this is §8.6's own.
/// </para>
/// <para>
/// Real cultures rather than a hand-built <see cref="NumberFormatInfo"/>, for the reason
/// <c>PageSetupCultureInvarianceTests</c> gives: the ICU build on the Linux runner is not this box's
/// (row 3 of the platform checklist). Each run asserts that setting the culture did something, so a
/// tree that opted back in to <c>InvariantGlobalization</c> could not pass these vacuously.
/// </para>
/// </remarks>
public sealed class RotationCultureInvarianceTests
{
    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void Both_angled_fixtures_lay_out_to_their_committed_goldens_under_a_real_foreign_culture(string culture)
    {
        // The whole path — FS-01's parse of the committed bytes, §8.1 to §8.6, FS-06's shaping and
        // §13's outlines, step 5's turn, §12's layers and FS-08 §6's canonical serializer — under the
        // foreign culture, against the bytes committed from the invariant one.
        foreach (string fixture in RotationFixtures.All)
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
    public void The_section_8_6_report_says_the_same_thing_under_a_real_foreign_culture(string culture)
    {
        // W3017's template has a numeric hole, its severity is looked up by code, and the
        // F-LAY-rotation entry beside it carries a status and a list of A1 references — strings an
        // ordinal-vs-culture comparison could reorder. So the whole report, warnings then features,
        // in report order.
        LayoutEngineRunResult invariant = LayoutEngineRun.Layout(RotationFixtures.Rotation45);
        LayoutEngineRunResult foreign = InCulture(culture, () => LayoutEngineRun.Layout(RotationFixtures.Rotation45));

        ReportShape.Of(foreign.Report).ShouldBe(ReportShape.Of(invariant.Report), culture);

        // Not vacuous: the sheet really does owe the row whose count is the number at issue, and
        // tr-TR is in this list because it is the culture whose case mapping sends `I` to a dotless
        // `ı` — anything on this path that cased a code or a token under the ambient culture would
        // diverge there and nowhere else.
        foreign.Warning(Rendlio.Layout.LayoutWarnings.RotatedRunsOutlined).Message
            .ShouldBe("Rotated text emitted as outlines; not text-extractable; runs: 6");
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    public void The_turned_coordinates_the_comparison_covers_are_thousands_and_not_a_handful(string culture)
    {
        // The non-vacuity arm for the golden comparison above, and it is worth stating separately:
        // a byte comparison says "these documents are identical" without saying what was in them, so
        // a step 5 that had emitted nothing at all would pass it twice over. Both fixtures are read
        // for the numbers actually written — how many `fillPath` ops the page carries and how many
        // coordinates they name — and the answer is asserted to be the same under the foreign
        // culture as under the invariant one.
        foreach (string fixture in RotationFixtures.All)
        {
            (int Paths, int Coordinates) invariant = Turned(LayoutEngineRun.Layout(fixture).Result.Ir);
            (int Paths, int Coordinates) foreign = InCulture(culture, () => Turned(LayoutEngineRun.Layout(fixture).Result.Ir));

            foreign.ShouldBe(invariant, $"{fixture} under {culture}");
            foreign.Paths.ShouldBeGreaterThan(0, fixture);
            foreign.Coordinates.ShouldBeGreaterThan(1_000, fixture);
        }
    }

    /// <summary>How much turned ink a document carries: its paths, and the coordinates they name.</summary>
    /// <param name="ir">The laid-out document.</param>
    /// <returns>The two counts.</returns>
    private static (int Paths, int Coordinates) Turned(DocumentIr ir)
    {
        int paths = 0;
        int coordinates = 0;

        foreach (IrPage page in ir.Pages)
        {
            foreach (IrFillPathOp op in page.Ops.OfType<IrFillPathOp>())
            {
                paths++;
                foreach (IrPathSeg segment in op.Path)
                {
                    coordinates += segment.Args.Length;
                }
            }
        }

        return (paths, coordinates);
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
