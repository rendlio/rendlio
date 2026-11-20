using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §8 over §9's output — <c>TextDecorator.DecorateStack</c>, which is §8's rules applied to the
/// one <c>TextRun</c> per cluster a vertical stack emits.
/// </summary>
/// <remarks>
/// <para>
/// <b>A composition of two stated rules and not a third rule</b>, which is what these tests are
/// about: §8's first sentence is "all decorations are emitted as <c>FillRect</c> ops <b>after</b> the
/// corresponding <c>TextRun</c>" and §9 emits a stack "as one <c>TextRun</c> per cluster", so the
/// corresponding run of a stacked cell is a cluster. Every rectangle here comes out of
/// <c>DecorationGeometry</c> — the same table <see cref="DecorationTests"/> holds against Carlito's
/// own binary — so what is measured is which run each rule was built from and where it landed, never
/// the table a second time.
/// </para>
/// <para>
/// The caller is FS-03 §8.6's stacked branch, which shapes at the stack's own origin and translates
/// afterwards; the span it passes is therefore in the stack's coordinates, which is the convention
/// <see cref="CellContentSpan"/> already states for a segment.
/// </para>
/// </remarks>
public sealed class DecoratedStackTests
{
    /// <summary>A single underline — the kind whose span is the run's own advance.</summary>
    private static readonly RunDecoration Single = new(UnderlineKind.Single, Strike: false);

    /// <summary>An accounting kind, whose span is the caller's.</summary>
    private static readonly RunDecoration Accounting = new(UnderlineKind.SingleAccounting, Strike: false);

    /// <summary>A content box wide enough to be told from any cluster's advance.</summary>
    private static readonly CellContentSpan Span = new(-9.0, 120.0);

    [Fact]
    public void Each_clusters_rules_follow_that_clusters_own_ops()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = run.ShapeVertical(TextFixtures.VerticalStackText);
        IReadOnlyList<IrOp> ops = run.Decorator.DecorateStack(stack, Single, Span, TestLocations.Cell);

        // The stack's own ops, in the stack's own order, with one rect appended after each cluster.
        stack.Clusters.Count.ShouldBeGreaterThan(1, "the subject needs several clusters");
        ops.OfType<IrTextOp>().ShouldBe(stack.Ops);
        ops.Count.ShouldBe(stack.Ops.Count + stack.Clusters.Count);

        // And each rule is built from the cluster it follows — its advance, its origin, its baseline
        // and its colour. A decorator that had taken the stack's first baseline for every cluster,
        // or the widest advance for every span, would put every rule under the top cluster.
        int at = 0;
        for (int index = 0; index < stack.Clusters.Count; index++)
        {
            StackedCluster cluster = stack.Clusters[index];
            for (int op = 0; op < cluster.OpCount; op++)
            {
                ops[at++].ShouldBeOfType<IrTextOp>();
            }

            IrFillRectOp rule = ops[at++].ShouldBeOfType<IrFillRectOp>();
            rule.Rect.X.ShouldBe(cluster.XPt, 1e-12, $"cluster {index}");
            rule.Rect.W.ShouldBe(cluster.AdvancePt, 1e-12, $"cluster {index}");
            rule.Rect.Y.ShouldBeGreaterThan(cluster.YBaselinePt, $"cluster {index}");
            rule.Rgba.ShouldBe(stack.Ops[cluster.FirstOp].Rgba, $"cluster {index}");
        }

        at.ShouldBe(ops.Count);
    }

    [Fact]
    public void The_rules_travel_down_the_stack_with_the_glyphs()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = run.ShapeVertical(TextFixtures.VerticalStackText);
        IReadOnlyList<IrFillRectOp> rules =
        [
            .. run.Decorator.DecorateStack(stack, Single, Span, TestLocations.Cell).OfType<IrFillRectOp>(),
        ];

        rules.Count.ShouldBe(stack.Clusters.Count);

        // One pitch apart, exactly — the same distance §9 put the baselines at, since §8's offset
        // from a baseline is a function of the size and every cluster of one stack shares it.
        for (int index = 1; index < rules.Count; index++)
        {
            (rules[index].Rect.Y - rules[index - 1].Rect.Y).ShouldBe(stack.PitchPt, 1e-9, $"cluster {index}");
        }
    }

    [Fact]
    public void An_accounting_kind_takes_the_callers_span_and_the_ordinary_kinds_do_not()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = run.ShapeVertical(TextFixtures.VerticalStackText);

        IrFillRectOp accounting = run.Decorator
            .DecorateStack(stack, Accounting, Span, TestLocations.Cell)
            .OfType<IrFillRectOp>()
            .First();

        accounting.Rect.X.ShouldBe(Span.XPt, 1e-12);
        accounting.Rect.W.ShouldBe(Span.WidthPt, 1e-12);

        // The same stack under `single`: the span is the cluster's own advance, which is nothing like
        // the box. That difference is the whole of what makes the span an input rather than a
        // derivation (FS-06 §8, `CellContentSpan`).
        IrFillRectOp single = run.Decorator
            .DecorateStack(stack, Single, Span, TestLocations.Cell)
            .OfType<IrFillRectOp>()
            .First();

        single.Rect.W.ShouldBe(stack.Clusters[0].AdvancePt, 1e-12);
        single.Rect.W.ShouldBeLessThan(accounting.Rect.W);
    }

    [Fact]
    public void An_accounting_kind_over_no_content_box_draws_no_rule_and_records_nothing()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = run.ShapeVertical(TextFixtures.VerticalStackText);

        // `CellContentSpan.Unavailable` is a real span of zero width and not a sentinel, so a caller
        // that asked for an accounting kind without a content box gets no rule — visible at once,
        // rather than a silently mis-placed one. The report is silent too, which is why the caller
        // owes the diagnostic at the moment it decides it has no box (FS-00 §10).
        IReadOnlyList<IrOp> ops = run.Decorator.DecorateStack(
            stack, Accounting, CellContentSpan.Unavailable, TestLocations.Cell);

        ops.OfType<IrFillRectOp>().ShouldBeEmpty();
        ops.ShouldBe(stack.Ops);
        run.Feature(Features.F_TXT_Underline, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void A_stack_that_asks_for_nothing_comes_back_as_its_own_ops_and_records_nothing()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = run.ShapeVertical(TextFixtures.VerticalStackText);
        IReadOnlyList<IrOp> ops = run.Decorator.DecorateStack(
            stack, RunDecoration.None, CellContentSpan.Unavailable, TestLocations.Cell);

        // Exactly the stack's ops, in the stack's own order — the equivalence FS-03 §8.6's pass
        // relies on when it skips the decorator for an undecorated cell.
        ops.ShouldBe(stack.Ops);
        run.Feature(Features.F_TXT_Underline, FeatureStatus.Rendered).ShouldBeNull();
        run.Feature(Features.F_TXT_Strike, FeatureStatus.Rendered).ShouldBeNull();
    }

    [Fact]
    public void A_segment_whose_every_run_asks_for_nothing_comes_back_as_its_own_ops()
    {
        using var run = new ShaperRun(TestOptions.Default);

        // The horizontal half of the same equivalence, over a segment of SEVERAL runs — which is the
        // shape the single-run case cannot speak for. FS-03 §8.6's cell pass skips the decorator
        // outright for a cell no run of which asks for a rule, and what that shortcut has to leave
        // unchanged is the op list: §6 emits one styled run's ops consecutively and §8 walks the runs
        // in the same order, so the two orders are one. A decorator that regrouped would make an
        // undecorated cell and a decorated one disagree about paint order for the same glyphs.
        ShapedLine line = run.Shape(
            ShapedRuns.Of("first"),
            ShapedRuns.Of("second"),
            ShapedRuns.Of("third"));

        line.RunAdvancesPt.Count.ShouldBe(3, "the subject needs several styled runs");

        run.Decorator.Decorate(
            new DecoratedSegment(
                line,
                [.. Enumerable.Repeat(RunDecoration.None, line.RunAdvancesPt.Count)],
                CellContentSpan.Unavailable),
            TestLocations.Cell)
            .ShouldBe(line.Ops);
    }

    [Fact]
    public void The_entry_is_the_cells_and_is_recorded_once_per_kind()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = run.ShapeVertical(TextFixtures.VerticalStackText);
        run.Decorator.DecorateStack(
            stack,
            new RunDecoration(UnderlineKind.Double, Strike: true),
            Span,
            TestLocations.Cell);

        // A stack of several clusters draws several rules of each kind and is still one decorated
        // cell: FS-09 §6 aggregates by (id, status) with locations, and the entry says a cell was
        // decorated rather than how many rules were in it.
        run.Feature(Features.F_TXT_Underline, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
        run.Feature(Features.F_TXT_Strike, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void Two_calls_over_one_stack_produce_the_same_ops()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = run.ShapeVertical(TextFixtures.VerticalStackText);

        run.Decorator.DecorateStack(stack, Single, Span, TestLocations.Cell)
            .ShouldBe(run.Decorator.DecorateStack(stack, Single, Span, TestLocations.Cell));
    }

    [Fact]
    public void The_boundary_refuses_what_it_cannot_draw()
    {
        using var run = new ShaperRun(TestOptions.Default);

        ShapedVerticalText stack = run.ShapeVertical(TextFixtures.VerticalStackText);

        Should.Throw<ArgumentNullException>(() =>
            run.Decorator.DecorateStack(null!, Single, Span, TestLocations.Cell));
        Should.Throw<ArgumentNullException>(() =>
            run.Decorator.DecorateStack(stack, Single, Span, null!));

        // The kind is checked at the boundary rather than only where the table switches on it, so a
        // refusal is a refusal rather than a half-decorated cell (`TextDecorator.Validate`'s reason).
        Should.Throw<ArgumentOutOfRangeException>(() =>
            run.Decorator.DecorateStack(stack, new RunDecoration((UnderlineKind)99, Strike: false), Span, TestLocations.Cell))
            .ParamName.ShouldBe("decoration");

        // A NaN or an inside-out span would reach the IR as a rectangle FS-08 §7 rejects far
        // downstream of the call that caused it.
        Should.Throw<ArgumentOutOfRangeException>(() =>
            run.Decorator.DecorateStack(stack, Accounting, new CellContentSpan(double.NaN, 10.0), TestLocations.Cell))
            .ParamName.ShouldBe("contentSpan");
        Should.Throw<ArgumentOutOfRangeException>(() =>
            run.Decorator.DecorateStack(stack, Accounting, new CellContentSpan(0.0, -1.0), TestLocations.Cell))
            .ParamName.ShouldBe("contentSpan");
        Should.Throw<ArgumentOutOfRangeException>(() =>
            run.Decorator.DecorateStack(stack, Accounting, new CellContentSpan(0.0, double.PositiveInfinity), TestLocations.Cell))
            .ParamName.ShouldBe("contentSpan");
    }
}
