using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Images.Tests;

/// <summary>
/// The pictures that fill elements of a chart (FS-05 §7.1) are read by the pass that reads the anchored ones, for the
/// charts that print and for no others.
/// </summary>
public sealed class ChartPictureMediaTests
{
    private const string Chart = "xl/charts/chart1.xml";

    /// <param name="hidden">Whether the chart, or the group that holds it, is hidden.</param>
    /// <param name="prints">Whether the frame prints with its sheet.</param>
    /// <param name="groups">In how many groups the chart lies.</param>
    [Theory]
    [InlineData(false, true, 0)]
    [InlineData(true, true, 0)]
    [InlineData(false, false, 0)]
    [InlineData(false, true, 1)]
    [InlineData(false, true, 2)]
    [InlineData(true, true, 2)]
    [InlineData(false, false, 1)]
    public void A_picture_is_read_for_a_chart_that_prints(bool hidden, bool prints, int groups)
    {
        List<string> asked = [];
        MediaRunResult run = Run(ImageGuardFixtures.Png(4, 2), hidden, prints, groups, asked);

        run.Fault.ShouldBeNull();
        run.MediaWarnings.ShouldBeEmpty();
        if (hidden || !prints)
        {
            run.Media.ShouldBeEmpty();
            asked.ShouldBeEmpty();
        }
        else
        {
            asked.ShouldBe([Chart]);
            MediaImage image = run.Media.ShouldHaveSingleItem().Value;
            (image.Width, image.Height).ShouldBe((4, 2));
        }
    }

    /// <summary>A picture that is none is told as an anchored one is, and no picture is there to draw.</summary>
    [Fact]
    public void A_picture_that_does_not_read_is_told()
    {
        MediaRunResult run = Run([0x00, 0x01, 0x02, 0x03], hidden: false, prints: true, groups: 0, []);

        run.Media.ShouldBeEmpty();
        run.Warning(ParseWarnings.MediaNotRendered).Message.ShouldContain("xl/media/image1.png");
    }

    /// <summary>What the file says of its own size stays with the picture, also with one that is transcoded.</summary>
    [Fact]
    public void A_picture_keeps_the_density_it_states()
    {
        // Two rows of one pixel, 7559 pixels to the metre across and 3780 down.
        byte[] bmp =
        [
            (byte)'B', (byte)'M', 62, 0, 0, 0, 0, 0, 0, 0, 54, 0, 0, 0,
            40, 0, 0, 0, 1, 0, 0, 0, 2, 0, 0, 0, 1, 0, 24, 0, 0, 0, 0, 0, 8, 0, 0, 0,
            0x87, 0x1D, 0, 0, 0xC4, 0x0E, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 255, 0, 255, 0, 0, 0,
        ];

        MediaImage image = Run(bmp, hidden: false, prints: true, groups: 0, [], "bmp").Media.ShouldHaveSingleItem().Value;
        image.Codec.ShouldBe("png");
        (double x, double y) = image.DotsPerInch.ShouldNotBeNull();
        x.ShouldBe(192.0, 0.1);
        y.ShouldBe(96.0, 0.1);

        Run(ImageGuardFixtures.Png(4, 2), hidden: false, prints: true, groups: 0, []).Media.ShouldHaveSingleItem().Value.DotsPerInch.ShouldBeNull();
    }

    /// <summary>A workbook with the one image part, whose one frame is a chart that is filled with it.</summary>
    private static MediaRunResult Run(byte[] picture, bool hidden, bool prints, int groups, List<string> asked, string format = "png") => MediaRun.Of(
        MediaPackages.Build(
            "Charts",
            [new MediaPart($"xl/media/image1.{format}", format, $"image/{format}", picture)],
            [new PictureFrame("One", MediaPart.EmbedId(0)) { PrintsWithSheet = prints }]),
        change: workbook => workbook with
        {
            Sheets = [.. workbook.Sheets.Select(sheet => sheet with { Drawings = [.. sheet.Drawings.Select(frame => Charted(frame, hidden, groups))] })],
        },
        chartPictures: part =>
        {
            asked.Add(part);
            return [$"xl/media/image1.{format}"];
        });

    /// <summary>The frame with a chart in the place of its picture, inside so many groups.</summary>
    private static DrawingFrame Charted(DrawingFrame frame, bool hidden, int groups)
    {
        if (groups == 0)
        {
            return frame with
            {
                Kind = DrawingFrameKind.GraphicFrame,
                Graphic = GraphicFrameContent.Chart,
                Hidden = hidden,
                ChartPartName = Chart,
                ImagePartName = null,
                Source = PictureSource.None,
                Content = null,
            };
        }

        var member = new GroupMember(
            DrawingFrameKind.GraphicFrame, GraphicFrameContent.Chart, "Chart", Hidden: false, Content: null, Chart, ImagePartName: null, PictureSource.None);
        for (int depth = 1; depth < groups; depth++)
        {
            member = new GroupMember(
                DrawingFrameKind.GroupShape, GraphicFrameContent.None, "Group", hidden, Group(member), ChartPartName: null, ImagePartName: null, PictureSource.None);
        }

        return frame with
        {
            Kind = DrawingFrameKind.GroupShape,
            Graphic = GraphicFrameContent.None,
            Hidden = hidden && groups == 1,
            ChartPartName = null,
            ImagePartName = null,
            Source = PictureSource.None,
            Content = Group(member),
        };

        static GroupContent Group(GroupMember only) => new(Transform: null, Fill: null, ShapeEffects.None, [only]);
    }
}
