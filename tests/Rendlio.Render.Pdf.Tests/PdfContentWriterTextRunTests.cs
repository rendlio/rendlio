using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §4's <c>TextRun</c> row on <see cref="PdfContentWriter"/>: the <c>TJ</c>-versus-fresh-<c>Tm</c>
/// rule, the adjustment arithmetic, and the §3 text compensation — over a synthetic font whose em is
/// 1000, so every nominal advance is readable by eye.
/// </summary>
/// <remarks>
/// The load-bearing oracle is <see cref="Replaying_the_TJ_array_as_a_viewer_lands_every_glyph_on_its_resolved_origin"/>:
/// it reads the operator text back the way ISO 32000-1 §9.4.3 says a viewer moves the pen and
/// compares each landing to <see cref="GlyphPlacement.Resolve(IrTextOp)"/>. Every other assertion
/// here pins a spelling; that one pins the geometry the spelling encodes.
/// </remarks>
public sealed class PdfContentWriterTextRunTests
{
    private const double PageHeight = 100.0;

    private const uint Black = 0x000000FFu;

    /// <summary>The <c>fonts[]</c> record behind <see cref="Font"/> — <see cref="SyntheticFont.Record"/>.</summary>
    private static readonly IrFont Synthetic = SyntheticFont.Record;

    /// <summary>
    /// Advances in a 1000-em: gid 1 is 500 (5 pt at 10 pt), gid 2 is 600, gid 3 is 250. Declared in
    /// <see cref="SyntheticFont"/> because <c>PdfContentWriterTests</c> draws this row too, when it
    /// asserts FS-07 §5's <c>[gs]</c> bracket over all four of §4's paint rows.
    /// </summary>
    private static readonly PdfEmbeddedFont Font = SyntheticFont.Embedded;

    [Fact]
    public void A_run_whose_advances_are_the_fonts_writes_one_TJ_array_with_no_adjustment()
    {
        // The row's spelling, group by group: BT, Tf, rg, the §3 text matrix at the first glyph's
        // resolved origin, one hex string for the whole run, ET.
        string[] lines = Lines(Run(10.0, 20.0, Glyph(1, 5.0), Glyph(2, 6.0), Glyph(3, 2.5)));

        Assert.Equal(
            ["BT", "/F0 10 Tf", "0.0000 0.0000 0.0000 rg", "1 0 0 -1 10 20 Tm", "[<000100020003>] TJ", "ET"],
            lines);
    }

    [Theory]
    [InlineData(4.5, "50")]
    [InlineData(5.5, "-50")]
    [InlineData(5.0625, "-6.25")]
    public void An_IR_advance_that_differs_from_the_fonts_writes_section_4s_adjustment(double advPt, string adjustment)
    {
        // FS-07 §4: (nominalAdvance − adv_k) × 1000 / size. The font advances gid 1 by 5 pt at 10 pt;
        // an IR advance of 4.5 leaves the pen half a point too far right, which TJ pulls back with a
        // positive 50 thousandths; 5.5 pushes it on with −50.
        string[] lines = Lines(Run(0.0, 0.0, Glyph(1, advPt), Glyph(2, 6.0)));

        Assert.Equal("[<0001> " + adjustment + " <0002>] TJ", lines[4]);
    }

    [Fact]
    public void A_dx_on_a_baseline_glyph_enters_the_adjustment_before_it_and_leaves_through_the_one_after()
    {
        // FS-08 §3.1: dx displaces this glyph and never moves the pen, so glyph 2 pulled left by
        // 1 pt needs the pen pulled back 1 pt (100 thousandths at 10 pt) before it — and released
        // by the same amount before glyph 3, which sits exactly where it would without the dx.
        string[] lines = Lines(Run(10.0, 20.0, Glyph(1, 5.0), Glyph(2, 6.0, dx: -1.0), Glyph(3, 2.5)));

        Assert.Equal("[<0001> 100 <0002> -100 <0003>] TJ", lines[4]);
    }

    [Fact]
    public void A_glyph_with_a_non_zero_dy_starts_a_fresh_Tm_and_the_glyph_after_it_starts_another()
    {
        // FS-07 §4: "any glyph with dy ≠ 0 starts a fresh Tm at its absolute position". The glyph
        // after it is back on the run's baseline, which the raised glyph's Tm no longer describes,
        // so it is a fresh segment too — a one-glyph TJ array, because it is a dy = 0 stretch.
        string[] lines = Lines(Run(10.0, 20.0, Glyph(1, 5.0), Glyph(2, 6.0, dy: -3.0), Glyph(3, 2.5)));

        Assert.Equal(
            [
                "BT",
                "/F0 10 Tf",
                "0.0000 0.0000 0.0000 rg",
                "1 0 0 -1 10 20 Tm",
                "[<0001>] TJ",
                "1 0 0 -1 15 17 Tm",
                "<0002> Tj",
                "1 0 0 -1 21 20 Tm",
                "[<0003>] TJ",
                "ET",
            ],
            lines);
    }

    [Fact]
    public void Two_consecutive_raised_glyphs_each_get_their_own_Tm_even_at_the_same_dy()
    {
        // The rule is per glyph, and it is applied literally: a superscript of two glyphs is two
        // text matrices, not a TJ array on a raised baseline.
        string[] lines = Lines(Run(0.0, 50.0, Glyph(1, 5.0, dy: -4.0), Glyph(2, 6.0, dy: -4.0)));

        Assert.Equal(["1 0 0 -1 0 46 Tm", "<0001> Tj", "1 0 0 -1 5 46 Tm", "<0002> Tj"], lines[3..7]);
    }

    [Fact]
    public void A_raised_glyph_carries_its_dx_into_its_own_Tm()
    {
        // Both offsets on one glyph, which is the PNG/text-placement shape: the fresh Tm is at
        // GlyphPlacement.Resolve's (x + Σadv + dx, y + dy), and the pen walk after it is unmoved.
        string[] lines = Lines(Run(10.0, 20.0, Glyph(1, 5.0), Glyph(2, 6.0, dx: 2.5, dy: -8.0), Glyph(3, 2.5)));

        Assert.Equal("1 0 0 -1 17.5 12 Tm", lines[5]);
        Assert.Equal("1 0 0 -1 21 20 Tm", lines[7]);
    }

    [Fact]
    public void Replaying_the_TJ_array_as_a_viewer_lands_every_glyph_on_its_resolved_origin()
    {
        // Advances that are neither the font's nor round, with a dx in the middle: the run a naive
        // formula gets wrong somewhere. Replayed by ISO 32000-1 §9.4.3's rules — a number moves the
        // pen by −n/1000 × size, a shown glyph by its /W width × size / 1000 — every landing is
        // GlyphPlacement.Resolve's x within the operand quantum, and rounding does not accumulate.
        IrTextOp run = Run(
            12.25,
            30.0,
            Glyph(1, 4.9137),
            Glyph(2, 6.3001, dx: 0.7),
            Glyph(3, 2.4999),
            Glyph(1, 5.1),
            Glyph(2, 5.98),
            Glyph(3, 2.5001, dx: -0.31));

        string[] lines = Lines(run);
        GlyphOrigin[] expected = GlyphPlacement.Resolve(run);

        double[] landings = Replay(lines[3], lines[4], run.SizePt);

        Assert.Equal(expected.Length, landings.Length);
        for (int k = 0; k < landings.Length; k++)
        {
            Assert.True(
                Math.Abs(landings[k] - expected[k].XPt) <= Tolerance(run.SizePt),
                FormattableString.Invariant($"glyph {k} lands at {landings[k]}, resolved {expected[k].XPt}"));
        }
    }

    [Fact]
    public void The_pen_tolerance_is_half_the_IR_quantum()
    {
        // FS-08 §6.1 rule 6 rounds a point value at 1e-4; half of that is where the IR would have
        // rounded to the neighbouring position, and it is read off the same constant the operand
        // formatter rounds at rather than typed twice.
        Assert.Equal(PdfContentWriter.PenTolerancePt, 0.5 * Math.Pow(10.0, -PdfOperands.CoordinateDecimals), 15);
    }

    [Fact]
    public void A_sub_quantum_residue_between_the_IR_and_the_font_is_carried_and_corrected_only_at_the_half_quantum_bound()
    {
        // 1139 × 12 / 2048 = 6.673828125 pt exactly; a canonical IR carries 6.6738, and the /W
        // value 556.1523 gives a viewer 6.6738276. After one glyph the pen is 0.0000276 pt off the
        // resolved origin — under half of FS-08 §6.1 rule 6's quantum — so two such glyphs are one
        // hex string with no number between them. After two it is 0.0000552 pt off, over the bound,
        // so the third glyph takes the correction: 0.0000552 × 1000 / 12 = 0.0046. A writer that
        // spelled every residue would put a number after the first glyph too.
        PdfEmbeddedFont carlitoLike = new(
            Synthetic,
            new byte[] { 0x00, 0x01, 0x00, 0x00 },
            "ABCDEF",
            [0, 33],
            new SortedDictionary<ushort, string> { [33] = "R" },
            new Dictionary<ushort, ushort> { [0] = 1229, [33] = 1139 },
            2048,
            64,
            SyntheticStyle.None, SyntheticFont.Facts);
        IrTextOp two = Run(0.0, 0.0, Glyph(33, 6.6738), Glyph(33, 6.6738)) with { SizePt = 12.0 };
        IrTextOp three = Run(0.0, 0.0, Glyph(33, 6.6738), Glyph(33, 6.6738), Glyph(33, 6.6738)) with { SizePt = 12.0 };

        Assert.Contains("[<00210021>] TJ", Stream(two, carlitoLike), StringComparison.Ordinal);
        Assert.Contains("[<00210021> 0.0046 <0021>] TJ", Stream(three, carlitoLike), StringComparison.Ordinal);
    }

    [Fact]
    public void Rounding_of_the_adjustment_does_not_accumulate_along_a_long_run()
    {
        // A thousand glyphs whose IR advance sits a third of an operand quantum off the font's:
        // written naively, the rounded adjustments drift by a third of a quantum per glyph; written
        // from the tracked pen, the last glyph is as close to its resolved origin as the first.
        IrGlyph[] glyphs = [.. Enumerable.Repeat(Glyph(1, 5.0 + 0.333e-4), 1000)];
        IrTextOp run = Run(0.0, 0.0, glyphs);

        string[] lines = Lines(run);
        double[] landings = Replay(lines[3], lines[4], run.SizePt);
        GlyphOrigin[] expected = GlyphPlacement.Resolve(run);

        Assert.True(Math.Abs(landings[^1] - expected[^1].XPt) <= Tolerance(run.SizePt));

        // And the corrections were rare: a third of a quantum per glyph crosses the half-quantum
        // bound every second glyph at most, never on every one — counted as the numbers between the
        // hex strings, which is what a viewer moves the pen by.
        int adjustments = lines[4][1..^4].Split(' ', StringSplitOptions.RemoveEmptyEntries).Count(static token => token[0] != '<');
        Assert.InRange(adjustments, 1, 500);
    }

    /// <summary>
    /// How far a replayed landing may sit from the resolved origin: the pen tolerance plus half a
    /// TJ quantum in page points.
    /// </summary>
    private static double Tolerance(double sizePt) =>
        PdfContentWriter.PenTolerancePt + (0.5e-4 * sizePt / 1000.0) + 1e-12;

    [Fact]
    public void The_colour_and_size_operands_use_the_two_number_contracts_of_sections_5_and_3()
    {
        string[] lines = Lines(Run(0.0, 0.0, Glyph(1, 5.0)) with { Rgba = 0x1F3864FFu, SizePt = 10.5 });

        Assert.Equal("/F0 10.5 Tf", lines[1]);
        Assert.Equal("0.1216 0.2196 0.3922 rg", lines[2]);
    }

    [Fact]
    public void Direction_changes_nothing_because_the_glyphs_are_already_in_visual_order()
    {
        IrTextOp ltr = Run(10.0, 20.0, Glyph(1, 5.0), Glyph(2, 6.0), Glyph(3, 2.5));

        Assert.Equal(Lines(ltr), Lines(ltr with { Dir = IrTextDirection.Rtl }));
    }

    [Fact]
    public void An_empty_run_writes_nothing()
    {
        var writer = new PdfContentWriter(PageHeight, PdfExtGStateTable.Empty);
        writer.TextRun(Run(10.0, 20.0), Font, PdfProfile.Pdf17);

        Assert.Equal(PdfContentWriter.FlipPrefix(PageHeight) + "\n", writer.ToStreamText());
    }

    [Fact]
    public void The_page_carries_one_flip_and_every_Tm_is_its_compensation()
    {
        // FS-07 §3: the cm prefix is written once per page, and text re-flips with d = −1 rather
        // than with a second cm. Two runs, so the count is over more than one text object.
        var writer = new PdfContentWriter(PageHeight, PdfExtGStateTable.Empty);
        writer.TextRun(Run(10.0, 20.0, Glyph(1, 5.0), Glyph(2, 6.0, dy: -3.0)), Font, PdfProfile.Pdf17);
        writer.TextRun(Run(10.0, 60.0, Glyph(3, 2.5)), Font, PdfProfile.Pdf17);
        string[] lines = writer.ToStreamText().TrimEnd('\n').Split('\n');

        Assert.Single(lines, static line => line.EndsWith(" cm", StringComparison.Ordinal));
        string[] matrices = [.. lines.Where(static line => line.EndsWith(" Tm", StringComparison.Ordinal))];
        Assert.Equal(3, matrices.Length);
        Assert.All(matrices, static matrix => Assert.StartsWith("1 0 0 -1 ", matrix, StringComparison.Ordinal));
    }

    [Fact]
    public void The_operator_text_is_the_same_under_a_hostile_number_culture()
    {
        IrTextOp run = Run(12.25, 30.5, Glyph(1, 4.9137), Glyph(2, 6.3001, dx: 0.7, dy: -1.5), Glyph(3, 2.4999));
        string[] expected = Lines(run);

        HostileCulture.Run(() => Assert.Equal(expected, Lines(run)));
    }

    [Fact]
    public void A_run_naming_a_different_font_than_the_one_handed_in_is_refused()
    {
        var writer = new PdfContentWriter(PageHeight, PdfExtGStateTable.Empty);

        ArgumentException failure = Assert.Throws<ArgumentException>(
            () => writer.TextRun(Run(0.0, 0.0, Glyph(1, 5.0)) with { FontId = 3 }, Font, PdfProfile.Pdf17));

        Assert.Equal("font", failure.ParamName);
    }

    [Fact]
    public void A_translucent_run_takes_the_same_gs_bracket_as_every_other_paint_row()
    {
        // FS-07 §4 puts one `[gs]` prefix on all four of its paint rows and §5 states one rule for
        // it, so the text row goes through EstablishAlpha exactly as the fills and the strokes do
        // rather than carrying an opacity rule of its own. Empty is the table of a document that
        // paints nothing translucent, so a translucent run handed to this writer belongs to some
        // other document — PdfExtGStateTable.NameFor refuses it rather than letting it paint
        // opaque, which is the silent approximation FS-00 §10 forbids.
        //
        // The other three claims about this row's bracket are next door, in PdfContentWriterTests,
        // where §5's rule is asserted over all four paint rows at once rather than once per row:
        // that a translucent run over a table that DOES hold its alpha writes `/GSn gs` between the
        // `Tf` and the `rg`, that an opaque one writes none, and the return to full opacity in both
        // directions across the text row and a fill.
        var writer = new PdfContentWriter(PageHeight, PdfExtGStateTable.Empty);

        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(
            () => writer.TextRun(Run(0.0, 0.0, Glyph(1, 5.0)) with { Rgba = 0x00000080u }, Font, PdfProfile.Pdf17));

        Assert.Contains("No ExtGState was collected for alpha 128", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_glyph_outside_the_fonts_retained_set_is_refused_not_drawn()
    {
        var writer = new PdfContentWriter(PageHeight, PdfExtGStateTable.Empty);

        Assert.Throws<InvalidOperationException>(
            () => writer.TextRun(Run(0.0, 0.0, Glyph(77, 5.0)), Font, PdfProfile.Pdf17));
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        var writer = new PdfContentWriter(PageHeight, PdfExtGStateTable.Empty);

        Assert.Throws<ArgumentNullException>(() => writer.TextRun(null!, Font, PdfProfile.Pdf17));
        Assert.Throws<ArgumentNullException>(
            () => writer.TextRun(Run(0.0, 0.0, Glyph(1, 5.0)), null!, PdfProfile.Pdf17));
    }

    /// <summary>The whole stream text of one run drawn with a font other than the default.</summary>
    private static string Stream(IrTextOp run, PdfEmbeddedFont font)
    {
        var writer = new PdfContentWriter(PageHeight, PdfExtGStateTable.Empty);
        writer.TextRun(run, font, PdfProfile.Pdf17);
        return writer.ToStreamText();
    }

    /// <summary>The operator lines of one run, the flip prefix stripped.</summary>
    private static string[] Lines(IrTextOp run)
    {
        var writer = new PdfContentWriter(PageHeight, PdfExtGStateTable.Empty);
        writer.TextRun(run, Font, PdfProfile.Pdf17);
        return writer.ToStreamText().TrimEnd('\n').Split('\n')[1..];
    }

    /// <summary>
    /// A viewer's reading of one <c>Tm</c> line and one <c>TJ</c> line: the x each shown glyph
    /// lands at, in page points.
    /// </summary>
    private static double[] Replay(string textMatrix, string textArray, double sizePt)
    {
        string[] matrix = textMatrix.Split(' ');
        Assert.Equal("Tm", matrix[^1]);
        double pen = double.Parse(matrix[4], CultureInfo.InvariantCulture);

        Assert.EndsWith("] TJ", textArray, StringComparison.Ordinal);
        string body = textArray[1..^4];

        List<double> landings = [];
        foreach (string token in body.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (token[0] == '<')
            {
                string codes = token[1..^1];
                for (int at = 0; at < codes.Length; at += 4)
                {
                    ushort gid = ushort.Parse(codes.AsSpan(at, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    landings.Add(pen);
                    pen += Font.Width(gid) * sizePt / 1000.0;
                }
            }
            else
            {
                pen -= double.Parse(token, CultureInfo.InvariantCulture) * sizePt / 1000.0;
            }
        }

        return [.. landings];
    }

    private static IrTextOp Run(double x, double y, params IrGlyph[] glyphs) =>
        new(0, 10.0, Black, x, y, IrTextDirection.Ltr, SyntheticFont.Embedded.ExtractedText(glyphs, notdefIsDrawn: false), glyphs);

    private static IrGlyph Glyph(ushort gid, double advPt, double dx = 0.0, double dy = 0.0) => new(gid, advPt, dx, dy);
}
