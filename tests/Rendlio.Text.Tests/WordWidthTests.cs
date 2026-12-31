using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Text.Tests;

/// <summary>
/// <see cref="ShapedLine.WithWordWidths"/>: the words of a line as wide as asked, without one of them falling to pieces for a
/// reader of the PDF (FS-03 §8.2). The faces are the bundled ones, so the numbers are the font's own.
/// </summary>
public sealed class WordWidthTests
{
    private const double Tolerance = 1e-9;

    [Fact]
    public void Every_word_and_every_blank_is_as_wide_as_asked()
    {
        using var run = new ShaperRun(TestOptions.Default);
        ShapedLine line = run.ShapeText("one two");

        ShapedLine wider = line.WithWordWidths(static (_, _, word) => word == " " ? 7.0 : 21.0, before: 0.0);

        IrTextOp op = wider.Ops.ShouldHaveSingleItem();
        op.Glyphs.Take(3).Sum(static glyph => glyph.AdvPt).ShouldBe(21.0, Tolerance);
        op.Glyphs[3].AdvPt.ShouldBe(7.0, Tolerance);
        wider.AdvancePt.ShouldBe(49.0, Tolerance);
        wider.RunAdvancesPt.ShouldHaveSingleItem().ShouldBe(49.0, Tolerance);
        op.Glyphs.Select(static glyph => glyph.Gid).ShouldBe(line.Ops[0].Glyphs.Select(static glyph => glyph.Gid));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.5)]
    [InlineData(1.0)]
    public void What_a_much_wider_word_lacks_stands_beside_it(double before)
    {
        using var run = new ShaperRun(TestOptions.Default);
        ShapedLine line = run.ShapeText("nnn");
        double own = line.AdvancePt;

        ShapedLine wider = line.WithWordWidths((_, _, _) => own + 30.0, before);

        // Letters move apart by 0.09 of their size and no further; the rest stands before the word, behind it, or on both sides.
        double gaps = 3 * ShapedLine.WidestLetterGap * ShapedRuns.SizePt;
        double lacks = 30.0 - gaps;
        IrTextOp op = wider.Ops.ShouldHaveSingleItem();
        op.XPt.ShouldBe(lacks * before, Tolerance);
        op.Glyphs[1].AdvPt.ShouldBe((own + gaps) / 3, Tolerance);
        op.Glyphs[2].AdvPt.ShouldBe(((own + gaps) / 3) + (lacks * (1.0 - before)), Tolerance);
        wider.AdvancePt.ShouldBe(own + 30.0, Tolerance);
    }

    [Fact]
    public void A_word_without_a_width_and_a_narrower_one_keep_their_letters_in_one_piece()
    {
        using var run = new ShaperRun(TestOptions.Default);
        ShapedLine line = run.ShapeText("nnn mmm");
        double[] own = [.. line.Ops[0].Glyphs.Select(static glyph => glyph.AdvPt)];

        ShapedLine changed = line.WithWordWidths((_, _, word) => word == "mmm" ? (own[4] * 3) - 3.0 : null, before: 1.0);

        IReadOnlyList<IrGlyph> glyphs = changed.Ops.ShouldHaveSingleItem().Glyphs;
        glyphs.Take(4).Select(static glyph => glyph.AdvPt).ShouldBe(own.Take(4));
        glyphs.Skip(4).ShouldAllBe(glyph => Math.Abs(glyph.AdvPt - (own[4] - 1.0)) < Tolerance);
        changed.Ops[0].XPt.ShouldBe(0.0);
    }

    [Fact]
    public void Text_that_is_read_from_the_right_keeps_its_own_widths()
    {
        using var run = new ShaperRun(TestOptions.Default);
        ShapedLine line = run.ShapeText("שלום abc");

        line.WithWordWidths(static (_, _, _) => 100.0, before: 0.0).ShouldBeSameAs(line);
    }

    [Fact]
    public void The_new_members_refuse_what_they_cannot_use()
    {
        using var run = new ShaperRun(TestOptions.Default);
        ShapedLine line = run.ShapeText("a");

        Should.Throw<ArgumentNullException>(() => line.WithWordWidths(null!, 0.0)).ParamName.ShouldBe("widthPt");
        Should.Throw<ArgumentOutOfRangeException>(() => RunPlacement.Of((VertAlignKind)99, 11.0));
    }

    /// <summary>FS-06 §6.5: the letters beside a sign stand nearer together, and nothing else moves.</summary>
    [Fact]
    public void The_pairs_beside_a_sign_make_a_word_narrower_and_not_its_line()
    {
        using var run = new ShaperRun(TestOptions.Default);
        double plain = run.ShapeText("AVA x").AdvancePt;
        ShapedLine line = run.ShapeText("AVA x\u000B");
        double pairs = plain - line.AdvancePt;
        pairs.ShouldBeGreaterThan(0.5);

        ShapedLine asked = line.WithWordWidths(static (_, _, word) => word == "AVA" ? 30.0 : 5.0, before: 0.0);
        Drawn(asked).ShouldBe(40.0 - pairs, Tolerance);
        asked.AdvancePt.ShouldBe(40.0, Tolerance);

        // A word nobody asks a width for is drawn as it is.
        ShapedLine own = line.WithWordWidths(static (_, _, _) => null, before: 0.0);
        Drawn(own).ShouldBe(line.AdvancePt, Tolerance);
        own.AdvancePt.ShouldBe(plain, Tolerance);

        static double Drawn(ShapedLine line) => line.Ops.Sum(static op => op.Glyphs.Sum(static glyph => glyph.AdvPt));
    }

    [Theory]
    [InlineData(0.3, -3.3)]
    [InlineData(-0.25, 2.75)]
    public void A_run_that_states_how_far_it_is_raised_stands_there_in_two_thirds_of_its_size(double raise, double baseline)
    {
        using var run = new ShaperRun(TestOptions.Default);
        StyledRun raised = ShapedRuns.Of("2", vertAlign: raise > 0 ? VertAlignKind.Superscript : VertAlignKind.Subscript) with { Raise = raise };

        IrTextOp op = run.Shape(raised).Ops.ShouldHaveSingleItem();

        op.YBaselinePt.ShouldBe(baseline, Tolerance);
        op.SizePt.ShouldBe(ShapedRuns.SizePt * 2.0 / 3.0, Tolerance);
    }
}
