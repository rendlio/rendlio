using System.Globalization;
using System.Security.Cryptography;
using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// FS-07's Fixtures row for <c>PNG/text-placement</c>: "per-glyph absolute positions match §4's
/// formula including a non-zero <c>dy</c>; raster is byte-stable, and byte-identical across
/// win-x64 and linux-x64".
/// </summary>
/// <remarks>
/// <para>
/// The committed display list is the input and its README is the oracle. Every number below is
/// transcribed from that README's run table rather than resolved with the arithmetic under test —
/// and <see cref="Every_number_the_README_tabulates_is_the_number_this_suite_transcribed"/> holds
/// the two copies against each other, so the table cannot be edited to fit a wrong implementation
/// without reddening.
/// </para>
/// <para>
/// 144 dpi throughout: 2 px per pt, so the two runs' 54 pt separation is exactly 108 px and the rtl
/// control is an exact comparison rather than an approximate one. The cross-platform pins add
/// 300 dpi, whose scale is not exact, because a divergence that only an inexact scale can show is
/// the one worth having a pin for.
/// </para>
/// <para>
/// <b>The pins are one table, both platforms.</b> <see cref="Pinned"/> is asserted by the Windows
/// run and by the Ubuntu run against the same constants — never against each other — for the
/// reason <c>spec/fixtures/TXT/subset-determinism</c>'s README gives and <c>Fs07PngEncodingTests</c>
/// already applies to a text-free page. This is the text-bearing page, and it is pinned because
/// text was the one op whose bytes had been measured to differ between the two (FS-07 OPEN-12).
/// </para>
/// </remarks>
public sealed class Fs07TextPlacementFixtureTests
{
    private const int TwoPixelsPerPoint = 144;

    /// <summary>The page's own size, which the README states and the fixture carries.</summary>
    private const double WidthPt = 144.0;

    private const double HeightPt = 132.0;

    /// <summary>The run's em size and colour, from the README's "The run".</summary>
    private const double SizePt = 32.0;

    private const uint Ink = 0x1F3864FFu;

    /// <summary>The first run's baseline, and the second's, in points.</summary>
    private const double FirstBaselinePt = 54.0;

    private const double SecondBaselinePt = 108.0;

    /// <summary>The gids of "Rendlio" in Carlito, in the README's order.</summary>
    private static readonly ushort[] Gids = [33, 59, 109, 55, 1140, 98, 111];

    /// <summary>The characters those gids came from — the README table's second column.</summary>
    private static readonly string[] Characters = ["R", "e", "n", "d", "l", "i", "o"];

    /// <summary>The advances the README tabulates, in points.</summary>
    private static readonly double[] Advances = [17.375, 15.9219, 16.8125, 16.8125, 7.3438, 7.3438, 16.875];

    /// <summary>The <c>xAbs</c> column of the README's table — transcribed, never resolved.</summary>
    private static readonly double[] AbsoluteX = [24.0, 39.375, 57.2969, 76.6094, 90.9219, 98.2657, 105.6095];

    /// <summary>Its <c>yAbs</c> column.</summary>
    private static readonly double[] AbsoluteY = [54.0, 51.0, 48.0, 46.0, 48.0, 51.0, 54.0];

    /// <summary>
    /// The committed page at each pinned resolution: SHA-256 of the raw <c>Rgba8888</c> surface,
    /// and the length and SHA-256 of its §10.3 encode. <b>One table, both platforms.</b>
    /// </summary>
    /// <remarks>
    /// Not an oracle — nothing outside this repository knows what SkiaSharp 3.119.0 should
    /// rasterise this display list to. Change detectors, for exactly what FS-07 §8 forbids: bytes
    /// moving without a commit, and bytes that depend on the platform. The raw digest is the
    /// rasteriser's own claim and is directly comparable with the finding that made this table
    /// necessary (<see cref="RetiredRowDigests"/>); the encoded pair is the file a consumer gets.
    /// </remarks>
    private static readonly (int Dpi, string RasterDigest, int EncodedLength, string EncodedDigest)[] Pinned =
    [
        (144, "cfa27acb9226c38962c192030b60f8893438e23ce706acd90c0e38c346ca5ca6", 7430, "d10e89cbe35376b532181270f432d2a610d9de73aa4093001e2b324e274e1c62"),
        (300, "bebccb93eed2e44323625397340afdd8c2b5ede6f12910faecb6c19135d6fab2", 15843, "de8ecab2e9ef238571dec68edb2199d292036384425d99c383781aff441cd8e8"),
    ];

    /// <summary>
    /// The raw-surface digests the retired blob row produced for this page — RE-679's finding,
    /// measured 2026-11-08 on SkiaSharp 3.119.0: one pair per platform, because the blob handed
    /// each glyph to the platform's own scaler.
    /// </summary>
    private static readonly string[] RetiredRowDigests =
    [
        "e0ca5ecdd3210169526d79ed983c255b4d2065912611eb7ffe8aa00b86daaa41", // win-x64, 144 dpi
        "846f2f51ce48d6bbacc426abdf1bc53cf72f02226058952dabf53697f7180e43", // linux-x64, 144 dpi
        "acb54f083a484e9ad4801637ce5b4f85ec3c974573fb615dea4dd135aace7da6", // win-x64, 300 dpi
        "a572aef0d09feef7669f69cb7bcd2b437408421f351b872a655e91ee0bd60ec9", // linux-x64, 300 dpi
    ];

    [Fact]
    public void Every_glyph_lands_at_the_absolute_position_section_4_resolves()
    {
        // The fixture's whole subject, in one comparison. The right-hand side is the fixture's own
        // first run played by the rasteriser, which resolves positions through
        // GlyphPlacement.Resolve; the left is the same seven gids drawn directly at the README's
        // transcribed positions. Either of §4's wrong readings — the advance applied before its
        // glyph, or an offset moving the pen — puts glyphs somewhere the transcription does not,
        // and the two pages differ.
        using RasterisedPage drawn = Rasterise(FirstRunOnly());
        using RasterisedPage reference = Reference(FirstBaselinePt);

        AssertSamePicture(reference, drawn, "the resolved run and the README's positions");
    }

    [Fact]
    public void Each_glyphs_ink_rests_on_the_baseline_its_dy_puts_it_on()
    {
        // The arch, measured rather than compared — the readable form of the claim above, and the
        // one that says what the picture looks like. "Rendlio" has no descender in any of its seven
        // letters, so the bottom-most ink under each glyph is that glyph's own baseline; the round
        // letters overshoot it by a fraction of a point, which is what the tolerance is for. The dy
        // steps are 2 pt or more apart — 4 px at this resolution — so a run drawn flat, or one whose
        // dy accumulated into a descending stair, is nowhere near.
        using RasterisedPage raster = Rasterise(FirstRunOnly());

        for (int k = 0; k < Gids.Length; k++)
        {
            // A band inset 2 pt from each end of the glyph's advance, so a neighbour pulled left by
            // its own dx cannot put ink in this glyph's column.
            int from = Pixels(AbsoluteX[k] + 2.0);
            int to = Pixels(AbsoluteX[k] + Advances[k] - 2.0);

            int bottom = BottomMostInkRow(raster, from, to);
            int expected = Pixels(AbsoluteY[k]);

            Assert.True(
                Math.Abs(bottom - expected) <= 2,
                FormattableString.Invariant(
                    $"glyph {k} (gid {Gids[k]}) rests at row {bottom}; its dy puts its baseline at row {expected}, from yAbs {AbsoluteY[k]} pt."));
        }
    }

    [Fact]
    public void No_ink_falls_below_the_baseline_rule()
    {
        // FS-08 §3.1's yBaselinePt is the baseline, not the ascender (FS-00 §6), and this is what
        // makes that falsifiable: with no descenders in the run, every pixel of ink is on or above
        // the baseline. A back-end that took the origin for the top of the em box would draw the
        // word about 30 pt lower — a page of the right size, with the right glyphs, in the wrong
        // place, which nothing else in this file would notice. Measured over a page carrying the
        // run alone, so the rules cannot supply the ink.
        using RasterisedPage raster = Rasterise(FirstRunOnly());

        int bottom = BottomMostInkRow(raster, 0, raster.Width - 1);

        Assert.InRange(bottom, Pixels(FirstBaselinePt) - 2, Pixels(FirstBaselinePt) + 2);
    }

    [Fact]
    public void The_two_runs_rasterise_to_the_same_pixels_108_px_apart()
    {
        // FS-08 §3.1: the glyphs are already in visual order, so `dir` needs no handling of its own
        // — asserted as a case rather than as a comment. The page's two runs are the same seven
        // glyphs at the same x under `ltr` and `rtl`, 54 pt apart, with a rule on each baseline, so
        // the whole band must repeat exactly 108 px lower. A back-end that reversed the glyphs,
        // mirrored the run, or laid it out from the right edge reddens on a page that still
        // contains seven glyphs of the right font at the right size.
        //
        // The band is 10 pt to 58 pt rather than the whole page, and it has to be: it is chosen to
        // contain the first run and its rule entirely — ink runs from about 15.5 pt (the raised
        // `d`'s ascender) to 54.25 pt (the far side of the rule) — with blank margin at each end.
        // Translated by 54 pt it lands on 64–112 pt, which contains the second run and its rule the
        // same way. Comparing the whole page instead would compare the first run's rule against the
        // blank strip above the page's first ink, which is a difference between two rows and not
        // between two runs.
        using RasterisedPage raster = Rasterise(SpecFixtures.TextPlacementInput().Pages[0]);

        int offset = Pixels(SecondBaselinePt - FirstBaselinePt);
        Assert.Equal(108, offset);

        int from = Pixels(10.0);
        int to = Pixels(58.0);
        Assert.True(to + offset < raster.Height, "the translated band runs off the page.");

        for (int y = from; y <= to; y++)
        {
            for (int x = 0; x < raster.Width; x++)
            {
                Assert.True(
                    raster.At(x, y) == raster.At(x, y + offset),
                    FormattableString.Invariant(
                        $"the rtl run differs from the ltr one at ({x}, {y + offset})."));
            }
        }

        // Firing control: the band being compared is not empty. Two blank halves would agree.
        Assert.NotEqual(-1, BottomMostInkRow(raster, 0, raster.Width - 1));
        Assert.NotEqual(PngRasteriser.PageBackground, raster.At(Pixels(28.0), Pixels(44.0)));
    }

    [Fact]
    public void The_page_rasterises_to_the_same_pixels_twice()
    {
        // FS-00 §3 R4, in the sense this front owns: nothing carried between two rasterisations
        // changes the second one. Text adds three things that could — the per-page typeface, font
        // and outline caches, and the scratch path the outlines are translated into — and this is
        // what keeps them from becoming state that survives a page. The cross-OS digest is the
        // table below; this case is the cheaper, same-process half of the same claim.
        IrPage page = SpecFixtures.TextPlacementInput().Pages[0];

        using RasterisedPage first = Rasterise(page);
        using RasterisedPage second = Rasterise(page);

        AssertSamePicture(first, second, "one page rasterised twice");
    }

    [Fact]
    public void The_page_rasterises_and_encodes_to_the_bytes_both_platforms_assert_against()
    {
        // FS-07 §8's cross-compare for a page of text, in the form Fs07PngEncodingTests gives it
        // for a text-free one: one table of constants that the win-x64 run and the linux-x64 run
        // each assert against. It exists because the outline route (FS-07 §11, OPEN-12) is what
        // made these two platforms agree, and a rasteriser that drifted back to the platform's
        // scaler — a SkiaSharp whose getPath started hinting, a refactor that reached for
        // DrawText — would be caught on the platform whose scaler differs before it reached main.
        List<string> moved = [];
        foreach ((int dpi, string rasterDigest, int encodedLength, string encodedDigest) in Pinned)
        {
            (string raster, byte[] encoded) = Digests(dpi);
            string encodedSha = Sha256(encoded);

            if (!string.Equals(raster, rasterDigest, StringComparison.Ordinal)
                || encoded.Length != encodedLength
                || !string.Equals(encodedSha, encodedDigest, StringComparison.Ordinal))
            {
                moved.Add(FormattableString.Invariant(
                    $"({dpi}, \"{raster}\", {encoded.Length}, \"{encodedSha}\"),"));
            }
        }

        Assert.True(
            moved.Count == 0,
            "PNG/text-placement's pinned raster moved. A deliberate change — the fixture, the "
            + "outline snap, the encoder options, or a SkiaSharp bump — replaces the whole Pinned "
            + "table below AND the table in the fixture's README, and the Linux leg "
            + "(tools/linux-gate/linux-gate.ps1 engine) re-runs before it is believed. A move that "
            + "is red on ONE platform only is not a stale pin: it is FS-07 OPEN-12 reopening, and it "
            + "is reported with both hashes rather than tolerated.\n"
            + string.Join("\n", moved));
    }

    [Fact]
    public void The_pinned_raster_is_not_the_retired_rows_on_either_platform()
    {
        // The pins above are change detectors; this ties them to the change they detect. RE-679
        // hashed this page's raw surface through the retired blob row and got a different digest
        // per platform — the finding — and a rasteriser that went back to that row would produce
        // one of those four here rather than the pinned value. So the failure names the cause
        // instead of leaving it to be inferred from a moved constant.
        foreach ((int dpi, string rasterDigest, _, _) in Pinned)
        {
            Assert.DoesNotContain(rasterDigest, RetiredRowDigests);

            (string raster, _) = Digests(dpi);
            Assert.True(
                !RetiredRowDigests.Contains(raster, StringComparer.Ordinal),
                FormattableString.Invariant(
                    $"at {dpi} dpi the page rasterised to a digest the retired blob row produced, so glyphs are reaching the platform's scaler again (FS-07 OPEN-12)."));
        }
    }

    [Fact]
    public void The_fixtures_readme_quotes_the_same_pins_this_suite_asserts()
    {
        // The README carries the table as prose, a second copy of Pinned that nothing else keeps in
        // step: whoever re-blesses the constants after a SkiaSharp bump leaves the prose describing
        // bytes that no longer exist. A reader of the fixture meets the prose first, so it is
        // asserted against the constants rather than trusted alongside them — one row at a time,
        // all four values on one line, so two values that appear in the file in different rows
        // cannot satisfy it while describing a pairing that is wrong.
        string[] lines = Readme().Split('\n');

        foreach ((int dpi, string rasterDigest, int encodedLength, string encodedDigest) in Pinned)
        {
            string bare = encodedLength.ToString(CultureInfo.InvariantCulture);
            string grouped = encodedLength.ToString("#,##0", CultureInfo.InvariantCulture).Replace(',', ' ');
            string dpiCell = FormattableString.Invariant($"| {dpi} |");

            Assert.True(
                lines.Any(line =>
                    line.StartsWith(dpiCell, StringComparison.Ordinal)
                    && line.Contains(rasterDigest, StringComparison.Ordinal)
                    && line.Contains(encodedDigest, StringComparison.Ordinal)
                    && (line.Contains(grouped, StringComparison.Ordinal)
                        || line.Contains(bare, StringComparison.Ordinal))),
                FormattableString.Invariant(
                    $"spec/fixtures/PNG/text-placement/README.md has no row starting {dpiCell} that carries {rasterDigest}, {grouped} and {encodedDigest}, so its pinned table no longer describes the bytes this suite asserts."));
        }
    }

    [Fact]
    public void The_README_still_records_the_run_the_assertions_rest_on()
    {
        // These assertions are only meaningful while the README still says what the fixture is
        // about and where its numbers came from — the gids and advances are ground truth read out
        // of the committed face's own tables, and a fixture whose numbers came from somewhere else
        // would have to be re-read rather than re-transcribed.
        string readme = Readme();

        Assert.Contains("FS-07 §4", readme, StringComparison.Ordinal);
        Assert.Contains("xAbs_k = x + Σ_{i<k} adv_i + dx_k", readme, StringComparison.Ordinal);
        Assert.Contains("`cmap`", readme, StringComparison.Ordinal);
        Assert.Contains("`hmtx`", readme, StringComparison.Ordinal);
        Assert.Contains(CarlitoFaceSource.CarlitoRegularSha256, SpecFixtures.ReadRepositoryText(
            "spec/fixtures/" + SpecFixtures.TextPlacement + "/input.ir.json"), StringComparison.Ordinal);

        // The page and the run the transcriptions above describe.
        Assert.Contains("144 × 132 pt", readme, StringComparison.Ordinal);
        Assert.Contains("Carlito Regular at 32 pt", readme, StringComparison.Ordinal);
        Assert.Contains("`(24, 54)`", readme, StringComparison.Ordinal);

        // And the claim the rtl control rests on, so a reader who wonders why a Latin face carries
        // an rtl run finds the answer beside it rather than having to reconstruct it.
        Assert.Contains("visual order", readme, StringComparison.Ordinal);

        // And the cross-platform claim, by the row that owns it.
        Assert.Contains("OPEN-12", readme, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Every_number_the_README_tabulates_is_the_number_this_suite_transcribed(int k)
    {
        // The README's run table claims its xAbs and yAbs columns are the arithmetic rather than a
        // capture, and this suite transcribes them. Two copies of one set of numbers is exactly
        // how an oracle rots: the table could be edited to whatever a wrong implementation produced
        // and every assertion above would stay green, because what actually gates them is the
        // arrays in this file. So the row is located by its gid cell and each of its five numbers
        // is checked — edit either copy and this reds.
        // Located by its index AND its character, because the README's "Intent" table numbers its
        // own rows 1..3 and a bare index would match two lines.
        string cell = FormattableString.Invariant($"| {k} | {Characters[k]} |");
        string row = Assert.Single(
            Readme().Split('\n'),
            line => line.StartsWith(cell, StringComparison.Ordinal));

        foreach (string number in new[]
        {
            FormattableString.Invariant($"| {Gids[k]} |"),
            FormattableString.Invariant($"| {Advances[k]} |"),
            FormattableString.Invariant($"| **{AbsoluteX[k]}** |"),
            FormattableString.Invariant($"| **{AbsoluteY[k]}** |"),
        })
        {
            Assert.Contains(number, row, StringComparison.Ordinal);
        }
    }

    /// <summary>The fixture's README, as committed.</summary>
    /// <returns>Its text.</returns>
    private static string Readme() => SpecFixtures.ReadRepositoryText(
        "spec/fixtures/" + SpecFixtures.TextPlacement + "/README.md");

    /// <summary>The committed page reduced to its background and its first run.</summary>
    /// <returns>The page.</returns>
    /// <remarks>
    /// The rules are dropped so that a claim about where the run's ink stops cannot be answered by
    /// a line drawn across the page, and the second run so that the page's lower half is empty.
    /// The ops are the committed ones, not rebuilt: what is under test is what the rasteriser does
    /// with the display list on disk.
    /// </remarks>
    private static IrPage FirstRunOnly()
    {
        IrPage page = SpecFixtures.TextPlacementInput().Pages[0];

        return new IrPage(
            page.WidthPt,
            page.HeightPt,
            [page.Ops[0], page.Ops.OfType<IrTextOp>().First()]);
    }

    /// <summary>The oracle: the seven gids at the README's transcribed positions, drawn directly.</summary>
    /// <param name="baselinePt">The baseline the <c>yAbs</c> column is measured from.</param>
    /// <returns>The reference page.</returns>
    private static RasterisedPage Reference(double baselinePt)
    {
        SKPoint[] positions =
        [
            .. AbsoluteX.Zip(
                AbsoluteY,
                (x, y) => new SKPoint((float)x, (float)(y + baselinePt - FirstBaselinePt))),
        ];

        return new RasterisedPage(ReferenceText.Draw(
            WidthPt,
            HeightPt,
            TwoPixelsPerPoint,
            Gids,
            positions,
            SizePt,
            Ink,
            ReferenceText.Unconfigured));
    }

    /// <summary>Rasterises a page through the Carlito seam at this suite's resolution.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The rasterised page.</returns>
    private static RasterisedPage Rasterise(IrPage page) =>
        new(page, TwoPixelsPerPoint, new CarlitoFaceSource());

    /// <summary>
    /// The committed page rasterised at a resolution: the raw surface's SHA-256 and its §10.3
    /// encode.
    /// </summary>
    /// <param name="dpi">The resolution.</param>
    /// <returns>The raw digest and the encoded PNG.</returns>
    private static (string RasterDigest, byte[] Encoded) Digests(int dpi)
    {
        using SKSurface surface = PngRasteriser.RasterisePage(
            SpecFixtures.TextPlacementInput().Pages[0],
            dpi,
            new CarlitoFaceSource());

        using SKPixmap pixels = surface.PeekPixels()
            ?? throw new InvalidOperationException("the rasterised surface's pixels cannot be read directly.");

        return (Convert.ToHexStringLower(SHA256.HashData(pixels.GetPixelSpan())), PngEncoding.Encode(surface));
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>A length in points as a whole pixel at this suite's resolution.</summary>
    /// <param name="valuePt">The length.</param>
    /// <returns>The pixel index.</returns>
    private static int Pixels(double valuePt) => (int)Math.Round(valuePt * TwoPixelsPerPoint / 72.0);

    /// <summary>The lowest row carrying ink within a column range, or −1 when the range is blank.</summary>
    /// <param name="raster">The page.</param>
    /// <param name="fromX">First column, inclusive.</param>
    /// <param name="toX">Last column, inclusive.</param>
    /// <returns>The row index.</returns>
    private static int BottomMostInkRow(RasterisedPage raster, int fromX, int toX)
    {
        for (int y = raster.Height - 1; y >= 0; y--)
        {
            for (int x = Math.Max(0, fromX); x <= Math.Min(raster.Width - 1, toX); x++)
            {
                if (raster.At(x, y) != PngRasteriser.PageBackground)
                {
                    return y;
                }
            }
        }

        return -1;
    }

    private static void AssertSamePicture(RasterisedPage left, RasterisedPage right, string because)
    {
        Assert.Equal(left.Width, right.Width);
        Assert.Equal(left.Height, right.Height);

        for (int y = 0; y < left.Height; y++)
        {
            for (int x = 0; x < left.Width; x++)
            {
                Assert.True(
                    left.At(x, y) == right.At(x, y),
                    FormattableString.Invariant($"{because}, but they differ at ({x}, {y})."));
            }
        }
    }
}
