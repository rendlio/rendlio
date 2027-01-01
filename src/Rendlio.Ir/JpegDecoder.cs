using System.Globalization;

namespace Rendlio.Ir;

/// <summary>
/// A JPEG pixel decoder for the Huffman-coded, 8-bit processes of ITU-T T.81: baseline sequential
/// (<c>SOF0</c>), extended sequential (<c>SOF1</c>) and progressive (<c>SOF2</c>), over one, three
/// or four components, with restart intervals and subsampled components — written against the
/// published specification and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// <b>What asks for it.</b> FS-07 §6 row 2 turns a four-component JPEG into
/// <c>FlateDecode</c>'d <c>DeviceRGB</c> samples, and nothing in this tree decoded JPEG
/// <em>pixels</em> — <see cref="ImageHeader"/> stops at the entropy-coded data on purpose and
/// <see cref="PngDecoder"/> is a PNG decoder — so the row was unreachable and FS-07 OPEN-26
/// carried its documented fallback. This closes that. FS-07 §11 asks for the second half: the two
/// back-ends have to draw <em>one</em> decode read twice rather than two decodes that usually
/// agree, which is the argument §6's implementation note already made for
/// <see cref="PngDecoder"/> and §4 made before it for <see cref="GlyphPlacement"/>. So this sits
/// in <c>Rendlio.Ir</c>, below both back-ends, for the reason FS-00 §4 gives: they are siblings
/// that must not reference each other.
/// </para>
/// <para>
/// <b>Row 1 comes through here to be read, not to be drawn.</b> A greyscale or RGB JPEG is a
/// <c>DCTDecode</c> passthrough in the PDF — bytes copied verbatim, no recompression — so the PDF
/// front deflates only what row 2 names. It decodes row 1's payloads as well and discards the
/// samples, so that a stream this decoder refuses takes FS-07 §6's fallback in a PDF exactly as it
/// does on a raster page, rather than reaching the file as bytes a viewer cannot read. This type
/// decodes every process below whatever the component count, because the raster front (§11)
/// needs pixels for all of them and because a decoder that refused three components would be one
/// the differential tests could not check against an outside decoder.
/// </para>
/// <para>
/// <b>Determinism is the whole reason it is integer arithmetic.</b> FS-00 §3 R4 requires the same
/// bytes in to give the same bytes out on every host, and FS-07 §8's cross-platform digests would
/// catch a breach with no local repro. So there is no floating point anywhere in the pixel path:
/// the inverse DCT is a fixed-point evaluation of T.81 §A.3.3's own definition over a cosine table
/// written out as integer literals (see <see cref="Cosines"/>), the colour transforms are the
/// integer forms below, and nothing calls <see cref="Math"/>. A table computed at start-up through
/// <c>Math.Cos</c> would be a table whose last digit is the platform's, which is the same class of
/// defect as Skia's SIMD-dispatched colour management and is ruled out for the same reason.
/// </para>
/// <para>
/// <b>Chroma is upsampled by replication, and that is a decision rather than an omission.</b>
/// T.81 defines the subsampled components as samples of a smaller array and states no
/// reconstruction filter, so replication is what the specification's own arithmetic gives.
/// libjpeg's "fancy" triangle upsampling is a widely deployed implementation choice that produces
/// visibly different edges; it is not copied here, and the differential tests admit the difference
/// it makes rather than hiding it, because a filter this FS does not state would be the invention
/// CONTRIBUTING.md's first hard rule forbids.
/// </para>
/// <para>
/// <b>What it refuses, by name.</b> Arithmetic coding (<c>SOF9</c>–<c>SOF15</c>), lossless
/// (<c>SOF3</c>), the hierarchical differential frames (<c>SOF5</c>–<c>SOF7</c>), a sample
/// precision other than 8 bits, 16-bit quantization tables, a component count other than one,
/// three or four, and sampling factors whose ratio is not a whole number (3 beside 4, 2 beside 3),
/// for which T.81 states no reconstruction and libjpeg has none either. Each is an
/// <see cref="InvalidDataException"/> naming the marker or the table, which is what keeps
/// FS-12 §14.1's <c>fuzz-jpeg-decode</c> declared refusal set a single type.
/// </para>
/// <para>
/// <b>Exif orientation is read by nobody here.</b> <see cref="ImageHeader.JpegExifOrientation"/>
/// exposes the tag and what a renderer owes it is FS-07's question, not this decoder's: the
/// samples come out in the order the frame stores them.
/// </para>
/// </remarks>
public static class JpegDecoder
{
    /// <summary>Baseline sequential, Huffman (T.81 Table B.1).</summary>
    private const byte Sof0 = 0xC0;

    /// <summary>Extended sequential, Huffman.</summary>
    private const byte Sof1 = 0xC1;

    /// <summary>Progressive, Huffman.</summary>
    private const byte Sof2 = 0xC2;

    /// <summary>Define Huffman tables.</summary>
    private const byte Dht = 0xC4;

    /// <summary>Define arithmetic conditioning — only ever seen beside a frame this decoder refuses.</summary>
    private const byte Dac = 0xCC;

    /// <summary>Start of image.</summary>
    private const byte Soi = 0xD8;

    /// <summary>End of image.</summary>
    private const byte Eoi = 0xD9;

    /// <summary>Start of scan.</summary>
    private const byte Sos = 0xDA;

    /// <summary>Define quantization tables.</summary>
    private const byte Dqt = 0xDB;

    /// <summary>Define number of lines.</summary>
    private const byte Dnl = 0xDC;

    /// <summary>Define restart interval.</summary>
    private const byte Dri = 0xDD;

    /// <summary>The first restart marker; there are eight, <c>RST0</c> to <c>RST7</c>.</summary>
    private const byte Rst0 = 0xD0;

    /// <summary>The marker an ICC profile travels in.</summary>
    private const byte App2 = 0xE2;

    /// <summary>Adobe's colour-transform marker.</summary>
    private const byte App14 = 0xEE;

    /// <summary>A comment.</summary>
    private const byte Com = 0xFE;

    /// <summary>The sample precision this decoder implements, in bits.</summary>
    private const int Precision = 8;

    /// <summary>One block's side, in samples (T.81 §A.3.3).</summary>
    internal const int BlockSide = 8;

    /// <summary>One block's samples.</summary>
    internal const int BlockSamples = BlockSide * BlockSide;

    /// <summary>The largest sampling factor T.81 §B.2.2 admits.</summary>
    private const int MaxSamplingFactor = 4;

    /// <summary>The most blocks T.81 §B.2.3 lets one interleaved MCU hold.</summary>
    internal const int MaxBlocksPerMcu = 10;

    /// <summary>How many quantization and Huffman table slots T.81 defines per class.</summary>
    private const int TableSlots = 4;

    /// <summary>T.81 §F.1.2.1's level shift for 8-bit samples: <c>2^(P-1)</c>.</summary>
    internal const int LevelShift = 1 << (Precision - 1);

    /// <summary>
    /// The <see cref="System.Exception.Data"/> key marking a refusal as one this decoder already
    /// worded. Mirrors <see cref="PngDecoder"/>'s and <see cref="BmpDecoder"/>'s.
    /// </summary>
    private const string StructureKey = "Rendlio.Ir.JpegDecoder.Structure";

    /// <summary>
    /// T.81 Figure A.6's zig-zag sequence: the order the entropy coder visits a block's
    /// coefficients in, as indices into the natural row-major 8 × 8 array.
    /// </summary>
    /// <remarks>
    /// Every coefficient this decoder stores is stored in <em>natural</em> order, which is why the
    /// quantization tables are de-zig-zagged as they are read (<see cref="ReadQuantizationTables"/>)
    /// rather than at the point of use: one order, chosen once, and the inverse DCT below never has
    /// to know the sequence exists.
    /// </remarks>
    internal static ReadOnlySpan<byte> ZigZag =>
    [
        0, 1, 8, 16, 9, 2, 3, 10,
        17, 24, 32, 25, 18, 11, 4, 5,
        12, 19, 26, 33, 40, 48, 41, 34,
        27, 20, 13, 6, 7, 14, 21, 28,
        35, 42, 49, 56, 57, 50, 43, 36,
        29, 22, 15, 23, 30, 37, 44, 51,
        58, 59, 52, 45, 38, 31, 39, 46,
        53, 60, 61, 54, 47, 55, 62, 63,
    ];

    /// <summary><c>Adobe</c> — the <c>APP14</c> payload's identifier, as <see cref="ImageHeader"/> spells it.</summary>
    private static ReadOnlySpan<byte> AdobeIdentifier => [0x41, 0x64, 0x6F, 0x62, 0x65];

    /// <summary>What an <c>APP2</c> that carries an ICC profile opens with (ICC.1 §B.4).</summary>
    private static ReadOnlySpan<byte> IccIdentifier => "ICC_PROFILE\0"u8;

    /// <summary>
    /// T.81 §A.3.3's one-dimensional inverse-DCT kernel, in 16-bit fixed point:
    /// <c>Cosines[(u * 8) + x] = round(C(u)/2 × cos((2x+1)uπ/16) × 2^16)</c>, where
    /// <c>C(0) = 1/√2</c> and <c>C(u) = 1</c> otherwise.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Literal integers, not a start-up computation.</b> <c>Math.Cos</c> is accurate to within an
    /// ulp rather than correctly rounded, and the ulp is the platform's — so a table built at
    /// start-up would be a table whose last digit could differ between two machines running the
    /// same build, which FS-00 §3 R4 does not allow and FS-07 §8's digests would catch with no
    /// local repro. These sixty-four numbers are the formula above evaluated once, rounded half
    /// away from zero, and written down. <c>JpegInverseDctTests</c> is what holds them to it — not
    /// by re-deriving the table, which would only compare one transcription against another, but by
    /// driving each of the sixty-four basis functions through a whole decode and checking the
    /// samples against §A.3.3 evaluated in <see cref="double"/>. A transposed entry moves a basis
    /// and nothing else in this tree would see it: the determinism digests would move too and be
    /// re-pinned, and the differential ceilings have room for it.
    /// </para>
    /// <para>
    /// <b>Why the two-pass form is T.81's own.</b> §A.3.3's definition is separable, so the 8 × 8
    /// transform is this kernel applied along the rows and then along the columns, each carrying a
    /// factor of one half — which is the 1/4 the two-dimensional formula states. Both passes
    /// accumulate in <see cref="long"/> and the single rounding happens at the very end, so no
    /// intermediate is truncated and the result is within half a count of the real-valued
    /// transform everywhere.
    /// </para>
    /// <para>
    /// <b>The transform cannot overflow for any file T.81's 8-bit processes can produce, and both
    /// of its passes are <c>unchecked</c> whole for the files that can.</b> A conforming 8-bit frame's
    /// reconstructed coefficients are bounded by the transform's own range — |S(0,0)| ≤ 8 × 128 and
    /// the AC terms likewise — so a dequantized value stays near a thousand and the two sums stay
    /// twelve orders of magnitude inside <see cref="long"/>. A <em>malformed</em> progressive file
    /// can exceed that: <see cref="DecodeAcFirst"/> writes <c>ReceiveExtend(magnitude) &lt;&lt; Al</c>
    /// and T.81 §G.1.1.1.2 admits <c>Al</c> up to 13, so a coefficient of magnitude 15 can reach
    /// ±2.7 × 10^8, and eight of those times the kernel, twice, passes the type's range. What
    /// happens then is two's-complement wrap — <c>unchecked</c> says so at the site rather than
    /// leaving it to the absence of <c>CheckForOverflowUnderflow</c> in a props file somebody may
    /// add one day, which would otherwise turn an <see cref="OverflowException"/> loose out of a
    /// method whose contract is one exception type (FS-12 §14.1's declared refusal set). The result
    /// is still a clamped byte, still the same byte on every host, and still a function of the
    /// input alone, which is all FS-00 §3 R4 asks; the picture is meaningless, but so was the file.
    /// </para>
    /// <para>
    /// <b>Two operations after the accumulation need the same scope, which is why each block
    /// encloses a whole pass rather than a <c>sum +=</c>.</b> Pass two's descale
    /// <c>sum + (1L &lt;&lt; 31)</c> is a <see cref="long"/> addition, and it is reached with a
    /// <c>sum</c> that has already wrapped on the malformed frame above, so it can wrap in turn.
    /// <c>Clamp((int)scaled + LevelShift)</c> then adds 128 to an <see cref="int"/> that may be
    /// <see cref="int.MaxValue"/>. Both are evaluated in the enclosing context, so an
    /// <c>unchecked</c> around the accumulation alone would leave them out and the method's
    /// single-exception contract would rest on nothing. The narrowing <em>itself</em> is the one
    /// step that needs no cover and gets it anyway: <c>scaled</c> is a <see cref="long"/> shifted
    /// right by 32, so it lies in <c>[-2^31, 2^31 - 1]</c> — exactly <see cref="int"/>'s range —
    /// for every value <c>sum</c> can hold, wrapped or not. That is also what bounds the argument
    /// to <see cref="Clamp"/> to within 128 of the type, and what makes the wrap harmless rather
    /// than merely quiet.
    /// </para>
    /// </remarks>
    internal static ReadOnlySpan<int> Cosines =>
    [
        23170, 23170, 23170, 23170, 23170, 23170, 23170, 23170,
        32138, 27246, 18205, 6393, -6393, -18205, -27246, -32138,
        30274, 12540, -12540, -30274, -30274, -12540, 12540, 30274,
        27246, -6393, -32138, -18205, 18205, 32138, 6393, -27246,
        23170, -23170, -23170, 23170, 23170, -23170, -23170, 23170,
        18205, -32138, 6393, 27246, -27246, -6393, 32138, -18205,
        12540, -30274, 30274, -12540, -12540, 30274, -30274, 12540,
        6393, -18205, 27246, -32138, 32138, -27246, 18205, -6393,
    ];

    /// <summary>
    /// Decodes a JPEG to 8-bit sRGB samples.
    /// </summary>
    /// <param name="jpeg">The encoded image. Attacker-controlled; nothing here trusts it.</param>
    /// <param name="maxPixels">
    /// The most pixels this decoder will admit, compared against <c>width × height</c> before a
    /// single buffer is allocated. Defence in depth rather than the product's limit, exactly as on
    /// <see cref="PngDecoder.Decode"/>: FS-12 §11.2's guard reads <see cref="ImageHeader"/> and
    /// never hands an oversized image this far, so a refusal here means that guard was bypassed.
    /// </param>
    /// <returns>
    /// The decoded raster, three bytes per pixel and never an alpha plane — no process ITU-T T.81
    /// defines carries one.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxPixels"/> is not positive.</exception>
    /// <exception cref="InvalidDataException">
    /// The bytes do not open with <c>SOI</c>; carry a frame this decoder does not implement
    /// (lossless, arithmetic, hierarchical), a sample precision other than 8 bits, a 16-bit
    /// quantization table, a component count other than one, three or four, sampling factors whose
    /// ratio is not a whole number, or a zero extent; carry a Huffman table whose code lengths over-subscribe the tree
    /// or whose value count exceeds 256; name a table no segment defined; run a segment, a scan or
    /// a coefficient run past its own bound; end before the entropy-coded data the frame describes
    /// (<c>truncated</c>); omit a restart marker the restart interval requires; or describe more
    /// pixels than <paramref name="maxPixels"/>. Every message names the marker or the table the
    /// violation is in.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <b>Colour, and where each rule comes from.</b> One component is greyscale and is replicated
    /// across the three output channels, because <see cref="DecodedImage"/> is RGB by its own
    /// contract (FS-07 §6's implementation note settled that, and §6 reading (b) restates it).
    /// Three components are YCbCr by the JFIF integer formulas below, <em>except</em> when an
    /// Adobe <c>APP14</c> states <c>transform = 0</c> or the frame's component identifiers are the
    /// ASCII letters <c>R</c>, <c>G</c> and <c>B</c> — the two ways a file says its samples are
    /// already RGB. Four components are CMYK: <c>transform = 2</c> (YCCK) has the first three
    /// carried through the same YCbCr inverse first, and then every four-component file takes
    /// Adobe's inversion — the stored sample is <c>255 − ink</c> — so the conversion to RGB is
    /// <c>R = c × k / 255</c> and its two siblings, rounded half up.
    /// </para>
    /// <para>
    /// <b>The inversion is FS-07 OPEN-3's question and this is its documented fallback, not a
    /// guess.</b> OPEN-23 states the rule in force: "Adobe's inversion taken whenever the file has
    /// four components, marker or none", because that is what the FS-13 §2.1 rig measured desktop
    /// Excel doing to the one variant that has been authored — a marked <c>transform = 0</c> file,
    /// read inverted — and because a file it gets wrong is wrong in colour rather than refused.
    /// The two unauthored neighbours (no <c>APP14</c> at all, and <c>transform = 2</c>) are that
    /// row's discovery task and are covered by the same uniform rule until it runs.
    /// </para>
    /// <para>
    /// <b>A missing <c>EOI</c> is tolerated; entropy data that stops early is not.</b> Those are
    /// two different files. A stream whose every scan decoded and which then simply ends has all
    /// the samples the frame describes, and refusing it would cost a complete picture a marker
    /// nothing reads; a stream that runs out mid-scan does not have them, and inventing the rest
    /// would be the silent approximation FS-00 §10 forbids. The second is
    /// <c>JPEG entropy data: truncated…</c> and the caller reports it — for the PDF front, FS-07
    /// §6's fallback with W7006.
    /// </para>
    /// </remarks>
    public static DecodedImage Decode(ReadOnlySpan<byte> jpeg, long maxPixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPixels);

        Frame frame = ReadCoefficients(jpeg, maxPixels, out DecodeState state);
        return Reconstruct(frame, state);
    }

    /// <summary>
    /// Reads a file as far as it can be refused, and makes no samples: what <see cref="Decode"/> refuses
    /// this refuses, for a third of the time and half of the memory.
    /// </summary>
    /// <param name="jpeg">The encoded image.</param>
    /// <param name="maxPixels">The pixel cap, as <see cref="Decode"/> takes it.</param>
    /// <returns>The frame's size.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxPixels"/> is not positive.</exception>
    /// <exception cref="InvalidDataException">As on <see cref="Decode"/>.</exception>
    public static (int Width, int Height) Verify(ReadOnlySpan<byte> jpeg, long maxPixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPixels);

        Frame frame = ReadCoefficients(jpeg, maxPixels, out _);
        return (frame.Width, frame.Height);
    }

    /// <summary>
    /// Reads every scan and stops there: the frame with its quantized coefficients in place, which is
    /// all <see cref="JpegEdits"/> needs of a photograph.
    /// </summary>
    /// <param name="jpeg">The encoded image.</param>
    /// <param name="maxPixels">The pixel cap, as <see cref="Decode"/> takes it.</param>
    /// <param name="state">The walk's tables and markers.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="InvalidDataException">As on <see cref="Decode"/>.</exception>
    internal static Frame ReadCoefficients(ReadOnlySpan<byte> jpeg, long maxPixels, out DecodeState state)
    {
        if (jpeg.Length < 2 || jpeg[0] != 0xFF || jpeg[1] != Soi)
        {
            throw Refuse("SOI", "the file does not open with the two bytes FF D8.");
        }

        state = new DecodeState { MaxPixels = maxPixels };
        int at = 2;

        while (TryNextMarker(jpeg, ref at, out byte marker))
        {
            if (marker == Eoi)
            {
                break;
            }

            at = ReadSegment(jpeg, at, marker, state);
        }

        Frame frame = state.Frame ?? throw Refuse("SOFn", "the file carries no frame header.");

        if (!state.AnyScan)
        {
            throw Refuse("SOS", "the file carries a frame header and no scan.");
        }

        foreach (Component component in frame.Components)
        {
            _ = Quantization(component, state);
        }

        return frame;
    }

    /// <summary>The quantization table a component names, in natural order.</summary>
    /// <param name="component">The component.</param>
    /// <param name="state">The walk's tables, as they stand after the last marker.</param>
    /// <returns>The table.</returns>
    /// <exception cref="InvalidDataException">No <c>DQT</c> segment defined it.</exception>
    internal static int[] Quantization(Component component, DecodeState state) => state.Quantization[component.Tq]
        ?? throw Refuse(
            "SOFn",
            "component " + Count(component.Id) + " names quantization table " + Count(component.Tq)
                + ", which no DQT segment defined.");

    /// <summary>What the marker walk has read so far, and the tables a scan will need.</summary>
    /// <remarks>
    /// A class rather than a <c>ref struct</c>, so the per-segment readers can take it by reference
    /// without the whole walk becoming one method. It holds no span: the input is passed to each
    /// reader, which is what keeps the lifetime question the compiler's rather than a comment's.
    /// </remarks>
    internal sealed class DecodeState
    {
        /// <summary>The pixel cap, applied to the frame header before any allocation.</summary>
        internal required long MaxPixels { get; init; }

        /// <summary>The frame, once <c>SOFn</c> has been read; <see langword="null"/> before it.</summary>
        internal Frame? Frame { get; set; }

        /// <summary>The four quantization table slots, de-zig-zagged, or null where undefined.</summary>
        internal int[]?[] Quantization { get; } = new int[TableSlots][];

        /// <summary>The four DC Huffman table slots (<c>Tc = 0</c>).</summary>
        internal HuffmanTable?[] DcTables { get; } = new HuffmanTable?[TableSlots];

        /// <summary>The four AC Huffman table slots (<c>Tc = 1</c>).</summary>
        internal HuffmanTable?[] AcTables { get; } = new HuffmanTable?[TableSlots];

        /// <summary>The <c>DRI</c> interval in MCUs, or zero when restart is off.</summary>
        internal int RestartInterval { get; set; }

        /// <summary>The Adobe <c>APP14</c> transform flag, or null when the marker is absent.</summary>
        internal int? AdobeTransform { get; set; }

        /// <summary>Whether an <c>APP14</c> Adobe segment was seen at all.</summary>
        internal bool HasAdobeMarker { get; set; }

        /// <summary>Whether at least one scan was decoded.</summary>
        internal bool AnyScan { get; set; }

        /// <summary>
        /// The segments that say what the samples' colours mean — Adobe's <c>APP14</c> and an ICC
        /// profile's <c>APP2</c>s — as the marker and where the payload lies, for a file made of this
        /// one's coefficients.
        /// </summary>
        internal List<(byte Marker, Range Payload)> ColourSegments { get; } = [];
    }

    /// <summary>What <c>SOFn</c> declared, validated, with the component geometry it implies.</summary>
    internal sealed class Frame
    {
        /// <summary>Whether the frame is <c>SOF2</c>, so the scans carry spectral selection.</summary>
        internal bool Progressive { get; init; }

        /// <summary>Frame width <c>X</c>, in samples.</summary>
        internal int Width { get; init; }

        /// <summary>Frame height <c>Y</c>, in samples.</summary>
        internal int Height { get; init; }

        /// <summary>The largest horizontal sampling factor in the frame.</summary>
        internal int MaxH { get; init; }

        /// <summary>The largest vertical sampling factor in the frame.</summary>
        internal int MaxV { get; init; }

        /// <summary>MCUs across one row of the image (T.81 §A.2.3).</summary>
        internal int McusPerLine { get; init; }

        /// <summary>MCU rows in the image.</summary>
        internal int McusPerColumn { get; init; }

        /// <summary>The frame's components, in <c>SOFn</c> order.</summary>
        internal Component[] Components { get; init; } = [];
    }

    /// <summary>One frame component: what it declared, where its coefficients live, and its samples.</summary>
    internal sealed class Component
    {
        /// <summary>The component identifier <c>Ci</c>.</summary>
        internal int Id { get; init; }

        /// <summary>Horizontal sampling factor <c>Hi</c>, 1 to 4.</summary>
        internal int H { get; init; }

        /// <summary>Vertical sampling factor <c>Vi</c>, 1 to 4.</summary>
        internal int V { get; init; }

        /// <summary>The quantization table selector <c>Tqi</c>.</summary>
        internal int Tq { get; init; }

        /// <summary>Blocks across one row of the coefficient array — MCU-aligned, so never short.</summary>
        internal int BlocksPerLine { get; init; }

        /// <summary>Block rows in the coefficient array — MCU-aligned.</summary>
        internal int BlocksPerColumn { get; init; }

        /// <summary>Blocks across one row the frame's own extent reaches (T.81 §A.1.1).</summary>
        internal int TrueBlocksPerLine { get; init; }

        /// <summary>Block rows the frame's own extent reaches.</summary>
        internal int TrueBlocksPerColumn { get; init; }

        /// <summary>
        /// Every block's 64 quantized coefficients in natural order, block-row-major:
        /// block <c>(row, col)</c> starts at <c>((row * BlocksPerLine) + col) * 64</c>.
        /// </summary>
        internal int[] Coefficients { get; init; } = [];

        /// <summary>The DC predictor, reset at every restart interval (T.81 §F.1.2.1).</summary>
        internal int DcPredictor { get; set; }

        /// <summary>The DC Huffman selector the current scan named.</summary>
        internal int Td { get; set; }

        /// <summary>The AC Huffman selector the current scan named.</summary>
        internal int Ta { get; set; }

        /// <summary>The component's own samples after the inverse DCT, row-major.</summary>
        internal byte[] Samples { get; set; } = [];

        /// <summary>Bytes one row of <see cref="Samples"/> occupies — <c>BlocksPerLine × 8</c>.</summary>
        internal int SampleStride => BlocksPerLine * BlockSide;

        /// <summary>One block's coefficients, by its row and column in <see cref="Coefficients"/>.</summary>
        internal Span<int> Block(int row, int column) =>
            Coefficients.AsSpan(((row * BlocksPerLine) + column) * BlockSamples, BlockSamples);
    }

    /// <summary>
    /// One Huffman table in the form T.81 §F.2.2.3's DECODE procedure reads: the per-length
    /// smallest and largest codes, the index of each length's first value, and the values.
    /// </summary>
    /// <param name="MinCode">Smallest code of each length, indexed 1–16.</param>
    /// <param name="MaxCode">Largest code of each length, or −1 when the length has no codes.</param>
    /// <param name="ValuePointer">Index into <paramref name="Values"/> of each length's first value.</param>
    /// <param name="Values">The <c>HUFFVAL</c> list, in the order the segment wrote it.</param>
    internal sealed record HuffmanTable(int[] MinCode, int[] MaxCode, int[] ValuePointer, byte[] Values);

    /// <summary>The parameters one scan header declared (T.81 §B.2.3).</summary>
    /// <param name="Components">The components this scan codes, in scan order.</param>
    /// <param name="SpectralStart">
    /// <c>Ss</c> — the first coefficient of the band, zero for a sequential scan.
    /// </param>
    /// <param name="SpectralEnd"><c>Se</c> — the last coefficient of the band.</param>
    /// <param name="ApproximationHigh"><c>Ah</c> — zero on a first scan, the previous bit otherwise.</param>
    /// <param name="ApproximationLow"><c>Al</c> — the bit position this scan codes.</param>
    /// <param name="DcTables">The four DC table slots as the walk has them when this scan starts.</param>
    /// <param name="AcTables">The four AC table slots, likewise.</param>
    /// <remarks>
    /// The tables are carried on the scan rather than read from the walk's state at the point of
    /// use, because T.81 §B.2.4.2 lets a <c>DHT</c> redefine a slot between scans: what a scan
    /// decodes with is what was defined when it began, and a decoder that looked the slot up later
    /// would decode the second scan's blocks with the third scan's table.
    /// </remarks>
    private readonly record struct Scan(
        Component[] Components,
        int SpectralStart,
        int SpectralEnd,
        int ApproximationHigh,
        int ApproximationLow,
        HuffmanTable?[] DcTables,
        HuffmanTable?[] AcTables);

    /// <summary>
    /// The entropy-coded segment's bit source: T.81 §F.2.2.5's NEXTBIT, with the <c>FF00</c>
    /// byte stuffing of §B.1.1.5 undone and a marker treated as the end of the data.
    /// </summary>
    private ref struct BitReader(ReadOnlySpan<byte> data, int at)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        private int _bitBuffer;
        private int _bitCount;

        /// <summary>Where the next unread byte is, so the marker walk can resume from it.</summary>
        internal int At { get; private set; } = at;

        /// <summary>Reads one bit, most significant first.</summary>
        /// <returns>The bit.</returns>
        /// <exception cref="InvalidDataException">The entropy-coded data ended first.</exception>
        internal int ReadBit()
        {
            if (_bitCount == 0)
            {
                Fill();
            }

            _bitCount--;
            return (_bitBuffer >> _bitCount) & 1;
        }

        /// <summary>T.81 §F.2.2.4's RECEIVE: the next <paramref name="count"/> bits as an integer.</summary>
        /// <param name="count">How many bits; zero reads nothing and yields zero.</param>
        /// <returns>The value.</returns>
        /// <exception cref="InvalidDataException">The entropy-coded data ended first.</exception>
        internal int Receive(int count)
        {
            int value = 0;
            for (int taken = 0; taken < count; taken++)
            {
                value = (value << 1) | ReadBit();
            }

            return value;
        }

        /// <summary>T.81 §F.2.2.1's RECEIVE followed by EXTEND — a signed difference of magnitude class <paramref name="size"/>.</summary>
        /// <param name="size">The magnitude category, 1–16.</param>
        /// <returns>The signed value.</returns>
        /// <exception cref="InvalidDataException">The entropy-coded data ended first.</exception>
        internal int ReceiveExtend(int size)
        {
            int value = Receive(size);
            return value < (1 << (size - 1)) ? value - (1 << size) + 1 : value;
        }

        /// <summary>T.81 §F.2.2.3's DECODE: one Huffman-coded value.</summary>
        /// <param name="table">The table the scan named for this class and component.</param>
        /// <returns>The decoded <c>HUFFVAL</c> byte.</returns>
        /// <exception cref="InvalidDataException">
        /// No code of any admitted length matches, or the data ended first.
        /// </exception>
        internal int Decode(HuffmanTable table)
        {
            int code = ReadBit();
            for (int length = 1; length <= 16; length++)
            {
                if (code <= table.MaxCode[length])
                {
                    int index = table.ValuePointer[length] + code - table.MinCode[length];

                    // MaxCode is -1 for a length with no codes and the generated codes are dense,
                    // so an index outside the list cannot come from a well-formed table — it can
                    // only come from one whose lengths were accepted and whose values were not,
                    // which BuildHuffmanTable already refuses. Checked anyway: this is the one
                    // place a table defect would become an out-of-range read.
                    if (index < 0 || index >= table.Values.Length)
                    {
                        throw Refuse("DHT", "a code decodes to a value outside the table.");
                    }

                    return table.Values[index];
                }

                code = (code << 1) | ReadBit();
            }

            throw Refuse("DHT", "no code of 16 bits or fewer matches the entropy-coded data.");
        }

        /// <summary>Drops the partial byte and consumes the restart marker a restart interval owes.</summary>
        /// <param name="expected">Which of <c>RST0</c>–<c>RST7</c> the interval count calls for.</param>
        /// <exception cref="InvalidDataException">It is not there.</exception>
        internal void ExpectRestart(int expected)
        {
            // T.81 §F.1.2.1: the encoder pads the final byte of an interval to a byte boundary, so
            // whatever is left of the current byte is padding and is discarded rather than decoded.
            _bitCount = 0;

            while (At + 1 < _data.Length && _data[At] == 0xFF && _data[At + 1] == 0xFF)
            {
                At++;
            }

            if (At + 1 >= _data.Length || _data[At] != 0xFF || _data[At + 1] != (byte)(Rst0 + expected))
            {
                throw Refuse(
                    "RST" + Count(expected),
                    "the restart interval ends without the restart marker T.81 §B.2.1 requires.");
            }

            At += 2;
        }

        /// <summary>Loads the next entropy byte, undoing byte stuffing.</summary>
        /// <exception cref="InvalidDataException">The data ended, or a marker stands where a byte was due.</exception>
        private void Fill()
        {
            if (At >= _data.Length)
            {
                throw Truncated();
            }

            byte value = _data[At++];
            if (value == 0xFF)
            {
                // B.1.1.5: a literal FF in the entropy data is written FF 00. Anything else after
                // an FF is a marker, so the scan's data has ended — and the caller still wanted a
                // bit, which makes the stream short of what the frame describes.
                if (At >= _data.Length || _data[At] != 0x00)
                {
                    At--;
                    throw Truncated();
                }

                At++;
            }

            _bitBuffer = value;
            _bitCount = 8;
        }
    }

    /// <summary>
    /// Advances to the next marker, skipping the fill bytes T.81 §B.1.1.2 admits between segments.
    /// </summary>
    /// <param name="jpeg">The whole file.</param>
    /// <param name="at">Where to look from; left just past the marker on success.</param>
    /// <param name="marker">The marker byte, without its leading <c>FF</c>.</param>
    /// <returns>Whether a marker was found before the end of the input.</returns>
    private static bool TryNextMarker(ReadOnlySpan<byte> jpeg, ref int at, out byte marker)
    {
        // A scan leaves `at` on the first byte the entropy decoder did not consume, which is the
        // marker's FF in a well-formed file and some number of bytes before it in one whose
        // padding this decoder stopped short of. Walking forward to the next FF covers both, and
        // is also how a file with trailing rubbish between segments reaches its own EOI.
        while (at < jpeg.Length)
        {
            while (at < jpeg.Length && jpeg[at] != 0xFF)
            {
                at++;
            }

            // §B.1.1.2's fill bytes: any number of FFs may precede a marker, and the last one is
            // the marker's own.
            while (at < jpeg.Length && jpeg[at] == 0xFF)
            {
                at++;
            }

            if (at >= jpeg.Length)
            {
                break;
            }

            // FF 00 is the stuffed literal of §B.1.1.5 and is never a marker. Outside a scan it is
            // a byte pair nothing defines, so the walk steps over it rather than reading a length
            // that is not there.
            if (jpeg[at] != 0x00)
            {
                marker = jpeg[at];
                at++;
                return true;
            }

            at++;
        }

        marker = 0;
        return false;
    }

    /// <summary>Reads one marker segment and, for <c>SOS</c>, the entropy-coded data behind it.</summary>
    /// <param name="jpeg">The whole file.</param>
    /// <param name="at">The first byte after the marker.</param>
    /// <param name="marker">The marker byte.</param>
    /// <param name="state">The walk's accumulated tables and frame.</param>
    /// <returns>Where the next marker search starts.</returns>
    private static int ReadSegment(ReadOnlySpan<byte> jpeg, int at, byte marker, DecodeState state)
    {
        // The standalone markers: no length follows them, so they are stepped over rather than
        // measured. TEM (01) and the eight RSTn are the whole set outside a scan; SOI is here
        // because a second one is a second image and this decoder reads the first.
        if (marker == 0x01 || (marker >= Rst0 && marker <= Rst0 + 7))
        {
            return at;
        }

        if (marker == Soi)
        {
            throw Refuse("SOI", "a second start-of-image marker: this is a stream of two files.");
        }

        RefuseUnimplementedFrame(marker);

        ReadOnlySpan<byte> payload = Payload(jpeg, at, marker, out int next);

        switch (marker)
        {
            case Dqt:
                ReadQuantizationTables(payload, state);
                break;

            case Dht:
                ReadHuffmanTables(payload, state);
                break;

            case Dri:
                if (payload.Length != 2)
                {
                    throw Refuse("DRI", "its payload is " + Count(payload.Length) + " bytes; T.81 §B.2.4 makes it 2.");
                }

                state.RestartInterval = (payload[0] << 8) | payload[1];
                break;

            case Sof0:
            case Sof1:
            case Sof2:
                // A second frame header is a second image, and taking it would silently discard
                // every coefficient the scans behind the first one decoded — leaving a frame with
                // no scan and reconstructing it as a rectangle of the level shift, which is the
                // invented picture FS-00 §10 forbids. ImageHeader reports the same file as
                // JpegProcess.Other for the same reason.
                if (state.Frame is not null)
                {
                    throw Refuse(
                        MarkerName(marker),
                        "a second frame header: only a hierarchical stream carries one, and this "
                            + "decoder does not implement that mode.");
                }

                state.Frame = ReadFrame(payload, marker, state.MaxPixels);
                break;

            case Sos:
                return ReadAndDecodeScan(jpeg, payload, next, state);

            case App14:
                ReadAdobe(payload, state);
                if (payload.StartsWith(AdobeIdentifier))
                {
                    state.ColourSegments.Add((marker, (at + 2)..next));
                }

                break;

            case App2 when payload.StartsWith(IccIdentifier):
                state.ColourSegments.Add((marker, (at + 2)..next));
                break;

            case Dnl:
            case Com:
            default:
                // DNL redefines a height this decoder already has from SOFn (a zero extent is
                // refused there, so no frame here depends on one), a comment says nothing, and an
                // APPn other than Adobe's is metadata FS-07 §6 does not read. All three are stepped
                // over by their own declared length, which Payload has already validated.
                break;
        }

        return next;
    }

    /// <summary>Refuses, by name, the frame markers this decoder does not implement.</summary>
    /// <param name="marker">The marker byte.</param>
    /// <exception cref="InvalidDataException">It is a frame outside the Huffman 8-bit set.</exception>
    private static void RefuseUnimplementedFrame(byte marker)
    {
        (string Name, string Process)? unimplemented = marker switch
        {
            0xC3 => ("SOF3", "lossless sequential"),
            0xC5 => ("SOF5", "differential sequential, a hierarchical-mode frame"),
            0xC6 => ("SOF6", "differential progressive, a hierarchical-mode frame"),
            0xC7 => ("SOF7", "differential lossless, a hierarchical-mode frame"),
            0xC9 => ("SOF9", "extended sequential, arithmetic"),
            0xCA => ("SOF10", "progressive, arithmetic"),
            0xCB => ("SOF11", "lossless, arithmetic"),
            0xCD => ("SOF13", "differential sequential, arithmetic"),
            0xCE => ("SOF14", "differential progressive, arithmetic"),
            0xCF => ("SOF15", "differential lossless, arithmetic"),
            Dac => ("DAC", "arithmetic conditioning"),
            _ => null,
        };

        if (unimplemented is { } frame)
        {
            throw Refuse(
                frame.Name,
                frame.Process + " is outside the Huffman-coded 8-bit processes this decoder implements.");
        }
    }

    /// <summary>Bounds one marker segment's payload against the input.</summary>
    /// <param name="jpeg">The whole file.</param>
    /// <param name="at">The first byte of the two-byte length.</param>
    /// <param name="marker">The marker, for the diagnostic.</param>
    /// <param name="next">Where the segment ends.</param>
    /// <returns>The payload, without its length.</returns>
    /// <exception cref="InvalidDataException">The length is below 2 or runs past the end of the input.</exception>
    private static ReadOnlySpan<byte> Payload(ReadOnlySpan<byte> jpeg, int at, byte marker, out int next)
    {
        if (at + 2 > jpeg.Length)
        {
            throw Refuse(MarkerName(marker), "the file ends inside its length field.");
        }

        int length = (jpeg[at] << 8) | jpeg[at + 1];
        if (length < 2)
        {
            throw Refuse(MarkerName(marker), "its declared length is " + Count(length) + "; T.81 §B.1.1.4 makes it at least 2.");
        }

        if (at + length > jpeg.Length)
        {
            throw Refuse(MarkerName(marker), "its declared length runs past the end of the file.");
        }

        next = at + length;
        return jpeg.Slice(at + 2, length - 2);
    }

    /// <summary>Reads a <c>DQT</c> segment's one or more tables (T.81 §B.2.4.1).</summary>
    /// <param name="payload">The segment payload.</param>
    /// <param name="state">Where the tables land.</param>
    /// <exception cref="InvalidDataException">A table is 16-bit, out of slot, or short.</exception>
    private static void ReadQuantizationTables(ReadOnlySpan<byte> payload, DecodeState state)
    {
        int at = 0;
        while (at < payload.Length)
        {
            int pqTq = payload[at++];
            int precision = pqTq >> 4;
            int slot = pqTq & 0x0F;

            if (slot >= TableSlots)
            {
                throw Refuse("DQT", "table slot " + Count(slot) + " is above the three T.81 §B.2.4.1 defines.");
            }

            if (precision != 0)
            {
                throw Refuse(
                    "DQT",
                    "precision " + Count(precision) + " is a 16-bit quantization table, which only the "
                        + "12-bit processes use and this decoder does not implement.");
            }

            if (at + BlockSamples > payload.Length)
            {
                throw Refuse("DQT", "the segment ends inside table " + Count(slot) + ".");
            }

            int[] table = new int[BlockSamples];
            for (int index = 0; index < BlockSamples; index++)
            {
                // De-zig-zagged here so that every coefficient this decoder holds — quantized or
                // dequantized — is in natural order and the inverse DCT never learns the sequence.
                table[ZigZag[index]] = payload[at + index];
            }

            at += BlockSamples;
            state.Quantization[slot] = table;
        }
    }

    /// <summary>Reads a <c>DHT</c> segment's one or more tables (T.81 §B.2.4.2).</summary>
    /// <param name="payload">The segment payload.</param>
    /// <param name="state">Where the tables land.</param>
    /// <exception cref="InvalidDataException">A table is out of slot, over-subscribed or short.</exception>
    private static void ReadHuffmanTables(ReadOnlySpan<byte> payload, DecodeState state)
    {
        // Outside the loop, because a segment may carry any number of tables and a per-table
        // stackalloc would be one frame allocation per iteration (CA2014). Re-filled below.
        Span<int> counts = stackalloc int[17];

        int at = 0;
        while (at < payload.Length)
        {
            int tcTh = payload[at++];
            int tableClass = tcTh >> 4;
            int slot = tcTh & 0x0F;

            if (tableClass > 1)
            {
                throw Refuse("DHT", "table class " + Count(tableClass) + " is neither DC (0) nor AC (1).");
            }

            if (slot >= TableSlots)
            {
                throw Refuse("DHT", "table slot " + Count(slot) + " is above the three T.81 §B.2.4.2 defines.");
            }

            if (at + 16 > payload.Length)
            {
                throw Refuse("DHT", "the segment ends inside the sixteen code-length counts.");
            }

            counts.Clear();
            int total = 0;
            for (int length = 1; length <= 16; length++)
            {
                counts[length] = payload[at + length - 1];
                total += counts[length];
            }

            at += 16;

            if (total > 256)
            {
                throw Refuse("DHT", "it declares " + Count(total) + " codes; T.81 §B.2.4.2 admits at most 256.");
            }

            if (at + total > payload.Length)
            {
                throw Refuse("DHT", "the segment ends inside the value list.");
            }

            HuffmanTable table = BuildHuffmanTable(counts, payload.Slice(at, total));
            at += total;

            if (tableClass == 0)
            {
                state.DcTables[slot] = table;
            }
            else
            {
                state.AcTables[slot] = table;
            }
        }
    }

    /// <summary>
    /// Generates the canonical code assignment of T.81 §C.2 and folds it into §F.2.2.3's decode
    /// form.
    /// </summary>
    /// <param name="counts">How many codes of each length, indexed 1–16.</param>
    /// <param name="values">The <c>HUFFVAL</c> list.</param>
    /// <returns>The table.</returns>
    /// <exception cref="InvalidDataException">The lengths over-subscribe the tree.</exception>
    private static HuffmanTable BuildHuffmanTable(ReadOnlySpan<int> counts, ReadOnlySpan<byte> values)
    {
        int[] minCode = new int[17];
        int[] maxCode = new int[17];
        int[] valuePointer = new int[17];

        int code = 0;
        int index = 0;
        for (int length = 1; length <= 16; length++)
        {
            valuePointer[length] = index;
            minCode[length] = code;

            if (counts[length] == 0)
            {
                // -1 is §F.2.2.3's own sentinel: DECODE compares against MAXCODE and a length with
                // no codes must never match, whatever the accumulated code happens to be.
                maxCode[length] = -1;
                code <<= 1;
                continue;
            }

            code += counts[length];
            index += counts[length];

            // §C.2's generation runs off the end of the length exactly when the lengths describe
            // more leaves than a binary tree of that depth has — the over-subscribed table a
            // hostile file uses to make a decoder read a value that is not there.
            if (code > 1 << length)
            {
                throw Refuse(
                    "DHT",
                    "its code lengths over-subscribe the tree at length " + Count(length) + ".");
            }

            maxCode[length] = code - 1;
            code <<= 1;
        }

        return new HuffmanTable(minCode, maxCode, valuePointer, values.ToArray());
    }

    /// <summary>Reads an <c>APP14</c> segment, keeping only an <c>Adobe</c> one's transform flag.</summary>
    /// <param name="payload">The segment payload.</param>
    /// <param name="state">Where the flag lands.</param>
    private static void ReadAdobe(ReadOnlySpan<byte> payload, DecodeState state)
    {
        // The layout ImageHeader reads, and the same tolerance: five identifier bytes, version,
        // two flag words, the transform. An APP14 that is not Adobe's says nothing here.
        if (payload.Length < AdobeIdentifier.Length + 7
            || !payload[..AdobeIdentifier.Length].SequenceEqual(AdobeIdentifier))
        {
            return;
        }

        state.HasAdobeMarker = true;
        state.AdobeTransform = payload[AdobeIdentifier.Length + 6];
    }

    /// <summary>Reads a <c>SOFn</c> header and works out every component's block geometry.</summary>
    /// <param name="payload">The segment payload.</param>
    /// <param name="marker">Which frame marker, so the progressive flag is the file's.</param>
    /// <param name="maxPixels">The cap, applied before a single coefficient array is allocated.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="InvalidDataException">Any field is one this decoder does not implement.</exception>
    private static Frame ReadFrame(ReadOnlySpan<byte> payload, byte marker, long maxPixels)
    {
        if (payload.Length < 6)
        {
            throw Refuse("SOFn", "its payload is " + Count(payload.Length) + " bytes; the fixed part alone is 6.");
        }

        int precision = payload[0];
        if (precision != Precision)
        {
            throw Refuse(
                "SOFn",
                "sample precision " + Count(precision) + " bits: only 8 is in the set of processes this "
                    + "decoder implements.");
        }

        int height = (payload[1] << 8) | payload[2];
        int width = (payload[3] << 8) | payload[4];
        int count = payload[5];

        if (width == 0 || height == 0)
        {
            // A zero Y is T.81's DNL form, where the height arrives after the first scan. Refused
            // rather than implemented: ImageHeader's contract already states a non-zero extent, so
            // a file this decoder accepted and that reader did not would be a disagreement between
            // FS-12 §11.2's guard and the decode it guards.
            throw Refuse("SOFn", "it declares a " + Count(width) + " x " + Count(height) + " frame.");
        }

        if (count is not (1 or 3 or 4))
        {
            throw Refuse(
                "SOFn",
                "it declares " + Count(count) + " components; FS-07 §6's rows are one (greyscale), three "
                    + "(YCbCr or RGB) and four (CMYK or YCCK).");
        }

        if (payload.Length < 6 + (count * 3))
        {
            throw Refuse("SOFn", "the segment ends inside its component list.");
        }

        long pixels = checked((long)width * height);
        if (pixels > maxPixels)
        {
            throw Refuse(
                "SOFn",
                Count(width) + " x " + Count(height) + " is " + Count(pixels) + " pixels, above the cap of "
                    + Count(maxPixels) + ".");
        }

        // Divided rather than multiplied, for PngDecoder's reason: `pixels` is bounded only by the
        // caller's cap, and three times it overflows a long above one third of the range.
        if (pixels > Array.MaxLength / 3)
        {
            throw Refuse(
                "SOFn",
                Count(width) + " x " + Count(height) + " needs more bytes than one array can hold.");
        }

        var components = new Component[count];
        Span<int> ids = stackalloc int[count];
        int maxH = 1;
        int maxV = 1;

        for (int index = 0; index < count; index++)
        {
            int at = 6 + (index * 3);
            int id = payload[at];
            int h = payload[at + 1] >> 4;
            int v = payload[at + 1] & 0x0F;
            int tq = payload[at + 2];

            if (h is < 1 or > MaxSamplingFactor || v is < 1 or > MaxSamplingFactor)
            {
                throw Refuse(
                    "SOFn",
                    "component " + Count(id) + " has sampling factors " + Count(h) + "x" + Count(v)
                        + "; T.81 §B.2.2 admits 1 to 4.");
            }

            if (tq >= TableSlots)
            {
                throw Refuse(
                    "SOFn",
                    "component " + Count(id) + " names quantization table " + Count(tq) + ", above the three "
                        + "T.81 §B.2.2 defines.");
            }

            for (int earlier = 0; earlier < index; earlier++)
            {
                if (ids[earlier] == id)
                {
                    throw Refuse("SOFn", "two components share the identifier " + Count(id) + ".");
                }
            }

            ids[index] = id;
            maxH = Math.Max(maxH, h);
            maxV = Math.Max(maxV, v);
            components[index] = new Component { Id = id, H = h, V = v, Tq = tq };
        }

        foreach (Component component in components)
        {
            if (maxH % component.H != 0 || maxV % component.V != 0)
            {
                throw Refuse(
                    "SOFn",
                    "component " + Count(component.Id) + " has sampling factors " + Count(component.H) + "x"
                        + Count(component.V) + " beside the frame's " + Count(maxH) + "x" + Count(maxV)
                        + "; a ratio that is not a whole number has no reconstruction here.");
            }
        }

        int mcusPerLine = CeilDiv(width, BlockSide * maxH);
        int mcusPerColumn = CeilDiv(height, BlockSide * maxV);

        for (int index = 0; index < count; index++)
        {
            Component declared = components[index];

            // T.81 §A.1.1: a component's own extent is the frame's scaled by its sampling factors,
            // rounded up. The coefficient array is sized to the MCU grid instead, which is at
            // least as large — an interleaved scan writes every block of every MCU including the
            // ones that hang past the right and bottom edges, and a buffer sized to the extent
            // alone would be where a legal file overflowed.
            int alignedBlocksPerLine = mcusPerLine * declared.H;
            int alignedBlocksPerColumn = mcusPerColumn * declared.V;
            long blocks = (long)alignedBlocksPerLine * alignedBlocksPerColumn;

            if (blocks > Array.MaxLength / BlockSamples)
            {
                throw Refuse(
                    "SOFn",
                    "component " + Count(declared.Id) + " needs more coefficients than one array can hold.");
            }

            components[index] = new Component
            {
                Id = declared.Id,
                H = declared.H,
                V = declared.V,
                Tq = declared.Tq,
                BlocksPerLine = alignedBlocksPerLine,
                BlocksPerColumn = alignedBlocksPerColumn,
                TrueBlocksPerLine = CeilDiv(CeilDiv(width * declared.H, maxH), BlockSide),
                TrueBlocksPerColumn = CeilDiv(CeilDiv(height * declared.V, maxV), BlockSide),
                Coefficients = new int[blocks * BlockSamples],
            };
        }

        return new Frame
        {
            Progressive = marker == Sof2,
            Width = width,
            Height = height,
            MaxH = maxH,
            MaxV = maxV,
            McusPerLine = mcusPerLine,
            McusPerColumn = mcusPerColumn,
            Components = components,
        };
    }

    /// <summary>Reads a <c>SOS</c> header and decodes the entropy-coded segment behind it.</summary>
    /// <param name="jpeg">The whole file.</param>
    /// <param name="payload">The scan header.</param>
    /// <param name="entropyAt">The first byte of entropy-coded data.</param>
    /// <param name="state">The walk's tables and frame.</param>
    /// <returns>Where the next marker search starts.</returns>
    /// <exception cref="InvalidDataException">The header is malformed or the data does not decode.</exception>
    private static int ReadAndDecodeScan(
        ReadOnlySpan<byte> jpeg,
        ReadOnlySpan<byte> payload,
        int entropyAt,
        DecodeState state)
    {
        Frame frame = state.Frame ?? throw Refuse("SOS", "a scan precedes the frame header.");

        if (payload.Length < 1)
        {
            throw Refuse("SOS", "its payload is empty.");
        }

        int count = payload[0];
        if (count < 1 || count > frame.Components.Length)
        {
            throw Refuse(
                "SOS",
                "it names " + Count(count) + " components; the frame declares " + Count(frame.Components.Length) + ".");
        }

        if (payload.Length != 1 + (count * 2) + 3)
        {
            throw Refuse("SOS", "its payload does not match the component count it declares.");
        }

        var scanned = new Component[count];
        for (int index = 0; index < count; index++)
        {
            int id = payload[1 + (index * 2)];
            int tdTa = payload[2 + (index * 2)];

            Component component = Array.Find(frame.Components, candidate => candidate.Id == id)
                ?? throw Refuse("SOS", "it names component " + Count(id) + ", which the frame does not declare.");

            for (int earlier = 0; earlier < index; earlier++)
            {
                if (ReferenceEquals(scanned[earlier], component))
                {
                    throw Refuse("SOS", "it names component " + Count(id) + " twice.");
                }
            }

            component.Td = tdTa >> 4;
            component.Ta = tdTa & 0x0F;

            if (component.Td >= TableSlots || component.Ta >= TableSlots)
            {
                throw Refuse("SOS", "component " + Count(id) + " names a table slot above the three T.81 defines.");
            }

            scanned[index] = component;
        }

        int perMcu = 0;
        foreach (Component component in scanned)
        {
            perMcu += component.H * component.V;
        }

        if (count > 1 && perMcu > MaxBlocksPerMcu)
        {
            throw Refuse(
                "SOS",
                "its interleaved MCU holds " + Count(perMcu) + " blocks; T.81 §B.2.3 admits " + Count(MaxBlocksPerMcu) + ".");
        }

        int spectralStart = payload[1 + (count * 2)];
        int spectralEnd = payload[2 + (count * 2)];
        int approximation = payload[3 + (count * 2)];
        var scan = new Scan(
            scanned,
            spectralStart,
            spectralEnd,
            approximation >> 4,
            approximation & 0x0F,
            [.. state.DcTables],
            [.. state.AcTables]);

        ValidateScan(frame, scan);

        var reader = new BitReader(jpeg, entropyAt);
        DecodeScan(frame, scan, state.RestartInterval, ref reader);
        state.AnyScan = true;
        return reader.At;
    }

    /// <summary>Holds a scan header to what its frame's process admits (T.81 §B.2.3, §G.1.1.1).</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="scan">The scan.</param>
    /// <exception cref="InvalidDataException">The band or the approximation is one the process forbids.</exception>
    private static void ValidateScan(Frame frame, Scan scan)
    {
        if (!frame.Progressive)
        {
            if (scan.SpectralStart != 0 || scan.SpectralEnd != BlockSamples - 1
                || scan.ApproximationHigh != 0 || scan.ApproximationLow != 0)
            {
                throw Refuse(
                    "SOS",
                    "a sequential frame's scan must code the whole block at full precision; this one "
                        + "declares Ss=" + Count(scan.SpectralStart) + " Se=" + Count(scan.SpectralEnd)
                        + " Ah=" + Count(scan.ApproximationHigh) + " Al=" + Count(scan.ApproximationLow) + ".");
            }

            return;
        }

        if (scan.SpectralEnd >= BlockSamples || scan.SpectralStart > scan.SpectralEnd)
        {
            throw Refuse(
                "SOS",
                "the spectral band Ss=" + Count(scan.SpectralStart) + " Se=" + Count(scan.SpectralEnd)
                    + " is not one T.81 §G.1.1.1.1 admits.");
        }

        if (scan.SpectralStart == 0 && scan.SpectralEnd != 0)
        {
            throw Refuse("SOS", "a DC scan must have Se=0; this one declares Se=" + Count(scan.SpectralEnd) + ".");
        }

        if (scan.SpectralStart != 0 && scan.Components.Length != 1)
        {
            throw Refuse(
                "SOS",
                "an AC scan codes exactly one component; this one names " + Count(scan.Components.Length) + ".");
        }

        if (scan.ApproximationLow > 13 || (scan.ApproximationHigh != 0
            && scan.ApproximationHigh != scan.ApproximationLow + 1))
        {
            throw Refuse(
                "SOS",
                "the successive approximation Ah=" + Count(scan.ApproximationHigh) + " Al="
                    + Count(scan.ApproximationLow) + " is not one T.81 §G.1.1.1.2 admits.");
        }
    }

    /// <summary>Decodes one entropy-coded segment into the frame's coefficient arrays.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="scan">The scan's parameters.</param>
    /// <param name="restartInterval">The <c>DRI</c> interval in MCUs, or zero.</param>
    /// <param name="reader">The bit source, left just past the data this scan consumed.</param>
    /// <exception cref="InvalidDataException">The data is short, or breaks the coding rules.</exception>
    private static void DecodeScan(Frame frame, Scan scan, int restartInterval, ref BitReader reader)
    {
        foreach (Component component in scan.Components)
        {
            component.DcPredictor = 0;
        }

        // T.81 §A.2: a scan naming one component is non-interleaved and walks that component's own
        // blocks; a scan naming more walks MCUs, each carrying Hi x Vi blocks of every component.
        bool interleaved = scan.Components.Length > 1;
        Component first = scan.Components[0];
        int units = interleaved
            ? frame.McusPerLine * frame.McusPerColumn
            : first.TrueBlocksPerLine * first.TrueBlocksPerColumn;

        int interval = restartInterval > 0 ? restartInterval : units;
        int eobRun = 0;
        int restart = 0;

        for (int done = 0; done < units;)
        {
            int stop = Math.Min(done + interval, units);

            for (; done < stop; done++)
            {
                if (interleaved)
                {
                    DecodeMcu(frame, scan, done, ref eobRun, ref reader);
                }
                else
                {
                    int row = done / first.TrueBlocksPerLine;
                    int column = done % first.TrueBlocksPerLine;
                    DecodeBlock(scan, first, (row * first.BlocksPerLine) + column, ref eobRun, ref reader);
                }
            }

            if (done < units)
            {
                reader.ExpectRestart(restart & 7);
                restart++;
                eobRun = 0;
                foreach (Component component in scan.Components)
                {
                    component.DcPredictor = 0;
                }
            }
        }
    }

    /// <summary>Decodes one minimum coded unit — every block of every component the scan names.</summary>
    /// <param name="frame">The frame, for the MCU grid.</param>
    /// <param name="scan">The scan.</param>
    /// <param name="mcu">Which MCU, in raster order.</param>
    /// <param name="eobRun">The progressive end-of-band run, carried across blocks.</param>
    /// <param name="reader">The bit source.</param>
    private static void DecodeMcu(Frame frame, Scan scan, int mcu, ref int eobRun, ref BitReader reader)
    {
        int mcuRow = mcu / frame.McusPerLine;
        int mcuColumn = mcu % frame.McusPerLine;

        foreach (Component component in scan.Components)
        {
            for (int v = 0; v < component.V; v++)
            {
                for (int h = 0; h < component.H; h++)
                {
                    int row = (mcuRow * component.V) + v;
                    int column = (mcuColumn * component.H) + h;
                    DecodeBlock(scan, component, (row * component.BlocksPerLine) + column, ref eobRun, ref reader);
                }
            }
        }
    }

    /// <summary>Routes one block to the coding procedure its scan's parameters select.</summary>
    /// <param name="scan">The scan.</param>
    /// <param name="component">The component the block belongs to.</param>
    /// <param name="block">The block's index in the component's coefficient array.</param>
    /// <param name="eobRun">The progressive end-of-band run.</param>
    /// <param name="reader">The bit source.</param>
    private static void DecodeBlock(Scan scan, Component component, int block, ref int eobRun, ref BitReader reader)
    {
        Span<int> coefficients = component.Coefficients.AsSpan(block * BlockSamples, BlockSamples);

        if (scan.SpectralStart == 0)
        {
            if (scan.SpectralEnd == BlockSamples - 1)
            {
                DecodeSequential(scan, component, coefficients, ref reader);
                return;
            }

            if (scan.ApproximationHigh == 0)
            {
                DecodeDcFirst(scan, component, coefficients, ref reader);
            }
            else
            {
                DecodeDcRefine(scan, coefficients, ref reader);
            }

            return;
        }

        if (scan.ApproximationHigh == 0)
        {
            DecodeAcFirst(scan, component, coefficients, ref eobRun, ref reader);
        }
        else
        {
            DecodeAcRefine(scan, component, coefficients, ref eobRun, ref reader);
        }
    }

    /// <summary>T.81 §F.2.2's sequential procedure: the DC difference, then the AC run/size pairs.</summary>
    /// <param name="scan">The scan, for the tables.</param>
    /// <param name="component">The component, for the DC predictor.</param>
    /// <param name="coefficients">The block's 64 coefficients, in natural order.</param>
    /// <param name="reader">The bit source.</param>
    private static void DecodeSequential(
        Scan scan,
        Component component,
        Span<int> coefficients,
        ref BitReader reader)
    {
        int size = reader.Decode(DcTable(scan, component));
        if (size > 16)
        {
            throw Refuse("SOS", "a DC magnitude category of " + Count(size) + " is above T.81 Table F.1's 16.");
        }

        // unchecked for the reason the inverse transform is: some 32 000 blocks of category 16, a file of
        // a hundred kilobytes, wrap the sum, and the answer to that is a meaningless picture and never
        // an OverflowException. The same line stands in DecodeDcFirst.
        component.DcPredictor = unchecked(component.DcPredictor + (size == 0 ? 0 : reader.ReceiveExtend(size)));
        coefficients[0] = component.DcPredictor;

        HuffmanTable ac = AcTable(scan, component);
        for (int k = 1; k < BlockSamples;)
        {
            int runSize = reader.Decode(ac);
            int run = runSize >> 4;
            int magnitude = runSize & 0x0F;

            if (magnitude == 0)
            {
                if (run != 15)
                {
                    // EOB: every remaining coefficient of this block is zero, which the array
                    // already is.
                    break;
                }

                k += 16;
                continue;
            }

            k += run;
            if (k >= BlockSamples)
            {
                throw Refuse("SOS", "an AC coefficient run reaches past the end of its block.");
            }

            coefficients[ZigZag[k]] = reader.ReceiveExtend(magnitude);
            k++;
        }
    }

    /// <summary>T.81 §G.1.2.1: the first scan of the DC coefficients, at bit position <c>Al</c>.</summary>
    /// <param name="scan">The scan.</param>
    /// <param name="component">The component, for the DC predictor.</param>
    /// <param name="coefficients">The block's coefficients.</param>
    /// <param name="reader">The bit source.</param>
    private static void DecodeDcFirst(Scan scan, Component component, Span<int> coefficients, ref BitReader reader)
    {
        int size = reader.Decode(DcTable(scan, component));
        if (size > 16)
        {
            throw Refuse("SOS", "a DC magnitude category of " + Count(size) + " is above T.81 Table F.1's 16.");
        }

        component.DcPredictor = unchecked(component.DcPredictor + (size == 0 ? 0 : reader.ReceiveExtend(size)));
        coefficients[0] = component.DcPredictor << scan.ApproximationLow;
    }

    /// <summary>T.81 §G.1.2.1: a refining scan of the DC coefficients — one correction bit each.</summary>
    /// <param name="scan">The scan.</param>
    /// <param name="coefficients">The block's coefficients.</param>
    /// <param name="reader">The bit source.</param>
    private static void DecodeDcRefine(Scan scan, Span<int> coefficients, ref BitReader reader)
    {
        if (reader.ReadBit() != 0)
        {
            coefficients[0] |= 1 << scan.ApproximationLow;
        }
    }

    /// <summary>T.81 §G.1.2.2: the first scan of a band of AC coefficients, with end-of-band runs.</summary>
    /// <param name="scan">The scan.</param>
    /// <param name="component">The component, for the AC table.</param>
    /// <param name="coefficients">The block's coefficients.</param>
    /// <param name="eobRun">The end-of-band run, carried across blocks.</param>
    /// <param name="reader">The bit source.</param>
    private static void DecodeAcFirst(
        Scan scan,
        Component component,
        Span<int> coefficients,
        ref int eobRun,
        ref BitReader reader)
    {
        if (eobRun > 0)
        {
            eobRun--;
            return;
        }

        HuffmanTable ac = AcTable(scan, component);
        for (int k = scan.SpectralStart; k <= scan.SpectralEnd;)
        {
            int runSize = reader.Decode(ac);
            int run = runSize >> 4;
            int magnitude = runSize & 0x0F;

            if (magnitude == 0)
            {
                if (run < 15)
                {
                    // EOBn: this block and the next (2^r + RECEIVE(r) - 1) carry nothing more in
                    // this band.
                    eobRun = (1 << run) + reader.Receive(run) - 1;
                    break;
                }

                k += 16;
                continue;
            }

            k += run;
            if (k > scan.SpectralEnd)
            {
                throw Refuse("SOS", "an AC coefficient run reaches past the end of its spectral band.");
            }

            coefficients[ZigZag[k]] = reader.ReceiveExtend(magnitude) << scan.ApproximationLow;
            k++;
        }
    }

    /// <summary>T.81 §G.1.2.3: a refining scan of a band of AC coefficients, with correction bits.</summary>
    /// <param name="scan">The scan.</param>
    /// <param name="component">The component, for the AC table.</param>
    /// <param name="coefficients">The block's coefficients.</param>
    /// <param name="eobRun">The end-of-band run, carried across blocks.</param>
    /// <param name="reader">The bit source.</param>
    /// <remarks>
    /// The one procedure whose two loops are not obvious from the parameters. The outer loop reads
    /// run/size pairs as the first scan does, but a size may only be 1 — a refining scan adds
    /// newly-nonzero coefficients whose magnitude is exactly the bit it codes — and the inner loop
    /// walks forward over coefficients that were <em>already</em> nonzero, spending one correction
    /// bit on each, because the run length counts only the zero-history ones. A run that reaches
    /// the end of the band stops there rather than refusing: the bound is the band's and nothing
    /// can be written outside it, which is the property that matters for a hostile file.
    /// </remarks>
    private static void DecodeAcRefine(
        Scan scan,
        Component component,
        Span<int> coefficients,
        ref int eobRun,
        ref BitReader reader)
    {
        int positive = 1 << scan.ApproximationLow;
        int negative = -1 << scan.ApproximationLow;
        int k = scan.SpectralStart;

        if (eobRun == 0)
        {
            HuffmanTable ac = AcTable(scan, component);
            while (k <= scan.SpectralEnd)
            {
                int runSize = reader.Decode(ac);
                int run = runSize >> 4;
                int magnitude = runSize & 0x0F;
                int newValue = 0;

                if (magnitude == 0)
                {
                    if (run < 15)
                    {
                        // EOBn, counting this block: the trailing pass below spends the rest of
                        // this block's correction bits and takes one off the run.
                        eobRun = (1 << run) + reader.Receive(run);
                        break;
                    }
                }
                else
                {
                    if (magnitude != 1)
                    {
                        throw Refuse(
                            "SOS",
                            "a refining AC scan codes magnitude " + Count(magnitude)
                                + "; T.81 §G.1.2.3 admits only 1.");
                    }

                    newValue = reader.ReadBit() != 0 ? positive : negative;
                }

                while (k <= scan.SpectralEnd)
                {
                    int index = ZigZag[k];
                    if (coefficients[index] != 0)
                    {
                        Correct(coefficients, index, positive, negative, ref reader);
                    }
                    else if (run == 0)
                    {
                        if (newValue != 0)
                        {
                            coefficients[index] = newValue;
                        }

                        k++;
                        break;
                    }
                    else
                    {
                        run--;
                    }

                    k++;
                }
            }
        }

        if (eobRun > 0)
        {
            while (k <= scan.SpectralEnd)
            {
                int index = ZigZag[k];
                if (coefficients[index] != 0)
                {
                    Correct(coefficients, index, positive, negative, ref reader);
                }

                k++;
            }

            eobRun--;
        }
    }

    /// <summary>Spends one correction bit on a coefficient that was already nonzero.</summary>
    /// <param name="coefficients">The block's coefficients.</param>
    /// <param name="index">The coefficient's natural-order index.</param>
    /// <param name="positive"><c>1 &lt;&lt; Al</c>.</param>
    /// <param name="negative"><c>-1 &lt;&lt; Al</c>.</param>
    /// <param name="reader">The bit source.</param>
    private static void Correct(
        Span<int> coefficients,
        int index,
        int positive,
        int negative,
        ref BitReader reader)
    {
        // A set bit raises the magnitude by one unit of this scan's bit position, away from zero.
        // The second test is T.81 §G.1.2.3's: a bit already present at Al means the coefficient was
        // corrected in an earlier pass of the same band, and correcting it twice would double it.
        if (reader.ReadBit() != 0 && (coefficients[index] & positive) == 0)
        {
            coefficients[index] += coefficients[index] >= 0 ? positive : negative;
        }
    }

    /// <summary>The DC table the scan named for a component.</summary>
    /// <param name="scan">The scan.</param>
    /// <param name="component">The component.</param>
    /// <returns>The table.</returns>
    /// <exception cref="InvalidDataException">No <c>DHT</c> defined it.</exception>
    private static HuffmanTable DcTable(Scan scan, Component component) =>
        scan.DcTables[component.Td] ?? throw Refuse(
            "SOS",
            "component " + Count(component.Id) + " names DC table " + Count(component.Td)
                + ", which no DHT segment defined.");

    /// <summary>The AC table the scan named for a component.</summary>
    /// <param name="scan">The scan.</param>
    /// <param name="component">The component.</param>
    /// <returns>The table.</returns>
    /// <exception cref="InvalidDataException">No <c>DHT</c> defined it.</exception>
    private static HuffmanTable AcTable(Scan scan, Component component) =>
        scan.AcTables[component.Ta] ?? throw Refuse(
            "SOS",
            "component " + Count(component.Id) + " names AC table " + Count(component.Ta)
                + ", which no DHT segment defined.");

    /// <summary>Dequantizes, inverse-transforms, upsamples and colour-converts the decoded frame.</summary>
    /// <param name="frame">The frame, with every scan's coefficients in place.</param>
    /// <param name="state">The walk's tables and the Adobe flag.</param>
    /// <returns>The raster.</returns>
    /// <remarks>
    /// <b>The quantization table is resolved here rather than at each scan, which decides one
    /// under-specified corner.</b> A progressive image is dequantized once, after every scan has
    /// contributed, so there is one table per component to choose and T.81 does not say which one a
    /// file that redefined a slot mid-stream meant. What this does is take the definition in force
    /// when the last marker was read — the simplest rule that is a function of the file alone. A
    /// well-formed file cannot tell the difference, because §B.2.4.1 has a table defined before the
    /// scan that uses it and nothing obliges an encoder to redefine one.
    /// </remarks>
    internal static DecodedImage Reconstruct(Frame frame, DecodeState state)
    {
        foreach (Component component in frame.Components)
        {
            component.Samples = InverseTransform(component, Quantization(component, state));
        }

        byte[] rgb = new byte[(long)frame.Width * frame.Height * 3];
        Convert(frame, state, rgb);
        return new DecodedImage(frame.Width, frame.Height, rgb, Alpha: null);
    }

    /// <summary>
    /// Dequantizes one component and applies T.81 §A.3.3's inverse DCT to every one of its blocks.
    /// </summary>
    /// <param name="component">The component.</param>
    /// <param name="quantization">Its table, in natural order.</param>
    /// <returns>The component's samples, row-major at <see cref="Component.SampleStride"/>.</returns>
    internal static byte[] InverseTransform(Component component, int[] quantization)
    {
        int stride = component.SampleStride;
        byte[] samples = new byte[(long)stride * component.BlocksPerColumn * BlockSide];

        for (int blockRow = 0; blockRow < component.BlocksPerColumn; blockRow++)
        {
            for (int blockColumn = 0; blockColumn < component.BlocksPerLine; blockColumn++)
            {
                InverseBlock(
                    component.Coefficients.AsSpan(((blockRow * component.BlocksPerLine) + blockColumn) * BlockSamples, BlockSamples),
                    quantization,
                    samples.AsSpan((blockRow * BlockSide * stride) + (blockColumn * BlockSide)),
                    stride);
            }
        }

        return samples;
    }

    /// <summary>One block: dequantized, transformed, level-shifted and clamped.</summary>
    /// <param name="coefficients">Its 64 quantized coefficients, in natural order.</param>
    /// <param name="quantization">Its component's table.</param>
    /// <param name="samples">Where its first sample goes.</param>
    /// <param name="stride">How far apart two rows of <paramref name="samples"/> are.</param>
    internal static void InverseBlock(
        ReadOnlySpan<int> coefficients,
        ReadOnlySpan<int> quantization,
        Span<byte> samples,
        int stride)
    {
        Span<long> rowPass = stackalloc long[BlockSamples];

        // Pass one, along the rows: for each coefficient row v, the 1-D kernel over u.
        // Nothing is descaled here, so the only rounding in the whole transform is the one
        // at the end of pass two.
        //
        // Unchecked deliberately, and over the whole pass rather than over the accumulation
        // alone: see Cosines' remarks. No conforming 8-bit frame comes within twelve orders
        // of magnitude of this type's range, and the malformed progressive frame that can
        // is answered by a wrap rather than by an exception type this method's contract
        // does not declare.
        unchecked
        {
            for (int v = 0; v < BlockSide; v++)
            {
                for (int x = 0; x < BlockSide; x++)
                {
                    long sum = 0;
                    for (int u = 0; u < BlockSide; u++)
                    {
                        int coefficient = coefficients[(v * BlockSide) + u];
                        if (coefficient != 0)
                        {
                            sum += (long)coefficient * quantization[(v * BlockSide) + u]
                                * Cosines[(u * BlockSide) + x];
                        }
                    }

                    rowPass[(v * BlockSide) + x] = sum;
                }
            }
        }

        // Pass two, along the columns, then §F.1.2.1's level shift and the clamp to the
        // 8-bit range the level shift's own arithmetic can leave.
        //
        // The unchecked scope has to reach past the accumulation here: the descale is a
        // long addition onto a sum that may already have wrapped, and the level shift adds
        // 128 to an int that may be int.MaxValue. Both sit in the enclosing context, so
        // wrapping the `sum +=` alone would cover neither. The `(int)scaled` narrowing
        // between them is the one step that cannot overflow — a long shifted right by 32
        // is always within int — see Cosines' remarks.
        unchecked
        {
            for (int y = 0; y < BlockSide; y++)
            {
                for (int x = 0; x < BlockSide; x++)
                {
                    long sum = 0;
                    for (int v = 0; v < BlockSide; v++)
                    {
                        sum += rowPass[(v * BlockSide) + x] * Cosines[(v * BlockSide) + y];
                    }

                    long scaled = (sum + (1L << 31)) >> 32;
                    samples[(y * stride) + x] =
                        Clamp((int)scaled + LevelShift);
                }
            }
        }
    }

    /// <summary>Upsamples every component to the frame's grid and writes the RGB plane.</summary>
    /// <param name="frame">The frame, with every component's samples in place.</param>
    /// <param name="state">The walk's Adobe flag.</param>
    /// <param name="rgb">The output plane, exactly <c>Width × Height × 3</c> bytes.</param>
    private static void Convert(Frame frame, DecodeState state, byte[] rgb)
    {
        Component[] components = frame.Components;
        int count = components.Length;

        // Replication, precomputed per component rather than divided per pixel: the index of the
        // source sample under output column x is x * Hi / maxH, which is a step function this
        // table states once (T.81 §A.1.1's subsampling, read the other way).
        int[][] columns = new int[count][];
        int[][] rows = new int[count][];
        for (int index = 0; index < count; index++)
        {
            Component component = components[index];
            columns[index] = Map(frame.Width, component.H, frame.MaxH, component.SampleStride);
            rows[index] = Map(frame.Height, component.V, frame.MaxV, component.BlocksPerColumn * BlockSide);
        }

        bool rgbDirect = count == 3 && IsAlreadyRgb(frame, state);
        bool ycck = count == 4 && state.AdobeTransform == 2;

        Span<int> pixel = stackalloc int[4];

        for (int y = 0; y < frame.Height; y++)
        {
            int at = y * frame.Width * 3;
            for (int x = 0; x < frame.Width; x++, at += 3)
            {
                for (int index = 0; index < count; index++)
                {
                    Component component = components[index];
                    pixel[index] = component.Samples[(rows[index][y] * component.SampleStride) + columns[index][x]];
                }

                switch (count)
                {
                    case 1:
                        rgb[at] = (byte)pixel[0];
                        rgb[at + 1] = (byte)pixel[0];
                        rgb[at + 2] = (byte)pixel[0];
                        break;

                    case 3:
                        if (rgbDirect)
                        {
                            rgb[at] = (byte)pixel[0];
                            rgb[at + 1] = (byte)pixel[1];
                            rgb[at + 2] = (byte)pixel[2];
                        }
                        else
                        {
                            YCbCrToRgb(pixel[0], pixel[1], pixel[2], rgb, at);
                        }

                        break;

                    default:
                        CmykToRgb(pixel, ycck, rgb, at);
                        break;
                }
            }
        }
    }

    /// <summary>One component's output-to-source index map for pixel replication.</summary>
    /// <param name="extent">The frame's extent along this axis.</param>
    /// <param name="factor">The component's sampling factor along it.</param>
    /// <param name="maximum">The frame's largest sampling factor along it.</param>
    /// <param name="available">How many samples the component actually has along it.</param>
    /// <returns>One source index per output position.</returns>
    private static int[] Map(int extent, int factor, int maximum, int available)
    {
        int[] map = new int[extent];
        for (int index = 0; index < extent; index++)
        {
            // Clamped, not because a well-formed frame needs it — the MCU-aligned sample buffer is
            // always at least the component's extent — but because the clamp is what makes that
            // true by construction rather than by an argument about ceilings.
            map[index] = Math.Min(index * factor / maximum, available - 1);
        }

        return map;
    }

    /// <summary>
    /// Whether a three-component frame's samples are already RGB rather than YCbCr.
    /// </summary>
    /// <param name="frame">The frame, for its component identifiers.</param>
    /// <param name="state">The walk, for the Adobe flag.</param>
    /// <returns>Whether to pass the samples through unconverted.</returns>
    /// <remarks>
    /// Two ways a file says so and no third. An Adobe <c>APP14</c> stating <c>transform = 0</c> is
    /// the explicit one; component identifiers <c>'R'</c>, <c>'G'</c> and <c>'B'</c> are the
    /// convention a JFIF-less RGB frame uses, and ISO/IEC 10918-5 §6.5.3 is where it is written
    /// down. Everything else — a JFIF <c>APP0</c>, an Adobe <c>transform = 1</c>, or no marker at
    /// all — is YCbCr, which is what T.81's own default and JFIF both state.
    /// </remarks>
    internal static bool IsAlreadyRgb(Frame frame, DecodeState state)
    {
        if (state.HasAdobeMarker)
        {
            return state.AdobeTransform == 0;
        }

        return frame.Components[0].Id == 'R' && frame.Components[1].Id == 'G' && frame.Components[2].Id == 'B';
    }

    /// <summary>The JFIF inverse colour transform, at 16-bit fixed point.</summary>
    /// <param name="luma">Y.</param>
    /// <param name="blueChroma">Cb.</param>
    /// <param name="redChroma">Cr.</param>
    /// <param name="rgb">The output plane.</param>
    /// <param name="at">Where this pixel's three bytes start.</param>
    /// <remarks>
    /// JFIF 1.02's equations — <c>R = Y + 1.402(Cr−128)</c>,
    /// <c>G = Y − 0.344136(Cb−128) − 0.714136(Cr−128)</c>, <c>B = Y + 1.772(Cb−128)</c> — with each
    /// coefficient held as <c>round(c × 2^16)</c> and one half added before the shift, so the
    /// rounding is to nearest and is stated rather than inherited from a compiler's floating point.
    /// The arithmetic shift of a negative sum rounds towards negative infinity, which is the same
    /// on every platform .NET defines and is why the clamp below is the only correction needed.
    /// </remarks>
    private static void YCbCrToRgb(int luma, int blueChroma, int redChroma, Span<byte> rgb, int at)
    {
        const int half = 1 << 15;
        const int crToRed = 91881;      // round(1.402    x 65536)
        const int cbToGreen = 22554;    // round(0.344136 x 65536)
        const int crToGreen = 46802;    // round(0.714136 x 65536)
        const int cbToBlue = 116130;    // round(1.772    x 65536)

        int cb = blueChroma - LevelShift;
        int cr = redChroma - LevelShift;

        rgb[at] = Clamp(luma + (((crToRed * cr) + half) >> 16));
        rgb[at + 1] = Clamp(luma + (((-(cbToGreen * cb) - (crToGreen * cr)) + half) >> 16));
        rgb[at + 2] = Clamp(luma + (((cbToBlue * cb) + half) >> 16));
    }

    /// <summary>FS-07 §6 row 2's conversion: four components to RGB, Adobe's inversion applied.</summary>
    /// <param name="pixel">The four stored samples, in frame order.</param>
    /// <param name="ycck">Whether an Adobe <c>transform = 2</c> put the first three through YCbCr.</param>
    /// <param name="rgb">The output plane.</param>
    /// <param name="at">Where this pixel's three bytes start.</param>
    /// <remarks>
    /// <para>
    /// The arithmetic in one line. A four-component JPEG's stored sample is <c>255 − ink</c>
    /// (Adobe's inversion, FS-07 OPEN-23's rule in force), so with <c>c = 255 − stored</c> the
    /// row's own formula <c>255 × (1 − c/255) × (1 − k/255)</c> collapses to
    /// <c>stored_c × stored_k / 255</c> — rounded half up, which is the <c>+ 127</c> below. No ICC
    /// profile is consulted: §6 row 2 says "converted to RGB" and names none, and FS-00 §6 has
    /// colour resolved to sRGB before the IR.
    /// </para>
    /// <para>
    /// <b>YCCK reaches the same three numbers through two more steps, and the second is easy to
    /// drop.</b> An encoder writing <c>transform = 2</c> takes the three CMY planes, computes
    /// <c>255 − plane</c> and applies the forward YCbCr transform to <em>that</em> — so undoing it
    /// is the inverse transform followed by <c>255 −</c> again, and only then are the numbers the
    /// ones the <c>transform = 0</c> arm starts from. The K channel is never transformed at all.
    /// A build that stopped after the inverse transform would render every YCCK picture as its own
    /// photographic negative, and would do so consistently enough to look like a colour-management
    /// question rather than a missing subtraction, which is why it is spelled out here.
    /// </para>
    /// </remarks>
    private static void CmykToRgb(ReadOnlySpan<int> pixel, bool ycck, Span<byte> rgb, int at)
    {
        int cyan = pixel[0];
        int magenta = pixel[1];
        int yellow = pixel[2];
        int black = pixel[3];

        if (ycck)
        {
            Span<byte> transformed = stackalloc byte[3];
            YCbCrToRgb(cyan, magenta, yellow, transformed, 0);
            cyan = byte.MaxValue - transformed[0];
            magenta = byte.MaxValue - transformed[1];
            yellow = byte.MaxValue - transformed[2];
        }

        rgb[at] = (byte)(((cyan * black) + 127) / 255);
        rgb[at + 1] = (byte)(((magenta * black) + 127) / 255);
        rgb[at + 2] = (byte)(((yellow * black) + 127) / 255);
    }

    /// <summary>Clamps a sample to the 8-bit range.</summary>
    /// <param name="value">The computed sample.</param>
    /// <returns>The clamped byte.</returns>
    private static byte Clamp(int value) => (byte)(value < 0 ? 0 : value > 255 ? 255 : value);

    /// <summary>Integer ceiling division of two positive numbers.</summary>
    /// <param name="value">The dividend.</param>
    /// <param name="divisor">The divisor.</param>
    /// <returns>The quotient, rounded up.</returns>
    private static int CeilDiv(int value, int divisor) => (value + divisor - 1) / divisor;

    /// <summary>The name a diagnostic gives a marker.</summary>
    /// <param name="marker">The marker byte.</param>
    /// <returns>Its T.81 name, or its hexadecimal value when it has none worth spelling.</returns>
    private static string MarkerName(byte marker) => marker switch
    {
        Sof0 => "SOF0",
        Sof1 => "SOF1",
        Sof2 => "SOF2",
        Dht => "DHT",
        Sos => "SOS",
        Dqt => "DQT",
        Dnl => "DNL",
        Dri => "DRI",
        Com => "COM",
        >= 0xE0 and <= 0xEF => "APP" + Count(marker - 0xE0),
        _ => "marker FF" + marker.ToString("X2", CultureInfo.InvariantCulture),
    };

    /// <summary>The one refusal for a scan whose data stops before the frame's own MCU count.</summary>
    /// <returns>The exception.</returns>
    private static InvalidDataException Truncated() => Refuse(
        "entropy data",
        "truncated: the file ends before the scan codes every block the frame declares.");

    /// <summary>Builds this decoder's one refusal type, with the structure named.</summary>
    /// <param name="structure">The marker or table the violation is in.</param>
    /// <param name="detail">What is wrong with it.</param>
    /// <returns>The exception.</returns>
    private static InvalidDataException Refuse(string structure, string detail)
    {
        var refusal = new InvalidDataException("JPEG " + structure + ": " + detail);
        refusal.Data[StructureKey] = structure;
        return refusal;
    }

    /// <summary>Renders a count for a diagnostic, culture-independently.</summary>
    /// <param name="value">The number.</param>
    /// <returns>Its invariant decimal form.</returns>
    private static string Count(long value) => value.ToString(CultureInfo.InvariantCulture);
}
