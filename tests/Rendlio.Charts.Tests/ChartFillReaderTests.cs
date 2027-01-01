using System.Xml;
using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Charts.Tests;

/// <summary>What is read of an <c>a:gradFill</c>, an <c>a:pattFill</c> and an <c>a:blipFill</c> (FS-05 §7.1).</summary>
public sealed class ChartFillReaderTests
{
    private const string Part = "xl/charts/chart1.xml";

    [Fact]
    public void A_gradient_has_its_stops_in_the_order_of_the_file_and_its_shape()
    {
        FillStyle fill = Read("""
            <a:gradFill flip="x" rotWithShape="1"><a:gsLst>
            <a:gs pos="60000"><a:srgbClr val="0000FF"><a:alpha val="50000"/></a:srgbClr></a:gs>
            <a:gs pos="0"><a:srgbClr val="FF0000"/></a:gs>
            </a:gsLst><a:lin ang="2700000" scaled="1"/><a:tileRect r="-100000" b="-50000"/></a:gradFill>
            """);

        fill.Kind.ShouldBe(FillKind.Gradient);
        fill.FirstStopOrForeground.ShouldBe(new Rgba(0x0000_FF80u));
        ChartGradient gradient = fill.Gradient.ShouldNotBeNull();
        gradient.Stops.ShouldBe([new GradientStop(0.6, new Rgba(0x0000_FF80u)), new GradientStop(0.0, Rgba.FromRgb(0xFF_0000u))]);
        gradient.Shading.ShouldBe(new GradientShading.Linear(2_700_000, Scaled: true));
        gradient.TileRect.ShouldBe(new GradientRectangle(0, 0, -100_000, -50_000));
        gradient.Unread.ShouldBeFalse();
    }

    [Fact]
    public void A_path_has_its_kind_and_the_rectangle_it_begins_at()
    {
        ChartGradient gradient = Read("""
            <a:gradFill><a:gsLst><a:gs pos="0"><a:srgbClr val="FF0000"/></a:gs><a:gs pos="100000"><a:srgbClr val="0000FF"/></a:gs></a:gsLst>
            <a:path path="circle"><a:fillToRect l="20000" t="70000" r="80000" b="30000"/></a:path><a:tileRect/></a:gradFill>
            """).Gradient.ShouldNotBeNull();

        gradient.Shading.ShouldBe(new GradientShading.Path("circle", new GradientRectangle(20_000, 70_000, 80_000, 30_000)));

        // An empty one says nothing, which is how Excel writes it.
        gradient.TileRect.ShouldBeNull();
    }

    /// <summary>A stop that cannot be placed or has no colour is left out, and the gradient says that one is missing.</summary>
    [Theory]
    [InlineData("""<a:gs pos="-1"><a:srgbClr val="00FF00"/></a:gs>""")]
    [InlineData("""<a:gs pos="100001"><a:srgbClr val="00FF00"/></a:gs>""")]
    [InlineData("""<a:gs pos="50000"/>""")]
    [InlineData("""<a:gs pos="50000"><a:schemeClr val="phClr"/></a:gs>""")]
    public void A_stop_that_cannot_be_read_is_missing_and_told(string stop)
    {
        ChartGradient gradient = Read($"""
            <a:gradFill><a:gsLst><a:gs pos="0"><a:srgbClr val="FF0000"/></a:gs>{stop}</a:gsLst></a:gradFill>
            """).Gradient.ShouldNotBeNull();

        gradient.Stops.ShouldHaveSingleItem().Position.ShouldBe(0.0);
        gradient.Unread.ShouldBeTrue();
        gradient.Shading.ShouldBeNull();
    }

    /// <summary>The two colours by their names, and what Excel takes where one is not stated: black dots, white between them, 5 percent.</summary>
    [Theory]
    [InlineData("""prst="wdUpDiag"><a:bgClr><a:srgbClr val="00FF00"/></a:bgClr><a:fgClr><a:srgbClr val="FF0000"/></a:fgClr>""", "wdUpDiag", 0xFF00_00FFu, 0x00FF_00FFu)]
    [InlineData("""prst="cross"><a:bgClr><a:srgbClr val="00FF00"/></a:bgClr>""", "cross", 0x0000_00FFu, 0x00FF_00FFu)]
    [InlineData("""prst="cross"><a:fgClr><a:srgbClr val="FF0000"/></a:fgClr>""", "cross", 0xFF00_00FFu, 0xFFFF_FFFFu)]
    [InlineData(""">""", "pct5", 0x0000_00FFu, 0xFFFF_FFFFu)]
    public void A_pattern_has_a_kind_and_two_colours(string inner, string preset, uint front, uint back)
    {
        FillStyle fill = Read($"<a:pattFill {inner}</a:pattFill>");

        fill.Kind.ShouldBe(FillKind.Pattern);
        fill.Hatch.ShouldBe(new ChartHatch(preset, new Rgba(front), new Rgba(back)));
    }

    [Fact]
    public void A_picture_has_its_part_and_how_it_lies()
    {
        FillStyle fill = Read("""
            <a:blipFill dpi="0" rotWithShape="1"><a:blip r:embed="rId7"><a:alphaModFix amt="40000"/><a:extLst/></a:blip>
            <a:srcRect l="50000" b="25000"/><a:tile tx="127000" ty="-63500" sx="50000" sy="100000" flip="none" algn="ctr"/></a:blipFill>
            """);

        ChartPicture picture = fill.Picture.ShouldNotBeNull();
        picture.ImagePartName.ShouldBe("xl/media/rId7.png");
        picture.Crop.ShouldBe(new PictureCrop(50_000, 0, 0, 25_000));
        picture.Alpha.ShouldBe(40_000);
        picture.OtherEffects.ShouldBeFalse();
        picture.FillRect.ShouldBeNull();
        picture.Tile.ShouldBe(new ChartPictureTile(10.0, -5.0, 0.5, 1.0, "ctr"));
        fill.FirstStopOrForeground.ShouldBeNull();

        picture = Read("""
            <a:blipFill><a:blip r:embed="rId7"><a:alphaModFix/><a:lum bright="20000"/></a:blip><a:stretch><a:fillRect l="25000" t="-10000"/></a:stretch></a:blipFill>
            """).Picture.ShouldNotBeNull();
        picture.FillRect.ShouldBe(new GradientRectangle(25_000, -10_000, 0, 0));
        picture.Alpha.ShouldBeNull();
        picture.OtherEffects.ShouldBeTrue();
        picture.Tile.ShouldBeNull();
        picture.Crop.ShouldBeNull();
    }

    /// <summary>A linked picture, and a relationship that leads nowhere, have no part.</summary>
    [Theory]
    [InlineData("r:link=\"rId7\"")]
    [InlineData("r:embed=\"rId8\"")]
    [InlineData("")]
    public void A_picture_the_package_has_not_has_no_part(string attribute) =>
        Read($"<a:blipFill><a:blip {attribute}/><a:stretch><a:fillRect/></a:stretch></a:blipFill>")
            .Picture.ShouldNotBeNull()
            .ImagePartName.ShouldBeNull();

    /// <summary>How a picture fills a bar stands beside the fill, for a series and for one of its points; and each part is named once.</summary>
    [Fact]
    public void The_options_of_a_picture_belong_to_the_series_and_to_the_point()
    {
        const string blip = """<c:spPr><a:blipFill><a:blip r:embed="rId7"/><a:stretch><a:fillRect/></a:stretch></a:blipFill></c:spPr>""";
        ChartSpace chart = Parse($"""
            <c:chart><c:plotArea><c:barChart><c:ser>{blip}
            <c:pictureOptions><c:pictureFormat val="stackScale"/><c:pictureStackUnit val="2.5"/></c:pictureOptions>
            <c:dPt><c:idx val="1"/><c:pictureOptions><c:pictureFormat val="stack"/></c:pictureOptions>{blip}</c:dPt>
            </c:ser></c:barChart></c:plotArea></c:chart>
            """);

        ChartSeries series = chart.PlotArea.Plots[0].Series[0];
        ChartPicture whole = series.Fill.ShouldNotBeNull().Picture.ShouldNotBeNull();
        (whole.Format, whole.StackUnit).ShouldBe(("stackScale", 2.5));
        ChartPicture one = series.Points.ShouldHaveSingleItem().Fill.ShouldNotBeNull().Picture.ShouldNotBeNull();
        (one.Format, one.StackUnit).ShouldBe(("stack", null));
        chart.PictureParts.ShouldBe(["xl/media/rId7.png"]);
    }

    /// <summary>A point's own <c>c:invertIfNegative</c>, which without a value says that it is so.</summary>
    [Fact]
    public void A_point_states_whether_it_is_turned_when_it_is_negative()
    {
        ChartSpace chart = Parse("""
            <c:chart><c:plotArea><c:barChart><c:ser><c:invertIfNegative val="0"/>
            <c:dPt><c:idx val="0"/><c:invertIfNegative val="1"/></c:dPt><c:dPt><c:idx val="1"/><c:invertIfNegative val="0"/></c:dPt>
            <c:dPt><c:idx val="2"/><c:invertIfNegative/></c:dPt><c:dPt><c:idx val="3"/></c:dPt>
            </c:ser></c:barChart></c:plotArea></c:chart>
            """);

        ChartSeries series = chart.PlotArea.Plots[0].Series[0];
        series.InvertIfNegative.ShouldBe(false);
        series.Points.Select(static point => point.InvertIfNegative).ShouldBe([true, false, true, null]);
    }

    /// <summary>The fill of the chart area, read by the reader of a whole chart.</summary>
    private static FillStyle Read(string fill) => Parse($"<c:chart><c:plotArea/></c:chart><c:spPr>{fill}</c:spPr>").AreaFill.ShouldNotBeNull();

    private static ChartSpace Parse(string body)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var bytes = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
            $"""<c:chartSpace xmlns:c="{ChartParts.ChartNamespace}" xmlns:a="{OoxmlNamespaces.DrawingMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}">{body}</c:chartSpace>"""));
        using XmlReader reader = GuardedXml.CreateReader(bytes, governor, Part);

        return ChartReader.Parse(
                reader,
                Part,
                theme: null,
                governor,
                resolve: static id => id is "rId7" ? $"xl/media/{id}.png" : null)
            .ShouldNotBeNull();
    }
}
