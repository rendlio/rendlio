using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <c>spec/fixtures/PNG/pdf-raster-agreement</c> — the vector half. FS-07's Fixtures row asks for
/// one display list drawn by both back-ends and compared in pixels; this assembly cannot rasterise
/// a PDF, so what it owns is the half of that claim the vector side has to hold up: every glyph
/// reaches the content stream at the position <see cref="GlyphPlacement.Resolve(IrTextOp)"/>
/// resolves, and every stroke reaches it in the state <see cref="EmitterStrokeState"/> and §4's
/// cap/join table give it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the fixture is not <c>PDF/dash-strokes</c> again.</b> That fixture pins §4's operator
/// text for the paint rows; this one pins the two places FS-07 makes the two back-ends agree —
/// "one <c>GlyphPlacement.Resolve</c> and one set of stroke constants", neither enforced by the
/// type system. The raster half of the same claim is
/// <c>tests/Rendlio.Render.Png.Tests/Fs07RasterAgreementFixtureTests</c>, and the two suites
/// transcribe the SAME table out of the fixture's README, so a number edited on one side and not
/// the other reddens rather than quietly splitting the oracle in two.
/// </para>
/// <para>
/// <b>The font handoff here is synthesised, and that is a deliberate difference from
/// <c>PDF/min-text</c>.</b> That fixture carries a real FS-06 §11.6 handoff beside it, because its
/// subject is the embedding. This one's subject is placement, so the handoff is derived from the
/// run's own advances (<see cref="Handoff"/>) — and
/// <see cref="Every_glyph_reaches_the_stream_where_the_shared_placement_puts_it"/> runs over two
/// deliberately different handoffs, so nothing here can be read as a payload tuned until the
/// positions came out right: §4's <c>TJ</c> rule has to carry the pen to the resolved origin
/// whatever the font's advances are.
/// </para>
/// <para>
/// <b>No golden content stream.</b> A byte-golden of this page would pin the <c>TJ</c> numbers of a
/// handoff invented in this file, which is a golden that follows the test rather than the FS.
/// <c>PDF/dash-strokes</c> and <c>PDF/min-text</c> own the golden-text job for the stroke rows and
/// the text row; what this file asserts is read back out of the produced stream and compared with
/// the shared definitions.
/// </para>
/// </remarks>
public sealed class PdfRasterAgreementFixtureTests
{
    /// <summary>FS-07 §4's cap/join operand table, as Markdown rows: <c>| `cap: "butt"` | `0 J` | … |</c>.</summary>
    private static readonly Regex CapJoinRow = new(
        "^\\| `(?<field>cap|join): \"(?<token>[a-z]+)\"` \\| `(?<digit>[0-9]) (?<op>[Jj])` \\|",
        RegexOptions.CultureInvariant);

    /// <summary>A text matrix as §4's TextRun row writes one: <c>1 0 0 -1 x y Tm</c>.</summary>
    private static readonly Regex TextMatrix = new(
        @"^1 0 0 -1 (?<x>-?[0-9.]+) (?<y>-?[0-9.]+) Tm$", RegexOptions.CultureInvariant);

    /// <summary>A run of whitespace, for the README needles that are clauses rather than tokens.</summary>
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.CultureInvariant);

    /// <summary>The em the run is set at, and the page it is set on — the README's own numbers.</summary>
    private const double SizePt = 32.0;

    private const double WidthPt = 288.0;

    private const double HeightPt = 216.0;

    /// <summary>Carlito's <c>head.unitsPerEm</c>, which the README's Provenance names.</summary>
    private const ushort UnitsPerEm = 2048;

    /// <summary>The <c>xAbs</c> column of the README's glyph table — transcribed, never resolved.</summary>
    private static readonly double[] AbsoluteX = [20.0, 35.375, 53.2969, 72.6094];

    /// <summary>Its <c>yAbs</c> column.</summary>
    private static readonly double[] AbsoluteY = [192.0, 192.0, 186.0, 192.0];

    /// <summary>The gids of the run, in the README's order.</summary>
    private static readonly ushort[] Gids = [33, 59, 109, 111];

    [Fact]
    public void Every_glyph_reaches_the_stream_where_the_shared_placement_puts_it()
    {
        // The fixture's whole subject on this side. The positions are read back out of the produced
        // operator text — the Tm origins and the TJ adjustments, walked by ISO 32000-1 §9.4.3's own
        // arithmetic — and compared with what the shared function resolves. §4 binds the two
        // ("positions come from the shared function GlyphPlacement.Resolve … used identically by
        // the PDF and PNG paths"), and nothing in the type system does.
        //
        // Twice, over two handoffs whose advances differ by a third: the pen a viewer walks is a
        // function of the /W values, so a run whose numbers happened to work out under one font's
        // metrics proves nothing. §4's TJ rule corrects against what it wrote, so the resolved
        // origins are the same both times or the correction is not being written.
        GlyphOrigin[] resolved = GlyphPlacement.Resolve(Run());

        foreach (double factor in new[] { 1.0, 1.0 / 3.0 })
        {
            (GlyphOrigin Origin, ushort Gid)[] written = GlyphsInStream(factor);

            Assert.Equal(resolved.Length, written.Length);
            for (int k = 0; k < resolved.Length; k++)
            {
                Assert.Equal(Gids[k], written[k].Gid);
                Assert.True(
                    Math.Abs(written[k].Origin.XPt - resolved[k].XPt) < PdfContentWriter.PenTolerancePt,
                    FormattableString.Invariant(
                        $"glyph {k} (gid {Gids[k]}) is written at x {written[k].Origin.XPt} under advance factor {factor}; the shared placement resolves {resolved[k].XPt}."));
                Assert.Equal(resolved[k].YPt, written[k].Origin.YPt);
            }
        }
    }

    [Fact]
    public void The_readmes_glyph_table_is_what_the_shared_placement_resolves()
    {
        // The transcription above is only an oracle while it still is the shared function's answer,
        // and the raster half of this fixture transcribes the same four rows. So the columns are
        // held against GlyphPlacement.Resolve here, once, rather than in both suites — and a
        // fixture edited to move the run reddens instead of leaving two files describing a page
        // that no longer exists.
        GlyphOrigin[] resolved = GlyphPlacement.Resolve(Run());

        Assert.Equal(AbsoluteX.Length, resolved.Length);
        for (int k = 0; k < resolved.Length; k++)
        {
            Assert.Equal(AbsoluteX[k], resolved[k].XPt, 4);
            Assert.Equal(AbsoluteY[k], resolved[k].YPt, 4);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Every_number_the_README_tabulates_is_the_number_this_suite_transcribed(int k)
    {
        // Two copies of one set of numbers is how an oracle rots: the README table could be edited
        // to whatever a wrong implementation produced and every assertion above would stay green,
        // because what gates them is the arrays in this file. The row is located by its gid cell
        // and each of its numbers checked on one line, so values that appear in the file in
        // different rows cannot satisfy it while describing a pairing that is wrong.
        string cell = FormattableString.Invariant($"| {k} | {Gids[k]} |");
        string row = Assert.Single(
            Readme().Split('\n'),
            line => line.StartsWith(cell, StringComparison.Ordinal));

        foreach (string number in new[]
        {
            FormattableString.Invariant($"| **{AbsoluteX[k]}** |"),
            FormattableString.Invariant($"| **{AbsoluteY[k]}** |"),
        })
        {
            Assert.Contains(number, row, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_glyph_with_a_non_zero_dy_is_shown_alone_after_its_own_text_matrix()
    {
        // §4's branch, and the reason the fixture's run carries a raised glyph at all: "a glyph with
        // dy != 0 is shown alone, with Tj, after its own Tm; the glyph after it is back on the run's
        // baseline, which that Tm no longer describes, so it starts a fresh Tm and a new TJ array of
        // its own". The raster back-end has no such branch — it draws every glyph from the same
        // resolved array — so this is exactly where the two paths could part company.
        string[] lines = Lines(Play(1.0));

        int raised = Array.FindIndex(lines, line => line.EndsWith("> Tj", StringComparison.Ordinal));
        Assert.True(raised > 0, "no glyph is shown alone, so the fixture's raised glyph took the TJ branch.");

        // Its own Tm immediately above, at the raised baseline...
        Match matrix = TextMatrix.Match(lines[raised - 1]);
        Assert.True(matrix.Success, lines[raised - 1]);
        Assert.Equal(AbsoluteY[2], Number(matrix.Groups["y"].Value));

        // ...and the glyph after it starts a fresh one, back on the run's baseline.
        Match next = TextMatrix.Match(lines[raised + 1]);
        Assert.True(next.Success, lines[raised + 1]);
        Assert.Equal(AbsoluteY[3], Number(next.Groups["y"].Value));
        Assert.EndsWith("] TJ", lines[raised + 2], StringComparison.Ordinal);

        // One raised glyph in the run, so the branch is taken once and the array is split in two.
        Assert.Equal(1, Run().Glyphs.Count(glyph => glyph.DyPt != 0.0));
        Assert.Equal(2, lines.Count(line => line.EndsWith("] TJ", StringComparison.Ordinal)));
    }

    [Fact]
    public void Every_stroke_writes_the_cap_and_join_operands_FS_07_4s_table_gives_its_own_values()
    {
        // FS-07's row for this fixture asks for "a display list carrying all three cap and all three
        // join values — the pair of tables above agrees only if the two back-ends draw each of the
        // six the same way". This is the vector side of that: the operand is a function of the
        // input, and the function is read out of the FS rather than restated here, because a table
        // copied into a test agrees with an emitter that copied it the same wrong way.
        Dictionary<string, string> table = CapJoinOperands();
        string[] stateLines = [.. Lines(Play(1.0)).Where(line => line.EndsWith(" 10 M", StringComparison.Ordinal))];

        List<string> expected = [];
        foreach (IrOp op in Page().Ops)
        {
            (IrLineCap Cap, IrLineJoin Join)? state = op switch
            {
                IrStrokePathOp path => (path.Cap, path.Join),
                IrLineOp => (EmitterStrokeState.LineOpCap, EmitterStrokeState.LineOpJoin),
                _ => null,
            };

            if (state is { } paint)
            {
                expected.Add(
                    table["cap:" + Token(paint.Cap)] + " J "
                    + table["join:" + Token(paint.Join)] + " j 10 M");
            }
        }

        Assert.Equal(expected, stateLines);

        // And the check has to have compared something: four stroke ops, and every operand the six
        // rows of §4's table can produce is among them.
        Assert.Equal(4, stateLines.Length);
        Assert.Equal(3, stateLines.Select(line => line[..3]).Distinct().Count());
        Assert.Equal(3, stateLines.Select(line => line[4..7]).Distinct().Count());
    }

    [Fact]
    public void Every_stroke_writes_the_shared_miter_limit_and_the_shared_dash_phase()
    {
        // FS-07 §11 requires the raster paint's constants to "equal §4's PDF stroke state", and
        // EmitterStrokeState is the one definition both back-ends read them from. Spelled from the
        // constants rather than from literals, so the day one of them moves this reads the new
        // value and the raster half reads the same new value.
        string miter = " " + Operand(EmitterStrokeState.MiterLimit) + " M";
        string phase = " " + Operand(EmitterStrokeState.DashPhase) + " d";
        string[] lines = Lines(Play(1.0));

        int strokes = Page().Ops.Count(op => op is IrStrokePathOp or IrLineOp);

        Assert.Equal(4, strokes);
        Assert.Equal(strokes, lines.Count(line => line.EndsWith(miter, StringComparison.Ordinal)));
        Assert.Equal(strokes, lines.Count(line => line.EndsWith(phase, StringComparison.Ordinal)));

        // The two constants as this fixture's page shows them, so a reader of the failure sees the
        // value rather than only the count.
        Assert.Equal(" 10 M", miter);
        Assert.Equal(" 0 d", phase);
    }

    [Fact]
    public void The_line_op_takes_the_shared_constants_and_not_the_stroke_before_it()
    {
        // FS-08 §3.1 gives `line` no cap and no join, so §4's Line row draws EmitterStrokeState's
        // two — the same two SKStrokeCap/SKStrokeJoin values §11 hands the raster paint. The op
        // before this fixture's `line` is the square/bevel strokePath, so an emitter that left the
        // paint as the previous op set it would write `2 J 2 j` here: one display list, two
        // renderings, which FS-00 §3 R4 forbids.
        string[] lines = Lines(Play(1.0));
        Dictionary<string, string> table = CapJoinOperands();

        int lineOp = Array.FindIndex(lines, line => line.EndsWith(" l S", StringComparison.Ordinal));
        Assert.True(lineOp > 0, "the fixture's `line` op is not in the stream as a single-line stroke.");

        Assert.Equal(
            table["cap:" + Token(EmitterStrokeState.LineOpCap)] + " J "
            + table["join:" + Token(EmitterStrokeState.LineOpJoin)] + " j 10 M",
            lines[lineOp - 1]);

        // The op it follows carries the other two values, which is what makes this a comparison.
        IrStrokePathOp before = Page().Ops.OfType<IrStrokePathOp>().Last();
        Assert.Equal(IrLineCap.Square, before.Cap);
        Assert.Equal(IrLineJoin.Bevel, before.Join);
    }

    [Fact]
    public void The_nested_clip_intersects_and_gives_both_clips_back()
    {
        // The disagreement surface's third member. §4 writes `q`/`re W n`/`Q`; §11 calls
        // canvas.Save/ClipRect(Intersect)/Restore. The fixture's inner clip is strictly narrower
        // than the outer one and the opaque rectangle that follows the inner `Q` lies outside it,
        // so a back-end that replaced rather than intersected, or that failed to pop, draws a
        // different page while every operator is still present.
        string[] lines = Lines(Play(1.0));

        string[] clips = [.. lines.Where(line => line.EndsWith(" re W n", StringComparison.Ordinal))];
        Assert.Equal(["186 24 72 48 re W n", "186 24 36 48 re W n"], clips);

        // Balanced, and nested rather than sequential: the second `q` is before the first `Q`.
        int[] pushes = [.. Enumerable.Range(0, lines.Length).Where(i => lines[i] == "q")];
        int[] pops = [.. Enumerable.Range(0, lines.Length).Where(i => lines[i] == "Q")];
        Assert.Equal(3, pushes.Length);
        Assert.Equal(3, pops.Length);
        Assert.True(pushes[1] < pops[0], "the two clips are sequential, not nested.");

        // And the rectangle that proves the inner clip was popped is between the two `Q`s.
        int opaque = Array.IndexOf(lines, "228 30 40 36 re f");
        Assert.InRange(opaque, pops[0] + 1, pops[1] - 1);
    }

    [Fact]
    public void The_even_odd_fill_reaches_the_stream_as_f_star()
    {
        // PDF has no operand for the winding rule, it has two operators, so the `*` is the whole of
        // the difference; Skia spells the same choice as SKPathFillType.EvenOdd. The fixture's one
        // fillPath is a pentagram, whose centre has winding number 2 and crossing count 4 — inside
        // under nonzero, outside under even-odd — so the two rules are different pixels here and a
        // back-end that defaulted to the other one is visible rather than merely mis-labelled.
        IrFillPathOp fill = Assert.Single(Page().Ops.OfType<IrFillPathOp>());

        Assert.Equal(IrFillRule.Evenodd, fill.FillRule);
        Assert.Equal("f*", Assert.Single(Lines(Play(1.0)), line => line is "f" or "f*"));

        (double X, double Y)[] polygon = Polygon(fill.Path);
        (double X, double Y) centre = (polygon.Average(p => p.X), polygon.Average(p => p.Y));
        Assert.Equal(2, Math.Abs(Winding(centre, polygon)));
        Assert.Equal(0, Crossings(centre, polygon) % 2);
    }

    [Fact]
    public void The_translucent_fill_names_its_ExtGState_inside_a_save_restore_pair()
    {
        // FS-07 §5's `gs`, and FS-07 OPEN-13's constraint on where a translucent op may sit: §4
        // writes a `gs` only below alpha 255 and §5 mints no ExtGState for 255, so an opaque op
        // after a translucent one in the same scope would paint translucent — which the writer
        // refuses. The fixture wraps its one translucent fill in save/restore, which is the route
        // OPEN-13 records as accepted, and this is what keeps the page a page both back-ends can
        // draw rather than one the vector side declines.
        string[] lines = Lines(Play(1.0));

        Assert.Equal(1, Page().Ops.OfType<IrFillRectOp>().Count(fill => (fill.Rgba & 0xFFu) != 0xFFu));
        Assert.Equal("/GS1 gs", Assert.Single(lines, line => line.EndsWith(" gs", StringComparison.Ordinal)));
        Assert.Equal(
            "/GS1 << /ca 0.5020 /CA 0.5020 >>",
            SpecFixtures.ExtGStateListing(PdfExtGStateTable.Collect(Document())).TrimEnd('\n'));

        int gs = Array.FindIndex(lines, line => line == "/GS1 gs");
        Assert.Equal("q", lines[gs - 1]);
        Assert.Equal("Q", lines[gs + 3]);
    }

    [Fact]
    public void The_input_carries_the_whole_disagreement_surface_its_README_lists()
    {
        // The firing control for everything above. Each assertion is only as broad as the display
        // list is, and a fixture edited down — one cap, no raised glyph, a convex fill — would keep
        // its name while proving a fraction of what its row claims.
        IrPage page = Page();

        Assert.Equal(WidthPt, page.WidthPt);
        Assert.Equal(HeightPt, page.HeightPt);

        List<IrStrokePathOp> strokes = [.. page.Ops.OfType<IrStrokePathOp>()];
        Assert.Equal(Enum.GetValues<IrLineCap>(), [.. strokes.Select(stroke => stroke.Cap).Order()]);
        Assert.Equal(Enum.GetValues<IrLineJoin>(), [.. strokes.Select(stroke => stroke.Join).Order()]);
        Assert.Contains(strokes, stroke => stroke.Dash is not null);
        Assert.Contains(strokes, stroke => stroke.Dash is null);

        // A dashed stroke's gaps have to be wider than its own caps project into them, or the
        // dashes close up and the fixture renders as a solid line on both sides — agreeing about
        // nothing. Two square caps project a whole stroke width into a gap; a butt cap none.
        foreach (IrStrokePathOp stroke in strokes.Where(stroke => stroke.Dash is not null))
        {
            double projection = stroke.Cap == IrLineCap.Butt ? 0.0 : stroke.WidthPt;
            for (int i = 0; i < stroke.Dash!.Count; i++)
            {
                if ((stroke.Dash.Count & 1) == 1 || (i & 1) == 1)
                {
                    Assert.True(
                        stroke.Dash[i] > projection,
                        FormattableString.Invariant(
                            $"a gap of {stroke.Dash[i]} pt is not wider than the {projection} pt two {stroke.Cap} caps project into it."));
                }
            }
        }

        Assert.Single(page.Ops.OfType<IrLineOp>());
        Assert.Equal(IrFillRule.Evenodd, Assert.Single(page.Ops.OfType<IrFillPathOp>()).FillRule);
        Assert.Equal(2, page.Ops.OfType<IrClipRectOp>().Count());
        Assert.Contains(page.Ops.OfType<IrFillRectOp>(), fill => (fill.Rgba & 0xFFu) is > 0 and < 0xFF);

        IrTextOp run = Run();
        Assert.Contains(run.Glyphs, glyph => glyph.DyPt != 0.0);
        Assert.Contains(run.Glyphs, glyph => glyph.DxPt < 0.0);
        Assert.Contains(run.Glyphs, glyph => glyph.DxPt > 0.0);
        Assert.True(
            run.Glyphs.Select(static glyph => glyph.AdvPt).Distinct().Count() >= 3,
            "the run's advances no longer separate a running sum from a constant step.");
    }

    [Fact]
    public void The_README_says_which_of_the_rows_assertions_are_live_and_which_are_not_covered()
    {
        // FS-07's Fixtures row for this directory asks for a pixel diff "below harness threshold",
        // and since RE-976 that diff exists: the rasteriser FS-13 §3 step 2 pins reaches the raster
        // suite (RE-1047 put the PackageReference in tests/Rendlio.Harness.Pipeline, RE-1099 made
        // it reachable), FS-13 §3 step 4 states the threshold, and
        // Fs07RasterAgreementDiffTests consumes both. What a reader still cannot infer from a green
        // suite is what the diff does NOT compare, so the README has to say which of the row's
        // assertions are real, name the items that own the rest, and not overstate either. This is
        // what keeps it saying all three.
        //
        // RE-976 replaced this row's earlier form, which pinned the "waits on FS-13" wording and
        // the count of `Gated` table rows. That wording is now false and the flip is what this row
        // checks instead — deliberately, because deleting the paragraph that admitted the gap would
        // otherwise have been indistinguishable from closing it.
        string readme = Readme();

        Assert.Contains("FS-13 §3 step 2", readme, StringComparison.Ordinal);
        Assert.Contains("PDFtoImage", readme, StringComparison.Ordinal);
        Assert.Contains("RE-692", readme, StringComparison.Ordinal);
        Assert.Contains("Live", readme, StringComparison.Ordinal);
        Assert.Contains("Not covered", readme, StringComparison.Ordinal);

        // The two admissions are navigable: the items that own them are named, in a fixture README
        // where an RE-key is the established citation and the only public-safe spelling of it.
        Assert.Contains("RE-976", readme, StringComparison.Ordinal);

        // And the gap is stated at its real size. FS-13 §3 step 4 has the floor and the parameters;
        // step 2 rasterises at 150 dpi where this row is at 600. "There is no threshold" would be
        // the easy sentence and the wrong one, and the reconciliation is the gated half's first
        // decision rather than something for it to discover.
        //
        // `"150 dpi"` and not `"150"`: the pinned encoded digest below begins `15012a70…`, so a bare
        // `"150"` is satisfied by the digest and survives the deletion of both dpi sentences —
        // measured, by deleting them. The phrase occurs once, in the sentence meant.
        Assert.Contains("FS-13 §3 step 4", readme, StringComparison.Ordinal);
        Assert.Contains("0.9700", readme, StringComparison.Ordinal);
        Assert.Contains("150 dpi", readme, StringComparison.Ordinal);

        // The state TABLE, and not only the prose around it. Every needle above also occurs in the
        // paragraphs, so all of the table's lines could be deleted with this test — and the raster
        // suite — still green; measured, by deleting them. That table is the artefact a reader
        // consults to learn which of the row's assertions are real, so its rows are counted rather
        // than assumed.
        //
        // The `Not covered` count is the load-bearing one now, and it is exactly three: the run's
        // glyph SHAPES, which the diff cannot compare while this fixture's handoff is a four-byte
        // stand-in; the miter LIMIT, which no join on this page is sharp enough to show; and an
        // individual cap or join VALUE in the diff, which an SSIM mean over 4 278 100 windows
        // averages away. All three are measured, all three are filed, and each would otherwise be
        // the kind of admission that quietly disappears in a reflow. `Gated` must be gone outright
        // — RE-976 flipped those two rows Live, and a `Gated` row reappearing would mean the row's
        // acceptance had regressed without this file's prose saying so. The Live count is
        // deliberately NOT pinned: a new Live row is an assertion added, which is never the
        // regression this row is for.
        string[] rows = readme.Split('\n');

        Assert.Contains(rows, row => row.StartsWith("| **Live** |", StringComparison.Ordinal));
        Assert.DoesNotContain(rows, row => row.StartsWith("| **Gated** |", StringComparison.Ordinal));
        Assert.Equal(3, rows.Count(row => row.StartsWith("| **Not covered** |", StringComparison.Ordinal)));

        // And the one shared constant this page canNOT show. The pinned digest's own paragraph used
        // to list the miter limit among what it covers, and that was false: no join here has a miter
        // ratio above 1.118, so every limit at or above that draws the same picture and a rasteriser
        // that took Skia's default of 4 passes — measured, and filed as RE-982. A corrected sentence
        // with nothing holding it drifts back the way the wrong one arrived, so the admission is
        // pinned like every other claim in this file.
        //
        // `"1.118"` and `"RE-982"`: both occur only in the corrected prose — the digests above are
        // hex, so no dotted decimal can be satisfied by one, which is the trap `"150"` fell into.
        Assert.Contains("1.118", readme, StringComparison.Ordinal);
        Assert.Contains("RE-982", readme, StringComparison.Ordinal);

        // And the third admission, which arrived the same way the miter limit's did: the state
        // table claimed the diff covered "the six `cap`/`join` values", and it was measured false
        // — the SSIM mean moves 6e-8 when a bevel is drawn as a miter, against 0.029275 of
        // headroom. The claim is true of the byte-exact digest and not of the diff, so the row was
        // narrowed and the gap filed. Pinned for the same reason as RE-982's: a corrected sentence
        // with nothing holding it drifts back the way the wrong one arrived.
        //
        // Both needles occur only in the corrected prose, and neither can be satisfied by the hex
        // digests above — which is the trap `"150"` fell into two blocks up.
        Assert.Contains("RE-1113", readme, StringComparison.Ordinal);
        Assert.Contains("an individual `cap` or `join` value", readme, StringComparison.Ordinal);

        // The corrected LIST, as a phrase, rather than a negative assertion about the wrong one.
        // Re-inserting "the miter limit," into what the digest covers breaks this match, which is
        // the literal regression; a `DoesNotContain` on the old wording would pass the moment the
        // same false claim were reworded.
        //
        // Matched against the prose with its line breaks collapsed, because this needle spans one:
        // the claim is about the sentence, not about where the file happens to wrap, and pinning
        // the wrap would make re-flowing a paragraph a red.
        Assert.Contains(
            "the dash phase, the nested clip and the alpha composite",
            Unwrapped(readme),
            StringComparison.Ordinal);

        // The SECOND place the gap is admitted — "What a red here means", which is where a reader
        // holding a coverage question actually arrives, and so the mention least able to afford
        // going missing. It needs a needle of its own: `"1.118"` and `"RE-982"` above each occur in
        // BOTH admissions, so either passage satisfies both tokens by itself and this entire one
        // could be deleted with the vector suite at 34/34 and the raster at 15/15 — measured, by
        // deleting it. The clause below occurs only here, and it is the claim rather than a token
        // sitting near the claim.
        Assert.Contains(
            "the raster side's miter limit is not covered by this page",
            Unwrapped(readme),
            StringComparison.Ordinal);

        // And it still records what the numbers above rest on: the run, the face, and the two
        // shared definitions the whole fixture is about.
        Assert.Contains("GlyphPlacement.Resolve", readme, StringComparison.Ordinal);
        Assert.Contains("EmitterStrokeState", readme, StringComparison.Ordinal);
        Assert.Contains("xAbs_k = x + Σ_{i<k} adv_i + dx_k", readme, StringComparison.Ordinal);
        Assert.Contains(
            "f6418f708baede9789daef5d458c0f53d2a888af9820e8062934e504fedc6595",
            SpecFixtures.ReadRepositoryText("spec/fixtures/" + SpecFixtures.PdfRasterAgreementInput),
            StringComparison.Ordinal);
    }

    [Fact]
    public void The_input_is_a_valid_IR_document()
    {
        // EmitterFixtureInputTests already runs this over every discovered input.ir.json, including
        // this one. Repeated here because that suite is in another assembly: a reader debugging this
        // fixture should not have to know where else it is checked.
        IrValidationResult result = IrValidator.Validate(Document());

        Assert.True(result.IsValid, string.Join('\n', result.Errors));
    }

    /// <summary>
    /// Every glyph the produced stream draws, with the absolute origin ISO 32000-1 §9.4.3 puts it
    /// at — read back out of the operator text rather than out of the writer.
    /// </summary>
    /// <param name="advanceFactor">Scales the synthesised handoff's advances; see <see cref="Handoff"/>.</param>
    /// <returns>One entry per shown glyph, in draw order.</returns>
    /// <remarks>
    /// The walk is the viewer's: a text matrix sets the pen and the baseline, a shown glyph moves
    /// the pen by the <c>/W</c> value the emitter wrote for it, and a number <c>n</c> in a
    /// <c>TJ</c> array moves it by <c>−n/1000 × size</c>. Written here rather than borrowed from
    /// <see cref="PdfContentWriter"/> so that the comparison is against an independent reading of
    /// the bytes and not against the arithmetic that produced them.
    /// </remarks>
    private static (GlyphOrigin Origin, ushort Gid)[] GlyphsInStream(double advanceFactor)
    {
        using var emitter = new ContentStreamEmitter(PdfExtGStateTable.Collect(Document()));
        IrPlayback.Play(Document(), emitter, Meta(), PdfProfile.Pdf17, Handoff(advanceFactor));

        PdfEmbeddedFont font = emitter.Fonts[Run().FontId];
        List<(GlyphOrigin, ushort)> drawn = [];
        double pen = 0.0;
        double baseline = 0.0;

        foreach (string line in Lines(emitter.SinglePage()))
        {
            Match matrix = TextMatrix.Match(line);
            if (matrix.Success)
            {
                pen = Number(matrix.Groups["x"].Value);
                baseline = Number(matrix.Groups["y"].Value);
                continue;
            }

            if (!line.EndsWith(" Tj", StringComparison.Ordinal) && !line.EndsWith(" TJ", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (string token in Tokens(line))
            {
                if (token[0] == '<')
                {
                    // Consecutive glyphs with no adjustment between them share one hex string, four
                    // digits each — the gids themselves, because the font is Identity-H (§4).
                    for (int digit = 1; digit + 4 <= token.Length; digit += 4)
                    {
                        ushort gid = ushort.Parse(token.AsSpan(digit, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                        drawn.Add((new GlyphOrigin(pen, baseline), gid));
                        pen += font.NominalAdvancePt(gid, SizePt);
                    }
                }
                else
                {
                    pen -= Number(token) / 1000.0 * SizePt;
                }
            }
        }

        return [.. drawn];
    }

    /// <summary>The operand tokens of a <c>Tj</c> or <c>TJ</c> line: hex strings and numbers.</summary>
    /// <param name="line">The line, whose last token is the operator.</param>
    /// <returns>The tokens in order.</returns>
    private static IEnumerable<string> Tokens(string line) =>
        line.TrimEnd('J', 'j', 'T', ' ')
            .Trim('[', ']')
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(static token => token.Trim('>'));

    /// <summary>
    /// FS-06 §11.6's handoff for the fixture's one font, synthesised from the run's own advances.
    /// </summary>
    /// <param name="advanceFactor">
    /// Scales every advance. <c>1.0</c> is the face's own metric, to a quantum the run's <c>advPt</c>
    /// can express; anything else is a font the run was not shaped in, which §4's <c>TJ</c> rule has
    /// to correct for glyph by glyph.
    /// </param>
    /// <returns>The payload lookup <c>Rendlio.Engine</c> would wire.</returns>
    /// <remarks>
    /// The subset bytes are a stand-in and are labelled as one: the content stream never reads them
    /// — <c>PDF/min-text</c> is the fixture that plays a real FS-06 subset, and the object half of
    /// the emitter is not this fixture's subject. What has to be real is the gid → advance map,
    /// because <c>/W</c> and every <c>TJ</c> adjustment are written from it.
    /// </remarks>
    private static Dictionary<int, PdfFontPayload> Handoff(double advanceFactor)
    {
        IrTextOp run = Run();
        var advances = new SortedDictionary<ushort, ushort> { [0] = 1 };
        var unicode = new SortedDictionary<ushort, string>();

        for (int k = 0; k < run.Glyphs.Count; k++)
        {
            ushort gid = run.Glyphs[k].Gid;
            advances[gid] = (ushort)Math.Round(run.Glyphs[k].AdvPt * advanceFactor * UnitsPerEm / SizePt);
            unicode[gid] = run.Unicode[k].ToString(CultureInfo.InvariantCulture);
        }

        return new Dictionary<int, PdfFontPayload>
        {
            [run.FontId] = new(
                new byte[] { 0x00, 0x01, 0x00, 0x00 },
                "AGREEM",
                [.. advances.Keys],
                unicode,
                advances,
                UnitsPerEm,

                // maxp.numGlyphs of the stand-in program: one past the highest gid this
                // handoff defines, so FS-07 §7 row 6's CIDSet is exactly as wide as the
                // payload's glyphs and no wider.
                (ushort)(advances.Keys.Max() + 1),
                                                 SyntheticStyle.None),
        };
    }

    [Fact]
    public void The_synthesised_advances_are_the_design_units_the_runs_own_advPt_was_rounded_from()
    {
        // What makes the factor-1.0 handoff the face's metric rather than a number invented here.
        // FS-08 §6.1 rule 6 quantises a point advance to 1e-4, so `advPt × em / size` is not
        // integral — but it is within half a quantum of the integer it came from, and that is the
        // claim: the run was shaped in an em of 2048, and these are its hmtx values.
        IrTextOp run = Run();
        IReadOnlyDictionary<ushort, ushort> advances = Handoff(1.0)[run.FontId].GidToAdvance;

        foreach (IrGlyph glyph in run.Glyphs)
        {
            double roundTrip = advances[glyph.Gid] * SizePt / UnitsPerEm;

            Assert.True(
                Math.Abs(roundTrip - glyph.AdvPt) <= 0.00005,
                FormattableString.Invariant(
                    $"gid {glyph.Gid}'s advance of {glyph.AdvPt} pt is not {advances[glyph.Gid]} design units over an em of {UnitsPerEm}; it round-trips to {roundTrip}."));
        }
    }

    /// <summary>FS-07 §4's cap/join operand table, read out of the FS file: <c>cap:round</c> → <c>1</c>.</summary>
    /// <returns>The six rows, keyed <c>field:token</c>.</returns>
    private static Dictionary<string, string> CapJoinOperands()
    {
        Dictionary<string, string> table = [];

        foreach (string line in SpecFixtures.ReadRepositoryText("docs/FS/FS-07-pdf-png-output.md").Split('\n'))
        {
            Match row = CapJoinRow.Match(line.Trim());
            if (!row.Success)
            {
                continue;
            }

            string field = row.Groups["field"].Value;
            Assert.Equal(field == "cap" ? "J" : "j", row.Groups["op"].Value);
            table[field + ":" + row.Groups["token"].Value] = row.Groups["digit"].Value;
        }

        // The six rows FS-07 §4 states. Fewer means the table moved and this test is reading a
        // different part of the file — which would otherwise surface as a missing-key exception
        // with nothing pointing at the FS.
        Assert.Equal(6, table.Count);

        return table;
    }

    /// <summary>The FS-08 §3.1 JSON token for an enum value, which is its name lower-cased.</summary>
    /// <typeparam name="T">The enum.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>The token.</returns>
    private static string Token<T>(T value)
        where T : struct, Enum =>
        value.ToString()!.ToLowerInvariant();

    /// <summary>One number as <see cref="PdfOperands.Coordinate"/> writes it.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The operand.</returns>
    private static string Operand(double value) => PdfOperands.Coordinate(value);

    /// <summary>One operand read back, in the invariant culture the stream is written in.</summary>
    /// <param name="text">The operand text.</param>
    /// <returns>Its value.</returns>
    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    /// <summary>The vertices of a path built only from <c>M</c>, <c>L</c> and <c>Z</c>.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The closed polygon's vertices, without repeating the first.</returns>
    private static (double X, double Y)[] Polygon(IReadOnlyList<IrPathSeg> path)
    {
        List<(double X, double Y)> points = [];

        foreach (IrPathSeg segment in path)
        {
            if (segment.Cmd is 'M' or 'L')
            {
                points.Add((segment.Args[0], segment.Args[1]));
            }
            else
            {
                Assert.Equal('Z', segment.Cmd);
            }
        }

        return [.. points];
    }

    /// <summary>The nonzero winding number of a closed polygon about a point.</summary>
    /// <param name="point">The point.</param>
    /// <param name="polygon">The polygon's vertices, implicitly closed.</param>
    /// <returns>The signed number of times the polygon wraps the point.</returns>
    private static int Winding((double X, double Y) point, (double X, double Y)[] polygon)
    {
        int winding = 0;

        for (int i = 0; i < polygon.Length; i++)
        {
            (double X, double Y) a = polygon[i];
            (double X, double Y) b = polygon[(i + 1) % polygon.Length];

            if (a.Y <= point.Y)
            {
                if (b.Y > point.Y && Side(a, b, point) > 0.0)
                {
                    winding++;
                }
            }
            else if (b.Y <= point.Y && Side(a, b, point) < 0.0)
            {
                winding--;
            }
        }

        return winding;
    }

    /// <summary>How many polygon edges a ray from the point crosses — the even-odd count.</summary>
    /// <param name="point">The point.</param>
    /// <param name="polygon">The polygon's vertices, implicitly closed.</param>
    /// <returns>The crossing count.</returns>
    private static int Crossings((double X, double Y) point, (double X, double Y)[] polygon)
    {
        int crossings = 0;

        for (int i = 0; i < polygon.Length; i++)
        {
            (double X, double Y) a = polygon[i];
            (double X, double Y) b = polygon[(i + 1) % polygon.Length];

            if (a.Y > point.Y != b.Y > point.Y
                && point.X < (((b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y)) + a.X))
            {
                crossings++;
            }
        }

        return crossings;
    }

    /// <summary>Which side of the directed edge <c>a → b</c> a point lies on.</summary>
    /// <param name="a">The edge's start.</param>
    /// <param name="b">The edge's end.</param>
    /// <param name="point">The point.</param>
    /// <returns>Positive left, negative right, zero collinear.</returns>
    private static double Side((double X, double Y) a, (double X, double Y) b, (double X, double Y) point) =>
        ((b.X - a.X) * (point.Y - a.Y)) - ((point.X - a.X) * (b.Y - a.Y));

    /// <summary>Plays the fixture and returns the one page's operator text.</summary>
    /// <param name="advanceFactor">Scales the synthesised handoff's advances.</param>
    /// <returns>The produced content stream.</returns>
    private static string Play(double advanceFactor)
    {
        using var emitter = new ContentStreamEmitter(PdfExtGStateTable.Collect(Document()));

        IrPlayback.Play(Document(), emitter, Meta(), PdfProfile.Pdf17, Handoff(advanceFactor));

        return emitter.SinglePage();
    }

    /// <summary>A produced stream's lines, without the trailing empty one the final LF produces.</summary>
    /// <param name="stream">The content stream.</param>
    /// <returns>One entry per operator sequence.</returns>
    private static string[] Lines(string stream) => stream.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The fixture's README, as committed.</summary>
    /// <returns>Its text.</returns>
    private static string Readme() =>
        SpecFixtures.ReadRepositoryText("spec/fixtures/" + SpecFixtures.PdfRasterAgreementReadme);

    /// <summary>The same text with every run of whitespace collapsed to one space.</summary>
    /// <param name="text">The README.</param>
    /// <returns>Its prose, independent of where the file wraps.</returns>
    /// <remarks>
    /// For the needles that are whole clauses rather than tokens. The committed file is hard-wrapped
    /// at about 100 columns, so a clause of any length straddles a newline and a raw match would be
    /// pinning the wrap rather than the sentence — re-flowing a paragraph would then be a red.
    /// Needles that are single tokens are matched against the raw text, where a line-anchored check
    /// such as the Live/Gated row count still means what it says.
    /// </remarks>
    private static string Unwrapped(string text) => Whitespace.Replace(text, " ");

    /// <summary>FS-07 §1's document metadata for the fixture — the derivation every PDF fixture shares.</summary>
    /// <returns>The metadata.</returns>
    private static PdfDocMeta Meta() => PdfEmission.DeterministicMeta(Document());

    private static DocumentIr Document() =>
        IrJson.ReadUtf8(SpecFixtures.ReadAllBytes(SpecFixtures.PdfRasterAgreementInput));

    private static IrPage Page() => Assert.Single(Document().Pages);

    private static IrTextOp Run() => Assert.Single(Page().Ops.OfType<IrTextOp>());
}
