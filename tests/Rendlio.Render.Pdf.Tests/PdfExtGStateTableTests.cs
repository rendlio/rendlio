using System.Reflection;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <see cref="PdfExtGStateTable"/> — FS-07 §5's document-wide collection, over synthetic display
/// lists that reach the cases <c>spec/fixtures/PDF/alpha-extgstate</c> cannot.
/// </summary>
/// <remarks>
/// The fixture is one page whose translucent <c>fillPath</c>, <c>strokePath</c> and <c>line</c>
/// reuse the three alphas its <c>fillRect</c>s paint, so its table cannot tell a collector that
/// reads those rows from one that ignores them; and <c>TextRun</c>, the fifth colour-bearing op, is
/// not emitted yet. §5's collection is not per-op-type — "each distinct alpha value &lt; 255 used
/// in the document" — so the claim that it reads every colour-bearing op, and reads them across
/// pages, has to be made here, over documents whose ops nothing has to be able to draw.
/// </remarks>
public sealed class PdfExtGStateTableTests
{
    /// <summary>The property name FS-08 §3.1 gives an op's colour, and §4's colour operand reads.</summary>
    private const string ColourProperty = "Rgba";

    private static readonly IrRect Unit = new(1.0, 2.0, 3.0, 4.0);

    private static readonly IReadOnlyList<IrPathSeg> Path =
        [new IrPathSeg('M', [0.0, 0.0]), new IrPathSeg('L', [1.0, 1.0]), new IrPathSeg('Z', [])];

    [Fact]
    public void An_opaque_document_collects_nothing()
    {
        // §5 collects alphas below 255, so a page of opaque fills needs no ExtGState at all — and
        // the table it gets is the same value Empty is, which is what lets a page writer for such a
        // document be constructed with either.
        PdfExtGStateTable table = Collect(new IrFillRectOp(Unit, 0xFFFFFFFFu));

        Assert.Empty(table.States);
        Assert.Empty(PdfExtGStateTable.Empty.States);
    }

    [Fact]
    public void One_state_is_shared_by_every_op_of_that_alpha()
    {
        // "one shared ExtGState" — three fills of one alpha in three different colours produce one
        // object, because the object carries the alpha and nothing else. A table keyed on the whole
        // colour would produce three.
        PdfExtGStateTable table = Collect(
            new IrFillRectOp(Unit, 0x4472C480u),
            new IrFillRectOp(Unit, 0xC0000080u),
            new IrFillRectOp(Unit, 0x00000080u));

        PdfExtGState state = Assert.Single(table.States);
        Assert.Equal(0x80, state.Alpha);
        Assert.Equal("/GS1", state.Name);
    }

    [Fact]
    public void Names_are_assigned_in_ascending_alpha_order_not_first_use_order()
    {
        // FS-07 §5's ordering, in the smallest form that separates the two rules. §8.3 turns a name
        // into an object number, so first-use order would make the object numbers — and therefore
        // the bytes — a function of paint sequence, which FS-00 §3 R4 forbids.
        PdfExtGStateTable table = Collect(
            new IrFillRectOp(Unit, 0x000000C0u),
            new IrFillRectOp(Unit, 0x00000020u),
            new IrFillRectOp(Unit, 0x00000080u));

        Assert.Equal(["/GS1", "/GS2", "/GS3"], [.. table.States.Select(state => state.Name)]);
        Assert.Equal<byte>([0x20, 0x80, 0xC0], [.. table.States.Select(state => state.Alpha)]);
    }

    [Fact]
    public void The_same_alphas_in_any_paint_order_produce_the_same_table()
    {
        // The determinism claim §5 makes by calling its order deterministic, stated as the property
        // rather than as an ordering: two documents that paint one set of alphas in different
        // sequences must agree on every name. This is what a HashSet whose sort was dropped fails,
        // and it fails it without either run being internally inconsistent.
        PdfExtGState[] ascending =
        [
            .. Collect(
                new IrFillRectOp(Unit, 0x00000020u),
                new IrFillRectOp(Unit, 0x00000080u),
                new IrFillRectOp(Unit, 0x000000C0u)).States,
        ];

        PdfExtGState[] descending =
        [
            .. Collect(
                new IrFillRectOp(Unit, 0x000000C0u),
                new IrFillRectOp(Unit, 0x00000080u),
                new IrFillRectOp(Unit, 0x00000020u)).States,
        ];

        Assert.Equal(ascending, descending);
    }

    [Fact]
    public void Alpha_zero_gets_a_state_and_alpha_254_is_not_swept_into_the_opaque_arm()
    {
        // §5's rule is "< 255", with no floor and no near-opaque tolerance. Both ends are where a
        // comparison slip hides: 0 is falsy-looking and 254 is one off the boundary.
        PdfExtGStateTable table = Collect(
            new IrFillRectOp(Unit, 0x000000FFu),
            new IrFillRectOp(Unit, 0x00000000u),
            new IrFillRectOp(Unit, 0x000000FEu));

        Assert.Equal<byte>([0x00, 0xFE], [.. table.States.Select(state => state.Alpha)]);
        Assert.Equal("0.0000", table.States[0].AlphaConstant);
        Assert.Equal("0.9961", table.States[1].AlphaConstant);
    }

    [Fact]
    public void Collection_spans_every_page_because_section_5s_order_is_document_wide()
    {
        // The reason the pass cannot be a page's. Page 2 carries the lowest alpha, so it takes
        // /GS1 — a collector that ran per page would give page 1's 0x80 that name, and page 1's
        // content stream is written before page 2 is ever seen.
        var table = PdfExtGStateTable.Collect(Document(
            Page(new IrFillRectOp(Unit, 0x00000080u)),
            Page(new IrFillRectOp(Unit, 0x00000020u))));

        Assert.Equal<byte>([0x20, 0x80], [.. table.States.Select(state => state.Alpha)]);
        Assert.Equal("/GS1", table.States[0].Name);
    }

    [Fact]
    public void The_names_pass_GS9_without_the_order_becoming_the_names_own()
    {
        // FS-07 §5 spells the names "/GS1…/GSn" and stops there, so a document with ten distinct
        // alphas is inside the clause and outside every other test here — all of which hold three
        // states or fewer, where the alpha order and the ordinal order of the names agree. They
        // stop agreeing at ten: "/GS10" sorts between "/GS1" and "/GS2". So a later reader who
        // "tidied" the collection by sorting the states on their own Name — which reads as the
        // same thing and is available on the record — would produce a table whose second entry is
        // /GS10, and no assertion in this assembly would notice. Eleven alphas, so the two-digit
        // names outnumber the boundary rather than just reach it.
        byte[] alphas = [0x0A, 0x14, 0x1E, 0x28, 0x32, 0x3C, 0x46, 0x50, 0x5A, 0x64, 0x6E];

        // Shuffled deterministically by painting them from both ends inwards, so neither the paint
        // order nor its reverse is the answer.
        PdfExtGStateTable table = Collect(
            [.. Interleave(alphas).Select(alpha => new IrFillRectOp(Unit, 0xFFFFFF00u | alpha))]);

        Assert.Equal<byte>([.. alphas], [.. table.States.Select(state => state.Alpha)]);
        Assert.Equal(
            ["/GS1", "/GS2", "/GS3", "/GS4", "/GS5", "/GS6", "/GS7", "/GS8", "/GS9", "/GS10", "/GS11"],
            [.. table.States.Select(state => state.Name)]);

        // The firing control: the order above is NOT the ordinal order of the names, so a sort on
        // Name reddens the assertion rather than reproducing it.
        Assert.NotEqual<string>(
            [.. table.States.Select(state => state.Name).Order(StringComparer.Ordinal)],
            [.. table.States.Select(state => state.Name)]);
    }

    [Fact]
    public void Collect_reads_the_alpha_of_every_colour_bearing_op_of_the_closed_hierarchy()
    {
        // The guard against FS-08 §3.1 growing a tenth op that paints. The colour-bearing types are
        // counted by reflection — the property FS-08 §4 names is what makes an op one — and the
        // document below carries exactly one of each with its own alpha, so a type the switch
        // forgot leaves a state missing and a type the IR adds leaves the census short.
        Type[] colourBearing =
        [
            .. typeof(IrOp).Assembly
                .GetTypes()
                .Where(static type => !type.IsAbstract && typeof(IrOp).IsAssignableFrom(type))
                .Where(static type => type.GetProperty(ColourProperty, BindingFlags.Public | BindingFlags.Instance) is not null)
                .OrderBy(static type => type.Name, StringComparer.Ordinal),
        ];

        Assert.Equal(5, colourBearing.Length);

        IrOp[] painting = [.. Painting()];
        Assert.Equal<Type>(
            colourBearing,
            [.. painting.Select(static op => op.GetType()).OrderBy(static type => type.Name, StringComparer.Ordinal)]);

        PdfExtGStateTable table = Collect(painting);

        Assert.Equal(painting.Length, table.States.Count);
        Assert.Equal<byte>([0x10, 0x20, 0x30, 0x40, 0x50], [.. table.States.Select(state => state.Alpha)]);
    }

    [Fact]
    public void The_four_ops_that_paint_no_colour_contribute_no_state()
    {
        // The complement of the census above, and the reason `image` is on this side: an image's
        // transparency is an SMask (FS-07 §6 row 4), not a constant alpha. A collector that
        // reached for a colour on these would need one to invent.
        PdfExtGStateTable table = Collect(
            new IrSaveOp(),
            new IrClipRectOp(Unit),
            new IrImageOp(0, Unit),
            new IrRestoreOp());

        Assert.Empty(table.States);
    }

    [Fact]
    public void Full_opacity_has_a_state_only_where_an_opaque_op_follows_a_translucent_one_in_its_scope()
    {
        // §5: 255 is where a content stream starts, so a document needs a state for it only to come
        // back from a lower one. Every other document keeps the objects it had.
        var clear = new IrFillRectOp(Unit, 0x00000080u);
        var solid = new IrFillRectOp(Unit, 0x000000FFu);
        var image = new IrImageOp(0, Unit);

        Assert.Equal([0x80, 0xFF], Alphas(clear, solid));
        Assert.Equal([0x80, 0xFF], Alphas(clear, image));
        Assert.Equal([0x80, 0xFF], Alphas(clear, new IrSaveOp(), solid, new IrRestoreOp()));
        Assert.Equal([0x80, 0xFF], Alphas(clear, new IrSaveOp(), new IrRestoreOp(), solid));

        Assert.Equal([0x80], Alphas(solid, clear));
        Assert.Equal([0x80], Alphas(new IrSaveOp(), clear, new IrRestoreOp(), solid));
        Assert.Equal([0x80], Alphas(clear, new IrSaveOp(), new IrClipRectOp(Unit), new IrRestoreOp()));

        static int[] Alphas(params IrOp[] ops) => [.. Collect(ops).States.Select(static state => (int)state.Alpha)];
    }

    [Fact]
    public void NameFor_refuses_full_opacity_where_the_document_never_came_back_to_it() =>
        Assert.Contains(
            "alpha 255",
            Assert.Throws<InvalidOperationException>(
                () => Collect(new IrFillRectOp(Unit, 0x00000080u)).NameFor(PdfExtGStateTable.Opaque)).Message,
            StringComparison.Ordinal);

    [Fact]
    public void NameFor_refuses_an_alpha_the_document_never_painted()
    {
        // The engine-bug arm: a page emitted against a table collected from another document.
        // Returning null would paint the op opaque — the silent approximation FS-00 §10 forbids —
        // and inventing a name would reference an object that was never written.
        PdfExtGStateTable table = Collect(new IrFillRectOp(Unit, 0x00000080u));

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => table.NameFor(0x20));

        Assert.Contains("alpha 32", error.Message, StringComparison.Ordinal);
        Assert.Contains("1 state(s)", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Collect_refuses_a_null_document() =>
        Assert.Throws<ArgumentNullException>(() => PdfExtGStateTable.Collect(null!));

    [Fact]
    public void The_table_is_internal_machinery_behind_the_seam()
    {
        // FS-07 §1 publishes IPdfEmitter and the types it names; a resource table is behind it, and
        // the PdfSharp adapter that will consume this lands inside the same assembly. Stated here
        // as well as in Fs07EmitterContractTests' census so a reader of this type sees the rule.
        Assert.False(typeof(PdfExtGStateTable).IsVisible);
        Assert.False(typeof(PdfExtGState).IsVisible);
    }

    /// <summary>One op of each colour-bearing type, each carrying its own alpha.</summary>
    /// <remarks>
    /// The alphas ascend with nothing else, so the collected order cannot accidentally agree with
    /// the order these are written in — 0x10 belongs to the last op below, not the first.
    /// </remarks>
    /// <returns>The five ops.</returns>
    private static IEnumerable<IrOp> Painting()
    {
        yield return new IrFillRectOp(Unit, 0x11223350u);
        yield return new IrLineOp(0.0, 0.0, 1.0, 1.0, 0x11223340u, 1.0);
        yield return new IrFillPathOp(Path, 0x11223330u, IrFillRule.Nonzero);
        yield return new IrStrokePathOp(Path, 0x11223320u, 1.0);
        yield return new IrTextOp(0, 10.0, 0x11223310u, 0.0, 0.0, IrTextDirection.Ltr, "a", [new IrGlyph(1, 5.0, 0.0, 0.0)]);
    }

    /// <summary>
    /// The given values read from both ends inwards — first, last, second, second-last, … — so a
    /// paint order can be neither ascending nor descending without a shuffle a test cannot predict.
    /// </summary>
    /// <param name="values">The values, in ascending order.</param>
    /// <returns>Them, reordered.</returns>
    private static IEnumerable<byte> Interleave(byte[] values)
    {
        for (int offset = 0; offset < values.Length - offset; offset++)
        {
            yield return values[offset];

            if (offset < values.Length - offset - 1)
            {
                yield return values[values.Length - offset - 1];
            }
        }
    }

    /// <summary>Collects the table of a one-page document carrying the given ops.</summary>
    /// <param name="ops">The page's display list.</param>
    /// <returns>The table.</returns>
    private static PdfExtGStateTable Collect(params IrOp[] ops) =>
        PdfExtGStateTable.Collect(Document(Page(ops)));

    /// <summary>One 10 × 10 pt page carrying the given ops.</summary>
    /// <param name="ops">The display list.</param>
    /// <returns>The page.</returns>
    private static IrPage Page(params IrOp[] ops) => new(10.0, 10.0, ops);

    /// <summary>A synthetic document of the given pages, with no fonts and no images.</summary>
    /// <remarks>
    /// Not validated on purpose: <c>Collect</c> reads colours and does not care whether the display
    /// list is well formed, and several of the cases above — a bare <c>save</c>, a text op naming a
    /// font the document does not declare — are deliberately ill-formed so that the collector can
    /// be exercised over ops no fixture may carry. <c>IrValidator</c>'s subject is the fixture
    /// input, and <c>AlphaExtGStateFixtureTests</c> is where it runs.
    /// </remarks>
    /// <param name="pages">The pages.</param>
    /// <returns>The document.</returns>
    private static DocumentIr Document(params IrPage[] pages) => new(
        IrJson.IrVersion,
        new IrMeta("0.0.0", new string('0', 64), Deterministic: true, Title: null),
        [],
        [],
        pages);
}
