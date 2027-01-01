using System.Globalization;

namespace Rendlio.Ir;

/// <summary>A JPEG made of another one's coefficients, and where the wanted pixels begin in it.</summary>
/// <param name="Bytes">The file.</param>
/// <param name="Width">Its frame's width, which ends with the wanted pixels.</param>
/// <param name="Height">Its frame's height, likewise.</param>
/// <param name="Left">How many columns stand before the wanted pixels; less than one MCU.</param>
/// <param name="Top">How many rows stand above them; less than one MCU.</param>
/// <remarks>
/// <b>The columns before and the rows above are filling.</b> A JPEG is made of whole blocks, so a window
/// that begins inside one, or a mirrored picture whose size is no whole number of blocks, has to begin
/// earlier. Whoever draws the file cuts them off with a clip; nothing the author hid is in them.
/// </remarks>
public sealed record JpegEdit(byte[] Bytes, int Width, int Height, int Left, int Top);

/// <summary>
/// <see cref="ImageEdits"/> for a JPEG that stays one: the part of a photograph a window shows, mirrored
/// and turned, without decoding it to samples and coding it again.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why it exists.</b> A photograph's samples written without loss are ten times its file, and a report
/// of twenty portrait photographs, which Excel stores as quarter turns, was a gigabyte of them. The
/// quantized coefficients are the photograph: moving blocks, transposing them and changing the sign of
/// the odd ones is the same picture turned (T.81 §A.3.3's kernel is even in its even terms and odd in its
/// odd ones), and the file stays the size it was.
/// </para>
/// <para>
/// <b>A turn and a mirror are exact.</b> The decoder beside this type gives the same samples for the result
/// as <see cref="ImageEdits"/> gives for the decoded original, every one.
/// </para>
/// <para>
/// <b>A window is exact but for the blocks its edge cuts.</b> Those hold samples the author cropped away, so
/// they are coded again with the hidden ones replaced by their nearest visible neighbour: the visible ones
/// in such a block pass through the photograph's own quantization a second time. Every other block is
/// carried over, and a block with nothing visible in it is not in the file.
/// </para>
/// <para>
/// <b>Whole numbers throughout</b>, and code tables made from the coefficients alone, so the bytes are the
/// same on every machine (FS-00 §3 R4).
/// </para>
/// </remarks>
public static class JpegEdits
{
    private const int BlockSide = JpegDecoder.BlockSide;

    private const int BlockSamples = JpegDecoder.BlockSamples;

    /// <summary>The largest AC coefficient a baseline frame codes: category 10 (T.81 Table F.2).</summary>
    private const int MaxAc = 1023;

    /// <summary>What the two passes of <see cref="JpegDecoder.Cosines"/> carry: 2^32 is one.</summary>
    internal const int KernelBits = 32;

    /// <summary>The largest side a frame header states.</summary>
    private const int MaxSide = ushort.MaxValue;

    /// <summary>Cuts <paramref name="window"/> out of a JPEG and lays it as <paramref name="orientation"/> says.</summary>
    /// <param name="jpeg">The photograph.</param>
    /// <param name="width">Its width, as <see cref="ImageHeader"/> reads it: what the window was chosen by.</param>
    /// <param name="height">Its height, likewise.</param>
    /// <param name="window">The pixels to keep, in its own columns and rows.</param>
    /// <param name="orientation">How they lie in the result.</param>
    /// <param name="maxPixels">The most pixels the photograph may have, as <see cref="JpegDecoder.Decode"/> takes it.</param>
    /// <returns>
    /// The new file, or <see langword="null"/> when a baseline frame cannot carry it: the photograph
    /// interleaves more blocks than one scan may, holds a coefficient out of the 8-bit range, or the
    /// filling would make a side longer than a frame header can state.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="maxPixels"/> is not positive, the window has no pixel or reaches outside the
    /// photograph, or the turn is not 0 to 3.
    /// </exception>
    /// <exception cref="InvalidDataException">
    /// The photograph does not decode (<see cref="JpegDecoder.Decode"/>), or its frame has another size than
    /// the one given. A larger one is refused before anything is allocated for it.
    /// </exception>
    public static JpegEdit? Rearrange(
        ReadOnlySpan<byte> jpeg,
        int width,
        int height,
        PixelWindow window,
        ImageOrientation orientation,
        long maxPixels) => Edit(jpeg, width, height, window, orientation, maxPixels, grey: false);

    /// <summary>
    /// <see cref="Rearrange"/>, and the result in grey: one component, with the luminance's own quantization, in
    /// which every sample is Rec. 709's sum of the photograph's red, green and blue (<see cref="JpegGrey"/>).
    /// </summary>
    /// <param name="jpeg">The photograph.</param>
    /// <param name="width">Its width, as <see cref="Rearrange"/> takes it.</param>
    /// <param name="height">Its height, likewise.</param>
    /// <param name="window">The pixels to keep, in its own columns and rows.</param>
    /// <param name="orientation">How they lie in the result.</param>
    /// <param name="maxPixels">The most pixels the photograph may have.</param>
    /// <returns>
    /// The new file, or <see langword="null"/> when a baseline frame cannot carry it or the photograph's first
    /// component has fewer samples than another one. A photograph of one component is grey, and is only
    /// rearranged.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">As on <see cref="Rearrange"/>.</exception>
    /// <exception cref="InvalidDataException">As on <see cref="Rearrange"/>.</exception>
    public static JpegEdit? Grey(
        ReadOnlySpan<byte> jpeg,
        int width,
        int height,
        PixelWindow window,
        ImageOrientation orientation,
        long maxPixels) => Edit(jpeg, width, height, window, orientation, maxPixels, grey: true);

    private static JpegEdit? Edit(
        ReadOnlySpan<byte> jpeg,
        int width,
        int height,
        PixelWindow window,
        ImageOrientation orientation,
        long maxPixels,
        bool grey)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPixels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(window.Width, nameof(window));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(window.Height, nameof(window));
        ArgumentOutOfRangeException.ThrowIfNegative(window.X, nameof(window));
        ArgumentOutOfRangeException.ThrowIfNegative(window.Y, nameof(window));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(window.Width, width - window.X, nameof(window));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(window.Height, height - window.Y, nameof(window));
        ArgumentOutOfRangeException.ThrowIfNegative(orientation.QuarterTurns, nameof(orientation));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(orientation.QuarterTurns, 3, nameof(orientation));

        JpegDecoder.Frame frame = JpegDecoder.ReadCoefficients(
            jpeg,
            Math.Min(maxPixels, (long)width * height),
            out JpegDecoder.DecodeState state);
        if (frame.Width != width || frame.Height != height)
        {
            throw new InvalidDataException(string.Create(
                CultureInfo.InvariantCulture,
                $"JPEG SOFn: the frame is {frame.Width} x {frame.Height}, and the header said {width} x {height}."));
        }

        JpegDecoder.Component[] components = frame.Components;
        bool isMadeGrey = grey && components.Length > 1;
        if (isMadeGrey)
        {
            if (!JpegGrey.Write(frame, state, window))
            {
                return null;
            }

            components = [components[0]];
        }

        // T.81 §A.2.2: a scan of one component has no MCU, so its factors mean nothing and one block is the unit.
        bool alone = components.Length == 1;
        int maxH = alone ? 1 : frame.MaxH;
        int maxV = alone ? 1 : frame.MaxV;
        if (!alone && components.Sum(static component => component.H * component.V) > JpegDecoder.MaxBlocksPerMcu)
        {
            return null;
        }

        var region = Region.Around(window, BlockSide * maxH, BlockSide * maxV);
        var parts = new Part[components.Length];
        for (int index = 0; index < parts.Length; index++)
        {
            JpegDecoder.Component component = components[index];
            int[] quantization = JpegDecoder.Quantization(component, state);
            parts[index] = new Part(component, quantization, alone ? 1 : component.H, alone ? 1 : component.V, region);
            Blank(parts[index], window, frame, maxH, maxV);
        }

        // The mirror acts first and the turn after it. Read off the result's axes, a clockwise quarter turn
        // is a transposition whose rows run against the source's columns.
        bool transposes = orientation.Transposes;
        bool reverseX = (orientation.QuarterTurns is 2 or 3) ^ orientation.Mirrored;
        bool reverseY = orientation.QuarterTurns is 1 or 2;

        int leadX = reverseX ? region.Right : region.Left;
        int leadY = reverseY ? region.Bottom : region.Top;
        int left = transposes ? leadY : leadX;
        int top = transposes ? leadX : leadY;
        int across = left + (transposes ? window.Height : window.Width);
        int down = top + (transposes ? window.Width : window.Height);
        if (across > MaxSide || down > MaxSide)
        {
            return null;
        }

        byte[]? bytes = JpegWriter.Write(
            jpeg,
            isMadeGrey ? [] : state.ColourSegments,
            parts,
            new JpegWriter.Layout(
                across,
                down,
                transposes ? region.McusDown : region.McusAcross,
                transposes ? region.McusAcross : region.McusDown,
                transposes,
                reverseX,
                reverseY));

        return bytes is null ? null : new JpegEdit(bytes, across, down, left, top);
    }

    /// <summary>
    /// Takes the samples the window hides out of every block its edge cuts, and out of every block beside
    /// one that shares its MCU.
    /// </summary>
    /// <remarks>
    /// A side of the window that lies on the picture's own edge hides nothing: what stands behind it is
    /// the encoder's filling, and leaving that alone is what keeps an uncropped picture exact. A block of
    /// filling alone is made like the edge all the same, because a scan of one component leaves it empty
    /// and a mirror would put its grey beside the picture.
    /// </remarks>
    private static void Blank(Part part, PixelWindow window, JpegDecoder.Frame frame, int maxH, int maxV)
    {
        (int fromX, int toX) = Visible(window.X, window.Width, frame.Width, part.H, maxH);
        (int fromY, int toY) = Visible(window.Y, window.Height, frame.Height, part.V, maxV);

        Span<byte> seen = stackalloc byte[BlockSamples];
        Span<byte> filled = stackalloc byte[BlockSamples];

        for (int row = part.FirstRow; row < part.FirstRow + part.Rows; row++)
        {
            for (int column = part.FirstColumn; column < part.FirstColumn + part.Columns; column++)
            {
                int x = column * BlockSide;
                int y = row * BlockSide;
                if (x >= fromX && y >= fromY && x + BlockSide <= toX && y + BlockSide <= toY)
                {
                    continue;
                }

                // Every sample's nearest visible one lies in one block: this one, or where nothing of
                // this one is visible, the block across the edge.
                int nearColumn = Math.Clamp(x + BlockSide - 1, fromX, toX - 1) / BlockSide;
                int nearRow = Math.Clamp(y + BlockSide - 1, fromY, toY - 1) / BlockSide;
                JpegDecoder.InverseBlock(part.Block(nearRow, nearColumn), part.Quantization, seen, BlockSide);

                for (int v = 0; v < BlockSide; v++)
                {
                    int fromRow = Math.Clamp(y + v, fromY, toY - 1) - (nearRow * BlockSide);
                    for (int u = 0; u < BlockSide; u++)
                    {
                        int fromColumn = Math.Clamp(x + u, fromX, toX - 1) - (nearColumn * BlockSide);
                        filled[(v * BlockSide) + u] = seen[(fromRow * BlockSide) + fromColumn];
                    }
                }

                Forward(filled, part.Quantization, part.Block(row, column));
            }
        }
    }

    /// <summary>One axis: which of a component's samples a page shows some of.</summary>
    private static (int From, int To) Visible(int start, int count, int extent, int factor, int maximum)
    {
        int ratio = maximum / factor;
        int end = ((start + count - 1) / ratio) + 1;
        return (start / ratio, start + count == extent ? (end + BlockSide - 1) / BlockSide * BlockSide : end);
    }

    /// <summary>
    /// T.81 §A.3.3's forward transform of one block and its quantization, by the kernel the decoder's
    /// inverse is made of.
    /// </summary>
    private static void Forward(ReadOnlySpan<byte> samples, ReadOnlySpan<int> quantization, Span<int> coefficients)
    {
        Span<int> shifted = stackalloc int[BlockSamples];
        for (int index = 0; index < BlockSamples; index++)
        {
            shifted[index] = samples[index] - JpegDecoder.LevelShift;
        }

        Span<long> sums = stackalloc long[BlockSamples];
        Transform(shifted, sums);
        Quantize(sums, quantization, KernelBits, coefficients);
    }

    /// <summary>The transform alone, whose two passes carry <see cref="KernelBits"/> bits.</summary>
    /// <param name="samples">The samples, level-shifted.</param>
    /// <param name="sums">Where the coefficients go.</param>
    internal static void Transform(ReadOnlySpan<int> samples, Span<long> sums)
    {
        ReadOnlySpan<int> cosines = JpegDecoder.Cosines;
        Span<long> rowPass = stackalloc long[BlockSamples];

        for (int y = 0; y < BlockSide; y++)
        {
            for (int u = 0; u < BlockSide; u++)
            {
                long sum = 0;
                for (int x = 0; x < BlockSide; x++)
                {
                    sum += samples[(y * BlockSide) + x] * (long)cosines[(u * BlockSide) + x];
                }

                rowPass[(y * BlockSide) + u] = sum;
            }
        }

        for (int v = 0; v < BlockSide; v++)
        {
            for (int u = 0; u < BlockSide; u++)
            {
                long sum = 0;
                for (int y = 0; y < BlockSide; y++)
                {
                    sum += rowPass[(y * BlockSide) + u] * cosines[(v * BlockSide) + y];
                }

                sums[(v * BlockSide) + u] = sum;
            }
        }
    }

    /// <summary>One block's quantization, a half away from zero and held to what a baseline scan codes.</summary>
    /// <param name="sums">The coefficients in fixed point.</param>
    /// <param name="quantization">The component's table.</param>
    /// <param name="bits">How many bits of the fixed point are the fraction.</param>
    /// <param name="coefficients">Where the quantized ones go.</param>
    internal static void Quantize(ReadOnlySpan<long> sums, ReadOnlySpan<int> quantization, int bits, Span<int> coefficients)
    {
        for (int index = 0; index < BlockSamples; index++)
        {
            // A table entry of zero is no T.81 table and would dequantize to nothing whatever is here.
            // The sums of a malformed file wrap, and Math.Abs would throw for the one of them that has no positive.
            long step = (long)Math.Max(1, quantization[index]) << bits;
            long magnitude = unchecked((sums[index] < 0 ? -sums[index] : sums[index]) + (step / 2)) / step;
            coefficients[index] = (int)Math.Clamp(sums[index] < 0 ? -magnitude : magnitude, -MaxAc, MaxAc);
        }
    }

    /// <summary>The whole MCUs around a window, and how much of them it leaves over on each side.</summary>
    /// <param name="FirstAcross">The first MCU column.</param>
    /// <param name="FirstDown">The first MCU row.</param>
    /// <param name="McusAcross">How many MCU columns.</param>
    /// <param name="McusDown">How many MCU rows.</param>
    /// <param name="Left">Pixels before the window.</param>
    /// <param name="Top">Pixels above it.</param>
    /// <param name="Right">Pixels after it.</param>
    /// <param name="Bottom">Pixels below it.</param>
    internal readonly record struct Region(
        int FirstAcross,
        int FirstDown,
        int McusAcross,
        int McusDown,
        int Left,
        int Top,
        int Right,
        int Bottom)
    {
        internal static Region Around(PixelWindow window, int mcuWidth, int mcuHeight)
        {
            int across = window.X / mcuWidth;
            int down = window.Y / mcuHeight;
            int columns = ((window.X + window.Width - 1) / mcuWidth) + 1 - across;
            int rows = ((window.Y + window.Height - 1) / mcuHeight) + 1 - down;
            int left = window.X - (across * mcuWidth);
            int top = window.Y - (down * mcuHeight);
            return new Region(
                across,
                down,
                columns,
                rows,
                left,
                top,
                (columns * mcuWidth) - left - window.Width,
                (rows * mcuHeight) - top - window.Height);
        }
    }

    /// <summary>One component's blocks inside the region.</summary>
    internal sealed class Part(JpegDecoder.Component component, int[] quantization, int h, int v, Region region)
    {
        internal int Id => component.Id;

        internal int Tq => component.Tq;

        internal int H => h;

        internal int V => v;

        internal int[] Quantization => quantization;

        /// <summary>The first block column of the region, in the component's own array.</summary>
        internal int FirstColumn { get; } = region.FirstAcross * h;

        internal int FirstRow { get; } = region.FirstDown * v;

        internal int Columns { get; } = region.McusAcross * h;

        internal int Rows { get; } = region.McusDown * v;

        /// <summary>One block's coefficients, by its row and column in the component's array.</summary>
        internal Span<int> Block(int row, int column) =>
            component.Block(row, column);
    }
}
