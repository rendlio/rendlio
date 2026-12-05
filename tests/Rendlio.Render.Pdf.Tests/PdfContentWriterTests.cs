using System.Reflection;
using System.Text.RegularExpressions;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <see cref="PdfContentWriter"/> — FS-07 §3's flip prefix and seven of the nine rows of §4's
/// operator table it implements, each held to the operator sequence the table spells for it, with
/// §5's <c>[gs]</c> bracket asserted on the four paint rows among them. The other two are held
/// elsewhere: <c>TextRun</c> by <see cref="PdfContentWriterTextRunTests"/>, and <c>Image</c> by
/// <c>ImageDocumentShapeTests</c>, which reads its sequence off a produced document.
/// </summary>
public sealed class PdfContentWriterTests
{
    private const uint OpaqueBlue = 0x4472C4FFu;

    /// <summary>
    /// Everything the type itself declares, whatever its accessibility — the flags a census over an
    /// <see langword="internal"/> type needs. <c>DeclaredOnly</c> keeps <see cref="object"/>'s four
    /// inherited members out, so the count below is a count of this type's own surface.
    /// </summary>
    private const BindingFlags Declared =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static
        | BindingFlags.DeclaredOnly;

    private static readonly IrRect Unit = new(1.0, 2.0, 3.0, 4.0);

    /// <summary>
    /// A closed path over three of FS-08 §3.1's four commands, for the rows that take one.
    /// </summary>
    /// <remarks>
    /// Closed with a <c>Z</c> so <c>h</c> is on every path row's output; the fourth command,
    /// <c>C</c>, has its own test because its six operands are the only place an operand order can
    /// be got wrong.
    /// </remarks>
    private static readonly IrPathSeg[] Triangle =
    [
        new IrPathSeg('M', [0.0, 0.0]),
        new IrPathSeg('L', [10.0, 0.0]),
        new IrPathSeg('L', [5.0, 8.0]),
        new IrPathSeg('Z', []),
    ];

    /// <summary>The module whose Open table the refusal below cites, read as text.</summary>
    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";

    /// <summary>An Open-decisions id as FS-07's table and this type's refusal spell it.</summary>
    private static readonly Regex OpenDecisionId = new("OPEN-[0-9]+", RegexOptions.CultureInvariant);

    [Theory]
    [InlineData(144.0, "1 0 0 -1 0 144 cm")]
    [InlineData(841.89, "1 0 0 -1 0 841.89 cm")]
    [InlineData(0.0, "1 0 0 -1 0 0 cm")]
    public void The_flip_prefix_is_FS_07_3s_matrix_with_the_page_height(double heightPt, string expected) =>
        // The four fixed operands and their order are the whole content of §3's rule: `1 0 0 -1`
        // mirrors y and leaves x alone, `0 H` slides the origin down by the page height. A sign
        // flipped anywhere here renders every page upside down, which is the one defect a golden of
        // a symmetrical page could not catch — hence a height that is not the page's own width.
        Assert.Equal(expected, PdfContentWriter.FlipPrefix(heightPt));

    [Fact]
    public void A_new_stream_opens_with_the_flip_prefix_and_nothing_else()
    {
        var stream = new PdfContentWriter(144.0, PdfExtGStateTable.Empty);

        Assert.Equal("1 0 0 -1 0 144 cm\n", stream.ToStreamText());
        Assert.Equal(144.0, stream.PageHeightPt);
        Assert.Equal(0, stream.SaveDepth);
    }

    [Fact]
    public void The_prefix_uses_the_one_flip_helper()
    {
        // "The flip lives in exactly one place" is only true if the constructor consumes the helper
        // rather than spelling the matrix a second time. Two spellings agree until one is edited.
        double heightPt = 297.6378;

        Assert.StartsWith(
            PdfContentWriter.FlipPrefix(heightPt) + "\n",
            new PdfContentWriter(heightPt, PdfExtGStateTable.Empty).ToStreamText(),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Save_and_Restore_are_q_and_Q()
    {
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        stream.Save();
        Assert.Equal(1, stream.SaveDepth);
        stream.Restore();

        Assert.Equal("1 0 0 -1 0 10 cm\nq\nQ\n", stream.ToStreamText());
        Assert.Equal(0, stream.SaveDepth);
    }

    [Fact]
    public void ClipRect_is_re_W_n_in_IR_coordinates()
    {
        // §4's sequence in full: `re` builds the path, `W` intersects it with the current clip, `n`
        // ends the path without painting. `W` without a painting operator leaves the clip unapplied,
        // so the `n` is not decoration.
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        stream.Save();
        stream.ClipRect(new IrRect(36.0, 24.0, 144.0, 96.0));
        stream.Restore();

        Assert.Equal("36 24 144 96 re W n", Lines(stream)[2]);
    }

    [Fact]
    public void FillRect_is_rg_then_re_f()
    {
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        stream.FillRect(new IrRect(0.0, 0.0, 216.0, 144.0), OpaqueBlue);

        Assert.Equal(
            ["1 0 0 -1 0 10 cm", "0.2667 0.4471 0.7686 rg", "0 0 216 144 re f"],
            Lines(stream));
    }

    [Fact]
    public void FillRect_takes_the_colour_channels_in_RGB_order()
    {
        // 0xRRGGBBAA (FS-08 §4) into `r g b rg`. A byte-order slip is invisible on any grey or on
        // the fixture's white and black, so the check needs three distinct channels.
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        stream.FillRect(Unit, 0x336699FFu);

        Assert.Equal("0.2000 0.4000 0.6000 rg", Lines(stream)[1]);
    }

    [Fact]
    public void FillRect_takes_the_rect_operands_in_x_y_w_h_order()
    {
        // Four distinct values, so a transposed pair shows. `re`'s operands are a corner and a size,
        // not two corners — a reader who assumed x1 y1 x2 y2 would produce this same line for a
        // different rectangle.
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        stream.FillRect(Unit, 0x000000FFu);

        Assert.Equal("1 2 3 4 re f", Lines(stream)[2]);
    }

    [Theory]
    [InlineData(0x4472C400u)]
    [InlineData(0x4472C401u)]
    [InlineData(0x4472C480u)]
    [InlineData(0x4472C4FEu)]
    public void FillRect_prefixes_a_translucent_fill_with_the_gs_for_its_alpha(uint rgba)
    {
        // FS-07 §4's `[gs]` bracket, filled. Alpha 0 and 254 are in the rows because §5's rule is
        // "< 255" with no floor: a fully transparent fill still gets a state, and the value one
        // below opaque must not be swept into the opaque arm by a `>=`/`>` slip.
        var stream = new PdfContentWriter(10.0, Table((byte)(rgba & 0xFFu)));

        stream.FillRect(Unit, rgba);

        Assert.Equal(
            ["1 0 0 -1 0 10 cm", "/GS1 gs", "0.2667 0.4471 0.7686 rg", "1 2 3 4 re f"],
            Lines(stream));
    }

    [Fact]
    public void FillRect_writes_no_gs_for_an_opaque_fill()
    {
        // The other half of §4's bracket, and the reason the `[…]` is in the table at all: alpha 255
        // gets no ExtGState (§5 collects values < 255), so it gets no operand either. Asserted over
        // a table that DOES hold states, so "no gs" is a decision about this fill rather than an
        // empty table having nothing to name.
        var stream = new PdfContentWriter(10.0, Table(0x80));

        stream.FillRect(Unit, 0x4472C4FFu);

        Assert.Equal(["1 0 0 -1 0 10 cm", "0.2667 0.4471 0.7686 rg", "1 2 3 4 re f"], Lines(stream));
    }

    [Fact]
    public void FillRect_repeats_the_gs_rather_than_coalescing_two_fills_of_one_alpha()
    {
        // FS-07 §5 applies the state "before the paint op", so each op writes its own. Dropping the
        // second changes nothing a viewer does, which is exactly why it is tempting — and it would
        // make the emitted bytes a function of how a producer happened to order two fills, so a
        // golden could no longer be read off the display list.
        var stream = new PdfContentWriter(10.0, Table(0x80));

        stream.FillRect(Unit, 0x4472C480u);
        stream.FillRect(Unit, 0x00000080u);

        Assert.Equal(2, Lines(stream).Count(line => line == "/GS1 gs"));
    }

    [Fact]
    public void FillRect_refuses_an_opaque_fill_under_an_established_translucent_alpha()
    {
        // FS-07 OPEN-13. `gs` is written only for alpha < 255 and §5 mints no state for 255, so an
        // opaque fill after a translucent one inherits the translucent `ca`/`CA` and paints wrong.
        // FS-07 states no rule for restoring opacity, so this refuses rather than inferring one:
        // a throw is diagnosable, a page that is quietly 50% transparent is not.
        var stream = new PdfContentWriter(10.0, Table(0x80));

        stream.FillRect(Unit, 0x4472C480u);

        NotSupportedException error =
            Assert.Throws<NotSupportedException>(() => stream.FillRect(Unit, 0x000000FFu));

        Assert.Contains("OPEN-13", error.Message, StringComparison.Ordinal);
        Assert.Contains("fillRect", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_restore_gives_back_the_opacity_a_translucent_fill_established()
    {
        // Why the guard above is per graphics-state scope and not per page: `Q` restores `ca`/`CA`
        // along with the rest of the state, so this sequence is well formed and must be accepted.
        // A blanket "this page has painted something translucent" guard would refuse it, and would
        // then be refusing the one construction that already solves OPEN-13's case.
        var stream = new PdfContentWriter(10.0, Table(0x80));

        stream.Save();
        stream.FillRect(Unit, 0x4472C480u);
        stream.Restore();
        stream.FillRect(Unit, 0x000000FFu);

        Assert.Equal(
            ["1 0 0 -1 0 10 cm", "q", "/GS1 gs", "0.2667 0.4471 0.7686 rg", "1 2 3 4 re f", "Q", "0.0000 0.0000 0.0000 rg", "1 2 3 4 re f"],
            Lines(stream));
    }

    [Fact]
    public void A_save_inherits_the_alpha_the_outer_scope_established()
    {
        // The mirror of the test above, and the half a stack could get wrong in the other
        // direction: `q` COPIES the graphics state, so the inner scope opens already translucent
        // and an opaque fill inside it is refused too. A stack that pushed "opaque" on `q` would
        // accept it and emit a wrong page.
        var stream = new PdfContentWriter(10.0, Table(0x80));

        stream.FillRect(Unit, 0x4472C480u);
        stream.Save();

        Assert.Throws<NotSupportedException>(() => stream.FillRect(Unit, 0x000000FFu));
    }

    [Fact]
    public void A_save_two_deep_inherits_the_scope_it_was_opened_in_and_not_the_pages()
    {
        // The nesting the two tests above cannot separate. Both run at depth 0 or 1, where "the
        // enclosing scope's alpha" and "the page scope's alpha" are the same slot — so a `q` that
        // copied the page's alpha instead of the current one passes both. Here the translucent fill
        // is at depth 1 and the `q` after it opens depth 2: the inner scope inherits 0x80 because
        // `q` copies the graphics state, and the opaque fill inside it is therefore refused. Reading
        // the page scope instead would find opacity and emit a fill that renders 50% transparent.
        var stream = new PdfContentWriter(10.0, Table(0x80));

        stream.Save();
        stream.FillRect(Unit, 0x4472C480u);
        stream.Save();

        NotSupportedException error =
            Assert.Throws<NotSupportedException>(() => stream.FillRect(Unit, 0x000000FFu));

        Assert.Contains("alpha 128", error.Message, StringComparison.Ordinal);
        Assert.Equal(2, stream.SaveDepth);
    }

    [Fact]
    public void The_open_decision_the_refusal_cites_is_FS_07s_row_for_the_opaque_after_translucent_case()
    {
        // The tests above check that the message names OPEN-13, and OPEN-13 is the third id this
        // row has carried: it was filed as OPEN-9, and twice since a sibling front has landed an
        // FS-07 Open row under the number this refusal was citing, the table has kept the sibling's
        // row under that id and this one has been renumbered — at nineteen citations in eight
        // files, found by hand each time. A literal `Assert.Contains("OPEN-13", …)` is green on
        // both sides of that event, so the coupling is read rather than spelled: the id in the
        // thrown message is looked up in FS-07's table, the row it lands on has to be the one about
        // an opaque op under an established translucent alpha, and §5's own paragraph has to send
        // its reader to the same row. A renumber that misses the message, or the paragraph, or
        // moves the question to another row, reddens here and names which.
        var stream = new PdfContentWriter(10.0, Table(0x80));
        stream.FillRect(Unit, 0x4472C480u);

        NotSupportedException error =
            Assert.Throws<NotSupportedException>(() => stream.FillRect(Unit, OpaqueBlue));

        string id = Assert.Single(
            OpenDecisionId.Matches(error.Message).Select(match => match.Value).Distinct(StringComparer.Ordinal));

        string document = SpecFixtures.ReadRepositoryText(Fs07).Replace("\r\n", "\n", StringComparison.Ordinal);
        string row = Assert.Single(
            Section(document, "## Open decisions").Split('\n'),
            line => line.StartsWith($"| {id} |", StringComparison.Ordinal));
        string question = row.Split('|')[2];

        Assert.Contains("opaque", question, StringComparison.Ordinal);
        Assert.Contains("translucent", question, StringComparison.Ordinal);
        Assert.Contains("`gs`", question, StringComparison.Ordinal);

        Assert.Contains(
            $"**{id}** owns the question",
            Section(document, "## 5. Colour and transparency"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_restore_gives_back_the_outer_scopes_alpha_rather_than_full_opacity()
    {
        // `Q` restores the graphics state the matching `q` saved — which is the OUTER scope's alpha,
        // not opacity and not the inner scope's. Three ways to get it wrong and one right, and the
        // page-scope translucency is what tells them apart: resetting to opaque on `Q` would accept
        // the opaque fill, keeping the inner 0x20 would name 32 in the refusal, and both would pass
        // `A_restore_gives_back_the_opacity_a_translucent_fill_established`, whose outer scope is
        // the page's own and therefore already opaque.
        //
        // The refusal is asserted with NOTHING between it and the `Q`, and that ordering is the
        // test: an earlier draft painted the outer alpha again first, which re-establishes 0x80 by
        // itself and made a `Q` that reset to opacity indistinguishable from a correct one.
        var stream = new PdfContentWriter(10.0, Table(0x20, 0x80));

        stream.FillRect(Unit, 0x4472C480u);
        stream.Save();
        stream.FillRect(Unit, 0x00000020u);
        stream.Restore();

        NotSupportedException error =
            Assert.Throws<NotSupportedException>(() => stream.FillRect(Unit, 0x000000FFu));

        Assert.Contains("alpha 128", error.Message, StringComparison.Ordinal);

        // The refusal writes nothing, so the restored scope still names 0x80's own state — and the
        // three operands are the document-wide names rather than a per-scope numbering.
        stream.FillRect(Unit, 0x4472C480u);

        Assert.Equal(
            ["/GS2 gs", "/GS1 gs", "/GS2 gs"],
            [.. Lines(stream).Where(line => line.EndsWith(" gs", StringComparison.Ordinal))]);
    }

    [Fact]
    public void FillRect_refuses_an_alpha_the_documents_table_never_collected()
    {
        // The engine-bug arm: a page played against another document's table. Emitting no `gs`
        // would paint the fill opaque and naming a `/GSn` that was never written would produce a
        // PDF no viewer can render, so neither is a fallback.
        var stream = new PdfContentWriter(10.0, Table(0x80));

        InvalidOperationException error =
            Assert.Throws<InvalidOperationException>(() => stream.FillRect(Unit, 0x4472C420u));

        Assert.Contains("alpha 32", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Restore_without_a_Save_is_refused()
    {
        // A `Q` with nothing pushed underflows the viewer's graphics-state stack: the stream is
        // malformed, which is this type's defect rather than the document's.
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(stream.Restore);

        Assert.Contains("save depth 0", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_stream_that_ends_with_an_unmatched_Save_is_refused()
    {
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);
        stream.Save();
        stream.Save();
        stream.Restore();

        InvalidOperationException error =
            Assert.Throws<InvalidOperationException>(() => stream.ToStreamText());

        Assert.Contains("1 unmatched", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Nesting_tracks_depth_and_returns_to_zero()
    {
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        stream.Save();
        stream.Save();
        Assert.Equal(2, stream.SaveDepth);
        stream.Restore();
        Assert.Equal(1, stream.SaveDepth);
        stream.Restore();
        Assert.Equal(0, stream.SaveDepth);

        Assert.Equal("1 0 0 -1 0 10 cm\nq\nq\nQ\nQ\n", stream.ToStreamText());
    }

    [Fact]
    public void The_stream_is_LF_terminated_ascii()
    {
        // FS-07 §8 wants identical bytes everywhere, and a CR would arrive from nothing but a
        // careless edit to this type. Every operator and operand it writes is ASCII, so the UTF-8
        // encoding cannot introduce a byte that varies either.
        var stream = new PdfContentWriter(144.0, PdfExtGStateTable.Empty);
        stream.Save();
        stream.ClipRect(new IrRect(36.0, 24.0, 144.0, 96.0));
        stream.FillRect(new IrRect(0.0, 0.0, 216.0, 144.0), OpaqueBlue);
        stream.Restore();

        byte[] bytes = stream.ToUtf8Bytes();

        Assert.DoesNotContain((byte)'\r', bytes);
        Assert.Equal((byte)'\n', bytes[^1]);
        Assert.All(bytes, b => Assert.InRange(b, (byte)0x09, (byte)0x7E));
    }

    [Fact]
    public void The_stream_names_no_PdfSharp_type()
    {
        // ADR-001 confines PdfSharp to this assembly; keeping it out of this type as well is what
        // makes the whole operator table provable by a golden with no PDF library in the graph, and
        // what leaves nothing here to swap at M4. Checked over the type's own signatures because a
        // `using` this file does not have is not something a test can see.
        //
        // NonPublic and the constructors are in the flags because the type is internal machinery
        // behind the IPdfEmitter seam: BindingFlags.Public alone reaches none of its members and
        // would walk object's four inherited ones, passing whatever this file came to say.
        MethodBase[] members =
        [
            .. typeof(PdfContentWriter).GetMethods(Declared),
            .. typeof(PdfContentWriter).GetConstructors(Declared),
        ];

        Assert.All(
            members.SelectMany(TypesNamedBy),
            type => Assert.DoesNotContain(
                "PdfSharp",
                type.Assembly.GetName().Name ?? string.Empty,
                StringComparison.OrdinalIgnoreCase));

        // And the census has to have walked the type: four §4 rows, the prefix, the two outputs and
        // the three private helpers are more than this.
        Assert.True(members.Length >= 10, $"the census only found {members.Length} members");
    }

    [Theory]
    [InlineData(IrFillRule.Nonzero, "f")]
    [InlineData(IrFillRule.Evenodd, "f*")]
    public void FillPath_is_rg_then_the_path_then_the_fill_rules_own_operator(IrFillRule rule, string paint)
    {
        // PDF has no operand for the winding rule, it has two operators — so the `*` carries the
        // whole of `fillRule`, and an emitter that ignored the field would still produce a
        // well-formed page.
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        stream.FillPath(Triangle, OpaqueBlue, rule);

        Assert.Equal(
            [
                "1 0 0 -1 0 10 cm",
                "0.2667 0.4471 0.7686 rg",
                "0 0 m",
                "10 0 l",
                "5 8 l",
                "h",
                paint,
            ],
            Lines(stream));
    }

    [Fact]
    public void A_cubic_reaches_the_stream_as_c_with_its_six_operands_in_order()
    {
        // FS-08 §3.1's `C` and PDF's `c` take the same six numbers in the same order — two control
        // points and an endpoint — so the mapping is the letter and nothing else. Six distinct
        // values, so a transposed pair shows.
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        stream.FillPath(
            [new IrPathSeg('M', [0.0, 0.0]), new IrPathSeg('C', [1.0, 2.0, 3.0, 4.0, 5.0, 6.0])],
            0x000000FFu,
            IrFillRule.Nonzero);

        Assert.Equal("1 2 3 4 5 6 c", Lines(stream)[3]);
    }

    [Fact]
    public void StrokePath_writes_FS_07_4s_four_paint_groups_then_the_path_then_S()
    {
        // The row in full and in order: colour, width, dash, then cap/join/miter-limit. A reader
        // checks this against §4 one line at a time, which is why the groups are not run together.
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        stream.StrokePath(Triangle, OpaqueBlue, 2.5, [3.0, 1.5], IrLineCap.Square, IrLineJoin.Bevel);

        Assert.Equal(
            [
                "1 0 0 -1 0 10 cm",
                "0.2667 0.4471 0.7686 RG",
                "2.5 w",
                "[3 1.5] 0 d",
                "2 J 2 j 10 M",
                "0 0 m",
                "10 0 l",
                "5 8 l",
                "h",
                "S",
            ],
            Lines(stream));
    }

    [Fact]
    public void A_stroke_sets_the_stroking_colour_and_not_the_filling_one()
    {
        // `rg` and `RG` are two graphics-state parameters. An emitter that wrote the lower-case one
        // on a stroke row sets the fill colour and then strokes in whatever the page last stroked
        // with — a page that is wrong only where something was stroked before.
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        stream.StrokePath(Triangle, 0x336699FFu, 1.0, null, IrLineCap.Butt, IrLineJoin.Miter);

        Assert.Equal("0.2000 0.4000 0.6000 RG", Lines(stream)[1]);
    }

    [Fact]
    public void A_solid_stroke_writes_the_empty_dash_array_rather_than_no_operator()
    {
        // The dash pattern is a graphics-state parameter (ISO 32000-1 §8.4.3.6), so omitting the
        // operator does not reset it — it leaves whatever the last stroke set. `[] 0 d` is that
        // clause's own spelling of an unbroken line, hence the faithful rendering of FS-08 §3.1's
        // absent `dash`; the raster back-end assigns its path effect on every op for the same
        // reason (FS-07 §11).
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        stream.StrokePath(Triangle, 0x000000FFu, 1.0, null, IrLineCap.Butt, IrLineJoin.Miter);

        Assert.Equal(["0.0000 0.0000 0.0000 RG", "1 w", "[] 0 d", "0 J 0 j 10 M"], Lines(stream)[1..5]);
    }

    [Fact]
    public void A_solid_stroke_after_a_dashed_one_is_solid()
    {
        // The measured defect this rule exists for, as a test: two ops on one stream, the second
        // solid. Rendered in Chrome without the `[] 0 d`, the second came out dashed in the first's
        // pattern — one display list, two renderings, which FS-00 §3 R4 forbids. Butt caps here on
        // purpose: a round or square cap projects half the stroke width past each dash end and can
        // close a narrow gap entirely, so a wider stroke would hide the difference.
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        stream.StrokePath(Triangle, 0x000000FFu, 1.0, [3.0, 1.5], IrLineCap.Butt, IrLineJoin.Miter);
        stream.StrokePath(Triangle, 0x000000FFu, 1.0, null, IrLineCap.Butt, IrLineJoin.Miter);

        string[] dashes = [.. Lines(stream).Where(line => line.EndsWith(" 0 d", StringComparison.Ordinal))];

        Assert.Equal(["[3 1.5] 0 d", "[] 0 d"], dashes);
    }

    [Theory]
    [InlineData(IrLineCap.Butt, "0")]
    [InlineData(IrLineCap.Round, "1")]
    [InlineData(IrLineCap.Square, "2")]
    public void The_J_operand_is_FS_07_4s_value_for_the_ops_own_cap(IrLineCap cap, string operand)
    {
        // FS-07 OPEN-5 resolved to drawing the op's own cap — all three, none approximated, and no
        // report entry because nothing is deviated from. The operand order is ISO 32000-1
        // §8.4.3.3's, which is the order IrLineCap declares.
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        stream.StrokePath(Triangle, 0x000000FFu, 1.0, null, cap, IrLineJoin.Miter);

        Assert.Equal(operand + " J 0 j 10 M", Lines(stream)[4]);
    }

    [Theory]
    [InlineData(IrLineJoin.Miter, "0")]
    [InlineData(IrLineJoin.Round, "1")]
    [InlineData(IrLineJoin.Bevel, "2")]
    public void The_j_operand_is_FS_07_4s_value_for_the_ops_own_join(IrLineJoin join, string operand)
    {
        // The join half of the same answer; ISO 32000-1 §8.4.3.4's order, which is IrLineJoin's.
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        stream.StrokePath(Triangle, 0x000000FFu, 1.0, null, IrLineCap.Butt, join);

        Assert.Equal("0 J " + operand + " j 10 M", Lines(stream)[4]);
    }

    [Fact]
    public void Line_writes_the_two_shared_constants_rather_than_a_literal_pair()
    {
        // FS-08 §3.1 puts no cap and no join on `line`, so §4's row draws EmitterStrokeState's
        // values — the same two the raster back-end draws (FS-07 §11). Asserted against the
        // constants rather than against "0 J 0 j": moving either constant should move this row, and
        // a literal here would silently keep the two back-ends apart.
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        stream.Line(1.0, 2.0, 3.0, 4.0, 0x000000FFu, 1.0, null);

        var writer = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);
        writer.StrokePath(
            Triangle,
            0x000000FFu,
            1.0,
            null,
            EmitterStrokeState.LineOpCap,
            EmitterStrokeState.LineOpJoin);

        Assert.Equal(writer.ToStreamText().Split('\n')[4], Lines(stream)[4]);
        Assert.Equal("0 J 0 j 10 M", Lines(stream)[4]);
    }

    [Fact]
    public void Line_is_m_l_S_on_one_line_with_its_four_operands_in_order()
    {
        // §4's Line row spells the construction and the stroke as one group where the StrokePath
        // row separates them, and this is that. Four distinct operands, so a transposed pair shows.
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        stream.Line(1.0, 2.0, 3.0, 4.0, 0x000000FFu, 0.5, [2.0]);

        Assert.Equal(
            ["0.0000 0.0000 0.0000 RG", "0.5 w", "[2] 0 d", "0 J 0 j 10 M", "1 2 m 3 4 l S"],
            Lines(stream)[1..]);
    }

    [Theory]
    [InlineData(0x4472C400u)]
    [InlineData(0x4472C480u)]
    [InlineData(0x4472C4FEu)]
    public void Every_paint_row_prefixes_a_translucent_colour_with_the_gs_for_its_alpha(uint rgba)
    {
        // FS-07 §4 puts the same `[gs]` on FillRect, FillPath and StrokePath, Line draws
        // StrokePath's "same paint state", and TextRun carries it inside `BT … ET`; §5 applies the
        // state "before the paint op". One rule, so it is asserted over all four rows at once and
        // positionally: the `gs` is on the row's own GsLine and the row's colour operator is the
        // line after it, so a `gs` written after the colour — legal PDF, wrong against §4's row —
        // fails here. For the text row that also pins the bracket to the inside of the text object:
        // the `BT` and the `Tf` come first, so a `gs` hoisted above the `BT` fails even though every
        // exact-line assertion in the text suite would still pass (an opaque run writes no `gs` at
        // all, so only a translucent one can see where it sits). Alpha 0 and 254 for the reason
        // FillRect's own theory gives.
        foreach ((string row, PdfContentWriter stream) in PaintRows(Table((byte)(rgba & 0xFFu)), rgba))
        {
            string[] lines = Lines(stream);
            int gsAt = GsLine(row);

            if (row is IrOpNames.Text)
            {
                Assert.Equal("BT", lines[1]);
                Assert.EndsWith(" Tf", lines[2], StringComparison.Ordinal);
            }

            Assert.Equal("/GS1 gs", lines[gsAt]);
            Assert.EndsWith(" " + ColorOperator(row), lines[gsAt + 1], StringComparison.Ordinal);
            Assert.Equal(1, lines.Count(line => line.EndsWith(" gs", StringComparison.Ordinal)));
        }
    }

    [Fact]
    public void No_paint_row_writes_a_gs_for_an_opaque_colour()
    {
        // The other half of §4's bracket, on all four rows, over a table that DOES hold a state —
        // so "no gs" is a decision about the colour rather than an empty table having nothing to
        // name. The colour operator moves up into the slot the `gs` would have taken, which for the
        // text row is the line after the `BT` and the `Tf`.
        foreach ((string row, PdfContentWriter stream) in PaintRows(Table(0x80), OpaqueBlue))
        {
            string[] lines = Lines(stream);

            Assert.DoesNotContain(lines, line => line.EndsWith(" gs", StringComparison.Ordinal));
            Assert.Equal("0.2667 0.4471 0.7686 " + ColorOperator(row), lines[GsLine(row)]);
        }
    }

    [Fact]
    public void Every_paint_row_refuses_an_opaque_colour_under_an_established_translucent_alpha_and_names_itself()
    {
        // FS-07 OPEN-13 on every row that is not the establishing fill: the guard is one guard, so
        // an opaque path, stroke or text run after a translucent fill is refused exactly as an
        // opaque fill is — and the message names the row that arrived, because "fillRect" in a
        // refusal raised by a strokePath would send the reader to the wrong op. The text row is
        // here because OPEN-13's own text makes the question one about all four rows at once, and
        // because `TextRun`'s <exception> doc claims this refusal.
        foreach (string row in (string[])[IrOpNames.FillPath, IrOpNames.StrokePath, IrOpNames.Line, IrOpNames.Text])
        {
            var stream = new PdfContentWriter(10.0, Table(0x80));
            stream.FillRect(Unit, 0x4472C480u);

            NotSupportedException error =
                Assert.Throws<NotSupportedException>(() => Paint(stream, row, OpaqueBlue));

            Assert.Contains("OPEN-13", error.Message, StringComparison.Ordinal);
            Assert.Contains($"'{row}'", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_translucent_path_stroke_or_text_run_establishes_the_alpha_the_guard_reads()
    {
        // The direction the test above cannot see: the alpha a path, stroke or text row writes is
        // recorded in its scope, so an opaque fill AFTER a translucent one of them is refused too.
        // A row that wrote the `gs` and skipped the bookkeeping would pass every positional
        // assertion here and let the fill after it paint half-transparent.
        foreach (string row in (string[])[IrOpNames.FillPath, IrOpNames.StrokePath, IrOpNames.Line, IrOpNames.Text])
        {
            var stream = new PdfContentWriter(10.0, Table(0x80));
            Paint(stream, row, 0x4472C480u);

            NotSupportedException error =
                Assert.Throws<NotSupportedException>(() => stream.FillRect(Unit, OpaqueBlue));

            Assert.Contains("alpha 128", error.Message, StringComparison.Ordinal);
            Assert.Contains("'fillRect'", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Every_paint_row_refuses_an_alpha_the_documents_table_never_collected()
    {
        // The engine-bug arm FillRect already has, on the other three rows: a page played against
        // another document's table. Emitting no `gs` would paint the op opaque, and naming a `/GSn`
        // that was never written would produce a PDF no viewer can render, so neither is a fallback.
        foreach (string row in (string[])[IrOpNames.FillPath, IrOpNames.StrokePath, IrOpNames.Line])
        {
            var stream = new PdfContentWriter(10.0, Table(0x80));

            InvalidOperationException error =
                Assert.Throws<InvalidOperationException>(() => Paint(stream, row, 0x4472C420u));

            Assert.Contains("alpha 32", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_path_command_outside_FS_08s_four_is_refused()
    {
        // `Q` is SVG's quadratic, the most plausible thing a producer would reach for, and there is
        // no PDF operator this type would map it to. Emitting nothing for it would drop a segment
        // and leave a plausible-looking path.
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(
            () => stream.FillPath(
                [new IrPathSeg('M', [0.0, 0.0]), new IrPathSeg('Q', [1.0, 1.0, 2.0, 2.0])],
                0x000000FFu,
                IrFillRule.Nonzero));

        Assert.Contains("InvalidPathCommand", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData('M', 1)]
    [InlineData('L', 3)]
    [InlineData('C', 4)]
    [InlineData('Z', 2)]
    public void A_segment_whose_argument_count_its_command_does_not_admit_is_refused(char cmd, int args)
    {
        // A short `C` would otherwise emit a `c` with four operands, which is a malformed stream a
        // viewer reports against the whole page rather than against this segment.
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(
            () => stream.StrokePath(
                [new IrPathSeg(cmd, new double[args])],
                0x000000FFu,
                1.0,
                null,
                IrLineCap.Butt,
                IrLineJoin.Miter));

        Assert.Contains("InvalidPathArgumentCount", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_present_but_empty_dash_array_is_refused()
    {
        // ISO 32000-1 §8.4.3.6 reads `[] 0 d` as a solid line, so emitting it would turn a document
        // FS-08 §7 rejects into a page that renders — the wrong direction for a validation error to
        // travel.
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(
            () => stream.StrokePath(Triangle, 0x000000FFu, 1.0, [], IrLineCap.Butt, IrLineJoin.Miter));

        Assert.Contains("EmptyDash", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Line_refuses_a_present_but_empty_dash_array_on_the_same_rule()
    {
        // §4's Line row says "same paint state", and the row above asserts the refusal on
        // `strokePath` alone — so `Line`'s own documented `EmptyDash` contract held by reading the
        // shared helper and by nothing that runs. That the two rows agree on the paint they *write*
        // is asserted by `Line_writes_the_two_shared_constants_rather_than_a_literal_pair`; this is
        // the other half, and it is the half a re-implemented `Line` could drop while still passing
        // that one.
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(
            () => stream.Line(1.0, 2.0, 3.0, 4.0, 0x000000FFu, 1.0, []));

        Assert.Contains("EmptyDash", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_outside_one_of_the_three_enums_is_refused_rather_than_cast()
    {
        // The mapping is a switch and not a cast of the underlying value precisely so that this
        // throws instead of emitting `3 J`, `3 j` or nothing — operands no viewer defines, in a
        // stream that would otherwise look well-formed.
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        Assert.Contains(
            "UndefinedEnumValue",
            Assert.Throws<InvalidOperationException>(
                () => stream.StrokePath(Triangle, 0x000000FFu, 1.0, null, (IrLineCap)42, IrLineJoin.Miter)).Message,
            StringComparison.Ordinal);

        Assert.Contains(
            "UndefinedEnumValue",
            Assert.Throws<InvalidOperationException>(
                () => stream.StrokePath(Triangle, 0x000000FFu, 1.0, null, IrLineCap.Butt, (IrLineJoin)42)).Message,
            StringComparison.Ordinal);

        Assert.Contains(
            "UndefinedEnumValue",
            Assert.Throws<InvalidOperationException>(
                () => stream.FillPath(Triangle, 0x000000FFu, (IrFillRule)42)).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_null_path_is_refused_at_the_call_that_passed_it()
    {
        var stream = new PdfContentWriter(10.0, PdfExtGStateTable.Empty);

        Assert.Equal(
            "path",
            Assert.Throws<ArgumentNullException>(
                () => stream.FillPath(null!, 0x000000FFu, IrFillRule.Nonzero)).ParamName);

        Assert.Equal(
            "path",
            Assert.Throws<ArgumentNullException>(
                () => stream.StrokePath(null!, 0x000000FFu, 1.0, null, IrLineCap.Butt, IrLineJoin.Miter)).ParamName);
    }

    /// <summary>
    /// A document's <c>ExtGState</c> table holding exactly one state, for one translucent alpha.
    /// </summary>
    /// <remarks>
    /// The single state is always <c>/GS1</c>, which is what lets the assertions above name the
    /// operand without sorting anything.
    /// </remarks>
    /// <param name="alpha">The alpha to collect, below 255.</param>
    /// <returns>The table.</returns>
    private static PdfExtGStateTable Table(byte alpha) => Table([alpha]);

    /// <summary>
    /// A table holding two states, so a test can tell one name from the other.
    /// </summary>
    /// <remarks>
    /// The names go by FS-07 §5's ascending alpha order and not by the argument order, so a caller
    /// naming an operand has to sort the two itself — which is the rule under test rather than a
    /// convenience worth hiding.
    /// </remarks>
    /// <param name="first">One alpha, below 255.</param>
    /// <param name="second">The other, below 255 and different.</param>
    /// <returns>The table.</returns>
    private static PdfExtGStateTable Table(byte first, byte second) => Table([first, second]);

    /// <summary>A document's <c>ExtGState</c> table, collected over one page of translucent fills.</summary>
    /// <remarks>
    /// Built through <see cref="PdfExtGStateTable.Collect"/> over a synthetic document rather than
    /// handed a list of states: <c>Collect</c> is the only way a table comes into existence, so a
    /// test that bypassed it would be pinning this type against a shape the emitter never sees.
    /// </remarks>
    /// <param name="alphas">The alphas to collect, each below 255.</param>
    /// <returns>The table.</returns>
    private static PdfExtGStateTable Table(IReadOnlyList<byte> alphas) => PdfExtGStateTable.Collect(
        new DocumentIr(
            IrJson.IrVersion,
            new IrMeta("0.0.0", new string('0', 64), Deterministic: true, Title: null),
            [],
            [],
            [new IrPage(10.0, 10.0, [.. alphas.Select(alpha => new IrFillRectOp(Unit, 0xFFFFFF00u | alpha))])]));

    /// <summary>
    /// One fresh stream per paint row of FS-07 §4 the type implements, each carrying that row once
    /// in one colour — the shape that lets §5's bracket be asserted over all four at once.
    /// </summary>
    /// <remarks>
    /// <b>The four are <c>fillRect</c>, <c>fillPath</c>, <c>strokePath</c>/<c>line</c> and
    /// <c>text</c></b> — §4 puts a <c>[gs]</c> on each, and FS-07 OPEN-13 makes the alpha question
    /// "answerable only for all four <c>[gs]</c> rows of §4 at once", so a claim quantified over
    /// three of them would leave the fourth's spelling to a suite that cannot see the rule. The text
    /// row draws through <see cref="SyntheticFont"/>; its bracket sits inside the text object, which
    /// is what <see cref="GsLine"/> carries.
    /// </remarks>
    /// <param name="table">The document's table, handed to every stream.</param>
    /// <param name="rgba">The colour every row paints with.</param>
    /// <returns>The row's FS-08 §3.1 op name, and a stream carrying only that row.</returns>
    private static IEnumerable<(string Row, PdfContentWriter Stream)> PaintRows(PdfExtGStateTable table, uint rgba)
    {
        foreach (string row in (string[])[IrOpNames.FillRect, IrOpNames.FillPath, IrOpNames.StrokePath, IrOpNames.Line, IrOpNames.Text])
        {
            var stream = new PdfContentWriter(10.0, table);
            Paint(stream, row, rgba);
            yield return (row, stream);
        }
    }

    /// <summary>Writes one paint row, chosen by its FS-08 §3.1 op name.</summary>
    /// <param name="stream">The stream to write it to.</param>
    /// <param name="row">The op name: <c>fillRect</c>, <c>fillPath</c>, <c>strokePath</c>, <c>line</c> or <c>text</c>.</param>
    /// <param name="rgba">The colour, 0xRRGGBBAA.</param>
    private static void Paint(PdfContentWriter stream, string row, uint rgba)
    {
        switch (row)
        {
            case IrOpNames.FillRect:
                stream.FillRect(Unit, rgba);
                break;

            case IrOpNames.FillPath:
                stream.FillPath(Triangle, rgba, IrFillRule.Nonzero);
                break;

            case IrOpNames.StrokePath:
                stream.StrokePath(Triangle, rgba, 1.0, null, IrLineCap.Butt, IrLineJoin.Miter);
                break;

            case IrOpNames.Line:
                stream.Line(0.0, 0.0, 1.0, 1.0, rgba, 1.0, null);
                break;

            case IrOpNames.Text:
                stream.TextRun(OneGlyphRun(rgba), SyntheticFont.Embedded, PdfProfile.Pdf17);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(row), row, "not a paint row PdfContentWriter implements");
        }
    }

    /// <summary>
    /// A one-glyph run in <see cref="SyntheticFont"/> at the page origin — the smallest thing §4's
    /// text row draws, and enough to carry the row's <c>[gs]</c>.
    /// </summary>
    /// <param name="rgba">The colour, 0xRRGGBBAA.</param>
    /// <returns>The op.</returns>
    private static IrTextOp OneGlyphRun(uint rgba) =>
        new(0, 10.0, rgba, 0.0, 0.0, IrTextDirection.Ltr, "a", [new IrGlyph(1, 5.0, 0.0, 0.0)]);

    /// <summary>
    /// Which line of a row's stream FS-07 §4 puts its <c>[gs]</c> on, counting the flip prefix as
    /// line 0: the line straight after it for the three rows whose sequence opens with the paint
    /// state, and the line after <c>BT</c> and <c>/F&lt;id&gt; size Tf</c> for the text row, whose
    /// bracket §4 places <em>inside</em> the text object. For an opaque colour no <c>gs</c> is
    /// written and the row's colour operator takes this line instead.
    /// </summary>
    /// <param name="row">The row's FS-08 §3.1 op name.</param>
    /// <returns>The zero-based line index.</returns>
    private static int GsLine(string row) => row is IrOpNames.Text ? 3 : 1;

    /// <summary>The colour operator a row paints with: <c>RG</c> for the two stroking rows, <c>rg</c> for the rest.</summary>
    /// <param name="row">The row's FS-08 §3.1 op name.</param>
    /// <returns><c>rg</c> or <c>RG</c>.</returns>
    private static string ColorOperator(string row) =>
        row is IrOpNames.StrokePath or IrOpNames.Line ? "RG" : "rg";

    /// <summary>The stream's lines, without the trailing empty one the final LF produces.</summary>
    /// <param name="stream">The stream.</param>
    /// <returns>One entry per operator sequence.</returns>
    private static string[] Lines(PdfContentWriter stream) =>
        stream.ToStreamText().Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Every type one member's signature names.</summary>
    /// <param name="member">The member — a method, or a constructor, which has no return type.</param>
    /// <returns>Its parameter types, and its return type when it has one.</returns>
    private static IEnumerable<Type> TypesNamedBy(MethodBase member)
    {
        IEnumerable<Type> parameters = member.GetParameters().Select(parameter => parameter.ParameterType);

        return member is MethodInfo method ? parameters.Append(method.ReturnType) : parameters;
    }

    /// <summary>One section of FS-07, from its heading line to the next second-level heading.</summary>
    /// <param name="document">FS-07's text, LF-normalised.</param>
    /// <param name="heading">The exact heading line.</param>
    /// <returns>The section's text.</returns>
    private static string Section(string document, string heading)
    {
        int start = document.IndexOf(heading, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{Fs07} no longer has the heading '{heading}'");

        int next = document.IndexOf("\n## ", start + heading.Length, StringComparison.Ordinal);
        return next < 0 ? document[start..] : document[start..next];
    }
}
