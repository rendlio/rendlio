using System.Globalization;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <see cref="PdfOperands"/> — the two number rules FS-07 states, and the PDF syntax both have to
/// stay inside.
/// </summary>
/// <remarks>
/// The load-bearing tests here are the two culture ones and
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
        // 2.00005 (exactly 20000.5) is a true tie and goes to even. The same four values are pinned
        // in tests/Rendlio.Ir.Tests/IrCanonicalJsonTests.cs, which is the point — the PDF operand and
        // the canonical IR agree digit for digit, so a golden can be read straight off the input.
        Assert.Equal(expected, PdfOperands.Coordinate(value));

    [Fact]
    public void Coordinate_normalises_negative_zero()
    {
        // A literal "-0" is legal PDF and denotes the same point, so nothing renders differently —
        // but it is a second spelling of one value, and FS-07 §8 wants one set of bytes.
        Assert.Equal("0", PdfOperands.Coordinate(-0.0));
        Assert.Equal(PdfOperands.Coordinate(0.0), PdfOperands.Coordinate(-0.0));
    }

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

    /// <summary>
    /// Runs a body under a current culture that formats numbers differently from the invariant one,
    /// with a self-check that keeps it hostile.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A <em>clone</em> of the invariant culture rather than a real one such as <c>de-DE</c>:
    /// <c>InvariantGlobalization</c> is <see langword="true"/> repo-wide (Directory.Build.props), so
    /// every real culture name collapses to the invariant culture and a test written against one
    /// would pass while asserting nothing. A clone needs no ICU data and stays hostile. Same shape,
    /// and same reason, as <c>tests/Rendlio.Harness/HostileNumberCulture.cs</c> — written locally
    /// because nothing project-references the harness.
    /// </para>
    /// <para>
    /// The self-check is the point: without it, "the formatter is culture-independent" and "the
    /// culture was never hostile" produce the same green.
    /// </para>
    /// </remarks>
    private static class HostileCulture
    {
        internal static void Run(Action body)
        {
            CultureInfo original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CommaDecimal();

                Assert.Equal("1,5", 1.5.ToString(CultureInfo.CurrentCulture));
                Assert.Equal("!2,5", (-2.5).ToString(CultureInfo.CurrentCulture));

                body();
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }
        }

        private static CultureInfo CommaDecimal()
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            culture.NumberFormat.NumberGroupSeparator = ".";
            culture.NumberFormat.NegativeSign = "!";
            culture.NumberFormat.PositiveSign = "?";
            return culture;
        }
    }
}
