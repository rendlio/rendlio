namespace Rendlio.Render.Pdf;

/// <summary>
/// FS-07 §8.2's two consumers of <see cref="PdfDocMeta.DocumentId"/>: the PDF <c>/ID</c> array's
/// pair of identical entries, and the XMP UUID both <c>xmpMM:DocumentID</c> and
/// <c>xmpMM:InstanceID</c> carry.
/// </summary>
/// <remarks>
/// <para>
/// <b>This type derives, it never computes.</b> FS-07 §8.2 is explicit that
/// <c>SHA-256(inputBytes ‖ canonicalizedOptionsJson)</c> is the caller's and that
/// <c>canonicalizedOptionsJson</c> is FS-10 §7.1's — implemented once, in
/// <c>src/Rendlio.Engine/CanonicalOptions.cs</c>. <see cref="PdfDocMeta"/> is handed the finished
/// 16 bytes; everything here is a re-spelling of those bytes and adds no entropy of its own, which
/// is what makes two runs over one input agree.
/// </para>
/// </remarks>
internal static class PdfDocumentId
{
    /// <summary>
    /// The character length of the UUID <see cref="Uuid"/> returns: 32 hex digits and four hyphens.
    /// </summary>
    /// <remarks>
    /// Load-bearing rather than informational. ADR-001 Addendum A §A.4's fixup replaces PdfSharp's
    /// own <c>uuid:</c> literals in place and asserts the file's length did not move, which holds
    /// only because every RFC 4122 UUID is exactly this many characters however it was derived.
    /// <see cref="PdfBytes.UuidLiteralLength"/> is this plus the <c>uuid:</c> prefix.
    /// </remarks>
    internal const int UuidLength = 36;

    /// <summary>
    /// The 16 bytes as an RFC 4122 UUID: lower-case, hyphenated, with the version and variant bits
    /// forced as FS-07 §8.2 requires.
    /// </summary>
    /// <param name="documentId">
    /// The document id — exactly <see cref="PdfDocMeta.DocumentIdLength"/> bytes.
    /// <see cref="PdfDocMeta"/> refuses any other length on construction, so a caller that came
    /// through the record cannot arrive here short.
    /// </param>
    /// <returns>The UUID text, without the XMP <c>uuid:</c> prefix.</returns>
    /// <exception cref="ArgumentException"><paramref name="documentId"/> is not <see cref="PdfDocMeta.DocumentIdLength"/> bytes.</exception>
    /// <remarks>
    /// <para>
    /// <b>Which version nibble, and why 4 rather than a guess.</b> FS-07 §8.2 says "with RFC 4122
    /// version/variant bits forced" and does not name the version, so this is FS-07 OPEN-13 and the
    /// value in force is <em>derived</em> rather than chosen — the same standing as OPEN-8's operand
    /// form. The variant is unambiguous: RFC 4122 §4.1.1's variant is the two-bit pattern <c>10</c>
    /// in the top of octet 8, and there is nothing else to force. The version is the open half, and
    /// exactly one of RFC 4122's five versions has a definition these bytes do not contradict.
    /// Versions 1 and 2 require a timestamp and a node id — this front reads no clock (FS-00 §9) and
    /// has no MAC address. Versions 3 and 5 are name-based and <em>name their digest</em>, MD5 and
    /// SHA-1; §8.2's digest is SHA-256, so claiming either would be a false statement about the
    /// algorithm in the file. Version 4 is "randomly or pseudo-randomly generated" (RFC 4122 §4.4),
    /// and the truncated output of a cryptographic hash over the run's inputs is pseudo-random in
    /// exactly that sense — so 4 is the one version whose text is true of these bytes. It is also
    /// what PdfSharp's own packet carries, which matters only in that the fixup replaces a literal
    /// of the same shape.
    /// </para>
    /// <para>
    /// <b>What OPEN-13 still asks</b> is whether §8.2 should <em>state</em> the nibble instead of
    /// leaving it derived, and whether a hash-derived id should eventually be RFC 9562's version 8
    /// ("custom") — which would be the honest label for a SHA-256 derivation but is not a version
    /// RFC 4122, the RFC §8.2 cites, defines at all. Both are one line here and one clause there.
    /// </para>
    /// <para>
    /// <b>Lower case is RFC 4122 §3's own rule</b> for output ("output ... as lower case
    /// characters"), and it is also what keeps this function's result comparable with itself: the
    /// fixup only needs the length to match, so case never mattered to the rewrite, and picking the
    /// RFC's spelling costs nothing.
    /// </para>
    /// </remarks>
    internal static string Uuid(ReadOnlySpan<byte> documentId)
    {
        if (documentId.Length != PdfDocMeta.DocumentIdLength)
        {
            throw new ArgumentException(
                $"FS-07 §8.2 forms the XMP UUID from the {PdfDocMeta.DocumentIdLength}-byte document "
                + $"id, and this span is {documentId.Length} bytes.",
                nameof(documentId));
        }

        Span<byte> bits = stackalloc byte[PdfDocMeta.DocumentIdLength];
        documentId.CopyTo(bits);

        // RFC 4122 §4.4: the version occupies the four most significant bits of octet 6, and the
        // variant the two most significant bits of octet 8. Both are overwritten rather than
        // checked — "forced" is §8.2's word, and a digest has no reason to already agree.
        bits[6] = (byte)((bits[6] & 0x0F) | 0x40);
        bits[8] = (byte)((bits[8] & 0x3F) | 0x80);

        // Written out rather than handed to Guid: Guid's binary constructor reads the first three
        // fields in the host's endianness, so on a little-endian machine `new Guid(bytes)` reverses
        // octets 0-3, 4-5 and 6-7 before printing them. That would still be deterministic and would
        // still be a valid UUID — and it would silently disagree with the /ID array's hex, which is
        // the same 16 bytes in file order. FS-07 §8.2 makes the two the same id, so the text is
        // built from the octets in the order they sit in.
        return string.Concat(
            Hex(bits[..4]),
            "-",
            Hex(bits[4..6]),
            "-",
            Hex(bits[6..8]),
            "-",
            Hex(bits[8..10]),
            "-",
            Hex(bits[10..]));
    }

    /// <summary>Lower-case hex for one run of octets, in the order they sit in.</summary>
    /// <param name="octets">The octets.</param>
    /// <returns>Two lower-case hex digits per octet.</returns>
    /// <remarks>
    /// <c>Convert.ToHexStringLower</c> would say this in one call and arrived in .NET 9, which is
    /// above the <c>net8.0</c> leg FS-00 §5 makes this library ship — so the case conversion is
    /// explicit. <see cref="string.ToLowerInvariant"/> rather than <c>ToLower()</c>: CA1311 is an
    /// error repo-wide, and a Turkish-culture <c>ToLower</c> would not touch these characters but
    /// would still be a call whose answer depends on the host.
    /// </remarks>
    private static string Hex(ReadOnlySpan<byte> octets) => Convert.ToHexString(octets).ToLowerInvariant();
}
