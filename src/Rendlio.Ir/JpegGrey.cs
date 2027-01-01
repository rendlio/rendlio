namespace Rendlio.Ir;

/// <summary>The grey of a photograph in its own coefficients: the step <see cref="JpegEdits.Grey"/> takes before it cuts and turns.</summary>
/// <remarks>
/// <para>
/// <b>A weighted sum of the components is the same sum of their coefficients</b>, because T.81 §A.3.3's
/// transform is linear. A pixel's grey is such a sum of red, green and blue (Rec. 709's, as
/// <c>Rgba.ToGrey</c> has it), and JFIF's red, green and blue are sums of luminance and the two chromas. So
/// the blocks of the luminance stay and the chromas' share is added to them: where a photograph has no
/// colour, its grey has the very coefficients it had.
/// </para>
/// <para>
/// <b>A component with fewer samples is transformed back first</b>, its samples repeated as the decoder
/// repeats them, and the sum of them transformed once. Ink and black multiply, so of four components the
/// decoded samples are taken.
/// </para>
/// <para>
/// <b>Whole numbers throughout</b> (FS-00 §3 R4). The decoder holds each colour of a sample to 0 to 255, and
/// here only the sum is held: the two differ where the photograph's own quantization overshoots.
/// </para>
/// </remarks>
internal static class JpegGrey
{
    private const int BlockSide = JpegDecoder.BlockSide;

    private const int BlockSamples = JpegDecoder.BlockSamples;

    /// <summary>The weights' fixed point: 2^16 is one.</summary>
    private const int WeightBits = 16;

    /// <summary>0.2126, 0.7152 and 0.0722, which are one together.</summary>
    private static ReadOnlySpan<int> OfRgb => [13933, 46871, 4732];

    /// <summary>
    /// The same three over JFIF's equations: 1, <c>0.0722 × 1.772 − 0.7152 × 0.344136</c> and
    /// <c>0.2126 × 1.402 − 0.7152 × 0.714136</c>.
    /// </summary>
    private static ReadOnlySpan<int> OfYCbCr => [65536, -7746, -13939];

    /// <summary>Writes the grey over the first component's blocks, as far as a window shows some of them.</summary>
    /// <param name="frame">A frame of three or four components, every scan read.</param>
    /// <param name="state">The walk's tables and markers.</param>
    /// <param name="window">The pixels that are wanted.</param>
    /// <returns>
    /// <see langword="false"/>, and nothing written, when the first component has not a sample of its own for
    /// every pixel: its blocks cannot hold the grey.
    /// </returns>
    /// <exception cref="InvalidDataException">A component names a quantization table nothing defined.</exception>
    internal static bool Write(JpegDecoder.Frame frame, JpegDecoder.DecodeState state, PixelWindow window)
    {
        JpegDecoder.Component[] components = frame.Components;
        JpegDecoder.Component first = components[0];
        if (!IsWhole(first, frame))
        {
            return false;
        }

        int[][] tables = [.. components.Select(component => JpegDecoder.Quantization(component, state))];
        byte[]? samples = null;
        if (components.Length == 4)
        {
            samples = JpegDecoder.Reconstruct(frame, state).Rgb;
        }
        else
        {
            for (int index = 1; index < components.Length; index++)
            {
                if (!IsWhole(components[index], frame))
                {
                    components[index].Samples = JpegDecoder.InverseTransform(components[index], tables[index]);
                }
            }
        }

        ReadOnlySpan<int> weights = JpegDecoder.IsAlreadyRgb(frame, state) ? OfRgb : OfYCbCr;
        Span<long> sums = stackalloc long[BlockSamples];
        Span<long> shares = stackalloc long[BlockSamples];
        Span<int> block = stackalloc int[BlockSamples];
        for (int row = window.Y / BlockSide; row <= (window.Y + window.Height - 1) / BlockSide; row++)
        {
            for (int column = window.X / BlockSide; column <= (window.X + window.Width - 1) / BlockSide; column++)
            {
                sums.Clear();
                block.Clear();
                if (samples is not null)
                {
                    Take(samples, frame, row, column, block);
                }
                else
                {
                    for (int index = 0; index < components.Length; index++)
                    {
                        if (IsWhole(components[index], frame))
                        {
                            Add(components[index].Block(row, column), tables[index], weights[index], sums);
                        }
                        else
                        {
                            Add(components[index], frame, row, column, weights[index], block);
                        }
                    }
                }

                JpegEdits.Transform(block, shares);
                for (int index = 0; index < BlockSamples; index++)
                {
                    sums[index] += (shares[index] + (1L << (JpegEdits.KernelBits - 1))) >> JpegEdits.KernelBits;
                }

                JpegEdits.Quantize(sums, tables[0], WeightBits, first.Block(row, column));
            }
        }

        return true;
    }

    /// <summary>Whether a component has a sample for every pixel.</summary>
    private static bool IsWhole(JpegDecoder.Component component, JpegDecoder.Frame frame) =>
        component.H == frame.MaxH && component.V == frame.MaxV;

    /// <summary>Adds a component's share of one block, in its coefficients.</summary>
    private static void Add(ReadOnlySpan<int> coefficients, ReadOnlySpan<int> quantization, int weight, Span<long> sums)
    {
        for (int index = 0; index < BlockSamples; index++)
        {
            // A malformed file's coefficients take the whole int (JpegDecoder.Cosines): its picture is meaningless, not an error.
            sums[index] = unchecked(sums[index] + ((long)coefficients[index] * quantization[index] * weight));
        }
    }

    /// <summary>Adds the share of a component with fewer samples, each repeated over the pixels it stands for.</summary>
    private static void Add(JpegDecoder.Component component, JpegDecoder.Frame frame, int row, int column, int weight, Span<int> block)
    {
        int across = frame.MaxH / component.H;
        int down = frame.MaxV / component.V;
        for (int y = 0; y < BlockSide; y++)
        {
            int line = ((row * BlockSide) + y) / down * component.SampleStride;
            for (int x = 0; x < BlockSide; x++)
            {
                int sample = component.Samples[line + (((column * BlockSide) + x) / across)];
                block[(y * BlockSide) + x] += (sample - JpegDecoder.LevelShift) * weight;
            }
        }
    }

    /// <summary>The grey of one block of decoded samples; past the picture's edge, its last column and row again.</summary>
    private static void Take(ReadOnlySpan<byte> rgb, JpegDecoder.Frame frame, int row, int column, Span<int> block)
    {
        for (int y = 0; y < BlockSide; y++)
        {
            int line = Math.Min((row * BlockSide) + y, frame.Height - 1) * frame.Width;
            for (int x = 0; x < BlockSide; x++)
            {
                int at = (line + Math.Min((column * BlockSide) + x, frame.Width - 1)) * 3;
                int grey = (rgb[at] * OfRgb[0]) + (rgb[at + 1] * OfRgb[1]) + (rgb[at + 2] * OfRgb[2]);
                block[(y * BlockSide) + x] = grey - (JpegDecoder.LevelShift << WeightBits);
            }
        }
    }
}
