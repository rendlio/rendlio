using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>The fifty-four patterns of <c>a:pattFill</c> (FS-19 §4.1), pixel by pixel.</summary>
public sealed class PatternTilesTests
{
    /// <summary>
    /// How many of a tile's 64 pixels the foreground covers, counted in the export of another build of Excel
    /// (16.0.20326, 3 December 2026) four weeks before the pixels were read one by one.
    /// </summary>
    private static readonly (string Preset, double Pixels)[] Covered =
    [
        ("pct5", 2), ("pct10", 4), ("pct20", 8), ("pct25", 16), ("pct30", 24), ("pct40", 30), ("pct50", 32),
        ("pct60", 40), ("pct70", 48), ("pct75", 56), ("pct80", 60), ("pct90", 62), ("horz", 8), ("vert", 8),
        ("ltHorz", 16), ("ltVert", 16), ("dkHorz", 32), ("dkVert", 32), ("narHorz", 32), ("narVert", 32),
        ("dashHorz", 8), ("dashVert", 8), ("cross", 15), ("dnDiag", 11.36), ("upDiag", 11.36), ("ltDnDiag", 16),
        ("ltUpDiag", 16), ("dkDnDiag", 32), ("dkUpDiag", 32), ("wdDnDiag", 24), ("wdUpDiag", 24),
        ("dashDnDiag", 8), ("dashUpDiag", 8), ("diagCross", 20.704), ("smCheck", 32), ("lgCheck", 32),
        ("smGrid", 28), ("lgGrid", 15), ("dotGrid", 7), ("smConfetti", 8), ("lgConfetti", 24), ("horzBrick", 22),
        ("diagBrick", 12), ("solidDmnd", 25), ("openDmnd", 14), ("dotDmnd", 6), ("plaid", 32), ("sphere", 38),
        ("weave", 19), ("divot", 6), ("shingle", 13), ("wave", 14), ("trellis", 48), ("zigZag", 16),
    ];

    [Fact]
    public void Every_pattern_covers_as_much_as_was_counted_in_Excel()
    {
        Covered.Length.ShouldBe(54);
        foreach ((string preset, double pixels) in Covered)
        {
            DecodedImage tile = PatternTiles.Of(preset, Rgba.Black, Rgba.White).ShouldNotBeNull(preset);

            (tile.Width, tile.Height).ShouldBe((8, 8));
            tile.Alpha.ShouldNotBeNull().ShouldAllBe(static alpha => alpha == 255);
            Enumerable.Range(0, 64).Sum(at => 1.0 - (tile.Rgb[at * 3] / 255.0)).ShouldBe(pixels, 0.1, preset);
        }
    }

    /// <summary>Which way a pattern runs is not in its mean: these are drawn as Excel's pixels lie.</summary>
    [Theory]
    [InlineData("wdUpDiag", "#.....## .....### ....###. ...###.. ..###... .###.... ###..... ##.....#")]
    [InlineData("wdDnDiag", "##.....# ###..... .###.... ..###... ...###.. ....###. .....### #.....##")]
    [InlineData("horzBrick", "######## #....... #....... #....... ######## ....#... ....#... ....#...")]
    [InlineData("dashVert", "#....... #....... #....... #....... ....#... ....#... ....#... ....#...")]
    [InlineData(null, "#....... ........ ........ ........ ....#... ........ ........ ........")]
    public void The_pixels_lie_as_Excel_prints_them(string? preset, string rows)
    {
        DecodedImage tile = PatternTiles.Of(preset, Rgba.Black, Rgba.White).ShouldNotBeNull();

        string.Join(' ', Enumerable.Range(0, 8).Select(row => string.Concat(
                Enumerable.Range(0, 8).Select(column => tile.Rgb[((row * 8) + column) * 3] == 0 ? '#' : '.'))))
            .ShouldBe(rows);
    }

    [Fact]
    public void Each_colour_keeps_its_own_alpha()
    {
        DecodedImage tile = PatternTiles.Of("lgCheck", new Rgba(0xC0_00_00_80), new Rgba(0x00_00_00_00)).ShouldNotBeNull();

        tile.Alpha.ShouldNotBeNull().Count(static alpha => alpha == 0x80).ShouldBe(32);
        tile.Alpha!.Count(static alpha => alpha == 0).ShouldBe(32);
        int set = Array.IndexOf([.. tile.Alpha!], (byte)0x80);
        tile.Rgb[set * 3].ShouldBe((byte)0xC0);
    }

    [Fact]
    public void A_name_that_is_none_of_them_has_no_tile()
    {
        PatternTiles.Of("PCT50", Rgba.Black, Rgba.White).ShouldBeNull();
        PatternTiles.Of(string.Empty, Rgba.Black, Rgba.White).ShouldBeNull();
    }
}
