using System.Globalization;

namespace Rendlio.Ir.Tests;

/// <summary>
/// The canonical form is a byte contract, so it must not move with the host machine's culture
/// (FS-00 §3 R4; Directory.Build.props "Globalization"). The repo builds with
/// <c>InvariantGlobalization=true</c>, so the test host cannot construct <c>de-DE</c> — but a
/// clone of the invariant culture carrying a comma decimal separator and a foreign negative sign
/// is hostile in exactly the way that matters and needs no ICU data. A consumer application
/// without invariant globalization gets such a culture for real, and <c>Rendlio.Ir</c> is a
/// library: it never gets to choose the ambient culture it runs under.
/// </summary>
/// <remarks>
/// <para>
/// <b>The raster decoders are here for the same reason and are covered at one point only.</b>
/// <see cref="BmpDecoder"/>, <see cref="GifDecoder"/>, <see cref="TiffDecoder"/> and
/// <see cref="PngEncoder"/> render every number in their refusals through a private
/// <c>Count</c> helper that names <see cref="CultureInfo.InvariantCulture"/>, and CA1305 is an
/// error in this repository — but CA1305 does not see an interpolated string, so
/// <c>$"{width}"</c> in place of <c>Count(width)</c> compiles clean and is culture-sensitive.
/// Only a <em>negative</em> number distinguishes the two: the hostile culture below moves the
/// negative sign, and a plain non-negative integer renders identically under any culture because
/// <c>ToString()</c> applies no group separator. The one negative number any of the four can
/// reach is <c>BmpDecoder</c>'s <c>biWidth</c> — GIF's extents are <c>ushort</c>, TIFF's tag
/// values are unsigned, and the encoder counts plane lengths — so a second row would assert
/// nothing the first does not, and would pass whether or not <c>Count</c> were used.
/// </para>
/// </remarks>
public class IrCultureInvarianceTests
{
    /// <summary>A cap far above the two-pixel bitmap below; the cap's own behaviour is asserted elsewhere.</summary>
    private const long SixtyFourMegapixels = 64L * 1024 * 1024;

    [Fact]
    public void Write_UnderACommaDecimalCulture_ProducesTheSameGoldenBytes()
    {
        byte[] golden = Goldens.ReadAllBytes("IR/zorder-standard/expected.ir.json");

        byte[] actual = InCommaDecimalCulture(() => IrJson.WriteUtf8(IrFixtures.ZOrderStandard()));

        Goldens.AssertBytesEqual(golden, actual, "IR/zorder-standard written under a comma-decimal culture");
    }

    [Fact]
    public void Write_UnderACommaDecimalCulture_StillSeparatesFractionsWithADot()
    {
        string json = InCommaDecimalCulture(() => IrJson.Write(SinglePageWidth(595.2755905511811)));

        Assert.Contains("\"widthPt\": 595.2756,", json, StringComparison.Ordinal);
        Assert.DoesNotContain("595,2756", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_UnderACommaDecimalCulture_StillWritesTheInvariantNegativeSign()
    {
        // The hostile culture's negative sign is '!'; a culture-sensitive format would leak it.
        string json = InCommaDecimalCulture(() => IrJson.Write(SinglePageOps(
            [new IrLineOp(-12.5, 0.0, 1.0, 1.0, 0x000000FFu, 1.0)])));

        Assert.Contains("\"x1\": -12.5,", json, StringComparison.Ordinal);
        Assert.DoesNotContain('!', json);
    }

    [Fact]
    public void Write_UnderACommaDecimalCulture_KeepsLargeMagnitudesPositional()
    {
        // ToPositional re-parses "R"'s exponent, so it too must ignore the ambient culture.
        string json = InCommaDecimalCulture(() => IrJson.Write(SinglePageWidth(1e17)));

        Assert.Contains("\"widthPt\": 100000000000000000,", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_UnderACommaDecimalCulture_ParsesTheSameValues()
    {
        byte[] golden = Goldens.ReadAllBytes("IR/zorder-standard/expected.ir.json");

        DocumentIr document = InCommaDecimalCulture(() => IrJson.ReadUtf8(golden));

        Assert.Equal(595.2756, document.Pages[0].WidthPt);
        Assert.Equal(841.8898, document.Pages[0].HeightPt);
    }

    [Fact]
    public void RoundTrip_UnderACommaDecimalCulture_IsByteIdentical()
    {
        byte[] canonical = IrJson.WriteUtf8(IrFixtures.RoundtripMinimal());

        byte[] again = InCommaDecimalCulture(() => IrJson.WriteUtf8(IrJson.ReadUtf8(canonical)));

        Assert.Equal(canonical, again);
    }

    [Fact]
    public void Validate_UnderACommaDecimalCulture_FormatsFindingNumbersInvariantly()
    {
        DocumentIr document = SinglePageOps([new IrFillRectOp(new IrRect(0.0, 0.0, -1.5, 1.0), 0x000000FFu)]);

        IrValidationResult result = InCommaDecimalCulture(() => IrValidator.Validate(document));

        IrValidationError error = Assert.Single(result.Errors);
        Assert.Equal(IrValidationErrorCode.NegativeLength, error.Code);
        Assert.Contains("-1.5", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("-1,5", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Color_UnderACommaDecimalCulture_IsUnchanged()
    {
        (string hex, uint parsed) = InCommaDecimalCulture(() =>
            (IrColor.ToHex(0x0A141E28u), IrColor.Parse("#DEADBEEF")));

        Assert.Equal("#0a141e28", hex);
        Assert.Equal(0xDEADBEEFu, parsed);
    }

    [Fact]
    public void Decode_UnderACommaDecimalCulture_RefusesWithTheInvariantNegativeSign()
    {
        // biWidth is signed and is reported unmodified — biHeight cannot reach the message, since
        // the top-down flag is taken off it and Math.Abs runs before the range check. So this is
        // the raster arm's one negative number, and the hostile culture's '!' is what a
        // culture-sensitive format would put where the '-' belongs. A refusal is a string a caller
        // logs, matches on and shows a user; it is a byte contract in the same sense the canonical
        // form above is (FS-00 §3 R4).
        byte[] bmp = BmpWriter.Write(new BmpImage(2, 2, 24, BmpWriter.Rows(2, 2, 24, [0, 0, 0, 0])));
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18, 4), -5);

        InvalidDataException refusal = InCommaDecimalCulture(
            () => Assert.Throws<InvalidDataException>(() => BmpDecoder.Decode(bmp, SixtyFourMegapixels)));

        Assert.Contains("-5", refusal.Message, StringComparison.Ordinal);
        Assert.DoesNotContain('!', refusal.Message);
    }

    private static DocumentIr SinglePageWidth(double widthPt) => new(
        IrJson.IrVersion,
        new IrMeta("0.0.0", IrFixtures.EmptyInputSha256, Deterministic: true, Title: null),
        [],
        [],
        [new IrPage(widthPt, 100.0, [])]);

    private static DocumentIr SinglePageOps(IReadOnlyList<IrOp> ops) => new(
        IrJson.IrVersion,
        new IrMeta("0.0.0", IrFixtures.EmptyInputSha256, Deterministic: true, Title: null),
        [],
        [],
        [new IrPage(200.0, 100.0, ops)]);

    /// <summary>
    /// Runs <paramref name="body"/> with a comma-decimal current culture, then restores it.
    /// <see cref="CultureInfo.CurrentCulture"/> is ambient to this execution context only, so a
    /// concurrently running test collection is unaffected.
    /// </summary>
    private static T InCommaDecimalCulture<T>(Func<T> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CommaDecimalCulture();

            // Self-check: if the culture ever stops being hostile these tests become no-ops.
            Assert.Equal("1,5", 1.5.ToString(CultureInfo.CurrentCulture));
            Assert.Equal("!2,5", (-2.5).ToString(CultureInfo.CurrentCulture));

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    private static CultureInfo CommaDecimalCulture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        culture.NumberFormat.NegativeSign = "!";
        culture.NumberFormat.PositiveSign = "?";
        return culture;
    }
}
