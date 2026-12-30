using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §4's <c>TextRun</c> row under FS-06 §14: what this back-end writes when the resolved face
/// did not carry the style the workbook asked for.
/// </summary>
/// <remarks>
/// <para>
/// Two kinds of assertion, and both are needed. The **spelling** rows pin the operator sequence,
/// because ISO 32000-1 makes several of these operators sticky and the defect they guard against is
/// one this front can only commit by omission — an unreset <c>2 Tr</c> emboldening the next run, a
/// missing <c>RG</c> stroking in the page's last colour, a missing <c>[] 0 d</c> stroking through
/// the page's last dash pattern. The **geometry** rows parse the operands back out and compare them
/// with <see cref="SyntheticStyleGeometry"/>, so a spelling that survived a constant moving out from
/// under it reddens too.
/// </para>
/// <para>
/// The raster half of the same fixture pair is pinned in <c>Rendlio.Render.Png.Tests</c>, because
/// FS-00 §3 R1 makes the two fronts siblings that cannot see each other; the shared numbers they
/// both spend are pinned once, in <c>Rendlio.Ir.Tests.SyntheticStyleGeometryTests</c>.
/// </para>
/// </remarks>
public sealed class PdfSyntheticStyleTests
{
    private const double PageHeight = 100.0;

    private const uint Black = 0x000000FFu;

    /// <summary>FS-08 §6's quantum — the most a four-decimal operand can differ from its value.</summary>
    private const double Quantum = 1e-4;

    [Fact]
    public void A_synthetic_bold_font_opens_its_text_object_in_render_mode_2_with_the_whole_stroke_state()
    {
        // FS-07 §4's four bullets in one sequence. The width, dash, cap and join are general
        // graphics state that NOTHING resets (ISO 32000-1 §8.4.3), so all four are written here
        // rather than inherited; the stroking colour is written because `2 Tr` strokes with `RG`
        // and the `rg` above it does not reach that parameter.
        string[] lines = Lines(Run(10.0, 10.0, 20.0, Glyph(1, 5.0), Glyph(2, 6.0)), SyntheticStyle.Bold);

        Assert.Equal(
            [
                "BT",
                "/F0 10 Tf",
                "0.3125 w",
                "[] 0 d",
                "1 J",
                "1 j",
                "2 Tr",
                "0.0000 0.0000 0.0000 rg",
                "0.0000 0.0000 0.0000 RG",
                "1 0 0 -1 10 20 Tm",
                "[<00010002>] TJ",
                "0 Tr",
                "ET",
            ],
            lines);
    }

    [Theory]
    [InlineData(11.0)]
    [InlineData(24.0)]
    [InlineData(8.0)]
    public void The_emboldening_pen_is_the_runs_own_size_over_section_14_1s_fraction(double sizePt)
    {
        // The fixture's two sizes and one below them. A back-end that fixed the width, or took it
        // off the page or off the font rather than off the run, gives one number for all three.
        string[] lines = Lines(Run(sizePt, 0.0, 0.0, Glyph(1, sizePt / 2.0)), SyntheticStyle.Bold);

        string width = Single(lines, " w");
        Assert.Equal(
            SyntheticStyleGeometry.BoldStrokeWidthPt(sizePt),
            double.Parse(width[..^2], CultureInfo.InvariantCulture),
            Quantum);
    }

    [Fact]
    public void The_render_mode_is_reset_immediately_before_ET_and_the_stroke_state_is_not()
    {
        // ISO 32000-1 §9.3 makes Tr a TEXT STATE parameter: it survives ET and the next text object
        // inherits it, so an unreset `2 Tr` emboldens every later run on the page — fonts that asked
        // for nothing included. The four stroke parameters are general graphics state and every op
        // that strokes writes all four itself, so restoring them would be writing a value nothing
        // can read.
        string[] lines = Lines(Run(10.0, 0.0, 0.0, Glyph(1, 5.0)), SyntheticStyle.Bold);

        Assert.Equal("ET", lines[^1]);
        Assert.Equal("0 Tr", lines[^2]);
        Assert.Single(lines, static line => line == "0 Tr");
        Assert.DoesNotContain("0 w", lines);
    }

    [Fact]
    public void A_font_that_synthesises_nothing_writes_none_of_it()
    {
        // The control, and the row that makes every committed golden written before RE-1150 still
        // this back-end's output: `SyntheticStyle.None` has to leave the sequence byte for byte what
        // FS-07 §4's row was before §14 existed.
        string[] lines = Lines(Run(10.0, 10.0, 20.0, Glyph(1, 5.0), Glyph(2, 6.0)), SyntheticStyle.None);

        Assert.Equal(
            [
                "BT",
                "/F0 10 Tf",
                "0.0000 0.0000 0.0000 rg",
                "1 0 0 -1 10 20 Tm",
                "[<00010002>] TJ",
                "ET",
            ],
            lines);
    }

    [Fact]
    public void A_synthetic_oblique_font_puts_the_shear_in_the_text_matrixs_c_slot()
    {
        string[] lines = Lines(Run(10.0, 10.0, 20.0, Glyph(1, 5.0), Glyph(2, 6.0)), SyntheticStyle.Oblique);

        // Nothing else changes: no render mode, no stroke state — a shear is a matrix, not a pen.
        Assert.Equal(
            [
                "BT",
                "/F0 10 Tf",
                "0.0000 0.0000 0.0000 rg",
                "1 0 0.2126 -1 10 20 Tm",
                "[<00010002>] TJ",
                "ET",
            ],
            lines);

        // And the operand is FS-06 §14.2's constant, not a number that happens to look like it.
        string matrix = Single(lines, " Tm");
        Assert.Equal(
            SyntheticStyleGeometry.ObliqueShear,
            double.Parse(matrix.Split(' ')[2], CultureInfo.InvariantCulture),
            Quantum);
    }

    [Fact]
    public void The_shear_leaves_the_pens_own_landing_exactly_where_it_was()
    {
        // FS-06 §14.2 pivots on the glyph's own origin, and in PDF that is free: `x' = a·x + c·y + e`
        // with the glyph's text space starting at its origin, so at y = 0 the `c` contributes
        // nothing. The e and f operands — the origin itself — are therefore identical with and
        // without the shear, which is what "advances are untouched" means in this front's spelling.
        IrTextOp run = Run(10.0, 17.5, 42.25, Glyph(1, 5.0), Glyph(2, 6.0));

        string upright = Single(Lines(run, SyntheticStyle.None), " Tm");
        string leaning = Single(Lines(run, SyntheticStyle.Oblique), " Tm");

        Assert.Equal(upright.Split(' ')[4..], leaning.Split(' ')[4..]);
        Assert.Equal("0", upright.Split(' ')[2]);
    }

    [Fact]
    public void Both_flags_at_once_put_both_into_one_text_object()
    {
        // Bold Italic over a Regular-only family — `spec/fixtures/TXT/synthetic-oblique`'s third
        // cell, and the only request that asks this front for both. The two are applied in different
        // places (the matrix and the text state), so a front that dropped either would still pass
        // one of the two rows above.
        string[] lines = Lines(
            Run(10.0, 10.0, 20.0, Glyph(1, 5.0)),
            SyntheticStyle.Bold | SyntheticStyle.Oblique);

        Assert.Equal(
            [
                "BT",
                "/F0 10 Tf",
                "0.3125 w",
                "[] 0 d",
                "1 J",
                "1 j",
                "2 Tr",
                "0.0000 0.0000 0.0000 rg",
                "0.0000 0.0000 0.0000 RG",
                "1 0 0.2126 -1 10 20 Tm",
                "[<0001>] TJ",
                "0 Tr",
                "ET",
            ],
            lines);
    }

    [Fact]
    public void A_raised_glyph_is_sheared_about_its_own_origin_and_not_the_runs_baseline()
    {
        // FS-06 §14.2's pivot clause, and the case it exists for. A glyph with dy ≠ 0 is shown alone
        // after its own Tm, so its text space starts at ITS origin — the shear pivots there without
        // this front doing anything about it. That is why the rule is stated per glyph: the raster
        // side shears each cached outline at (0, 0) and can only agree with a per-glyph pivot.
        IrTextOp run = Run(10.0, 10.0, 20.0, Glyph(1, 5.0), Glyph(2, 6.0, dy: -3.0), Glyph(3, 2.5));

        string[] lines = Lines(run, SyntheticStyle.Oblique);
        GlyphOrigin[] origins = GlyphPlacement.Resolve(run);

        string[] matrices = [.. lines.Where(static line => line.EndsWith(" Tm", StringComparison.Ordinal))];
        Assert.Equal(3, matrices.Length);

        // Every one of them carries the shear, and every one of them sits at the origin
        // GlyphPlacement computed — the raised glyph's included, which is the whole point.
        for (int at = 0; at < matrices.Length; at++)
        {
            string[] operands = matrices[at].Split(' ');
            Assert.Equal(
                SyntheticStyleGeometry.ObliqueShear,
                double.Parse(operands[2], CultureInfo.InvariantCulture),
                Quantum);
            Assert.Equal(origins[at].XPt, double.Parse(operands[4], CultureInfo.InvariantCulture), Quantum);
            Assert.Equal(origins[at].YPt, double.Parse(operands[5], CultureInfo.InvariantCulture), Quantum);
        }
    }

    [Fact]
    public void The_text_object_is_opened_once_and_the_state_is_written_once_for_a_multi_glyph_run()
    {
        // A run of many glyphs is one text object, so the stroke state is written once rather than
        // per glyph — and, more to the point, `2 Tr` is written once and reset once. A front that
        // re-opened per glyph would still draw the right shape and would quadruple the stream.
        string[] lines = Lines(
            Run(10.0, 0.0, 0.0, Glyph(1, 5.0), Glyph(2, 6.0), Glyph(3, 2.5)),
            SyntheticStyle.Bold);

        Assert.Single(lines, static line => line == "BT");
        Assert.Single(lines, static line => line == "ET");
        Assert.Single(lines, static line => line == "2 Tr");
        Assert.Single(lines, static line => line.EndsWith(" w", StringComparison.Ordinal));
    }

    private static string[] Lines(IrTextOp run, SyntheticStyle synthetic)
    {
        var writer = new PdfContentWriter(PageHeight, PdfExtGStateTable.Empty);
        writer.TextRun(run, SyntheticFont.EmbeddedWith(synthetic), PdfProfile.Pdf17);
        return writer.ToStreamText().TrimEnd('\n').Split('\n')[1..];
    }

    private static string Single(string[] lines, string suffix)
    {
        string[] found = [.. lines.Where(line => line.EndsWith(suffix, StringComparison.Ordinal))];
        Assert.Single(found);
        return found[0];
    }

    private static IrTextOp Run(double sizePt, double x, double y, params IrGlyph[] glyphs) =>
        new(0, sizePt, Black, x, y, IrTextDirection.Ltr, SyntheticFont.Embedded.ExtractedText(glyphs, notdefIsDrawn: false), glyphs);

    private static IrGlyph Glyph(ushort gid, double advPt, double dx = 0.0, double dy = 0.0) =>
        new(gid, advPt, dx, dy);
}
