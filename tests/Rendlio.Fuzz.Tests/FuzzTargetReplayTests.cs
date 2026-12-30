using Rendlio.Ooxml;

namespace Rendlio.Fuzz.Tests;

/// <summary>
/// Executes the targets. Two things are being proved: that the reproduction command works at all
/// — <c>dotnet Rendlio.Fuzz.dll &lt;Target&gt; &lt;file&gt;</c> is the only way a triaged crash
/// ever gets looked at again (FS-12 §14.5) — and that the seeds and the committed crash corpus
/// stay inside each target's declared exception set.
/// </summary>
/// <remarks>
/// Every run here uses <see cref="ResourceLimits.Defaults"/> rather than the process environment
/// the harness itself resolves: a <c>RENDLIO_MAX_*</c> variable set on a developer's machine must
/// not be able to change a verdict in this suite.
/// </remarks>
public class FuzzTargetReplayTests
{
    private static ResourceLimits Limits => ResourceLimits.Defaults;

    [Fact]
    public void Every_committed_seed_replays_without_an_undeclared_exception()
    {
        int replayed = 0;

        foreach (FuzzTarget target in FuzzTargets.All)
        {
            foreach (string seed in RepoTree.Seeds(target.Name))
            {
                Replay(target, seed).ShouldStartWith(target.Name + ": ");
                replayed++;
            }
        }

        // Self-check: a suite that walked an empty tree would pass without asserting anything.
        replayed.ShouldBeGreaterThanOrEqualTo(FuzzTargets.All.Count);
    }

    [Fact]
    public void Every_committed_crash_regression_replays_without_an_undeclared_exception()
    {
        // FS-12 §14.2: a minimised crash is committed under spec/fuzz-corpus/<Target>/ and stays
        // there as a regression input. Empty until the first crash is filed — the loop is the
        // net, and it must be wired before it is needed rather than after.
        foreach (FuzzTarget target in FuzzTargets.All)
        {
            foreach (string crash in RepoTree.CrashRegressions(target.Name))
            {
                Replay(target, crash).ShouldStartWith(target.Name + ": ");
            }
        }
    }

    [Theory]
    // The hostile seeds are not decoration: each one is the shortest input that reaches a specific
    // guard, so if a refactor stopped the harness short of the guard these would be the first thing to
    // notice. The three images say it in the decoder's own words, because a broken picture has no code
    // until the model stage meets it.
    [InlineData("OoxmlPackage", "traversal-part-names.xlsx", "W8005")]
    [InlineData("SheetXml", "deep-nesting-sheet1.xml", "W8010")]
    [InlineData("SheetXml", "doctype-sheet1.xml", "W8009")]
    [InlineData("PngDecode", "idat-preset-dictionary.png", "its zlib stream does not decode")]
    [InlineData("TiffDecode", "next-directory-at-4gib.tif", "IFD")]
    [InlineData("TiffDecode", "deflate-preset-dictionary.tif", "a Deflate strip does not decode")]
    public void The_hostile_seeds_reach_the_guard_they_were_chosen_for(
        string targetName,
        string seed,
        string reason)
    {
        FuzzTarget target = Target(targetName);

        string outcome = Replay(target, RepoTree.Absolute($"{RepoTree.SeedsDirectory}/{targetName}/{seed}"));

        outcome.ShouldContain("refused as declared");
        outcome.ShouldContain(reason);
    }

    [Theory]
    [InlineData("OoxmlPackage", "minimal-workbook.xlsx")]
    [InlineData("WorkbookXml", "minimal-workbook.xml")]
    [InlineData("SheetXml", "minimal-sheet1.xml")]
    [InlineData("StylesXml", "minimal-styles.xml")]
    [InlineData("SharedStrings", "minimal-sharedStrings.xml")]
    [InlineData("CalcChainXml", "minimal-calcChain.xml")]
    [InlineData("DrawingXml", "extent-drawing1.xml")]
    [InlineData("TableXml", "tables-table2.xml")]
    [InlineData("PivotTableXml", "tables-pivotTable2.xml")]
    [InlineData("PngDecode", "zorder-1x1-truecolour.png")]
    [InlineData("PngDecode", "indexed-4bit-trns.png")]
    [InlineData("PngDecode", "interlaced-grey16-paeth.png")]
    [InlineData("PngDecode", "rgba8-average.png")]
    [InlineData("PngDecode", "grey1-colourkey.png")]
    [InlineData("ImageHeader", "zorder-1x1-truecolour.png")]
    [InlineData("ImageHeader", "header-only-rgba16-interlaced.png")]
    [InlineData("ImageHeader", "baseline-jfif-ycbcr.jpg")]
    [InlineData("ImageHeader", "progressive-exif-orientation.jpg")]
    [InlineData("ImageHeader", "cmyk-adobe-app14.jpg")]
    [InlineData("ImageHeader", "raster-transcode-image1.bmp")]
    [InlineData("ImageHeader", "raster-transcode-image2.gif")]
    [InlineData("ImageHeader", "raster-transcode-image3.tif")]
    [InlineData("BmpDecode", "raster-transcode-image1.bmp")]
    [InlineData("BmpDecode", "palette8-rle8.bmp")]
    [InlineData("BmpDecode", "bitfields32-v4-alpha.bmp")]
    [InlineData("GifDecode", "raster-transcode-image2.gif")]
    [InlineData("GifDecode", "interlaced-transparent.gif")]
    [InlineData("GifDecode", "two-frames-offset.gif")]
    [InlineData("TiffDecode", "raster-transcode-image3.tif")]
    [InlineData("TiffDecode", "lzw-predictor-rgb.tif")]
    [InlineData("TiffDecode", "packbits-palette-mm.tif")]
    public void The_clean_seeds_are_read_to_completion(string targetName, string seed)
    {
        // The other half of the same argument: if every seed were refused, AFL would start from a
        // corpus that never reaches the code past the guard.
        //
        // One row per part and container seed, and none for NumberFormatParser, which is not a
        // gap: that target has no guard in front of it and every one of its seeds completes, so the
        // row worth pinning is a specific outcome line rather than "one of them gets through". It
        // lives in NumberFormatParserTargetTests, beside the diagnostics each seed is expected to
        // produce. Stated without a count deliberately — the corpus grows with every NUM fixture,
        // and a number here would be a claim nothing checks.
        //
        // The five image corpora are listed seed by seed instead, because for them "read to
        // completion" is the whole verdict and it differs per seed: each one is a colour type, a
        // bit depth, an interlace method, a compression or a JPEG frame shape no other seed
        // carries, so a single row would leave the rest reaching the target only through the
        // mutation test below. The three hostile image seeds are above; the other refusal paths are
        // asserted by name in tests/Rendlio.Ir.Tests, and reached here by truncating and flipping
        // these.
        string outcome = Replay(
            Target(targetName),
            RepoTree.Absolute($"{RepoTree.SeedsDirectory}/{targetName}/{seed}"));

        outcome.ShouldContain("completed");
    }

    [Fact]
    public void Truncating_and_flipping_every_seed_stays_inside_the_declared_exception_set()
    {
        // A deterministic stand-in for what AFL does all night: the mutations are fixed so the
        // suite is reproducible, but they are enough to drive each seed's parse off its happy
        // path in both directions (short reads and corrupted structure). Anything undeclared that
        // comes back out is reported with the input that produced it.
        int executed = 0;

        foreach (FuzzTarget target in FuzzTargets.All)
        {
            foreach (string seed in RepoTree.Seeds(target.Name))
            {
                byte[] original = File.ReadAllBytes(seed);
                string label = target.Name + "/" + Path.GetFileName(seed);

                foreach ((string mutation, byte[] bytes) in Mutations(original))
                {
                    Exercise(target, bytes, label + " [" + mutation + "]");
                    executed++;
                }
            }
        }

        executed.ShouldBeGreaterThan(0);
    }

    /// <summary>Fixed truncations and byte flips of one seed.</summary>
    /// <param name="original">The seed bytes.</param>
    /// <returns>Labelled mutations.</returns>
    private static IEnumerable<(string Mutation, byte[] Bytes)> Mutations(byte[] original)
    {
        int[] lengths = [0, 1, 2, 4, 8, 16, 32, original.Length / 4, original.Length / 2, original.Length - 1];
        foreach (int length in lengths.Where(length => length >= 0 && length < original.Length).Distinct())
        {
            yield return ("truncate:" + length, original[..length]);
        }

        int[] offsets = [0, 1, original.Length / 8, original.Length / 4, original.Length / 2, original.Length - 1];
        foreach (int offset in offsets.Where(offset => offset >= 0 && offset < original.Length).Distinct())
        {
            byte[] flipped = [.. original];
            flipped[offset] ^= 0xFF;
            yield return ("flip:" + offset, flipped);
        }
    }

    private static FuzzTarget Target(string name)
    {
        FuzzTargets.TryGet(name, out FuzzTarget? target).ShouldBeTrue($"No target named '{name}'.");
        return target!;
    }

    private static string Replay(FuzzTarget target, string path)
    {
        using FileStream input = File.OpenRead(path);
        return target.Replay(input, Limits);
    }

    /// <summary>
    /// Runs one mutated input, turning an undeclared escape into a readable failure. Nothing is
    /// swallowed: <see cref="FuzzTarget.Run(Stream, ResourceLimits)"/> has already absorbed the
    /// refusals the FS declares, so anything reaching this catch is what AFL would file.
    /// </summary>
    /// <param name="target">The target under test.</param>
    /// <param name="bytes">The mutated input.</param>
    /// <param name="label">Which seed and mutation produced it.</param>
    private static void Exercise(FuzzTarget target, byte[] bytes, string label)
    {
        using var input = new MemoryStream(bytes, writable: false);
        try
        {
            target.Run(input, Limits);
        }
        catch (Exception ex)
        {
            Assert.Fail($"{label} escaped {target.Name} as an undeclared {ex.GetType().FullName}:{Environment.NewLine}{ex}");
        }
    }
}
