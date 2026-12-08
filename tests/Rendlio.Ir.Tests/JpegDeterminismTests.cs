using System.Globalization;
using System.Security.Cryptography;

namespace Rendlio.Ir.Tests;

/// <summary>
/// The digest of every decode in the case corpus, pinned as a constant — FS-00 §3 R4's
/// determinism, over the one decoder in this tree whose output reaches both back-ends.
/// </summary>
/// <remarks>
/// <para>
/// <b>What a pin here buys that the differential tests do not.</b>
/// <c>JpegDecoderDifferentialTests</c> compares this decoder against libjpeg-turbo and admits a
/// measured difference, so it would stay green if the samples moved by a count on one platform and
/// not on another. These are equalities against numbers in the source: the same bytes in give the
/// same bytes out on every host and on both target frameworks, or they do not.
/// </para>
/// <para>
/// <b>They are asserted on Windows and on Ubuntu from one committed constant</b>, which is the
/// shape FS-07 §8 uses for a PDF's digest and for the same reason: a comparison of two runs needs
/// both runs in one place, and a constant in the source is the only artefact both platforms can
/// read. <c>pwsh -File tools/linux-gate/linux-gate.ps1 engine</c> is the other half of this test —
/// it is green there or the claim is a Windows claim.
/// </para>
/// <para>
/// <b>Why the decoder can promise it at all.</b> There is no floating point in the pixel path: the
/// inverse DCT is a fixed-point evaluation of ITU-T T.81 §A.3.3 over a table of integer literals,
/// the colour transforms are integer, and nothing is dispatched on the CPU's features. The
/// alternative — <c>SKCodec</c>, whose libjpeg-turbo selects SIMD kernels per host — is what
/// FS-07 §6's implementation note rules out on exactly this ground.
/// </para>
/// <para>
/// <b>Regenerating a pin is a decision, not a chore.</b> A digest that moved means the decoded
/// pixels moved, which is a change to what every consumer of FS-07 §6 row 2 and §11 renders.
/// Re-derive one only after the differential suite says the new pixels are still within a count of
/// libjpeg's, and say in the commit which rule changed.
/// </para>
/// </remarks>
public class JpegDeterminismTests
{
    /// <summary>FS-12 §11.2's registry value, so the pins are taken at the cap the product uses.</summary>
    private const long MaxPixels = 100_000_000L;

    /// <summary>
    /// SHA-256 of each case's decoded RGB plane, lower-case hex, measured on 2026-12-04 under
    /// win-x64 Debug on both target frameworks and confirmed under linux-x64 on the SDK container.
    /// </summary>
    public static TheoryData<string, int, int, string> Digests => new()
    {
        { "adobe-cmyk.jpg", 16, 16, "f7f36820b2b27b5c6358332232d50fb2178566b9f036ec1ca2fb9cce5f70d59a" },
        { "adobe-rgb-444.jpg", 16, 16, "b69f0644e3344b2e52e5ed5a77ebeb490712bc28712c67bdf9e98801cb28b605" },
        { "baseline-420-colour.jpg", 32, 32, "8726fad5423685e1ec804cfac4ac8e5b84eaf1567f356dc4b3c27dc3fe03f077" },
        { "baseline-420-flat-chroma.jpg", 32, 32, "e017f261d305e5c34f2900b5aad92e3a78a95ffec8b8aa605a2a77a1950883e5" },
        { "baseline-420-odd-size.jpg", 13, 7, "19f8a4d8d31cf4c428b0f6eefd796e96901c39947323852cc3805505f418807e" },
        { "baseline-422-colour.jpg", 16, 16, "b4b979c339d0dcd778eb98ad04a054ae81cec47276326185a15bb606cc384dea" },
        { "baseline-444-colour.jpg", 16, 16, "73ffc862df3f6c9422d7c966a4bc69bb3f41c47ba1a35d49a00fce3883f92595" },
        { "baseline-grey.jpg", 16, 16, "f78c0c8a2ab94d2a73377786f360966ab5c2d4b5b319a9d142e334bd72ea4639" },
        { "progressive-420-colour.jpg", 32, 32, "8726fad5423685e1ec804cfac4ac8e5b84eaf1567f356dc4b3c27dc3fe03f077" },
        { "progressive-grey.jpg", 16, 16, "f78c0c8a2ab94d2a73377786f360966ab5c2d4b5b319a9d142e334bd72ea4639" },
        { "restart-420-colour.jpg", 32, 32, "8726fad5423685e1ec804cfac4ac8e5b84eaf1567f356dc4b3c27dc3fe03f077" },
        { "ycck-adobe.jpg", 16, 16, "87e0e140913103b9a1fb40f4feb117ced9260c89e59a1321b7bd4e394bc68649" },
    };

    [Theory]
    [MemberData(nameof(Digests))]
    public void A_case_decodes_to_the_pinned_bytes(string name, int width, int height, string digest)
    {
        DecodedImage image = JpegDecoder.Decode(JpegPayloads.Case(name), MaxPixels);

        Assert.Equal(width, image.Width);
        Assert.Equal(height, image.Height);
        Assert.Null(image.Alpha);
        Assert.Equal(width * height * 3, image.Rgb.Length);
        Assert.Equal(digest, Hex(image.Rgb));
    }

    [Fact]
    public void The_two_hand_assembled_fixture_payloads_are_pinned_too()
    {
        // Not in the table above because they are not in the corpus directory — they live inside
        // `spec/fixtures/PDF/image-jpeg-passthrough`'s display list, which is where the PDF front
        // reads them from. Their samples are arithmetic (JpegDecoderTests pins the values); these
        // are the same claim as bytes, so that a change to the buffer's LAYOUT — a stride, an
        // interleave, a row order — is caught here even where every value stayed the same.
        Assert.Equal(
            "fa7b78cc215df21d7ce54d8c3c6637c326dab95c10fbc12263101365973f4268",
            Hex(JpegDecoder.Decode(JpegPayloads.DcOnlyGrey(), MaxPixels).Rgb));

        Assert.Equal(
            "c6265b846f58f373e5924fe848a936fa3fa2cae73ed634b5687742f2d8106f94",
            Hex(JpegDecoder.Decode(JpegPayloads.DcOnlyCmyk(), MaxPixels).Rgb));
    }

    [Fact]
    public void Three_codings_of_one_picture_decode_to_one_raster()
    {
        // The digests above already say it and this is what makes it a claim rather than a
        // coincidence a reader has to notice. baseline-420-colour, progressive-420-colour and
        // restart-420-colour are the same 32 x 32 image at quality 90 and 4:2:0, written three
        // ways in one encoder run: sequential, ten progressive scans, and sequential with a
        // restart marker after every MCU. The coefficients they carry are identical, so a decoder
        // that got any of the three right and the others wrong is one whose progressive
        // reassembly or restart handling is broken — and nothing else in this suite would separate
        // a systematically wrong progressive decode from a right one, because both would be stable
        // and both would be inside the differential tolerance's reach only by luck.
        //
        // The two greyscale cases are the same claim with one component: baseline-grey and
        // progressive-grey are one image coded two ways.
        byte[] sequential = Decode("baseline-420-colour.jpg");
        Assert.Equal(sequential, Decode("progressive-420-colour.jpg"));
        Assert.Equal(sequential, Decode("restart-420-colour.jpg"));
        Assert.Equal(Decode("baseline-grey.jpg"), Decode("progressive-grey.jpg"));

        // The control: two cases that are NOT one picture do not pass this test by everything
        // decoding to the same thing.
        Assert.NotEqual(sequential, Decode("baseline-420-flat-chroma.jpg"));
    }

    [Fact]
    public void Decoding_the_same_bytes_twice_gives_the_same_buffer()
    {
        // The cheap half of R4 and the one a pin cannot make: a decoder holding state across calls
        // — a cached table, a reused coefficient array, a predictor left set — would give one
        // answer to the first caller and another to the second, and every digest above would still
        // be whichever one ran first.
        foreach (string name in JpegPayloads.CaseNames())
        {
            byte[] bytes = JpegPayloads.Case(name);
            Assert.Equal(
                JpegDecoder.Decode(bytes, MaxPixels).Rgb,
                JpegDecoder.Decode(bytes, MaxPixels).Rgb);
        }
    }

    [Fact]
    public void Every_committed_case_has_a_pin()
    {
        // Read off disk, so a thirteenth case cannot arrive unpinned.
        string[] pinned = [.. Digests.Select(row => (string)row[0]!).Order(StringComparer.Ordinal)];

        Assert.Equal(JpegPayloads.CaseNames().Order(StringComparer.Ordinal), pinned);
    }

    /// <summary>One case's decoded colour plane.</summary>
    /// <param name="name">The file name under <c>spec/jpeg-cases/</c>.</param>
    /// <returns>The samples.</returns>
    private static byte[] Decode(string name) => JpegDecoder.Decode(JpegPayloads.Case(name), MaxPixels).Rgb;

    /// <summary>The lower-case hexadecimal SHA-256 of a buffer.</summary>
    /// <param name="bytes">The buffer.</param>
    /// <returns>Sixty-four hex characters.</returns>
    private static string Hex(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLower(CultureInfo.InvariantCulture);
}
