using System.Text;

namespace Rendlio.Ir.Tests;

/// <summary>
/// The canonical-serialization contract of FS-08 §6. These are the rules that make golden IR a
/// usable oracle, so each one is pinned separately rather than only through the goldens.
/// </summary>
public class IrCanonicalJsonTests
{
    [Fact]
    public void Write_TwoSerializationsOfTheSameDocument_AreByteIdentical()
    {
        DocumentIr document = IrFixtures.ZOrderStandard();

        byte[] first = IrJson.WriteUtf8(document);
        byte[] second = IrJson.WriteUtf8(document);

        Assert.Equal(first, second);
    }

    [Fact]
    public void Write_TwoEquivalentlyBuiltDocuments_AreByteIdentical()
    {
        // Determinism is about the document, not the instance: rebuilding produces the same bytes.
        byte[] first = IrJson.WriteUtf8(IrFixtures.ZOrderStandard());
        byte[] second = IrJson.WriteUtf8(IrFixtures.ZOrderStandard());

        Assert.Equal(first, second);
    }

    [Fact]
    public void WriteUtf8_HasNoByteOrderMark()
    {
        byte[] bytes = IrJson.WriteUtf8(IrFixtures.RoundtripMinimal());

        Assert.True(bytes.Length > 3);
        Assert.False(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        Assert.Equal((byte)'{', bytes[0]);
    }

    [Fact]
    public void Write_UsesLfLineEndingsOnly()
    {
        string json = IrJson.Write(IrFixtures.ZOrderStandard());

        Assert.DoesNotContain("\r", json, StringComparison.Ordinal);
        Assert.Contains("\n", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_EndsWithExactlyOneTrailingNewline()
    {
        string json = IrJson.Write(IrFixtures.RoundtripMinimal());

        Assert.EndsWith("}\n", json, StringComparison.Ordinal);
        Assert.DoesNotContain("}\n\n", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_IndentsWithTwoSpacesPerLevel()
    {
        string json = IrJson.Write(IrFixtures.RoundtripMinimal());
        string[] lines = json.Split('\n');

        Assert.Equal("{", lines[0]);
        Assert.Equal("  \"irVersion\": \"1.0\",", lines[1]);
        Assert.Equal("  \"meta\": {", lines[2]);
        Assert.Equal("    \"engineVersion\": \"0.0.0\",", lines[3]);
        Assert.DoesNotContain("\t", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_EmptyArrayIsInline()
    {
        string json = IrJson.Write(IrFixtures.RoundtripMinimal());

        Assert.Contains("\"images\": []", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.0, "0")]
    [InlineData(-0.00001, "0")]
    [InlineData(0.00001, "0")]
    [InlineData(1.0, "1")]
    [InlineData(200.0, "200")]
    [InlineData(0.1, "0.1")]
    [InlineData(6.41723456, "6.4172")]
    [InlineData(595.2755905511811, "595.2756")]
    [InlineData(-0.09999999999999999, "-0.1")]
    [InlineData(24.499999999999996, "24.5")]
    public void Write_PointValues_AreRoundedToOneTenThousandthAndShortestRoundTrip(double value, string expected)
    {
        string json = WriteSinglePageWidth(value);

        Assert.Contains("\"widthPt\": " + expected + ",", json, StringComparison.Ordinal);
    }

    [Theory]

    // Exact ties after scaling by 1e4 — resolved to even, which is observable in both directions.
    [InlineData(0.00025, "0.0002")]
    [InlineData(0.00035, "0.0004")]
    [InlineData(2.00005, "2")]
    [InlineData(3.00005, "3")]
    [InlineData(12.34575, "12.3458")]
    [InlineData(0.00005, "0")]

    // NOT ties: the operand is the binary64 value, not the decimal literal. 1.00005 scales to
    // 10000.500000000002 (above the tie, rounds up); 0.00015 scales to 1.4999999999999998 (below).
    [InlineData(1.00005, "1.0001")]
    [InlineData(1.00015, "1.0002")]
    [InlineData(0.00015, "0.0001")]
    [InlineData(12.34565, "12.3456")]
    public void Write_Midpoints_RoundHalfToEvenOnTheBinaryValue(double value, string expected)
    {
        // FS-08 §6.1 rule 6. Pinned because a future language port has to reproduce these bytes:
        // Rust's and Go's default round() are half-away-from-zero, which would disagree here.
        string json = WriteSinglePageWidth(value);

        Assert.Contains("\"widthPt\": " + expected + ",", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1e15, "1000000000000000")]
    [InlineData(1e16, "10000000000000000")]
    [InlineData(1e17, "100000000000000000")]
    [InlineData(1.2345e20, "123450000000000000000")]
    [InlineData(-1.5e18, "-1500000000000000000")]
    public void Write_LargeMagnitudes_ArePositionalNeverExponential(double value, string expected)
    {
        // .NET's "R" switches to 1E+17 above 1e16; the canonical form never carries an exponent, so
        // the same digits are re-rendered positionally — the form Rust and Go already print.
        string json = WriteSinglePageWidth(value);

        Assert.Contains("\"widthPt\": " + expected + ",", json, StringComparison.Ordinal);
        Assert.DoesNotContain("E+", json, StringComparison.Ordinal);
        Assert.DoesNotContain("e+", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1e17)]
    [InlineData(1.2345e20)]
    [InlineData(double.MaxValue)]
    public void Write_LargeMagnitudes_StillRoundTripExactly(double value)
    {
        // Positional re-rendering keeps the shortest round-trip digits, so nothing is lost.
        DocumentIr reparsed = IrJson.Read(WriteSinglePageWidth(value));

        Assert.Equal(value, reparsed.Pages[0].WidthPt);
    }

    [Fact]
    public void Write_SmallestNonZeroValue_NeedsNoNegativeExponent()
    {
        // Rounding to 1e-4 makes a negative exponent unreachable: anything smaller becomes 0.
        Assert.Contains("\"widthPt\": 0.0001,", WriteSinglePageWidth(0.0001), StringComparison.Ordinal);
        Assert.Contains("\"widthPt\": 0,", WriteSinglePageWidth(1e-5), StringComparison.Ordinal);
        Assert.Contains("\"widthPt\": 0,", WriteSinglePageWidth(1e-300), StringComparison.Ordinal);
    }

    [Fact]
    public void Write_ExactNegativeZero_IsNormalizedToZero()
    {
        // Built at run time: a -0.0 literal in [InlineData] is indistinguishable from 0.0 there.
        double negativeZero = -1.0 * 0.0;
        Assert.True(double.IsNegative(negativeZero));

        Assert.Contains("\"widthPt\": 0,", WriteSinglePageWidth(negativeZero), StringComparison.Ordinal);
    }

    [Fact]
    public void Write_NegativeZero_IsNormalizedToZero()
    {
        // The -0.00001 dy of the last glyph rounds to -0 and must serialize as "0", never "-0".
        string json = IrJson.Write(IrFixtures.RoundtripMinimal());

        Assert.DoesNotContain("-0,", json, StringComparison.Ordinal);
        Assert.DoesNotContain("-0\n", json, StringComparison.Ordinal);
        Assert.Contains("\"dyPt\": 0", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_Colors_AreLowercaseRgbaHex()
    {
        string json = IrJson.Write(IrFixtures.ZOrderStandard());

        Assert.Contains("\"rgba\": \"#ffffffff\"", json, StringComparison.Ordinal);
        Assert.Contains("\"rgba\": \"#d0d7deff\"", json, StringComparison.Ordinal);
        Assert.Contains("\"rgba\": \"#63be7bff\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_KeysFollowTheOrderDeclaredByTheRecords()
    {
        string json = IrJson.Write(IrFixtures.RoundtripMinimal());

        AssertOrder(json, "\"irVersion\"", "\"meta\"", "\"fonts\"", "\"images\"", "\"pages\"");
        AssertOrder(json, "\"engineVersion\"", "\"sourceSha256\"", "\"deterministic\"", "\"title\"");
        AssertOrder(json, "\"widthPt\"", "\"heightPt\"", "\"ops\"");
        // Scoped to the text op: "rgba" also occurs in the earlier fillRect op.
        string textOp = json[json.IndexOf("\"op\": \"text\"", StringComparison.Ordinal)..];
        AssertOrder(textOp, "\"fontId\"", "\"sizePt\"", "\"rgba\"", "\"xPt\"", "\"yBaselinePt\"", "\"dir\"", "\"unicode\"", "\"glyphs\"");
    }

    [Fact]
    public void Write_OptionalOpFields_AreOmittedAtTheirDocumentedDefault()
    {
        DocumentIr document = SinglePage([
            new IrStrokePathOp([new IrPathSeg('M', [0.0, 0.0]), new IrPathSeg('L', [1.0, 1.0])], 0x000000FFu, 1.0),
            new IrLineOp(0.0, 0.0, 1.0, 1.0, 0x000000FFu, 1.0),
        ]);

        string json = IrJson.Write(document);

        Assert.DoesNotContain("\"dash\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"cap\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"join\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_OptionalOpFields_AreEmittedWhenNotDefault()
    {
        DocumentIr document = SinglePage([
            new IrStrokePathOp(
                [new IrPathSeg('M', [0.0, 0.0]), new IrPathSeg('L', [1.0, 1.0])],
                0x000000FFu,
                1.0,
                [2.0, 1.0],
                IrLineCap.Square,
                IrLineJoin.Round),
        ]);

        string json = IrJson.Write(document);

        Assert.Contains("\"dash\": [", json, StringComparison.Ordinal);
        Assert.Contains("\"cap\": \"square\"", json, StringComparison.Ordinal);
        Assert.Contains("\"join\": \"round\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_NullTitle_IsWrittenExplicitly()
    {
        string json = IrJson.Write(IrFixtures.RoundtripMinimal());

        Assert.Contains("\"title\": null", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_EscapesOnlyWhatJsonRequires()
    {
        const string text = "a\"b\\c\td\u0001é—";
        DocumentIr document = SinglePage([
            new IrTextOp(0, 10.0, 0x000000FFu, 0.0, 10.0, IrTextDirection.Ltr, text, []),
        ]);

        string json = IrJson.Write(document);

        Assert.Contains("\\\"", json, StringComparison.Ordinal);
        Assert.Contains("\\\\", json, StringComparison.Ordinal);
        Assert.Contains("\\t", json, StringComparison.Ordinal);
        Assert.Contains("\\u0001", json, StringComparison.Ordinal);

        // Non-ASCII stays verbatim so text diffs in golden files remain readable.
        Assert.Contains("é—", json, StringComparison.Ordinal);

        DocumentIr reparsed = IrJson.Read(json);
        Assert.Equal(text, Assert.IsType<IrTextOp>(reparsed.Pages[0].Ops[0]).Unicode);
    }

    [Fact]
    public void WriteUtf8_EncodesNonAsciiAsUtf8()
    {
        DocumentIr document = SinglePage([
            new IrTextOp(0, 10.0, 0x000000FFu, 0.0, 10.0, IrTextDirection.Ltr, "é", []),
        ]);

        byte[] bytes = IrJson.WriteUtf8(document);

        Assert.Contains("é", new UTF8Encoding(false).GetString(bytes), StringComparison.Ordinal);
        Assert.Contains<byte>(0xC3, bytes);
        Assert.Contains<byte>(0xA9, bytes);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Write_NonFiniteGeometry_Throws(double value)
    {
        DocumentIr document = SinglePage([new IrFillRectOp(new IrRect(value, 0.0, 1.0, 1.0), 0x000000FFu)]);

        IrFormatException error = Assert.Throws<IrFormatException>(() => IrJson.Write(document));

        Assert.Contains("finite", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_NullDocument_Throws() =>
        Assert.Throws<ArgumentNullException>(() => IrJson.WriteUtf8(null!));

    [Fact]
    public void ToHex_FormatsEveryChannelAsLowercaseHex()
    {
        Assert.Equal("#00000000", IrColor.ToHex(0x00000000u));
        Assert.Equal("#ffffffff", IrColor.ToHex(0xFFFFFFFFu));
        Assert.Equal("#0a141e28", IrColor.ToHex(0x0A141E28u));
        Assert.Equal("#deadbeef", IrColor.ToHex(0xDEADBEEFu));
    }

    [Theory]
    [InlineData("#deadbeef", 0xDEADBEEFu)]
    [InlineData("#DEADBEEF", 0xDEADBEEFu)]
    [InlineData("#00000000", 0x00000000u)]
    public void TryParse_AcceptsEitherHexCase(string text, uint expected)
    {
        Assert.True(IrColor.TryParse(text, out uint actual));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("")]
    [InlineData("#")]
    [InlineData("deadbeef")]
    [InlineData("#deadbee")]
    [InlineData("#deadbeeff")]
    [InlineData("#deadbeeg")]
    public void TryParse_RejectsAnythingElse(string text)
    {
        Assert.False(IrColor.TryParse(text, out uint value));
        Assert.Equal(0u, value);
        Assert.Throws<FormatException>(() => { _ = IrColor.Parse(text); });
    }

    private static string WriteSinglePageWidth(double widthPt)
    {
        DocumentIr document = new(
            IrJson.IrVersion,
            new IrMeta("0.0.0", IrFixtures.EmptyInputSha256, Deterministic: true, Title: null),
            [],
            [],
            [new IrPage(widthPt, 100.0, [])]);

        return IrJson.Write(document);
    }

    private static DocumentIr SinglePage(IReadOnlyList<IrOp> ops) => new(
        IrJson.IrVersion,
        new IrMeta("0.0.0", IrFixtures.EmptyInputSha256, Deterministic: true, Title: null),
        [new IrFont(0, "Carlito", 400, Italic: false, IrFixtures.EmptyInputSha256)],
        [],
        [new IrPage(200.0, 100.0, ops)]);

    private static void AssertOrder(string json, params string[] needles)
    {
        int previous = -1;
        foreach (string needle in needles)
        {
            int index = json.IndexOf(needle, StringComparison.Ordinal);
            Assert.True(index >= 0, needle + " is missing from the canonical output.");
            Assert.True(index > previous, needle + " appears out of declared order.");
            previous = index;
        }
    }
}
