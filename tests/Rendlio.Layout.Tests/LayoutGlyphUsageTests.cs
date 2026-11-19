using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The invariant a PDF of a laid-out workbook rests on: every gid an <c>IrTextOp</c> of the IR draws
/// is retained in the shaper's own FS-06 §11.1 union for that font id, and the faces the union names
/// are faces the IR's <c>fonts[]</c> declares.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this is pinned from the layout side.</b> FS-06 OPEN-17 puts the union on
/// <c>TextShaper.Usage</c> rather than on FS-03 §13's <c>LayoutResult</c>, and the argument for that
/// is completeness by construction — this stage shapes text in two independent places
/// (<c>CellContentLayout</c> for §8's cells, <c>HeaderFooterComposer</c> for §11's headers and
/// footers) and neither of them does anything about the union at all. That claim is only worth
/// making if it is checked over a real layout run: what would falsify it is a third text-producing
/// path reaching glyphs by some route that does not go through <c>Shape</c> / <c>ShapeCell</c> /
/// <c>ShapeVertical</c>, and the assertion below is what would see it.
/// </para>
/// <para>
/// <b>What the failure looks like without it.</b> A gid drawn but not retained is a subset that does
/// not carry a glyph the content stream selects. <c>PdfEmbeddedFont</c> refuses that at emission —
/// "FS-06 §11.1 subsets over the union" — so the workbook does not convert at all, and the defect
/// surfaces two stages away from the layer that caused it. Here it surfaces on the layer.
/// </para>
/// <para>
/// Four fixtures, because the shaping paths are independent. <c>LAY/centering</c> is §8's plain cell
/// text and <c>LAY/hf-field-codes</c> is §11's header and footer runs, whose text is composed per
/// page and never appears in a cell. <c>LAY/wrap-hard-lf</c> and <c>LAY/shrink-to-fit</c> are §8.5's
/// and §8.7's, and they are the sharp ones: <b>§8.7 is the only layer in the tree that shapes text
/// it does not draw</b> — <c>ShrinkFit.Search</c> probes up to twenty candidate sizes through
/// <c>TextShaper.Measure</c>, which records nothing, and the size it settles on is then drawn
/// through <c>ShapeCell</c>. A shrink pass that drew what it had measured, or a search whose probe
/// was switched to a drawing entry point, is exactly the under- or over-retention OPEN-17's
/// asymmetry is about, and this is where it would show.
/// </para>
/// </remarks>
public sealed class LayoutGlyphUsageTests
{
    [Theory]
    [InlineData("LAY/centering")]
    [InlineData("LAY/hf-field-codes")]
    [InlineData("LAY/wrap-hard-lf")]
    [InlineData("LAY/shrink-to-fit")]
    public void Every_gid_the_IR_draws_is_retained_in_the_shapers_union(string fixture)
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(fixture);

        IrTextOp[] ops =
        [
            .. run.Result.Ir.Pages.SelectMany(static page => page.Ops).OfType<IrTextOp>(),
        ];

        // Non-vacuity: a fixture that drew no text would satisfy every assertion below.
        ops.ShouldNotBeEmpty($"{fixture} draws no text, so it cannot hold this invariant");

        foreach (IrTextOp op in ops)
        {
            IReadOnlyList<ushort> retained = run.Usage.RetainedGids(op.FontId);
            foreach (IrGlyph glyph in op.Glyphs)
            {
                retained.ShouldContain(
                    glyph.Gid,
                    $"{fixture} draws gid {glyph.Gid} in font {op.FontId} and FS-06 §11.1's union "
                    + "does not retain it — the subset FS-07 embeds would be missing a glyph the "
                    + "page selects. A text layer that shaped through something other than "
                    + "TextShaper's drawing entry points is what does this (FS-06 OPEN-17).");
            }
        }
    }

    [Theory]
    [InlineData("LAY/centering")]
    [InlineData("LAY/hf-field-codes")]
    [InlineData("LAY/wrap-hard-lf")]
    [InlineData("LAY/shrink-to-fit")]
    public void The_faces_the_union_names_are_the_faces_the_IR_declares(string fixture)
    {
        // FS-08 §3's fonts[] is the resolver's table and the union's key set is the shaper's, so the
        // two are built by different objects from the same conversion. The union is a subset rather
        // than an equal: a face FS-06 §1 resolved and nothing painted is a fonts[] entry with no
        // drawn gid, which §11.1 still subsets — to gid 0 alone — because FS-07 embeds per entry.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(fixture);

        int[] declared = [.. run.Result.Ir.Fonts.Select(static font => font.Id)];
        IReadOnlyList<int> used = run.Usage.FontIds;

        declared.ShouldNotBeEmpty($"{fixture} declares no face");
        int[] ascending = [.. used.Order()];
        used.ShouldNotBeEmpty($"{fixture} painted no glyph in any face");
        used.ShouldBe(ascending, "FS-00 §3 R4: the union enumerates its faces ascending");
        used.ShouldAllBe(id => declared.Contains(id));

        // On these two workbooks the containment is an equality — every face they resolve is a face
        // they paint — which is the sharper reading and is worth pinning while it holds. A future
        // fixture where it does not is not a defect: it means FS-06 §1 resolved a face nothing drew
        // in, and §11.1 subsets that one to gid 0 alone. Relax this to the containment above if that
        // is what a failure here turns out to be; the invariant that must not relax is the other
        // test's.
        used.ShouldBe(
            [.. declared.Order()],
            $"{fixture} declares a face the union does not name, or the other way round");

        // And every declared face is subsettable off this union, painted or not (FS-06 §11.1's
        // always-retained gid 0) — the property FontSubsetter.SubsetAll walks fonts[] on.
        foreach (int id in declared)
        {
            run.Usage.RetainedGids(id).ShouldNotBeEmpty();
            run.Usage.RetainedGids(id)[0].ShouldBe((ushort)0);
        }
    }

    [Fact]
    public void The_header_and_footer_runs_reach_the_union_as_the_cell_text_does()
    {
        // Layer 8 is emitted outside the body clip, after every cell of the page, and §11's composer
        // reaches it through TextShaper.Shape where §8's cell pass uses ShapeCell. Today those two
        // cannot diverge — Shape delegates to ShapeCell, which is the one place that records — so
        // this is a guard rather than a discriminating case: it is what would fail if Shape ever
        // stopped delegating and grew a body of its own without the recording line. The assertion
        // above already covers these ops; what this adds is the reason they are worth naming.
        LayoutEngineRunResult run = LayoutEngineRun.Layout("LAY/hf-field-codes");
        IrPage page = run.Result.Ir.Pages[0];

        // The composer's runs are layer 8 — emitted after the clipped body — so the ops that follow
        // the last restore are the header's and the footer's.
        int lastRestore = page.Ops
            .Select(static (op, index) => (Op: op, Index: index))
            .Where(static entry => entry.Op is IrRestoreOp)
            .Select(static entry => entry.Index)
            .DefaultIfEmpty(-1)
            .Max();

        lastRestore.ShouldBeGreaterThanOrEqualTo(0, "FS-03 §12 layer 1's clip is never closed");

        IrTextOp[] outside = [.. page.Ops.Skip(lastRestore + 1).OfType<IrTextOp>()];
        outside.ShouldNotBeEmpty("LAY/hf-field-codes draws no header or footer text");

        foreach (IrTextOp op in outside)
        {
            IReadOnlyList<ushort> retained = run.Usage.RetainedGids(op.FontId);
            op.Glyphs.Select(static glyph => glyph.Gid).ShouldAllBe(gid => retained.Contains(gid));
        }
    }
}
