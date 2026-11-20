using System.Globalization;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.6's stacked paragraph and FS-06 §8's decorations under a hostile ambient culture — the
/// one input a library never gets to choose.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="AlignmentCultureInvarianceTests"/> says why §8 needs the cover at all: it is where
/// values become <b>characters</b>, and a run that read <see cref="CultureInfo.CurrentCulture"/>
/// anywhere on that path would draw <c>1234,5</c> where the golden says <c>1234.5</c> while every
/// comparison in the invariant culture stayed green. <c>LAY/rotation-stacked</c> adds a workbook to
/// that path and two hooks that no other §8 fixture has.
/// </para>
/// <para>
/// <b>A Unicode segmentation, and this is the only §8 path that runs one over a cell's own text.</b>
/// §8.6 divides a stacked cell into grapheme clusters (UAX #29) and the fixture's <c>D1</c> is
/// <c>e</c> + U+0301 + <c>x</c> — three code units, two clusters. Segmentation is defined over
/// codepoint properties and not over a locale, so this must be the same division in every culture;
/// what makes it worth asserting is that the answer is a <em>count</em>, and a cluster count moves
/// a row height (§3.2 step 3) and so a page count. <c>tr-TR</c> earns its row here for the same
/// reason it does next door: it is the culture whose case mapping sends <c>I</c> to a dotless
/// <c>ı</c>, so anything on this path that cased or compared a string under the ambient culture
/// diverges there and nowhere else in this list.
/// </para>
/// <para>
/// <b>The generator, which no other culture test covers.</b> <see cref="StackedFixtures"/> writes
/// column widths, row heights and font sizes into the workbook's own XML as decimal literals, and
/// <c>StackedFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces</c> holds the
/// committed file to it — in the invariant culture only. A generator that formatted one of those
/// numbers under the ambient culture would keep that test green on CI and silently write
/// <c>20,7109375</c> for anyone regenerating the fixture on a comma box, which is a workbook Excel
/// would refuse and a golden nobody could reproduce.
/// </para>
/// <para>
/// Real cultures rather than a hand-built <see cref="NumberFormatInfo"/>, for the reason
/// <c>PageSetupCultureInvarianceTests</c> gives: the ICU build on the Linux runner is not this
/// box's. Each run asserts that setting the culture did something, so a tree that opted back in to
/// <c>InvariantGlobalization</c> could not pass these vacuously.
/// </para>
/// </remarks>
public sealed class StackedCultureInvarianceTests
{
    /// <summary>The letter-plus-mark cluster of the fixture's segmentation cell.</summary>
    /// <remarks>
    /// The first of <see cref="StackedFixtures.Combining"/>'s two clusters, taken from the generator
    /// rather than spelled again, so this file and the workbook cannot disagree about the cell.
    /// </remarks>
    private static string LetterAndMark => StackedFixtures.Combining[..2];

    /// <summary>The combining mark alone — what a division on code units would have drawn.</summary>
    private static string MarkAlone => StackedFixtures.Combining[1..2];

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void The_stacked_fixture_lays_out_to_its_committed_golden_under_a_real_foreign_culture(string culture)
    {
        // The whole path — FS-01's parse of the committed bytes, FS-02's display strings, §8.1 to
        // §8.6, FS-06 §9's segmentation and shaping, FS-06 §8's rules, §12's layers and FS-08 §6's
        // canonical serializer — under the foreign culture, against the bytes committed from the
        // invariant one.
        foreach (string fixture in StackedFixtures.All)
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
    public void The_generator_writes_the_committed_workbook_under_a_real_foreign_culture(string culture)
    {
        // The hook the goldens cannot reach: the fixture's own bytes. Held to the committed file
        // rather than to a second invariant run, so this is the same claim
        // `StackedFixtureRegeneration` makes and not a weaker one.
        foreach (string fixture in StackedFixtures.All)
        {
            byte[] committed = File.ReadAllBytes(RepoPaths.FixtureFile(fixture, "input.xlsx"));
            byte[] foreign = InCulture(culture, () => StackedFixtures.Workbook(fixture));

            foreign.ShouldBe(committed, $"{fixture} under {culture}");
        }
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void The_clusters_and_their_rules_are_the_same_under_a_real_foreign_culture(string culture)
    {
        // A golden comparison says the document differs and not which rule moved. This says it in
        // §8.6's own terms — every drawn cluster with its pen, baseline and size, and every FS-06 §8
        // rect with its rectangle — in paint order, which is where §8's "after the corresponding
        // TextRun" lives.
        List<string> invariant = Drawn(LayoutEngineRun.Layout(StackedFixtures.RotationStacked));
        List<string> foreign =
            InCulture(culture, () => Drawn(LayoutEngineRun.Layout(StackedFixtures.RotationStacked)));

        foreign.ShouldBe(invariant, culture);
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void The_combining_marks_cell_is_two_clusters_under_a_real_foreign_culture(string culture)
    {
        // Not vacuous, and the claim this file exists for: UAX #29's division of `e` + U+0301 + `x`
        // is two clusters in every locale, and the count is what §8.6 stacks and what §3.2 would
        // grow a row to. A division that had fallen back to code units would draw three ops here,
        // and the same number of ops everywhere else in the workbook — so the whole-document
        // comparisons above would name the document and this names the cell.
        IReadOnlyList<IrTextOp> ops =
            InCulture(culture, () => Text(LayoutEngineRun.Layout(StackedFixtures.RotationStacked)));

        // Located by the cluster itself, which is unique in the workbook: every other stacked cell
        // holds `Text`, whose four clusters are one code unit each. The mark ALONE is what a
        // code-unit division would have drawn, and it appears nowhere.
        int at = ops.Select(static op => op.Unicode).ToList().IndexOf(LetterAndMark);
        at.ShouldBeGreaterThan(-1, $"the letter-and-mark cluster, under {culture}");
        ops.Select(static op => op.Unicode).Count(name => string.Equals(name, LetterAndMark, StringComparison.Ordinal))
            .ShouldBe(1, culture);
        ops.ShouldAllBe(op => op.Unicode != MarkAlone);

        // Two clusters, in text order, and the second is `x` — so the cell drew exactly the two the
        // segmentation owes and did not lose the tail.
        IrTextOp letter = ops[at];
        IrTextOp tail = ops[at + 1];
        (letter.Unicode + tail.Unicode).ShouldBe(StackedFixtures.Combining, culture);

        // And they really are stacked rather than side by side: one column, descending baselines.
        tail.YBaselinePt.ShouldBeGreaterThan(letter.YBaselinePt);
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void The_report_says_the_same_thing_under_a_real_foreign_culture(string culture)
    {
        // §8.6's own entry carries a `detail` string for a rich-text stack, the two FS-06 §8 ids sit
        // in a report beside entries an ordinal-versus-culture comparison could reorder, and every
        // occurrence carries a sheet name and an A1 reference. So the whole report — warnings then
        // features, in report order, with the exit code.
        LayoutEngineRunResult invariant = LayoutEngineRun.Layout(StackedFixtures.RotationStacked);
        LayoutEngineRunResult foreign =
            InCulture(culture, () => LayoutEngineRun.Layout(StackedFixtures.RotationStacked));

        ReportShape.Of(foreign.Report).ShouldBe(ReportShape.Of(invariant.Report), culture);

        // Not vacuous: the run really did record §8.6's id and both of FS-06 §8's.
        foreign.Feature(Features.F_LAY_Stacked, FeatureStatus.Rendered).Count.ShouldBe(8);
        foreign.Feature(Features.F_TXT_Underline, FeatureStatus.Rendered).Count.ShouldBe(4);
        foreign.Feature(Features.F_TXT_Strike, FeatureStatus.Rendered).Count.ShouldBe(1);
    }

    /// <summary>
    /// Every drawn op of every page, as a line of text — the projection a failure is read off.
    /// </summary>
    /// <param name="run">The conversion.</param>
    /// <returns>One line per op, in page and paint order.</returns>
    /// <remarks>
    /// Strings rather than the records themselves, because <see cref="IrTextOp"/> holds its glyphs
    /// in an <see cref="IReadOnlyList{T}"/> and a record's generated equality compares that member by
    /// reference — two runs' ops are never equal and the comparison would pass on nothing. Every
    /// number is written with <see cref="CultureInfo.InvariantCulture"/>, so the projection itself
    /// cannot be what differs.
    /// </remarks>
    private static List<string> Drawn(LayoutEngineRunResult run)
    {
        List<string> lines = [];
        IReadOnlyList<IrPage> pages = run.Result.Ir.Pages;
        for (int page = 0; page < pages.Count; page++)
        {
            foreach (IrOp op in pages[page].Ops)
            {
                switch (op)
                {
                    case IrTextOp text:
                        lines.Add(string.Create(
                            CultureInfo.InvariantCulture,
                            $"{page} text {text.Unicode} {text.FontId} {text.SizePt:R} {text.XPt:R} {text.YBaselinePt:R} {text.Rgba:X8} {Advance(text):R}"));
                        break;

                    case IrFillRectOp rect:
                        lines.Add(string.Create(
                            CultureInfo.InvariantCulture,
                            $"{page} rect {rect.Rect.X:R} {rect.Rect.Y:R} {rect.Rect.W:R} {rect.Rect.H:R} {rect.Rgba:X8}"));
                        break;

                    default:
                        lines.Add(string.Create(CultureInfo.InvariantCulture, $"{page} {op.Op}"));
                        break;
                }
            }
        }

        return lines;
    }

    /// <summary>Every <c>text</c> op of every page, in page and paint order.</summary>
    /// <param name="run">The conversion.</param>
    /// <returns>The ops.</returns>
    /// <remarks>
    /// Flat and in order, so a cell can be found by the characters it drew and its neighbours read
    /// off the positions beside it — which is what makes an assertion about one cell survive the
    /// fixture gaining another.
    /// </remarks>
    private static IReadOnlyList<IrTextOp> Text(LayoutEngineRunResult run) =>
    [
        .. run.Result.Ir.Pages.SelectMany(static page => page.Ops).OfType<IrTextOp>(),
    ];

    /// <summary>One run's shaped advance, summed off its glyphs.</summary>
    private static double Advance(IrTextOp op) => op.Glyphs.Sum(static glyph => glyph.AdvPt);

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
