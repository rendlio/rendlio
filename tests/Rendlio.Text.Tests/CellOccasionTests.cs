using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §6's opening paragraph, from this module's side: what a <see cref="CellOccasion.Repeat"/>
/// call withholds, and — the half that matters more — what it does not.
/// </summary>
/// <remarks>
/// <para>
/// The entries these fronts write are worded per cell, and the caller that asks for them is FS-03
/// §8's pass, which runs per cell <em>and per page</em>. This module cannot tell a cell's second
/// drawing from a second cell — §6's input is one visual line segment and a location, and carries no
/// page — so the caller answers, and these rows are the contract it answers against.
/// <c>CellFrontRecordPageWalkTests</c> in the layout suite is the same claim end to end, over a
/// workbook the real paginator draws one cell of twice.
/// </para>
/// <para>
/// <b>Every row asserts the withheld entry and the unchanged output together.</b> A gate that
/// stopped the entry by not shaping, or by returning something else, would pass an
/// entry-count assertion and put a different page in front of the reader — and FS-06 §11.1's union
/// is the sharpest form of it: a repeat call really does draw, so a subset that lost its gids is a
/// PDF of <c>.notdef</c> boxes. That is why <see cref="TextShaper.Usage"/> is asserted on every
/// shaping row here rather than once.
/// </para>
/// </remarks>
public sealed class CellOccasionTests
{
    /// <summary>A cell's characters, with a run no bundled face covers so every §6 entry fires.</summary>
    private const string Uncovered = "\u4E00\u4E8C";

    /// <summary>Strong right-to-left characters, which is all §6.3's M1 detection reads.</summary>
    private const string RightToLeft = "\u05D0\u05D1";

    /// <summary>The accounting span §8's two accounting kinds are drawn over.</summary>
    private static readonly CellContentSpan Span = new(XPt: 0.0, WidthPt: 120.0);

    [Fact]
    public void A_repeat_shaping_of_one_cell_records_nothing_and_shapes_the_same_glyphs()
    {
        using var run = new ShaperRun(new FontResolverOptions());

        ShapedCell first = Cell(run, CellOccasion.First);

        // Everything §6.3, §6.7, §7 and §10 owe this cell, recorded once by the call that drew it
        // first. Asserted before the repeat so that the second assertion is about the DELTA.
        (string Id, FeatureStatus Status)[] after = [.. run.FeatureEntries];
        run.Feature(Features.F_TXT_Shaping, FeatureStatus.Approximated).ShouldNotBeNull();
        run.Feature(Features.F_TXT_Rtl, FeatureStatus.Unsupported).ShouldNotBeNull();
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported).ShouldNotBeNull();
        run.Feature(Features.F_TXT_Vertalign, FeatureStatus.Rendered).ShouldNotBeNull();
        run.Warnings(TextWarnings.MissingGlyphs).Count.ShouldBe(1);
        run.Warnings(TextWarnings.RightToLeftDetected).Count.ShouldBe(1);

        IReadOnlyList<int> fonts = [.. run.Shaper.Usage.FontIds];
        IReadOnlyList<ushort> gids = [.. run.Shaper.Usage.RetainedGids(fonts[0])];

        ShapedCell repeat = Cell(run, CellOccasion.Repeat);

        // The report did not move at all — not one occurrence added to an existing entry, and no
        // entry added. `FeatureEntries` is (id, status) in report order, so a new pair reds here and
        // a second occurrence of an existing pair reds in the counts below.
        run.FeatureEntries.ShouldBe(after);
        run.Feature(Features.F_TXT_Shaping, FeatureStatus.Approximated)!.Count.ShouldBe(1);
        run.Feature(Features.F_TXT_Rtl, FeatureStatus.Unsupported)!.Count.ShouldBe(1);
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported)!.Count.ShouldBe(1);
        run.Feature(Features.F_TXT_Vertalign, FeatureStatus.Rendered)!.Count.ShouldBe(1);
        run.Warnings(TextWarnings.MissingGlyphs).Count.ShouldBe(1);
        run.Warnings(TextWarnings.RightToLeftDetected).Count.ShouldBe(1);

        // And the page is the same page. The occasion gates the report and nothing else.
        repeat.Lines.Count.ShouldBe(first.Lines.Count);
        repeat.MissingGlyphCount.ShouldBe(first.MissingGlyphCount);
        repeat.ContainsRightToLeft.ShouldBe(first.ContainsRightToLeft);
        Ops(repeat).ShouldBe(Ops(first));

        // §11.1's union, which a repeat call must keep feeding: the second page draws these gids.
        run.Shaper.Usage.FontIds.ShouldBe(fonts);
        run.Shaper.Usage.RetainedGids(fonts[0]).ShouldBe(gids);
    }

    [Fact]
    public void A_repeat_stacking_of_one_cell_records_nothing_and_stacks_the_same_clusters()
    {
        using var run = new ShaperRun(new FontResolverOptions());

        ShapedVerticalText first = run.Shaper.ShapeVertical(
            Uncovered,
            new FontKey(ShapedRuns.BundledFamily, Bold: false, Italic: false),
            ShapedRuns.SizePt,
            ShapedRuns.Rgba,
            ShapedRuns.StackOrigin,
            TestLocations.Cell);

        (string Id, FeatureStatus Status)[] after = [.. run.FeatureEntries];
        run.Feature(Features.F_TXT_Vertical, FeatureStatus.Rendered).ShouldNotBeNull();

        ShapedVerticalText repeat = run.Shaper.ShapeVertical(
            Uncovered,
            new FontKey(ShapedRuns.BundledFamily, Bold: false, Italic: false),
            ShapedRuns.SizePt,
            ShapedRuns.Rgba,
            ShapedRuns.StackOrigin,
            TestLocations.Cell,
            CellOccasion.Repeat);

        run.FeatureEntries.ShouldBe(after);
        run.Feature(Features.F_TXT_Vertical, FeatureStatus.Rendered)!.Count.ShouldBe(1);
        run.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported)!.Count.ShouldBe(1);
        run.Warnings(TextWarnings.MissingGlyphs).Count.ShouldBe(1);

        repeat.Clusters.Count.ShouldBe(first.Clusters.Count);
        repeat.PitchPt.ShouldBe(first.PitchPt);
        repeat.Ops.Count.ShouldBe(first.Ops.Count);
    }

    [Fact]
    public void A_repeat_decoration_of_one_cell_records_nothing_and_draws_the_same_rules()
    {
        using var run = new ShaperRun(new FontResolverOptions());

        ShapedLine line = run.ShapeText("decorated");
        DecoratedSegment segment = new(line, [new RunDecoration(UnderlineKind.Single, Strike: true)], Span);

        IReadOnlyList<IrOp> first = run.Decorator.DecorateCell([segment], TestLocations.Cell)[0];

        run.Feature(Features.F_TXT_Underline, FeatureStatus.Rendered)!.Count.ShouldBe(1);
        run.Feature(Features.F_TXT_Strike, FeatureStatus.Rendered)!.Count.ShouldBe(1);
        (string Id, FeatureStatus Status)[] after = [.. run.FeatureEntries];

        IReadOnlyList<IrOp> repeat =
            run.Decorator.DecorateCell([segment], TestLocations.Cell, CellOccasion.Repeat)[0];

        run.FeatureEntries.ShouldBe(after);
        run.Feature(Features.F_TXT_Underline, FeatureStatus.Rendered)!.Count.ShouldBe(1);
        run.Feature(Features.F_TXT_Strike, FeatureStatus.Rendered)!.Count.ShouldBe(1);

        // The rules are drawn either way — the page repeats the ink, and only the report does not.
        repeat.OfType<IrFillRectOp>().Count().ShouldBe(first.OfType<IrFillRectOp>().Count());
        repeat.Count.ShouldBe(first.Count);
    }

    [Fact]
    public void The_default_occasion_is_first_so_a_caller_with_no_pagination_records_as_it_always_did()
    {
        // The parameter is optional on all three entry points, and this is what that default has to
        // mean: every caller that draws each cell once — every test above this one, FS-03 §11's
        // header composer, a consumer of the module — keeps recording exactly as before. A default
        // of Repeat, or an entry point whose gate read something other than the argument, would
        // silence them all.
        using var run = new ShaperRun(new FontResolverOptions());

        _ = run.Shaper.ShapeCell([[ShapedRuns.Of(Uncovered, ShapedRuns.BundledFamily)]], TestLocations.Cell);
        _ = run.Shaper.ShapeCell([[ShapedRuns.Of(Uncovered, ShapedRuns.BundledFamily)]], TestLocations.OtherCell);

        // Two cells, two occurrences, two locations — the shape a per-cell entry has when the
        // caller really did mean two cells.
        FeatureEntry cjk = run.Feature(Features.F_TXT_Cjk, FeatureStatus.Unsupported)!;
        cjk.Count.ShouldBe(2);
        cjk.Locations.Select(static location => location.Ref).ShouldBe(["A1", "A2"]);
    }

    /// <summary>
    /// One cell carrying a trigger for every entry §6's paragraph lists on the horizontal path:
    /// uncovered Han (§10, and §6.7's count with it), strong right-to-left characters (§6.3) and a
    /// superscript run (§7).
    /// </summary>
    /// <param name="run">The shaper and its report.</param>
    /// <param name="occasion">Which occasion this call is.</param>
    /// <returns>The shaped cell.</returns>
    private static ShapedCell Cell(ShaperRun run, CellOccasion occasion) => run.Shaper.ShapeCell(
        [
            [
                ShapedRuns.Of(Uncovered, ShapedRuns.BundledFamily),
                ShapedRuns.Of(RightToLeft, ShapedRuns.BundledFamily),
                ShapedRuns.Of("2", ShapedRuns.BundledFamily) with { VertAlign = VertAlignKind.Superscript },
            ],
        ],
        TestLocations.Cell,
        occasion);

    /// <summary>Every op of a shaped cell, flattened and written out, for one list equality.</summary>
    /// <param name="cell">The cell.</param>
    /// <returns>The ops in line then op order, one string each.</returns>
    /// <remarks>
    /// Written out rather than compared as records: <see cref="IrTextOp"/>'s <c>Glyphs</c> is an
    /// <see cref="IReadOnlyList{T}"/>, so the compiler-generated equality compares the two lists by
    /// reference and two structurally identical ops are unequal. The projection carries every field
    /// the op has, the glyphs among them, so an occasion that changed the drawing still reds.
    /// </remarks>
    private static IReadOnlyList<string> Ops(ShapedCell cell) =>
    [
        .. cell.Lines.SelectMany(static line => line.Ops).Select(static op => string.Join(
            '|',
            op.FontId,
            op.SizePt,
            op.Rgba,
            op.XPt,
            op.YBaselinePt,
            op.Dir,
            op.Unicode,
            string.Join(',', op.Glyphs.Select(static glyph => $"{glyph.Gid}:{glyph.AdvPt}:{glyph.DxPt}:{glyph.DyPt}")))),
    ];
}
