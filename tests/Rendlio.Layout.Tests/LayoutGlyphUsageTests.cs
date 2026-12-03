using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The invariant a PDF of a laid-out workbook rests on: every gid an <c>IrTextOp</c> of the IR draws
/// is retained in the shaper's own FS-06 §11.1 union for that font id, and the faces the union names
/// are faces the IR's <c>fonts[]</c> declares.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this is pinned from the layout side.</b> FS-06 OPEN-18 puts the union on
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
/// Five fixtures, because the shaping paths are independent. <c>LAY/centering</c> is §8's plain cell
/// text and <c>LAY/hf-field-codes</c> is §11's header and footer runs, whose text is composed per
/// page and never appears in a cell. <c>LAY/wrap-hard-lf</c> and <c>LAY/shrink-to-fit</c> are §8.5's
/// and §8.7's, the two multi-shaping cell passes.
/// </para>
/// <para>
/// <b><c>LAY/indent-units</c> is the fifth, and it is the only one of them that can see the other
/// direction.</b> Two call sites reach <c>TextShaper.Measure</c>, which records nothing.
/// <c>CellContentLayout.Measurer</c> is §8.1's width probe and §8.7's search over up to twenty
/// candidate sizes, and it reshapes the cell's <em>own</em> text — a gid is a function of the face
/// and the characters, not of the size, so a <c>Measure</c> that recorded would add nothing to those
/// unions that the cell does not already draw. <c>CellAdvances.Of(' ')</c> is the other, behind
/// §8.4's "3 × the advance of U+0020 in the workbook's Normal font" (OPEN-2, measured 2026-11-28),
/// and an indented cell paints no space: that one measures a glyph the page never selects.
/// </para>
/// <para>
/// Measured rather than reasoned, in both directions. With the recording line put into
/// <c>Measure</c>, every LAY fixture's retained set is unchanged except
/// <c>LAY/indent-units</c>, which gains the space's gid — one per face when that sweep was taken,
/// because §8.4 then measured the advance on the <em>cell's</em> font and this fixture's rows
/// resolve to two faces (Carlito and Caladea). Since OPEN-2 was measured the site reads
/// <c>CellFonts.Normal</c> alone — <c>CellContentLayout</c> has one <c>Of(' ')</c> call and it is on
/// that face — so what it could add is one gid on the Normal face and not one per face. The sweep
/// has not been re-taken under the new rule; nothing below rests on the count, only on <em>which</em>
/// fixture is singled out, and that does not move with the multiplier. So the over-retention half
/// of OPEN-18's asymmetry is pinned by <see cref="The_union_retains_nothing_the_IR_does_not_draw"/>
/// on that fixture and by nothing else in this suite, and a row added here for a fixture with no
/// undrawn measurement is a row that cannot fail that way. Rewiring the <em>probe</em> site to a
/// drawing entry point stays invisible here for the reason above, and is not this suite's to catch —
/// <c>CellContentLayoutTests.One_cell_is_shaped_once_however_many_widths_the_pass_needed</c> is.
/// </para>
/// </remarks>
public sealed class LayoutGlyphUsageTests
{
    [Theory]
    [InlineData("LAY/centering")]
    [InlineData("LAY/hf-field-codes")]
    [InlineData("LAY/wrap-hard-lf")]
    [InlineData("LAY/shrink-to-fit")]
    [InlineData("LAY/indent-units")]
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
                    + "TextShaper's drawing entry points is what does this (FS-06 OPEN-18).");
            }
        }
    }

    /// <summary>
    /// The other direction of OPEN-18's asymmetry, over a laid-out fixture: the union retains gid 0
    /// and the gids the IR draws, and nothing else.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>An equality, while it holds, and it holds over the whole LAY corpus today</b> — all thirty
    /// fixtures, thirty-three (fixture, face) pairs, retained set exactly equal to the drawn set plus
    /// gid 0. It is the sharper reading of §11.1 and it is what a <c>Measure</c> that started
    /// recording would break: <c>LAY/indent-units</c> measures the space's advance for §8.4 and paints
    /// no space, so the Normal face — the one face §8.4 reads since OPEN-2 was measured — would gain
    /// a gid the IR never selects.
    /// </para>
    /// <para>
    /// <b>A failure here is not automatically a defect, and the two ways it can fail are not the
    /// same.</b> Extra gids from a drawing path that shaped text the page dropped are over-retention:
    /// bytes and a moved §11.5 tag, both deterministic, and FS-06 §11.1 permits the union to be
    /// wider than the page — relax this row for that fixture and say why. Extra gids from
    /// <c>Measure</c> having been wired into the union are the decision OPEN-18 states, and that is a
    /// defect. <see cref="Every_gid_the_IR_draws_is_retained_in_the_shapers_union"/> is the row that
    /// must never be relaxed; this one is the pin that keeps the choice visible while it is exact.
    /// </para>
    /// </remarks>
    /// <param name="fixture">The fixture to lay out.</param>
    [Theory]
    [InlineData("LAY/centering")]
    [InlineData("LAY/hf-field-codes")]
    [InlineData("LAY/wrap-hard-lf")]
    [InlineData("LAY/shrink-to-fit")]
    [InlineData("LAY/indent-units")]
    public void The_union_retains_nothing_the_IR_does_not_draw(string fixture)
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(fixture);

        IrTextOp[] ops =
        [
            .. run.Result.Ir.Pages.SelectMany(static page => page.Ops).OfType<IrTextOp>(),
        ];

        run.Usage.FontIds.ShouldNotBeEmpty($"{fixture} painted no glyph in any face");

        foreach (int fontId in run.Usage.FontIds)
        {
            ushort[] drawn =
            [
                .. ops.Where(op => op.FontId == fontId)
                    .SelectMany(static op => op.Glyphs)
                    .Select(static glyph => glyph.Gid)
                    .Append((ushort)0)
                    .Distinct()
                    .Order(),
            ];

            run.Usage.RetainedGids(fontId).ShouldBe(
                drawn,
                $"{fixture} retains a gid in font {fontId} that no IrTextOp of the IR draws. If a "
                + "drawing path shaped text the page then dropped, that is over-retention and FS-06 "
                + "§11.1 permits it — relax this fixture's row and say why. If TextShaper.Measure "
                + "has been wired into the union, that is FS-06 OPEN-18's decision reversed.");
        }
    }

    [Theory]
    [InlineData("LAY/centering")]
    [InlineData("LAY/hf-field-codes")]
    [InlineData("LAY/wrap-hard-lf")]
    [InlineData("LAY/shrink-to-fit")]
    [InlineData("LAY/indent-units")]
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
