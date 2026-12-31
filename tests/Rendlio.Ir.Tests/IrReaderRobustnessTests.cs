using System.Text;

namespace Rendlio.Ir.Tests;

/// <summary>
/// What the reader and writer do with input the FS-08 §6 contract does not describe: numbers
/// outside binary64, an empty file, malformed UTF-16, a nesting bomb, and the
/// <c>$file:</c> externalization on the way back out. FS-08 has no warning codes, so every one of
/// these must either fail loudly or land somewhere <see cref="IrValidator"/> can see it — never be
/// silently absorbed into a golden.
/// </summary>
public class IrReaderRobustnessTests
{
    [Fact]
    public void Read_NumberBeyondBinary64_BecomesNonFiniteAndIsCaughtDownstream()
    {
        // The reader does not range-check values — FS-08 §6.1 rule 5 gives that job to §7 — so the
        // layering is what protects the oracle: read is lenient, the validator reports, the writer
        // refuses. If any of the three moved, a golden could carry an unrepresentable coordinate.
        DocumentIr document = IrJson.Read(SinglePageWidthJson("1e400"));

        Assert.Equal(double.PositiveInfinity, document.Pages[0].WidthPt);

        IrValidationResult result = IrValidator.Validate(document);
        Assert.Contains(result.Errors, e => e.Code == IrValidationErrorCode.NonFiniteValue && e.Path == "pages[0].widthPt");

        IrFormatException error = Assert.Throws<IrFormatException>(() => IrJson.Write(document));
        Assert.Contains("finite", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_NumberBelowTheCanonicalPrecision_BecomesZero()
    {
        // 1e-400 underflows binary64 to 0; the 1e-4 rule would have collapsed it anyway, so this
        // is the documented lossy path (FS-08 §6.1 rule 6), not a read failure.
        DocumentIr document = IrJson.Read(SinglePageWidthJson("1e-400"));

        Assert.Equal(0.0, document.Pages[0].WidthPt);
        Assert.Contains("\"widthPt\": 0,", IrJson.Write(document), StringComparison.Ordinal);
    }

    [Fact]
    public void ReadUtf8_EmptyInput_Throws()
    {
        IrFormatException error = Assert.Throws<IrFormatException>(() => IrJson.ReadUtf8(Array.Empty<byte>()));

        Assert.Contains("not well-formed JSON", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadUtf8_ByteOrderMarkAndNothingElse_Throws()
    {
        // The BOM is stripped before parsing, so what is left is an empty document, not a token.
        IrFormatException error = Assert.Throws<IrFormatException>(
            () => IrJson.ReadUtf8(new byte[] { 0xEF, 0xBB, 0xBF }));

        Assert.Contains("not well-formed JSON", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WriteUtf8_HalfASurrogatePair_IsWrittenAsItsEscapeAndReadBack()
    {
        // FS-08 §6.1 rule 3. UTF-8 has no bytes for such a half, and U+FFFD in its place would change
        // the text without a word. Rows in here and not in a theory: xUnit writes a theory's arguments
        // into the test's name, and a name goes through UTF-8 as well.
        (string Text, string Written)[] rows =
        [
            ("A\uD800B", "A\\ud800B"),
            ("\uDFFF", "\\udfff"),
            ("A\uDBFF", "A\\udbff"),
            ("\uDE00\uD83D", "\\ude00\\ud83d"),
            ("\uD83D\U0001F600\uDE00", "\\ud83d\U0001F600\\ude00"),
            ("\uD800\"\\/\b\f\n\r\t\u0001é", "\\ud800\\\"\\\\/\\b\\f\\n\\r\\t\\u0001é"),
        ];

        foreach ((string text, string written) in rows)
        {
            DocumentIr document = Titled(text);

            byte[] bytes = IrJson.WriteUtf8(document);

            Assert.Contains("\"title\": \"" + written + "\"\n", Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
            DocumentIr reread = IrJson.ReadUtf8(bytes);
            Assert.Equal(text, reread.Meta.Title);
            Assert.Equal(bytes, IrJson.WriteUtf8(reread));
        }
    }

    [Fact]
    public void ReadUtf8_EscapesInAnotherSpelling_AreTheSameText()
    {
        // The reader is given what another program wrote: uppercase digits, an escaped slash, and a
        // whole pair as escapes beside a half.
        string json = IrJson.Write(Titled("T"))
            .Replace("\"T\"", "\"\\/\\uD83D\\uDE00\\uD800\\u0041\"", StringComparison.Ordinal);

        Assert.Equal("/\U0001F600\uD800A", IrJson.Read(json).Meta.Title);
    }

    [Fact]
    public void Read_TextWithAnUnpairedSurrogate_Throws() =>
        Assert.Throws<EncoderFallbackException>(() => IrJson.Read("{\"irVersion\": \"1.0\uD800\"}"));

    [Fact]
    public void ReadUtf8_NullOptions_Throws() =>
        Assert.Throws<ArgumentNullException>(() => IrJson.ReadUtf8(new byte[] { (byte)'{' }, null!));

    [Fact]
    public void Read_NestingBomb_Throws()
    {
        // IrJsonParser caps depth at 64; real IR bottoms out at eight levels, so this is a
        // hostile-input guard (FS-12 spirit) and it has to be the parser that stops, not the stack.
        string bomb = "{\"irVersion\": " + new string('[', 200) + new string(']', 200) + "}";

        IrFormatException error = Assert.Throws<IrFormatException>(() => IrJson.Read(bomb));

        Assert.Contains("not well-formed JSON", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_AfterReadingAnExternalizedImage_EmitsBase64NeverTheFileForm()
    {
        // FS-08 §6 and OPEN-2: the '$file:' form is read-only. Canonicalizing a harness document
        // has to inline the bytes, or the emitted "canonical" file would depend on a side channel.
        DocumentIr document = IrJson.Read(
            ExternalImageJson("images/0.png"),
            new IrJsonReadOptions { ExternalImageResolver = _ => [0x01, 0x02, 0x03] });

        string json = IrJson.Write(document);

        Assert.Equal(new byte[] { 0x01, 0x02, 0x03 }, document.Images[0].Bytes);
        Assert.DoesNotContain(IrJson.ExternalImagePrefix, json, StringComparison.Ordinal);
        Assert.Contains("\"bytes\": \"AQID\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_ExternalImageResolverReturningNull_BlamesTheResolverNotTheJson()
    {
        IrFormatException error = Assert.Throws<IrFormatException>(() => IrJson.Read(
            ExternalImageJson("images/0.png"),
            new IrJsonReadOptions { ExternalImageResolver = _ => null! }));

        Assert.Contains("ExternalImageResolver returned null", error.Message, StringComparison.Ordinal);
        Assert.Contains("images/0.png", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("missing required member", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EmptyDashArray_RoundTripsCanonicallyButFailsValidation()
    {
        // The writer does not validate, so this document is both canonical and invalid. Pinning
        // both halves keeps the division of labour honest: '[]' survives a round trip byte for
        // byte, and IrValidator is the only thing that calls it a bug (FS-08 §7 EmptyDash).
        DocumentIr document = new(
            IrJson.IrVersion,
            new IrMeta("0.0.0", IrFixtures.EmptyInputSha256, Deterministic: true, Title: null),
            [],
            [],
            [new IrPage(200.0, 100.0, [new IrLineOp(0.0, 0.0, 1.0, 1.0, 0x000000FFu, 1.0, [])])]);

        string json = IrJson.Write(document);

        Assert.Contains("\"dash\": []", json, StringComparison.Ordinal);
        Assert.Equal(json, IrJson.Write(IrJson.Read(json)));

        IrValidationError error = Assert.Single(IrValidator.Validate(document).Errors);
        Assert.Equal(IrValidationErrorCode.EmptyDash, error.Code);
        Assert.Equal("pages[0].ops[0].dash", error.Path);
    }

    private static DocumentIr Titled(string title) => new(
        IrJson.IrVersion,
        new IrMeta("0.0.0", IrFixtures.EmptyInputSha256, Deterministic: true, title),
        [],
        [],
        [new IrPage(200.0, 100.0, [])]);

    private static string SinglePageWidthJson(string widthLiteral) =>
        """
        {
          "irVersion": "1.0",
          "meta": { "engineVersion": "0.0.0", "sourceSha256": "abc", "deterministic": true, "title": null },
          "fonts": [],
          "images": [],
          "pages": [ { "widthPt":
        """
        + widthLiteral
        + """
        , "heightPt": 100, "ops": [] } ]
        }
        """;

    private static string ExternalImageJson(string reference) =>
        """
        {
          "irVersion": "1.0",
          "meta": { "engineVersion": "0.0.0", "sourceSha256": "abc", "deterministic": true, "title": null },
          "fonts": [],
          "images": [ { "id": 0, "codec": "png", "sha256": "abc", "bytes": "$file:
        """
        + reference
        + """
        " } ],
          "pages": []
        }
        """;
}
