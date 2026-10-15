namespace Rendlio.Playground.Api.Conversions;

/// <summary>What FS-16 §3.1 step 7 made of a file's first bytes.</summary>
internal enum WorkbookSignature
{
    /// <summary>Neither of the two shapes below — 415 <c>unsupported_type</c>.</summary>
    Unknown = 0,

    /// <summary>A ZIP local-file header, which is what an OOXML workbook is.</summary>
    Zip = 1,

    /// <summary>
    /// The OLE2 / CFB compound-file header — how Excel wraps an encrypted OOXML workbook. 422
    /// <c>encrypted_file</c>.
    /// </summary>
    CompoundFile = 2,
}

/// <summary>
/// FS-16 §3.1 step 7, exactly: the first bytes decide, and the filename does not.
/// </summary>
/// <remarks>
/// <para><b>Why the bytes are checked at all when step 6 already checked the extension.</b> The
/// extension is a claim the caller makes; these bytes are the file. A PDF renamed <c>.xlsx</c>
/// passes step 6 and fails here, and — the case §3.1 calls out — a password-protected workbook is a
/// perfectly ordinary <c>.xlsx</c> whose content is a CFB container, which the converter downstream
/// could only report as a corrupt file. Telling the caller to remove the password instead is the
/// whole point of separating the two rungs.</para>
/// <para><b>A prefix, never the whole file.</b> This reads at most
/// <see cref="CompoundFileMagic"/>'s eight bytes. Nothing here parses the container, and nothing
/// here hashes it — the file's bytes leave this service only as the blob step 10 writes.</para>
/// <para><b>CFB is tested before ZIP</b>, although the two prefixes cannot both match today. The
/// order is written down so that a signature added to either list later cannot make "encrypted" the
/// arm that loses, which would send a password-protected workbook down the conversion path with a
/// 202 the user could do nothing about.</para>
/// </remarks>
internal static class WorkbookSignatures
{
    /// <summary>
    /// <c>50 4B 03 04</c> — the ZIP local-file header. §3.1: "first 4 bytes MUST be
    /// <c>50 4B 03 04</c>".
    /// </summary>
    /// <remarks>
    /// The local-file-header spelling and not the two other ZIP magics (<c>PK\x05\x06</c>, an empty
    /// archive; <c>PK\x07\x08</c>, a spanned one). §3.1 names this one, and neither of the others is
    /// a workbook: an empty archive has no <c>[Content_Types].xml</c> and a spanned archive is not
    /// what Excel writes.
    /// </remarks>
    internal static ReadOnlySpan<byte> ZipMagic => [0x50, 0x4B, 0x03, 0x04];

    /// <summary>
    /// <c>D0 CF 11 E0 A1 B1 1A E1</c> — the OLE2 compound-file header, which is how Excel wraps an
    /// encrypted OOXML workbook.
    /// </summary>
    /// <remarks>
    /// It is also what a pre-2007 <c>.xls</c> starts with. Both are refused, and the encrypted case
    /// is the one §3.1 names because it is the one a caller reaches by accident: an <c>.xls</c>
    /// renamed to <c>.xlsx</c> is somebody working around step 6, whereas a password-protected
    /// <c>.xlsx</c> genuinely is an <c>.xlsx</c>. Telling both to remove the password is a wrong
    /// sentence for the first case and the right one for the case §3.1 legislates; splitting them
    /// would need a rule FS-16 does not give, so it is not invented here.
    /// </remarks>
    internal static ReadOnlySpan<byte> CompoundFileMagic => [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>How many bytes <see cref="Identify"/> ever looks at.</summary>
    internal const int PrefixLength = 8;

    /// <summary>Classifies a file by its first bytes.</summary>
    /// <param name="content">The file's content, or as much of its start as is available.</param>
    /// <returns>
    /// The signature. A file shorter than a prefix cannot match it, so an empty or truncated upload
    /// is <see cref="WorkbookSignature.Unknown"/> — 415, which is what a file that is not a workbook
    /// gets whatever the reason.
    /// </returns>
    internal static WorkbookSignature Identify(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith(CompoundFileMagic))
        {
            return WorkbookSignature.CompoundFile;
        }

        return content.StartsWith(ZipMagic) ? WorkbookSignature.Zip : WorkbookSignature.Unknown;
    }
}
