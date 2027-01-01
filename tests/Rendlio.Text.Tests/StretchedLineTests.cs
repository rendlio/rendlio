using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Text.Tests;

/// <summary>
/// What FS-03 §8.2 and §8.6 do to text that is shaped: a justified line gets wider gaps, its words are underlined one by one,
/// and the letters of a stack are of several runs and move into columns.
/// </summary>
public sealed class StretchedLineTests
{
    private const double Exact = 1e-9;

    [Theory]
    [InlineData("  one two  ", 3, 2)]
    [InlineData("one  two   three", 2, 2)]
    [InlineData("one", 0, 0)]
    [InlineData("   ", 1, 0)]
    [InlineData("one\u00A0two three", 1, 1)] // A blank that keeps its words together is no gap.
    public void The_gaps_of_a_line_are_counted_with_and_without_the_one_at_its_end(string text, int all, int inside)
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine line = run.ShapeText(text);

        line.GapCount(atTheEnd: true).ShouldBe(all);
        line.GapCount(atTheEnd: false).ShouldBe(inside);
    }

    [Theory]
    [InlineData(false, 3)]
    [InlineData(true, 4)]
    public void Wider_gaps_move_what_follows_and_leave_the_letters_as_they_are(bool atTheEnd, int widened)
    {
        using var run = new ShaperRun(TestOptions.Default);
        ShapedLine line = run.Shape(ShapedRuns.Of("  one tw"), ShapedRuns.Of("o three  ", bold: true));

        ShapedLine wide = line.WithWiderGaps(2.5, atTheEnd);

        wide.AdvancePt.ShouldBe(line.AdvancePt + (2.5 * widened), Exact);
        wide.RunAdvancesPt[0].ShouldBe(line.RunAdvancesPt[0] + 5.0, Exact, "two gaps stand in the first run");
        wide.RunAdvancesPt.Sum().ShouldBe(wide.AdvancePt, Exact);
        wide.Ops[0].XPt.ShouldBe(line.Ops[0].XPt, Exact);
        wide.Ops[1].XPt.ShouldBe(line.Ops[1].XPt + 5.0, Exact, "the second run begins behind them");
        double[] gained =
        [
            .. wide.Ops.SelectMany(static op => op.Glyphs).Zip(
                line.Ops.SelectMany(static op => op.Glyphs),
                static (after, before) => after.AdvPt - before.AdvPt),
        ];
        gained.Count(static pt => pt > 0.0).ShouldBe(widened);
        gained.ShouldAllBe(static pt => pt == 0.0 || Math.Abs(pt - 2.5) < Exact);
        wide.Ops.Select(static op => op.Unicode).ShouldBe(line.Ops.Select(static op => op.Unicode));
    }

    [Theory]
    [InlineData("a ", " b c", 2, 0)] // Excel: a, then all the room, then "b c" as close as ever.
    [InlineData("a b ", " c d", 2, 0)]
    [InlineData("a", "  b c", 1, 1)]
    [InlineData("a  ", "b c", 1, 1)]
    public void A_gap_over_the_seam_of_two_runs_takes_the_share_of_the_last_one_too(string one, string two, int atTheSeam, int last)
    {
        using var run = new ShaperRun(TestOptions.Default);
        ShapedLine line = run.Shape(ShapedRuns.Of(one), ShapedRuns.Of(two, bold: true));

        ShapedLine wide = line.WithWiderGaps(4.0, atTheEnd: false);

        // The place of the letter behind the seam, and of the last one, against the letter before each.
        wide.AdvancePt.ShouldBe(line.AdvancePt + (4.0 * line.GapCount(atTheEnd: false)), Exact);
        double[] moved = [.. Letters(wide).Zip(Letters(line), static (after, before) => after - before)];
        (moved[^2] - moved[^3]).ShouldBe(4.0 * atTheSeam, Exact);
        (moved[^1] - moved[^2]).ShouldBe(4.0 * last, Exact);

        static IEnumerable<double> Letters(ShapedLine of)
        {
            foreach (IrTextOp op in of.Ops)
            {
                double x = op.XPt;
                for (int at = 0; at < op.Unicode.Length; at++)
                {
                    if (op.Unicode[at] != ' ')
                    {
                        yield return x;
                    }

                    x += op.Glyphs[at].AdvPt;
                }
            }
        }
    }

    [Fact]
    public void A_line_that_has_nothing_to_stretch_stays_the_same()
    {
        using var run = new ShaperRun(TestOptions.Default);
        ShapedLine word = run.ShapeText("word  ");

        word.WithWiderGaps(3.0, atTheEnd: false).ShouldBeSameAs(word);
        word.WithWiderGaps(0.0, atTheEnd: true).ShouldBeSameAs(word);
        foreach (double refused in (double[])[-0.1, double.NaN, double.PositiveInfinity])
        {
            Should.Throw<ArgumentOutOfRangeException>(() => word.WithWiderGaps(refused, atTheEnd: true)).ParamName.ShouldBe("eachPt");
        }
    }

    [Fact]
    public void The_words_of_a_line_stand_where_they_stood_in_it()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // The second word is of two runs.
        ShapedLine line = run.Shape(ShapedRuns.Of(" one tw"), ShapedRuns.Of("o  three ", bold: true)).WithWiderGaps(4.0, atTheEnd: false);

        IReadOnlyList<ShapedLine> words = line.Words();

        words.Select(static word => string.Concat(word.Ops.Select(static op => op.Unicode))).ShouldBe(["one", "two", "three"]);
        IrGlyph[] first = [.. line.Ops[0].Glyphs];
        IrGlyph[] second = [.. line.Ops[1].Glyphs];
        words[0].Ops.ShouldHaveSingleItem().XPt.ShouldBe(first[0].AdvPt, Exact);
        words[0].AdvancePt.ShouldBe(first[1..4].Sum(static glyph => glyph.AdvPt), Exact);
        words[1].Ops.Count.ShouldBe(2);
        words[1].Ops[0].XPt.ShouldBe(first[..5].Sum(static glyph => glyph.AdvPt), Exact);
        words[1].Ops[1].XPt.ShouldBe(line.Ops[1].XPt, Exact);
        words[1].RunAdvancesPt.ShouldBe([first[5..].Sum(static glyph => glyph.AdvPt), second[0].AdvPt], Exact);
        words[2].Ops.ShouldHaveSingleItem().XPt.ShouldBe(line.Ops[1].XPt + second[..3].Sum(static glyph => glyph.AdvPt), Exact);
        run.ShapeText("   ").Words().ShouldBeEmpty();
    }

    [Fact]
    public void Each_letter_of_a_stack_is_as_high_as_its_own_run()
    {
        using var run = new ShaperRun(TestOptions.Default);
        StyledRun small = ShapedRuns.Of("ab");
        StyledRun large = ShapedRuns.Of("cd", sizePt: 22.0);

        ShapedVerticalText stack = run.Shaper.ShapeVerticalRuns([small, large], ShapedRuns.StackOrigin, TestLocations.Cell);

        FontMetrics metrics = FontMeasurement.ReadMetrics(run.Resolver.GetFace(0));
        double top = TextFixtures.VerticalStackTopPt;
        double pitch = metrics.LineHeightPt(ShapedRuns.SizePt);
        double ascent = metrics.Ascent * ShapedRuns.SizePt;
        stack.Clusters.Select(static cluster => cluster.Run).ShouldBe([0, 0, 1, 1]);
        stack.Clusters.Select(static cluster => cluster.YBaselinePt).ShouldBe(
            [top + ascent, top + pitch + ascent, top + (2 * pitch) + (2 * ascent), top + (4 * pitch) + (2 * ascent)],
            Exact);
        stack.PitchPt.ShouldBe(pitch, Exact);
        Should.Throw<ArgumentNullException>(() => run.Shaper.ShapeVerticalRuns([small, null!], ShapedRuns.StackOrigin, TestLocations.Cell));
    }

    [Fact]
    public void The_letters_of_a_stack_move_with_their_glyphs()
    {
        using var run = new ShaperRun(TestOptions.Default);
        ShapedVerticalText stack = run.ShapeVertical("abc");

        ShapedVerticalText moved = stack.MovedTo(static index => new VerticalClusterPlace(100.0 + (10.0 * index), 50.0 - index));

        for (int index = 0; index < 3; index++)
        {
            StackedCluster cluster = moved.Clusters[index];
            (cluster.XPt + (cluster.AdvancePt / 2.0)).ShouldBe(100.0 + (10.0 * index), Exact);
            cluster.YBaselinePt.ShouldBe(50.0 - index, Exact);
            moved.Ops[cluster.FirstOp].XPt.ShouldBe(cluster.XPt, Exact);
            moved.Ops[cluster.FirstOp].YBaselinePt.ShouldBe(cluster.YBaselinePt, Exact);
        }
    }

    [Fact]
    public void Each_run_of_a_stack_has_its_own_lines()
    {
        using var run = new ShaperRun(TestOptions.Default);
        ShapedVerticalText stack =
            run.Shaper.ShapeVerticalRuns([ShapedRuns.Of("ab"), ShapedRuns.Of("c")], ShapedRuns.StackOrigin, TestLocations.Cell);

        IReadOnlyList<IrOp> ops = run.Decorator.DecorateStackRuns(
            stack,
            [RunDecoration.None, new RunDecoration(UnderlineKind.None, Strike: true)],
            new CellContentSpan(0.0, 50.0),
            TestLocations.Cell);

        ops.Select(static op => op is IrFillRectOp).ShouldBe([false, false, false, true]);
        Should.Throw<ArgumentOutOfRangeException>(() => run.Decorator.DecorateStackRuns(
            stack,
            [RunDecoration.None, new RunDecoration((UnderlineKind)99, Strike: false)],
            new CellContentSpan(0.0, 50.0),
            TestLocations.Cell)).ParamName.ShouldBe("decorations");
    }
}
