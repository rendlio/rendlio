namespace Rendlio.Model;

/// <summary>
/// One <c>xl/media/*</c> part FS-01 §2.1's images module admitted: a payload FS-08 §3's IR takes
/// verbatim, with the bounds its own header declares.
/// </summary>
/// <param name="PartName">
/// The OPC part name the bytes came from — <c>xl/media/image1.png</c> — which is the key
/// <see cref="WorkbookModel.Media"/> holds it under and the name a
/// <see cref="DrawingFrame.ImagePartName"/> resolves to.
/// </param>
/// <param name="Codec">
/// <c>"jpeg"</c> or <c>"png"</c>, and never another token: §2.1's pass-through half is exactly the
/// two payloads the IR admits, and a part outside it is not admitted at all. The same spelling
/// <c>Rendlio.Ir.IrImage.Codec</c> takes, so a back-end copies it rather than translating it.
/// </param>
/// <param name="Bytes">
/// The part's bytes, <b>verbatim</b>: nothing is decoded, re-encoded, stripped or re-ordered
/// between the container and here. That is what "pass-through" means in §2.1 and it is what makes
/// the payload's SHA-256 a property of the input file rather than of this engine.
/// </param>
/// <param name="Width">Pixel width, from the PNG <c>IHDR</c> or the JPEG <c>SOFn</c>; never zero.</param>
/// <param name="Height">Pixel height, read the same way; never zero.</param>
/// <param name="HasAlpha">
/// Whether the payload carries transparency — PNG colour type 4 or 6, or a <c>tRNS</c> chunk.
/// Always <see langword="false"/> for a JPEG, which has no alpha channel in any process ITU-T T.81
/// defines.
/// </param>
/// <remarks>
/// <para>
/// <b>Header-derived, never decoded.</b> <paramref name="Width"/>, <paramref name="Height"/> and
/// <paramref name="HasAlpha"/> come from <c>Rendlio.Ir.ImageHeader.TryRead</c>, which stops at the
/// first <c>IDAT</c> or at <c>SOS</c>; no pixel of this image has been decompressed by the time one
/// of these exists. FS-12 §11.2 requires exactly that — the bounds are what the pixel cap is
/// checked against, so reading them may not cost what the cap is there to bound — and FS-12 §11
/// item 3 is what happens later: the back-end that decodes these bytes registers
/// <c>Width × Height × 4</c> with the governor before it allocates. Nothing is registered here,
/// because nothing is allocated here beyond the encoded part itself.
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
    bool HasAlpha);
