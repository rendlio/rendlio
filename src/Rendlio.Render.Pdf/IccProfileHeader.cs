using System.Buffers.Binary;
using System.Text;

namespace Rendlio.Render.Pdf;

/// <summary>
/// The fixed-layout prefix of an ICC profile, read so that FS-07 §7 row 3's
/// <c>/DestOutputProfile</c> stream dictionary can state <c>/N</c> and <c>/Alternate</c> from the
/// profile itself.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is the only part of the profile anything here reads.</b> FS-07 §7 row 3 bundles the
/// profile and the emitter copies it verbatim into a stream — the bytes are payload, not something
/// to interpret. Two entries of the stream dictionary are the exception, because ISO 32000-1
/// §8.6.5.5 requires <c>/N</c> to equal the number of colour components of the profile's own data
/// colour space, and a profile and a dictionary that disagree about that is a broken PDF whichever
/// one is right. So the number is read out of the profile rather than written down beside it: the
/// alternative is a constant <c>3</c> that stays green after the bundled asset is swapped for a
/// greyscale or CMYK one, which is the one change that would make it wrong.
/// </para>
/// <para>
/// <b>Why by hand and not with a library.</b> Everything below is 132 bytes of big-endian integers
/// and four-character signatures at fixed offsets, and an ICC-parsing package would be a new
/// dependency in a packable project — a transitive dependency for every consumer of
/// <c>Rendlio.Sheets</c> — to read six fields nobody else needs (FS-00 §5, ADR-007).
/// </para>
/// <para>
/// <b>Nothing here is lenient.</b> The profile is a committed asset of this assembly, verified
/// against its <c>Assets/manifest.json</c> row by <c>BundledIccProfileTests</c>, so a header that
/// does not parse is a defect in the build rather than untrusted input: every check below throws
/// and names what it read. Refusing to fail would mean emitting an <c>/N</c> guessed from nothing.
/// </para>
/// </remarks>
/// <remarks>
/// A class rather than a <see langword="struct"/>, and the private constructor is why: every
/// instance has come through <see cref="Parse"/>, so "this header was accepted" is true by
/// construction. A struct would still have <c>default</c> — a zero <c>DeclaredSize</c> and a
/// <see langword="null"/> <see cref="DataColourSpace"/> reaching <see cref="ComponentCount"/> —
/// which is the same hole <c>PdfDocMeta</c>'s <c>init</c> accessor exists to close on the other
/// side of this assembly.
/// </remarks>
internal sealed class IccProfileHeader
{
    /// <summary>
    /// The bytes this type reads: ICC.1's 128-byte header plus the 4-byte tag count that follows
    /// it. The tag count is included because it is the first thing after the header whose value
    /// tells you the header was read at the right offset.
    /// </summary>
    internal const int PrefixLength = 132;

    /// <summary>The <c>acsp</c> profile-file signature, at byte 36 of every ICC profile.</summary>
    private const string FileSignature = "acsp";

    private const int SizeOffset = 0;
    private const int VersionOffset = 8;
    private const int DeviceClassOffset = 12;
    private const int DataColourSpaceOffset = 16;
    private const int PcsOffset = 20;
    private const int FileSignatureOffset = 36;
    private const int TagCountOffset = 128;

    /// <summary>The ICC data colour space of a greyscale profile, and its PDF component count.</summary>
    private const string GreySpace = "GRAY";

    /// <summary>The ICC data colour space of an RGB profile — the one FS-07 §7 row 3 bundles.</summary>
    private const string RgbSpace = "RGB ";

    /// <summary>The ICC data colour space of a CMYK profile.</summary>
    private const string CmykSpace = "CMYK";

    private IccProfileHeader(
        uint declaredSize,
        uint rawVersion,
        string deviceClass,
        string dataColourSpace,
        string profileConnectionSpace,
        uint tagCount)
    {
        DeclaredSize = declaredSize;
        RawVersion = rawVersion;
        DeviceClass = deviceClass;
        DataColourSpace = dataColourSpace;
        ProfileConnectionSpace = profileConnectionSpace;
        TagCount = tagCount;
    }

    /// <summary>The profile size the header declares, which <see cref="Parse"/> has checked.</summary>
    internal uint DeclaredSize { get; }

    /// <summary>The raw <c>profileVersion</c> field — a BCD-ish encoding, see <see cref="VersionText"/>.</summary>
    internal uint RawVersion { get; }

    /// <summary>The profile/device class signature: <c>mntr</c>, <c>prtr</c>, <c>scnr</c>, ….</summary>
    internal string DeviceClass { get; }

    /// <summary>The data colour space signature: <c>RGB </c>, <c>GRAY</c>, <c>CMYK</c>, ….</summary>
    internal string DataColourSpace { get; }

    /// <summary>The profile connection space signature: <c>XYZ </c> or <c>Lab </c>.</summary>
    internal string ProfileConnectionSpace { get; }

    /// <summary>How many tags the tag table declares.</summary>
    internal uint TagCount { get; }

    /// <summary>
    /// The profile version as <c>major.minor.bugfix</c>. ICC.1 packs it as one byte of major
    /// version then one byte holding minor and bugfix as two BCD nibbles, so <c>0x02100000</c> is
    /// 2.1.0 and <c>0x04200000</c> is 4.2.0.
    /// </summary>
    internal string VersionText =>
        string.Concat(
            ((RawVersion >> 24) & 0xFF).ToString(System.Globalization.CultureInfo.InvariantCulture),
            ".",
            ((RawVersion >> 20) & 0x0F).ToString(System.Globalization.CultureInfo.InvariantCulture),
            ".",
            ((RawVersion >> 16) & 0x0F).ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>
    /// The <c>/N</c> entry of the <c>/DestOutputProfile</c> stream dictionary: the number of
    /// components of <see cref="DataColourSpace"/> (ISO 32000-1 §8.6.5.5 admits 1, 3 and 4).
    /// </summary>
    internal int ComponentCount => DataColourSpace switch
    {
        GreySpace => 1,
        RgbSpace => 3,
        CmykSpace => 4,
        _ => throw Unreachable(),
    };

    /// <summary>
    /// The <c>/Alternate</c> entry of the same dictionary, as a PDF name without its slash — the
    /// device colour space a reader falls back to when it does not colour-manage.
    /// </summary>
    internal string AlternateColourSpace => DataColourSpace switch
    {
        GreySpace => "DeviceGray",
        RgbSpace => "DeviceRGB",
        CmykSpace => "DeviceCMYK",
        _ => throw Unreachable(),
    };

    /// <summary>Reads the prefix of <paramref name="profile"/>.</summary>
    /// <param name="profile">The whole profile — its length is checked against the header's own.</param>
    /// <returns>The parsed prefix.</returns>
    /// <exception cref="InvalidDataException">
    /// The span is shorter than <see cref="PrefixLength"/>, carries no <c>acsp</c> signature,
    /// declares a size other than its own length, or declares a data colour space PDF has no
    /// <c>/N</c> for.
    /// </exception>
    internal static IccProfileHeader Parse(ReadOnlySpan<byte> profile)
    {
        if (profile.Length < PrefixLength)
        {
            throw new InvalidDataException(
                $"An ICC profile is at least {PrefixLength} bytes — a 128-byte header and the tag "
                + $"count after it — and this one is {profile.Length}.");
        }

        string signature = Signature(profile, FileSignatureOffset);
        if (!string.Equals(signature, FileSignature, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"Byte {FileSignatureOffset} of an ICC profile is the file signature '{FileSignature}' "
                + $"(ICC.1 §7.2.9) and this one reads '{signature}', so these bytes are not an ICC "
                + "profile or are not aligned to its start.");
        }

        uint declaredSize = BinaryPrimitives.ReadUInt32BigEndian(profile[SizeOffset..]);
        if (declaredSize != (uint)profile.Length)
        {
            // The size is the first field of the header, so a mismatch is what a truncated or
            // padded asset looks like — and either would put a wrong /Length on the PDF stream.
            throw new InvalidDataException(
                $"An ICC profile's first field is its own size (ICC.1 §7.2.2); this one declares "
                + $"{declaredSize} bytes and is {profile.Length}.");
        }

        string dataColourSpace = Signature(profile, DataColourSpaceOffset);
        if (!string.Equals(dataColourSpace, GreySpace, StringComparison.Ordinal)
            && !string.Equals(dataColourSpace, RgbSpace, StringComparison.Ordinal)
            && !string.Equals(dataColourSpace, CmykSpace, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"A PDF ICC stream states the component count of its data colour space in /N, and "
                + $"ISO 32000-1 §8.6.5.5 admits only 1, 3 or 4 — '{GreySpace}', '{RgbSpace}' or "
                + $"'{CmykSpace}'. This profile declares '{dataColourSpace}'.");
        }

        return new IccProfileHeader(
            declaredSize,
            BinaryPrimitives.ReadUInt32BigEndian(profile[VersionOffset..]),
            Signature(profile, DeviceClassOffset),
            dataColourSpace,
            Signature(profile, PcsOffset),
            BinaryPrimitives.ReadUInt32BigEndian(profile[TagCountOffset..]));
    }

    /// <summary>One four-character ICC signature, read as ASCII.</summary>
    /// <param name="profile">The profile bytes.</param>
    /// <param name="offset">Where the signature starts.</param>
    /// <returns>The four characters, spaces included — <c>RGB </c> is one of the real values.</returns>
    private static string Signature(ReadOnlySpan<byte> profile, int offset) =>
        Encoding.ASCII.GetString(profile.Slice(offset, 4));

    /// <summary>
    /// The exception for a colour space <see cref="Parse"/> rejects. Both switches above are
    /// exhaustive over what <see cref="Parse"/> admits, so this arm is unreachable through the only
    /// constructor there is — and an unreachable arm that returned a number would be a silent
    /// wrong <c>/N</c> if that ever stopped being true.
    /// </summary>
    /// <returns>The exception to throw.</returns>
    private InvalidDataException Unreachable() =>
        new($"Parse admits no data colour space other than '{GreySpace}', '{RgbSpace}' and "
            + $"'{CmykSpace}', so '{DataColourSpace}' cannot have been constructed.");
}
