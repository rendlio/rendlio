using SkiaSharp;

namespace Rendlio.Render.Png;

/// <summary>
/// FS-07 §10.3: the settings one rasterised page is encoded with, and the encode itself.
/// </summary>
/// <remarks>
/// <para>
/// <b>The settings are constants here because a default that happens to match is not a setting.</b>
/// §10.3 pins zlib level 6 and all standard filters, and on SkiaSharp 3.119.0
/// <c>SKPngEncoderOptions.Default</c> is <em>already</em> <c>(AllFilters, 6)</c> — measured, not
/// assumed: a page encoded with <see cref="Options"/> and the same page encoded with
/// <c>SKPngEncoderOptions.Default</c> are byte-identical today. So passing nothing would produce
/// exactly these bytes and would look, from the output, like compliance. It would also follow
/// SkiaSharp's default wherever a future version moved it, silently and in a package bump. Naming
/// the two values here is what makes that move a red test instead of a new set of goldens:
/// <c>Fs07PngEncodingTests</c> asserts the constants against §10.3's words, and separately asserts
/// that each of them is load-bearing on the fixture's own pixels.
/// </para>
/// <para>
/// <b>The third clause of §10.3 — no <c>tEXt</c>, no <c>tIME</c>, no timestamp chunk — is verified
/// rather than configured</b>, because <see cref="SKPngEncoderOptions"/> has no switch for either
/// and Skia's encoder writes neither. It is still the clause most worth a test: a `tIME` chunk is a
/// clock read (FS-00 §3 R4, and RENDLIO002 in every project the analyzer can see — but not inside a
/// native library), and a `tEXt` chunk is where a producer string would land. Both are asserted by
/// walking the encoded chunk list, never by searching the bytes for a four-letter string, which
/// occurs inside compressed `IDAT` data by chance.
/// </para>
/// <para>
/// <b>OPEN-2 is deliberately left open, and this is the documented fallback in force.</b> §10.3
/// pins the encoder options and says nothing about how colour is signalled, so nothing here selects
/// between a <c>sRGB</c> chunk and an embedded <c>iCCP</c> profile: the surface carries §10.2's sRGB
/// <see cref="SKColorSpace"/> and the encoder writes whatever it writes for one. On SkiaSharp
/// 3.119.0 that is measured to be a 1-byte <c>sRGB</c> chunk with rendering intent 0, alongside an
/// <c>sBIT</c> chunk and no <c>iCCP</c> — and <b>that measurement does not close the row</b>. FS-07's
/// OPEN-2 says so in its own words: the row is closed by rendering the two variants in Chrome,
/// Firefox, Windows Photos and macOS Preview and picking one, not by reading back what the encoder
/// happened to emit. What this front owes meanwhile is that the choice is visible: the chunk that
/// ends up in the bytes is asserted, so a SkiaSharp bump that starts writing an `iCCP` profile
/// instead fails loudly rather than changing every consumer's colour management in a lock-file diff.
/// </para>
/// <para>
/// <b>Byte-stability is verified, not asserted.</b> §10.3 claims it follows from the pinned
/// SkiaSharp version and points at §8's double-run and cross-OS comparisons for the evidence, so
/// that is where it is taken: <c>Fs07PngEncodingTests</c> encodes each fixture page twice and pins
/// its SHA-256 to a constant that the Windows run and the Ubuntu run both assert against — the
/// pattern <c>spec/fixtures/TXT/subset-determinism</c> established and whose README explains why one
/// constant read on two platforms is the cross-compare and two self-regenerated expectations are not.
/// </para>
/// <para>
/// <b>This front still writes no file.</b> FS-07 §10 and FS-12 §10 make <c>Rendlio.Engine</c>'s
/// <c>PartialOutputScope</c> the single write site, so <see cref="Encode"/> hands back bytes and
/// naming them is §10.4's (<see cref="PngNamePattern"/>).
/// </para>
/// </remarks>
public static class PngEncoding
{
    /// <summary>
    /// FS-07 §10.3's zlib compression level: <b>6</b>.
    /// </summary>
    /// <remarks>
    /// Load-bearing and measured as such — <c>spec/fixtures/PNG/deterministic-encode</c>'s first
    /// page encodes to different bytes at levels 1, 5, 7 and 9 — even though the value currently
    /// equals <c>SKPngEncoderOptions.Default.ZLibLevel</c>. See the type's remarks for why that
    /// equality is the reason to write it down rather than a reason not to.
    /// </remarks>
    public const int ZlibLevel = 6;

    /// <summary>
    /// FS-07 §10.3's filter set: all standard PNG filters, left to the encoder to choose per row.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>AllFilters</c> is <c>None | Sub | Up | Avg | Paeth</c> — the five filter types PNG defines
    /// — and enabling all five is what lets libpng pick per scanline. It is not "no filtering":
    /// <see cref="SKPngEncoderFilterFlags.None"/> is the flag that admits <em>only</em> filter type
    /// 0, and on the fixture's first page it produces a different, and in fact smaller, file — as do
    /// <c>Sub</c>, <c>Up</c>, <c>Avg</c> and <c>Paeth</c> alone. Those five are the mutations that
    /// prove this constant is not decorative.
    /// </para>
    /// <para>
    /// <see cref="SKPngEncoderFilterFlags.NoFilters"/> — SkiaSharp's name for the empty flag set —
    /// is <b>not</b> that mutation and must not be used as one: it produces byte-identical output to
    /// <c>AllFilters</c>, so a test written against it would pass whatever this constant said.
    /// </para>
    /// </remarks>
    public const SKPngEncoderFilterFlags Filters = SKPngEncoderFilterFlags.AllFilters;

    /// <summary>
    /// FS-07 §10.3's encoder options: <see cref="Filters"/> at <see cref="ZlibLevel"/>.
    /// </summary>
    /// <value>A fresh options value on every read.</value>
    /// <remarks>
    /// A property rather than a field because <see cref="SKPngEncoderOptions"/> is a mutable struct:
    /// a <c>static readonly</c> field would hand every caller its own copy anyway, and a caller that
    /// set <c>ZLibLevel</c> on what it thought was the shared value would be writing to a temporary.
    /// Composing it here instead means there is one place §10.3 is spelled.
    /// </remarks>
    public static SKPngEncoderOptions Options => new(Filters, ZlibLevel);

    /// <summary>
    /// Encodes one rasterised page to PNG bytes with FS-07 §10.3's settings.
    /// </summary>
    /// <param name="surface">
    /// A surface from <see cref="PngRasteriser.RasterisePage(Rendlio.Ir.IrPage, int)"/>. It is read, not consumed: the
    /// caller still owns it and still disposes it.
    /// </param>
    /// <returns>
    /// The encoded PNG. <b>Bytes, not a file</b> — FS-07 §10 and FS-12 §10 put the single write site
    /// in <c>Rendlio.Engine</c>, and the name the bytes are written under is FS-07 §10.4's.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="surface"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The surface's pixels could not be read directly, or Skia refused the encode.
    /// </exception>
    public static byte[] Encode(SKSurface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);

        // PeekPixels rather than Snapshot: the options overload of Encode is SKPixmap's alone —
        // SKImage.Encode takes a format and a quality and would silently take Skia's defaults for
        // both of §10.3's settings — and peeking borrows the surface's own memory rather than
        // copying it, so what is encoded is the surface this front produced and not a re-description
        // of it.
        using SKPixmap pixels = surface.PeekPixels()
            ?? throw new InvalidOperationException(
                "The surface's pixels cannot be read directly, so it is not the raster surface "
                + "FS-07 §10.2 describes and there is nothing here for §10.3 to encode.");

        using SKData encoded = pixels.Encode(Options)
            ?? throw new InvalidOperationException(
                "Skia refused to encode a "
                + pixels.Width.ToString(System.Globalization.CultureInfo.InvariantCulture) + "x"
                + pixels.Height.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " px surface as PNG at FS-07 §10.3's settings (zlib level "
                + ZlibLevel.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + ", " + Filters + ").");

        return encoded.ToArray();
    }
}
