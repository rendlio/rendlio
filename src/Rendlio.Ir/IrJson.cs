using System.Text;

namespace Rendlio.Ir;

/// <summary>
/// The canonical IR serializer (FS-08 §6). This is the <em>only</em> IR serializer: the unit
/// tests, the harness and the CLI <c>--emit-ir</c> flag all go through it, which is what makes
/// golden-file diffs meaningful.
/// </summary>
/// <remarks>
/// Canonical form: JSON, UTF-8 without BOM, LF line endings, two-space indent, one trailing LF;
/// object keys in the order the FS-08 §3 records and §3.1 op table declare them; arrays in
/// emission order; point values rounded half-to-even at <see cref="CanonicalDecimalPlaces"/>
/// decimals on the binary64 value, with <c>-0</c> normalized to <c>0</c> and the shortest
/// round-trip digits written <em>positionally</em> — never in exponential notation; colors as
/// lowercase <c>"#rrggbbaa"</c>; image bytes as base64; half a surrogate pair, which UTF-8 cannot
/// hold, as its lowercase escape (<c>\ud800</c>). Given the same document, two
/// serializations are byte-identical (FS-00 §3 R4), and the rules are stated as algorithms so a
/// non-.NET port produces the same bytes (FS-08 §6.1, URS ENG-60).
/// </remarks>
public static class IrJson
{
    /// <summary>The IR version of a document without links or tiles; frozen for M1 (FS-08 §2 rule 4).</summary>
    public const string IrVersion = "1.0";

    /// <summary>
    /// The IR version of a document in which a page carries links (<see cref="IrPage.Links"/>) and none a
    /// tile (FS-08 §2 rule 4). Which version a document states follows from its pages: <see cref="VersionOf"/>.
    /// </summary>
    public const string IrVersionWithLinks = "1.1";

    /// <summary>
    /// The IR version of a document in which a fill repeats a picture (<see cref="IrTile"/>), whether or not
    /// it carries links as well. The newest one there is.
    /// </summary>
    public const string IrVersionWithTiles = "1.2";

    /// <summary>
    /// Prefix of the harness image externalization form, e.g. <c>"$file:images/0.png"</c>. Accepted
    /// on read when <see cref="IrJsonReadOptions.ExternalImageResolver"/> is set; never written
    /// (FS-08 §6 and its OPEN-2).
    /// </summary>
    public const string ExternalImagePrefix = "$file:";

    /// <summary>Decimal places kept for point values before serialization: 1e-4 pt (FS-08 §6).</summary>
    public const int CanonicalDecimalPlaces = 4;

    /// <summary>
    /// The version a document with these pages states (FS-08 §2 rule 4): the oldest one that has everything
    /// the pages use, so that a document keeps its bytes when the IR grows.
    /// </summary>
    /// <param name="pages">The document's pages.</param>
    /// <returns>The version.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/> is <see langword="null"/>.</exception>
    public static string VersionOf(IReadOnlyList<IrPage> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);

        bool links = false;
        foreach (IrPage page in pages)
        {
            foreach (IrOp op in page.Ops)
            {
                if (op is IrFillRectOp { Tile: not null } or IrFillPathOp { Tile: not null })
                {
                    return IrVersionWithTiles;
                }
            }

            links |= page.Links is { Count: > 0 };
        }

        return links ? IrVersionWithLinks : IrVersion;
    }

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Serializes a document to canonical IR JSON text.</summary>
    /// <param name="document">The document to serialize.</param>
    /// <returns>The canonical JSON, LF-terminated.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    /// <exception cref="IrFormatException">A coordinate is not finite, or the document contains an op outside IR 1.0.</exception>
    public static string Write(DocumentIr document) => Utf8NoBom.GetString(WriteUtf8(document));

    /// <summary>Serializes a document to the canonical IR bytes: UTF-8, no BOM, LF endings.</summary>
    /// <param name="document">The document to serialize.</param>
    /// <returns>The canonical bytes — the form golden files store and the harness diffs.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    /// <exception cref="IrFormatException">A coordinate is not finite, or the document contains an op outside IR 1.0.</exception>
    public static byte[] WriteUtf8(DocumentIr document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Utf8NoBom.GetBytes(IrCanonicalJsonWriter.Write(document));
    }

    /// <summary>Reads IR JSON text.</summary>
    /// <param name="json">The document text.</param>
    /// <returns>The parsed document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="IrFormatException">The text is not a well-formed IR 1.0 document.</exception>
    /// <exception cref="EncoderFallbackException"><paramref name="json"/> is not well-formed UTF-16 (an unpaired surrogate).</exception>
    public static DocumentIr Read(string json) => Read(json, IrJsonReadOptions.Default);

    /// <summary>Reads IR JSON text with explicit options.</summary>
    /// <param name="json">The document text.</param>
    /// <param name="options">Read options; see <see cref="IrJsonReadOptions"/>.</param>
    /// <returns>The parsed document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="IrFormatException">The text is not a well-formed IR 1.0 document.</exception>
    /// <exception cref="EncoderFallbackException"><paramref name="json"/> is not well-formed UTF-16 (an unpaired surrogate).</exception>
    public static DocumentIr Read(string json, IrJsonReadOptions options)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(options);
        return ReadUtf8(Utf8NoBom.GetBytes(json), options);
    }

    /// <summary>Reads IR JSON bytes. A leading UTF-8 BOM is tolerated even though it is never written.</summary>
    /// <param name="utf8Json">The UTF-8 document bytes.</param>
    /// <returns>The parsed document.</returns>
    /// <exception cref="IrFormatException">The bytes are not a well-formed IR 1.0 document.</exception>
    public static DocumentIr ReadUtf8(ReadOnlyMemory<byte> utf8Json) => ReadUtf8(utf8Json, IrJsonReadOptions.Default);

    /// <summary>Reads IR JSON bytes with explicit options.</summary>
    /// <param name="utf8Json">The UTF-8 document bytes.</param>
    /// <param name="options">Read options; see <see cref="IrJsonReadOptions"/>.</param>
    /// <returns>The parsed document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="IrFormatException">The bytes are not a well-formed IR 1.0 document.</exception>
    public static DocumentIr ReadUtf8(ReadOnlyMemory<byte> utf8Json, IrJsonReadOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return IrJsonParser.Read(StripByteOrderMark(utf8Json), options);
    }

    private static ReadOnlyMemory<byte> StripByteOrderMark(ReadOnlyMemory<byte> utf8Json)
    {
        ReadOnlySpan<byte> span = utf8Json.Span;
        bool hasBom = span.Length >= 3 && span[0] == 0xEF && span[1] == 0xBB && span[2] == 0xBF;
        return hasBom ? utf8Json[3..] : utf8Json;
    }
}
