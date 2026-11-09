using System.Globalization;

namespace Rendlio.Render.Pdf;

/// <summary>
/// FS-07 §7 row 3's output intent: one <c>/OutputIntent</c> with subtype <c>GTS_PDFA1</c> and the
/// bundled sRGB profile as its <c>/DestOutputProfile</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>It is written in both profiles, and that is the whole point of the type.</b> FS-07 §5 makes
/// every colour operand a <c>DeviceRGB</c> triple "made device-independent by a single sRGB
/// OutputIntent (§7 row 3) present in <b>both</b> profiles", and §7 row 3 says the same from the
/// other side. So the natural-looking implementation — emit it for <see cref="PdfProfile.PdfA2b"/>
/// because §7 is the PDF/A-2b checklist — is wrong: it would leave every <c>Pdf17</c> document's
/// colour meaning up to whatever the reader assumes, which is the deviation FS-00 §3 R2 would then
/// require a warning for, over a profile we bundle and could simply have named.
/// <see cref="ForProfile"/> therefore takes the profile, names both arms, and returns the same
/// object for each; <c>A2bVeraPdfFixtureTests</c> asserts the two are indistinguishable byte for
/// byte.
/// </para>
/// <para>
/// <b>Exactly one.</b> ISO 19005-2 admits a single output intent for a conforming file and veraPDF
/// fails a second one, so there is no collection here and no way to ask for two — the catalog's
/// <c>/OutputIntents</c> array has one element, and <see cref="OutputIntentDictionary"/> is it.
/// </para>
/// <para>
/// <b>What this type does not do.</b> It writes no indirect-object wrapper, no xref and no
/// catalog: FS-07 §2 divides the emitter so that the object/serialisation layer is the PDF
/// library's, and this is the half that is ours — the same division
/// <see cref="PdfContentWriter"/> lives on. Both members below take the object numbers their
/// caller assigned, in FS-07 §8.3's traversal order, and neither invents one. It also writes no
/// XMP packet, no DocInfo and no <c>pdfaid</c>: those are FS-07 §7 rows 1 and 2 and belong to
/// <c>F-PDF-metadata</c>.
/// </para>
/// </remarks>
internal sealed class PdfOutputIntent
{
    /// <summary>
    /// The <c>/S</c> subtype FS-07 §7 row 3 names. It stays <c>GTS_PDFA1</c> in PDF/A-2 — ISO
    /// 19005-2 kept PDF/A-1's key rather than minting a <c>GTS_PDFA2</c>, and a validator looking
    /// for the second finds no output intent at all.
    /// </summary>
    internal const string Subtype = "GTS_PDFA1";

    /// <summary>
    /// The <c>/OutputConditionIdentifier</c> string. ISO 32000-1 table 365 makes the key required,
    /// and FS-07 §7 row 3 names the condition in exactly these words — so the value is transcribed
    /// from the FS row rather than chosen here. The profile that backs it is bundled rather than
    /// registered, which is why <c>/DestOutputProfile</c> below is always present.
    /// </summary>
    internal const string ConditionIdentifier = "sRGB IEC61966-2.1";

    /// <summary>
    /// How many indirect objects the pair occupies in FS-07 §8.3's traversal — the output intent
    /// dictionary and the ICC stream, in that order. Stated because §8.3 fixes their slot and a
    /// caller assigning numbers needs to know the width of it.
    /// </summary>
    internal const int ObjectCount = 2;

    private static readonly PdfOutputIntent Bundled = new(BundledIccProfile.Bytes, BundledIccProfile.Header);

    private readonly IccProfileHeader _header;

    private PdfOutputIntent(ReadOnlyMemory<byte> profileBytes, IccProfileHeader header)
    {
        ProfileBytes = profileBytes;
        _header = header;
    }

    /// <summary>The profile that goes into the stream, byte for byte as vendored.</summary>
    internal ReadOnlyMemory<byte> ProfileBytes { get; }

    /// <summary>The <c>/N</c> entry, read from the profile's own data colour space.</summary>
    internal int ComponentCount => _header.ComponentCount;

    /// <summary>The <c>/Alternate</c> entry, likewise — a PDF name without its slash.</summary>
    internal string AlternateColourSpace => _header.AlternateColourSpace;

    /// <summary>
    /// The output intent for one emission.
    /// </summary>
    /// <param name="profile">The conformance profile being written.</param>
    /// <returns>
    /// The same output intent for either profile. The parameter is not a gate — it is here so that
    /// a third <see cref="PdfProfile"/> member cannot inherit this decision by default: the switch
    /// below names the two profiles FS-07 §7 states the rule for, and a new one arrives as a
    /// throw at the first emission rather than as a silent assumption that §5's sentence still
    /// covers it.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="profile"/> is not a <see cref="PdfProfile"/> FS-07 §7 states the rule for.
    /// </exception>
    internal static PdfOutputIntent ForProfile(PdfProfile profile) => profile switch
    {
        PdfProfile.Pdf17 => Bundled,
        PdfProfile.PdfA2b => Bundled,
        _ => throw new ArgumentOutOfRangeException(
            nameof(profile),
            profile,
            "FS-07 §5 and §7 row 3 state the sRGB output intent for Pdf17 and PdfA2b. A further "
                + "profile needs its own reading of those two clauses, not this one by default."),
    };

    /// <summary>
    /// The single element of the catalog's <c>/OutputIntents</c> array.
    /// </summary>
    /// <remarks>
    /// Static, and the asymmetry with <see cref="DestOutputProfileDictionary"/> is the fact rather
    /// than an oversight: every entry of this dictionary is fixed by FS-07 §7 row 3 — the two
    /// constants above and a reference the caller numbers — while the stream dictionary's
    /// <c>/N</c> and <c>/Alternate</c> are read from whichever profile is bundled, which is what
    /// makes that one an instance member.
    /// </remarks>
    /// <param name="destOutputProfileObjectNumber">
    /// The object number the caller gave the ICC stream — FS-07 §8.3 puts it immediately after this
    /// dictionary.
    /// </param>
    /// <returns>The dictionary, as PDF syntax.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="destOutputProfileObjectNumber"/> is not a positive object number.
    /// </exception>
    internal static string OutputIntentDictionary(int destOutputProfileObjectNumber)
    {
        // Object 0 is the head of the free list in every PDF and can never be the target of a
        // reference, so a 0 here is an unassigned number reaching the writer rather than a
        // deliberate one — and `0 0 R` resolves to null, which a reader reports as a missing
        // destination profile rather than as the bad reference it is.
        if (destOutputProfileObjectNumber < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(destOutputProfileObjectNumber),
                destOutputProfileObjectNumber,
                "A PDF indirect reference names object 1 or higher; object 0 is the free-list head.");
        }

        return "<< /Type /OutputIntent /S /" + Subtype
            + " /OutputConditionIdentifier (" + ConditionIdentifier + ")"
            + " /DestOutputProfile "
            + destOutputProfileObjectNumber.ToString(CultureInfo.InvariantCulture)
            + " 0 R >>";
    }

    /// <summary>
    /// The stream dictionary of the <c>/DestOutputProfile</c> object.
    /// </summary>
    /// <remarks>
    /// Takes the encoded bytes rather than their length, so <c>/Length</c> cannot be stated
    /// wrongly. ISO 32000-1 §7.3.8.2 makes it the length of the <em>encoded</em> stream data — the
    /// deflated 611 bytes, not the profile's 736 — and an <see langword="int"/> parameter is a
    /// place for a caller to pass the other one, or a stale one, and produce a file whose readers
    /// stop at the wrong byte. Hand it what <see cref="CompressProfile"/> returned.
    /// </remarks>
    /// <param name="encodedProfile">The stream data — <see cref="CompressProfile"/>'s output.</param>
    /// <returns>The dictionary, as PDF syntax.</returns>
    internal string DestOutputProfileDictionary(ReadOnlySpan<byte> encodedProfile) =>
        "<< /N " + ComponentCount.ToString(CultureInfo.InvariantCulture)
        + " /Alternate /" + AlternateColourSpace
        + " /Filter /FlateDecode /Length "
        + encodedProfile.Length.ToString(CultureInfo.InvariantCulture)
        + " >>";

    /// <summary>
    /// The stream data: the profile, deflated.
    /// </summary>
    /// <param name="flate">
    /// The compressor. FS-07 §8.4 makes every stream in a produced PDF go through the in-tree
    /// implementation — the ICC profile is one of the two streams ADR-015 §A measured the platform
    /// compressor diverging on across operating systems, so this one is not an exception to the
    /// clause but one of its examples.
    /// </param>
    /// <returns>A zlib stream, which is what <c>/Filter /FlateDecode</c> declares.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="flate"/> is <see langword="null"/>.</exception>
    internal byte[] CompressProfile(IFlate flate)
    {
        ArgumentNullException.ThrowIfNull(flate);

        return flate.Compress(ProfileBytes.Span);
    }
}
