using System.Globalization;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §9's four rules over the bundled font: grapheme clusters shaped in isolation, one
/// <c>lineHeightPt</c> of pitch per cluster, each cluster centred across the stack axis by its own
/// shaped advance, and cluster <c>k</c>'s baseline at
/// <c>stackTop + Ascent × sizePt + k × pitch</c>.
/// </summary>
/// <remarks>
/// <para>
/// The §7 counterpart is <see cref="VertAlignTests"/>, and this suite takes the same stance: every
/// number is checked against something outside this pipeline — <see cref="CarlitoTables"/>, read out
/// of the font's own binary — as well as against §9's rule restated. An assertion that only compared
/// the shaper to itself would pass on a stack whose pitch had quietly become an em.
/// </para>
/// <para>
/// The stack origin is a caller input (<see cref="VerticalStackOrigin"/>), so these tests supply the
/// two numbers <c>spec/fixtures/TXT/vertical-255</c> supplies and the unit assertions and the
/// fixture's golden describe one stack.
/// </para>
/// </remarks>
public sealed class VerticalStackTests
{
    /// <summary>Carlito's <c>lineHeightPt(11)</c>, from its own <c>hhea</c>: (1950 + 550 + 0) / 2048 × 11.</summary>
    private const double CarlitoPitchAt11Pt = 13.427734375;

    /// <summary>The arguments a stack must refuse, and the parameter each of them is about.</summary>
    /// <returns>One row per refusal.</returns>
    public static TheoryData<double, double, double, string> RefusedArguments() => new()
    {
        { double.NaN, TextFixtures.VerticalStackTopPt, TextFixtures.VerticalAxisXPt, "sizePt" },
        { 0.0, TextFixtures.VerticalStackTopPt, TextFixtures.VerticalAxisXPt, "sizePt" },
        { -11.0, TextFixtures.VerticalStackTopPt, TextFixtures.VerticalAxisXPt, "sizePt" },
        { double.PositiveInfinity, TextFixtures.VerticalStackTopPt, TextFixtures.VerticalAxisXPt, "sizePt" },
        { ShapedRuns.SizePt, double.NaN, TextFixtures.VerticalAxisXPt, "origin" },
        { ShapedRuns.SizePt, TextFixtures.VerticalStackTopPt, double.NaN, "origin" },
        { ShapedRuns.SizePt, double.NegativeInfinity, TextFixtures.VerticalAxisXPt, "origin" },
        { ShapedRuns.SizePt, TextFixtures.VerticalStackTopPt, double.PositiveInfinity, "origin" },
    };

    [Fact]
    public void The_pitch_is_FS_06_5s_line_height_of_the_requested_font()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = run.ShapeVertical(TextFixtures.VerticalStackText);

        FontMetrics metrics = FontMeasurement.ReadMetrics(run.Resolver.GetFace(0));
        stack.PitchPt.ShouldBe(metrics.LineHeightPt(ShapedRuns.SizePt));

        // And the same number read out of Carlito's own hhea rather than out of this pipeline, so
        // the two cannot drift into agreeing.
        stack.PitchPt.ShouldBe(CarlitoPitchAt11Pt, "(1950 + 550 + 0) / 2048 × 11");
    }

    [Fact]
    public void The_pitch_is_not_the_em_and_not_the_ascent()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = run.ShapeVertical(TextFixtures.VerticalStackText);

        // Two plausible wrong pitches, both near enough to look right on a page: the em, and the
        // ascent alone.
        FontMetrics metrics = FontMeasurement.ReadMetrics(run.Resolver.GetFace(0));
        stack.PitchPt.ShouldNotBe(ShapedRuns.SizePt);
        stack.PitchPt.ShouldNotBe(metrics.Ascent * ShapedRuns.SizePt);

        // The third — ascent + descent, dropping FS-06 §5's line gap — cannot be discriminated on a
        // bundled face this one can be built on: Carlito and Caladea both state hhea.lineGap 0, so
        // on either of them the two sums are the same number. ADR-018's Liberation Sans (67) and
        // Serif (87) do carry a gap — FontMetricsTests pins all twenty-six faces' fields — but a
        // face is not a dial, and the discriminating case wants the gap moved with everything else
        // held. The term is
        // therefore held one level down, where a metrics record can be given a gap to lose.
        metrics.LineGap.ShouldBe(0.0);
        VerticalStackGeometry.PitchPt(metrics with { LineGap = 0.25 }, ShapedRuns.SizePt)
            .ShouldBe(stack.PitchPt + (0.25 * ShapedRuns.SizePt));
    }

    [Fact]
    public void The_first_baseline_is_the_stack_top_plus_one_ascent()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = run.ShapeVertical(TextFixtures.VerticalStackText);

        FontMetrics metrics = FontMeasurement.ReadMetrics(run.Resolver.GetFace(0));
        double expected = TextFixtures.VerticalStackTopPt + (metrics.Ascent * ShapedRuns.SizePt);

        stack.Clusters[0].YBaselinePt.ShouldBe(expected);

        // Falsifiable against the two ways the term goes missing: a stack that started at its top
        // edge, and one that started an ascent above nothing.
        stack.Clusters[0].YBaselinePt.ShouldNotBe(TextFixtures.VerticalStackTopPt);
        stack.Clusters[0].YBaselinePt.ShouldNotBe(metrics.Ascent * ShapedRuns.SizePt);
    }

    [Fact]
    public void Every_baseline_is_the_first_plus_k_pitches()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // Nine clusters, so the multiply-versus-accumulate difference has room to show.
        ShapedVerticalText stack = run.ShapeVertical("abcdefghi");

        stack.Clusters.Count.ShouldBe(9);
        double first = stack.Clusters[0].YBaselinePt;
        for (int index = 0; index < stack.Clusters.Count; index++)
        {
            stack.Clusters[index].YBaselinePt.ShouldBe(
                first + (index * stack.PitchPt),
                FormattableString.Invariant($"cluster {index}"));
        }
    }

    [Fact]
    public void The_baseline_is_k_times_the_pitch_and_not_the_pitch_added_k_times()
    {
        // FS-06 §9 writes "k × pitch". Binary64 addition is not associative, so a loop carrying
        // `previous + pitch` forward is a different number the further down the stack it goes — this
        // is one pitch and ten steps where the two part company, and it is why VerticalStackGeometry
        // multiplies. The two agree for k = 0 and k = 1 always, which is exactly why a short fixture
        // would never see it.
        const double Pitch = 0.1;
        const int Steps = 10;

        double accumulated = 0.0;
        for (int step = 0; step < Steps; step++)
        {
            accumulated += Pitch;
        }

        VerticalStackGeometry.BaselinePt(0.0, Steps, Pitch).ShouldBe(Steps * Pitch);
        VerticalStackGeometry.BaselinePt(0.0, Steps, Pitch).ShouldNotBe(accumulated);
    }

    [Fact]
    public void Every_cluster_is_centred_on_the_axis_by_its_own_shaped_advance()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = run.ShapeVertical(TextFixtures.VerticalStackText);

        // The three advances read out of Carlito's hmtx, not out of this result: the composed é, and
        // the f and i that a horizontal line would have replaced with one ligature glyph.
        double[] expectedAdvances =
        [
            CarlitoTables.Pt(CarlitoTables.AdvanceSmallEAcute),
            CarlitoTables.Pt(CarlitoTables.AdvanceF),
            CarlitoTables.Pt(CarlitoTables.AdvanceI),
        ];

        stack.Clusters.Select(static cluster => cluster.AdvancePt).ShouldBe(expectedAdvances);

        for (int index = 0; index < stack.Clusters.Count; index++)
        {
            StackedCluster cluster = stack.Clusters[index];
            string where = FormattableString.Invariant($"cluster {index}");

            cluster.XPt.ShouldBe(TextFixtures.VerticalAxisXPt - (expectedAdvances[index] / 2.0), where);
            stack.Ops[cluster.FirstOp].XPt.ShouldBe(cluster.XPt, where);

            // The middle of the cluster is on the axis — the rule restated as what it is for.
            (cluster.XPt + (cluster.AdvancePt / 2.0)).ShouldBe(TextFixtures.VerticalAxisXPt, where);
        }

        // The three clusters have three different widths, so "centred" and "left-aligned on the
        // axis" are three different x values here rather than one.
        stack.Clusters.Select(static cluster => cluster.XPt).Distinct().Count().ShouldBe(3);
    }

    [Fact]
    public void A_multi_code_point_grapheme_is_one_cluster_at_one_baseline()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = run.ShapeVertical(TextFixtures.VerticalStackText);

        // Four code units, three clusters: the accent did not become a stack position of its own.
        TextFixtures.VerticalStackText.Length.ShouldBe(4);
        stack.Clusters.Count.ShouldBe(3);
        stack.Clusters[0].TextStart.ShouldBe(0);
        stack.Clusters[0].TextLength.ShouldBe(2);

        // And Carlito composed the pair into one glyph, so the cluster is one glyph at one baseline
        // rather than a bare e with an accent hanging off the bottom of it.
        IrTextOp op = stack.Ops[stack.Clusters[0].FirstOp];
        op.Unicode.ShouldBe(TextFixtures.VerticalStackText[..2]);
        op.Glyphs.ShouldHaveSingleItem().Gid.ShouldBe(CarlitoTables.SmallEAcute);
    }

    [Fact]
    public void A_pair_that_would_ligate_horizontally_does_not_ligate_across_a_cluster_boundary()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // The control: the same two characters in the same font, asked for its ligatures.
        using (ShapingFont font = CarlitoTables.Open())
        {
            font.Shape("fi", HarfBuzzSharp.Script.Latin, kerned: null).Infos.ShouldHaveSingleItem()
                .Codepoint.ShouldBe((uint)CarlitoTables.FiLigature);
        }

        ShapedVerticalText stack = run.ShapeVertical("fi");

        // Two clusters, two glyphs, neither of them the ligature — FS-06 §9's "no cross-cluster
        // ligatures". The control above is what makes this say something: without it, a font that
        // simply had no fi ligature would pass.
        stack.Clusters.Count.ShouldBe(2);
        Glyphs(stack).Select(static glyph => glyph.Gid).ShouldBe([CarlitoTables.SmallF, CarlitoTables.SmallI]);
        Glyphs(stack).ShouldNotContain(glyph => glyph.Gid == CarlitoTables.FiLigature);
    }

    [Fact]
    public void A_pair_that_would_kern_horizontally_is_not_kerned_across_a_cluster_boundary()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // The control: on a line that is kerned, GPOS kern pulls V towards A by 89 design units.
        ShapedLine horizontal = run.Shape(ShapedRuns.Of("AV") with { Kerned = true });
        horizontal.Ops.SelectMany(static op => op.Glyphs).First().AdvPt
            .ShouldBe(CarlitoTables.Pt(CarlitoTables.AdvanceA + CarlitoTables.KernAV));

        ShapedVerticalText stack = run.ShapeVertical("AV");

        // Stacked, the A is shaped with nothing after it, so its advance is the unkerned hmtx one —
        // and its centring is computed from that width rather than from a kerned one.
        stack.Clusters[0].AdvancePt.ShouldBe(CarlitoTables.Pt(CarlitoTables.AdvanceA));
        stack.Clusters[1].AdvancePt.ShouldBe(CarlitoTables.Pt(CarlitoTables.AdvanceV));
        stack.Clusters[0].AdvancePt.ShouldNotBe(horizontal.Ops[0].Glyphs[0].AdvPt);
    }

    [Fact]
    public void Every_cluster_emits_exactly_one_op_at_its_own_baseline()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = run.ShapeVertical(TextFixtures.VerticalStackText);

        // FS-06 §9 allows a merged emission with per-glyph dx/dy instead; this pins the choice
        // ShapedVerticalText documents, so a change to it has to come with the position-identity
        // assertion §9 asks for.
        stack.Ops.Count.ShouldBe(stack.Clusters.Count);
        for (int index = 0; index < stack.Clusters.Count; index++)
        {
            StackedCluster cluster = stack.Clusters[index];
            cluster.FirstOp.ShouldBe(index);
            cluster.OpCount.ShouldBe(1);
            stack.Ops[index].YBaselinePt.ShouldBe(cluster.YBaselinePt);
            stack.Ops[index].SizePt.ShouldBe(ShapedRuns.SizePt);
            stack.Ops[index].Rgba.ShouldBe(ShapedRuns.Rgba);
            stack.Ops[index].Dir.ShouldBe(IrTextDirection.Ltr);
        }
    }

    [Fact]
    public void The_ops_are_in_stack_order_top_to_bottom()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = run.ShapeVertical(TextFixtures.VerticalStackText);

        // y grows downwards (FS-00 §6), so paint order and reading order agree and each baseline is
        // strictly below the one before it.
        double[] baselines = [.. stack.Ops.Select(static op => op.YBaselinePt)];
        baselines.ShouldBe([.. baselines.Order()]);
        baselines.Distinct().Count().ShouldBe(baselines.Length);
    }

    [Fact]
    public void An_empty_cell_stacks_nothing_and_records_nothing()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = run.ShapeVertical(string.Empty);

        stack.Ops.ShouldBeEmpty();
        stack.Clusters.ShouldBeEmpty();
        stack.MissingGlyphCount.ShouldBe(0);
        run.Feature(Features.F_TXT_Vertical, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void Text_that_filtering_empties_stacks_nothing()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // FS-06 §6.1 drops C0 controls, and it runs before §9 cuts anything — so this cell has no
        // clusters rather than three clusters that draw nothing.
        ShapedVerticalText stack = run.ShapeVertical("\u0001\u0002\u0003");

        stack.Clusters.ShouldBeEmpty();
        stack.Ops.ShouldBeEmpty();
        run.Feature(Features.F_TXT_Vertical, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void A_tab_is_stacked_as_the_space_filtering_replaced_it_with()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = run.ShapeVertical("a\tb");

        // Three clusters, and the middle one is §6.1's U+0020 — the offsets this returns index the
        // filtered text, so a caller reading them against the stored string would be one out.
        stack.Clusters.Count.ShouldBe(3);
        stack.Ops[1].Unicode.ShouldBe(" ");
        stack.Clusters[1].TextStart.ShouldBe(1);
        stack.Clusters[1].AdvancePt.ShouldBe(CarlitoTables.Pt(CarlitoTables.AdvanceSpace));
    }

    [Fact]
    public void The_feature_entry_is_rendered_once_for_a_stacked_cell()
    {
        using var run = new ShaperRun(TestOptions.Default);

        run.ShapeVertical(TextFixtures.VerticalStackText);

        run.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_Resolution, FeatureStatus.Rendered),
            (Features.F_TXT_Shaping, FeatureStatus.Rendered),
            (Features.F_TXT_Vertical, FeatureStatus.Rendered),
        ]);

        // One occurrence for the cell, not one per cluster: §9's subject is the cell.
        run.Feature(Features.F_TXT_Vertical, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        run.Report.Warnings.ShouldBeEmpty();
    }

    /// <summary>
    /// FS-06 §9's list, sign by sign, in a stack of three where nothing else is on it. Excel turns each
    /// of them by a quarter and this engine does not, so the report has to say it for each.
    /// </summary>
    [Fact]
    public void A_stack_with_a_sign_Excel_turns_is_approximated()
    {
        const string turned =
            "()<>[]{}‐―‥…←↑→↓∥、。〈〉《》「」『』【】〓〔〕〖〗ぁぃぅぇぉっゃゅょゎァィゥェォッャュョヮヵヶー（）＝［］＿｛｜｝～｢｣ｰ￣";
        turned.Length.ShouldBe(71);

        foreach (char sign in turned)
        {
            using var run = new ShaperRun(TestOptions.Default);

            run.ShapeVertical($"a{sign}b");

            FeatureEntry entry = run.Feature(Features.F_TXT_Vertical, FeatureStatus.Approximated)
                .ShouldNotBeNull($"U+{(int)sign:X4}");
            entry.Count.ShouldBe(1, $"U+{(int)sign:X4}");
            entry.Detail.ShouldBe(
                "Excel turns some signs of stacked text by a quarter, among them round, square and curly brackets, "
                + "the long vowel mark and most small kana; here they are not turned (FS-06 §9).");
            run.Feature(Features.F_TXT_Vertical, FeatureStatus.Rendered).ShouldBeNull($"U+{(int)sign:X4}");
        }
    }

    /// <summary>
    /// The neighbours of that list, which Excel leaves upright as this engine does: other dashes, the wide
    /// colon, comma and point, quotation marks, wide angle brackets, the vertical bar, kana of full size.
    /// </summary>
    [Fact]
    public void A_stack_with_a_sign_Excel_leaves_upright_is_rendered()
    {
        foreach (char sign in "-–—－−：；，．・“”‘’＜＞|~〜/=_:;,.あア")
        {
            using var run = new ShaperRun(TestOptions.Default);

            run.ShapeVertical($"a{sign}b");

            run.Feature(Features.F_TXT_Vertical, FeatureStatus.Rendered).ShouldNotBeNull($"U+{(int)sign:X4}");
            run.Feature(Features.F_TXT_Vertical, FeatureStatus.Approximated).ShouldBeNull($"U+{(int)sign:X4}");
        }
    }

    [Fact]
    public void A_line_of_text_with_a_sign_Excel_turns_in_a_stack_says_nothing_about_stacks()
    {
        using var run = new ShaperRun(TestOptions.Default);

        run.ShapeText("a(b)");

        run.FeatureEntries.ShouldNotContain((Features.F_TXT_Vertical, FeatureStatus.Approximated));
    }

    [Fact]
    public void Missing_glyphs_are_counted_and_warned_once_for_the_whole_stack()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // Three CJK characters, three clusters, no covering font — FS-06 §6.7's count is per cell,
        // so a stack is one warning and not one per cluster.
        ShapedVerticalText stack = run.ShapeVertical("中文中");

        stack.Clusters.Count.ShouldBe(3);
        stack.MissingGlyphCount.ShouldBe(3);
        run.Warnings(TextWarnings.MissingGlyphs).ShouldHaveSingleItem();
        run.Feature(Features.F_TXT_Shaping, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);

        // §10's detection reaches a stacked cell exactly as it reaches a horizontal one.
        run.Warnings(TextWarnings.CjkTextDetected).ShouldHaveSingleItem();
    }

    [Fact]
    public void The_pitch_is_the_requested_fonts_whatever_face_a_cluster_fell_back_to()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText covered = run.ShapeVertical("abc");
        ShapedVerticalText uncovered = run.ShapeVertical("中文中");

        // FS-06 §9 states one pitch per stack, from the size the run asked for and the Ascent of the
        // font §1 resolved — so a cluster the §6.4 chain drew elsewhere does not change the spacing,
        // and a sheet's stacks do not space differently depending on the machine's font set.
        uncovered.PitchPt.ShouldBe(covered.PitchPt);
        uncovered.PitchPt.ShouldBe(CarlitoPitchAt11Pt);
    }

    [Fact]
    public void Right_to_left_text_in_a_stack_is_detected_and_reported_once()
    {
        using var run = new ShaperRun(TestOptions.Default);

        run.ShapeVertical(TextFixtures.HebrewText);

        // §6.3's cadence is per cell and a stack is one cell. The stacking is unaffected: §9 places
        // clusters top to bottom whatever direction their script reads.
        run.Warnings(TextWarnings.RightToLeftDetected).ShouldHaveSingleItem();
        run.Feature(Features.F_TXT_Rtl, FeatureStatus.Unsupported).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void The_stack_top_and_the_axis_are_taken_from_the_caller_and_nowhere_else()
    {
        using var run = new ShaperRun(TestOptions.Default);

        var moved = new VerticalStackOrigin(
            TextFixtures.VerticalStackTopPt + 100.0,
            TextFixtures.VerticalAxisXPt - 40.0);

        ShapedVerticalText at = run.ShapeVertical(TextFixtures.VerticalStackText);
        ShapedVerticalText elsewhere = run.ShapeVertical(TextFixtures.VerticalStackText, origin: moved);

        // The whole stack translates and nothing else about it changes — the pitch, the advances and
        // the glyphs are the text's, and only the origin is the caller's.
        elsewhere.PitchPt.ShouldBe(at.PitchPt);
        for (int index = 0; index < at.Clusters.Count; index++)
        {
            elsewhere.Clusters[index].YBaselinePt.ShouldBe(at.Clusters[index].YBaselinePt + 100.0);
            elsewhere.Clusters[index].XPt.ShouldBe(at.Clusters[index].XPt - 40.0);
            elsewhere.Clusters[index].AdvancePt.ShouldBe(at.Clusters[index].AdvancePt);
        }
    }

    [Fact]
    public void Stacking_the_same_cell_twice_produces_the_same_bytes()
    {
        Stack().ShouldBe(Stack());

        static byte[] Stack()
        {
            using var run = new ShaperRun(TestOptions.Default);
            return ShapedIr.Canonical(run.Resolver, run.ShapeVertical(TextFixtures.VerticalStackText));
        }
    }

    [Theory]
    [InlineData(TestCultures.CommaDecimal)]
    [InlineData(TestCultures.TurkishI)]
    public void The_stack_is_the_same_under_every_culture(string culture)
    {
        // The §6 counterpart is ShapingCultureTests, and §9 adds a surface of its own: grapheme
        // segmentation. UAX#29's boundaries are a property of the text and the annex states no
        // tailoring here, so a segmenter that had picked up the ambient culture would show as a
        // different cluster count under tr-TR — where the dotted and dotless i differ — before it
        // ever showed as a different advance.
        byte[] invariant = TestCultures.In(CultureInfo.InvariantCulture.Name, StackToCanonicalIr);

        TestCultures.In(culture, () => StackToCanonicalIr().ShouldBe(invariant));

        static byte[] StackToCanonicalIr()
        {
            using var run = new ShaperRun(TestOptions.Default);
            return ShapedIr.Canonical(
                run.Resolver,
                run.ShapeVertical(TextFixtures.VerticalStackText + "\u0130i"));
        }
    }

    [Theory]
    [MemberData(nameof(RefusedArguments))]
    public void A_stack_refuses_a_size_or_an_origin_that_is_not_a_number(
        double sizePt,
        double stackTopPt,
        double axisXPt,
        string parameterName)
    {
        using var run = new ShaperRun(TestOptions.Default);

        // Refused at the boundary rather than propagated: a NaN reaches every baseline and every x
        // of the stack, and the IR validator would then report a non-finite value from a stage that
        // had already returned successfully.
        Should.Throw<ArgumentOutOfRangeException>(() => run.Shaper.ShapeVertical(
            TextFixtures.VerticalStackText,
            new FontKey(ShapedRuns.BundledFamily, Bold: false, Italic: false),
            sizePt,
            ShapedRuns.Rgba,
            new VerticalStackOrigin(stackTopPt, axisXPt),
            TestLocations.Cell))
            .ParamName.ShouldBe(parameterName);

        // Nothing was recorded for the refused call — a partial report is worse than a refusal.
        run.Report.Warnings.ShouldBeEmpty();
        run.FeatureEntries.ShouldBeEmpty();
    }

    [Fact]
    public void A_stack_refuses_a_missing_text_font_or_location()
    {
        using var run = new ShaperRun(TestOptions.Default);
        var font = new FontKey(ShapedRuns.BundledFamily, Bold: false, Italic: false);

        Should.Throw<ArgumentNullException>(() => run.Shaper.ShapeVertical(
            null!, font, ShapedRuns.SizePt, ShapedRuns.Rgba, ShapedRuns.StackOrigin, TestLocations.Cell));
        Should.Throw<ArgumentNullException>(() => run.Shaper.ShapeVertical(
            "a", null!, ShapedRuns.SizePt, ShapedRuns.Rgba, ShapedRuns.StackOrigin, TestLocations.Cell));
        Should.Throw<ArgumentNullException>(() => run.Shaper.ShapeVertical(
            "a", font, ShapedRuns.SizePt, ShapedRuns.Rgba, ShapedRuns.StackOrigin, null!));
        Should.Throw<ArgumentException>(() => run.Shaper.ShapeVertical(
            "a",
            new FontKey("   ", Bold: false, Italic: false),
            ShapedRuns.SizePt,
            ShapedRuns.Rgba,
            ShapedRuns.StackOrigin,
            TestLocations.Cell));
    }

    [Fact]
    public void A_disposed_shaper_refuses_to_stack()
    {
        var run = new ShaperRun(TestOptions.Default);
        run.Dispose();

        Should.Throw<ObjectDisposedException>(() => run.ShapeVertical(TextFixtures.VerticalStackText));
    }

    /// <summary>Every glyph of a stack, in paint order.</summary>
    /// <param name="stack">The stack.</param>
    /// <returns>The glyphs.</returns>
    private static IReadOnlyList<IrGlyph> Glyphs(ShapedVerticalText stack) =>
        [.. stack.Ops.SelectMany(static op => op.Glyphs)];
}
