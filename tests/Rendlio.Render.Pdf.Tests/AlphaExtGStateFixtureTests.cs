using System.Text;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <c>spec/fixtures/PDF/alpha-extgstate</c> — FS-07 §5's alpha: one shared <c>ExtGState</c> per
/// distinct alpha below 255, named <c>/GS1</c>…<c>/GSn</c> in ascending alpha order, applied with
/// <c>gs</c> before the paint op, and no <c>gs</c> at all for an opaque one.
/// </summary>
/// <remarks>
/// <para>
/// <b>The load-bearing property is the ordering, and the fixture is built to separate it.</b> The
/// page paints its three alphas in the sequence 0x80, 0x20, 0xC0, so first-use order and ascending
/// order disagree on every name: an emitter that named them as it met them would produce
/// <c>/GS1</c> for 0x80 and this fixture reddens on the first line of the golden. §5 calls the
/// order deterministic and §8.3 gives the ExtGStates a fixed slot in the object traversal order, so
/// the name a state gets decides an object number — first-use order would make that number a
/// function of paint sequence, and two documents with the same colours in a different z-order would
/// differ in bytes.
/// </para>
/// <para>
/// Everything below the two golden comparisons exists for the reason
/// <see cref="ClipNestingFixtureTests"/>'s does: a golden fails loudly and says nothing about which
/// property broke, and it stays green if someone edits the emitter and the golden into agreeing on
/// something wrong. The structural assertions are the properties §5 states, checked against the
/// input rather than against the golden.
/// </para>
/// <para>
/// The page's last three ops are a translucent <c>fillPath</c>, <c>strokePath</c> and <c>line</c>
/// — the three paint rows that landed opaque with a placeholder refusal naming this feature, which
/// this fixture's owner lifts. Each reuses one of the page's three alphas, so the table is
/// unchanged and what they add is §4's <c>[gs]</c> on three more rows, with every state shared by
/// two different rows.
/// </para>
/// </remarks>
public sealed class AlphaExtGStateFixtureTests
{
    /// <summary>
    /// The alphas the input paints with, in the order it paints them (README's table): five fills,
    /// then the path, the stroke and the line.
    /// </summary>
    private static readonly byte[] PaintOrder = [0xFF, 0x80, 0x20, 0xC0, 0x80, 0x80, 0xC0, 0x20];

    [Fact]
    public void Playing_the_input_reproduces_the_golden_content_stream()
    {
        // The load-bearing assertion, through IrPlayback rather than op by op: what is pinned is the
        // sequence FS-07 §1's playback order produces, which is the one the engine will use.
        string golden = Encoding.UTF8.GetString(SpecFixtures.ReadAllBytes(SpecFixtures.AlphaExtGStateGolden));

        Assert.Equal(golden, Play());
    }

    [Fact]
    public void The_bytes_the_seam_returns_are_the_goldens_bytes()
    {
        // The text comparison above is the readable half of the claim; what a PDF stream object
        // carries is bytes, and Encoding.UTF8 on the way out is where a BOM or a non-ASCII byte
        // would enter without changing a character.
        byte[] golden = SpecFixtures.ReadAllBytes(SpecFixtures.AlphaExtGStateGolden);

        Assert.Equal(golden, PlayBytes());
    }

    [Fact]
    public void Collecting_the_input_reproduces_the_golden_ExtGState_table()
    {
        // The resource half of §5, which the content stream can only reference: the names, their
        // order, and the `ca`/`CA` operand text each dictionary carries. The file's line layout is
        // this fixture's; both halves of every line are the emitter's own strings, so a digit or a
        // key edited in PdfExtGState reddens here.
        string golden = Encoding.UTF8.GetString(SpecFixtures.ReadAllBytes(SpecFixtures.AlphaExtGStateStates));

        Assert.Equal(golden, SpecFixtures.ExtGStateListing(Table()));
    }

    [Fact]
    public void Playing_the_input_twice_produces_byte_identical_streams()
    {
        // FS-07 §8's own acceptance clause. The golden comparison re-reads one committed file and
        // cannot make this statement; a second play is what separates "the emitter is
        // deterministic" from "the emitter agreed with a file once". It matters more here than for
        // an opaque fixture: the names come out of a HashSet, whose iteration order is not the
        // ordering §5 asks for, so a sort that was dropped could still produce one self-consistent
        // run.
        byte[] first = PlayBytes();
        byte[] second = PlayBytes();

        Assert.Equal(first, second);
        Assert.NotEmpty(first);
    }

    [Fact]
    public void Playing_the_input_under_a_hostile_number_culture_reproduces_the_golden()
    {
        // The `ca`/`CA` operands are the new numbers on this page, and a comma-decimal host writes
        // "0,5020" — which is not a parse error but two operands where the dictionary declares one.
        // PdfOperandsTests holds the leaf formatter to the invariant culture; this holds the whole
        // emission, including the composition steps between formatters.
        byte[] golden = SpecFixtures.ReadAllBytes(SpecFixtures.AlphaExtGStateGolden);
        string states = Encoding.UTF8.GetString(SpecFixtures.ReadAllBytes(SpecFixtures.AlphaExtGStateStates));

        HostileCulture.Run(() =>
        {
            Assert.Equal(golden, PlayBytes());
            Assert.Equal(states, SpecFixtures.ExtGStateListing(Table()));
        });
    }

    [Theory]
    [InlineData(SpecFixtures.AlphaExtGStateGolden)]
    [InlineData(SpecFixtures.AlphaExtGStateStates)]
    public void A_golden_is_committed_with_LF_endings_and_no_BOM(string relativePath)
    {
        // A CRLF golden matches on a Windows checkout and fails on Linux, in files the repo-wide
        // format gate does not read because no project contains them.
        byte[] bytes = SpecFixtures.ReadAllBytes(relativePath);

        Assert.False(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        Assert.DoesNotContain((byte)'\r', bytes);
        Assert.Equal((byte)'\n', bytes[^1]);
    }

    [Fact]
    public void The_table_holds_one_state_per_distinct_alpha_and_no_more()
    {
        // §5's "each distinct alpha value < 255": the page paints eight ops carrying four alphas,
        // one of which is opaque and three of which repeat — the path, the stroke and the line each
        // reuse a fill's — so three states is the answer only if the collection is distinct AND
        // excludes 255. Read off the input, so an edited fixture cannot leave a stale count here.
        byte[] translucent = [.. Alphas().Where(alpha => alpha != PdfExtGStateTable.Opaque).Distinct()];

        Assert.Equal(8, Alphas().Count);
        Assert.Equal(3, translucent.Length);
        Assert.Equal(translucent.Length, Table().States.Count);
    }

    [Fact]
    public void GS1_is_the_lowest_alpha_and_the_names_ascend_with_it()
    {
        // The property the fixture exists for, stated three ways because each is a different way to
        // get it wrong: the first name goes to the smallest alpha (not the first painted), the
        // alphas come out ascending, and the names are /GS1..n in that order with no gap.
        IReadOnlyList<PdfExtGState> states = Table().States;

        Assert.Equal(Alphas().Where(alpha => alpha != PdfExtGStateTable.Opaque).Min(), states[0].Alpha);
        Assert.Equal([.. states.Select(state => state.Alpha).Order()], [.. states.Select(state => state.Alpha)]);
        Assert.Equal(["/GS1", "/GS2", "/GS3"], [.. states.Select(state => state.Name)]);
    }

    [Fact]
    public void The_names_are_not_the_ones_first_use_order_would_have_given()
    {
        // The firing control for the test above, and the whole reason this fixture paints out of
        // order. Without it, "ascending" and "first-use" would be the same claim over a page whose
        // alphas happened to arrive sorted, and every assertion here would pass over the wrong
        // implementation.
        byte[] firstUse = [.. Alphas().Where(alpha => alpha != PdfExtGStateTable.Opaque).Distinct()];
        byte[] ascending = [.. Table().States.Select(state => state.Alpha)];

        Assert.NotEqual(firstUse, ascending);
        Assert.Equal([0x80, 0x20, 0xC0], firstUse);
        Assert.Equal([0x20, 0x80, 0xC0], ascending);
    }

    [Fact]
    public void Every_dictionary_carries_ca_and_CA_at_four_decimals_and_nothing_else()
    {
        // §5's object is `{ca: a/255, CA: a/255}` — two entries, one value. The regex is anchored so
        // a third entry cannot slip in: /BM is the tempting one (§5 says blend mode is always
        // Normal, and Normal is what ISO 32000-1 Table 58 means by its absence), and §7 row 8's
        // acceptance is that the emitter has no code paths for what it does not do.
        foreach (PdfExtGState state in Table().States)
        {
            Assert.Matches(@"^<< /ca [01]\.[0-9]{4} /CA [01]\.[0-9]{4} >>$", state.DictionaryText);
            Assert.Equal(
                PdfOperands.AlphaConstant(state.Alpha),
                state.AlphaConstant);
            Assert.Equal(
                $"<< /ca {state.AlphaConstant} /CA {state.AlphaConstant} >>",
                state.DictionaryText);
        }

        Assert.Equal(["0.1255", "0.5020", "0.7529"], [.. Table().States.Select(state => state.AlphaConstant)]);
    }

    [Fact]
    public void The_opaque_fill_carries_no_gs_and_every_translucent_op_carries_its_own()
    {
        // §4's `[gs]` bracket over the whole page: seven `gs` lines for seven translucent ops — a
        // repeated alpha writes its own rather than riding the earlier one, on a path and a stroke
        // as on a fill — and none for the white background. Counted off the golden, and the count
        // is derived from the input.
        string[] lines = Lines();
        int translucentOps = Alphas().Count(alpha => alpha != PdfExtGStateTable.Opaque);

        Assert.Equal(translucentOps, lines.Count(line => line.EndsWith(" gs", StringComparison.Ordinal)));
        Assert.Equal(
            ["/GS2 gs", "/GS1 gs", "/GS3 gs", "/GS2 gs", "/GS2 gs", "/GS3 gs", "/GS1 gs"],
            [.. lines.Where(line => line.EndsWith(" gs", StringComparison.Ordinal))]);

        // The opaque fill is the first op, so its `rg` is the golden's second line with no `gs`
        // between it and the flip prefix. That is the assertion a reader of §4's bracket wants.
        Assert.Equal(PdfContentWriter.FlipPrefix(Page().HeightPt), lines[0]);
        Assert.Equal("1.0000 1.0000 1.0000 rg", lines[1]);
    }

    [Fact]
    public void The_stream_names_no_blend_mode_no_soft_mask_and_no_transparency_group()
    {
        // FS-07 §5: "Blend mode is always Normal; no transparency groups, no soft masks except
        // image alpha SMasks (§6)" — and §7 row 9 is its acceptance. Normal is the value ISO
        // 32000-1 Table 58 gives an absent /BM, so writing nothing IS Normal; anything here would
        // be a byte no clause of FS-07 asks for.
        string stream = Play() + SpecFixtures.ExtGStateListing(Table());

        foreach (string name in (string[])["/BM", "/SMask", "/Group", "/Transparency", "Multiply", "Screen"])
        {
            Assert.DoesNotContain(name, stream, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_input_paints_every_row_that_carries_section_4s_gs_prefix_and_is_emitted()
    {
        // §4's `[gs]` is on FillRect, FillPath and StrokePath, and Line draws StrokePath's "same
        // paint state"; TextRun carries it too and is not emitted yet, so it is not here. The page
        // has to reach all four, or the golden pins §5's bracket on fewer rows than its README
        // claims — and nothing else, so a text or image op cannot arrive and turn this fixture's
        // red into a refusal from another row's owner. Whether the COLLECTOR reads the three
        // non-rectangle rows is PdfExtGStateTableTests's claim, over alphas no fillRect carries.
        string[] rows = [.. Page().Ops.Select(op => op.Op).Distinct()];

        Assert.Equal([IrOpNames.FillRect, IrOpNames.FillPath, IrOpNames.StrokePath, IrOpNames.Line], rows);
        Assert.Equal(1, Page().Ops.Count(op => op is IrFillPathOp));
        Assert.Equal(1, Page().Ops.Count(op => op is IrStrokePathOp));
        Assert.Equal(1, Page().Ops.Count(op => op is IrLineOp));
    }

    [Fact]
    public void Each_state_is_shared_by_a_fill_and_by_one_of_the_three_other_rows()
    {
        // §5's "one shared ExtGState per distinct alpha" is a statement about the document and not
        // about a row: the path, the stroke and the line each carry an alpha a fillRect also
        // carries, so every name in the golden is written by two different rows. Read by pairing
        // the golden's `gs` lines with the input's translucent ops in paint order — one each.
        string[] gsLines = [.. Lines().Where(line => line.EndsWith(" gs", StringComparison.Ordinal))];
        IrOp[] translucentOps = [.. Page().Ops.Where(op => AlphaOf(op) is { } alpha && alpha != PdfExtGStateTable.Opaque)];

        Assert.Equal(translucentOps.Length, gsLines.Length);

        var rowsByName = translucentOps
            .Zip(gsLines, (op, gs) => (Name: gs, Row: op.Op))
            .GroupBy(pair => pair.Name, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Select(pair => pair.Row).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
                StringComparer.Ordinal);

        Assert.Equal(["/GS1 gs", "/GS2 gs", "/GS3 gs"], [.. rowsByName.Keys.Order(StringComparer.Ordinal)]);
        Assert.Equal([IrOpNames.FillRect, IrOpNames.Line], rowsByName["/GS1 gs"]);
        Assert.Equal([IrOpNames.FillPath, IrOpNames.FillRect], rowsByName["/GS2 gs"]);
        Assert.Equal([IrOpNames.FillRect, IrOpNames.StrokePath], rowsByName["/GS3 gs"]);
    }

    [Fact]
    public void The_input_is_the_geometry_and_the_colours_its_readme_describes()
    {
        // The README's op table, in its order: three overlapping bars so the alphas composite over
        // each other and over the white background, plus a repeated-alpha bar across their feet.
        // The rasteriser's assertions and the veraPDF row will be written against these numbers, so
        // they are pinned before those exist.
        Assert.Equal(216.0, Page().WidthPt);
        Assert.Equal(144.0, Page().HeightPt);

        List<IrFillRectOp> fills = [.. Page().Ops.OfType<IrFillRectOp>()];
        Assert.Equal(5, fills.Count);

        Assert.Equal(new IrRect(0.0, 0.0, 216.0, 144.0), fills[0].Rect);
        Assert.Equal(0xFFFFFFFFu, fills[0].Rgba);
        Assert.Equal(new IrRect(18.0, 24.0, 96.0, 96.0), fills[1].Rect);
        Assert.Equal(0x4472C480u, fills[1].Rgba);
        Assert.Equal(new IrRect(60.0, 24.0, 96.0, 96.0), fills[2].Rect);
        Assert.Equal(0xC0000020u, fills[2].Rgba);
        Assert.Equal(new IrRect(102.0, 24.0, 96.0, 96.0), fills[3].Rect);
        Assert.Equal(0x00B050C0u, fills[3].Rgba);
        Assert.Equal(new IrRect(18.0, 108.0, 180.0, 24.0), fills[4].Rect);
        Assert.Equal(0x00000080u, fills[4].Rgba);

        // Then the three rows that are not rectangles, in the README's order: an orange triangle
        // over the bars, a purple arch over them, and a black band through them.
        Assert.Equal(8, Page().Ops.Count);

        IrFillPathOp triangle = Assert.IsType<IrFillPathOp>(Page().Ops[5]);
        double[] triangleArgs = [.. triangle.Path.SelectMany(segment => segment.Args)];
        Assert.Equal("MLLZ", new string([.. triangle.Path.Select(segment => segment.Cmd)]));
        Assert.Equal([30.0, 138.0, 108.0, 6.0, 186.0, 138.0], triangleArgs);
        Assert.Equal(0xED7D3180u, triangle.Rgba);
        Assert.Equal(IrFillRule.Nonzero, triangle.FillRule);

        IrStrokePathOp arch = Assert.IsType<IrStrokePathOp>(Page().Ops[6]);
        double[] archArgs = [.. arch.Path.SelectMany(segment => segment.Args)];
        Assert.Equal("MC", new string([.. arch.Path.Select(segment => segment.Cmd)]));
        Assert.Equal([12.0, 132.0, 60.0, 0.0, 156.0, 0.0, 204.0, 132.0], archArgs);
        Assert.Equal(0x7030A0C0u, arch.Rgba);
        Assert.Equal(6.0, arch.WidthPt);
        Assert.Null(arch.Dash);
        Assert.Equal(IrLineCap.Round, arch.Cap);
        Assert.Equal(IrLineJoin.Round, arch.Join);

        IrLineOp band = Assert.IsType<IrLineOp>(Page().Ops[7]);
        Assert.Equal((6.0, 72.0, 210.0, 72.0), (band.X1, band.Y1, band.X2, band.Y2));
        Assert.Equal(0x00000020u, band.Rgba);
        Assert.Equal(8.0, band.WidthPt);
        Assert.Null(band.Dash);

        Assert.Equal(PaintOrder, Alphas());
    }

    [Fact]
    public void The_three_bars_overlap_so_the_alphas_composite_rather_than_sit_side_by_side()
    {
        // What makes the fixture worth looking at, and what a well-meaning edit would flatten: if
        // the bars were disjoint, every one of them would composite against white only and a page
        // painted with three identical alphas would look almost the same. All three share a strip,
        // so the render shows two- and three-deep compositing.
        List<IrFillRectOp> bars = [.. Page().Ops.OfType<IrFillRectOp>().Skip(1).Take(3)];

        Assert.Equal(3, bars.Count);
        Assert.True(Overlaps(bars[0].Rect, bars[1].Rect), "bars 1 and 2 must overlap");
        Assert.True(Overlaps(bars[1].Rect, bars[2].Rect), "bars 2 and 3 must overlap");
        Assert.True(Overlaps(bars[0].Rect, bars[2].Rect), "bars 1 and 3 must overlap");

        // And the fourth translucent fill crosses their feet, so the repeated alpha is visible over
        // both a bar and the white background.
        IrRect foot = Page().Ops.OfType<IrFillRectOp>().Last().Rect;
        Assert.All(bars, bar => Assert.True(Overlaps(bar.Rect, foot), "the foot bar must cross every bar"));
        Assert.True(foot.Y + foot.H > bars[0].Rect.Y + bars[0].Rect.H, "the foot bar must extend below the bars");
    }

    [Fact]
    public void The_path_the_stroke_and_the_line_all_cross_the_bars()
    {
        // The same reason the bars overlap: a translucent op that sat on white alone would
        // composite against nothing, and the three rows this fixture adds are here to be SEEN
        // compositing over the fills. The triangle spans the bars and crosses their height, the
        // arch's ends sit below them with its control points above so the curve passes through
        // them, and the band runs through all three at one height.
        List<IrFillRectOp> bars = [.. Page().Ops.OfType<IrFillRectOp>().Skip(1).Take(3)];
        double barsLeft = bars.Min(bar => bar.Rect.X);
        double barsRight = bars.Max(bar => bar.Rect.X + bar.Rect.W);
        double barsTop = bars.Min(bar => bar.Rect.Y);
        double barsBottom = bars.Max(bar => bar.Rect.Y + bar.Rect.H);

        IrFillPathOp triangle = Assert.Single(Page().Ops.OfType<IrFillPathOp>());
        double[] xs = [.. triangle.Path.Where(segment => segment.Cmd != 'Z').Select(segment => segment.Args[0])];
        double[] ys = [.. triangle.Path.Where(segment => segment.Cmd != 'Z').Select(segment => segment.Args[1])];
        Assert.True(xs.Min() < bars[0].Rect.X + bars[0].Rect.W && xs.Max() > bars[2].Rect.X, "the triangle must reach every bar");
        Assert.True(ys.Min() < barsTop && ys.Max() > barsBottom, "the triangle must cross the bars top to bottom");

        IrStrokePathOp arch = Assert.Single(Page().Ops.OfType<IrStrokePathOp>());
        double[] archArgs = [.. arch.Path.SelectMany(segment => segment.Args)];
        Assert.True(archArgs[0] < barsLeft && archArgs[^2] > barsRight, "the arch must span the bars");
        Assert.True(archArgs[1] > barsBottom && archArgs[^1] > barsBottom, "the arch's ends must sit below the bars");
        Assert.True(archArgs[3] < barsTop && archArgs[5] < barsTop, "the arch's control points must sit above the bars");

        IrLineOp band = Assert.Single(Page().Ops.OfType<IrLineOp>());
        Assert.Equal(band.Y1, band.Y2);
        Assert.InRange(band.Y1, barsTop, barsBottom);
        Assert.True(band.X1 < barsLeft && band.X2 > barsRight, "the band must cross every bar");
    }

    [Fact]
    public void The_opaque_fill_is_painted_first_which_is_what_keeps_the_page_inside_OPEN_12()
    {
        // FS-07 OPEN-13: an opaque paint op after a translucent one at the same save depth inherits
        // the translucent `ca`/`CA`, because §4 writes a `gs` only below 255 and §5 mints no state
        // for 255. PdfContentWriter refuses that sequence rather than painting it wrong, so this
        // fixture's white background has to come first — and that is a property of the fixture, not
        // an accident of how it was typed.
        Assert.Equal(PdfExtGStateTable.Opaque, Alphas()[0]);
        Assert.All(Alphas().Skip(1), alpha => Assert.NotEqual(PdfExtGStateTable.Opaque, alpha));
    }

    [Fact]
    public void The_input_is_a_valid_IR_document()
    {
        // EmitterFixtureInputTests runs this over every discovered input.ir.json including this
        // one; repeated here because that suite is in another assembly, and this assembly's floor
        // should not depend on that one's discovery still finding the file.
        IrValidationResult result = IrValidator.Validate(Document());

        Assert.True(result.IsValid, string.Join('\n', result.Errors));
    }

    /// <summary>Plays the fixture's input and returns the one page's content stream.</summary>
    /// <returns>The produced content stream.</returns>
    private static string Play()
    {
        DocumentIr document = Document();
        using var emitter = new ContentStreamEmitter(PdfExtGStateTable.Collect(document));

        IrPlayback.Play(document, emitter, Meta(), PdfProfile.Pdf17, new Dictionary<int, PdfFontPayload>());

        return emitter.SinglePage();
    }

    /// <summary>Plays the fixture's input and returns the bytes the seam handed back.</summary>
    /// <returns>The produced bytes.</returns>
    private static byte[] PlayBytes()
    {
        DocumentIr document = Document();
        using var emitter = new ContentStreamEmitter(PdfExtGStateTable.Collect(document));

        return IrPlayback.Play(
            document,
            emitter,
            Meta(),
            PdfProfile.Pdf17,
            new Dictionary<int, PdfFontPayload>());
    }

    /// <summary>The golden's lines, without the trailing empty one the final LF produces.</summary>
    /// <returns>One entry per operator sequence.</returns>
    private static string[] Lines() =>
        Encoding.UTF8.GetString(SpecFixtures.ReadAllBytes(SpecFixtures.AlphaExtGStateGolden))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The document's <c>ExtGState</c> table — FS-07 §5's first pass over the input.</summary>
    /// <returns>The table.</returns>
    private static PdfExtGStateTable Table() => PdfExtGStateTable.Collect(Document());

    /// <summary>The alpha channel of every colour-bearing op the page carries, in paint order.</summary>
    /// <returns>The alphas.</returns>
    private static IReadOnlyList<byte> Alphas() => [.. Page().Ops.Select(AlphaOf).OfType<byte>()];

    /// <summary>
    /// The alpha channel of one op, or <see langword="null"/> for an op that paints no colour of its
    /// own — the four paint rows this fixture's owner emits, spelled here rather than borrowed from
    /// the collector under test.
    /// </summary>
    /// <param name="op">The op.</param>
    /// <returns>Its alpha, or <see langword="null"/>.</returns>
    private static byte? AlphaOf(IrOp op) => op switch
    {
        IrFillRectOp fill => (byte)(fill.Rgba & 0xFFu),
        IrFillPathOp fill => (byte)(fill.Rgba & 0xFFu),
        IrStrokePathOp stroke => (byte)(stroke.Rgba & 0xFFu),
        IrLineOp line => (byte)(line.Rgba & 0xFFu),
        _ => null,
    };

    private static DocumentIr Document() =>
        IrJson.ReadUtf8(SpecFixtures.ReadAllBytes(SpecFixtures.AlphaExtGStateInput));

    private static IrPage Page() => Assert.Single(Document().Pages);

    /// <summary>
    /// Metadata for the play. Every field is a constant: this fixture asserts nothing about §8 or
    /// §9, and a value derived from a clock or a digest would make the test non-deterministic for
    /// no gain.
    /// </summary>
    /// <returns>The metadata.</returns>
    private static PdfDocMeta Meta() => new(
        Title: null,
        Producer: "Rendlio Sheets 0.0.0",
        Creator: "Rendlio Sheets",
        CreationDate: DateTimeOffset.UnixEpoch,
        ModDate: DateTimeOffset.UnixEpoch,
        DocumentId: new byte[PdfDocMeta.DocumentIdLength]);

    /// <summary>Whether two rectangles share any area.</summary>
    /// <param name="a">One rectangle.</param>
    /// <param name="b">The other.</param>
    /// <returns>Whether they overlap.</returns>
    private static bool Overlaps(IrRect a, IrRect b) =>
        a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;
}
