using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <see cref="PdfOperands"/> — the two number rules FS-07 states, and the PDF syntax both have to
/// stay inside.
/// </summary>
/// <remarks>
/// The load-bearing tests here are the culture ones — one per formatter — and
/// <see cref="Coordinate_never_writes_an_exponent"/>. A wrong decimal separator and an exponential
/// operand are the two ways a content stream stops being parseable PDF while every value in it is
/// arithmetically right, and neither is visible in a golden taken on an English host.
/// </remarks>
public sealed class PdfOperandsTests
{
    [Theory]
    [InlineData(0.0, "0")]
    [InlineData(1.0, "1")]
    [InlineData(12.0, "12")]
    [InlineData(144.0, "144")]
    [InlineData(216.0, "216")]
    [InlineData(-36.0, "-36")]
    public void Coordinate_writes_an_integer_without_a_decimal_point(double value, string expected) =>
        Assert.Equal(expected, PdfOperands.Coordinate(value));

    [Theory]
    [InlineData(12.25, "12.25")]
    [InlineData(96.0625, "96.0625")]
    [InlineData(0.0001, "0.0001")]
    [InlineData(-0.5, "-0.5")]
    public void Coordinate_writes_the_fraction_verbatim(double value, string expected) =>
        // FS-07 §3: IR coordinates are written verbatim after the flip prefix. 96.0625 is exactly
        // four decimal places — the quantum FS-08 §6.1 rule 6 holds a point value to — so it is the
        // finest value an IR document can carry and it must survive intact.
        Assert.Equal(expected, PdfOperands.Coordinate(value));

    [Theory]
    [InlineData(2.00005, "2")]
    [InlineData(3.00005, "3")]
    [InlineData(0.00005, "0")]
    [InlineData(1.00005, "1.0001")]
    public void Coordinate_rounds_half_to_even_on_the_binary_value(double value, string expected) =>
        // FS-08 §6.1 rule 6's contract, and its subtlety: the operand is the binary64 value, not the
        // decimal a producer typed, so 1.00005 (which scales to 10000.500000000002) rounds up while
        // 2.00005 (exactly 20000.5) is a true tie and goes to even. These rows say what the digits
        // are; that they are also the canonical IR's digits is
        // Coordinate_agrees_with_the_canonical_IR_writer_digit_for_digit's claim, and it is made
        // against that writer rather than against a second copy of these literals.
        Assert.Equal(expected, PdfOperands.Coordinate(value));

    [Theory]

    // The four ties above, now as a comparison rather than a transcription.
    [InlineData(2.00005)]
    [InlineData(3.00005)]
    [InlineData(0.00005)]
    [InlineData(1.00005)]

    // And the edges of the form: negative zero, the finest value the 1e-4 quantum admits, and the
    // two magnitudes at which .NET's shortest-round-trip formatting reaches for an exponent.
    [InlineData(-0.0)]
    [InlineData(96.0625)]
    [InlineData(1e-7)]
    [InlineData(1e17)]
    public void Coordinate_agrees_with_the_canonical_IR_writer_digit_for_digit(double valuePt) =>
        // FS-07 OPEN-8's entire justification for the operand's provisional form is that it is the
        // form the value already carries in a canonical IR document (FS-08 §6.1 rule 6), which is
        // what lets the fixture README tell a reader the golden's numbers can be read straight off
        // input.ir.json. Two implementations of one rule agreeing is a claim, so it is asserted
        // against the canonical writer itself — pinning the same literals twice would let both
        // copies drift together without a red.
        Assert.Equal(CanonicalCoordinate(valuePt), PdfOperands.Coordinate(valuePt));

    [Fact]
    public void Coordinate_normalises_negative_zero()
    {
        // A literal "-0" is legal PDF and denotes the same point, so nothing renders differently —
        // but it is a second spelling of one value, and FS-07 §8 wants one set of bytes.
        Assert.Equal("0", PdfOperands.Coordinate(-0.0));
        Assert.Equal(PdfOperands.Coordinate(0.0), PdfOperands.Coordinate(-0.0));
    }

    [Theory]
    [InlineData(1e39)]
    [InlineData(-1e300)]
    [InlineData(double.NaN)]
    [InlineData(double.NegativeInfinity)]
    public void Coordinate_refuses_what_no_reader_can_hold(double value) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfOperands.Coordinate(value));

    [Fact]
    public void Coordinate_writes_the_farthest_one_with_39_digits() =>
        Assert.Equal(39, PdfOperands.Coordinate(Rendlio.Ir.IrValidator.MaxMagnitudePt).Length);

    [Theory]
    [InlineData(1e17, "100000000000000000")]
    [InlineData(-1e17, "-100000000000000000")]
    [InlineData(1e-7, "0")]
    [InlineData(1.2345678901234567e16, "12345678901234568")]
    public void Coordinate_never_writes_an_exponent(double value, string expected)
    {
        // ISO 32000-1 §7.3.3 does not admit the exponential form, so "1E+17" is not a large
        // coordinate — it is a stream a viewer may reject outright. .NET's shortest-round-trip
        // formatting produces it above 1e16 and below 1e-5, which is exactly the range these rows
        // straddle: the small one rounds away to 0 at the quantum, the large ones are re-rendered
        // positionally with the identical digits.
        string operand = PdfOperands.Coordinate(value);

        Assert.Equal(expected, operand);
        Assert.DoesNotContain("E", operand, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Coordinate_refuses_a_non_finite_value(double value)
    {
        // FS-08 §7 makes IR geometry finite and IrValidator rejects anything else, so this is an
        // engine bug — and the alternative is writing "NaN" into a content stream, which no viewer
        // can diagnose back to the op that produced it.
        ArgumentOutOfRangeException error =
            Assert.Throws<ArgumentOutOfRangeException>(() => PdfOperands.Coordinate(value));

        Assert.Equal("valuePt", error.ParamName);
    }

    [Theory]
    [InlineData(0, "0.0000")]
    [InlineData(255, "1.0000")]
    [InlineData(68, "0.2667")]
    [InlineData(114, "0.4471")]
    [InlineData(196, "0.7686")]
    [InlineData(192, "0.7529")]
    [InlineData(176, "0.6902")]
    [InlineData(80, "0.3137")]
    [InlineData(128, "0.5020")]
    public void ColorComponent_writes_four_decimal_places(byte component, string expected) =>
        // FS-07 §5: component = value/255, 4 decimal places, invariant culture. Fixed four places,
        // so the exact ends write as 0.0000 and 1.0000 rather than 0 and 1 — a trimmed spelling
        // would be a second form of the same operand. The middle rows cover rounding both ways:
        // 68/255 = 0.26666… up, 196/255 = 0.76862… down.
        Assert.Equal(expected, PdfOperands.ColorComponent(component));

    [Fact]
    public void ColorComponent_covers_every_byte_without_an_exponent_or_a_stray_separator()
    {
        // The theory above samples nine values; this sweeps all 256, because "4 decimal places" is a
        // claim about every component a page can carry and F4 formatting is where a surprise would
        // hide.
        for (int component = 0; component <= 255; component++)
        {
            string operand = PdfOperands.ColorComponent((byte)component);

            Assert.Matches(@"^[01]\.[0-9]{4}$", operand);
        }
    }

    [Fact]
    public void Coordinate_is_unchanged_by_a_hostile_number_culture() =>
        // The failure this catches is not a rounding error: on a comma-decimal host the platform's
        // default formatting writes "96,0625", which a viewer parses as the two numbers 96 and 625
        // and then reads the rest of the operand list one position out. A wrong page, not a parse
        // error.
        HostileCulture.Run(() =>
        {
            Assert.Equal("96.0625", PdfOperands.Coordinate(96.0625));
            Assert.Equal("-0.5", PdfOperands.Coordinate(-0.5));
            Assert.Equal("144", PdfOperands.Coordinate(144.0));
        });

    [Fact]
    public void ColorComponent_is_unchanged_by_a_hostile_number_culture() =>
        HostileCulture.Run(() =>
        {
            Assert.Equal("0.2667", PdfOperands.ColorComponent(68));
            Assert.Equal("1.0000", PdfOperands.ColorComponent(255));
        });

    [Theory]
    [InlineData(0, "0.0000")]
    [InlineData(32, "0.1255")]
    [InlineData(128, "0.5020")]
    [InlineData(192, "0.7529")]
    [InlineData(254, "0.9961")]
    [InlineData(255, "1.0000")]
    public void AlphaConstant_writes_four_decimal_places(byte alpha, string expected) =>
        // FS-07 §5's `{ca: a/255, CA: a/255}`. The rows are the three the fixture paints plus the
        // three boundaries: 0 is a fully transparent fill, which §5's "< 255" admits with no floor;
        // 254 is one below opaque; 255 is the value that gets no ExtGState at all — the formatter
        // still has to answer for it, because it is a byte like any other and a caller that reached
        // for it must not get "1" or a throw.
        Assert.Equal(expected, PdfOperands.AlphaConstant(alpha));

    [Fact]
    public void AlphaConstant_agrees_with_the_colour_rule_over_every_byte_at_its_declared_digit_count()
    {
        // Sweeping all 256 for the reason ColorComponent's own sweep gives: "4 decimal places" is a
        // claim about every alpha a page can carry, and the theory above samples six. What the
        // agreement CANNOT see is whether AlphaConstant delegates — a hand-written
        // `(alpha / 255.0).ToString("F4", InvariantCulture)` is extensionally identical, so no
        // assertion over its output can tell the two apart, and the source-level property its
        // remarks claim is the reviewer's to keep. What IS assertable is the consequence that
        // property exists for: the digit count is FS-07 §5's ONE number. Read off ColorDecimals
        // rather than written as 4, so an edit to §5's count that moved only the colour operand
        // reddens here instead of shipping a dictionary and a content stream at two precisions.
        for (int alpha = 0; alpha <= 255; alpha++)
        {
            string operand = PdfOperands.AlphaConstant((byte)alpha);

            Assert.Equal(PdfOperands.ColorComponent((byte)alpha), operand);
            Assert.Matches(@"^[01]\.[0-9]+$", operand);
            Assert.Equal(PdfOperands.ColorDecimals, operand.Split('.')[1].Length);
        }
    }

    [Fact]
    public void AlphaConstant_is_unchanged_by_a_hostile_number_culture() =>
        // `ca` and `CA` are the two operands FS-07 §5 adds to a page, and they land in a dictionary
        // rather than an operator list: on a comma-decimal host `<< /ca 0,5020 /CA 0,5020 >>` is not
        // a parse error but a dictionary whose values are the two numbers 0 and 5020, so the entry
        // count itself changes. Stated on the leaf as well as on the composed emission, because a
        // formatter is the one place a later edit can reintroduce it in one line.
        HostileCulture.Run(() =>
        {
            Assert.Equal("0.5020", PdfOperands.AlphaConstant(128));
            Assert.Equal("0.0000", PdfOperands.AlphaConstant(0));
            Assert.Equal("1.0000", PdfOperands.AlphaConstant(255));
        });

    /// <summary>
    /// One value as the canonical IR serializer writes it: a one-op document through
    /// <see cref="IrJson.Write(DocumentIr)"/>, with the coordinate read back out of the JSON text.
    /// </summary>
    /// <remarks>
    /// Read out of the bytes rather than off a formatter, because there is no formatter to call:
    /// <c>CanonicalJsonBuilder.FormatPt</c> is internal to <c>Rendlio.Ir</c> and stays that way (see
    /// <see cref="PdfOperands.Coordinate"/>'s remarks on why it is not reached across the seam). The
    /// bytes are also the better oracle — they are what a reader comparing a golden against
    /// <c>input.ir.json</c> actually sees. Same shape as <see cref="SpecFixtures.GoldenOpTokens"/>:
    /// scan the canonical lines, which the form fixes one key to a line, for the key.
    /// </remarks>
    /// <param name="valuePt">The value in points.</param>
    /// <returns>The rectangle's <c>x</c>, as the canonical IR spells it.</returns>
    private static string CanonicalCoordinate(double valuePt)
    {
        const string Key = "\"x\": ";

        // A clipRect's rect, so the number under test is a coordinate in the FS-08 §3.1 sense rather
        // than a page side; "x" is then the one occurrence of the key in the document.
        var document = new DocumentIr(
            IrJson.IrVersion,
            new IrMeta("0.0.0", new string('0', 64), Deterministic: true, Title: null),
            [],
            [],
            [new IrPage(216.0, 144.0, [new IrClipRectOp(new IrRect(valuePt, 0.0, 0.0, 0.0))])]);

        foreach (string line in IrJson.Write(document).Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith(Key, StringComparison.Ordinal))
            {
                return trimmed[Key.Length..].TrimEnd(',');
            }
        }

        throw new InvalidOperationException(
            "The canonical IR of a one-clipRect document carried no \"x\" key, so this comparison is "
            + "reading the wrong token: FS-08 §3.1's rect shape changed, or the canonical form no "
            + "longer writes one key per line.");
    }
}
