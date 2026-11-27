using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;

namespace Rendlio.Text.Tests;

/// <summary>
/// The claims <c>Assets/manifest.json</c> makes about the <i>insides</i> of the twenty-six vendored
/// faces, checked against the faces themselves.
/// <para>
/// <c>BundledAssetsTests</c> pins the manifest to the bytes: every row hashes to the resource it
/// names, and the assembly's resource set is the row set. That closes "the file changed" and "the
/// row changed" — it cannot close "the row was always describing the wrong file". A manifest whose
/// <c>bold</c>/<c>italic</c> flags are transposed between two rows of one family still hashes
/// correctly row by row, still holds exactly one row per FS-06 §2 face, and still enumerates in
/// manifest order; every assertion in that file passes, and FS-06 §1's style match then returns the
/// italic face for every bold request, for as long as the bundled set lives. The same shape of
/// mistake is available in <c>version</c>, and in a <c>resource</c> column naming a sibling face.
/// </para>
/// <para>
/// So these tests ask the fonts. Each compares one manifest column against the value the font's own
/// tables carry — the one source that cannot have been transcribed wrong in the same edit. They
/// deliberately do <b>not</b> match families out of the <c>name</c> table (IDs 16 then 1, Unicode
/// case-fold, trimmed): that rule is FS-06 §1's, and a second copy here would be a second answer to
/// a question §1 owns. This is provenance, not resolution.
/// </para>
/// </summary>
public sealed class BundledFontProvenanceTests
{
    /// <summary>Byte offset of <c>macStyle</c> within the sfnt <c>head</c> table.</summary>
    private const int HeadMacStyleOffset = 44;

    /// <summary>Byte offset of <c>fsType</c> within the sfnt <c>OS/2</c> table.</summary>
    private const int Os2FsTypeOffset = 8;

    /// <summary>Byte offset of <c>fsSelection</c> within the sfnt <c>OS/2</c> table.</summary>
    private const int Os2FsSelectionOffset = 62;

    /// <summary><c>head.macStyle</c> bit 0 — bold.</summary>
    private const int MacStyleBold = 0x0001;

    /// <summary><c>head.macStyle</c> bit 1 — italic.</summary>
    private const int MacStyleItalic = 0x0002;

    /// <summary><c>OS/2.fsSelection</c> bit 0 — italic.</summary>
    private const int FsSelectionItalic = 0x0001;

    /// <summary><c>OS/2.fsSelection</c> bit 5 — bold.</summary>
    private const int FsSelectionBold = 0x0020;

    /// <summary>The <c>name</c> ID whose string is the release, e.g. <c>"Version 1.104"</c>.</summary>
    private const int NameIdVersion = 5;

    /// <summary>
    /// What separates the release from the build annotation inside <c>name</c> ID 5.
    /// </summary>
    /// <remarks>
    /// Gelasio states <c>"Version 1.008; ttfautohint (v1.8.4.7-5d5b)"</c> — the release, then the
    /// hinting tool that produced the binary. The release is what a bill of materials calls the
    /// component version and what <c>Assets/manifest.json</c> records; the toolchain after the
    /// semicolon is a property of one build of it and belongs in neither. So the comparison is
    /// against the first field, not against the whole string: taking the whole one would force the
    /// manifest to carry a hinter version as part of Gelasio's "release", and taking a prefix match
    /// instead would stop <c>1.00</c> from being a wrong answer for <c>1.008</c>.
    /// </remarks>
    private const char VersionAnnotationSeparator = ';';

    /// <summary>The twenty-six faces, by the resource name their manifest row gives them.</summary>
    public static TheoryData<string> FaceResources()
    {
        TheoryData<string> data = new();
        foreach (BundledFontFace face in BundledFonts.Faces)
        {
            data.Add(face.ResourceName);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(FaceResources))]
    public void Every_face_is_bold_and_italic_exactly_as_its_manifest_row_says(string resource)
    {
        // FS-06 §1 spells style matching as "exact (Bold, Italic) match on OS/2.fsSelection /
        // head.macStyle", so those two words in the font are the definition and the manifest's
        // bold/italic columns are a transcription of them. Transposing two rows of one family is
        // invisible to every other test in this project — the hashes are per row, and the row set
        // still holds one of each of the four styles — and the §1 resolver would then hand back the
        // italic face for every bold request.
        BundledFontFace face = Face(resource);
        byte[] bytes = face.ReadBytes();

        int macStyle = UInt16At(bytes, TableOffset(bytes, "head") + HeadMacStyleOffset);
        int fsSelection = UInt16At(bytes, TableOffset(bytes, "OS/2") + Os2FsSelectionOffset);

        ((macStyle & MacStyleBold) != 0).ShouldBe(
            face.Bold,
            customMessage:
                $"'{resource}' has head.macStyle bold={(macStyle & MacStyleBold) != 0}, but its "
                + $"Assets/manifest.json row says bold={face.Bold}. The font is the authority "
                + "FS-06 §1 matches against; the manifest row is a transcription of it.");

        ((macStyle & MacStyleItalic) != 0).ShouldBe(
            face.Italic,
            customMessage:
                $"'{resource}' has head.macStyle italic={(macStyle & MacStyleItalic) != 0}, but its "
                + $"Assets/manifest.json row says italic={face.Italic}.");

        // OS/2.fsSelection is the other half of the same sentence in FS-06 §1, and a face whose two
        // tables disagree with each other is one no resolver can classify — better said here than
        // discovered by the §1 child as a substitution that merely looks wrong.
        ((fsSelection & FsSelectionBold) != 0).ShouldBe(
            face.Bold,
            customMessage: $"'{resource}' has OS/2.fsSelection bold disagreeing with its manifest row.");

        ((fsSelection & FsSelectionItalic) != 0).ShouldBe(
            face.Italic,
            customMessage: $"'{resource}' has OS/2.fsSelection italic disagreeing with its manifest row.");
    }

    [Theory]
    [MemberData(nameof(FaceResources))]
    public void Every_face_permits_installable_embedding(string resource)
    {
        // FS-06 §1's fsType gate rejects a font whose OS/2.fsType carries bit 0x0002 (restricted
        // embedding), and says of the bundled set: "Bundled fonts are OFL (installable embedding)
        // and always eligible" — a normative claim about these twenty-six files, recorded again in
        // docs/adr/011-bundled-fonts-carlito-caladea.md as the reason W5008 can never fire on them.
        // Nothing enforced it. Re-vendoring from a mirror whose faces carry a restricted bit would
        // leave every visible thing about the font unchanged, quietly contradict §1, and make
        // FS-06 §11's PDF embedding something the font's own flag forbids.
        byte[] bytes = Face(resource).ReadBytes();
        int fsType = UInt16At(bytes, TableOffset(bytes, "OS/2") + Os2FsTypeOffset);

        fsType.ShouldBe(
            0,
            customMessage:
                $"'{resource}' declares OS/2.fsType 0x{fsType:X4}; every bundled face must be "
                + "0x0000 (installable embedding). FS-06 §1 states the bundled set is always "
                + "eligible for resolution and FS-06 §11 embeds it in produced PDFs, so a "
                + "restricted face here is a licence question rather than a resolution one.");
    }

    [Theory]
    [MemberData(nameof(FaceResources))]
    public void Every_face_reports_the_release_its_row_records(string resource)
    {
        // src/Rendlio.Text/Assets/README.md: a row's `version` "is the font's own name ID 5". It is
        // also the component version a CycloneDX bill of materials would carry, so a wrong one
        // misidentifies which upstream release ~3 MB of shipped third-party binary actually is —
        // and until the sibling work item teaches the licence gate about vendored components, the
        // manifest is the only place that answer exists at all.
        BundledFontFace face = Face(resource);
        ImmutableArray<string> declared = NameRecords(face.ReadBytes(), NameIdVersion);

        declared.ShouldNotBeEmpty(
            customMessage: $"'{resource}' carries no name ID 5, so it states no release at all.");

        foreach (string version in declared)
        {
            version.Split(VersionAnnotationSeparator)[0].Trim().ShouldBe(
                $"Version {face.Version}",
                customMessage:
                    $"'{resource}' names itself '{version}' but its manifest row records version "
                    + $"'{face.Version}'.");
        }
    }

    [Theory]
    [MemberData(nameof(FaceResources))]
    public void Reading_a_face_yields_the_bytes_its_own_digest_describes(string resource)
    {
        // BundledAssetsTests hashes each row against the resource the *manifest* names. This hashes
        // it against the resource the *face* reads, which is the path a caller takes:
        // ResolvedFont.FontBytes and ResolvedFont.SourceSha256 are filled from one face, and
        // FS-08 §3 then writes that digest into the IR as a description of those bytes. A
        // `resource` column naming a sibling face of the same family keeps every hash in this
        // project true and still puts the digest of Carlito Bold beside the bytes of Carlito
        // Italic — an IR describing a font it does not contain, and an FS-06 §11.5 subset tag
        // computed from the wrong operand.
        BundledFontFace face = Face(resource);

        Digest(face.ReadBytes()).ShouldBe(
            face.Sha256,
            customMessage:
                $"BundledFonts' {face.Family} face '{resource}' reads bytes that do not hash to the "
                + "Sha256 it reports. Whatever else is consistent, ResolvedFont.SourceSha256 would "
                + "then describe a font other than ResolvedFont.FontBytes.");
    }

    /// <summary>Lowercase-hex SHA-256, the spelling FS-08 §3 gives <c>fonts[].sourceSha256</c>.</summary>
    /// <param name="bytes">The bytes to digest.</param>
    /// <returns>The lowercase-hex digest.</returns>
    private static string Digest(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    /// <summary>Offset of one sfnt table within a font file.</summary>
    /// <param name="font">The complete font file.</param>
    /// <param name="tag">The four-character table tag, e.g. <c>"head"</c>.</param>
    /// <returns>The table's offset from the start of the file.</returns>
    /// <exception cref="InvalidOperationException">The font has no table of that tag.</exception>
    private static int TableOffset(byte[] font, string tag)
    {
        int count = UInt16At(font, 4);
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            if (Encoding.ASCII.GetString(font, record, 4) == tag)
            {
                return (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8, 4));
            }
        }

        throw new InvalidOperationException($"The font carries no '{tag}' table.");
    }

    /// <summary>Every string the <c>name</c> table records under one name ID, in table order.</summary>
    /// <remarks>
    /// Reads only the ID it is asked for. Family matching — IDs 16 then 1, Unicode case-fold,
    /// trimmed — is FS-06 §1's rule and belongs to the resolution child; nothing here goes near it.
    /// </remarks>
    /// <param name="font">The complete font file.</param>
    /// <param name="nameId">The <c>name</c> ID to collect.</param>
    /// <returns>The decoded strings, in the order the table records them.</returns>
    private static ImmutableArray<string> NameRecords(byte[] font, int nameId)
    {
        int table = TableOffset(font, "name");
        int count = UInt16At(font, table + 2);
        int storage = table + UInt16At(font, table + 4);

        ImmutableArray<string>.Builder found = ImmutableArray.CreateBuilder<string>();
        for (int i = 0; i < count; i++)
        {
            int record = table + 6 + (12 * i);
            if (UInt16At(font, record + 6) != nameId)
            {
                continue;
            }

            int platform = UInt16At(font, record);
            int length = UInt16At(font, record + 8);
            int offset = storage + UInt16At(font, record + 10);

            // Platform 3 (Windows) stores UTF-16BE, platform 1 (Macintosh) one byte per character.
            // Both spell "Version 1.104" identically once decoded.
            found.Add(platform == 3
                ? Encoding.BigEndianUnicode.GetString(font, offset, length)
                : Encoding.ASCII.GetString(font, offset, length));
        }

        return found.ToImmutable();
    }

    private static ushort UInt16At(byte[] font, int offset) =>
        BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(offset, 2));

    private static BundledFontFace Face(string resource) =>
        BundledFonts.Faces.Single(face => face.ResourceName == resource);
}
