using System.Text;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <c>spec/fixtures/PDF/clip-nesting</c> — the golden content stream for FS-07 §3's page prefix and
/// the first four rows of §4's operator table.
/// </summary>
/// <remarks>
/// <para>
/// The fixture's README states its provenance plainly and so does this file: the golden was produced
/// by this emitter and read by eye against §4's table. What it pins is that the emitter keeps
/// producing what a human once checked against the spec; what it cannot pin is whether that reading
/// was right. The two rows that would catch a misreading — <c>PDF/a2b-verapdf</c> and
/// <c>PNG/pdf-raster-agreement</c> — are named siblings.
/// </para>
/// <para>
/// Everything below the byte comparison exists because a golden alone is a weak test: it fails
/// loudly when the emitter changes and says nothing about <em>which</em> property broke, and it stays
/// green if someone edits both the emitter and the golden into agreeing on something wrong. The
/// structural assertions are the properties §4 actually states, checked against the input rather
/// than against the golden, so the two sides have to agree with the FS and not merely with each
/// other.
/// </para>
/// </remarks>
public sealed class ClipNestingFixtureTests
{
    [Fact]
    public void Playing_the_input_reproduces_the_golden_content_stream()
    {
        // The load-bearing assertion. Played through IrPlayback rather than op by op, so what is
        // pinned is the sequence FS-07 §1's playback order produces — the one the engine will use.
        string produced = Play();

        string golden = Encoding.UTF8.GetString(SpecFixtures.ReadAllBytes(SpecFixtures.ClipNestingGolden));

        Assert.Equal(golden, produced);
    }

    [Fact]
    public void The_bytes_the_seam_returns_are_the_goldens_bytes()
    {
        // The assertion above compares decoded text, which is the readable half of the claim and not
        // the whole of it: what a PDF stream object carries is bytes, and the step from one to the
        // other — Encoding.UTF8 on the way out — is where a BOM or a non-ASCII byte would enter
        // without changing a single character. Taken from IrPlayback.Play's return value, so the
        // path under test is the one FS-07 §1 ends on rather than a page read off the harness.
        byte[] golden = SpecFixtures.ReadAllBytes(SpecFixtures.ClipNestingGolden);

        Assert.Equal(golden, PlayBytes());
    }

    [Fact]
    public void Playing_the_input_twice_produces_byte_identical_streams()
    {
        // FS-07 §8's own acceptance clause: "every fixture is emitted twice and byte-compared". The
        // golden comparison cannot make this statement — it re-reads one committed file — so a
        // second play is the only thing that separates "the emitter is deterministic" from "the
        // emitter happened to agree with a file once". Nothing in PdfContentWriter holds state
        // across instances today, which is exactly why the guard belongs here now: a memoised
        // format string, a shared StringBuilder or a static operand cache is a plausible later
        // optimisation and this is what would red on it.
        byte[] first = PlayBytes();
        byte[] second = PlayBytes();

        Assert.Equal(first, second);

        // And the comparison has to have compared something — two empty arrays are equal.
        Assert.NotEmpty(first);
    }

    [Fact]
    public void Playing_the_input_under_a_hostile_number_culture_reproduces_the_golden()
    {
        // PdfOperandsTests holds the two leaf formatters to the invariant culture. This holds the
        // whole stream to it, which is a different claim: the formatters can each be invariant while
        // a composition step — an interpolated operand, a string.Join over a formatted number, a
        // number written by a type that does not go through PdfOperands at all — reintroduces the
        // current culture between them. FS-07 §8 wants identical bytes across platforms, and a
        // comma-decimal host is where that stops being true silently: "96,0625" is not a parse
        // error, it is two operands where the stream declares one, and every operand after it in
        // the list is then read one position out.
        byte[] golden = SpecFixtures.ReadAllBytes(SpecFixtures.ClipNestingGolden);

        HostileCulture.Run(() => Assert.Equal(golden, PlayBytes()));
    }

    [Fact]
    public void The_golden_is_committed_with_LF_endings_and_no_BOM()
    {
        // A CRLF golden passes the comparison above on a Windows checkout with autocrlf and fails on
        // Linux — the class of defect the repo-wide format gate exists for, arriving in a file the
        // gate does not read because no project contains it.
        byte[] bytes = SpecFixtures.ReadAllBytes(SpecFixtures.ClipNestingGolden);

        Assert.False(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        Assert.DoesNotContain((byte)'\r', bytes);
        Assert.Equal((byte)'\n', bytes[^1]);
    }

    [Fact]
    public void The_golden_opens_with_the_FS_07_flip_prefix_for_the_inputs_own_page_height()
    {
        // Read out of the input rather than restated, so a fixture edited to a different page size
        // cannot leave a stale prefix in the golden.
        IrPage page = Page();

        Assert.Equal(PdfContentWriter.FlipPrefix(page.HeightPt), Lines()[0]);
        Assert.Equal("1 0 0 -1 0 144 cm", Lines()[0]);
    }

    [Fact]
    public void The_golden_carries_the_clip_sequence_FS_07_4_states()
    {
        // One `x y w h re W n` per clipRect in the input, and no more: a clip the emitter invented,
        // or one it dropped, changes this count.
        string[] clips = [.. Lines().Where(line => line.EndsWith(" re W n", StringComparison.Ordinal))];

        int clipOps = Page().Ops.OfType<IrClipRectOp>().Count();

        Assert.Equal(clipOps, clips.Length);
        Assert.Equal(["36 24 144 96 re W n", "72 48 72 48 re W n"], clips);
    }

    [Fact]
    public void The_golden_balances_q_and_Q_and_never_goes_negative()
    {
        // The stream-level statement of FS-08 §7's balance rule: a `Q` at depth 0 underflows the
        // viewer's stack, and an unclosed `q` leaves the state pushed at end of page.
        int depth = 0;
        foreach (string line in Lines())
        {
            depth += line switch { "q" => 1, "Q" => -1, _ => 0 };
            Assert.True(depth >= 0, "the golden restores below save depth 0");
        }

        Assert.Equal(0, depth);
    }

    [Fact]
    public void The_golden_nests_two_clip_levels()
    {
        // What keeps the fixture's name honest. Flattened to one level it would still be a valid
        // save/clip/restore fixture, and would no longer separate an emitter that popped both levels
        // at once from one that popped the right number.
        string[] lines = Lines();

        int deepest = 0;
        int depth = 0;
        foreach (string line in lines)
        {
            depth += line switch { "q" => 1, "Q" => -1, _ => 0 };
            deepest = Math.Max(deepest, depth);
        }

        Assert.Equal(2, deepest);
        Assert.Equal(2, lines.Count(line => line == "q"));
        Assert.Equal(2, lines.Count(line => line == "Q"));
    }

    [Fact]
    public void The_input_still_places_a_fill_at_each_clip_depth()
    {
        // The README's ops 9 and 11 are the pair that makes the nesting checkable: #9 is inside the
        // outer clip and below the inner one, #11 is outside the outer clip entirely. Pinned against
        // the input's own geometry, because an edit that moved either of them would leave the golden
        // self-consistent and the fixture pointless.
        IrRect outer = Page().Ops.OfType<IrClipRectOp>().First().Rect;
        IrRect inner = Page().Ops.OfType<IrClipRectOp>().Last().Rect;
        List<IrFillRectOp> fills = [.. Page().Ops.OfType<IrFillRectOp>()];

        Assert.Equal(5, fills.Count);

        IrRect afterInnerRestore = fills[3].Rect;
        Assert.True(Contains(outer, afterInnerRestore), "op 9 must be inside the outer clip");
        Assert.True(Disjoint(inner, afterInnerRestore), "op 9 must be outside the inner clip");

        IrRect afterOuterRestore = fills[4].Rect;
        Assert.True(Disjoint(outer, afterOuterRestore), "op 11 must be outside the outer clip");
    }

    [Fact]
    public void The_input_paints_only_opaque_fills()
    {
        // The golden above carries no `gs` line, which is only right while every fill is opaque:
        // FS-07 §4 prefixes a paint row with one when alpha < 255, so a translucent fill added here
        // would change the golden and quietly move this fixture onto F-PDF-alpha's subject.
        // `PDF/alpha-extgstate` is where that subject is pinned, and this is what keeps the two
        // fixtures separate. It also keeps the page inside FS-07 OPEN-13, whose case — an opaque
        // fill under an established translucent alpha — this page's five bare fills would reach.
        Assert.All(
            Page().Ops.OfType<IrFillRectOp>(),
            fill => Assert.Equal(0xFFu, fill.Rgba & 0xFFu));
    }

    [Fact]
    public void The_input_is_the_geometry_its_readme_describes()
    {
        // The eleven-row table in the README, in its order. The rasteriser's assertions and the
        // veraPDF row will be written against these coordinates, so they are pinned before those
        // exist rather than after.
        Assert.Equal(216.0, Page().WidthPt);
        Assert.Equal(144.0, Page().HeightPt);

        Assert.Equal(
            [
                "fillRect", "save", "clipRect", "fillRect", "save", "clipRect",
                "fillRect", "restore", "fillRect", "restore", "fillRect",
            ],
            Page().Ops.Select(op => op.Op));

        List<IrFillRectOp> fills = [.. Page().Ops.OfType<IrFillRectOp>()];
        Assert.Equal(new IrRect(0.0, 0.0, 216.0, 144.0), fills[0].Rect);
        Assert.Equal(0xFFFFFFFFu, fills[0].Rgba);
        Assert.Equal(0x4472C4FFu, fills[1].Rgba);
        Assert.Equal(0xC00000FFu, fills[2].Rgba);
        Assert.Equal(new IrRect(36.0, 96.0625, 144.0, 12.25), fills[3].Rect);
        Assert.Equal(0x00B050FFu, fills[3].Rgba);
        Assert.Equal(new IrRect(0.0, 132.0, 216.0, 12.0), fills[4].Rect);
        Assert.Equal(0x000000FFu, fills[4].Rgba);
    }

    [Fact]
    public void The_input_is_a_valid_IR_document()
    {
        // EmitterFixtureInputTests already runs this over every discovered input.ir.json, including
        // this one. Repeated here because that suite is in another assembly: a reader debugging this
        // fixture should not have to know where else it is checked, and this assembly's floor should
        // not depend on that one's discovery still finding the file.
        IrValidationResult result = IrValidator.Validate(Document());

        Assert.True(result.IsValid, string.Join('\n', result.Errors));
    }

    /// <summary>Plays the fixture's input into a content stream and returns the one page's text.</summary>
    /// <returns>The produced content stream.</returns>
    private static string Play()
    {
        DocumentIr document = Document();
        using var emitter = new ContentStreamEmitter(PdfExtGStateTable.Collect(document));

        IrPlayback.Play(document, emitter, Meta(), PdfProfile.Pdf17, new Dictionary<int, PdfFontPayload>());

        return emitter.SinglePage();
    }

    /// <summary>
    /// Plays the fixture's input and returns the bytes the seam handed back.
    /// </summary>
    /// <remarks>
    /// <see cref="IrPlayback.Play"/>'s return value rather than <see cref="ContentStreamEmitter.Pages"/>:
    /// FS-07 §1 ends playback on <c>EndDoc</c>, and for this one-page fixture the document the
    /// harness returns is the page's stream, so this is the golden's own bytes reached the long way
    /// round.
    /// </remarks>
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
        Encoding.UTF8.GetString(SpecFixtures.ReadAllBytes(SpecFixtures.ClipNestingGolden))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private static DocumentIr Document() =>
        IrJson.ReadUtf8(SpecFixtures.ReadAllBytes(SpecFixtures.ClipNestingInput));

    private static IrPage Page() => Assert.Single(Document().Pages);

    /// <summary>
    /// Metadata for the play. Every field is a constant: this fixture asserts nothing about §8 or
    /// §9, and a value derived from a clock or a digest here would make the test non-deterministic
    /// for no gain.
    /// </summary>
    /// <returns>The metadata.</returns>
    private static PdfDocMeta Meta() => new(
        Title: null,
        Producer: "Rendlio Sheets 0.0.0",
        Creator: "Rendlio Sheets",
        CreationDate: DateTimeOffset.UnixEpoch,
        ModDate: DateTimeOffset.UnixEpoch,
        DocumentId: new byte[PdfDocMeta.DocumentIdLength]);

    /// <summary>Whether <paramref name="inner"/> lies entirely within <paramref name="outer"/>.</summary>
    /// <param name="outer">The containing rectangle.</param>
    /// <param name="inner">The contained rectangle.</param>
    /// <returns>Whether it is contained.</returns>
    private static bool Contains(IrRect outer, IrRect inner) =>
        inner.X >= outer.X
        && inner.Y >= outer.Y
        && inner.X + inner.W <= outer.X + outer.W
        && inner.Y + inner.H <= outer.Y + outer.H;

    /// <summary>Whether two rectangles share no area.</summary>
    /// <param name="a">One rectangle.</param>
    /// <param name="b">The other.</param>
    /// <returns>Whether they are disjoint.</returns>
    private static bool Disjoint(IrRect a, IrRect b) =>
        a.X + a.W <= b.X || b.X + b.W <= a.X || a.Y + a.H <= b.Y || b.Y + b.H <= a.Y;
}
