namespace Rendlio.Ir.Tests;

/// <summary>
/// FS-08 §3.1's tile: the picture of 8 × 8 dots that a fill repeats, how it is written and read, and which
/// version a document with one states.
/// </summary>
public class IrTileTests
{
    private static readonly IrTile Tile = new(0x8142241881422418, 0xF0C000FF, 0.96, 0.0, 24.5);

    [Fact]
    public void A_document_with_a_tile_is_1_2_with_or_without_links()
    {
        Assert.Equal("1.2", IrJson.VersionOf(WithTile(Tile).Pages));
        Assert.Equal("1.2", IrJson.VersionOf([OnPath(Tile)]));
        Assert.Equal(
            "1.2",
            IrJson.VersionOf([OnPath(Tile) with { Links = [new IrLink(new IrRect(0.0, 0.0, 1.0, 1.0), "https://shop.example/")] }]));
        Assert.Equal("1.0", IrJson.VersionOf(WithTile(null).Pages));
    }

    [Fact]
    public void A_tile_is_written_after_the_fills_own_colour_and_read_back()
    {
        string json = IrJson.Write(WithTile(Tile));

        Assert.StartsWith("{\n  \"irVersion\": \"1.2\",\n", json, StringComparison.Ordinal);
        Assert.Contains(
            """
                      "rgba": "#c00000ff",
                      "tile": {
                        "dots": "8142241881422418",
                        "rgba": "#f0c000ff",
                        "sizePt": 0.96,
                        "x": 0,
                        "y": 24.5
                      }
            """.ReplaceLineEndings("\n"),
            json,
            StringComparison.Ordinal);

        DocumentIr read = IrJson.Read(json);
        Assert.Equal(Tile, Assert.IsType<IrFillRectOp>(read.Pages[0].Ops[0]).Tile);
        Assert.Equal(json, IrJson.Write(read));
        Assert.True(IrValidator.Validate(read).IsValid);
    }

    [Fact]
    public void A_path_keeps_its_tile_too()
    {
        DocumentIr document = WithTile(Tile) with { Pages = [OnPath(Tile)] };

        Assert.Equal(Tile, Assert.IsType<IrFillPathOp>(IrJson.Read(IrJson.Write(document)).Pages[0].Ops[0]).Tile);
    }

    [Theory]
    [InlineData("\"8142241881422418\"", "\"814224188142241\"")]
    [InlineData("\"8142241881422418\"", "\"81422418814224180\"")]
    [InlineData("\"8142241881422418\"", "\"814224188142241G\"")]
    [InlineData("\"8142241881422418\"", "\"814224188142241F\"")]
    [InlineData("\"8142241881422418\"", "\" 14224188142241 \"")]
    [InlineData("\"sizePt\": 0.96,", "")]
    [InlineData("\"sizePt\": 0.96,", "\"sizePt\": 0.96, \"sizePt\": 0.96,")]
    [InlineData("\"sizePt\": 0.96,", "\"sizePt\": 0.96, \"turn\": 1,")]
    public void The_reader_refuses_what_is_no_tile(string written, string instead)
    {
        string json = IrJson.Write(WithTile(Tile));

        Assert.Contains(written, json, StringComparison.Ordinal);
        Assert.Throws<IrFormatException>(() => IrJson.Read(json.Replace(written, instead, StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(0.0, 0.0, 0.0, "pages[0].ops[0].tile.sizePt")]
    [InlineData(-1.0, 0.0, 0.0, "pages[0].ops[0].tile.sizePt")]
    [InlineData(double.PositiveInfinity, 0.0, 0.0, "pages[0].ops[0].tile.sizePt")]
    [InlineData(1.0, double.NaN, 0.0, "pages[0].ops[0].tile.x")]
    [InlineData(1.0, 0.0, double.NegativeInfinity, "pages[0].ops[0].tile.y")]
    public void A_tile_without_a_size_or_a_place_is_refused(double size, double x, double y, string path)
    {
        IrValidationResult result = IrValidator.Validate(WithTile(Tile with { SizePt = size, X = x, Y = y }));

        Assert.Equal([path], result.Errors.Select(static error => error.Path));
    }

    private static DocumentIr WithTile(IrTile? tile)
    {
        DocumentIr document = IrFixtures.RoundtripMinimal();
        IrPage page = document.Pages[0] with { Ops = [new IrFillRectOp(new IrRect(10.0, 10.0, 30.0, 20.0), 0xC00000FF) { Tile = tile }] };
        return document with { IrVersion = IrJson.VersionOf([page]), Pages = [page] };
    }

    private static IrPage OnPath(IrTile tile) => IrFixtures.RoundtripMinimal().Pages[0] with
    {
        Ops =
        [
            new IrFillPathOp(
                [new IrPathSeg('M', [0.0, 0.0]), new IrPathSeg('L', [9.0, 0.0]), new IrPathSeg('L', [0.0, 9.0]), new IrPathSeg('Z', [])],
                0xC00000FF,
                IrFillRule.Nonzero)
            {
                Tile = tile,
            },
        ],
    };
}
