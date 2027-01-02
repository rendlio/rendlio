using System.Collections.Immutable;
using System.Security.Cryptography;
using Rendlio.Ir;
using Rendlio.Model;
using EngineTransform = Rendlio.Layout.ShapeTransform;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §7.7's warps: the committed asset <c>spec/drawing/text-warps.json</c>, and what a pair of paths makes of an
/// outline between them. What each warp looks like is <c>LAY/wordart</c>'s.
/// </summary>
public sealed class TextWarpTests
{
    /// <summary>The SHA-256 of the committed asset's bytes: a derived table, as <see cref="PresetGeometryAssetTests"/> says.</summary>
    private const string AssetDigest = "ebcb528478dc36afa7134f33481a96d733c0307855372f4f5889a9601cf1293f";

    /// <summary>The SHA-256 of the <c>presetTextWarpDefinitions.xml</c> it was transcribed from, out of ECMA-376 Annex H.</summary>
    private const string SourceDigest = "89640bd4aeedfa2c578d1d1acc50d569865ebdef315fd4b468087c25e36acada";

    private static readonly string[] AlongAPath = ["textArchUp", "textArchDown", "textCircle", "textButton"];

    [Fact]
    public void The_committed_asset_is_the_transcription_this_class_pins_and_the_one_that_is_embedded()
    {
        byte[] committed = File.ReadAllBytes(RepoPaths.File(TextWarps.SourcePath));

        Convert.ToHexStringLower(SHA256.HashData(committed)).ShouldBe(AssetDigest);
        PresetGeometryTable.ReadResource(TextWarps.ResourceName, TextWarps.SourcePath).ShouldBe(committed);
        TextWarps.Asset.Provenance["sourceSha256"].ShouldBe(SourceDigest);
    }

    /// <summary>
    /// The forty warps of <c>ST_TextShapeType</c> that are one, each with its paths in every box: two for a pair, or as
    /// many as there are places for a line.
    /// </summary>
    [Fact]
    public void Every_warp_has_its_paths()
    {
        TextWarps.Asset.Presets.Length.ShouldBe(40);
        foreach (PresetGeometryDefinition stated in TextWarps.Asset.Presets)
        {
            TextWarpKind kind = TextWarps.KindOf(Warped(stated.Name));
            (kind == TextWarpKind.Envelope).ShouldBe(!AlongAPath.Contains(stated.Name), stated.Name);

            foreach ((double width, double height) in ((double, double)[])[(100.0, 40.0), (40.0, 100.0), (0.5, 300.0)])
            {
                TextWarps.TryGet(stated.Name, out PresetGeometryDefinition? definition).ShouldBeTrue();
                ShapeOutline.TryBuild(definition, width, height, null, out ImmutableArray<ShapeSubpath> outline, out _)
                    .ShouldBeTrue(stated.Name);
                outline.Length.ShouldBe(definition.Paths.Length);
                (kind != TextWarpKind.Envelope || outline.Length % 2 == 0).ShouldBeTrue(stated.Name);
                outline.ShouldAllBe(static path => WarpPath.Of(path.Segments) != null, stated.Name);
            }
        }

        TextWarps.KindOf(Warped("textNoShape")).ShouldBe(TextWarpKind.None);
        TextWarps.KindOf(Warped("textOfMyOwn")).ShouldBe(TextWarpKind.None);
        TextWarps.KindOf(Warped("textArchUp") with { Vertical = TextVertical.Vertical }).ShouldBe(TextWarpKind.None);
        TextWarps.KindOf(Warped("textPlain") with { Vertical = TextVertical.Vertical }).ShouldBe(TextWarpKind.Envelope);

        static BodyProperties Warped(string name) => BodyProperties.Default with { Warp = new ShapeGeometry.Preset(name, []) };
    }

    /// <summary>
    /// The arch of <c>textArchUp</c> goes from the middle of the left side over the top to the middle of the right one, about
    /// the middle of the box, also of one that is no square.
    /// </summary>
    [Fact]
    public void A_round_warp_stands_about_the_middle_of_its_box()
    {
        TextWarps.TryGet("textArchUp", out PresetGeometryDefinition? definition).ShouldBeTrue();
        ShapeOutline.TryBuild(definition, 100.0, 40.0, new Dictionary<string, double> { ["adj"] = 12_600_000.0 }, out ImmutableArray<ShapeSubpath> outline, out _)
            .ShouldBeTrue();
        WarpPath path = WarpPath.Of(outline.ShouldHaveSingleItem().Segments).ShouldNotBeNull();

        // Two hundred and ten degrees are thirty above the left end, and the cosine and the sine of the ellipse say where.
        (double x, double y, _, _) = path.At(0.0);
        x.ShouldBe(50.0 - (50.0 * Math.Cos(Math.PI / 6.0)), 1e-6);
        y.ShouldBe(20.0 - (20.0 * 0.5), 1e-6);
        (x, y, double wayX, double wayY) = path.At(path.Length / 2.0);
        x.ShouldBe(50.0, 1e-3);
        y.ShouldBe(0.0, 1e-3);
        wayX.ShouldBe(1.0, 1e-3);
        wayY.ShouldBe(0.0, 1e-3);
    }

    /// <summary>A place is as far along the one path as along the other, by their lengths and not by their parameter.</summary>
    [Fact]
    public void A_place_is_as_far_along_both_paths()
    {
        // Above a corner three quarters of the way along, below a level line: the middle of the block is two thirds of the
        // way to the corner.
        var envelope = new TextEnvelope(Path((0.0, 0.0), (75.0, 0.0), (75.0, 25.0)), Path((0.0, 50.0), (200.0, 50.0)));
        ImmutableArray<IrPathSeg> upright = [new('M', [5.0, 0.0]), new('L', [5.0, 10.0])];

        ImmutableArray<IrPathSeg> bent = envelope.Bend(upright, new EngineTransform(0.1, 0.0, 0.0, 0.1, 0.0, 0.0), governor: null);

        bent[0].Args.ShouldBe([50.0, 0.0], 1e-9);
        bent[1].Cmd.ShouldBe('L', "what stands upright stays a straight line");
        bent[1].Args.ShouldBe([100.0, 50.0], 1e-9);
    }

    /// <summary>A side that goes over a corner of the path is divided there; between level lines it stays what it is.</summary>
    [Fact]
    public void A_side_over_a_corner_is_divided_there()
    {
        ImmutableArray<IrPathSeg> across = [new('M', [0.0, 0.0]), new('L', [1.0, 0.0])];

        ImmutableArray<IrPathSeg> bent = new TextEnvelope(Path((0.0, 20.0), (50.0, 0.0), (100.0, 20.0)), Path((0.0, 60.0), (100.0, 60.0)))
            .Bend(across, EngineTransform.Identity, governor: null);
        bent.Select(static segment => segment.Cmd).ShouldBe(['M', 'C', 'C']);
        bent[1].Args[4..].ShouldBe([50.0, 0.0], 1e-6);
        bent[2].Args[4..].ShouldBe([100.0, 20.0], 1e-6);

        new TextEnvelope(Path((0.0, 0.0), (100.0, 20.0)), Path((0.0, 40.0), (100.0, 60.0)))
            .Bend(across, EngineTransform.Identity, governor: null)
            .Select(static segment => segment.Cmd).ShouldBe(['M', 'L']);
    }

    /// <summary>A path beside another stands as far from it everywhere, and a path without a length is none.</summary>
    [Fact]
    public void A_path_beside_an_arc_is_longer()
    {
        WarpPath arch = WarpPath.Of([new('M', [0.0, 50.0]), new('C', [0.0, 22.386, 22.386, 0.0, 50.0, 0.0])]).ShouldNotBeNull();
        arch.Length.ShouldBe(Math.PI * 25.0, 0.02);
        arch.Beside(10.0).Length.ShouldBe(Math.PI * 30.0, 0.05);
        arch.Beside(-10.0).Length.ShouldBe(Math.PI * 20.0, 0.05);
        arch.IsStraight.ShouldBeFalse();
        arch.Corners.ShouldBeEmpty();

        WarpPath.Of([new('M', [3.0, 3.0]), new('L', [3.0, 3.0])]).ShouldBeNull();
        WarpPath.Of([new('M', [3.0, 3.0])]).ShouldBeNull();
    }

    private static WarpPath Path(params (double X, double Y)[] corners) => WarpPath.Of(
            [.. corners.Select(static (corner, at) => new IrPathSeg(at == 0 ? 'M' : 'L', [corner.X, corner.Y]))])
        .ShouldNotBeNull();
}
