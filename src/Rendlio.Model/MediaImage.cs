namespace Rendlio.Model;

/// <summary>
/// One <c>xl/media/*</c> part FS-01 §2.1's images module admitted: a payload FS-08 §3's IR takes —
/// the part's own JPEG or PNG, or the PNG a BMP, GIF or TIFF was transcoded to — with its bounds; or,
/// since RE-1254, the SVG part FS-01 §2.1.1 translates to IR paths.
/// </summary>
/// <param name="PartName">
/// The OPC part name the bytes came from — <c>xl/media/image1.png</c>, or <c>xl/media/image1.bmp</c>
/// for a transcoded raster — which is the key <see cref="WorkbookModel.Media"/> holds it under and
/// the name a <see cref="DrawingFrame.ImagePartName"/> or a <see cref="DrawingFrame.SvgPartName"/> resolves
/// to.
/// </param>
/// <param name="Codec">
/// <c>"jpeg"</c> or <c>"png"</c> — exactly the two payloads the IR admits, in the spelling
/// <c>Rendlio.Ir.IrImage.Codec</c> takes, so a back-end copies it rather than translating it; §2.1's
/// transcode half produces a PNG — or <c>"svg"</c> for §2.1.1's SVG part, which never reaches the IR's
/// image table: layer 7 translates it to path ops, and an <c>image</c> op is only ever drawn over one
/// of the other two. No other token is written.
/// </param>
/// <param name="Bytes">
/// For a pass-through part, the part's bytes <b>verbatim</b>: nothing is decoded, re-encoded,
/// stripped or re-ordered between the container and here. That is what "pass-through" means in §2.1
/// and it is what makes the payload's SHA-256 a property of the input file rather than of this
/// engine. For a transcoded raster, the PNG <c>Rendlio.Ir.PngEncoder</c> wrote from the decoded
/// samples — stored deflate, no ancillary chunk, so its SHA-256 is a function of the input's pixels
/// alone (FS-00 §3 R4) and the same on every machine.
/// </param>
/// <param name="Width">
/// Pixel width, from the PNG <c>IHDR</c> or the JPEG <c>SOFn</c>, or for a transcode the decoded
/// raster's, which is the header's; never zero for any of those. Zero for an <c>svg</c> payload, which
/// has no pixels: its geometry is FS-01 §2.1.1's <c>viewBox</c> mapped onto the anchor rectangle, and
/// the translator owns it.
/// </param>
/// <param name="Height">Pixel height, read the same way; zero for an <c>svg</c> payload, likewise.</param>
/// <param name="HasAlpha">
/// Whether the payload carries transparency — PNG colour type 4 or 6, or a <c>tRNS</c> chunk; for a
/// transcode, whether the decoder returned an alpha plane, which it does only when some pixel is not
/// opaque. Always <see langword="false"/> for a JPEG, which has no alpha channel in any process
/// ITU-T T.81 defines, and for an <c>svg</c> payload, whose opacities are per element and are resolved into
/// each path op's colour by the translator.
/// </param>
/// <remarks>
/// <para>
/// <b>A pass-through payload is header-derived and never decoded.</b> <paramref name="Width"/>,
/// <paramref name="Height"/> and <paramref name="HasAlpha"/> come from
/// <c>Rendlio.Ir.ImageHeader.TryRead</c>, which stops at the first <c>IDAT</c> or at <c>SOS</c>; no
/// pixel of such an image has been decompressed by the time one of these exists. FS-12 §11.2
/// requires exactly that — the bounds are what the pixel cap is checked against, so reading them may
/// not cost what the cap is there to bound — and FS-12 §11 item 3 is what happens later: the
/// back-end that decodes these bytes registers <c>Width × Height × 4</c> with the governor before it
/// allocates. A <b>transcoded</b> payload was decoded once already, behind the same guard and under
/// its own registration, which the images module released once these bytes existed (RE-1253); the
/// back-end decodes the PNG again and registers for that decode as it does for any other.
/// </para>
/// <para>
/// <b>No anchor, no frame, no sheet.</b> A media part is not a picture: one part can be anchored by
/// several <see cref="DrawingFrame"/>s and by none. Where a picture sits is the frame's
/// (<see cref="DrawingFrame.Anchor"/>), and the frame reaches its bytes through
/// <see cref="DrawingFrame.ImagePartName"/> — so this record carries what the <em>payload</em> is
/// and the frame carries where it goes.
/// </para>
/// <para>
/// <b><paramref name="Bytes"/> is a <see cref="ReadOnlyMemory{T}"/> and not a <c>byte[]</c></b>,
/// which is where this record parts company with <c>Rendlio.Ir.IrImage.Bytes</c>. §4.1 writes every
/// collection member of this model as a read-only shape and means it: an array handed to a
/// consumer is a model that consumer can rewrite, and a payload is the one member where rewriting
/// it silently changes what a back-end draws. <c>Rendlio.Ir</c> is a different assembly with a
/// different contract — its image table is built by this engine on the way out — and
/// <c>Rendlio.Model.Tests.ModelRecordTests</c> is what holds this side to its own.
/// </para>
/// <para>
/// It costs a consumer nothing: <see cref="ReadOnlyMemory{T}.Span"/> is what a codec and a hash
/// both want, and <c>Rendlio.Ir.ImageHeader.TryRead</c> already takes one. What it does not buy is
/// value equality — the compiler-generated <c>Equals</c> compares the segment, so two
/// <see cref="MediaImage"/> over byte-identical payloads in different buffers are unequal, exactly
/// as they would be over two arrays.
/// </para>
/// </remarks>
public sealed record MediaImage(
    string PartName,
    string Codec,
    ReadOnlyMemory<byte> Bytes,
    int Width,
    int Height,
    bool HasAlpha)
{
    /// <summary>
    /// How many pixels the part says go into an inch, across and down, or <see langword="null"/> when it says
    /// nothing: the part's own statement, also where <see cref="Bytes"/> are a transcode that repeats it nowhere.
    /// </summary>
    public (double X, double Y)? DotsPerInch { get; init; }
}
