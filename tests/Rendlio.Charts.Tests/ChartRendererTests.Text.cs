using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §7's text overrides and §10's rotated-label fallback through
/// <see cref="ChartRenderer.Plan"/>: the arms of FS-05 <c>OPEN-36</c>'s readings that
/// <c>CHT/title-legend-text</c> holds one case of, taken one at a time (RE-1163).
/// </summary>
/// <remarks>
/// <para>
/// The fixture's title is one line whose two runs state their size, weight and colour outright over
/// a title that states nothing; both of its axes state a <c>c:txPr</c> of their own; and its one
/// rotation is on the category axis. So what a run inherits from the title's own properties
/// (<c>OPEN-36</c>(c)), how tall a wrapped line of two sizes is (b), what an axis with no
/// <c>c:txPr</c> beside a chart-level one draws in (c), and the rotation's other arms (d) are read
/// here, each on the smallest chart that shows it.
/// </para>
/// <para>
/// <see cref="Plan"/>'s frame is (10, 20) 360 × 240: a title's band starts at y = 20 and is centred on
/// x = 190.
/// </para>
/// </remarks>
public sealed partial class ChartRendererTests
{
    /// <summary><see cref="Plan"/>'s frame: its top edge.</summary>
    private const double FrameTop = 20.0;

    /// <summary>The same frame's horizontal centre.</summary>
    private const double InnerCentreX = 10.0 + (360.0 / 2.0);

    /// <summary>The bundled Carlito's own line — ascent, descent and line gap — as a multiple of its size.</summary>
    private const double LineFactor = 1.220703125;

    /// <summary>
    /// §7: a title run's <c>a:rPr</c> overrides the title's properties attribute by attribute, so a
    /// run stating only a size keeps the title's face, weight, slant and colour, and a run stating
    /// nothing takes them whole (FS-05 <c>OPEN-36</c>(c)).
    /// </summary>
    /// <remarks>
    /// The title states Caladea — a bundled family, so the face drawn is the one asked for and not a
    /// substitute — bold, italic, 16 pt and a navy no default carries; §7's own defaults are the
    /// theme's Calibri, bold, 18 pt and black, so each attribute that fell through to them would
    /// show.
    /// </remarks>
    [Fact]
    public void A_title_run_takes_every_attribute_it_does_not_state_from_the_titles_own_properties()
    {
        var navy = Rgba.FromRgb(0x1F, 0x38, 0x64);
        var title = new ChartTitle(
            [
                new ChartTextRun("Sized", new TextProps(null, 20.0, null, null, null, null, false, false)) { HasParagraphDefaults = true },
                new ChartTextRun(" plain", null) { HasParagraphDefaults = true },
            ],
            Overlay: false,
            Layout: null,
            TxPr: new TextProps("Caladea", 16.0, Bold: true, Italic: true, navy, null, false, false));

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot(), Axes()) with { Title = title, AutoTitleDeleted = false });

        IrTextOp sized = Text(ops, "Sized");
        sized.SizePt.ShouldBe(20.0, "the run's own size");
        sized.Rgba.ShouldBe(navy.Value, "the title's colour: the run states none");
        Face(sized).ShouldSatisfyAllConditions(
            static face => face.UsedFamily.ShouldBe("Caladea", "the title's face: the run states none"),
            static face => face.UsedBold.ShouldBeTrue("the title's weight: the run states none"),
            static face => face.UsedItalic.ShouldBeTrue("the title's slant: the run states none"));

        IrTextOp plain = ops.OfType<IrTextOp>()
            .Where(static op => op.Unicode.Contains("plain", StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();
        plain.SizePt.ShouldBe(16.0, "a run with no a:rPr takes the title's size");
        plain.Rgba.ShouldBe(navy.Value);
        Face(plain).ShouldBe(Face(sized), "and the title's face, weight and slant");
    }

    /// <summary>
    /// §4 step 2's band over a wrapped title whose runs are two sizes: each line is as tall as the
    /// tallest run on it, and each is centred on its own (FS-05 <c>OPEN-36</c>(b)).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The 20 pt run sits between two 10 pt ones, so the first line starts and ends at 10 pt and
    /// carries 20 pt in its middle — a line height taken from the first run on the line, or from the
    /// last, or from §7's 18 pt title default, each gives a different band from the tallest. The last
    /// run is long enough at 10 pt that the 338 pt inner width wraps it, so the lines after the first
    /// are 10 pt only. <c>CHT/title-legend-text</c>'s title is one line, so this is the only row that
    /// holds the band of a title of several lines.
    /// </para>
    /// <para>
    /// The lines are read off the drawn ops, one baseline each, rather than predicted here: where the
    /// wrap falls is FS-06 §12's and the shaper's, and the rule under test is what the band makes of
    /// the lines it got.
    /// </para>
    /// </remarks>
    [Fact]
    public void A_wrapped_title_of_two_sizes_reserves_each_line_at_its_tallest_run()
    {
        var title = new ChartTitle(
            [
                new ChartTextRun("Revenue by ", Sized(10.0)) { HasParagraphDefaults = true },
                new ChartTextRun("quarter", Sized(20.0)) { HasParagraphDefaults = true },
                new ChartTextRun(
                    " and region, for every store in the northern and southern districts, year to date",
                    Sized(10.0))
                {
                    HasParagraphDefaults = true,
                },
            ],
            Overlay: false,
            Layout: null,
            TxPr: null);

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot(), Axes()) with { Title = title, AutoTitleDeleted = false });
        IrRect plot = PlotRect(ops);

        // The chart has no legend and no axis title, so every text that is neither a category label
        // (`cat0` … `cat2`) nor a value label (a number) is the title's.
        List<List<IrTextOp>> lines =
        [
            .. ops.OfType<IrTextOp>()
                .Where(static op => !op.Unicode.StartsWith("cat", StringComparison.Ordinal) && !IsNumber(op.Unicode))
                .GroupBy(static op => op.YBaselinePt)
                .OrderBy(static line => line.Key)
                .Select(static line => line.ToList()),
        ];

        // The shape the row needs, before the rule: two lines at least, the first holding both sizes
        // with the 20 pt run inside it, and none after it holding the 20 pt run.
        lines.Count.ShouldBeGreaterThanOrEqualTo(2, "the last run wraps");
        lines[0][0].SizePt.ShouldBe(10.0);
        lines[0][^1].SizePt.ShouldBe(10.0);
        lines[0].ShouldContain(static op => op.SizePt == 20.0);
        lines.Skip(1).SelectMany(static line => line).ShouldAllBe(static op => op.SizePt == 10.0);

        // §4 step 2: the title's lines and 9 pt, each line as high as its tallest run's own font makes it, and then
        // what any plot with a value axis beside it keeps.
        double band = 9.0 + EndLabelInset + lines.Sum(static line => LineFactor * line.Max(static op => op.SizePt));
        (plot.Y - FrameTop).ShouldBe(band, 0.001, "the plot starts where the title band ends");

        // §4 step 2: "title centred horizontally in the band", line by line.
        foreach (List<IrTextOp> line in lines)
        {
            double left = line.Min(static op => op.XPt);
            double right = line.Max(static op => op.XPt + op.Glyphs.Sum(static glyph => glyph.AdvPt));
            ((left + right) / 2.0).ShouldBe(InnerCentreX, ChartFixtureAssertions.Tolerance);
        }
    }

    /// <summary>
    /// §7: an axis that states no <c>c:txPr</c> draws its labels in the chart-level one, and an axis
    /// that states its own draws in that (FS-05 <c>OPEN-36</c>(c)).
    /// </summary>
    /// <remarks>
    /// <c>CHT/title-legend-text</c> gives both axes a <c>c:txPr</c> of their own and the chart none, so
    /// the fall-through to the chart's properties is held here: the value axis states 7 pt green and
    /// the category axis states nothing, under a chart-level 12 pt maroon — neither of them §7's
    /// 10 pt black.
    /// </remarks>
    [Fact]
    public void An_axis_with_no_text_properties_of_its_own_draws_its_labels_in_the_charts()
    {
        var maroon = Rgba.FromRgb(0x80, 0x00, 0x00);
        var green = Rgba.FromRgb(0x00, 0x60, 0x00);
        ChartSpace chart = Chart(
            ColumnPlot(),
            [Axes()[0], Axes()[1] with { TxPr = new TextProps(null, 7.0, null, null, green, null, false, false) }]) with
        {
            TxPr = new TextProps(null, 12.0, null, null, maroon, null, false, false),
        };

        List<IrTextOp> texts = [.. Paint(chart).OfType<IrTextOp>()];

        // The categories are `cat0` … `cat2`, so every text that reads as a number is a value label.
        List<IrTextOp> categories = [.. texts.Where(static op => op.Unicode.StartsWith("cat", StringComparison.Ordinal))];
        categories.Count.ShouldBe(3);
        categories.ShouldAllBe(op => op.SizePt == 12.0 && op.Rgba == maroon.Value, "the chart-level c:txPr");

        List<IrTextOp> values = [.. texts.Where(static op => IsNumber(op.Unicode))];
        values.ShouldNotBeEmpty();
        values.ShouldAllBe(op => op.SizePt == 7.0 && op.Rgba == green.Value, "the value axis's own c:txPr");
    }

    /// <summary>
    /// §10's last sentence on the value axis: a rotated label is drawn level and W4010 says so on
    /// <c>F-CHT-axis-value</c> — but only where labels are drawn, and only for a rotation that is not
    /// zero (FS-05 <c>OPEN-36</c>(d)).
    /// </summary>
    /// <remarks>
    /// <c>CHT/title-legend-text</c> rotates its category labels only. A deleted axis draws no labels
    /// (§4 step 4), so its rotation is a property of nothing on the page and owes no entry.
    /// </remarks>
    [Theory]
    [InlineData(-45.0, false, 1)]
    [InlineData(-45.0, true, 0)]
    [InlineData(0.0, false, 0)]
    public void A_rotated_value_axis_label_is_reported_only_where_it_is_drawn(
        double rotation,
        bool deleted,
        int expected)
    {
        ChartSpace chart = Chart(
            ColumnPlot(),
            [
                Axes()[0],
                Axes()[1] with
                {
                    Deleted = deleted,
                    TxPr = new TextProps(null, null, null, null, null, rotation, false, false),
                },
            ]);

        IReadOnlyList<IrOp> ops = Paint(chart);

        CompatibilityReport report = Report();
        report.Warnings.Count(static warning =>
            string.Equals(warning.Code, ChartWarnings.RotatedTextApproximated, StringComparison.Ordinal))
            .ShouldBe(expected);
        Status(report, Features.F_CHT_AxisValue)
            .ShouldBe(expected == 1 ? FeatureStatus.Approximated : FeatureStatus.Rendered);
        Status(report, Features.F_CHT_AxisCategory).ShouldBe(FeatureStatus.Rendered, "the category axis states no rotation");

        // And the labels are drawn whatever the rotation: all eight of a shown axis, on §5's one
        // right edge.
        if (!deleted)
        {
            List<IrTextOp> values = [.. ops.OfType<IrTextOp>().Where(static op => IsNumber(op.Unicode))];
            values.Count.ShouldBe(8, "0 … 35 at 5");
            values.Select(static op => Math.Round(op.XPt + op.Glyphs.Sum(static glyph => glyph.AdvPt), 9))
                .Distinct()
                .Count()
                .ShouldBe(1, "§5's labels are right-aligned to one edge");
        }
    }

    /// <summary>
    /// §7: a title's pairs are kerned from the size its own <c>@kern</c> states on, the run's before the
    /// title's, and stand at their plain advances without one. A sign of FS-06 §6.5 kerns the latter.
    /// </summary>
    [Theory]
    [InlineData("AVx", null, null, false)]
    [InlineData("AVx", 12.0, null, true)]
    [InlineData("AVx", 14.0, null, true)]
    [InlineData("AVx", 14.5, null, false)]
    [InlineData("AVx", 0.0, null, false)]
    [InlineData("AVx", null, 12.0, true)]
    [InlineData("AVx", 0.0, 12.0, false)]
    [InlineData("AV@", null, null, true)]
    public void A_title_is_kerned_as_its_own_kern_says(string text, double? run, double? title, bool kerned)
    {
        text = text.Replace('@', '\u2192');
        var stated = new ChartTitle(
            [new ChartTextRun(text, Sized(14.0) with { KerningPt = run }) { HasParagraphDefaults = true }],
            Overlay: false,
            Layout: null,
            TxPr: Sized(14.0) with { KerningPt = title });

        IReadOnlyList<IrOp> ops = Paint(Chart(ColumnPlot(), [Axes()[0] with { Title = stated }, Axes()[1]]) with
        {
            Title = stated,
            AutoTitleDeleted = false,
        });

        List<double> first = [.. ops.OfType<IrTextOp>().Where(op => op.Unicode == text).Select(static op => op.Glyphs[0].AdvPt)];
        first.Count.ShouldBe(2, "the chart's title and the axis's");
        first.ShouldAllBe(advance => Math.Abs(advance - FirstOf(bold: true, kerned)) < 1e-9);
    }

    /// <summary>§7: no <c>@kern</c> and no sign kerns a name in the legend, where it is measured nor where it is drawn.</summary>
    [Fact]
    public void A_legends_name_is_never_kerned()
    {
        IrTextOp sign = Name("AV\u2192");
        sign.Glyphs[0].AdvPt.ShouldBe(FirstOf(bold: false, kerned: false), 1e-9);

        // The legend is as wide as its widest name, so that every name ends where any other does.
        End(sign).ShouldBe(End(Name("AVx")), 1e-9);

        IrTextOp Name(string name)
        {
            ChartPlot plot = ColumnPlot() with { Series = [Series(0, name, [30.0, 20.0])] };
            ChartLegend legend = RightLegend() with { TxPr = Sized(14.0) with { KerningPt = 12.0 } };
            return Text(Paint(Chart(plot, Axes()) with { Legend = legend }), name);
        }

        static double End(IrTextOp name) => name.XPt + name.Glyphs.Sum(static glyph => glyph.AdvPt);
    }

    /// <summary>
    /// The places a line may end at are looked for before anything is measured, and a text of a hundred thousand letters
    /// can have none: no line ends beside a no-break space. The host is asked meanwhile (FS-12 §6).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_text_in_which_no_line_can_end_asks_while_it_is_searched(bool title)
    {
        int asked = 0;
        var counting = new TextShaper(_fonts, _report) { Checkpoint = () => asked++ };
        var text = new ChartText(
            Context() with { Shaper = counting }, ReportLocation.ForObject("Sheet1", "Chart 1"), new Rgba(0xFFu));
        string letters = string.Concat(Enumerable.Repeat("a\u00A0", 50_000));
        var face = new FontKey("Calibri", Bold: false, Italic: false);

        int lines = title
            ? text.WrapSegments([new TextSegment(letters, face, 10.0, new Rgba(0xFFu), Kerned: null)], 100.0).Count
            : text.Wrap(letters, face, 10.0, 100.0).Count;

        lines.ShouldBe(1);
        asked.ShouldBe(letters.Length / 10_000);
    }

    /// <summary>The advance of the first letter in these charts' face at 14 pt; a title is bold.</summary>
    private double FirstOf(bool bold, bool kerned) => _shaper.Shape(
            [new StyledRun("AVx", new FontKey("Calibri", bold, Italic: false), 14.0, 0xFFu) { Kerned = kerned }],
            ReportLocation.ForObject("Sheet1", "Chart 1"))
        .Ops[0].Glyphs[0].AdvPt;

    /// <summary>A run's <c>a:rPr</c> stating a size and nothing else.</summary>
    private static TextProps Sized(double sizePt) => new(null, sizePt, null, null, null, null, false, false);

    /// <summary>Whether a drawn text is a number — in these charts, a value-axis label.</summary>
    private static bool IsNumber(string text) => double.TryParse(
        text,
        System.Globalization.NumberStyles.Float,
        System.Globalization.CultureInfo.InvariantCulture,
        out _);

    /// <summary>The face FS-06 §1 resolved one text op's request to.</summary>
    private ResolvedFont Face(IrTextOp op) =>
        _fonts.Faces.Where(face => face.IrFontId == op.FontId).ToList().ShouldHaveSingleItem();
}
