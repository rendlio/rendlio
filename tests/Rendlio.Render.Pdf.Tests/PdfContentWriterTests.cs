using System.Reflection;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <see cref="PdfContentWriter"/> — FS-07 §3's flip prefix and the four rows of §4's operator table
/// this change implements, each held to the operator sequence the table spells for it.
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
        var stream = new PdfContentWriter(144.0);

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
            new PdfContentWriter(heightPt).ToStreamText(),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Save_and_Restore_are_q_and_Q()
    {
        var stream = new PdfContentWriter(10.0);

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
        var stream = new PdfContentWriter(10.0);

        stream.Save();
        stream.ClipRect(new IrRect(36.0, 24.0, 144.0, 96.0));
        stream.Restore();

        Assert.Equal("36 24 144 96 re W n", Lines(stream)[2]);
    }

    [Fact]
    public void FillRect_is_rg_then_re_f()
    {
        var stream = new PdfContentWriter(10.0);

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
        var stream = new PdfContentWriter(10.0);

        stream.FillRect(Unit, 0x336699FFu);

        Assert.Equal("0.2000 0.4000 0.6000 rg", Lines(stream)[1]);
    }

    [Fact]
    public void FillRect_takes_the_rect_operands_in_x_y_w_h_order()
    {
        // Four distinct values, so a transposed pair shows. `re`'s operands are a corner and a size,
        // not two corners — a reader who assumed x1 y1 x2 y2 would produce this same line for a
        // different rectangle.
        var stream = new PdfContentWriter(10.0);

        stream.FillRect(Unit, 0x000000FFu);

        Assert.Equal("1 2 3 4 re f", Lines(stream)[2]);
    }

    [Theory]
    [InlineData(0x4472C400u)]
    [InlineData(0x4472C401u)]
    [InlineData(0x4472C4FEu)]
    public void FillRect_refuses_a_translucent_colour(uint rgba)
    {
        // FS-07 §4 prefixes the fill with a `gs` when alpha < 255 and §5 defines the shared
        // ExtGStates; both are F-PDF-alpha's. Painting the colour opaque instead is the silent
        // approximation FS-00 §10 forbids — and it would put a wrong-looking page behind a green
        // fixture, which is worse than a throw.
        var stream = new PdfContentWriter(10.0);

        NotSupportedException error =
            Assert.Throws<NotSupportedException>(() => stream.FillRect(Unit, rgba));

        Assert.Contains("F-PDF-alpha", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FillRect_accepts_a_fully_opaque_colour()
    {
        // The complement of the theory above: alpha 255 is the only value that is not refused, so
        // this is what keeps the guard from being a blanket refusal that would also pass it.
        var stream = new PdfContentWriter(10.0);

        stream.FillRect(Unit, 0x4472C4FFu);

        Assert.Equal(3, Lines(stream).Length);
    }

    [Fact]
    public void Restore_without_a_Save_is_refused()
    {
        // A `Q` with nothing pushed underflows the viewer's graphics-state stack: the stream is
        // malformed, which is this type's defect rather than the document's.
        var stream = new PdfContentWriter(10.0);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(stream.Restore);

        Assert.Contains("save depth 0", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_stream_that_ends_with_an_unmatched_Save_is_refused()
    {
        var stream = new PdfContentWriter(10.0);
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
        var stream = new PdfContentWriter(10.0);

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
        var stream = new PdfContentWriter(144.0);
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
}
