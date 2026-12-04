using System.Buffers.Binary;
using System.Globalization;

namespace Rendlio.Ir;

/// <summary>
/// What <see cref="GifDecoder.Decode"/> read: the first frame, composited onto the logical screen,
/// and the two facts about the rest of the file a caller has to be able to report on.
/// </summary>
/// <param name="Image">
/// The logical screen with the first frame composited into it. Never null, and never a frame
/// rectangle: a GIF states a canvas and places an image on it, so the canvas is what the picture's
/// anchor rectangle is filled with.
/// </param>
/// <param name="FrameCount">
/// How many image descriptors the whole data stream carries — one for a still, more for an
/// animation. Reported rather than acted on: which frame Excel prints for an animated GIF is a
/// question about Excel, and this decoder does not answer questions about Excel.
/// </param>
/// <param name="FrameSmallerThanScreen">
/// Whether the first frame covers the logical screen exactly. When it does not, the pixels outside
/// it are transparent (see <see cref="GifDecoder"/>'s remarks), which is a fact the caller may want
/// in a report entry rather than one it has to re-derive from the planes.
/// </param>
public sealed record GifDecodeResult(DecodedImage Image, int FrameCount, bool FrameSmallerThanScreen);

/// <summary>
/// A GIF87a/GIF89a decoder: the logical screen, global and local colour tables, interlaced row
/// order, the variable-width LZW code stream and GIF89a's transparency index — written against the
/// format specification and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// <b>First-party, and in <c>Rendlio.Ir</c>.</b> <see cref="BmpDecoder"/>'s remarks carry the whole
/// argument; the short form is that FS-01 §2.1's earlier "decoded via SkiaSharp" could not be
/// called from the model stage, would not have been byte-stable if it could, and is not fuzzable in
/// process.
/// </para>
/// <para>
/// <b>The first image descriptor is the picture, and the rest of the file is counted rather than
/// composited.</b> An animated GIF is a sequence of frames with disposal methods and delays, and
/// what a printed page shows for one is a fact about the application that prints it. This decoder
/// therefore renders frame one — which is what a still GIF has and an animation opens with — and
/// reports <see cref="GifDecodeResult.FrameCount"/> so the stage that owns the report can say so.
/// Nothing here infers Excel's behaviour, and the open question belongs to the change that wires
/// the transcode into FS-01 §2.1's pipeline rather than to this file.
/// </para>
/// <para>
/// <b>A frame smaller than the screen is composited onto a transparent canvas at its own offset.</b>
/// GIF89a §18 makes the logical screen the picture's extent and §20 places an image inside it, so
/// the canvas is what a picture anchor is filled with and the frame is what is drawn on it. The
/// alternative — cropping the output to the frame rectangle — would silently move a picture that
/// states an offset, and the background-colour index is not a third option: §18 makes it a hint to
/// the application, and GIF89a's own transparency makes "what is behind the frame" a question whose
/// honest answer is "nothing". <see cref="GifDecodeResult.FrameSmallerThanScreen"/> hands the caller
/// the fact; the alternative is that caller's open question, not this decoder's.
/// </para>
/// <para>
/// <b>Structure strict.</b> Every block is walked by its own length, every offset is checked against
/// the input before it is used, and every refusal is an <see cref="InvalidDataException"/> naming
/// the block it is about — the contract <see cref="PngDecoder"/> states and
/// <c>fuzz-gif-decode</c>'s declared refusal set depends on. One deliberate tolerance, stated
/// because it differs from <see cref="PngDecoder"/>'s treatment of <c>IEND</c>: the trailer ends the
/// data stream, and bytes after it are not part of it — a container that padded the part is not this
/// decoder's business. The trailer may also be absent, which is a stream that ended.
/// </para>
/// </remarks>
public static class GifDecoder
{
    /// <summary>The six signature bytes, then the seven-byte logical screen descriptor.</summary>
    private const int HeaderLength = 13;

    /// <summary>Introduces an extension block (GIF89a §23-§26).</summary>
    private const byte ExtensionIntroducer = 0x21;

    /// <summary>Introduces an image descriptor (GIF89a §20).</summary>
    private const byte ImageSeparator = 0x2C;

    /// <summary>Ends the data stream (GIF89a §27).</summary>
    private const byte Trailer = 0x3B;

    /// <summary>The Graphic Control Extension's label (GIF89a §23).</summary>
    private const byte GraphicControlLabel = 0xF9;

    /// <summary>The largest LZW code width the format admits.</summary>
    private const int MaxCodeWidth = 12;

    /// <summary>
    /// The largest LZW minimum code size the format admits. GIF89a Appendix F defines that byte as
    /// the bits per pixel, and §18 and §20 size a colour table at 2<sup>N+1</sup> entries for a
    /// three-bit field — at most 256 — so a root code above 255 names nothing in any legal file.
    /// Deliberately not <see cref="MaxCodeWidth"/> − 1: the width reaching 12 is the dictionary
    /// growing past the roots, which says nothing about how wide a root may be. The decoder carries
    /// an index in a <see cref="byte"/> throughout on the strength of this bound.
    /// </summary>
    private const int MaxMinimumCodeSize = 8;

    /// <summary>How many codes a full LZW table holds — 2<sup>12</sup>.</summary>
    private const int TableSize = 1 << MaxCodeWidth;

    /// <summary>
    /// The <see cref="System.Exception.Data"/> key marking a refusal as one this decoder already
    /// worded. Mirrors <see cref="PngDecoder"/>'s.
    /// </summary>
    private const string StructureKey = "Rendlio.Ir.GifDecoder.Structure";

    /// <summary>The first row and the row step of each of GIF89a §20's four interlace passes.</summary>
    private static readonly (int First, int Step)[] InterlacePasses = [(0, 8), (4, 8), (2, 4), (1, 2)];

    /// <summary>
    /// Decodes a GIF's first frame to 8-bit sRGB samples on its logical screen.
    /// </summary>
    /// <param name="gif">The encoded image. Attacker-controlled; nothing here trusts it.</param>
    /// <param name="maxPixels">
    /// The most pixels this decoder will admit, compared against the logical screen's
    /// <c>width × height</c> before a single buffer is allocated. Defence in depth rather than the
    /// product's limit, exactly as on <see cref="PngDecoder.Decode"/>.
    /// </param>
    /// <returns>The composited screen, the frame count and whether the frame filled the screen.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxPixels"/> is not positive.</exception>
    /// <exception cref="InvalidDataException">
    /// The bytes do not open with <c>GIF87a</c> or <c>GIF89a</c>, state a zero-sized screen or frame,
    /// place a frame outside the screen, carry a block introducer the format does not define, run a
    /// block or a sub-block past the end of the input, carry no image descriptor at all, name a
    /// colour table that is not there, carry an LZW minimum code size outside 2 to 8, read a code
    /// the table does not hold, end before the frame's pixels are complete, or describe a screen
    /// larger than <paramref name="maxPixels"/> or than one array can hold. Every message names the
    /// block the violation is in.
    /// </exception>
    public static GifDecodeResult Decode(ReadOnlySpan<byte> gif, long maxPixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPixels);

        if (gif.Length < HeaderLength || !IsSignature(gif))
        {
            throw Refuse("header", "the file does not open with 'GIF87a' or 'GIF89a'.");
        }

        int screenWidth = U16(gif, 6);
        int screenHeight = U16(gif, 8);
        byte packed = gif[10];

        if (screenWidth == 0 || screenHeight == 0)
        {
            throw Refuse(
                "logical screen descriptor",
                "it states " + Count(screenWidth) + " x " + Count(screenHeight)
                    + "; a screen has to carry at least one pixel in each axis.");
        }

        // Before any allocation. Both extents are 16-bit, so the product cannot overflow an int —
        // the long is for the comparison against a cap that can be larger than one.
        long pixels = (long)screenWidth * screenHeight;
        if (pixels > maxPixels)
        {
            throw Refuse(
                "logical screen descriptor",
                Count(screenWidth) + " x " + Count(screenHeight) + " is " + Count(pixels)
                    + " pixels, above the cap of " + Count(maxPixels) + ".");
        }

        // A second, separate refusal, and the siblings' — `PngDecoder`, `BmpDecoder` and
        // `TiffDecoder` all carry it. The cap is the caller's and may be set above what an array can
        // hold; the format's own 65 535 x 65 535 ceiling is 4.3 gigapixels, so `pixels * 3` below
        // would leave this method as an `OverflowException` rather than the one refusal type the
        // `<exception>` list above declares.
        if (pixels > Array.MaxLength / 3)
        {
            throw Refuse(
                "logical screen descriptor",
                Count(screenWidth) + " x " + Count(screenHeight)
                    + " needs more bytes than one array can hold.");
        }

        int at = HeaderLength;
        byte[] global = ReadColourTable(gif, ref at, packed, "logical screen descriptor");

        // The canvas starts fully transparent and black: GIF89a §18 gives the screen no colour of
        // its own that this decoder may paint, so what the frame does not cover is nothing rather
        // than a guess. The plane is dropped again at the end when the frame turns out to fill the
        // screen opaquely, which is the common still-image case.
        byte[] rgb = new byte[pixels * 3];
        byte[] alpha = new byte[pixels];

        int frames = 0;
        bool decoded = false;
        bool frameSmaller = false;
        int transparent = -1;

        while (at < gif.Length)
        {
            byte introducer = gif[at++];
            if (introducer == Trailer)
            {
                break;
            }

            switch (introducer)
            {
                case ExtensionIntroducer:
                    transparent = ReadExtension(gif, ref at, transparent);
                    break;

                case ImageSeparator:
                    frames++;
                    if (decoded)
                    {
                        SkipImage(gif, ref at);
                    }
                    else
                    {
                        frameSmaller = ReadImage(
                            gif,
                            ref at,
                            global,
                            rgb,
                            alpha,
                            screenWidth,
                            screenHeight,
                            transparent);
                        decoded = true;
                    }

                    // A Graphic Control Extension modifies exactly the one graphic-rendering block
                    // that follows it (GIF89a §23), so its transparency index does not survive the
                    // image it was written for.
                    transparent = -1;
                    break;

                default:
                    throw Refuse(
                        "data stream",
                        "the byte at offset " + Count(at - 1) + " is 0x"
                            + introducer.ToString("X2", CultureInfo.InvariantCulture)
                            + "; the format introduces a block with 0x21, 0x2C or 0x3B.");
            }
        }

        if (!decoded)
        {
            throw Refuse("data stream", "it carries no image descriptor; there is no frame to decode.");
        }

        return new GifDecodeResult(
            new DecodedImage(screenWidth, screenHeight, rgb, IsOpaque(alpha) ? null : alpha),
            frames,
            frameSmaller);
    }

    /// <summary>Whether the first six bytes are one of the format's two version signatures.</summary>
    /// <param name="gif">The encoded image.</param>
    /// <returns>Whether it opens <c>GIF87a</c> or <c>GIF89a</c>.</returns>
    private static bool IsSignature(ReadOnlySpan<byte> gif) =>
        gif[..6].SequenceEqual("GIF87a"u8) || gif[..6].SequenceEqual("GIF89a"u8);

    /// <summary>
    /// Reads the colour table a packed field flags, advancing past it.
    /// </summary>
    /// <param name="gif">The encoded image.</param>
    /// <param name="at">The offset just past the packed field's block; advanced past the table.</param>
    /// <param name="packed">The packed field — bit 7 flags the table, bits 0-2 size it.</param>
    /// <param name="block">Which block the field is in, for the diagnostic.</param>
    /// <returns>The table as three bytes per entry, or empty when the flag is clear.</returns>
    /// <exception cref="InvalidDataException">The table runs past the end of the input.</exception>
    private static byte[] ReadColourTable(ReadOnlySpan<byte> gif, ref int at, byte packed, string block)
    {
        if ((packed & 0x80) == 0)
        {
            return [];
        }

        // Bits 0-2 hold N, and the table has 2^(N+1) entries (GIF89a §18, §20).
        int bytes = 3 * (1 << ((packed & 0x07) + 1));
        if (at + bytes > gif.Length)
        {
            throw Refuse(
                block,
                "its colour table of " + Count(bytes) + " bytes runs past the end of a " + Count(gif.Length)
                    + "-byte file.");
        }

        byte[] table = gif.Slice(at, bytes).ToArray();
        at += bytes;
        return table;
    }

    /// <summary>
    /// Reads one extension block, keeping a Graphic Control Extension's transparency index and
    /// skipping every other label by its own sub-block lengths.
    /// </summary>
    /// <param name="gif">The encoded image.</param>
    /// <param name="at">The offset of the label byte; advanced past the block.</param>
    /// <param name="transparent">The index in force before this block.</param>
    /// <returns>The index in force after it.</returns>
    /// <exception cref="InvalidDataException">The block runs past the end of the input, or is malformed.</exception>
    private static int ReadExtension(ReadOnlySpan<byte> gif, ref int at, int transparent)
    {
        if (at >= gif.Length)
        {
            throw Refuse("extension", "the file ends before the extension's label byte.");
        }

        byte label = gif[at++];
        if (label != GraphicControlLabel)
        {
            // Comment, plain text, application — none of them alters a pixel here, and each is
            // framed as sub-blocks so it can be walked without being understood (GIF89a §24-§26).
            SkipSubBlocks(gif, ref at, "extension");
            return transparent;
        }

        if (at + 6 > gif.Length)
        {
            throw Refuse("graphic control extension", "it runs past the end of the file.");
        }

        if (gif[at] != 4)
        {
            throw Refuse(
                "graphic control extension",
                "its block size is " + Count(gif[at]) + "; the format makes it exactly 4.");
        }

        byte flags = gif[at + 1];
        int index = (flags & 0x01) != 0 ? gif[at + 4] : -1;

        if (gif[at + 5] != 0)
        {
            throw Refuse("graphic control extension", "it is not followed by the block terminator.");
        }

        at += 6;
        return index;
    }

    /// <summary>Walks a chain of sub-blocks by their own length bytes, up to the terminator.</summary>
    /// <param name="gif">The encoded image.</param>
    /// <param name="at">The offset of the first length byte; advanced past the terminator.</param>
    /// <param name="block">Which block the chain belongs to, for the diagnostic.</param>
    /// <exception cref="InvalidDataException">A sub-block runs past the end of the input.</exception>
    private static void SkipSubBlocks(ReadOnlySpan<byte> gif, ref int at, string block)
    {
        while (true)
        {
            if (at >= gif.Length)
            {
                throw Refuse(block, "its sub-blocks run past the end of the file without a terminator.");
            }

            int length = gif[at++];
            if (length == 0)
            {
                return;
            }

            if (at + length > gif.Length)
            {
                throw Refuse(
                    block,
                    "a sub-block of " + Count(length) + " bytes at offset " + Count(at)
                        + " runs past the end of a " + Count(gif.Length) + "-byte file.");
            }

            at += length;
        }
    }

    /// <summary>Walks one image descriptor and its data without decoding it — the frames after the first.</summary>
    /// <param name="gif">The encoded image.</param>
    /// <param name="at">The offset just past the image separator; advanced past the frame.</param>
    /// <exception cref="InvalidDataException">The descriptor or its data runs past the end of the input.</exception>
    private static void SkipImage(ReadOnlySpan<byte> gif, ref int at)
    {
        byte packed = ReadDescriptor(gif, ref at, out _, out _, out _, out _);
        _ = ReadColourTable(gif, ref at, packed, "image descriptor");

        if (at >= gif.Length)
        {
            throw Refuse("image descriptor", "the file ends before the LZW minimum code size.");
        }

        at++;
        SkipSubBlocks(gif, ref at, "image data");
    }

    /// <summary>Reads the nine bytes of an image descriptor, advancing past them.</summary>
    /// <param name="gif">The encoded image.</param>
    /// <param name="at">The offset just past the image separator; advanced past the descriptor.</param>
    /// <param name="left">The frame's column on the logical screen.</param>
    /// <param name="top">The frame's row on the logical screen.</param>
    /// <param name="width">The frame's width.</param>
    /// <param name="height">The frame's height.</param>
    /// <returns>The packed field — bit 7 flags a local table, bit 6 the interlace, bits 0-2 the table size.</returns>
    /// <exception cref="InvalidDataException">It runs past the end of the input.</exception>
    private static byte ReadDescriptor(
        ReadOnlySpan<byte> gif,
        ref int at,
        out int left,
        out int top,
        out int width,
        out int height)
    {
        if (at + 9 > gif.Length)
        {
            throw Refuse("image descriptor", "it runs past the end of the file.");
        }

        left = U16(gif, at);
        top = U16(gif, at + 2);
        width = U16(gif, at + 4);
        height = U16(gif, at + 6);
        byte packed = gif[at + 8];
        at += 9;
        return packed;
    }

    /// <summary>Decodes one frame and composites it onto the canvas.</summary>
    /// <param name="gif">The encoded image.</param>
    /// <param name="at">The offset just past the image separator; advanced past the frame.</param>
    /// <param name="global">The global colour table, or empty.</param>
    /// <param name="rgb">The canvas's colour plane.</param>
    /// <param name="alpha">The canvas's alpha plane.</param>
    /// <param name="screenWidth">The logical screen's width.</param>
    /// <param name="screenHeight">The logical screen's height.</param>
    /// <param name="transparent">The transparency index in force, or -1.</param>
    /// <returns>Whether the frame covers less than the whole screen.</returns>
    /// <exception cref="InvalidDataException">Any part of the frame is malformed or out of bounds.</exception>
    private static bool ReadImage(
        ReadOnlySpan<byte> gif,
        ref int at,
        byte[] global,
        byte[] rgb,
        byte[] alpha,
        int screenWidth,
        int screenHeight,
        int transparent)
    {
        byte packed = ReadDescriptor(gif, ref at, out int left, out int top, out int width, out int height);
        byte[] local = ReadColourTable(gif, ref at, packed, "image descriptor");
        byte[] table = local.Length > 0 ? local : global;

        if (width == 0 || height == 0)
        {
            throw Refuse(
                "image descriptor",
                "it states " + Count(width) + " x " + Count(height)
                    + "; a frame has to carry at least one pixel in each axis.");
        }

        // GIF89a §20: the image has to fit inside the logical screen. A frame that reaches past it
        // is refused rather than clipped or expanded onto — both of those would be this decoder
        // deciding what a malformed file meant.
        if (left + width > screenWidth || top + height > screenHeight)
        {
            throw Refuse(
                "image descriptor",
                "a " + Count(width) + " x " + Count(height) + " frame at (" + Count(left) + ", " + Count(top)
                    + ") reaches past a " + Count(screenWidth) + " x " + Count(screenHeight) + " logical screen.");
        }

        if (table.Length == 0)
        {
            throw Refuse(
                "image descriptor",
                "the frame has no local colour table and the file has no global one; its indices name nothing.");
        }

        if (at >= gif.Length)
        {
            throw Refuse("image data", "the file ends before the LZW minimum code size.");
        }

        int minimumCodeSize = gif[at++];
        if (minimumCodeSize is < 2 or > MaxMinimumCodeSize)
        {
            throw Refuse(
                "image data",
                "its LZW minimum code size is " + Count(minimumCodeSize)
                    + "; the format admits 2 to " + Count(MaxMinimumCodeSize)
                    + ", since the size is the bits per pixel and a colour table holds at most 256 entries.");
        }

        byte[] indices = Inflate(gif, ref at, minimumCodeSize, width * height);
        Composite(indices, table, rgb, alpha, screenWidth, left, top, width, height, packed, transparent);

        return left != 0 || top != 0 || width != screenWidth || height != screenHeight;
    }

    /// <summary>
    /// Runs GIF89a Appendix F's variable-width LZW over the frame's sub-blocks.
    /// </summary>
    /// <param name="gif">The encoded image.</param>
    /// <param name="at">The offset of the first sub-block length; advanced past the terminator.</param>
    /// <param name="minimumCodeSize">The byte before the sub-blocks — the root alphabet's width.</param>
    /// <param name="pixels">How many indices the frame holds.</param>
    /// <returns>The frame's palette indices, in the order the stream emits them.</returns>
    /// <exception cref="InvalidDataException">The stream is malformed, or ends before the frame is full.</exception>
    /// <remarks>
    /// <para>
    /// <b>The width transition, which is where a hand-written stream goes wrong.</b> A code is read
    /// at the width in force when the read begins, and the width grows only after the table entry
    /// that filled the current width has been added. Applying the widening to the bit cursor as well
    /// as to the next code inserts one bit at every transition — which is a decoder that agrees only
    /// with a writer making the same mistake. <c>IMG/raster-transcode</c>'s README records the
    /// fixture this was first measured on.
    /// </para>
    /// <para>
    /// <b>The deferred clear.</b> Once the table holds 4096 entries no more are added and the width
    /// stays at 12 until a clear code arrives. An encoder is entitled never to send that clear, so a
    /// decoder that reset the table on its own would decode a different image.
    /// </para>
    /// </remarks>
    private static byte[] Inflate(ReadOnlySpan<byte> gif, ref int at, int minimumCodeSize, int pixels)
    {
        byte[] data = Gather(gif, ref at);

        int clear = 1 << minimumCodeSize;
        int end = clear + 1;
        int width = minimumCodeSize + 1;
        int next = clear + 2;
        int previous = -1;
        int firstByte = 0;

        short[] prefix = new short[TableSize];
        byte[] suffix = new byte[TableSize];

        // The prefix chain walks strictly downwards — every entry's prefix was defined before it —
        // so a chain is at most one entry per code, plus the one byte the KwKwK case pushes first.
        byte[] stack = new byte[TableSize + 1];

        // A `byte` holds every index this loop can emit, and `MaxMinimumCodeSize` is why: a root
        // code is below `clear` = 2^minimumCodeSize ≤ 256, the chain walk ends below `clear` by its
        // own condition, and neither `clear` nor `clear + 1` can be a prefix (the clear code
        // restarts the loop and the end code leaves it). Widen that bound and the two casts below
        // start truncating instead of refusing.
        byte[] indices = new byte[pixels];
        int written = 0;
        long bit = 0;
        long bits = (long)data.Length * 8;

        while (written < pixels)
        {
            if (bit + width > bits)
            {
                throw Refuse(
                    "image data",
                    "the code stream ends after " + Count(written) + " of the frame's " + Count(pixels)
                        + " pixels.");
            }

            int code = ReadCode(data, bit, width);
            bit += width;

            if (code == clear)
            {
                width = minimumCodeSize + 1;
                next = clear + 2;
                previous = -1;
                continue;
            }

            if (code == end)
            {
                break;
            }

            int top = 0;
            int current;
            if (previous < 0)
            {
                if (code >= clear)
                {
                    throw Refuse(
                        "image data",
                        "the first code after a clear is " + Count(code)
                            + ", which is not one of the " + Count(clear) + " root codes.");
                }

                current = code;
            }
            else if (code < next)
            {
                current = code;
            }
            else if (code == next)
            {
                stack[top++] = (byte)firstByte;
                current = previous;
            }
            else
            {
                throw Refuse(
                    "image data",
                    "it reads code " + Count(code) + " with " + Count(next) + " codes defined.");
            }

            while (current >= clear + 2)
            {
                stack[top++] = suffix[current];
                current = prefix[current];
            }

            stack[top++] = (byte)current;
            firstByte = current;

            while (top > 0 && written < pixels)
            {
                indices[written++] = stack[--top];
            }

            if (previous >= 0 && next < TableSize)
            {
                prefix[next] = (short)previous;
                suffix[next] = (byte)firstByte;
                next++;

                // One more entry than the current width can address means the next code is wider —
                // and 12 is the ceiling, past which the table simply stops growing.
                if (next == 1 << width && width < MaxCodeWidth)
                {
                    width++;
                }
            }

            previous = code;
        }

        return written == pixels
            ? indices
            : throw Refuse(
                "image data",
                "the code stream ends after " + Count(written) + " of the frame's " + Count(pixels) + " pixels.");
    }

    /// <summary>Copies a frame's sub-block payloads into one contiguous buffer.</summary>
    /// <param name="gif">The encoded image.</param>
    /// <param name="at">The offset of the first length byte; advanced past the terminator.</param>
    /// <returns>The concatenated code stream.</returns>
    /// <exception cref="InvalidDataException">A sub-block runs past the end of the input.</exception>
    /// <remarks>
    /// Measured before it is copied, so the buffer is exactly as long as the sub-blocks it holds and
    /// a stream claiming more than the file carries never reaches an allocation. The bit reader
    /// could have walked the sub-blocks in place; one contiguous buffer costs the part's own size
    /// once and keeps the code-width arithmetic — the half of this decoder that is actually subtle —
    /// free of block boundaries.
    /// </remarks>
    private static byte[] Gather(ReadOnlySpan<byte> gif, ref int at)
    {
        int start = at;
        int total = 0;
        SkipSubBlocks(gif, ref at, "image data");

        for (int walk = start; walk < at && gif[walk] != 0;)
        {
            total += gif[walk];
            walk += 1 + gif[walk];
        }

        byte[] data = new byte[total];
        int written = 0;
        for (int walk = start; walk < at && gif[walk] != 0;)
        {
            int length = gif[walk];
            gif.Slice(walk + 1, length).CopyTo(data.AsSpan(written));
            written += length;
            walk += 1 + length;
        }

        return data;
    }

    /// <summary>Reads one LZW code, least significant bit of the earliest byte first.</summary>
    /// <param name="data">The gathered code stream.</param>
    /// <param name="at">The bit offset to read from.</param>
    /// <param name="width">How many bits the code occupies.</param>
    /// <returns>The code.</returns>
    private static int ReadCode(byte[] data, long at, int width)
    {
        int value = 0;
        for (int offset = 0; offset < width; offset++)
        {
            long bit = at + offset;
            value |= ((data[(int)(bit / 8)] >> (int)(bit % 8)) & 1) << offset;
        }

        return value;
    }

    /// <summary>Paints the decoded indices onto the canvas at the frame's offset.</summary>
    /// <param name="indices">The frame's palette indices, in emission order.</param>
    /// <param name="table">The colour table in force — three bytes per entry.</param>
    /// <param name="rgb">The canvas's colour plane.</param>
    /// <param name="alpha">The canvas's alpha plane.</param>
    /// <param name="screenWidth">The logical screen's width.</param>
    /// <param name="left">The frame's column on the screen.</param>
    /// <param name="top">The frame's row on the screen.</param>
    /// <param name="width">The frame's width.</param>
    /// <param name="height">The frame's height.</param>
    /// <param name="packed">The descriptor's packed field — bit 6 is the interlace flag.</param>
    /// <param name="transparent">The transparency index in force, or -1.</param>
    /// <exception cref="InvalidDataException">An index has no colour-table entry behind it.</exception>
    private static void Composite(
        byte[] indices,
        byte[] table,
        byte[] rgb,
        byte[] alpha,
        int screenWidth,
        int left,
        int top,
        int width,
        int height,
        byte packed,
        int transparent)
    {
        int entries = table.Length / 3;
        int[] rows = RowOrder(height, (packed & 0x40) != 0);

        for (int emitted = 0; emitted < height; emitted++)
        {
            long target = ((long)(top + rows[emitted]) * screenWidth) + left;
            int source = emitted * width;

            for (int column = 0; column < width; column++)
            {
                int index = indices[source + column];
                if (index == transparent)
                {
                    // Left as the canvas was: transparent, and black beneath it. GIF89a §23's
                    // transparency is "do not paint this pixel", not "paint it a colour".
                    continue;
                }

                if (index >= entries)
                {
                    throw Refuse(
                        "colour table",
                        "a pixel names entry " + Count(index) + " and the table holds " + Count(entries) + ".");
                }

                long into = (target + column) * 3;
                rgb[into] = table[index * 3];
                rgb[into + 1] = table[(index * 3) + 1];
                rgb[into + 2] = table[(index * 3) + 2];
                alpha[target + column] = byte.MaxValue;
            }
        }
    }

    /// <summary>Which frame row each emitted row lands on (GIF89a §20's four interlace passes).</summary>
    /// <param name="height">The frame's height.</param>
    /// <param name="interlaced">Whether the descriptor's interlace flag is set.</param>
    /// <returns>One frame row per emitted row, in emission order.</returns>
    private static int[] RowOrder(int height, bool interlaced)
    {
        int[] rows = new int[height];
        if (!interlaced)
        {
            for (int row = 0; row < height; row++)
            {
                rows[row] = row;
            }

            return rows;
        }

        int emitted = 0;
        foreach ((int first, int step) in InterlacePasses)
        {
            for (int row = first; row < height; row += step)
            {
                rows[emitted++] = row;
            }
        }

        return rows;
    }

    /// <summary>Whether every byte of the plane is 255.</summary>
    /// <param name="alpha">The alpha plane.</param>
    /// <returns>Whether the image is fully opaque.</returns>
    private static bool IsOpaque(byte[] alpha)
    {
        foreach (byte value in alpha)
        {
            if (value != byte.MaxValue)
            {
                return false;
            }
        }

        return true;
    }

    private static ushort U16(ReadOnlySpan<byte> gif, int at) => BinaryPrimitives.ReadUInt16LittleEndian(gif[at..]);

    /// <summary>Builds the one exception type this decoder raises, naming the block it is about.</summary>
    /// <param name="structure">The block or field the refusal is about.</param>
    /// <param name="detail">What is wrong with it, as a sentence.</param>
    /// <returns>The exception to throw.</returns>
    private static InvalidDataException Refuse(string structure, string detail)
    {
        var refusal = new InvalidDataException("GIF " + structure + ": " + detail);
        refusal.Data[StructureKey] = structure;
        return refusal;
    }

    /// <summary>Renders a count for a diagnostic, culture-independently.</summary>
    /// <param name="value">The number.</param>
    /// <returns>Its invariant decimal form.</returns>
    private static string Count(long value) => value.ToString(CultureInfo.InvariantCulture);
}
