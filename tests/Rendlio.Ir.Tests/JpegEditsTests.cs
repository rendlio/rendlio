namespace Rendlio.Ir.Tests;

/// <summary>
/// <see cref="JpegEdits"/>: a photograph cut, mirrored and turned in its own coefficients is the picture
/// <see cref="ImageEdits"/> makes of its decoded samples, over every file a real encoder wrote for
/// <c>spec/jpeg-cases/</c> — each subsampling, both processes, restarts, grey, CMYK and an odd size.
/// </summary>
public sealed class JpegEditsTests
{
    private const long Cap = 1_000_000;

    /// <summary>Every committed photograph in every orientation.</summary>
    public static TheoryData<string, bool, int> Everything
    {
        get
        {
            var rows = new TheoryData<string, bool, int>();
            foreach (string name in JpegPayloads.CaseNames())
            {
                for (int turns = 0; turns < 4; turns++)
                {
                    rows.Add(name, false, turns);
                    rows.Add(name, true, turns);
                }
            }

            return rows;
        }
    }

    /// <summary>
    /// A mirror and a turn change no sample: the new file decodes to exactly the old one's samples moved,
    /// behind less than one MCU of filling.
    /// </summary>
    /// <param name="name">The photograph.</param>
    /// <param name="mirrored">Whether it is mirrored first.</param>
    /// <param name="turns">How many quarter turns follow.</param>
    [Theory]
    [MemberData(nameof(Everything))]
    public void A_mirrored_and_turned_photograph_has_the_same_samples(string name, bool mirrored, int turns)
    {
        byte[] jpeg = Load(name);
        DecodedImage source = JpegDecoder.Decode(jpeg, Cap);
        var whole = new PixelWindow(0, 0, source.Width, source.Height);
        var orientation = new ImageOrientation(mirrored, turns);

        JpegEdit edit = Rearranged(jpeg, whole, orientation);

        Assert.InRange(edit.Left, 0, 31);
        Assert.InRange(edit.Top, 0, 31);
        AssertSame(ImageEdits.Apply(source, whole, orientation), Shown(edit), static (_, _) => 0);
    }

    /// <summary>
    /// A window keeps every sample of every block its edge does not cut, and in those it cuts comes within
    /// what a second pass through the photograph's own quantization costs. The windows begin and end
    /// inside blocks, on their edges, and hold less than one.
    /// </summary>
    /// <param name="name">The photograph.</param>
    /// <param name="mirrored">Whether it is mirrored first.</param>
    /// <param name="turns">How many quarter turns follow.</param>
    [Theory]
    [MemberData(nameof(Everything))]
    public void A_cropped_photograph_keeps_every_sample_away_from_the_cut(string name, bool mirrored, int turns)
    {
        byte[] jpeg = Load(name);
        DecodedImage source = JpegDecoder.Decode(jpeg, Cap);
        var orientation = new ImageOrientation(mirrored, turns);

        foreach (PixelWindow window in Windows(source))
        {
            JpegEdit edit = Rearranged(jpeg, window, orientation);

            // 16 is the largest MCU side in the corpus: a sample that far inside the window lies in no block
            // an edge of it cuts. A side on the picture's own edge cuts nothing.
            bool Inside(int x, int y) =>
                (window.X == 0 || x >= 16)
                && (window.Y == 0 || y >= 16)
                && (window.X + window.Width == source.Width || window.Width - 1 - x >= 16)
                && (window.Y + window.Height == source.Height || window.Height - 1 - y >= 16);

            DecodedImage upright = Upright(Shown(edit), orientation);
            DecodedImage expected = ImageEdits.Apply(source, window, ImageOrientation.Upright);
            AssertSame(expected, upright, (x, y) => Inside(x, y) ? 0 : 64, $"{name} {window}");
        }
    }

    /// <summary>
    /// What the window hides is not in the file: two photographs that differ only there give the same bytes,
    /// whichever of the four blocks of one MCU the window lies in and however the picture is turned.
    /// </summary>
    /// <param name="shown">The luminance block the window lies in.</param>
    /// <param name="turns">How many quarter turns follow.</param>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(0, 3)]
    public void What_was_cropped_away_is_not_in_the_file(int shown, int turns)
    {
        (int, int)[] factors = [(2, 2), (1, 1), (1, 1)];
        int[] quiet = [100, 100, 100, 100];
        int[] loud = [-700, 650, -300, 900];
        loud[shown] = 100;

        var window = new PixelWindow((8 * (shown % 2)) + 2, (8 * (shown / 2)) + 1, 5, 6);
        var orientation = new ImageOrientation(false, turns);

        Assert.Equal(
            Rearranged(JpegWriter.Sampled(factors, [quiet, [40], [-25]]), window, orientation).Bytes,
            Rearranged(JpegWriter.Sampled(factors, [loud, [40], [-25]]), window, orientation).Bytes);
    }

    /// <summary>The filling repeats the picture's own edge, so a drawer that blends across the clip blends like with like.</summary>
    [Fact]
    public void The_filling_repeats_the_pictures_edge()
    {
        byte[] jpeg = Load("baseline-444-colour.jpg");
        JpegEdit edit = Rearranged(jpeg, new PixelWindow(5, 3, 6, 6), ImageOrientation.Upright);
        DecodedImage all = JpegDecoder.Decode(edit.Bytes, Cap);

        Assert.Equal((5, 3), (edit.Left, edit.Top));
        for (int row = edit.Top; row < all.Height; row++)
        {
            for (int channel = 0; channel < 3; channel++)
            {
                int hidden = all.Rgb[(((row * all.Width) + edit.Left - 1) * 3) + channel];
                int edge = all.Rgb[(((row * all.Width) + edit.Left) * 3) + channel];
                Assert.InRange(hidden - edge, -24, 24);
            }
        }
    }

    /// <summary>The colours stay what the photograph's own markers say, and a thumbnail does not survive a crop.</summary>
    [Fact]
    public void Markers_about_colour_are_kept_and_the_rest_is_not()
    {
        byte[] jpeg = Load("adobe-cmyk.jpg");
        byte[] profile = [.. "ICC_PROFILE\0"u8, 1, 1, 0x5A, 0xA5];
        byte[] exif = [.. "Exif\0\0"u8, .. new byte[40]];
        byte[] tagged = [.. jpeg[..2], .. Segment(0xE1, exif), .. Segment(0xE2, profile), .. jpeg[2..]];

        JpegEdit edit = Rearranged(tagged, new PixelWindow(1, 1, 5, 5), new ImageOrientation(true, 1));

        Assert.True(edit.Bytes.AsSpan().IndexOf(profile) > 0, "the profile");
        Assert.True(edit.Bytes.AsSpan().IndexOf("Adobe"u8) > 0, "Adobe's transform");
        Assert.True(edit.Bytes.AsSpan().IndexOf("Exif"u8) < 0, "no Exif");
        Assert.True(ImageHeader.TryRead(edit.Bytes, out ImageHeader header));
        Assert.Equal((edit.Width, edit.Height, 4), (header.Width, header.Height, header.Components));
    }

    /// <summary>The same photograph and the same edit are the same bytes, and a baseline frame.</summary>
    [Fact]
    public void An_edit_is_a_function_of_the_photograph()
    {
        byte[] jpeg = Load("progressive-420-colour.jpg");
        var window = new PixelWindow(3, 2, 20, 9);
        JpegEdit first = Rearranged(jpeg, window, new ImageOrientation(false, 3));
        JpegEdit second = Rearranged(jpeg, window, new ImageOrientation(false, 3));

        Assert.Equal(first.Bytes, second.Bytes);
        Assert.True(ImageHeader.TryRead(first.Bytes, out ImageHeader header));
        Assert.Equal(JpegProcess.Baseline, header.JpegProcess);
    }

    /// <summary>
    /// Two half turns are no turn, down to the byte, and on the way the file stays as large as it was.
    /// </summary>
    [Fact]
    public void Turning_back_gives_the_file_back()
    {
        byte[] once = Rearranged(Load("baseline-420-colour.jpg"), new PixelWindow(0, 0, 16, 16), ImageOrientation.Upright).Bytes;
        byte[] back = Rearranged(once, new PixelWindow(0, 0, 16, 16), new ImageOrientation(false, 2)).Bytes;
        byte[] again = Rearranged(back, new PixelWindow(0, 0, 16, 16), new ImageOrientation(false, 2)).Bytes;

        Assert.Equal(once, again);
        Assert.InRange(back.Length, once.Length - 64, once.Length + 64);
    }

    /// <summary>A window outside the photograph and a turn that is none are the caller's mistakes.</summary>
    [Fact]
    public void A_window_outside_the_photograph_is_refused()
    {
        byte[] jpeg = Load("baseline-grey.jpg");
        DecodedImage source = JpegDecoder.Decode(jpeg, Cap);

        foreach (PixelWindow window in new PixelWindow[]
        {
            new(0, 0, 0, 1),
            new(0, 0, 1, 0),
            new(-1, 0, 1, 1),
            new(0, -1, 1, 1),
            new(1, 0, source.Width, 1),
            new(0, 1, 1, source.Height),
            new(int.MaxValue, 0, int.MaxValue, 1),
        })
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => JpegEdits.Rearrange(jpeg, source.Width, source.Height, window, ImageOrientation.Upright, Cap));
        }

        Assert.Throws<ArgumentOutOfRangeException>(
            () => JpegEdits.Rearrange(jpeg, 16, 16, new PixelWindow(0, 0, 1, 1), new ImageOrientation(false, 4), Cap));
        Assert.Throws<InvalidDataException>(
            () => JpegEdits.Rearrange(jpeg.AsSpan(0, jpeg.Length / 2), 16, 16, new PixelWindow(0, 0, 1, 1), ImageOrientation.Upright, Cap));
    }

    /// <summary>
    /// A frame of another size than the header reader found is a broken picture: the window was chosen by
    /// the other size. A larger frame is refused by the pixel count, before anything is allocated for it.
    /// </summary>
    [Theory]
    [InlineData(24, 24, "pixel")]
    [InlineData(64, 64, "the header said 64 x 64")]
    [InlineData(16, 64, "the header said 16 x 64")]
    public void A_frame_of_another_size_than_the_one_given_is_refused(int width, int height, string reason)
    {
        byte[] jpeg = Load("baseline-420-colour.jpg");
        var window = new PixelWindow(0, 0, width, height);

        InvalidDataException refusal = Assert.Throws<InvalidDataException>(
            () => JpegEdits.Rearrange(jpeg, width, height, window, new ImageOrientation(false, 1), Cap));

        Assert.Contains(reason, refusal.Message, StringComparison.Ordinal);
    }

    private static byte[] Load(string name) => JpegPayloads.Case(name);

    private static IEnumerable<PixelWindow> Windows(DecodedImage source)
    {
        int w = source.Width;
        int h = source.Height;
        yield return new PixelWindow(3, 0, w - 3, h);
        yield return new PixelWindow(0, 5, w, h - 5);
        yield return new PixelWindow(0, 0, w - 1, h - 1);
        yield return new PixelWindow(1, 1, 1, 1);
        yield return new PixelWindow(w - 1, h - 1, 1, 1);
        yield return new PixelWindow(w / 3, h / 4, w / 3, h / 2);
        yield return new PixelWindow(Math.Min(8, w - 1), Math.Min(8, h - 1), 1, 1);
    }

    private static JpegEdit Rearranged(byte[] jpeg, PixelWindow window, ImageOrientation orientation)
    {
        Assert.True(ImageHeader.TryRead(jpeg, out ImageHeader header));
        JpegEdit? edit = JpegEdits.Rearrange(jpeg, header.Width, header.Height, window, orientation, Cap);
        Assert.NotNull(edit);
        return edit;
    }

    /// <summary>The part of a new file its drawer shows.</summary>
    private static DecodedImage Shown(JpegEdit edit)
    {
        DecodedImage all = JpegDecoder.Decode(edit.Bytes, Cap);
        Assert.Equal((edit.Width, edit.Height), (all.Width, all.Height));
        return ImageEdits.Apply(
            all,
            new PixelWindow(edit.Left, edit.Top, edit.Width - edit.Left, edit.Height - edit.Top),
            ImageOrientation.Upright);
    }

    /// <summary>Turns a picture back: the inverse of a mirror and then a turn is the turn back and then the mirror.</summary>
    private static DecodedImage Upright(DecodedImage image, ImageOrientation orientation)
    {
        DecodedImage turned = ImageEdits.Apply(
            image,
            new PixelWindow(0, 0, image.Width, image.Height),
            new ImageOrientation(false, (4 - orientation.QuarterTurns) % 4));
        return ImageEdits.Apply(
            turned,
            new PixelWindow(0, 0, turned.Width, turned.Height),
            new ImageOrientation(orientation.Mirrored, 0));
    }

    private static void AssertSame(DecodedImage expected, DecodedImage actual, Func<int, int, int> tolerance, string context = "")
    {
        Assert.Equal((expected.Width, expected.Height), (actual.Width, actual.Height));
        for (int y = 0; y < expected.Height; y++)
        {
            for (int x = 0; x < expected.Width; x++)
            {
                for (int channel = 0; channel < 3; channel++)
                {
                    int at = (((y * expected.Width) + x) * 3) + channel;
                    int off = Math.Abs(expected.Rgb[at] - actual.Rgb[at]);
                    Assert.True(off <= tolerance(x, y), $"{context} ({x}, {y}) channel {channel}: {expected.Rgb[at]} became {actual.Rgb[at]}");
                }
            }
        }
    }

    private static byte[] Segment(byte marker, byte[] payload) =>
        [0xFF, marker, (byte)((payload.Length + 2) >> 8), (byte)(payload.Length + 2), .. payload];
}
