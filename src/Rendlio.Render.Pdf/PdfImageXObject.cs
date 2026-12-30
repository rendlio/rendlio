using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf;

/// <summary>
/// Why FS-07 §6's table could not be applied to one <c>images[]</c> entry, so the documented
/// fallback was taken instead: the image is not drawn, the occurrence is <c>unsupported</c> for
/// <c>F-PDF-images</c> and W7006 names the image and this cause.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every member is a cause a well-formed workbook can produce</b>, which is why each is a
/// documented fallback rather than a refusal: FS-00 §10 does not let unsupported content stop a
/// page, so the space the image would have covered is left exactly as the ops beneath it painted
/// it and the loss is stated in the report.
/// </para>
/// <para>
/// <b>The three JPEG members were one gap seen from three sides, and two thirds of it has
/// closed.</b> FS-07 OPEN-26 said §6 row 2 could not be performed because nothing in this tree
/// decoded JPEG <em>pixels</em>. <see cref="JpegDecoder"/> now does, so a four-component frame is
/// <b>drawn</b> — decoded, converted to RGB, deflated, W7003 — and
/// <see cref="PdfImageFallback.JpegComponents"/> has narrowed to the counts §6 has no row for at
/// all. What still takes a fallback is what that decoder does not implement and
/// <c>DCTDecode</c> will not carry either: a sample precision other than 8 bits
/// (<see cref="PdfImageFallback.JpegPrecision"/>) and the arithmetic, lossless and hierarchical
/// processes (<see cref="PdfImageFallback.JpegProcess"/>). OPEN-26 is narrowed to those two.
/// </para>
/// </remarks>
public enum PdfImageFallback
{
    /// <summary>
    /// Not a fallback: FS-07 §6's table applied and the image is drawn. Value zero so that a
    /// <c>default</c> <see cref="PdfImageOutcome"/> claims no failure.
    /// </summary>
    None = 0,

    /// <summary>
    /// <see cref="ImageHeader.TryRead"/> recognised neither a PNG signature nor a JPEG <c>SOI</c>
    /// with a well-formed header behind it — including the empty payload, which carries no header
    /// at all, and a BMP, GIF or TIFF, which that reader recognises for FS-01 §2.1's guard and which
    /// no row of FS-07 §6's table draws.
    /// </summary>
    UnreadableHeader,

    /// <summary>
    /// <see cref="IrImage.Codec"/> and the bytes disagree: the token says one of FS-08 §3's two
    /// codecs and the header reads the other. No row of §6's table applies to a payload whose
    /// declared kind is not its kind, and picking one of the two answers would be a guess.
    /// </summary>
    CodecDisagreesWithBytes,

    /// <summary>
    /// A JPEG frame whose component count is not 1 (greyscale, row 1), 3 (YCbCr or RGB, row 1) or
    /// 4 (CMYK or YCCK, row 2) — so no row of §6's table describes it and no colour model this FS
    /// names says which channel is which.
    /// </summary>
    /// <remarks>
    /// Narrower than it was: four components took this fallback while OPEN-26 was open, and now
    /// takes row 2. What is left is a count T.81's frame header admits and no colour model
    /// explains — two, or five and above — where drawing any answer would be a guess about the
    /// channels.
    /// </remarks>
    JpegComponents,

    /// <summary>
    /// A JPEG frame whose sample precision is not 8 bits — the 12-bit extended and progressive
    /// processes and the 2-to-16-bit lossless one, which <c>DCTDecode</c> does not carry and
    /// <see cref="JpegDecoder"/> does not implement.
    /// </summary>
    JpegPrecision,

    /// <summary>
    /// A JPEG frame whose coding process <c>DCTDecode</c> does not admit: arithmetic-coded,
    /// lossless, hierarchical, or a <c>SOFn</c> <see cref="ImageHeader"/> could not name.
    /// </summary>
    JpegProcess,

    /// <summary>
    /// A payload whose header reads and whose decoder refuses it: a PNG
    /// <see cref="PngDecoder.Decode"/> refused — malformed structure, an undefined
    /// colour-type/bit-depth pair, a filter byte above 4, image data that is not a decodable zlib
    /// stream — or a JPEG <see cref="JpegDecoder.Decode"/> refused, on row 1 as on row 2: a scan
    /// that is truncated or breaks its own coding rules, a table no segment defined, sampling
    /// factors that decoder does not implement. Either, too, for more pixels than
    /// <see cref="PdfImageXObject.MaxPixels"/> admits.
    /// </summary>
    /// <remarks>
    /// Row 1 joined row 2 here when it began to decode what it copies: a JPEG whose frame header
    /// parses over a scan that does not decode used to reach the file verbatim, as a stream a
    /// viewer cannot read, while §11's raster refused the same bytes. One decoder now answers for
    /// both back-ends.
    /// </remarks>
    Undecodable,

    /// <summary>
    /// A payload whose header — a PNG's <c>IHDR</c>, a JPEG's <c>SOFn</c> — and whose decoded
    /// raster disagree about the dimensions. Unreachable while both readings come from the same
    /// header; it is checked because the two readers are separate types and the sample count of
    /// the XObject's <c>/Width</c> and <c>/Height</c> has to be the sample count of the image
    /// the decoder read.
    /// </summary>
    DimensionsDisagree,
}

/// <summary>
/// What FS-07 §6's table decided for one <c>images[]</c> entry — the half of the decision that
/// reaches a <see cref="Rendlio.Report.ReportBuilder"/> rather than the file.
/// </summary>
/// <remarks>
/// Off <see cref="IPdfEmitter"/>, and for <c>PdfNotdefPlaceholders</c>' reason: FS-07 §1 states
/// that interface member by member and nothing on it reaches a report, so the emitter decides at
/// the moment of decision, keeps the outcome, and <see cref="PdfImageReport.Record"/> — called by
/// whoever drove the playback — turns it into entries.
/// </remarks>
/// <param name="ImageId">The <see cref="IrImage.Id"/> this outcome is about.</param>
/// <param name="Fallback">
/// Why the image was not drawn, or <see cref="PdfImageFallback.None"/> when §6's table applied.
/// </param>
/// <param name="TranscodedFrom">
/// W7003's <c>{from}</c> — the form the payload was in — or <see langword="null"/> when nothing
/// was lost. See <see cref="PdfImageXObject.Png16"/>.
/// </param>
/// <param name="TranscodedTo">W7003's <c>{to}</c>, or <see langword="null"/> beside a null <paramref name="TranscodedFrom"/>.</param>
public readonly record struct PdfImageOutcome(
    int ImageId,
    PdfImageFallback Fallback,
    string? TranscodedFrom,
    string? TranscodedTo)
{
    /// <summary>Whether FS-07 §6's table applied and an XObject was written.</summary>
    public bool Drawn => Fallback == PdfImageFallback.None;
}

/// <summary>
/// FS-07 §6's table as one decision: what an <c>images[]</c> payload becomes in the file, and what
/// the report owes when it becomes nothing.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the decision is a type and not four branches inside the emitter.</b> §6's table is read
/// twice — once to build the XObject and once to write the report — and the second reading has to
/// be the first one's answer rather than a re-derivation of it, which is the same argument §5's
/// <see cref="PdfExtGStateTable"/> makes for collecting the alpha table before any stream is
/// written. It also keeps the table testable without a PdfSharp document: everything below names
/// no PdfSharp type, so the rows can be asserted over bytes.
/// </para>
/// <para>
/// <b>The decode is <c>Rendlio.Ir</c>'s, and §6's implementation note is why.</b>
/// <see cref="PngDecoder"/>, <see cref="JpegDecoder"/> and <see cref="ImageHeader"/> sit below both
/// back-ends so that the samples this front deflates into a <c>FlateDecode</c> stream and the
/// samples §11's raster draws are one decode read twice rather than two decodes that have to stay
/// equal — and so that a payload one back-end cannot read is one the other cannot read either.
/// Nothing here decodes a pixel of its own.
/// </para>
/// <para>
/// <b>Row 1 copies bytes and row 3 and 4 compress them, and neither re-encodes.</b> A JPEG that
/// <c>DCTDecode</c> admits and <see cref="JpegDecoder"/> reads reaches the file exactly as it
/// arrived — §6 row 1's "bytes copied verbatim — no recompression", the decode's samples
/// discarded — with its <c>APPn</c> segments riding along, because
/// <c>DCTDecode</c> is the JPEG decoder and skips them. ISO 32000-1 §7.4.8 makes that filter's
/// input "a JPEG baseline or progressive DCT" stream, so a <c>SOF2</c> frame is a passthrough and
/// not a transcode: naming progressive here rather than leaving it to a reader is deliberate,
/// because "baseline" is the word §6 row 1 uses for the <em>colour</em> cases and a progressive
/// frame is inside the filter either way.
/// </para>
/// <para>
/// <b>What is deliberately absent from every XObject this builds:</b> no <c>/Interpolate</c>, no
/// <c>/Alternates</c>, no <c>/OPI</c>, no <c>JPXDecode</c>, no <c>/Decode</c> array. ISO 19005-2
/// §6.2.4 forbids the last two outright in a PDF/A-2b file and §6.2.8 restricts the others; FS-07
/// §7 row 8's discipline is that the emitter has no code path for what it may not write, so none
/// of them is written on either profile rather than switched off on one. The <c>Device</c> colour
/// spaces are permitted because the document carries the sRGB OutputIntent §7 row 3 writes into
/// <b>both</b> profiles — ISO 19005-2 §6.2.4.3 is the clause, and it is the same clause every
/// <c>rg</c> operand in a content stream already depends on.
/// </para>
/// <para>
/// <b>Greyscale PNG is written as <c>DeviceRGB</c>, and the cost is size rather than fidelity.</b>
/// <see cref="DecodedImage"/> carries three bytes per pixel whatever the source colour type was —
/// the shape FS-07 §6's implementation note settled, because §11's raster sink wants one plane —
/// so a greyscale PNG reaches the file three times larger than a <c>DeviceGray</c> stream would
/// make it. Every sample is the one the decoder produced, so no pixel differs; a
/// <c>DeviceGray</c> path would be an optimisation over a second reading of the same decode and
/// belongs with whoever measures that it is worth one, not here.
/// </para>
/// </remarks>
internal sealed class PdfImageXObject
{
    /// <summary>
    /// W7003's <c>{from}</c> for §6 row 3's reduction — the only transcode this front performs
    /// that loses anything.
    /// </summary>
    /// <remarks>
    /// Spelled as a token rather than as prose ("16-bit PNG") because the compat report is a
    /// machine-readable artefact (FS-09 §1) and a consumer diffing two runs reads
    /// <c>png16 → png8</c> without having to parse English. The sentence around it is FS-07's, from
    /// <see cref="PdfWarnings.Messages"/>, and is not this file's to vary.
    /// </remarks>
    internal const string Png16 = "png16";

    /// <summary>W7003's <c>{to}</c> for §6 row 3's reduction.</summary>
    internal const string Png8 = "png8";

    /// <summary>
    /// W7003's <c>{from}</c> for §6 row 2 — the four-component JPEG the row decodes rather than
    /// passes through.
    /// </summary>
    /// <remarks>
    /// <c>jpeg-cmyk</c> covers YCCK as well as CMYK, and deliberately: the two differ in how the
    /// frame stores its four planes and not in what they are, <see cref="JpegDecoder"/> hands back
    /// RGB for both, and W7003's subject is what the file gained and lost rather than which
    /// transform the encoder chose. A consumer that needs the distinction reads the source bytes,
    /// where it is one flag of one segment.
    /// </remarks>
    internal const string JpegCmyk = "jpeg-cmyk";

    /// <summary>W7003's <c>{to}</c> for §6 row 2: the deflated <c>DeviceRGB</c> samples.</summary>
    internal const string Rgb = "rgb";

    /// <summary>ISO 32000-1 §8.9.5.1's <c>/BitsPerComponent</c> for every image this front writes.</summary>
    /// <remarks>
    /// Eight for both routes, and for two different reasons. §6 rows 3 and 4 hand over
    /// <see cref="DecodedImage"/>, whose samples are 8-bit by its own contract; §6 row 1 passes a
    /// JPEG through, and <see cref="For"/> admits only an 8-bit frame — a 12-bit one takes
    /// <see cref="PdfImageFallback.JpegPrecision"/>, so the entry never has to describe a
    /// precision this front did not check.
    /// </remarks>
    internal const int BitsPerComponent = 8;

    /// <summary>
    /// The most pixels a decode may materialise here when no run said otherwise: FS-12 §11.2's
    /// <c>RENDLIO_MAX_IMAGE_PIXELS</c> default.
    /// </summary>
    /// <remarks>
    /// FS-12 §11.2's guard runs in the parse stage and reaches this front's input long before an
    /// emitter does. That record lives in <c>Rendlio.Ooxml</c>, which FS-07 §1 forbids this assembly to
    /// reference, so a conversion hands its own number to <see cref="PdfSharpEmitter.MaxImagePixels"/>
    /// and this is what a display list that came another way — a hand-authored <c>input.ir.json</c>, a
    /// second producer — is held to.
    /// </remarks>
    internal const long MaxPixels = 100_000_000L;

    /// <summary>FS-08 §3's <c>codec</c> token for a JPEG payload.</summary>
    private const string JpegToken = "jpeg";

    /// <summary>FS-08 §3's <c>codec</c> token for a PNG payload.</summary>
    private const string PngToken = "png";

    private PdfImageXObject(
        int imageId,
        PdfImageFallback fallback,
        int widthPx,
        int heightPx,
        string colourSpace,
        string filter,
        byte[] data,
        byte[]? softMask,
        string? transcodedFrom,
        string? transcodedTo)
    {
        ImageId = imageId;
        Fallback = fallback;
        WidthPx = widthPx;
        HeightPx = heightPx;
        ColourSpace = colourSpace;
        Filter = filter;
        Data = data;
        SoftMask = softMask;
        TranscodedFrom = transcodedFrom;
        TranscodedTo = transcodedTo;
    }

    /// <summary>The <see cref="IrImage.Id"/> this decision is about.</summary>
    internal int ImageId { get; }

    /// <summary>Why the image is not drawn, or <see cref="PdfImageFallback.None"/> when it is.</summary>
    internal PdfImageFallback Fallback { get; }

    /// <summary>Whether FS-07 §6's table applied, so an XObject is written and an op can draw it.</summary>
    internal bool Drawn => Fallback == PdfImageFallback.None;

    /// <summary>The XObject's <c>/Width</c>, in samples. Zero when nothing is drawn.</summary>
    internal int WidthPx { get; }

    /// <summary>The XObject's <c>/Height</c>, in samples. Zero when nothing is drawn.</summary>
    internal int HeightPx { get; }

    /// <summary>
    /// The XObject's <c>/ColorSpace</c> without its leading solidus — <c>DeviceGray</c> or
    /// <c>DeviceRGB</c>, both device spaces the document's sRGB OutputIntent makes
    /// device-independent (ISO 19005-2 §6.2.4.3).
    /// </summary>
    internal string ColourSpace { get; }

    /// <summary>The XObject's <c>/Filter</c> without its leading solidus — <c>DCTDecode</c> or <c>FlateDecode</c>.</summary>
    internal string Filter { get; }

    /// <summary>
    /// The bytes the stream carries, already in the form <see cref="Filter"/> declares: the source
    /// JPEG verbatim, or the decoded samples compressed by FS-07 §8.4's Flate. Empty when nothing
    /// is drawn.
    /// </summary>
    internal byte[] Data { get; }

    /// <summary>
    /// The <c>/SMask</c> stream's bytes — the alpha plane, deflated — or <see langword="null"/>
    /// when the image has no alpha channel to write (FS-07 §6 rows 3 and 4 are exactly this
    /// distinction).
    /// </summary>
    internal byte[]? SoftMask { get; }

    /// <summary>W7003's <c>{from}</c>, or <see langword="null"/> when nothing was transcoded.</summary>
    internal string? TranscodedFrom { get; }

    /// <summary>W7003's <c>{to}</c>, or <see langword="null"/>.</summary>
    internal string? TranscodedTo { get; }

    /// <summary>
    /// The resource name FS-07 §4's <c>Image</c> row writes — <c>Im</c> followed by the IR id, so a
    /// page's <c>/XObject</c> key and the <c>Do</c> operand in its stream are one string.
    /// </summary>
    /// <remarks>
    /// Keyed on <see cref="IrImage.Id"/> and not on a per-page counter: FS-08 §3 makes the ids
    /// dense and assigned in first-use order, so the name is a function of the document alone and
    /// the same image drawn on two pages is <c>/Im3</c> on both. A per-page index would make a
    /// page's bytes depend on which images the pages before it happened to draw.
    /// </remarks>
    internal string ResourceName => "Im" + ImageId.ToString(CultureInfo.InvariantCulture);

    /// <summary>What <see cref="PdfImageReport.Record"/> reads: the decision, without the bytes.</summary>
    internal PdfImageOutcome Outcome => new(ImageId, Fallback, TranscodedFrom, TranscodedTo);

    /// <summary>
    /// Applies FS-07 §6's table to one payload, deciding what it becomes in the file and what the
    /// report owes for it.
    /// </summary>
    /// <param name="payload">The <c>images[]</c> entry, as FS-07 §1's <c>RegisterImage</c> was handed it.</param>
    /// <param name="flate">FS-07 §8.4's compressor, for the rows that deflate samples.</param>
    /// <param name="maxPixels">The most pixels a decode may materialise.</param>
    /// <param name="trackNativeBytes">
    /// FS-12 §11 item 3's registration, called with what the decode holds before it allocates and with
    /// the negative once its samples are compressed or refused; <see langword="null"/> for none.
    /// </param>
    /// <returns>The decision.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> or <paramref name="flate"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// <b>It never throws for content.</b> Every way a payload can fail to become an XObject is a
    /// <see cref="PdfImageFallback"/> member, because FS-00 §10 makes unsupported content a report
    /// entry rather than a refusal to emit and FS-12 §2's threat model puts these bytes inside an
    /// attacker's workbook. The two exceptions above are null arguments, which are engine defects. What
    /// <paramref name="trackNativeBytes"/> throws is the run's memory limit, and travels on.
    /// </remarks>
    internal static PdfImageXObject For(
        IrImage payload,
        IFlate flate,
        long maxPixels = MaxPixels,
        Action<long>? trackNativeBytes = null)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(flate);

        // Header first, and off the bytes rather than off the token: FS-07 §1's consequence 2 is
        // that "pixel dimensions and the presence of an alpha channel are inside the encoded bytes,
        // and §6 makes reading them the emitter's job". An empty payload fails here, having no
        // header to read, which is why there is no separate length test. So does a payload whose
        // bytes are one of the three rasters FS-01 §2.1 transcodes (RE-1253): the reader recognises
        // a BMP, a GIF and a TIFF for that section's guard, and none of them is a header this
        // emitter has a row for — the same answer such bytes got before the reader knew them.
        if (!ImageHeader.TryRead(payload.Bytes, out ImageHeader header)
            || header.Codec is not (ImageCodec.Png or ImageCodec.Jpeg))
        {
            return NotDrawn(payload.Id, PdfImageFallback.UnreadableHeader);
        }

        // FS-08 §3 declares the codec and IrValidator holds the token to jpeg or png, so the two
        // readings should agree and this front does not choose between them when they do not. §6's
        // rows are keyed on what the payload IS; a file whose token says png and whose bytes are a
        // JPEG is a document whose producer is wrong about it, and drawing either answer would be
        // the guess CONTRIBUTING.md's first hard rule forbids.
        if (!CodecAgrees(payload.Codec, header.Codec))
        {
            return NotDrawn(payload.Id, PdfImageFallback.CodecDisagreesWithBytes);
        }

        // An image over the cap is refused by the decoder before it allocates, so it holds nothing. The
        // cap for the decoder is the header's own size, so a frame larger than the one registered is refused too.
        long pixels = (long)header.Width * header.Height;
        long held = pixels > maxPixels ? 0L : IsCopied(header) ? header.PeakVerifyBytes : header.PeakDecodeBytes;
        maxPixels = Math.Min(maxPixels, pixels);
        if (held > 0L)
        {
            trackNativeBytes?.Invoke(held);
        }

        try
        {
            return header.Codec == ImageCodec.Jpeg
                ? Jpeg(payload, header, flate, maxPixels)
                : Png(payload, header, flate, maxPixels);
        }
        finally
        {
            if (held > 0L)
            {
                trackNativeBytes?.Invoke(-held);
            }
        }
    }

    /// <summary>FS-07 §6 rows 1 and 2: <c>DCTDecode</c> passthrough, or the decode row 2 states.</summary>
    /// <param name="payload">The payload, whose bytes row 1 copies verbatim.</param>
    /// <param name="header">What its <c>SOFn</c> said.</param>
    /// <param name="flate">FS-07 §8.4's compressor, for row 2.</param>
    /// <param name="maxPixels">The most pixels the decode may materialise.</param>
    /// <returns>The decision.</returns>
    /// <remarks>
    /// <para>
    /// The refusals are ordered by how a reader of the report would name the file: a 12-bit scan is
    /// "a 12-bit JPEG" whether or not it is also progressive, so the precision is asked before the
    /// coding process. Each is checked independently, so a frame that is two of them is reported as
    /// the first — one cause per image, because W7006 states one. The component count is asked
    /// <em>last</em> of the three, and only for the counts no row names: since row 2 landed it
    /// separates the two rows rather than deciding whether to draw.
    /// </para>
    /// <para>
    /// <b>Both rows read the whole file, and row 1 stops before the samples.</b> "Bytes copied verbatim" is
    /// about what reaches the file, not about whether anything reads them first. A frame header that
    /// parses over a scan no decoder can read would otherwise be copied into a stream a viewer
    /// refuses or paints wrong, under a report saying it was drawn — the silent loss FS-00 §7
    /// forbids, and the one §11's raster already refuses for the same bytes with W7005. So every
    /// JPEG this front draws has passed <see cref="JpegDecoder"/>, the decoder §11 and row 2 call,
    /// and one it refuses takes §6's fallback on both back-ends. <see cref="JpegDecoder.Verify"/> refuses
    /// exactly what a decode does. Row 1's output is unchanged by it:
    /// the stream is still the payload's own bytes, never the decoder's.
    /// </para>
    /// </remarks>
    private static PdfImageXObject Jpeg(IrImage payload, ImageHeader header, IFlate flate, long maxPixels)
    {
        if (header.JpegPrecision != BitsPerComponent)
        {
            return NotDrawn(payload.Id, PdfImageFallback.JpegPrecision);
        }

        if (header.JpegProcess is not (JpegProcess.Baseline or JpegProcess.Extended or JpegProcess.Progressive))
        {
            return NotDrawn(payload.Id, PdfImageFallback.JpegProcess);
        }

        if (header.Components is not (1 or 3 or 4))
        {
            return NotDrawn(payload.Id, PdfImageFallback.JpegComponents);
        }

        DecodedImage? decoded = null;
        (int width, int height) = (0, 0);
        try
        {
            if (IsCopied(header))
            {
                (width, height) = JpegDecoder.Verify(payload.Bytes, maxPixels);
            }
            else
            {
                decoded = JpegDecoder.Decode(payload.Bytes, maxPixels);
                (width, height) = (decoded.Width, decoded.Height);
            }
        }
        catch (InvalidDataException)
        {
            // FS-00 §10, as on the PNG route: a payload the decoder refuses is content and takes
            // the fallback. The decoder's own message names the marker and is the diagnosis; W7006
            // names the image, and the two are different audiences.
            return NotDrawn(payload.Id, PdfImageFallback.Undecodable);
        }

        if (width != header.Width || height != header.Height)
        {
            return NotDrawn(payload.Id, PdfImageFallback.DimensionsDisagree);
        }

        if (decoded is not null)
        {
            return JpegCmykToRgb(payload, decoded, flate);
        }

        // Row 1, verbatim — the payload's bytes and not the decode's. The colour space is the
        // component count's: ISO 32000-1 §7.4.8 has DCTDecode produce one component per SOFn
        // component, and a 3-component JFIF or Exif frame is YCbCr which the filter converts to
        // RGB itself — so /DeviceRGB describes the filter's output rather than the file's samples,
        // which is what the entry is about.
        return new PdfImageXObject(
            payload.Id,
            PdfImageFallback.None,
            header.Width,
            header.Height,
            header.Components == 1 ? "DeviceGray" : "DeviceRGB",
            "DCTDecode",
            payload.Bytes,
            softMask: null,
            transcodedFrom: null,
            transcodedTo: null);
    }

    /// <summary>Whether a payload is FS-07 §6 row 1's: a JPEG of one or three components, copied as it is.</summary>
    private static bool IsCopied(ImageHeader header) => header.Codec == ImageCodec.Jpeg && header.Components != 4;

    /// <summary>FS-07 §6 row 2: a four-component JPEG decoded, converted to RGB and deflated.</summary>
    /// <param name="payload">The payload.</param>
    /// <param name="decoded">
    /// <see cref="JpegDecoder"/>'s raster of it — already RGB, because the decoder applies the
    /// row's CMYK and YCCK arithmetic — whose size <see cref="Jpeg"/> has held to the header's.
    /// </param>
    /// <param name="flate">FS-07 §8.4's compressor.</param>
    /// <returns>The decision.</returns>
    /// <remarks>
    /// <para>
    /// <b>The row is a transcode and W7003 is why it says so.</b> The source is a DCT stream and
    /// the entry is deflated raw samples, so the file grows and a generational loss the JPEG
    /// already took is now baked in — an <c>info</c>-severity fact about the output rather than a
    /// deviation from the FS, which is exactly what <see cref="PdfImageReport"/> records
    /// <c>rendered</c> for.
    /// </para>
    /// <para>
    /// <b>Why this is not a <c>DeviceCMYK</c> passthrough.</b> <c>DCTDecode</c> can carry a
    /// four-component stream and a <c>/DeviceCMYK</c> entry would be smaller and lossless — and it
    /// would also have to state a <c>/Decode [1 0 1 0 1 0 1 0]</c> array for Adobe's inversion,
    /// which §6's "what an image XObject carries" paragraph gives this front no code path for and
    /// ISO 19005-2 §6.2.4 forbids under PDF/A-2b. That alternative is FS-07 OPEN-3's other half and
    /// is the row's own question, not this method's; row 2 as written says decode, and this is it.
    /// </para>
    /// </remarks>
    private static PdfImageXObject JpegCmykToRgb(IrImage payload, DecodedImage decoded, IFlate flate) =>
        new(
            payload.Id,
            PdfImageFallback.None,
            decoded.Width,
            decoded.Height,
            "DeviceRGB",
            "FlateDecode",
            flate.Compress(decoded.Rgb),

            // No SMask, and not because the decoder declined to produce one: no coding process
            // ITU-T T.81 defines carries an alpha channel at all, so DecodedImage.Alpha is null for
            // every JPEG and §6 row 4's distinction does not arise on this route.
            softMask: null,
            JpegCmyk,
            Rgb);

    /// <summary>FS-07 §6 rows 3 and 4: decoded to raw samples, deflated, with an <c>SMask</c> when there is alpha.</summary>
    /// <param name="payload">The payload.</param>
    /// <param name="header">What its <c>IHDR</c> said — read again here only for row 3's bit depth.</param>
    /// <param name="flate">FS-07 §8.4's compressor.</param>
    /// <param name="maxPixels">The most pixels the decode may materialise.</param>
    /// <returns>The decision.</returns>
    private static PdfImageXObject Png(IrImage payload, ImageHeader header, IFlate flate, long maxPixels)
    {
        DecodedImage decoded;
        try
        {
            decoded = PngDecoder.Decode(payload.Bytes, maxPixels);
        }
        catch (InvalidDataException)
        {
            // FS-00 §10: a payload the decoder refuses is content, not an engine defect, so it
            // takes the fallback. The decoder's own message names the chunk and is the diagnosis;
            // W7006 names the image, and the two are different audiences.
            return NotDrawn(payload.Id, PdfImageFallback.Undecodable);
        }

        if (decoded.Width != header.Width || decoded.Height != header.Height)
        {
            return NotDrawn(payload.Id, PdfImageFallback.DimensionsDisagree);
        }

        // Row 3's "16-bit reduced to 8-bit with W7003". The reduction itself is PngDecoder's — and
        // FS-07 OPEN-22 owns which of the two roundings it performs — so what is decided here is
        // only that a sample was lost and the report has to say so. Depths BELOW eight are not a
        // transcode to report: PNG 1.2 §13.12's upscaling is exact at 1, 2 and 4 bits, so no value
        // moves.
        bool reduced = header.BitDepth == 16;

        return new PdfImageXObject(
            payload.Id,
            PdfImageFallback.None,
            decoded.Width,
            decoded.Height,
            "DeviceRGB",
            "FlateDecode",
            flate.Compress(decoded.Rgb),
            decoded.Alpha is null ? null : flate.Compress(decoded.Alpha),
            reduced ? Png16 : null,
            reduced ? Png8 : null);
    }

    /// <summary>The decision for a payload FS-07 §6's table does not reach.</summary>
    /// <param name="imageId">The <see cref="IrImage.Id"/>.</param>
    /// <param name="fallback">The cause, which W7006 names.</param>
    /// <returns>A decision that writes no object and draws nothing.</returns>
    private static PdfImageXObject NotDrawn(int imageId, PdfImageFallback fallback) => new(
        imageId,
        fallback,
        widthPx: 0,
        heightPx: 0,
        colourSpace: string.Empty,
        filter: string.Empty,
        data: [],
        softMask: null,
        transcodedFrom: null,
        transcodedTo: null);

    /// <summary>Whether FS-08 §3's declared codec token names the codec the bytes actually are.</summary>
    /// <param name="token">The <see cref="IrImage.Codec"/> token.</param>
    /// <param name="codec">What <see cref="ImageHeader.TryRead"/> found.</param>
    /// <returns>Whether the two agree.</returns>
    private static bool CodecAgrees(string token, ImageCodec codec) => codec switch
    {
        ImageCodec.Jpeg => string.Equals(token, JpegToken, StringComparison.Ordinal),
        ImageCodec.Png => string.Equals(token, PngToken, StringComparison.Ordinal),

        // For has already answered every codec but these two, so this arm is unreachable; it is
        // written as a disagreement rather than as a throw because the method's whole contract is
        // that content cannot make it fail.
        _ => false,
    };
}
