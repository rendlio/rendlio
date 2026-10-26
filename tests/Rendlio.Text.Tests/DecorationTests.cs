using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §8 against the decorator directly: the geometry table over metrics no bundled face states,
/// the boundary's refusals, the cases where nothing is drawn, and the report's per-cell cadence.
/// </summary>
/// <remarks>
/// <c>UnderlineFixtureTests</c> is the other half, over the committed workbook and the real Carlito.
/// The split is the one <c>VertAlignTests</c> and <c>VertAlignFixtureTests</c> take: a fixture pins
/// what the engine produces for a workbook a human can open, and a unit suite reaches the sizes,
/// faces and argument shapes no workbook in the tree carries.
/// </remarks>
public sealed class DecorationTests
{
    /// <summary>
    /// A face whose four FS-06 §8 fields are exact dyadic ratios, so every rule below is arithmetic a
    /// reader can do in their head and every product is exact.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>UnderlinePos</c> −1/8 em, <c>UnderlineThickness</c> 1/16 em, <c>StrikePos</c> 1/4 em,
    /// <c>StrikeThickness</c> 1/32 em. At <see cref="SizePt"/> = 80 that is <c>pos</c> 10, <c>t</c> 5,
    /// strike offset 20 and strike height 2.5 — and 80 pt is far above the 0.5 pt floor, which is
    /// what makes the floor cases below claims about the floor.
    /// </para>
    /// <para>
    /// <b>Every ratio is a negative power of two</b>, so every product with a dyadic size is exact in
    /// binary64 and the expected values below can be written as literals rather than as
    /// re-multiplications of the same operands. A tidier-looking 0.05 em would not be: 0.05 × 12 is
    /// a hair off 0.6, and the assertion would be pinning a rounding rather than a rule.
    /// </para>
    /// <para>
    /// No bundled face states these, and none needs to: FS-06 §8's table is a function of the metrics
    /// and the size, and a suite that could only reach Carlito's four numbers would be pinning
    /// Carlito rather than the table. The first five values are the ascent, descent, line gap, cap
    /// height and x-height, which §8 reads none of.
    /// </para>
    /// </remarks>
    private static readonly FontMetrics Round = new(
        Ascent: 0.8,
        Descent: 0.2,
        LineGap: 0.0,
        CapHeight: 0.7,
        XHeight: 0.5,
        UnderlinePos: -0.125,
        UnderlineThickness: 0.0625,
        StrikePos: 0.25,
        StrikeThickness: 0.03125);

    /// <summary>The size the geometry cases below are taken at.</summary>
    /// <remarks>
    /// 80 pt, because <see cref="Round"/>'s four ratios turn it into 10, 5, 20 and 2.5 — four
    /// distinct round numbers, so a rule that read the wrong pair of fields produces a visibly
    /// different rect rather than a plausible one.
    /// </remarks>
    private const double SizePt = 80.0;

    /// <summary>The span the accounting cases below are given: an unmistakable one.</summary>
    private static readonly CellContentSpan Span = new(-7.0, 200.0);

    /// <summary>The colour every rule below carries.</summary>
    private const uint Rgba = 0x1A2B3CFFu;

    /// <summary>The family <see cref="FlatStrikeFace"/> declares, which nothing in this tree ships.</summary>
    private const string FlatStrikeFamily = "Rendlio Fixture Flat Strike";

    /// <summary>The file name it is written under.</summary>
    private const string FlatStrikeFile = "RendlioFixtureFlatStrike-Regular.ttf";

    /// <summary><c>.notdef</c> and one covered character.</summary>
    private const ushort FlatStrikeGlyphCount = 2;

    /// <summary>The glyph <c>A</c> maps to — the one above <c>.notdef</c>.</summary>
    private const int FlatStrikeGlyph = 1;

    /// <summary>The four underline kinds and how many rules each draws.</summary>
    /// <returns>One row per kind.</returns>
    public static TheoryData<UnderlineKind, int> UnderlineKinds() => new()
    {
        { UnderlineKind.None, 0 },
        { UnderlineKind.Single, 1 },
        { UnderlineKind.Double, 2 },
        { UnderlineKind.SingleAccounting, 1 },
        { UnderlineKind.DoubleAccounting, 2 },
    };

    /// <summary>Sizes either side of the floor's boundary on <see cref="Round"/>.</summary>
    /// <remarks>
    /// <see cref="Round"/>'s underline is 1/16 em, so <c>t</c> reaches 0.5 pt at exactly 8 pt. FS-06
    /// §8's <c>max</c> is what makes 8 pt itself indistinguishable from either side — the two
    /// candidates are equal there — so the discriminating rows are the two just above it. Every
    /// size is dyadic, so every product is exact (see <see cref="Round"/>).
    /// </remarks>
    /// <returns>Size, and the thickness §8 asks for at it.</returns>
    public static TheoryData<double, double> ThicknessesAcrossTheFloor() => new()
    {
        { 0.5, 0.5 },
        { 4.0, 0.5 },
        { 7.5, 0.5 },
        { 8.0, 0.5 },
        { 8.5, 0.53125 },
        { 16.0, 1.0 },
        { SizePt, 5.0 },
    };

    [Theory]
    [MemberData(nameof(UnderlineKinds))]
    public void Each_kind_draws_the_number_of_rules_FS_06_8_states(UnderlineKind underline, int rules)
    {
        Rects(new RunDecoration(underline, Strike: false)).Count.ShouldBe(rules);

        // And the strikethrough is independent of all five: one more rule, whichever kind it is
        // beside. §8 states it in its own sentence after the table.
        Rects(new RunDecoration(underline, Strike: true)).Count.ShouldBe(rules + 1);
    }

    [Fact]
    public void The_single_underline_sits_below_the_baseline_at_pos_with_height_t()
    {
        // yB 0, size 80: pos = |−1/8| × 80 = 10, t = 1/16 × 80 = 5. y-down, so below is positive.
        Rects(new RunDecoration(UnderlineKind.Single, Strike: false))
            .ShouldHaveSingleItem()
            .ShouldBe(new IrRect(3.0, 10.0, 40.0, 5.0));
    }

    [Fact]
    public void The_double_underlines_second_rule_is_two_thicknesses_below_the_first()
    {
        List<IrRect> rules = Rects(new RunDecoration(UnderlineKind.Double, Strike: false));

        rules.ShouldBe(
        [
            new IrRect(3.0, 10.0, 40.0, 5.0),
            new IrRect(3.0, 20.0, 40.0, 5.0),
        ]);

        // The gap between them is one t, which is what distinguishes §8's "+2t" from a "+t" that
        // would have made the two rules one solid 10 pt band.
        (rules[1].Y - (rules[0].Y + rules[0].H)).ShouldBe(rules[0].H);
    }

    [Fact]
    public void The_accounting_kinds_sit_one_thickness_lower_and_span_the_supplied_box()
    {
        // pos + t = 15, and the span is the caller's (−7, 200) rather than the run's (3, 40).
        Rects(new RunDecoration(UnderlineKind.SingleAccounting, Strike: false))
            .ShouldHaveSingleItem()
            .ShouldBe(new IrRect(-7.0, 15.0, 200.0, 5.0));

        Rects(new RunDecoration(UnderlineKind.DoubleAccounting, Strike: false)).ShouldBe(
        [
            new IrRect(-7.0, 15.0, 200.0, 5.0),
            new IrRect(-7.0, 25.0, 200.0, 5.0),
        ]);
    }

    [Fact]
    public void The_strikethrough_sits_above_the_baseline_at_its_own_two_fields()
    {
        // y = yB − StrikePos × sizePt = −20, height = StrikeThickness × sizePt = 2.5. Neither field is
        // the underline's, which is what a face with four distinct ratios is for: a stage that read
        // the underline pair here would produce (10, 5).
        Rects(new RunDecoration(UnderlineKind.None, Strike: true))
            .ShouldHaveSingleItem()
            .ShouldBe(new IrRect(3.0, -20.0, 40.0, 2.5));
    }

    [Fact]
    public void The_underline_rules_are_emitted_before_the_strikethrough()
    {
        // §8 lists the four kinds in a table and states the strikethrough after it, and that reading
        // order is the emission order. Nothing observable turns on it — both rules carry the run's
        // one colour, and alpha compositing of one colour over itself is commutative — but it is
        // fixed rather than incidental, because FS-00 §3 R4 needs one answer.
        List<IrRect> rules = Rects(new RunDecoration(UnderlineKind.Double, Strike: true));

        rules.Count.ShouldBe(3);
        rules[0].Y.ShouldBe(10.0);
        rules[1].Y.ShouldBe(20.0);
        rules[2].Y.ShouldBe(-20.0);
    }

    [Theory]
    [MemberData(nameof(ThicknessesAcrossTheFloor))]
    public void The_thickness_takes_FS_06_8s_half_point_floor(double sizePt, double thickness)
    {
        Rects(new RunDecoration(UnderlineKind.Single, Strike: false), sizePt)
            .ShouldHaveSingleItem()
            .H.ShouldBe(thickness);
    }

    [Theory]
    [InlineData(0.5, 0.015625)]
    [InlineData(4.0, 0.125)]
    [InlineData(8.0, 0.25)]
    [InlineData(16.0, 0.5)]
    [InlineData(SizePt, 2.5)]
    public void The_strikethrough_has_no_floor_at_any_size(double sizePt, double heightPt)
    {
        // The asymmetry FS-06 §8 states: the minimum is inside t and the strike's height is written
        // without one. At half a point the strike is a sixty-fourth of a point — a thirty-second of
        // the floored underline beside it — and that is the FS, not a defect. The sizes here are the
        // floor theory's, so the two read side by side: at 0.5, 4 and 8 pt the underline is 0.5 and
        // the strike is not.
        Rects(new RunDecoration(UnderlineKind.None, Strike: true), sizePt)
            .ShouldHaveSingleItem()
            .H.ShouldBe(heightPt);
    }

    [Fact]
    public void A_rule_that_would_paint_nothing_is_not_emitted()
    {
        // Two reachable cases, and both draw literally nothing:
        // an accounting kind over the span a caller with no cell geometry passes,
        Rects(new RunDecoration(UnderlineKind.SingleAccounting, Strike: false), span: CellContentSpan.Unavailable)
            .ShouldBeEmpty();
        Rects(new RunDecoration(UnderlineKind.DoubleAccounting, Strike: false), span: CellContentSpan.Unavailable)
            .ShouldBeEmpty();

        // and a face that states a zero strikeout size. The underline cannot reach zero height —
        // §8's floor is positive — so this is the only zero-height case there is.
        FontMetrics flat = Round with { StrikeThickness = 0.0 };
        Rects(new RunDecoration(UnderlineKind.Single, Strike: true), metrics: flat)
            .ShouldHaveSingleItem()
            .H.ShouldBe(5.0);

        // A run of zero advance is the zero-width case for the other three kinds.
        Rects(new RunDecoration(UnderlineKind.Single, Strike: true), advancePt: 0.0).ShouldBeEmpty();
    }

    [Fact]
    public void The_kinds_answered_are_the_kinds_drawn_and_not_the_kinds_asked_for()
    {
        // Both shapes below ask for an underline AND a strike, both draw exactly one rule, and they
        // draw different ones — so "this run drew something" cannot stand in for either half, and
        // neither can what the run asked for. This is the fact FS-06 §8's report is about.
        //
        // A face stating OS/2.yStrikeoutSize = 0: the underline is drawn, the strike is not.
        Decorated(new RunDecoration(UnderlineKind.Single, Strike: true), metrics: Round with { StrikeThickness = 0.0 })
            .Drawn.ShouldBe(new DrawnKinds(Underline: true, Strike: false));

        // An accounting kind over the span a caller with no cell geometry passes: the mirror image.
        foreach (UnderlineKind accounting in (ReadOnlySpan<UnderlineKind>)[
            UnderlineKind.SingleAccounting,
            UnderlineKind.DoubleAccounting])
        {
            Decorated(new RunDecoration(accounting, Strike: true), span: CellContentSpan.Unavailable)
                .Drawn.ShouldBe(new DrawnKinds(Underline: false, Strike: true));
        }

        // A zero-advance run drops both however much it asked for, and a run asking for nothing
        // draws nothing without any of that.
        Decorated(new RunDecoration(UnderlineKind.Double, Strike: true), advancePt: 0.0)
            .Drawn.ShouldBe(DrawnKinds.None);
        Decorated(RunDecoration.None).Drawn.ShouldBe(DrawnKinds.None);
    }

    [Theory]
    [MemberData(nameof(UnderlineKinds))]
    public void With_nothing_in_the_way_the_kinds_drawn_are_the_kinds_asked_for(UnderlineKind underline, int rules)
    {
        // The other side of the case above, so that it pins a distinction rather than a constant
        // `false`: when every rule can paint, the answer is the request. Both halves, over all five
        // kinds — and `rules > 0` is the same fact the row's count states, read the other way.
        bool underlined = rules > 0;

        Decorated(new RunDecoration(underline, Strike: false)).Drawn
            .ShouldBe(new DrawnKinds(underlined, Strike: false));
        Decorated(new RunDecoration(underline, Strike: true)).Drawn
            .ShouldBe(new DrawnKinds(underlined, Strike: true));
    }

    [Fact]
    public void A_cell_whose_strike_was_dropped_records_only_the_underline()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(FlatStrikeFile, FlatStrikeFace());
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(directory.Path));

        ShapedLine line = run.Shape(ShapedRuns.Of("A", FlatStrikeFamily));

        // The face is the subject: a zero strikeout size, which FS-06 §5 passes through, against an
        // underline thickness that is not zero. Asserted rather than assumed, because a resolution
        // that had hopped to a bundled face instead would draw both rules and the rest of this test
        // would be about Carlito.
        FontMetrics metrics = FontMeasurement.ReadMetrics(run.Resolver.GetFace(line.Ops[0].FontId));
        metrics.StrikeThickness.ShouldBe(0.0);
        metrics.UnderlineThickness.ShouldBeGreaterThan(0.0);

        IReadOnlyList<IrOp> ops = run.Decorator.Decorate(
            new DecoratedSegment(line, [new RunDecoration(UnderlineKind.Single, Strike: true)], Span),
            TestLocations.Cell);

        // One rule, and it is the underline: §8 puts it below the baseline where the strike would
        // have been above it, so the sign of y says which of the two survived.
        ops.OfType<IrFillRectOp>().ShouldHaveSingleItem().Rect.Y.ShouldBeGreaterThan(0.0);

        // So the cell is underlined and not struck. An F-TXT-strike entry here would name a cell
        // that FS-09 §6 says a strikethrough was rendered in, with no strike rect anywhere in it.
        run.Feature(Features.F_TXT_Underline, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        run.FeatureEntries.ShouldNotContain((Features.F_TXT_Strike, FeatureStatus.Rendered));
    }

    [Fact]
    public void A_cell_whose_accounting_rule_was_dropped_records_only_the_strike()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // The same seam from the other side, and this one needs no special face: the accounting span
        // is an input (FS-03 §8.5 is what will compute it), and a caller that has none passes
        // CellContentSpan.Unavailable. The strike spans the run's own advance, so it survives.
        IReadOnlyList<IrOp> ops = run.Decorator.Decorate(
            new DecoratedSegment(
                run.ShapeText("A"),
                [new RunDecoration(UnderlineKind.DoubleAccounting, Strike: true)],
                CellContentSpan.Unavailable),
            TestLocations.Cell);

        ops.OfType<IrFillRectOp>().ShouldHaveSingleItem().Rect.Y.ShouldBeLessThan(0.0);

        run.Feature(Features.F_TXT_Strike, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        run.FeatureEntries.ShouldNotContain((Features.F_TXT_Underline, FeatureStatus.Rendered));
    }

    [Fact]
    public void Only_the_accounting_kinds_read_the_supplied_span()
    {
        // The falsifiable half of "the span is an input": moving it must not move the other three
        // decorations by so much as a rounding.
        var elsewhere = new CellContentSpan(1000.0, 2000.0);

        foreach (RunDecoration decoration in (ReadOnlySpan<RunDecoration>)[
            new(UnderlineKind.Single, Strike: false),
            new(UnderlineKind.Double, Strike: false),
            new(UnderlineKind.None, Strike: true)])
        {
            Rects(decoration, span: elsewhere).ShouldBe(Rects(decoration));
        }

        Rects(new RunDecoration(UnderlineKind.SingleAccounting, Strike: false), span: elsewhere)
            .ShouldNotBe(Rects(new RunDecoration(UnderlineKind.SingleAccounting, Strike: false)));
    }

    [Fact]
    public void A_run_that_shaped_to_nothing_is_not_decorated()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // FS-06 §6.1 strips C0 controls, so this run contributes no op at all — and a rule under it
        // would be a rule under nothing, at a position no glyph established. The stance
        // TextShaper.ShapeSegment already takes for a shaped run that came back with no glyphs.
        ShapedLine line = run.Shaper.Shape(
            [ShapedRuns.Of(""), ShapedRuns.Of("A")],
            TestLocations.Cell);

        line.Ops.ShouldHaveSingleItem();
        line.RunAdvancesPt.Count.ShouldBe(2);

        IReadOnlyList<IrOp> ops = run.Decorator.Decorate(
            new DecoratedSegment(
                line,
                [new RunDecoration(UnderlineKind.Double, Strike: true), RunDecoration.None],
                Span),
            TestLocations.Cell);

        ops.ShouldHaveSingleItem().ShouldBeOfType<IrTextOp>();
        run.Feature(Features.F_TXT_Underline, FeatureStatus.Rendered).ShouldBeNull();
        run.Feature(Features.F_TXT_Strike, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void A_segment_that_draws_nothing_records_nothing()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedLine line = run.ShapeText("A");
        run.Decorator.Decorate(new DecoratedSegment(line, [RunDecoration.None], Span), TestLocations.Cell)
            .ShouldHaveSingleItem()
            .ShouldBeOfType<IrTextOp>();

        // FS-09 §6 makes `rendered` the claim that a decision went the FS's way; an undecorated cell
        // did not exercise §8 and an entry for it would say a rule had been drawn.
        run.FeatureEntries.ShouldNotContain((Features.F_TXT_Underline, FeatureStatus.Rendered));
        run.FeatureEntries.ShouldNotContain((Features.F_TXT_Strike, FeatureStatus.Rendered));
    }

    [Fact]
    public void The_features_are_recorded_once_per_cell_however_many_segments_it_has()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // A cell FS-03 wrapped over three lines is one underlined cell, not three. FS-09 §6 counts
        // occurrences, so the cadence is what the count means.
        DecoratedSegment[] segments =
        [
            .. Enumerable.Range(0, 3).Select(_ => new DecoratedSegment(
                run.ShapeText("A"),
                [new RunDecoration(UnderlineKind.Single, Strike: true)],
                Span)),
        ];

        run.Decorator.DecorateCell(segments, TestLocations.Cell).Count.ShouldBe(3);

        run.Feature(Features.F_TXT_Underline, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        run.Feature(Features.F_TXT_Strike, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);

        // A second cell is a second occurrence of the same aggregate entry, with a second location.
        run.Decorator.DecorateCell(
            [new DecoratedSegment(run.ShapeText("A"), [new RunDecoration(UnderlineKind.Single, false)], Span)],
            TestLocations.OtherCell);

        FeatureEntry underline = run.Feature(Features.F_TXT_Underline, FeatureStatus.Rendered).ShouldNotBeNull();
        underline.Count.ShouldBe(2);
        run.Feature(Features.F_TXT_Strike, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void The_two_features_are_independent()
    {
        using var run = new ShaperRun(TestOptions.Default);

        run.Decorator.Decorate(
            new DecoratedSegment(run.ShapeText("A"), [new RunDecoration(UnderlineKind.None, true)], Span),
            TestLocations.Cell);

        run.Feature(Features.F_TXT_Strike, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        run.Feature(Features.F_TXT_Underline, FeatureStatus.Rendered).ShouldBeNull();

        // No warning either way: FS-06's W5xxx table has no code for a decoration (FS-00 §8), and a
        // rule drawn per §8 is faithful rendering.
        run.Report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void The_status_is_rendered_even_though_the_accounting_rows_are_provisional()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // FS-09 §3's `approximated` is for a conversion that deviated from the FS, not for one that
        // followed an FS whose own number is still to be measured (FS-06 OPEN-5). The same
        // distinction TextShaper draws for §7's OPEN-4 factors and §5's OPEN-2 padding.
        run.Decorator.Decorate(
            new DecoratedSegment(
                run.ShapeText("A"),
                [new RunDecoration(UnderlineKind.DoubleAccounting, Strike: false)],
                Span),
            TestLocations.Cell);

        run.FeatureEntries.ShouldContain((Features.F_TXT_Underline, FeatureStatus.Rendered));
        run.FeatureEntries.ShouldNotContain((Features.F_TXT_Underline, FeatureStatus.Approximated));
    }

    [Fact]
    public void An_empty_cell_is_no_ops_and_no_entries()
    {
        using var run = new ShaperRun(TestOptions.Default);

        run.Decorator.DecorateCell([], TestLocations.Cell).ShouldBeEmpty();
        run.FeatureEntries.ShouldBeEmpty();
    }

    [Fact]
    public void The_boundary_refuses_a_null_argument()
    {
        using var run = new ShaperRun(TestOptions.Default);
        ShapedLine line = run.ShapeText("A");

        Should.Throw<ArgumentNullException>(() => new TextDecorator(null!));
        Should.Throw<ArgumentNullException>(() => run.Decorator.Decorate(null!, TestLocations.Cell));
        Should.Throw<ArgumentNullException>(() => run.Decorator.DecorateCell(null!, TestLocations.Cell));
        Should.Throw<ArgumentNullException>(() => run.Decorator.Decorate(
            new DecoratedSegment(line, [RunDecoration.None], Span),
            null!));
        Should.Throw<ArgumentNullException>(() => run.Decorator.Decorate(
            new DecoratedSegment(null!, [RunDecoration.None], Span),
            TestLocations.Cell));
        Should.Throw<ArgumentNullException>(() => run.Decorator.Decorate(
            new DecoratedSegment(line, null!, Span),
            TestLocations.Cell));
        Should.Throw<ArgumentNullException>(() => run.Decorator.DecorateCell([null!], TestLocations.Cell));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    public void The_boundary_refuses_a_decoration_list_of_the_wrong_length(int count)
    {
        using var run = new ShaperRun(TestOptions.Default);

        // The one mistake this shape admits, and the one that would otherwise fail silently and
        // plausibly: the list is index-aligned with the styled runs, so a lost or extra entry
        // decorates the wrong run. Three styled runs here, so 0, 2 and 4 are all wrong — and the
        // correct length of three is asserted after the refusal, so the theory cannot pass by
        // refusing everything.
        ShapedLine line = run.Shape(ShapedRuns.Of("A"), ShapedRuns.Of("B"), ShapedRuns.Of("C"));
        RunDecoration[] decorations = [.. Enumerable.Repeat(RunDecoration.None, count)];

        ArgumentException thrown = Should.Throw<ArgumentException>(() => run.Decorator.Decorate(
            new DecoratedSegment(line, decorations, Span),
            TestLocations.Cell));

        thrown.ParamName.ShouldBe("segments");
        thrown.Message.ShouldContain("index-aligned");

        run.Decorator.Decorate(
            new DecoratedSegment(line, [.. Enumerable.Repeat(RunDecoration.None, 3)], Span),
            TestLocations.Cell)
            .Count.ShouldBe(3);
    }

    [Theory]
    [InlineData(double.NaN, 10.0)]
    [InlineData(double.PositiveInfinity, 10.0)]
    [InlineData(double.NegativeInfinity, 10.0)]
    [InlineData(0.0, double.NaN)]
    [InlineData(0.0, double.PositiveInfinity)]
    [InlineData(0.0, -0.001)]
    [InlineData(0.0, -10.0)]
    public void The_boundary_refuses_an_unusable_accounting_span(double xPt, double widthPt)
    {
        using var run = new ShaperRun(TestOptions.Default);

        // A NaN or an inside-out rectangle would reach the IR and be rejected by FS-08 §7 far
        // downstream of the call that caused it. Checked whichever kind the runs ask for, because
        // the span is a property of the segment rather than of a run.
        Should.Throw<ArgumentOutOfRangeException>(() => run.Decorator.Decorate(
            new DecoratedSegment(run.ShapeText("A"), [RunDecoration.None], new CellContentSpan(xPt, widthPt)),
            TestLocations.Cell))
            .ParamName.ShouldBe("segments");
    }

    [Fact]
    public void A_negative_span_origin_is_accepted_because_a_content_box_can_start_left_of_a_segment()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // The counterpart to the case above: FS-03's content box begins at the cell's inset, and a
        // centred segment begins to the right of it, so a negative x is a real span and not a
        // defect. Only the width is a length (FS-00 §6).
        IReadOnlyList<IrOp> ops = run.Decorator.Decorate(
            new DecoratedSegment(
                run.ShapeText("A"),
                [new RunDecoration(UnderlineKind.SingleAccounting, Strike: false)],
                new CellContentSpan(-40.0, 80.0)),
            TestLocations.Cell);

        ops.OfType<IrFillRectOp>().ShouldHaveSingleItem().Rect.X.ShouldBe(-40.0);
    }

    [Fact]
    public void The_boundary_refuses_an_undefined_underline_kind()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // FS-01 §5's enum has five members; a cast integer is not one of them. Refused where the
        // switch is, so the ParamName is the geometry's own parameter rather than a second loop's.
        Should.Throw<ArgumentOutOfRangeException>(() => run.Decorator.Decorate(
            new DecoratedSegment(
                run.ShapeText("A"),
                [new RunDecoration((UnderlineKind)99, Strike: false)],
                Span),
            TestLocations.Cell));
    }

    [Fact]
    public void Decorating_reads_no_culture()
    {
        // FS-00 §3 R4 makes the output a function of the input and the options alone. Nothing here
        // formats a number, but the assertion is cheap and the property is one a later change could
        // break without noticing — the same case every suite in this project with an output worth
        // pinning carries.
        byte[] invariant = Decorate();
        TestCultures.In(TestCultures.CommaDecimal, () => Decorate().ShouldBe(invariant));
        TestCultures.In(TestCultures.TurkishI, () => Decorate().ShouldBe(invariant));

        byte[] Decorate()
        {
            using var inner = new ShaperRun(TestOptions.Default);
            ShapedLine line = inner.ShapeText("Underlined");
            return ShapedIr.CanonicalOps(
                inner.Resolver,
                inner.Decorator.Decorate(
                    new DecoratedSegment(line, [new RunDecoration(UnderlineKind.Double, true)], Span),
                    TestLocations.Cell));
        }
    }

    [Fact]
    public void The_decoration_value_types_default_to_drawing_nothing()
    {
        RunDecoration.None.ShouldBe(default(RunDecoration));
        RunDecoration.None.Underline.ShouldBe(UnderlineKind.None);
        RunDecoration.None.Strike.ShouldBeFalse();
        RunDecoration.None.Draws.ShouldBeFalse();

        new RunDecoration(UnderlineKind.Single, Strike: false).Draws.ShouldBeTrue();
        new RunDecoration(UnderlineKind.None, Strike: true).Draws.ShouldBeTrue();

        CellContentSpan.Unavailable.ShouldBe(default(CellContentSpan));
        CellContentSpan.Unavailable.WidthPt.ShouldBe(0.0);
    }

    [Fact]
    public void The_metrics_come_from_the_face_that_drew_the_runs_first_glyph()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // FS-06 §8 says which fields a rule is measured from and not which face's, which is
        // FS-06 OPEN-15. What is pinned here is the reading implemented: a run drawn with the
        // resolved face is measured with that face's own metrics, so the rule this suite's arithmetic
        // predicts from FontMeasurement.ReadMetrics is the rule that is emitted.
        ShapedLine line = run.ShapeText("A");
        FontMetrics metrics = FontMeasurement.ReadMetrics(run.Resolver.GetFace(0));

        IrRect rule = run.Decorator.Decorate(
            new DecoratedSegment(line, [new RunDecoration(UnderlineKind.Single, Strike: false)], Span),
            TestLocations.Cell)
            .OfType<IrFillRectOp>()
            .ShouldHaveSingleItem()
            .Rect;

        rule.Y.ShouldBe(Math.Abs(metrics.UnderlinePos) * ShapedRuns.SizePt);
        rule.H.ShouldBe(Math.Max(
            metrics.UnderlineThickness * ShapedRuns.SizePt,
            DecorationGeometry.MinimumUnderlineThicknessPt));
    }

    /// <summary>
    /// FS-06 §8's table for one decoration over <see cref="Round"/>, at a run 40 pt wide starting at
    /// <c>x = 3</c> on the baseline.
    /// </summary>
    /// <remarks>
    /// The geometry, reached directly rather than through <see cref="TextDecorator"/>: the table is a
    /// function of the metrics and the run's placement, and a suite that had to shape text first
    /// could only ever exercise it at a bundled face's four numbers.
    /// </remarks>
    /// <param name="decoration">What the run asks for.</param>
    /// <param name="sizePt">The run's effective size; <see cref="SizePt"/> unless a case is about the size.</param>
    /// <param name="advancePt">The run's advance width.</param>
    /// <param name="span">The accounting span.</param>
    /// <param name="metrics">The face's metrics.</param>
    /// <returns>The rects, in paint order.</returns>
    private static List<IrRect> Rects(
        RunDecoration decoration,
        double sizePt = SizePt,
        double advancePt = 40.0,
        CellContentSpan? span = null,
        FontMetrics? metrics = null) =>
        Decorated(decoration, sizePt, advancePt, span, metrics).Rects;

    /// <summary>
    /// The same call, with the answer the geometry gives about what it drew — the input to FS-06 §8's
    /// report.
    /// </summary>
    /// <param name="decoration">What the run asks for.</param>
    /// <param name="sizePt">The run's effective size.</param>
    /// <param name="advancePt">The run's advance width.</param>
    /// <param name="span">The accounting span.</param>
    /// <param name="metrics">The face's metrics.</param>
    /// <returns>The rects in paint order, and the kinds the geometry says it emitted.</returns>
    private static (List<IrRect> Rects, DrawnKinds Drawn) Decorated(
        RunDecoration decoration,
        double sizePt = SizePt,
        double advancePt = 40.0,
        CellContentSpan? span = null,
        FontMetrics? metrics = null)
    {
        List<IrOp> ops = [];
        DrawnKinds drawn = DecorationGeometry.Append(
            ops,
            decoration,
            metrics ?? Round,
            new DecoratedRun(
                XPt: 3.0,
                AdvancePt: advancePt,
                SizePt: sizePt,
                YBaselinePt: 0.0,
                Rgba: Rgba,
                ContentSpan: span ?? Span));

        foreach (IrOp op in ops)
        {
            op.ShouldBeOfType<IrFillRectOp>().Rgba.ShouldBe(Rgba);
        }

        return ([.. ops.Cast<IrFillRectOp>().Select(static rect => rect.Rect)], drawn);
    }

    /// <summary>
    /// A face covering <c>A</c> whose <c>OS/2.yStrikeoutSize</c> is zero, so FS-06 §8's strike height
    /// is zero at every size and the rule is dropped.
    /// </summary>
    /// <remarks>
    /// Written here rather than in <c>TextFixtures</c> for the reason
    /// <c>BidiDetectionTests.RtlFace</c> is: it is not a fixture, no committed workbook needs it, and
    /// it exists for one assertion — that a run which asked for both decorations and drew only the
    /// underline is reported as underlined and not as struck. No bundled face can stand in, because
    /// all eight state a non-zero strikeout size, and FS-06 §5 gives that field no fallback (unlike
    /// the cap- and x-heights), so a zero in the table is a zero in the metrics.
    /// </remarks>
    /// <returns>The font file.</returns>
    private static byte[] FlatStrikeFace()
    {
        ushort[] advances = new ushort[FlatStrikeGlyphCount];
        Array.Fill(advances, TextFixtures.Advance);

        byte[] name = SyntheticSfnt.NameTable(
            TextFixtures.WindowsName(1, FlatStrikeFamily),
            TextFixtures.WindowsName(2, "Regular"),
            TextFixtures.WindowsName(16, FlatStrikeFamily));

        return SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("OS/2", SyntheticSfnt.Os2(
                SyntheticSfnt.Os2VersionWithHeights,
                windowsAscent: 800,
                windowsDescent: 200,
                strikeoutSize: 0,
                strikeoutPosition: 250,
                xHeight: 500,
                capHeight: 700)),
            ("cmap", SyntheticSfnt.Cmap((
                SyntheticSfnt.WindowsPlatform,
                SyntheticSfnt.WindowsBmpEncoding,
                SyntheticSfnt.SegmentedSubtable(('A', 'A', FlatStrikeGlyph))))),
            ("glyf", []),
            ("head", SyntheticSfnt.Head(TextFixtures.UnitsPerEm, macStyle: 0)),
            ("hhea", SyntheticSfnt.Hhea(FlatStrikeGlyphCount)),
            ("hmtx", SyntheticSfnt.Hmtx(advances)),
            ("loca", SyntheticSfnt.Loca(FlatStrikeGlyphCount)),
            ("maxp", SyntheticSfnt.Maxp(FlatStrikeGlyphCount)),
            ("name", name),
            ("post", SyntheticSfnt.Post(underlinePosition: -100, underlineThickness: 50)));
    }
}
