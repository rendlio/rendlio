namespace Rendlio.Ir.Tests;

/// <summary>
/// Round-trip and strictness behaviour of the reader. Reading is the other half of the golden-file
/// oracle: <c>read(write(d)) == d</c> must hold for every op in the IR 1.0 table, and anything the
/// contract does not define must fail loudly rather than be silently dropped.
/// </summary>
public class IrJsonRoundTripTests
{
    [Fact]
    public void ReadThenWrite_ReproducesTheSameBytes_ForTheZOrderFixture()
    {
        byte[] canonical = IrJson.WriteUtf8(IrFixtures.ZOrderStandard());

        DocumentIr reparsed = IrJson.ReadUtf8(canonical);
        byte[] again = IrJson.WriteUtf8(reparsed);

        Assert.Equal(canonical, again);
    }

    [Fact]
    public void ReadThenWrite_ReproducesTheSameBytes_ForTheMinimalFixture()
    {
        byte[] canonical = IrJson.WriteUtf8(IrFixtures.RoundtripMinimal());

        byte[] again = IrJson.WriteUtf8(IrJson.ReadUtf8(canonical));

        Assert.Equal(canonical, again);
    }

    [Fact]
    public void Read_PreservesEveryFieldOfTheZOrderFixture()
    {
        DocumentIr original = IrFixtures.ZOrderStandard();

        DocumentIr reparsed = IrJson.Read(IrJson.Write(original));

        Assert.Equal(original.IrVersion, reparsed.IrVersion);
        Assert.Equal(original.Meta, reparsed.Meta);
        Assert.Equal(original.Fonts, reparsed.Fonts);
        Assert.Equal(original.Images[0].Bytes, reparsed.Images[0].Bytes);
        Assert.Equal(original.Pages[0].Ops.Count, reparsed.Pages[0].Ops.Count);

        IrStrokePathOp expectedStroke = original.Pages[0].Ops.OfType<IrStrokePathOp>().Single();
        IrStrokePathOp actualStroke = reparsed.Pages[0].Ops.OfType<IrStrokePathOp>().Single();
        Assert.Equal(IrLineCap.Round, actualStroke.Cap);
        Assert.Equal(IrLineJoin.Bevel, actualStroke.Join);
        Assert.Equal(expectedStroke.Dash, actualStroke.Dash);
        Assert.Equal('C', actualStroke.Path[1].Cmd);
        Assert.Equal(6, actualStroke.Path[1].Args.Length);
    }

    [Fact]
    public void Read_AcceptsMembersInAnyOrder()
    {
        const string json = """
        {
          "pages": [ { "ops": [ { "rgba": "#112233ff", "op": "fillRect", "rect": { "h": 4, "w": 3, "y": 2, "x": 1 } } ], "heightPt": 100, "widthPt": 200 } ],
          "images": [],
          "fonts": [],
          "meta": { "title": null, "deterministic": false, "sourceSha256": "abc", "engineVersion": "0.0.0" },
          "irVersion": "1.0"
        }
        """;

        DocumentIr document = IrJson.Read(json);

        IrFillRectOp fill = Assert.IsType<IrFillRectOp>(document.Pages[0].Ops[0]);
        Assert.Equal(new IrRect(1.0, 2.0, 3.0, 4.0), fill.Rect);
        Assert.Equal(0x112233FFu, fill.Rgba);
        Assert.Equal(200.0, document.Pages[0].WidthPt);
    }

    [Fact]
    public void Read_AcceptsUppercaseColorHex()
    {
        DocumentIr document = IrJson.Read(Document("""{ "op": "fillRect", "rect": { "x": 0, "y": 0, "w": 1, "h": 1 }, "rgba": "#AABBCCDD" }"""));

        Assert.Equal(0xAABBCCDDu, Assert.IsType<IrFillRectOp>(document.Pages[0].Ops[0]).Rgba);
    }

    [Fact]
    public void Read_AbsentOptionalStrokeMembers_TakeTheirDocumentedDefaults()
    {
        DocumentIr document = IrJson.Read(Document(
            """{ "op": "strokePath", "path": [ { "cmd": "M", "args": [0, 0] } ], "rgba": "#000000ff", "widthPt": 1 }"""));

        IrStrokePathOp stroke = Assert.IsType<IrStrokePathOp>(document.Pages[0].Ops[0]);
        Assert.Null(stroke.Dash);
        Assert.Equal(IrLineCap.Butt, stroke.Cap);
        Assert.Equal(IrLineJoin.Miter, stroke.Join);
    }

    [Fact]
    public void Read_ExplicitNullDash_MeansSolid()
    {
        DocumentIr document = IrJson.Read(Document(
            """{ "op": "line", "x1": 0, "y1": 0, "x2": 1, "y2": 1, "rgba": "#000000ff", "widthPt": 1, "dash": null }"""));

        Assert.Null(Assert.IsType<IrLineOp>(document.Pages[0].Ops[0]).Dash);
    }

    [Fact]
    public void Read_AbsentTitle_MeansNull()
    {
        const string json = """
        {
          "irVersion": "1.0",
          "meta": { "engineVersion": "0.0.0", "sourceSha256": "abc", "deterministic": true },
          "fonts": [],
          "images": [],
          "pages": []
        }
        """;

        Assert.Null(IrJson.Read(json).Meta.Title);
    }

    [Fact]
    public void ReadUtf8_ToleratesAByteOrderMark()
    {
        byte[] canonical = IrJson.WriteUtf8(IrFixtures.RoundtripMinimal());
        byte[] withBom = [0xEF, 0xBB, 0xBF, .. canonical];

        Assert.Equal(canonical, IrJson.WriteUtf8(IrJson.ReadUtf8(withBom)));
    }

    [Fact]
    public void Read_UnknownOp_Throws()
    {
        IrFormatException error = Assert.Throws<IrFormatException>(
            () => IrJson.Read(Document("""{ "op": "gradientRect", "rect": { "x": 0, "y": 0, "w": 1, "h": 1 } }""")));

        Assert.Contains("gradientRect", error.Message, StringComparison.Ordinal);
        Assert.Contains("pages[0].ops[0]", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_MissingOpDiscriminator_Throws()
    {
        IrFormatException error = Assert.Throws<IrFormatException>(
            () => IrJson.Read(Document("""{ "rect": { "x": 0, "y": 0, "w": 1, "h": 1 }, "rgba": "#000000ff" }""")));

        Assert.Contains("'op'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_UnknownMember_Throws()
    {
        IrFormatException error = Assert.Throws<IrFormatException>(
            () => IrJson.Read(Document("""{ "op": "fillRect", "rect": { "x": 0, "y": 0, "w": 1, "h": 1 }, "rgba": "#000000ff", "blendMode": "multiply" }""")));

        Assert.Contains("blendMode", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_DuplicateMember_Throws()
    {
        IrFormatException error = Assert.Throws<IrFormatException>(
            () => IrJson.Read(Document("""{ "op": "fillRect", "rect": { "x": 0, "y": 0, "w": 1, "h": 1 }, "rgba": "#000000ff", "rgba": "#ffffffff" }""")));

        Assert.Contains("more than once", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_MissingRequiredMember_Throws()
    {
        IrFormatException error = Assert.Throws<IrFormatException>(
            () => IrJson.Read(Document("""{ "op": "fillRect", "rect": { "x": 0, "y": 0, "w": 1, "h": 1 } }""")));

        Assert.Contains("rgba", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_UnknownEnumToken_Throws()
    {
        IrFormatException error = Assert.Throws<IrFormatException>(
            () => IrJson.Read(Document(
                """{ "op": "fillPath", "path": [ { "cmd": "M", "args": [0, 0] } ], "rgba": "#000000ff", "fillRule": "winding" }""")));

        Assert.Contains("winding", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_MalformedColor_Throws()
    {
        IrFormatException error = Assert.Throws<IrFormatException>(
            () => IrJson.Read(Document("""{ "op": "fillRect", "rect": { "x": 0, "y": 0, "w": 1, "h": 1 }, "rgba": "red" }""")));

        Assert.Contains("#rrggbbaa", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_MultiCharacterPathCommand_Throws()
    {
        IrFormatException error = Assert.Throws<IrFormatException>(
            () => IrJson.Read(Document(
                """{ "op": "fillPath", "path": [ { "cmd": "MM", "args": [0, 0] } ], "rgba": "#000000ff", "fillRule": "nonzero" }""")));

        Assert.Contains("path command", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_WrongValueKind_Throws()
    {
        IrFormatException error = Assert.Throws<IrFormatException>(
            () => IrJson.Read(Document("""{ "op": "fillRect", "rect": { "x": "0", "y": 0, "w": 1, "h": 1 }, "rgba": "#000000ff" }""")));

        Assert.Contains("pages[0].ops[0].rect.x", error.Message, StringComparison.Ordinal);
        Assert.Contains("number", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_Comments_Throw() =>
        Assert.Throws<IrFormatException>(() => IrJson.Read(Document(
            """{ "op": "fillRect", "rect": { "x": 0, "y": 0, "w": 1, "h": 1 }, "rgba": "#000000ff" } // trailing""")));

    [Fact]
    public void Read_TrailingComma_Throws() =>
        Assert.Throws<IrFormatException>(() => IrJson.Read(Document(
            """{ "op": "fillRect", "rect": { "x": 0, "y": 0, "w": 1, "h": 1 }, "rgba": "#000000ff" },""")));

    [Fact]
    public void Read_NotJson_Throws() => Assert.Throws<IrFormatException>(() => IrJson.Read("not json"));

    [Fact]
    public void Read_ExternalImageReference_WithoutResolver_Throws()
    {
        IrFormatException error = Assert.Throws<IrFormatException>(() => IrJson.Read(ImageDocument("$file:images/0.png")));

        Assert.Contains("ExternalImageResolver", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_ExternalImageReference_UsesTheResolver()
    {
        byte[] expected = Convert.FromBase64String(IrFixtures.OnePixelPngBase64);
        string? requested = null;
        IrJsonReadOptions options = new()
        {
            ExternalImageResolver = reference =>
            {
                requested = reference;
                return expected;
            },
        };

        DocumentIr document = IrJson.Read(ImageDocument("$file:images/0.png"), options);

        Assert.Equal("images/0.png", requested);
        Assert.Equal(expected, document.Images[0].Bytes);
    }

    [Fact]
    public void Read_ImageBytesThatAreNeitherBase64NorReference_Throws()
    {
        IrFormatException error = Assert.Throws<IrFormatException>(() => IrJson.Read(ImageDocument("not base64 !!")));

        Assert.Contains("base64", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => IrJson.Read(null!));
        Assert.Throws<ArgumentNullException>(() => IrJson.Read("{}", null!));
    }

    [Fact]
    public void NonCanonicalFixtureInput_CanonicalizesToTheGolden()
    {
        byte[] messy = Goldens.ReadAllBytes("IR/roundtrip-minimal/input.noncanonical.ir.json");
        byte[] golden = Goldens.ReadAllBytes("IR/roundtrip-minimal/expected.ir.json");

        byte[] canonical = IrJson.WriteUtf8(IrJson.ReadUtf8(messy));

        Goldens.AssertBytesEqual(golden, canonical, "the canonicalized non-canonical input");
    }

    [Fact]
    public void WriteReadWrite_IsIdempotentAcrossTheNumberSweep()
    {
        // The property the golden-file oracle actually rests on: canonicalizing an already
        // canonical document must be a no-op, including where the 1e-4 rule was deliberately lossy
        // and where "R" would have emitted an exponent. Swept over binary scalings so the mantissa
        // is exercised at every magnitude the writer treats differently (FS-08 §6.1 rule 6).
        double[] seeds =
        [
            0.0, 1.0, 0.1, 6.41723456, 595.2755905511811, 24.499999999999996,
            2.00005, 0.00025, 1.00005, 123456789.12345678, 1e16 + 2, 1.2345678901234567e16,
            double.MaxValue,
        ];
        double[] scalings = [1.0, -1.0, 4096.0, -4096.0, 1.0 / 4096.0, -1.0 / 4096.0];

        int swept = 0;
        foreach (double seed in seeds)
        {
            foreach (double scaling in scalings)
            {
                double value = seed * scaling;
                if (!double.IsFinite(value))
                {
                    continue;
                }

                string once = IrJson.Write(SinglePageWidth(value));
                string twice = IrJson.Write(IrJson.Read(once));

                Assert.Equal(once, twice);
                swept++;
            }
        }

        // Only double.MaxValue overflows, and only at the two ±4096 scalings — so this count is
        // exact, and a silently empty sweep cannot pass.
        Assert.Equal((seeds.Length * scalings.Length) - 2, swept);
    }

    [Fact]
    public void ReadThenWrite_OfTheNonCanonicalInput_IsAlsoIdempotent()
    {
        byte[] messy = Goldens.ReadAllBytes("IR/roundtrip-minimal/input.noncanonical.ir.json");

        byte[] once = IrJson.WriteUtf8(IrJson.ReadUtf8(messy));
        byte[] twice = IrJson.WriteUtf8(IrJson.ReadUtf8(once));

        Assert.Equal(once, twice);
    }

    private static DocumentIr SinglePageWidth(double widthPt) => new(
        IrJson.IrVersion,
        new IrMeta("0.0.0", IrFixtures.EmptyInputSha256, Deterministic: true, Title: null),
        [],
        [],
        [new IrPage(widthPt, 100.0, [])]);

    private static string Document(string opJson) =>
        """
        {
          "irVersion": "1.0",
          "meta": { "engineVersion": "0.0.0", "sourceSha256": "abc", "deterministic": true, "title": null },
          "fonts": [ { "id": 0, "family": "Carlito", "weight": 400, "italic": false, "sourceSha256": "abc" } ],
          "images": [],
          "pages": [ { "widthPt": 200, "heightPt": 100, "ops": [
        """
        + opJson
        + """
          ] } ]
        }
        """;

    private static string ImageDocument(string bytesValue) =>
        """
        {
          "irVersion": "1.0",
          "meta": { "engineVersion": "0.0.0", "sourceSha256": "abc", "deterministic": true, "title": null },
          "fonts": [],
          "images": [ { "id": 0, "codec": "png", "sha256": "abc", "bytes": "
        """
        + bytesValue
        + """
        " } ],
          "pages": []
        }
        """;
}
